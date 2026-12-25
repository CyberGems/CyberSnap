using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.Tests;

public class HelpStandardTests
{
    private static readonly string[] ShippedLanguages = ["en", "es", "de", "fr", "it", "pt-BR"];

    private static readonly Dictionary<string, string[]> ExpectedNewLabels = new()
    {
        ["Online documentation"] = ["Online documentation", "Documentación online", "Online-Dokumentation", "Documentation en ligne", "Documentazione online", "Documentação online"],
        ["FAQ"] = ["FAQ", "Preguntas frecuentes", "FAQ", "FAQ", "FAQ", "Perguntas frequentes"],
        ["Changelog"] = ["Changelog", "Registro de cambios", "Änderungsprotokoll", "Journal des modifications", "Registro modifiche", "Registro de alterações"],
        ["Report an issue"] = ["Report an issue", "Reportar un problema", "Ein Problem melden", "Signaler un problème", "Segnala un problema", "Relatar um problema"],
        ["Copy diagnostic info"] = ["Copy diagnostic info", "Copiar info de diagnóstico", "Diagnoseinformationen kopieren", "Copier les informations de diagnostic", "Copia informazioni diagnostiche", "Copiar informações de diagnóstico"],
        ["Official website"] = ["Official website", "Sitio web oficial", "Offizielle Website", "Site officiel", "Sito ufficiale", "Site oficial"],
        ["Keep visible in tray..."] = ["Keep visible in tray...", "Mantener visible en la bandeja...", "Im Infobereich sichtbar halten...", "Rester visible dans la zone de notification...", "Mantieni visibile nell'area di notifica...", "Manter visível na bandeja do sistema..."],
        ["Check for updates..."] = ["Check for updates...", "Buscar actualizaciones...", "Nach Updates suchen...", "Rechercher des mises à jour...", "Controlla aggiornamenti...", "Verificar atualizações..."],
    };

    [Fact]
    public void Tray_and_more_menus_follow_the_suite_order_and_separators()
    {
        string[] expectedOrder =
        [
            "Keyboard shortcuts", "Online documentation", "FAQ", "Changelog", "Report an issue",
            "Copy diagnostic info", "Star on GitHub", "Official website", "Donate",
            "Keep visible in tray...", "Check for updates...", "About CyberSnap..."
        ];
        Assert.Equal(expectedOrder, HelpMenuCatalog.Tray.Select(entry => entry.LabelKey));
        Assert.Equal(
            new[] { false, false, false, false, false, false, true, false, false, true, true, false },
            HelpMenuCatalog.Tray.Select(entry => entry.SeparatorBefore));
        Assert.Equal("Ctrl+/", HelpMenuCatalog.Tray[0].Shortcut);
        Assert.Equal("gem", HelpMenuCatalog.Tray.Single(entry => entry.Action == HelpMenuAction.OfficialWebsite).IconId);
        Assert.Equal("heart", HelpMenuCatalog.Tray.Single(entry => entry.Action == HelpMenuAction.Donate).IconId);

        var more = HelpMenuCatalog.More;
        Assert.DoesNotContain(more, entry => entry.Action == HelpMenuAction.Donate);
        Assert.Equal(
            HelpMenuCatalog.Tray.Where(entry => entry.Action != HelpMenuAction.Donate).Select(entry => entry.LabelKey),
            more.Select(entry => entry.LabelKey));
        Assert.All(HelpMenuCatalog.Tray, entry => Assert.True(FluentIcons.HasIcon(entry.IconId), entry.IconId));
    }

    [Fact]
    public void Canonical_help_labels_exist_in_all_six_catalogs()
    {
        Assert.Equal(6, ShippedLanguages.Length);
        foreach (var (key, translations) in ExpectedNewLabels)
        {
            for (int index = 0; index < ShippedLanguages.Length; index++)
            {
                string language = ShippedLanguages[index];
                Assert.Equal(translations[index], LocalizationService.Translate(language, key));
            }
        }

        foreach (string language in ShippedLanguages)
        {
            Assert.False(string.IsNullOrWhiteSpace(LocalizationService.Translate(language, "Help")));
            foreach (var entry in HelpMenuCatalog.Tray)
                Assert.False(string.IsNullOrWhiteSpace(LocalizationService.Translate(language, entry.LabelKey)),
                    $"{entry.LabelKey} ({language})");
        }
    }

    [Fact]
    public void Help_destinations_match_the_suite_standard()
    {
        Assert.Equal("https://github.com/CyberGems/CyberSnap/wiki", WikiLinks.HomeUrl);
        Assert.Equal("https://github.com/CyberGems/CyberSnap/wiki/FAQ", WikiLinks.BaseUrl + WikiLinks.FaqPage);
        Assert.Equal("https://github.com/CyberGems/CyberSnap/blob/main/CHANGELOG.md", WikiLinks.ChangelogUrl);
        Assert.Equal("https://github.com/CyberGems/CyberSnap/issues", WikiLinks.IssuesUrl);
        Assert.Equal("https://cybergems.org", WikiLinks.HomepageUrl);
        Assert.Equal("https://github.com/CyberGems/CyberSnap#%EF%B8%8F-donate", DonationLinks.ReadmeUrl);
    }

    [Fact]
    public void Diagnostic_report_describes_the_requested_profile()
    {
        var settings = new AppSettings
        {
            InterfaceLanguage = "de",
            AutoCheckForUpdates = true,
            ShowSuiteRecommendations = false,
        };

        string report = DiagnosticReportService.Build(settings);

        Assert.StartsWith("CyberSnap diagnostic report", report);
        Assert.Contains("- Version: ", report);
        Assert.Contains("- Language: de (resolved ", report);
        Assert.Contains("- Check for updates on startup: on", report);
        Assert.Contains("- Suite suggestions: off", report);
        Assert.Contains("- Runtime: ", report);
        Assert.Contains("- Local time: ", report);
    }
}
