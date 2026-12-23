using CyberSnap.Helpers;

namespace CyberSnap.UI;

public enum BrandIconKind
{
    Main,
    Settings,
    History,
    Ocr,
    Qr,
    Trimmer,
    Editor,
    Preview,
    Achievements,
    ColorPicker,
}

public enum BrandColorRole
{
    Base,
    IconAccent,
    Line,
}

public readonly record struct BrandMatrix(double M11, double M12, double M21, double M22, double OffsetX, double OffsetY);

public abstract record BrandShape(BrandColorRole Role);
public sealed record BrandRectShape(BrandColorRole Role, double X, double Y, double Width, double Height, double Rx, double Ry, BrandMatrix? Transform = null) : BrandShape(Role);
public sealed record BrandPathShape(BrandColorRole Role, string Data) : BrandShape(Role);
public sealed record BrandPolygonShape(BrandColorRole Role, (double X, double Y)[] Points) : BrandShape(Role);
public sealed record BrandEllipseShape(BrandColorRole Role, double Cx, double Cy, double Rx, double Ry) : BrandShape(Role);

/// <summary>
/// Canonical vector artwork extracted verbatim from _Branding/svg/cybersnap*.svg.
/// </summary>
public static class BrandIconArtwork
{
    public const double ViewBoxSize = 2484.0;
    public const double Padding = 80.0;
    public const double CanvasSize = ViewBoxSize + Padding * 2.0;

    public static BrandIconKind FromWindowIconKind(WindowIconKind kind) => kind switch
    {
        WindowIconKind.Main => BrandIconKind.Main,
        WindowIconKind.About => BrandIconKind.Main,
        WindowIconKind.Settings => BrandIconKind.Settings,
        WindowIconKind.History => BrandIconKind.History,
        WindowIconKind.Ocr => BrandIconKind.Ocr,
        WindowIconKind.Qr => BrandIconKind.Qr,
        WindowIconKind.Trimmer => BrandIconKind.Trimmer,
        WindowIconKind.Editor => BrandIconKind.Editor,
        WindowIconKind.Preview => BrandIconKind.Preview,
        WindowIconKind.Achievements => BrandIconKind.Achievements,
        _ => BrandIconKind.Main,
    };

    public static IReadOnlyList<BrandShape> GetShapes(BrandIconKind kind) => kind switch
    {
        BrandIconKind.Main => MainShapes,
        BrandIconKind.Settings => SettingsShapes,
        BrandIconKind.History => HistoryShapes,
        BrandIconKind.Ocr => OcrShapes,
        BrandIconKind.Qr => QrShapes,
        BrandIconKind.Trimmer => TrimmerShapes,
        BrandIconKind.Editor => EditorShapes,
        BrandIconKind.Preview => PreviewShapes,
        BrandIconKind.Achievements => AchievementsShapes,
        BrandIconKind.ColorPicker => ColorPickerShapes,
        _ => MainShapes,
    };

