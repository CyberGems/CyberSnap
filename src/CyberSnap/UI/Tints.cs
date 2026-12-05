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
/// surface of its face, and as a fill behind the face's label ink.
/// <c>TintTests</c> measures every one of them, so a tint can be added or nudged
/// only if it spends that budget.</para>
///
/// <para>Grayscale ignores tints entirely: it is a monochrome variant by
/// definition, and <see cref="Theme"/> keeps redirecting to the silver accent
/// there.</para>
/// </summary>
public static class Tints
{
    public const string DefaultId = "cyan";

    /// <summary>One tint: the fill/text colour for each face plus its label ink.</summary>
    public readonly record struct Tint(string Id, Color Dark, Color Light, Color DarkInk, Color LightInk);

    // Greedy list kept in a fixed order so the picker always reads the same.
    public static readonly Tint[] All =
    [
        Entry("cyan",  0x00, 0xFF, 0xFF, 0x0D, 0x6B, 0x7B),
        Entry("teal",  0x04, 0xA0, 0x8B, 0x09, 0x71, 0x63),
        Entry("blue",  0x31, 0x8F, 0xFA, 0x10, 0x62, 0xC0),
        Entry("violet",0xAF, 0x6D, 0xFB, 0x85, 0x29, 0xEE),
        Entry("green", 0x04, 0xA4, 0x49, 0x09, 0x73, 0x37),
        Entry("amber", 0xC5, 0x7F, 0x05, 0x88, 0x5A, 0x0B),
        Entry("rose",  0xFA, 0x4E, 0x70, 0xC7, 0x10, 0x35),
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
