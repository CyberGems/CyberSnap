using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace CyberSnap.UI;

/// <summary>
/// The accent tints the app can be painted in.
///
/// CyberSnap used to hardcode the signature cyan. A tint is not one colour: the
/// dark face needs a bright value to read on navy, and the pale face needs a
/// darkened one to read on off-white, so each tint carries one entry per face
/// plus the ink its fill must carry.
///
/// <para>The values are not free. Each was picked by starting at the tint's hue
/// and moving lightness until it cleared 4.5:1 both ways: as text on every
/// surface of its dark, gray and light faces, and as a fill behind the face's
/// label ink. <c>TintTests</c> measures every one of them, so a tint can be
/// added or nudged only if it spends that budget.</para>
///
/// <para>Grayscale honours the active tint too, and includes <c>silver</c> for
/// users who want the pure monochrome look.</para>
/// </summary>
public static class Tints
{
    public const string DefaultId = "cyan";

    /// <summary>One tint: the fill/text colour for each face plus its label ink.</summary>
    public readonly record struct Tint(string Id, Color Dark, Color Light, Color DarkInk, Color LightInk);

    // Greedy list kept in a fixed order so the picker always reads the same.
    public static readonly Tint[] All =
    [
        Entry("cyan",   0x00, 0xFF, 0xFF, 0x0D, 0x6B, 0x7B),
        Entry("blue",   0x4C, 0xA0, 0xFF, 0x10, 0x62, 0xC0),
        Entry("violet", 0xBE, 0x83, 0xFC, 0x85, 0x29, 0xEE),
        Entry("pink",   0xF4, 0x72, 0xB6, 0xBE, 0x18, 0x5D),
        Entry("rose",   0xFF, 0x69, 0x87, 0xC7, 0x10, 0x35),
        Entry("red",    0xE0, 0x80, 0x80, 0x7F, 0x1D, 0x1D),
        Entry("coral",  0xFF, 0x7B, 0x54, 0xAC, 0x38, 0x16),
        Entry("amber",  0xDC, 0x91, 0x0E, 0x88, 0x5A, 0x0B),
        Entry("green",  0x1C, 0xB8, 0x5B, 0x09, 0x73, 0x37),
        Entry("silver", 0xB8, 0xBE, 0xC6, 0x4B, 0x55, 0x63),
    ];

    /// <summary>Ink the dark face paints on an accent fill.</summary>
    private static Color DarkInk => Color.FromRgb(0x0B, 0x0E, 0x16);

    /// <summary>Ink the pale face paints on an accent fill.</summary>
    private static Color LightInk => Color.FromRgb(0xFF, 0xFF, 0xFF);

    private static Tint Entry(
        string id,
        byte darkR, byte darkG, byte darkB,
        byte lightR, byte lightG, byte lightB) =>
        new(id,
            Color.FromRgb(darkR, darkG, darkB),
            Color.FromRgb(lightR, lightG, lightB),
            DarkInk,
            LightInk);

    /// <summary>Resolves a stored id; unknown or empty falls back to the default.</summary>
    public static Tint Resolve(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            foreach (var tint in All)
            {
                if (string.Equals(tint.Id, id, StringComparison.OrdinalIgnoreCase))
                    return tint;
            }
        }
        return All[0];
    }

    public static bool IsKnown(string? id) =>
        !string.IsNullOrWhiteSpace(id) &&
        Array.Exists(All, t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
}