    // Source: _Branding/svg/cybersnap.svg
    private static readonly BrandShape[] MainShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M1309 1054c51,20 92,62 110,114l409 0c19,0 35,16 35,35 0,23 0,46 0,69 0,19 -16,35 -35,35l-413 0c-20,47 -58,85 -106,104 0,0 0,1 0,2l0 414c0,20 -16,36 -35,36l-69 0c-19,0 -35,-16 -35,-36l0 -414c0,0 0,-1 0,-1 -49,-19 -88,-57 -109,-105l-410 0c-20,0 -36,-16 -36,-35l0 -69c0,-19 16,-35 36,-35l406 0c19,-53 60,-96 113,-116l0 -410c0,-19 16,-35 35,-35l69 0c19,0 35,16 35,35l0 412zm-70 105c42,0 76,34 76,76 0,42 -34,75 -76,75 -41,0 -75,-33 -75,-75 0,-42 34,-76 75,-76z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 302c127,1 224,0 353,0l-1 -194c-148,0 -293,0 -442,0 -141,4 -234,113 -234,254l0 419 195 1c0,-119 0,-238 0,-357 6,-77 52,-120 129,-123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 108.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 692.382)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2181c127,-1 224,0 353,0l-1 194c-148,0 -293,1 -442,0 -133,-2 -234,-122 -234,-254l0 -419 195 0c0,119 0,238 0,357 6,76 52,119 129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2181.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1790.74)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 302c-126,1 -224,0 -352,0l0 -194c149,0 294,0 442,0 136,-7 235,122 235,254l-1 419 -194 1c0,-119 0,-238 -1,-357 -6,-77 -51,-120 -129,-123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 108.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 692.382)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2181c-126,-1 -224,0 -352,0l0 194c149,0 294,1 442,0 137,-2 235,-122 235,-254l-1 -419 -194 0c0,119 0,238 -1,357 -6,76 -51,119 -129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2181.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1790.74)),
    ];

    // Source: _Branding/svg/cybersnap_configuration.svg
    private static readonly BrandShape[] SettingsShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M1080 600c-19,6 -137,56 -165,67 -41,18 -36,31 -18,73 12,27 22,55 34,82 17,40 17,32 -25,70 -9,8 -19,18 -28,28 -5,6 -8,10 -13,16 -5,5 -9,11 -20,9 -8,-1 -102,-41 -123,-49 -52,-22 -51,6 -82,79 -11,27 -22,54 -34,82 -16,39 -22,53 21,70 27,11 54,22 82,34 73,32 35,2 46,124 2,26 0,28 -21,36 -27,11 -55,23 -82,34 -24,11 -68,19 -56,56 3,12 11,28 16,41l51 123c18,43 37,32 74,17 28,-12 54,-23 82,-34 33,-14 32,-17 55,9l43 44c36,30 27,27 8,75l-34 82c-7,16 -13,31 1,45 10,10 138,60 161,70 13,6 29,15 45,10 16,-4 19,-16 26,-32 11,-27 22,-55 34,-82 21,-52 8,-46 68,-44 74,2 78,-14 92,21 11,28 22,55 33,82 11,25 19,67 57,54 41,-14 116,-49 164,-67 41,-17 31,-37 16,-72 -12,-27 -23,-55 -34,-82 -18,-44 -15,-33 24,-70l42 -43c4,-6 8,-12 19,-10 8,0 103,41 123,50 53,23 55,-13 82,-80 12,-27 23,-54 34,-81 17,-41 22,-53 -21,-71 -144,-62 -129,-38 -126,-101 0,-19 0,-38 -1,-57 -2,-27 -2,-27 20,-36 27,-11 55,-23 82,-34 25,-11 68,-19 57,-56 -4,-12 -12,-28 -17,-40l-51 -124c-18,-42 -34,-33 -71,-18 -27,12 -54,23 -82,34 -12,5 -30,17 -42,8 -3,-2 -40,-45 -57,-59 -38,-31 -32,-19 7,-115 6,-14 11,-26 16,-40 7,-16 15,-30 2,-46 -9,-12 -137,-61 -161,-71 -11,-4 -29,-14 -43,-12 -17,4 -22,16 -28,31l-51 122c-8,13 -31,7 -49,6 -78,-3 -80,15 -94,-18 -11,-28 -22,-55 -33,-82 -11,-25 -20,-69 -55,-58z"),
        new BrandPathShape(BrandColorRole.Base, "M1205 963c151,-17 268,94 284,224 17,139 -82,267 -224,285 -150,19 -268,-95 -284,-224 -19,-151 95,-269 224,-285z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 294c127,0 224,0 353,0l-1 -195c-148,1 -293,0 -442,0 -141,4 -234,114 -234,254l0 420 195 0c0,-119 0,-238 0,-357 6,-77 52,-120 129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 99.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 683.673)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2172c127,0 224,0 353,0l-1 194c-148,0 -293,1 -442,0 -133,-1 -234,-121 -234,-254l0 -419 195 0c0,119 0,238 0,357 6,76 52,119 129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2172.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1782.03)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 294c-126,0 -224,0 -352,0l0 -195c149,1 294,0 442,0 136,-7 235,122 235,254l-1 420 -194 0c0,-119 0,-238 -1,-357 -6,-77 -51,-120 -129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 99.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 683.673)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2172c-126,0 -224,0 -352,0l0 194c149,0 294,1 442,0 137,-2 235,-121 235,-254l-1 -419 -194 0c0,119 0,238 -1,357 -6,76 -51,119 -129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2172.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1782.03)),
    ];

    // Source: _Branding/svg/cybersnap_gallery.svg
    private static readonly BrandShape[] HistoryShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M1492 549c-79,13 -125,76 -114,143 11,64 70,118 150,108 65,-8 123,-68 112,-144 -9,-62 -73,-119 -148,-107z"),
        new BrandPathShape(BrandColorRole.Line, "M1251 1779l260 -3 -469 -776 -15 24 -15 24 -15 24 -15 25 -16 24c-35,56 -71,113 -106,169l-16 25 -15 24 -15 24 -15 25 -16 24c-5,8 -10,16 -15,24 -5,8 -10,17 -15,25 -5,8 -10,16 -15,24 -5,8 -10,16 -15,25 -5,8 -10,16 -15,24 -5,8 -10,17 -15,25 -5,8 -10,16 -15,24 -5,9 -10,17 -15,25 -5,8 -10,16 -15,25 -5,8 -10,16 -15,24 -5,9 -10,17 -15,25 -5,9 -10,17 -15,25 -5,8 -10,17 -15,25 -4,8 -9,17 -14,25 -5,8 -10,17 -15,25l227 -1 465 -2zm260 -3l-469 -776 -15 24 -15 24 -15 24 -15 25 -16 24c-35,56 -71,113 -106,169l-16 25 -15 24 -15 24 -15 25 -16 24c-5,8 -10,16 -15,24 -5,8 -10,17 -15,25 -5,8 -10,16 -15,24 -5,8 -10,16 -15,25 -5,8 -10,16 -15,24 -5,8 -10,17 -15,25 -5,8 -10,16 -15,24 -5,9 -10,17 -15,25 -5,8 -10,16 -15,25 -5,8 -10,16 -15,24 -5,9 -10,17 -15,25 -5,9 -10,17 -15,25 -5,8 -10,17 -15,25 -4,8 -9,17 -14,25 -5,8 -10,17 -15,25l227 -1 465 -2 260 -3zm0 38c-242,3 -483,4 -725,5l-226 1c-6,0 -13,-2 -18,-8 -12,-13 -14,-37 -4,-53 114,-197 234,-387 353,-576 43,-67 85,-135 131,-208l0 0c1,-1 2,-3 3,-4 12,-14 29,-12 39,4l468 775c4,7 7,16 7,26 0,21 -13,38 -28,38zm0 20c-121,2 -242,3 -363,4 -120,0 -241,1 -362,2l-225 1 0 0c-6,0 -12,-1 -19,-4 0,0 0,0 -1,0 -5,-3 -10,-6 -14,-11 -9,-10 -14,-24 -15,-38 -1,-13 2,-28 9,-40 114,-196 234,-386 353,-576l0 0c22,-34 43,-68 65,-102 19,-31 40,-65 66,-106 0,-1 1,-1 1,-2 1,-1 1,-1 1,-2 1,-1 2,-2 3,-3 3,-3 7,-6 10,-9 9,-5 18,-7 27,-7 9,1 17,5 24,12 4,3 7,7 10,11l0 0 0 0 468 775c3,5 6,11 7,17 2,6 3,13 3,20 0,15 -5,29 -12,39 -9,12 -22,19 -36,19zm-260 -55l260 -3 -469 -776c-161,259 -327,514 -483,782l227 -1 465 -2zm0 0l260 -3 -469 -776c-161,259 -327,514 -483,782l227 -1 465 -2zm260 35c-242,3 -483,4 -725,5l-226 1c-6,0 -13,-2 -18,-8 -12,-13 -14,-37 -4,-53 114,-197 234,-387 353,-576 43,-67 85,-135 131,-208l0 0c1,-1 2,-3 3,-4 12,-14 29,-12 39,4l468 775c4,7 7,16 7,26 0,21 -13,38 -28,38z"),
        new BrandPathShape(BrandColorRole.Line, "M1690 1792l227 -2 -407 -577 -14 18 -13 18 -13 18 -13 18 -13 18c-31,42 -62,84 -93,126l-13 18 -14 18 -13 18 -13 18 -13 18c-5,6 -9,12 -13,19 -5,6 -9,12 -14,18 -4,6 -8,12 -13,18 -4,6 -9,12 -13,18 -4,6 -9,12 -13,18 -4,6 -9,12 -13,19 -4,6 -9,12 -13,18 -4,6 -9,12 -13,18 -4,6 -9,12 -13,19 -4,6 -9,12 -13,18 -4,6 -9,12 -13,18 -4,7 -8,13 -13,19 -4,6 -8,12 -13,18 -4,7 -8,13 -12,19 -5,6 -9,12 -13,19l197 -1 403 -2zm227 -2l-407 -577 -14 18 -13 18 -13 18 -13 18 -13 18c-31,42 -62,84 -93,126l-13 18 -14 18 -13 18 -13 18 -13 18c-5,6 -9,12 -13,19 -5,6 -9,12 -14,18 -4,6 -8,12 -13,18 -4,6 -9,12 -13,18 -4,6 -9,12 -13,18 -4,6 -9,12 -13,19 -4,6 -9,12 -13,18 -4,6 -9,12 -13,18 -4,6 -9,12 -13,19 -4,6 -9,12 -13,18 -4,6 -9,12 -13,18 -4,7 -8,13 -13,19 -4,6 -8,12 -13,18 -4,7 -8,13 -12,19 -5,6 -9,12 -13,19l197 -1 403 -2 227 -2zm0 28c-211,2 -420,3 -630,4l-196 1c-6,0 -12,-2 -16,-6 -10,-10 -12,-27 -4,-40 100,-146 204,-287 307,-428 37,-50 74,-100 113,-154l1 0c0,-1 1,-3 2,-4 11,-10 26,-8 34,4l407 576c3,5 6,11 6,19 0,15 -11,28 -24,28zm0 16c-105,1 -210,1 -315,2 -105,0 -210,1 -315,1l-195 1 0 0c-6,1 -11,0 -16,-2 -1,0 -1,-1 -2,-1 -4,-2 -8,-4 -12,-8 -8,-7 -12,-17 -13,-28 -1,-10 1,-21 7,-30 100,-145 204,-287 308,-428l0 0c18,-25 37,-50 55,-76 17,-23 36,-48 58,-79 0,0 1,-1 1,-1 1,-1 1,-1 1,-1 1,-1 2,-2 3,-3 2,-2 5,-5 9,-7 7,-4 15,-5 22,-4 8,0 16,3 22,8 3,2 5,5 8,9l0 0 0 0 406 576c3,4 5,8 7,12 1,5 2,10 2,15 0,11 -4,21 -11,29 -7,9 -18,14 -30,15zm-227 -42l227 -2 -407 -577c-141,192 -285,383 -420,582l197 -1 403 -2zm0 0l227 -2 -407 -577c-141,192 -285,383 -420,582l197 -1 403 -2zm227 26c-211,2 -420,3 -630,4l-196 1c-6,0 -12,-2 -16,-6 -10,-10 -12,-27 -4,-40 100,-146 204,-287 307,-428 37,-50 74,-100 113,-154l1 0c0,-1 1,-3 2,-4 11,-10 26,-8 34,4l407 576c3,5 6,11 6,19 0,15 -11,28 -24,28z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 304c127,1 224,0 353,0l-1 -194c-148,0 -293,-1 -442,0 -141,4 -234,113 -234,254l0 419 195 0c0,-119 0,-238 0,-357 6,-76 52,-119 129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 110.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 694.115)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2183c127,-1 224,0 353,0l-1 194c-148,-1 -293,0 -442,0 -133,-2 -234,-122 -234,-254l0 -419 195 -1c0,119 0,238 0,357 6,77 52,120 129,123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2183.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1792.47)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 304c-126,1 -224,0 -352,0l0 -194c149,0 294,-1 442,0 136,-7 235,121 235,254l-1 419 -194 0c0,-119 0,-238 -1,-357 -6,-76 -51,-119 -129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 110.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 694.115)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2183c-126,-1 -224,0 -352,0l0 194c149,-1 294,0 442,0 137,-3 235,-122 235,-254l-1 -419 -194 -1c0,119 0,238 -1,357 -6,77 -51,120 -129,123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2183.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1792.47)),
    ];

    // Source: _Branding/svg/cybersnap_ocr.svg
    private static readonly BrandShape[] OcrShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M652 733l1162 0 0 134 -1162 0 0 -134zm0 328l1162 0 0 134 -1162 0 0 -134zm0 320l1162 0 0 134 -1162 0 0 -134zm0 320l588 0 0 134 -588 0 0 -134z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 309c127,0 224,0 353,0l-1 -195c-148,1 -293,0 -442,1 -141,4 -234,113 -234,254l0 419 195 0c0,-119 0,-238 0,-357 6,-76 52,-119 129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 115.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 698.96)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2187c127,0 224,0 353,0l-1 195c-148,-1 -293,0 -442,0 -133,-2 -234,-122 -234,-254l0 -420 195 0c0,119 0,238 0,357 6,77 52,120 129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2187.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1797.32)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 309c-126,0 -224,0 -352,0l0 -195c149,1 294,0 442,1 136,-8 235,121 235,254l-1 419 -194 0c0,-119 0,-238 -1,-357 -6,-76 -51,-119 -129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 115.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 698.96)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2187c-126,0 -224,0 -352,0l0 195c149,-1 294,0 442,0 137,-3 235,-122 235,-254l-1 -420 -194 0c0,119 0,238 -1,357 -6,77 -51,120 -129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2187.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1797.32)),
    ];

    // Source: _Branding/svg/cybersnap_qr.svg
    private static readonly BrandShape[] QrShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M1326 1485l0 348c0,15 9,28 19,35 11,8 25,10 42,10l320 0c27,0 53,-14 53,-40l0 -357c0,-26 -26,-40 -53,-40l-320 0c-31,0 -61,13 -61,44z"),
        new BrandPathShape(BrandColorRole.Line, "M1326 682l0 348c0,31 30,45 61,45l320 0c27,0 53,-15 53,-41l0 -356c0,-27 -26,-41 -53,-41l-320 0c-17,0 -31,3 -42,11 -10,6 -19,19 -19,34z"),
        new BrandPathShape(BrandColorRole.Line, "M723 678l0 356c0,26 26,41 53,41l320 0c31,0 60,-14 60,-45l0 -348c0,-31 -29,-45 -60,-45l-320 0c-27,0 -53,14 -53,41z"),
        new BrandPathShape(BrandColorRole.Line, "M723 1481l0 357c0,26 26,40 53,40l320 0c31,0 60,-13 60,-45l0 -348c0,-31 -29,-44 -60,-44l-320 0c-27,0 -53,14 -53,40z"),
        new BrandPathShape(BrandColorRole.Line, "M597 1254c0,30 12,38 41,38l1207 0c54,0 54,-69 0,-69l-1207 0c-22,0 -41,5 -41,31z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 306c127,1 224,0 353,0l-1 -194c-148,0 -293,-1 -442,0 -141,4 -234,113 -234,254l0 419 195 0c0,-119 0,-238 0,-357 6,-76 52,-119 129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 112.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 696.254)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2185c127,-1 224,0 353,0l-1 194c-148,0 -293,0 -442,0 -133,-2 -234,-122 -234,-254l0 -419 195 -1c0,119 0,238 0,357 6,77 52,120 129,123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2185.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1794.61)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 306c-126,1 -224,0 -352,0l0 -194c149,0 294,-1 442,0 136,-7 235,122 235,254l-1 419 -194 0c0,-119 0,-238 -1,-357 -6,-76 -51,-119 -129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 112.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 696.254)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2185c-126,-1 -224,0 -352,0l0 194c149,0 294,0 442,0 137,-2 235,-122 235,-254l-1 -419 -194 -1c0,119 0,238 -1,357 -6,77 -51,120 -129,123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2185.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1794.61)),
    ];

    // Source: _Branding/svg/cybersnap_trimmer.svg
    private static readonly BrandShape[] TrimmerShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M860 1669c-87,0 -99,-92 -56,-132 46,-43 128,-9 128,56 0,40 -32,76 -72,76zm-4 -698c-76,0 -96,-88 -57,-128 47,-48 133,-18 133,53 0,39 -37,75 -76,75zm-235 -79c0,53 13,88 34,125 44,76 112,101 195,112 15,2 51,-3 65,-7l55 -25 201 147 -201 148c-5,-4 -1,-1 -9,-6l-40 -17c-68,-17 -124,-11 -184,22 -54,30 -116,106 -116,187 0,76 14,130 67,183 75,75 209,91 290,34 55,-39 99,-93 108,-165 4,-27 3,-34 1,-59 0,-13 -1,-18 -4,-30 -10,-40 -18,-22 48,-71l145 -105c12,-9 18,-15 31,-22l355 256c55,38 110,77 165,116 31,-82 36,-148 -3,-191 -5,-6 -15,-12 -41,-31 -12,-8 -19,-14 -30,-23l-309 -226c7,-9 298,-218 337,-247 10,-7 31,-24 42,-31 35,-48 54,-101 -3,-186l-153 107c-12,9 -22,15 -33,24l-327 235 -235 -167c58,-120 -35,-319 -216,-319 -127,0 -235,105 -235,232z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 306c127,1 224,0 353,0l-1 -194c-148,0 -293,0 -442,0 -141,4 -234,113 -234,254l0 419 195 1c0,-119 0,-238 0,-357 6,-77 52,-120 129,-123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 112.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 696.369)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2185c127,-1 224,0 353,0l-1 194c-148,0 -293,1 -442,0 -133,-2 -234,-122 -234,-254l0 -419 195 -1c0,120 0,239 0,358 6,76 52,119 129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2185.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1794.73)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 306c-126,1 -224,0 -352,0l0 -194c149,0 294,0 442,0 136,-7 235,122 235,254l-1 419 -194 1c0,-119 0,-238 -1,-357 -6,-77 -51,-120 -129,-123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 112.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 696.369)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2185c-126,-1 -224,0 -352,0l0 194c149,0 294,1 442,0 137,-2 235,-122 235,-254l-1 -419 -194 -1c0,120 0,239 -1,358 -6,76 -51,119 -129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2185.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1794.73)),
    ];

    // Source: _Branding/svg/cybersnap_editor.svg
    private static readonly BrandShape[] EditorShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M1374 794l304 305c12,-9 35,-35 47,-46 16,-16 30,-30 46,-46 45,-45 68,-64 68,-135 0,-32 -18,-68 -34,-85l-119 -119c-22,-21 -53,-33 -85,-35l-14 0c-26,2 -51,9 -72,23 -21,13 -73,69 -94,90 -12,12 -39,36 -47,48zm-743 988c0,37 20,59 57,59 13,0 29,-6 40,-9 14,-4 24,-7 38,-11 39,-11 209,-59 235,-70 53,-24 74,-48 113,-87 36,-36 497,-494 506,-507l-304 -305c-14,10 -429,428 -429,429l-24 25c-49,49 -117,108 -140,165 -20,50 -64,206 -82,269 -4,12 -10,28 -10,42z"),
        new BrandPolygonShape(BrandColorRole.Base, new[] { (838.0, 1296.0), (1196.0, 1623.0), (1132.0, 1686.0), (775.0, 1358.0) }),
        new BrandPolygonShape(BrandColorRole.Base, new[] { (1395.0, 767.0), (1709.0, 1082.0), (1649.0, 1142.0), (1335.0, 827.0) }),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 299c127,1 224,0 353,0l-1 -194c-148,0 -293,-1 -442,0 -141,4 -234,113 -234,254l0 419 195 1c0,-120 0,-239 0,-358 6,-76 52,-119 129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 105.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 689.281)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2178c127,-1 224,0 353,0l-1 194c-148,0 -293,0 -442,0 -133,-2 -234,-122 -234,-254l0 -419 195 -1c0,119 0,238 0,357 6,77 52,120 129,123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2178.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1787.64)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 299c-126,1 -224,0 -352,0l0 -194c149,0 294,-1 442,0 136,-7 235,122 235,254l-1 419 -194 1c0,-120 0,-239 -1,-358 -6,-76 -51,-119 -129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 105.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 689.281)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2178c-126,-1 -224,0 -352,0l0 194c149,0 294,0 442,0 137,-2 235,-122 235,-254l-1 -419 -194 -1c0,119 0,238 -1,357 -6,77 -51,120 -129,123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2178.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1787.64)),
    ];

    // Source: _Branding/svg/cybersnap_preview.svg
    private static readonly BrandShape[] PreviewShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M945 1285c0,-55 1,-88 28,-140 9,-17 15,-27 25,-42 15,-20 47,-51 68,-65 118,-79 273,-68 374,31 46,44 85,112 85,179 0,76 -8,119 -53,182 -15,21 -47,51 -68,66 -104,69 -234,69 -338,0 -65,-44 -121,-132 -121,-211zm-403 -23c0,27 2,37 17,59 38,54 82,101 130,147 7,7 11,8 19,15 24,23 71,56 99,74 56,37 117,66 187,89 231,74 468,41 669,-89 59,-38 142,-103 186,-158 25,-32 79,-85 79,-127 0,-49 -27,-75 -62,-117 -6,-7 -11,-12 -16,-19l-33 -36c-108,-103 -193,-160 -341,-213 -149,-53 -327,-49 -480,0 -91,30 -198,86 -268,146 -35,30 -77,65 -107,101 -25,32 -79,86 -79,128z"),
        new BrandPathShape(BrandColorRole.Line, "M1106 1263c0,78 58,136 136,136 68,0 128,-58 128,-136 0,-109 -140,-175 -225,-89 -20,19 -39,51 -39,89z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 303c127,1 224,0 353,0l-1 -194c-148,0 -293,0 -442,0 -141,4 -234,113 -234,254l0 419 195 1c0,-119 0,-238 0,-358 6,-76 52,-119 129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 109.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 693.352)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2182c127,-1 224,0 353,0l-1 194c-148,0 -293,1 -442,0 -133,-2 -234,-122 -234,-254l0 -419 195 -1c0,120 0,239 0,358 6,76 52,119 129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2182.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1791.71)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 303c-126,1 -224,0 -352,0l0 -194c149,0 294,0 442,0 136,-7 235,122 235,254l-1 419 -194 1c0,-119 0,-238 -1,-358 -6,-76 -51,-119 -129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 109.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 693.352)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2182c-126,-1 -224,0 -352,0l0 194c149,0 294,1 442,0 137,-2 235,-122 235,-254l-1 -419 -194 -1c0,120 0,239 -1,358 -6,76 -51,119 -129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2182.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1791.71)),
    ];

    // Source: _Branding/svg/cybersnap_achievements.svg
    private static readonly BrandShape[] AchievementsShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M1001 1030c0,-41 12,-68 34,-93 42,-49 129,-56 182,-8 8,7 10,11 19,17 12,-9 11,-14 38,-31 49,-33 127,-20 163,22 44,51 47,128 -3,177 -22,22 -41,41 -62,62l-93 93c-17,17 -17,22 -46,22 -23,0 -27,-9 -39,-20l-154 -155c-20,-19 -39,-48 -39,-86zm-276 -3c0,103 4,162 49,253 60,119 139,192 256,247 216,101 476,26 619,-165 19,-26 32,-50 47,-80 83,-164 65,-354 -34,-509 -33,-53 -87,-105 -139,-140 -178,-118 -397,-118 -574,0 -30,20 -43,35 -69,55 -12,10 -17,20 -29,32 -10,10 -21,23 -28,34 -16,23 -35,52 -47,77 -23,47 -51,128 -51,196z"),
        new BrandPathShape(BrandColorRole.Line, "M506 1711l274 0 81 261c13,-9 100,-133 120,-160l90 -123c8,-11 25,-29 28,-43 -250,-58 -344,-232 -365,-248 -12,9 -225,303 -228,313z"),
        new BrandPathShape(BrandColorRole.Line, "M1373 1646c3,13 46,69 57,83l148 203c8,11 23,34 33,40 1,-21 79,-242 81,-261l274 0c-5,-16 -175,-239 -199,-274 -6,-9 -22,-33 -29,-39l-52 63c-7,8 -12,12 -19,20 -83,82 -173,137 -294,165z"),
        new BrandEllipseShape(BrandColorRole.Line, 1251.0, 1060.0, 300.0, 285.0),
        new BrandPathShape(BrandColorRole.Base, "M1497 1000c6,-20 -9,-37 -26,-41l-62 -9c-21,-3 -74,-3 -83,-22l-47 -95c-7,-14 -12,-34 -32,-38 -10,-2 -22,1 -28,6 -11,8 -21,31 -27,44 -7,16 -16,31 -22,48l-7 12c-24,45 -19,36 -80,42 -20,2 -40,6 -62,9 -19,2 -35,9 -40,29 -3,13 1,20 6,28 4,7 73,70 87,87 22,27 14,11 8,52l-10 61c-2,10 -2,21 -5,30 -3,12 -3,18 3,28 20,37 52,12 70,3l69 -36c18,-10 27,-17 38,-12l103 55c14,7 31,18 51,0 15,-14 11,-36 6,-57 -2,-8 -3,-23 -5,-32l-11 -59c-1,-12 -7,-18 3,-25 14,-11 24,-23 36,-35 11,-11 24,-23 36,-35 14,-14 27,-23 31,-38z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 306c127,1 224,0 353,0l-1 -194c-148,0 -293,0 -442,0 -141,4 -234,113 -234,254l0 419 195 1c0,-119 0,-238 0,-357 6,-77 52,-120 129,-123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 112.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 696.361)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2185c127,-1 224,0 353,0l-1 194c-148,0 -293,1 -442,0 -133,-2 -234,-122 -234,-254l0 -419 195 -1c0,120 0,239 0,358 6,76 52,119 129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2185.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1794.72)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 306c-126,1 -224,0 -352,0l0 -194c149,0 294,0 442,0 136,-7 235,122 235,254l-1 419 -194 1c0,-119 0,-238 -1,-357 -6,-77 -51,-120 -129,-123z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 112.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 696.361)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2185c-126,-1 -224,0 -352,0l0 194c149,0 294,1 442,0 137,-2 235,-122 235,-254l-1 -419 -194 -1c0,120 0,239 -1,358 -6,76 -51,119 -129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2185.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1794.72)),
    ];

    // Source: _Branding/svg/cybersnap_colorpicker.svg
    private static readonly BrandShape[] ColorPickerShapes =
    [
        new BrandRectShape(BrandColorRole.Base, 0.0, 0.0, 2484.0, 2484.0, 222.0, 243.0, null),
        new BrandPathShape(BrandColorRole.Line, "M641 1716c1,32 -1,35 15,64 31,54 95,62 160,27 33,-17 77,-67 178,-126l76 -39c142,-63 265,-205 372,-308 7,-7 15,-11 18,-21 -14,-3 -136,-109 -145,-117l-138 -125 -15 13c-1,0 -1,1 -2,1 -107,103 -271,245 -339,379 -25,48 -67,102 -109,141l-53 58c-9,13 -19,32 -18,53z"),
        new BrandPathShape(BrandColorRole.Line, "M1407 836c-110,-65 -212,17 -212,83 1,73 23,81 83,134l208 182c47,42 98,92 187,57 44,-18 76,-66 76,-108 0,-33 -15,-52 -28,-73 8,-11 35,-33 48,-45 9,-8 15,-14 24,-22 50,-46 79,-93 78,-166 -1,-95 -98,-185 -203,-184 -76,1 -114,12 -169,58l-92 84z"),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 303c127,0 224,0 353,0l-1 -195c-148,1 -293,0 -442,0 -141,4 -234,114 -234,254l0 420 195 0c0,-119 0,-238 0,-357 6,-76 52,-120 129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 108.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, 1.0, -0.991093, 2.62486e-14, 303.535, 692.734)),
        new BrandPathShape(BrandColorRole.IconAccent, "M433 2181c127,0 224,0 353,0l-1 195c-148,-1 -293,0 -442,-1 -133,-1 -234,-121 -234,-254l0 -419 195 0c0,119 0,238 0,357 6,76 52,120 129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 697.0, 2181.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(2.64845e-14, -1.0, -0.991093, -2.62486e-14, 303.535, 1791.09)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 303c-126,0 -224,0 -352,0l0 -195c149,1 294,0 442,0 136,-7 235,122 235,254l-1 420 -194 0c0,-119 0,-238 -1,-357 -6,-76 -51,-120 -129,-122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 108.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, 1.0, 0.991093, 2.62486e-14, 2182.06, 692.734)),
        new BrandPathShape(BrandColorRole.IconAccent, "M2052 2181c-126,0 -224,0 -352,0l0 195c149,-1 294,0 442,-1 137,-2 235,-121 235,-254l-1 -419 -194 0c0,119 0,238 -1,357 -6,76 -51,120 -129,122z"),
        new BrandRectShape(BrandColorRole.IconAccent, 1613.0, 2181.0, 176.0, 194.0, 88.0, 87.0, null),
        new BrandRectShape(BrandColorRole.IconAccent, 0.0, 0.0, 176.0, 196.0, 88.0, 88.0, new BrandMatrix(-2.64845e-14, -1.0, 0.991093, -2.62486e-14, 2182.06, 1791.09)),
    ];

}
