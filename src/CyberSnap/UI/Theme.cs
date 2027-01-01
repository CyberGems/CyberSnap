using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace CyberSnap.UI;

// Centralized theme colors.
public static class Theme
{
    public static bool IsDark { get; private set; } = true;

    // Grayscale is a *variant* of dark: IsDark stays true (so the ~195 scattered
    // `IsDark ? ...` ternaries across the app keep taking the dark branch), while
    // IsGray redirects backgrounds and neutral chrome toward sober, desaturated greys.
    // Accent tints continue to flow through `TintFace` (with `silver` available for
    // pure monochrome gray).
    public static bool IsGray { get; private set; }
    internal static event Action? ModeChanged;

    // Palette selector: grey takes priority, else the usual dark/light ternary.
    private static Color P(Color gray, Color dark, Color light) => IsGray ? gray : (IsDark ? dark : light);

    // Dark/light pair where the grayscale face keeps the dark value, matching the
    // existing IsDark ternaries these tokens replace.
    private static Color D(Color dark, Color light) => IsDark ? dark : light;

    // Defaults persisted by AppSettings. Const values inline at the call site and
    // do not trigger the theme's static initialization while settings load.
    public const int DefaultToolColorArgb = unchecked((int)0xFF0088FF);
    public const int DefaultEditorToolColorArgb = unchecked((int)0xFF00FFFF);

    // Backgrounds - Cyberpunk deep blues (grey: neutral charcoals)
    public static Color BgPrimary => P(C(22, 24, 27), C(13, 15, 23), C(223, 226, 234));
    public static Color BgSecondary => P(C(29, 32, 35), C(18, 20, 31), C(230, 233, 241));
    public static Color BgElevated => P(C(36, 39, 43), C(23, 26, 40), C(236, 239, 246));
    public static Color BgHover => P(C(46, 50, 55), C(33, 38, 58), C(214, 218, 229));
    public static Color BgCard => P(C(36, 39, 43), C(23, 26, 40), C(236, 239, 246));
    public static Color BgOverlay => IsDark ? CA(0, 0, 0, 160) : CA(0, 0, 0, 100);
    public static Color Transparent => CA(0, 0, 0, 0);

    // Text
    public static Color TextPrimary => P(C(232, 234, 236), C(230, 240, 255), C(26, 26, 26));
    public static Color TextSecondary => P(C(166, 171, 178), C(160, 180, 210), C(96, 96, 96));
    // Muted captions must stay at 4.5:1 or better on primary, card and input surfaces.
    public static Color TextMuted => P(C(140, 146, 154), C(120, 138, 166), C(90, 92, 100));

    // Dev build tray badge: fixed technical marker with theme-aware header contrast.
    public static Color DevBadgeDot => C(255, 183, 77);
    public static Color DevBadgeHalo => C(11, 18, 32);
    public static Color DevBadgeText => IsDark ? C(255, 183, 77) : C(180, 83, 9);
    public static Color DevBadgeBorder => IsDark ? CA(255, 183, 77, 102) : CA(180, 83, 9, 90);

    // Borders
    // The dark face's hairline is the accent at low alpha, so it follows the tint
    // too; the gray and light faces keep their neutral edges.
    public static Color Border => !IsGray && IsDark ? WithAlpha(_tint.Dark, 60) : P(CA(255, 255, 255, 26), CA(0, 255, 255, 60), CA(0, 0, 0, 22));
    public static Color BorderSubtle => !IsGray && IsDark ? WithAlpha(_tint.Dark, 30) : P(CA(255, 255, 255, 16), CA(0, 255, 255, 30), CA(0, 0, 0, 14));
    // Hover hairline for inputs and combo boxes: a soft light edge on the dark
    // faces, a soft dark one on the light face.
    public static Color HoverBorder => IsDark ? CA(255, 255, 255, 53) : CA(0, 0, 0, 36);

    // Shared stroke: the one white outline used on preview, toast, buttons, cards
    public static Color Stroke => IsDark ? CA(255, 255, 255, 0xCC) : CA(0, 0, 0, 0x40);
    public const double StrokeThickness = 1.5;
    public static SolidColorBrush StrokeBrush() => Brush(Stroke);

