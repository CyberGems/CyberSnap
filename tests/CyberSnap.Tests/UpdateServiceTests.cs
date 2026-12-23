using System.Text.Json;
using CyberSnap.Services;

namespace CyberSnap.Tests;

public class UpdateServiceTests
{
    private const string Tag = "v2.3.4";
    private const string Setup = "CyberSnap-Setup-v2.3.4.exe";
    private const string Portable = "CyberSnap-v2.3.4-Portable-win-x64.zip";

    [Theory]
    [InlineData(false, Setup)]
    [InlineData(true, Portable)]
    public void SelectsOnlyThePackageForTheRunningEdition(bool portable, string expected)
    {
        var update = UpdateService.ReadRelease(Release(Setup, Portable), new Version(2, 3, 3), portable, "win-x64");

        Assert.True(update.IsUpdateAvailable);
        Assert.Equal(expected, update.Asset?.Name);
        Assert.Equal(portable, update.Asset?.IsPortable);
        Assert.Equal(new string('a', 64), update.Asset?.Sha256);
    }

    [Theory]
    [InlineData(true, Setup)]
    [InlineData(false, Portable)]
    [InlineData(true, "CyberSnap-v2.3.4-Portable-win-arm64.zip")]
    public void KeepsTheReleaseAvailableWithoutDownloadingAnIncompatiblePackage(bool portable, string name)
    {
        var update = UpdateService.ReadRelease(Release(name), new Version(2, 3, 3), portable, "win-x64");

        Assert.True(update.IsUpdateAvailable);
        Assert.Null(update.Asset);
        Assert.EndsWith($"/releases/tag/{Tag}", update.ReleaseUrl);
    }

    [Theory]
    [InlineData("sha256:abc", null, false)]
    [InlineData("sha256:0123456789abcdef", null, false)]
    [InlineData(null, null, false)]
    [InlineData("sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", null, true)]
    [InlineData(null, "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    public void OnlyAValidDigestMakesThePackageDownloadable(
        string? digest, string? legacySha256, bool expectAsset)
    {
        var update = UpdateService.ReadRelease(
            ReleaseWithDigest(Setup, digest, legacySha256), new Version(2, 3, 3), portable: false, "win-x64");

        Assert.True(update.IsUpdateAvailable);
        Assert.Equal(expectAsset, update.Asset is not null);
        if (expectAsset)
            Assert.True(UpdateService.IsValidSha256Hex(update.Asset!.Sha256));
    }

    [Fact]
    public void MatchesAnInstalledVersionWithAnImplicitZeroRevision()
    {
        var update = UpdateService.ReadRelease(Release(Setup), new Version(2, 3, 4), false, "win-x64");

        Assert.False(update.IsUpdateAvailable);
    }

    [Fact]
    public void NotesExcludeTheOtherLanguageAndInstallerInstructions()
    {
        const string notes = """
            ### Highlights
            - **Fast** capture
            <details><summary>More details</summary>
            - Unrelated item
            </details>
            <details open><summary>Español</summary>
            ### Novedades
            - Captura **rápida**
            ### ℹ️ Antes de instalar
            - Instrucciones del instalador
            </details>
            ### ℹ️ Before you install
            - Installer instructions
            """;

        Assert.Equal("Fast capture", UpdateService.PeekReleaseNotes(notes, "en"));
        Assert.Equal("Captura rápida", UpdateService.PeekReleaseNotes(notes, "es-CR"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("es-CR")]
    public void NotesKeepEveryHighlightBeyondTheFirstFour(string language)
    {
        var english = Enumerable.Range(1, 12).Select(i => $"- English change {i}");
        var spanish = Enumerable.Range(1, 12).Select(i => $"- Cambio {i}");
        var notes = "### Highlights\n" + string.Join("\n", english)
            + "\n<details><summary>Español</summary>\n### Novedades\n"
            + string.Join("\n", spanish) + "\n</details>";

        var actual = UpdateService.PeekReleaseNotes(notes, language).Split('\n');

        Assert.Equal(12, actual.Length);
        Assert.Equal(language == "en" ? "English change 12" : "Cambio 12", actual[^1]);
    }

    private static string Release(params string[] names) => JsonSerializer.Serialize(new
    {
        tag_name = Tag,
        assets = names.Select(name => new
        {
            name,
            browser_download_url = $"https://github.com/CyberGems/CyberSnap/releases/download/{Tag}/{name}",
            size = 100,
            digest = $"sha256:{new string('a', 64)}"
        })
    });

    private static string ReleaseWithDigest(string name, string? digest, string? legacySha256) =>
        JsonSerializer.Serialize(new
        {
            tag_name = Tag,
            assets = new[]
            {
                new Dictionary<string, object?>
                {
                    ["name"] = name,
                    ["browser_download_url"] = $"https://github.com/CyberGems/CyberSnap/releases/download/{Tag}/{name}",
                    ["size"] = 100,
                    ["digest"] = digest,
                    ["sha256"] = legacySha256
                }
            }
        });
}