    // Accent (signature cyan by default; other tints opt in, including on gray)
    // The active tint supplies the accent on every face (including gray, where users
    // can pick the `silver` tint for monochrome chrome). `Accent`, `AccentSubtle`
    // and `AccentHover` derive from `TintFace` so every theme-aware consumer follows.
    private static Tints.Tint _tint = Tints.All[0];
    private static Color TintFace => IsDark ? _tint.Dark : _tint.Light;
    public static Color Accent => TintFace;
    /// <summary>Signature brand cyan (theme-aware) reserved for app identity elements such as the About logo glow.</summary>
    public static Color BrandAccent => IsDark ? Tints.All[0].Dark : Tints.All[0].Light;
    public static BrandPalette BrandPalette => BrandPalettes.Resolve(IsDark, IsGray, _tint.Id);
    public static Color BrandBase => BrandPalette.Base;
    public static Color BrandMid => BrandPalette.Mid;
    public static Color BrandBright => BrandPalette.Bright;
    public static Color BrandLine => BrandPalette.Line;
    public static Color BrandTab => BrandPalette.Tab;
    public static Color BrandIconAccent => BrandPalettes.ResolveIconAccent(IsDark, IsGray, BrandPalette);
    public static Color BrandWordmarkSuffix => BrandPalettes.ResolveWordmarkSuffix(BrandBright, TextPrimary);
    /// <summary>Text on <see cref="Accent"/> fills. Dark accents use dark ink; pale-face tints use white.</summary>
    public static Color AccentForeground => IsDark ? _tint.DarkInk : _tint.LightInk;
    public static Color AccentSubtle => WithAlpha(TintFace, IsGray ? (byte)22 : (byte)(IsDark ? 20 : 18));
    public static Color AccentHover => WithAlpha(TintFace, IsGray ? (byte)44 : (byte)(IsDark ? 40 : 28));
    /// <summary>Opaque primary-button hover fill; the label ink stays readable on every tint.</summary>
    public static Color AccentPrimaryHover => AccentPrimaryHoverFor(TintFace, IsDark);
    /// <summary>Opaque primary-button pressed fill, one step past the hover state.</summary>
    public static Color AccentPrimaryPressed => AccentPrimaryPressedFor(TintFace, IsDark);
    internal static Color AccentPrimaryHoverFor(Color face, bool isDark) =>
        Mix(face, isDark ? C(255, 255, 255) : C(0, 0, 0), isDark ? 0.16 : 0.14);
    internal static Color AccentPrimaryPressedFor(Color face, bool isDark) =>
        Mix(face, isDark ? C(255, 255, 255) : C(0, 0, 0), isDark ? 0.30 : 0.26);
    private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
        (byte)Math.Round(from.R + (to.R - from.R) * amount),
        (byte)Math.Round(from.G + (to.G - from.G) * amount),
        (byte)Math.Round(from.B + (to.B - from.B) * amount));

    /// <summary>Which tint the user picked.</summary>
    public static string TintId => _tint.Id;

    /// <summary>
    /// Sets the accent tint and refreshes every live face. An unknown id falls
    /// back to the signature cyan, so a hand-edited settings file cannot leave
    /// the app without an accent.
    /// </summary>
    public static void SetTint(string? tintId)
    {
        var resolved = Tints.Resolve(tintId);
        var changed = !string.Equals(_tint.Id, resolved.Id, StringComparison.OrdinalIgnoreCase);
        _tint = resolved;
        if (changed) ModeChanged?.Invoke();
    }

    // Semantic ink. The light face used to carry the Windows palette here too:
    // #C42B1C measured 4.37:1 and #059669 only 2.91:1 on BgPrimary, so both are
    // darkened to clear 4.5:1 while staying recognisably red and green.
    private static Color DangerInk => C(189, 41, 27);
    private static Color SuccessInk => C(19, 114, 54);
    /// <summary>The semantic ink a face paints, exposed for the guard in the test project.</summary>
    internal static Color SemanticInk(bool isDark, bool isSuccess) =>
        isSuccess ? (isDark ? C(52, 211, 153) : SuccessInk)
                  : (isDark ? C(255, 70, 100) : DangerInk);
    public static Color DangerHover => IsDark ? CA(255, 0, 85, 210) : CA(DangerInk.R, DangerInk.G, DangerInk.B, 225);
    // Danger family shared by destructive actions (delete buttons, warning chips).
    public static Color Danger => IsDark ? C(248, 113, 113) : DangerInk;
    public static Color DangerSubtle => IsDark ? CA(220, 38, 38, 85) : CA(220, 38, 38, 24);
    public static Color DangerBorder => IsDark ? CA(239, 68, 68, 136) : CA(185, 28, 28, 72);
    public static Color DangerSubtleHover => IsDark ? CA(185, 28, 28, 112) : CA(185, 28, 28, 36);
    public static Color DangerBorderHover => IsDark ? CA(248, 113, 113, 160) : CA(185, 28, 28, 110);
    // Tray quick-panel exit button hover and press washes.
    public static Color TrayDangerHover => CA(239, 68, 68, 0x15);
    public static Color TrayDangerPressed => CA(239, 68, 68, 0x25);
    // Warning surface, used by notice banners such as the PrtSc hint.
    public static Color WarningSurface => IsDark ? C(36, 32, 14) : C(255, 248, 231);
    public static Color WarningBorder => IsDark ? C(69, 59, 24) : C(240, 214, 160);
    public static Color WarningInk => IsDark ? C(245, 158, 11) : C(180, 83, 9);
    public static Color WarningText => IsDark ? C(255, 255, 255) : C(92, 61, 0);
    public static Color WarningTextMuted => IsDark ? C(255, 223, 185) : C(122, 82, 0);
    // Fixed semantic accents for icons, badges and warning glyphs outside the window palette.
    public static Color WarningAccent => C(245, 158, 11);
    public static Color HotkeyErrorForeground => C(255, 0, 0);
    public static Color StatusDanger => C(239, 68, 68);
    public static Color StatusGreen => C(34, 197, 94);
    public static Color HeartAccent => C(244, 63, 94);
    // Chrome hover (titlebar + floating bars): the glyph brightens to the theme's
    // brightest text in the default dark theme (the suite's whitish standard),
    // while grayscale and light use the active accent tint.
    // The hover tile follows the same split: neutral wash here, accent family
    // elsewhere.
    public static Color ChromeHoverInk => (!IsGray && IsDark) ? TextPrimary : Accent;
    public static Color ChromeHoverTile => (!IsGray && IsDark) ? BgHover : AccentSubtle;

    // Selection
    public static Color SelectionBg => WithAlpha(TintFace, IsGray ? (byte)30 : (IsDark ? (byte)25 : (byte)10));

    // Gallery category accents. Each keeps its semantic hue but is re-toned per
    // face: saturated on dark, darkened on light for contrast, desaturated in gray.
    public static Color GalleryImageAccent => P(C(150, 156, 164), C(100, 180, 255), C(30, 110, 190));
    public static Color GalleryGifAccent => P(C(160, 152, 140), C(255, 180, 60), C(186, 116, 8));
    public static Color GalleryVideoAccent => P(C(160, 148, 158), C(240, 80, 180), C(180, 30, 120));
    public static Color GalleryTextAccent => P(C(148, 158, 158), C(80, 190, 180), C(15, 118, 108));
    public static Color GalleryColorAccent => P(C(154, 160, 140), C(160, 225, 40), C(92, 138, 10));
    public static Color GalleryCodeAccent => P(C(156, 150, 166), C(176, 136, 240), C(110, 70, 190));
    // Selection badge on Gallery cards. The selected fill follows the active tint;
    // the idle ring needs to read on white QR previews and dark screenshots alike.
    public static Color GallerySelectionAccent => Accent;
    public static Color GallerySelectionInk => AccentForeground;
    public static Color GalleryBadgeScrim => IsDark ? CA(12, 12, 14, 170) : CA(255, 255, 255, 235);
    public static Color GalleryBadgeRing => IsDark ? CA(255, 255, 255, 230) : CA(0, 0, 0, 140);
    public static Color GalleryCardMetaText => IsDark ? CA(255, 255, 255, 76) : CA(0, 0, 0, 100);
    public static Color GalleryCardIdle => IsDark ? CA(255, 255, 255, 14) : CA(0, 0, 0, 10);
    public static Color GalleryCardHover => IsDark ? CA(255, 255, 255, 26) : CA(0, 0, 0, 18);
    public static Color GalleryCardFocus => IsDark ? CA(255, 255, 255, 150) : CA(0, 0, 0, 80);
    public static Color GalleryMoreIconShadow => CA(8, 8, 10, 200);
    public static Color GalleryMoreIconStroke => CA(238, 241, 245, 230);
    public static Color GalleryBadgeScrimFallback => CA(12, 12, 14, 175);
    public static Color GalleryBadgeBorder => CA(255, 255, 255, 90);

    // Window chrome
    public static Color TitleBar => P(C(18, 20, 23), C(10, 12, 18), C(220, 223, 232));
    public static Color TitleHover => P(C(30, 32, 35), C(21, 23, 31), C(218, 221, 229));
    public static Color WindowBorder => !IsGray && IsDark ? WithAlpha(_tint.Dark, 75) : P(CA(255, 255, 255, 40), CA(0, 255, 255, 75), CA(0, 0, 0, 20));

    /// <summary>
    /// Accent edge at a custom alpha for the capture widget's border and peek
    /// grip. They sit on the desktop, so they follow the active tint like the
    /// tray menu's <see cref="WindowBorder"/> does; the gray face keeps its
    /// neutral edge. <see cref="AccentEdgeFor"/> holds the rule so the tint
    /// tests can measure it without mutating the global theme.
    /// </summary>
    public static Color AccentEdgeAt(byte alpha) => AccentEdgeFor(TintFace, IsGray, alpha);

    internal static Color AccentEdgeFor(Color face, bool isGray, byte alpha) =>
        isGray ? CA(184, 190, 198, alpha) : WithAlpha(face, alpha);
    public static Color CardBg => P(C(36, 39, 43), C(23, 26, 40), C(236, 239, 246));
    public static Color TabActiveBg => !IsGray && IsDark ? WithAlpha(_tint.Dark, 25) : P(CA(255, 255, 255, 22), CA(0, 255, 255, 25), CA(0, 0, 0, 16));
    public static Color TabHoverBg => P(CA(255, 255, 255, 12), CA(0, 255, 255, 12), CA(0, 0, 0, 10));
    public static Color PreviewStroke => !IsGray && IsDark ? WithAlpha(_tint.Dark, 64) : P(CA(184, 190, 198, 64), CA(0, 255, 255, 64), CA(0, 0, 0, 25));

    // Section icon tints
    public static Color SectionIconBg => !IsGray && IsDark ? WithAlpha(_tint.Dark, 14) : P(CA(255, 255, 255, 14), CA(0, 240, 255, 14), CA(0, 0, 0, 8));
    public static Color SectionIconFg => IsDark ? TintFace : CA(0, 0, 0, 170);

    // Separator
    public static Color Separator => IsDark ? CA(255, 255, 255, 16) : CA(0, 0, 0, 10);

    // Suite-standard "saved" confirmation (settings footer pill + separator pulse).
    // Emerald: lighter on dark themes for glow contrast, deeper on light for legibility.
    public static Color Success => P(C(52, 211, 153), C(52, 211, 153), SuccessInk);
    // Quiet update shortcuts, shared by the widget and tray menu. The suite standard wants the
    // bar's accent here, not the green "saved" state: a pending update is a notice, and green
    // already means "everything went well" everywhere else in this app.
    public static Color UpdateButtonBg => WithAlpha(Accent, 26);
    public static Color UpdateButtonHover => WithAlpha(Accent, 56);
    public static Color UpdateButtonPressed => WithAlpha(Accent, 77);
    public static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    // Settings sidebar close button, matching CyberLauncher's CERRAR: darker fill,
    // hairline border, slightly brighter on hover. Light theme flips to soft gray.
    public static Color CloseButtonBg => P(CA(0, 0, 0, 77), CA(0, 0, 0, 77), CA(0, 0, 0, 18));
    public static Color CloseButtonBorder => P(CA(255, 255, 255, 26), CA(255, 255, 255, 26), CA(0, 0, 0, 22));
    public static Color CloseButtonBgHover => P(CA(255, 255, 255, 10), CA(255, 255, 255, 10), CA(0, 0, 0, 30));
    public static Color CloseButtonBorderHover => P(CA(255, 255, 255, 38), CA(255, 255, 255, 38), CA(0, 0, 0, 36));

    // Toast shell. Only the default Dark theme (not Grayscale/Light) uses Settings CardBg so
    // notifications match Configuración; gray/light keep the prior island palette.
    public static Color ToastBg => P(C(30, 32, 35), C(23, 26, 40), C(234, 237, 244));
    // Default Dark: muted hairline washed from the active accent into ToastBg. Opaque solid
    // (composites cleanly) but restrained so the padding-ring edge reads elegant, not neon.
    // Gray/Light: translucent active-accent outline used by the shell's 1px border.
    public static Color ToastBorder => ToastBorderFor(Accent, ToastBg, IsGray, IsDark);
    public static Color ToastErrorBackground => D(C(60, 28, 28), C(255, 240, 240));
    public static Color ToastBadgeBackdrop => CA(0, 0, 0, 168);
    internal static Color ToastBorderFor(Color accent, Color toastBg, bool isGray, bool isDark) =>
        !isGray && isDark
            ? Mix(accent, toastBg, 0.66)
            : WithAlpha(accent, 160);

    // Capture chrome: the screenshot overlay, recording controls and floating pickers.
    // These surfaces sit over arbitrary desktop content, so they keep their own
    // contrast curve instead of reusing the window chrome. GDI+ consumers read them
    // through UiChrome, which converts each token to System.Drawing.Color.
    public static Color CaptureWindowBackground => P(C(28, 28, 28), C(28, 28, 28), C(223, 226, 234));
    public static Color CaptureSurfaceBackground => P(C(40, 43, 44), C(40, 43, 44), C(230, 233, 241));
    public static Color CaptureSurfaceElevated => P(C(46, 49, 50), C(46, 49, 50), C(236, 239, 246));
    public static Color CaptureSurfacePill => CaptureSurfaceElevated;
    public static Color CaptureSurfaceBorder => P(CA(255, 255, 255, 26), CA(255, 255, 255, 26), CA(0, 0, 0, 24));
    public static Color CaptureSurfaceBorderStrong => P(CA(255, 255, 255, 38), CA(255, 255, 255, 38), CA(0, 0, 0, 36));
    public static Color CaptureSurfaceBorderSubtle => P(CA(255, 255, 255, 22), CA(255, 255, 255, 22), CA(0, 0, 0, 14));
    public static Color CaptureTextPrimary => P(C(240, 240, 245), C(240, 240, 245), C(24, 24, 24));
    public static Color CaptureTextSecondary => P(C(192, 197, 204), C(192, 197, 204), CA(0, 0, 0, 120));
    public static Color CaptureTextMuted => P(C(120, 130, 146), C(120, 130, 146), C(150, 150, 150));
    public static Color CaptureSurfaceTier1 => P(C(26, 27, 31), C(26, 27, 31), C(228, 231, 238));
    public static Color CaptureSurfaceTier2 => P(C(36, 38, 42), C(36, 38, 42), C(233, 236, 243));
    public static Color CaptureSurfaceTooltip => P(C(30, 33, 34), C(30, 33, 34), C(237, 240, 246));
    public static Color CaptureAccentTier2 => P(C(154, 161, 171), C(61, 109, 245), C(0, 100, 200));
    public static Color CaptureGifAccent => IsGray ? Accent : C(249, 115, 22);
    // Destructive-action accent (cancel/discard) in the capture chrome: the X reads as "not a tool".
    public static Color CaptureDanger => P(C(248, 113, 113), C(248, 113, 113), C(220, 38, 38));
    public static Color CaptureShadow => P(CA(0, 0, 0, 60), CA(0, 0, 0, 60), CA(0, 0, 0, 34));
    public static Color CaptureDimOverlay => P(CA(0, 0, 0, 35), CA(0, 0, 0, 35), CA(0, 0, 0, 18));
    public static Color CaptureSelectionOverlay => P(CA(0, 0, 0, 100), CA(0, 0, 0, 100), CA(0, 0, 0, 72));

    // Overlay chrome drawn over arbitrary screenshot/desktop pixels: shadows and highlights
    // stay neutral on every face, while inactive fills follow the active theme face.
    public static Color OverlayBlack => C(0, 0, 0);
    public static Color OverlayWhite => C(255, 255, 255);
    public static Color AnnotationDarkInk => C(20, 20, 20);
    public static Color CaptureSelectionDim => CA(0, 0, 0, 105);
    public static Color CaptureMarqueeFill => CA(13, 107, 123, 30);
    public static Color CaptureMarqueeBorder => CA(13, 107, 123, 180);
    public static Color CaptureEraserFill => CA(220, 50, 50, 50);
    public static Color CaptureEraserBorder => CA(220, 40, 40, 200);
    public static Color CaptureConfirmInactive => IsDark ? C(74, 80, 86) : C(170, 178, 186);
    public static Color CaptureConfirmSeparator => IsDark ? CA(255, 255, 255, 90) : CA(0, 0, 0, 36);
    public static Color CaptureConfirmNeutral => C(160, 160, 160);
    public static Color CaptureConfirmDone => C(34, 197, 94);
    public static Color CaptureModeImage => C(0, 162, 255);
    public static Color CaptureModeOcr => C(139, 92, 246);
    public static Color CaptureModeVideo => C(239, 68, 68);
    public static Color CaptureModeGif => C(249, 115, 22);
    public static Color CaptureModeScroll => C(6, 182, 212);
    public static Color CaptureModeQr => C(245, 158, 11);
    public static Color CapturePickerHoverWash => IsDark ? CA(255, 255, 255, 45) : CA(0, 0, 0, 35);
    public static Color CaptureToggleTrackOff => IsDark ? C(42, 42, 42) : C(200, 200, 200);
    public static Color CaptureToggleTrackBorderOff => IsDark ? C(68, 68, 68) : C(160, 160, 160);
    public static Color CaptureToggleCheckInk => C(15, 20, 28);
    public static Color CaptureHighlightYellow => C(255, 255, 220);
    public static Color CaptureToolRed => C(255, 0, 0);
    public static Color CaptureToolOrange => C(255, 136, 0);
    public static Color CaptureToolYellow => C(255, 220, 0);
    public static Color CaptureToolGreen => C(0, 200, 0);
    public static Color CaptureToolBlue => C(0, 136, 255);
    public static Color CaptureToolWhite => C(255, 255, 255);
    public static Color CaptureTransKey => C(1, 2, 3);
    public static Color CaptureCyan => C(0, 255, 255);
    public static Color CaptureRecordingDim => CA(0, 0, 0, 80);
    public static Color CaptureRecordingUnderstroke => CA(0, 0, 0, 100);
    public static Color CaptureRecordingDash => CA(255, 255, 255, 220);
    public static Color CaptureBubbleRim => D(CA(235, 235, 240, 210), CA(255, 255, 255, 220));
    public static Color CaptureChipTooltipBackground => D(C(30, 33, 34), C(240, 240, 240));
    public static Color CaptureChipTooltipBorder => D(CA(255, 255, 255, 60), CA(0, 0, 0, 40));
    public static Color CaptureChipTooltipText => D(C(240, 240, 245), C(24, 24, 24));
    public static Color ScrollCaptureDoneAccent => C(189, 112, 17);
    public static Color ScrollCaptureDoneAccentHover => C(212, 130, 24);
    public static Color CaptureButtonTextDark => C(7, 18, 28);
    public static Color CaptureWidgetBackground => IsGray ? BgSecondary : D(C(13, 15, 26), C(223, 226, 234));
    public static Color CaptureWidgetBorderIdle => IsDark ? AccentEdgeAt(32) : CA(0, 0, 0, 22);

    // Standalone ruler chrome, preserving the values calibrated for both screenshot faces.
    public static Color RulerTextFor(bool isDark) => IsGray ? TextPrimary : (isDark ? C(240, 240, 245) : C(24, 24, 24));
    public static Color RulerPillFor(bool isDark) => IsGray ? BgElevated : (isDark ? C(26, 27, 31) : CaptureSurfaceElevated);
    public static Color RulerAccentFor(bool isDark) => IsGray ? Accent : (isDark ? C(0, 200, 215) : C(0, 110, 205));
    public static Color RulerHaloFor(bool isDark) => isDark ? CA(0, 0, 0, 210) : CA(255, 255, 255, 240);

    // Achievements neon rail and medal palette. These content colors identify milestones
    // and medal tiers, with the rail cyan re-toned on the light face for contrast.
    public static Color AchievementRailCyan => IsDark ? C(0, 242, 255) : C(0, 128, 255);
    public static Color AchievementRailPurple => C(139, 92, 246);
    public static Color AchievementRailMagenta => C(236, 72, 153);
    public static Color AchievementRailGrabber => C(234, 253, 255);
    public static Color AchievementRailDim => CA(255, 255, 255, 0x26);
    public static Color AchievementRailChipFallback => CA(255, 255, 255, 0x1F);
    public static Color AchievementStreakCurrent => C(255, 154, 61);
    public static Color AchievementStreakLongest => C(255, 193, 7);
    public static Color AchievementRecordingAccent => C(224, 96, 255);
    public static Color AchievementOcrAccent => C(0, 200, 255);
    public static Color AchievementPickerAccent => C(255, 107, 53);
    public static Color AchievementScanAccent => C(76, 255, 145);
    public static Color AchievementLockBacking => IsDark ? C(27, 31, 39) : C(236, 238, 242);
    public static Color AchievementNewBadgeBackground => C(255, 140, 0);
    public static Color AchievementNewBadgeBorder => C(255, 215, 0);
    public static Color AchievementUltimateAccent => C(64, 224, 208);
    public static Color AchievementStreakTier0 => C(255, 179, 71);
    public static Color AchievementStreakTier1 => C(255, 140, 26);
    public static Color AchievementStreakTier2 => C(255, 87, 34);
    public static Color AchievementStreakTier3 => C(224, 51, 0);
    public static Color AchievementStreakTierDefault => C(255, 215, 0);
    public static Color AchievementCaptureTier1 => C(59, 130, 246);
    public static Color AchievementCaptureTierDefault => C(255, 193, 7);

    // Keycap chrome shared with the in-app HotkeyBadge: faint well plus hairline.
    public static Color KeycapBackground => IsDark ? CA(255, 255, 255, 20) : CA(0, 0, 0, 16);
    public static Color KeycapBorder => IsDark ? CA(255, 255, 255, 41) : CA(0, 0, 0, 32);

    // Recording control bar. The stop/cancel reds stay fixed on every theme so the
    // destructive transport controls keep their meaning over any desktop; the paused
    // shine is the muted slate ring on the mini bar.
    public static Color RecordingStop => C(239, 68, 68);
    public static Color RecordingStopHover => C(255, 96, 100);
    public static Color RecordingCancelHover => C(255, 80, 80);
    public static Color RecordingCancelHoverWash => CA(255, 80, 80, 40);
    public static Color RecordingPausedShine => IsDark ? CA(210, 215, 222, 170) : CA(110, 120, 132, 170);

    // Annotation palette shared by the editor toolbar and color picker. These are content
    // colors (the ink painted onto annotations), so they keep their hue on every face.
    public static Color AnnotationCyan => C(0, 255, 255);
    public static Color AnnotationBlue => C(0, 136, 255);
    public static Color AnnotationPurple => C(168, 85, 247);
    public static Color AnnotationRose => C(255, 45, 85);
    public static Color AnnotationOrange => C(245, 158, 11);
    public static Color AnnotationYellow => C(234, 179, 8);
    public static Color AnnotationGreen => C(34, 197, 94);
    public static Color AnnotationWhite => C(255, 255, 255);
    public static Color AnnotationNavy => C(15, 23, 42);
    public static Color AnnotationPink => C(236, 72, 153);
    public static Color AnnotationSlate => C(148, 163, 184);
    public static Color AnnotationBlack => C(0, 0, 0);
    public static Color AnnotationPlaceholder => CA(180, 180, 180, 120);

    // Cursor artwork creases for the hand/grab cursors.
    public static Color CursorGrabCreaseDark => C(56, 56, 56);
    public static Color CursorGrabCreaseMid => C(120, 120, 120);
    public static Color CursorGrabCreaseLight => C(200, 200, 200);

    // Editor chrome states. WinForms custom controls read these through EditorColors,
    // which converts each token to System.Drawing.Color.
    public static Color EditorCanvasBackground => P(C(16, 17, 20), C(8, 10, 16), C(240, 242, 248));
    public static Color EditorTextDisabled => P(C(132, 138, 146), C(88, 105, 128), C(160, 168, 180));
    public static Color EditorBackgroundDisabled => P(C(22, 24, 27), C(16, 18, 28), C(235, 237, 244));
    public static Color EditorBackgroundPressed => P(C(40, 44, 50), C(44, 50, 74), C(200, 206, 218));
    public static Color EditorBorderDisabled => P(CA(255, 255, 255, 26), CA(255, 255, 255, 26), CA(0, 0, 0, 20));
    public static Color EditorButtonBorder => IsDark ? BorderSubtle : CA(204, 214, 226, 180);
    public static Color EditorBadgeBackground => IsDark ? CA(10, 14, 22, 220) : WithAlpha(BgCard, 235);
    public static Color EditorSwatchOutline => IsDark ? CA(255, 255, 255, 140) : CA(0, 0, 0, 120);
    public static Color EditorSwatchSeparator => IsDark ? CA(255, 255, 255, 100) : CA(0, 0, 0, 100);
    public static Color EditorToggleOff => IsDark ? C(94, 102, 114) : C(170, 176, 186);
    public static Color EditorToggleKnobInk => CA(15, 20, 28, 255);
    public static Color EditorStatusLedHighlight => CA(255, 255, 255, 200);
    public static Color EditorTitleBarCloseInk => C(255, 255, 255);
    public static Color EditorToggleKnob => C(255, 255, 255);

    // Color picker chrome.
    public static Color ColorPickerPanelBackground => P(BgElevated, C(28, 30, 43), C(248, 249, 252));
    public static Color ColorPickerFieldBackground => P(BgSecondary, C(20, 22, 33), C(238, 240, 245));
    public static Color ColorPickerSecondaryButtonBackground => P(BgHover, C(48, 50, 66), C(228, 230, 237));
    public static Color ColorPickerSecondaryButtonBorder => IsDark ? CA(255, 255, 255, 40) : CA(0, 0, 0, 30);
    public static Color ColorPickerUnsetGray => C(128, 128, 128);
    public static Color ColorPickerShadowInk => C(0, 0, 0);
    public static Color ColorPickerAccentHoverInk => IsDark ? C(0, 0, 0) : C(255, 255, 255);

    // Spectrum stops for the custom-color gradient preview in the editor toolbar.
    public static Color SpectrumRed => C(255, 0, 0);
    public static Color SpectrumOrange => C(255, 165, 0);
    public static Color SpectrumYellow => C(255, 255, 0);
    public static Color SpectrumGreen => C(0, 128, 0);
    public static Color SpectrumCyan => C(0, 255, 255);
    public static Color SpectrumBlue => C(0, 0, 255);
    public static Color SpectrumPurple => C(128, 0, 128);

    // Themed dialog chrome shared by the confirm, PDF export, resize and new-canvas dialogs.
    public static Color DialogPanelBackground => D(C(15, 17, 26), C(245, 246, 248));
    public static Color DialogSecondaryButtonBg => D(C(26, 30, 46), C(249, 249, 249));
    public static Color DialogSecondaryButtonBorder => D(CA(255, 255, 255, 32), CA(0, 0, 0, 26));
    public static Color DialogSeparator => D(CA(255, 255, 255, 28), CA(0, 0, 0, 18));
    public static Color DialogDangerAccent => D(C(255, 70, 100), C(189, 41, 27));
    public static Color DialogFieldBorder => D(CA(255, 255, 255, 20), CA(0, 0, 0, 12));
    public static Color DialogCloseIcon => CA(128, 128, 128, 220);
    public static Color DialogValidationError => C(248, 113, 113);
    public static Color DialogPositiveInk => C(46, 204, 113);
    public static Color DialogCautionInk => C(241, 196, 15);
    public static Color PdfExportFieldBackground => D(C(10, 11, 18), C(237, 239, 243));
    public static Color PdfExportTrackOff => D(C(46, 50, 66), C(219, 222, 228));
    public static Color PdfExportBadgeInk => C(15, 30, 46);
    public static Color NewCanvasDialogPanelBackground => D(C(28, 30, 43), C(248, 249, 252));
    public static Color NewCanvasDialogFieldBackground => D(C(20, 22, 33), C(238, 240, 245));
    public static Color NewCanvasDialogSecondaryButtonBg => D(C(48, 50, 66), C(228, 230, 237));
    public static Color NewCanvasDialogSecondaryButtonBorder => D(CA(255, 255, 255, 40), CA(0, 0, 0, 30));
    public static Color ResizeDialogFieldBackground => D(C(22, 26, 38), C(255, 255, 255));
    public static Color ResizeDialogTrackOff => D(C(48, 54, 74), C(206, 210, 220));

    // Preview, widget, OCR and small settings surfaces.
    public static Color ContentPreviewBackground => C(255, 255, 255);
    public static Color ContentPreviewBorder => C(169, 169, 169);
    public static Color PdfPreviewMarginBorder => C(100, 149, 237);
    public static Color WaveformDefaultBar => C(128, 128, 128);
    public static Color PreviewBackgroundDark => C(51, 51, 55);
    public static Color PreviewBackgroundLight => C(234, 237, 245);
    public static Color PreviewTabStripHitArea => CA(13, 15, 23, 1);
    public static Color ColorDetailSwatchBorder => D(CA(255, 255, 255, 64), CA(0, 0, 0, 48));
    public static Color OcrSearchHighlight => CA(255, 224, 0, 86);
    public static Color OcrSearchHighlightActive => CA(255, 224, 0, 145);
    public static Color OcrTranslationShimmer => CA(255, 255, 255, 20);
    public static Color OcrTranslationLoadingOverlay => CA(255, 255, 255, 13);
    public static Color OcrSkeletonStrong => CA(255, 255, 255, 18);
    public static Color OcrSkeletonSoft => CA(255, 255, 255, 14);
    public static Color SettingsRadioInactiveDot => CA(128, 128, 128, 64);
    public static Color SettingsUploadTestImage => C(0, 200, 255);
    public static Color TintSwatchCheckedRing => IsDark ? OverlayWhite : C(26, 26, 26);
    public static Color ToolListIcon => D(CA(255, 255, 255, 225), CA(0, 0, 0, 210));
    public static Color TitleBarPinActive => CA(220, 92, 92, 230);
    public static Color KeycapGlassBackground => CA(0, 0, 0, 89);
    public static Color KeycapGlassBorder => CA(0, 0, 0, 153);
    public static Color MediaVolumeMutedFill => C(104, 104, 104);
    public static Color MediaVolumeMutedBackground => CA(255, 255, 255, 24);
    public static Color MediaVolumeHoverBackground => CA(255, 255, 255, 34);
    public static Color CheckboxTrackOff => C(94, 102, 114);
    public static Color TrayPinCursorStroke => C(17, 24, 39);

    // Video trimmer chrome over the black preview surface.
    public static Color TrimmerHandleMark => CA(0, 0, 0, 51);
    public static Color TrimmerHandleHoverBorder => CA(255, 255, 255, 128);
    public static Color TrimmerHandleDraggingFill => C(255, 255, 255);
    public static Color TrimmerLedHighlight => CA(255, 255, 255, 200);
    public static Color TrimmerProgressOverlay => CA(0, 0, 0, 176);
    public static Color TrimmerCutSegment => CA(211, 47, 47, 153);
    public static Color TrimmerKeepSegment => CA(56, 142, 60, 153);

    public static SolidColorBrush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public static void ApplyTo(System.Windows.ResourceDictionary resources)
    {
        resources["ChromeButtonBackground"] = Brush(BgSecondary);
        resources["ChromeButtonForeground"] = Brush(TextPrimary);
        resources["ChromeButtonBorderBrush"] = Brush(BorderSubtle);
        resources["ChromeButtonHoverBrush"] = Brush(BgHover);
        resources["ChromeTitleHoverBrush"] = Brush(TitleHover);
        resources["ThemeBgHoverBrush"] = Brush(BgHover);
        resources["ChromeButtonPressedBrush"] = Brush(SelectionBg);
        // The dark wash stays on its own red; only the light face moved, because
        // that is where the old value measured under 4.5:1.
        resources["ChromeDangerButtonBackground"] = Brush(IsDark ? CA(196, 43, 28, 42) : CA(189, 41, 27, 24));
        resources["ChromeDangerButtonBorderBrush"] = Brush(IsDark ? CA(196, 43, 28, 92) : CA(189, 41, 27, 72));
        resources["ChromeDangerButtonHoverBackground"] = Brush(IsDark ? CA(196, 43, 28, 76) : CA(189, 41, 27, 36));
        resources["ChromeDangerButtonHoverBorderBrush"] = Brush(IsDark ? C(239, 98, 87) : C(185, 28, 28));
        resources["ChromeDangerButtonHoverForeground"] = Brush(IsDark ? C(255, 154, 146) : C(153, 27, 27));
        resources["ThemeTextPrimaryBrush"] = Brush(TextPrimary);
        resources["ThemeBgPrimaryBrush"] = Brush(BgPrimary);
        resources["ThemeBgSecondaryBrush"] = Brush(BgSecondary);
        resources["ThemeTextSecondaryBrush"] = Brush(TextSecondary);
        resources["ThemeMutedBrush"] = Brush(TextMuted);
        resources["ThemeCardBrush"] = Brush(BgCard);
        resources["ThemeInputBackgroundBrush"] = Brush(BgSecondary);
        resources["ThemeInputBorderBrush"] = Brush(BorderSubtle);
        resources["ThemeHoverBorderBrush"] = Brush(HoverBorder);
        resources["ThemeTabHoverBrush"] = Brush(TabHoverBg);
        resources["ThemeTabActiveBrush"] = Brush(TabActiveBg);
        resources["ThemeWindowBorderBrush"] = Brush(WindowBorder);
        resources["ThemeSeparatorBrush"] = Brush(Separator);
        resources["ThemeAccentColor"] = Accent;
        resources["ThemeOverlayBlackColor"] = OverlayBlack;
        resources["ThemeOverlayWhiteColor"] = OverlayWhite;
        resources["ThemeCheckboxTrackBrush"] = Brush(CheckboxTrackOff);
        resources["ThemeCheckboxThumbBrush"] = Brush(OverlayWhite);
        resources["ThemeHeartAccentBrush"] = Brush(HeartAccent);
        resources["ThemeTrayDangerHoverBrush"] = Brush(TrayDangerHover);
        resources["ThemeTrayDangerPressedBrush"] = Brush(TrayDangerPressed);
        resources["ThemeAccentBrush"] = Brush(Accent);
        resources["ThemeBrandBaseBrush"] = Brush(BrandBase);
        resources["ThemeBrandMidBrush"] = Brush(BrandMid);
        resources["ThemeBrandBrightBrush"] = Brush(BrandBright);
        resources["ThemeBrandLineBrush"] = Brush(BrandLine);
        resources["ThemeBrandTabBrush"] = Brush(BrandTab);
        resources["ThemeBrandIconAccentBrush"] = Brush(BrandIconAccent);
        resources["ThemeBrandWordmarkSuffixBrush"] = Brush(BrandWordmarkSuffix);
        resources["ThemeChromeHoverInkBrush"] = Brush(ChromeHoverInk);
        resources["ThemeAccentForegroundBrush"] = Brush(AccentForeground);
        // Accent-button ink: the accent reads on the dark and grey shells, but on
        // the pale light face it measures under 4.5:1 against its own subtle
        // fill, so the light face uses the primary text ink there.
        resources["ThemeAccentButtonForegroundBrush"] = Brush(IsDark ? Accent : TextPrimary);
        resources["ThemeAccentSubtleBrush"] = Brush(AccentSubtle);
        resources["ThemeAccentHoverBrush"] = Brush(AccentHover);
        resources["ThemeAccentPrimaryHoverBrush"] = Brush(AccentPrimaryHover);
        resources["ThemeAccentPrimaryPressedBrush"] = Brush(AccentPrimaryPressed);
        resources["ThemeTooltipBackgroundBrush"] = Brush(IsDark ? C(20, 20, 20) : C(233, 236, 243));
        resources["ThemeTooltipBorderBrush"] = Brush(IsDark ? CA(255, 255, 255, 26) : CA(0, 0, 0, 16));
        resources["HotkeyBadgeBackgroundBrush"] = Brush(KeycapBackground);
        resources["HotkeyBadgeBorderBrush"] = Brush(KeycapBorder);
        resources["SoundItemCustomSourceBrush"] = Brush(AccentHover);
        resources["ThemeSuccessBrush"] = Brush(Success);
        resources["ThemeDangerBrush"] = Brush(Danger);
        resources["ThemeDangerSubtleBrush"] = Brush(DangerSubtle);
        resources["ThemeDangerBorderBrush"] = Brush(DangerBorder);
        resources["ThemeDangerSubtleHoverBrush"] = Brush(DangerSubtleHover);
        resources["ThemeDangerBorderHoverBrush"] = Brush(DangerBorderHover);
        resources["ThemeWarningSurfaceBrush"] = Brush(WarningSurface);
        resources["ThemeWarningBorderBrush"] = Brush(WarningBorder);
        resources["ThemeWarningInkBrush"] = Brush(WarningInk);
        resources["ThemeWarningTextBrush"] = Brush(WarningText);
        resources["ThemeWarningTextMutedBrush"] = Brush(WarningTextMuted);
        resources["ThemeUpdateButtonBgBrush"] = Brush(UpdateButtonBg);
        resources["ThemeUpdateButtonHoverBrush"] = Brush(UpdateButtonHover);
        resources["ThemeUpdateButtonPressedBrush"] = Brush(UpdateButtonPressed);
        resources["ThemeSavedPulseBrush"] = SavedPulseBrush();
        resources["ThemeCloseButtonBgBrush"] = Brush(CloseButtonBg);
        resources["ThemeCloseButtonBorderBrush"] = Brush(CloseButtonBorder);
        resources["ThemeCloseButtonBgHoverBrush"] = Brush(CloseButtonBgHover);
        resources["ThemeCloseButtonBorderHoverBrush"] = Brush(CloseButtonBorderHover);
        resources["SearchFieldUnderlineMaskBrush"] = SearchFieldUnderlineMask();
    }

    /// <summary>
    /// Opacity mask for the suite search field underline: transparent at both ends,
    /// opaque through the middle, so the accent line fades out instead of stopping.
    /// The mask is a pure alpha shape, not a palette colour, which is why it lives
    /// with the theme instead of as a literal in App.xaml.
    /// </summary>
    public static LinearGradientBrush SearchFieldUnderlineMask()
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0.5),
            EndPoint = new System.Windows.Point(1, 0.5),
        };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.14));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.86));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
        b.Freeze();
        return b;
    }

    /// <summary>Horizontal accent-tinted flash painted over the settings sidebar separator.</summary>
    public static LinearGradientBrush SavedPulseBrush() => SavedPulseBrushFor(Accent);

    internal static LinearGradientBrush SavedPulseBrushFor(Color accent)
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0.5),
            EndPoint = new System.Windows.Point(1, 0.5),
        };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 0.0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(217, accent.R, accent.G, accent.B), 0.5));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1.0));
        b.Freeze();
        return b;
    }

    /// <summary>
    /// Immutable colour snapshot for a single theme, used to paint the theme-selector
    /// mini-previews. Computed off-band so drawing four cards never touches the global
    /// IsDark/IsGray state (which Refresh() drives before every capture).
    /// </summary>
    public readonly record struct ThemePalette(
        Color Background, Color Sidebar, Color Surface, Color Accent, Color TextLine, Color TextMuted,
        Color Danger, Color Success);

    // Pure palette builder: same formulas as the P()-based properties above, but
    // parameterized instead of reading the static IsDark/IsGray. Only the ~5 colours a
    // preview card needs are duplicated here; keep in sync with BgPrimary/BgCard/Accent/
    // TextPrimary/TextSecondary if those change.
    private static ThemePalette Palette(bool isDark, bool isGray)
    {
        Color Pick(Color gray, Color dark, Color light) => isGray ? gray : (isDark ? dark : light);
        return new ThemePalette(
            Background: Pick(C(22, 24, 27), C(13, 15, 23), C(223, 226, 234)),
            Sidebar:    Pick(C(17, 19, 22), C(9, 11, 18), C(229, 232, 240)),
            Surface:    Pick(C(36, 39, 43), C(23, 26, 40), C(236, 239, 246)),
            Accent:     Pick(_tint.Dark, _tint.Dark, _tint.Light),
            TextLine:   Pick(C(232, 234, 236), C(230, 240, 255), C(26, 26, 26)),
            TextMuted:  Pick(C(166, 171, 178), C(160, 180, 210), C(96, 96, 96)),
            Danger:     isDark ? C(255, 70, 100) : DangerInk,
            Success:    isDark ? C(52, 211, 153) : SuccessInk);
    }

    /// <summary>Colour snapshot for a theme mode; System resolves the live OS theme.</summary>
    public static ThemePalette PreviewPalette(Models.AppThemeMode mode) => mode switch
    {
        Models.AppThemeMode.Dark => Palette(isDark: true, isGray: false),
        Models.AppThemeMode.Grayscale => Palette(isDark: true, isGray: true),
        Models.AppThemeMode.Light => Palette(isDark: false, isGray: false),
        _ => Palette(isDark: DetectDarkMode(), isGray: false)   // System
    };

    private static Models.AppThemeMode _forcedMode = Models.AppThemeMode.System;
    private static int _cachedDarkMode = -1; // -1 = uninitialized, 0 = light, 1 = dark

    static Theme()
    {
        try
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category is Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Color)
                {
                    Volatile.Write(ref _cachedDarkMode, -1);
                    Refresh();
                }
            };
        }
        catch { }
    }

    /// <summary>Set the app-wide theme mode and refresh IsDark.</summary>
    public static void SetMode(Models.AppThemeMode mode)
    {
        var previous = (IsDark, IsGray);
        _forcedMode = mode;
        Volatile.Write(ref _cachedDarkMode, -1);
        Refresh();
        if (previous != (IsDark, IsGray))
            ModeChanged?.Invoke();
    }

    public static void Refresh()
    {
        IsGray = _forcedMode == Models.AppThemeMode.Grayscale;
        IsDark = _forcedMode switch
        {
            Models.AppThemeMode.Dark => true,
            Models.AppThemeMode.Grayscale => true,   // grey is a dark variant
            Models.AppThemeMode.Light => false,
            _ => DetectDarkMode()
        };
    }

    private static bool DetectDarkMode()
    {
        int cached = Volatile.Read(ref _cachedDarkMode);
        if (cached != -1) return cached == 1;

        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            bool isDark = val is int i && i == 0;
            Volatile.Write(ref _cachedDarkMode, isDark ? 1 : 0);
            return isDark;
        }
        catch
        {
            Volatile.Write(ref _cachedDarkMode, 1);
            return true;
        }
    }

    private static Color C(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
    private static Color CA(byte r, byte g, byte b, byte a) => Color.FromArgb(a, r, g, b);

    internal static (Color Base, Color Alternate) CheckerboardColors =>
        (P(C(24, 24, 24), C(20, 22, 33), C(245, 246, 250)),
         P(C(33, 33, 33), C(28, 30, 43), C(233, 235, 243)));

    public static System.Windows.Media.Brush CreateCheckerboardBrush()
    {
        var (c1, c2) = CheckerboardColors;

        var brush = new DrawingBrush
        {
            TileMode = TileMode.Tile,
            Viewport = new System.Windows.Rect(0, 0, 32, 32),
            ViewportUnits = BrushMappingMode.Absolute
        };

        var geometryGroup = new GeometryGroup();
        geometryGroup.Children.Add(new RectangleGeometry(new System.Windows.Rect(0, 0, 16, 16)));
        geometryGroup.Children.Add(new RectangleGeometry(new System.Windows.Rect(16, 16, 16, 16)));

        var geometryDrawing = new GeometryDrawing
        {
            Brush = new SolidColorBrush(c2),
            Geometry = geometryGroup
        };

        var backgroundDrawing = new GeometryDrawing
        {
            Brush = new SolidColorBrush(c1),
            Geometry = new RectangleGeometry(new System.Windows.Rect(0, 0, 32, 32))
        };

        var drawingGroup = new DrawingGroup();
        drawingGroup.Children.Add(backgroundDrawing);
        drawingGroup.Children.Add(geometryDrawing);

        brush.Drawing = drawingGroup;
        brush.Freeze();
        return brush;
    }
}
