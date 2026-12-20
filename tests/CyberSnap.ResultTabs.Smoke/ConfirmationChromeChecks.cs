using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;
using Forms = System.Windows.Forms;
using Point = System.Drawing.Point;

internal static partial class Program
{
    private static void CheckConfirmationChrome(SettingsService settings, string? renders = null, bool show = false)
    {
        string previous = System.Text.Json.JsonSerializer.Serialize(settings.Settings);
        double previousScale = UiScale.Current;
        try
        {
            foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Light })
            foreach (double scale in new[] { 1.0, 1.4 })
            {
                Theme.SetMode(theme); UiScale.Set(scale);
                using var normal = new Bitmap(44, 24);
                using var layered = new Bitmap(44, 24);
                var drawGrip = typeof(RegionOverlayForm).GetMethod("DrawToolbarGripDots", BindingFlags.Static | BindingFlags.NonPublic)!;
                foreach (var pair in new[] { (normal, CompositingQuality.Default), (layered, CompositingQuality.HighQuality) })
                {
                    using var g = Graphics.FromImage(pair.Item1);
                    g.Clear(UiChrome.SurfaceTier1);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = pair.Item2;
                    drawGrip.Invoke(null, new object[] { g, new Rectangle(0, 0, 44, 24) });
                    Assert(g.CompositingQuality == pair.Item2, "painting a grip preserves the caller's graphics settings");
                }
                Assert(Enumerable.Range(0, 44 * 24).All(i => normal.GetPixel(i % 44, i / 44) == layered.GetPixel(i % 44, i / 44)),
                    "grips have identical pixels on layered and overlay surfaces: " + theme + ", " + scale);
            }
            foreach (string language in new[] { "en", "es" })
            {
                Theme.SetMode(AppThemeMode.Dark); UiScale.Set(1.1);
                settings.Settings.InterfaceLanguage = language;
                settings.Settings.EnabledTools = ToolDef.DefaultEnabledIds();
                settings.Settings.ShowAnnotationToolbar = true;
                settings.Settings.HasSeenQuickStartGuide = true;
                UseTemporaryConfirmationSettings(settings);
                LocalizationService.ApplyCurrentCulture(language);
                using var source = new Bitmap(1000, 800);
                using var overlay = ConfirmationFixture(source, settings, CaptureMode.Rectangle, false, show);
                CheckAnnotationToolbarReshow(overlay, show);
                var host = (Rectangle)Field(overlay, "_annotationToolbarHostRect");
                var toolbar = Field(overlay, "_toolbarForm") as Forms.Form;
                var nativeBounds = toolbar?.Bounds;
                object? surface = toolbar is null ? null : Field(toolbar, "_surface");
                var frameTimes = new List<double>();
                foreach (float amount in new[] { 0f, .25f, .5f, .75f, 1f, .5f, 0f })
                {
                    int version = (int)Field(overlay, "_toolbarRenderVersion");
                    var watch = Stopwatch.StartNew();
                    Call(overlay, "ApplyHistoryUtilitiesReveal", amount);
                    frameTimes.Add(watch.Elapsed.TotalMilliseconds);
                    Assert((Rectangle)Field(overlay, "_annotationToolbarHostRect") == host,
                        "revealing history buttons reserves a stable host rather than resizing it");
                    if (show)
                    {
                        Assert(toolbar!.Bounds == nativeBounds && ReferenceEquals(surface, Field(toolbar, "_surface")),
                            "history frames reuse the same native window and bitmap");
                        Assert((int)Field(overlay, "_toolbarRenderVersion") - version == 1,
                            "a history animation frame presents the toolbar once");
                        if (renders is not null && amount is 0f or .5f or 1f)
                        {
                            System.IO.Directory.CreateDirectory(renders);
                            var dock = (Rectangle)Field(overlay, "_toolbarRect");
                            dock.Offset(overlay.Left - toolbar.Left, overlay.Top - toolbar.Top);
                            using var picture = ((Bitmap)Field(toolbar, "_surface")).Clone(dock, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                            picture.Save(System.IO.Path.Combine(renders, $"annotation-history-{language}-{amount:0.0}.png"));
                        }
                    }
                }
                Console.WriteLine($"History frame time: mean={frameTimes.Average():F2} ms, max={frameTimes.Max():F2} ms, visible={show}");
                var annotations = (List<Annotation>)Field(overlay, "_undoStack");
                annotations.Add(new LineAnnotation(new Point(200, 200), new Point(350, 250), Color.Cyan));
                Call(overlay, "MarkCommittedAnnotationsDirty");
                Call(overlay, "UpdateHistoryUtilitiesVisibility", true);
                Thread.Sleep(220); // A delayed UI frame must catch up by elapsed time.
                Call(overlay, "OnHistoryUtilitiesAnimTick", null!, EventArgs.Empty);
                Assert((float)Field(overlay, "_historyUtilitiesRevealAmt") == 1f
                    && Field(overlay, "_historyUtilitiesAnimTimer") is Forms.Timer { Enabled: false },
                    "history reveal reaches its endpoint after a delayed frame without a long animation tail");
                annotations.Clear();
                Call(overlay, "UpdateHistoryUtilitiesVisibility", true);
                Thread.Sleep(220);
                Call(overlay, "OnHistoryUtilitiesAnimTick", null!, EventArgs.Empty);
                Assert((float)Field(overlay, "_historyUtilitiesRevealAmt") == 0f,
                    "history controls also finish hiding on time");
                CheckSelectionReadoutInteraction(overlay, language, renders, show);
                CheckConfirmationKeycapShape();
                if (!show) continue;

                // Real native popup paths: hover cannot open or dismiss this click-owned menu.
                var options = (Rectangle)Field(overlay, "_confirmOptionsPillRect");
                var center = new Point(options.X + options.Width / 2, options.Y + options.Height / 2);
                OverlayZoomMouse(overlay, "OnMouseMove", center.X, center.Y);
                Thread.Sleep(120);
                OverlayZoomMouse(overlay, "OnMouseMove", center.X, center.Y);
                Assert(Field(overlay, "_toolbarContextMenu") is null, "hovering More does not open confirmation options");
                OverlayZoomMouse(overlay, "OnMouseDown", center.X, center.Y);
                using (var menu = (Forms.ContextMenuStrip)Field(overlay, "_toolbarContextMenu"))
                {
                    Assert(menu.Visible, "clicking More opens confirmation options");
                    Assert(menu.Items.Cast<Forms.ToolStripItem>().All(item => string.IsNullOrEmpty(item.ToolTipText)),
                        "confirmation More rows rely on their labels instead of tooltips");
                    OverlayZoomMouse(overlay, "OnMouseMove", 400, 300);
                    Call(overlay, "HoverHoldTimer_Tick", null!, EventArgs.Empty);
                    Assert(menu.Visible, "moving away from More leaves a clicked menu available for reading");
                    var selected = overlay.ConfirmRect;
                    // Native dismissal precedes delivery of that same mouse-down.
                    menu.Close(Forms.ToolStripDropDownCloseReason.AppClicked);
                    OverlayZoomMouse(overlay, "OnMouseDown", center.X, center.Y);
                    OverlayZoomMouse(overlay, "OnMouseUp", center.X, center.Y);
                    Assert(Field(overlay, "_toolbarContextMenu") is null && overlay.ConfirmRect == selected,
                        "the click that natively dismisses More cannot immediately reopen it");
                    Pump();
                    OverlayZoomMouse(overlay, "OnMouseDown", center.X, center.Y);
                    using var reopened = (Forms.ContextMenuStrip)Field(overlay, "_toolbarContextMenu");
                    Assert(reopened.Visible, "a subsequent More click opens the menu normally");
                    OverlayZoomMouse(overlay, "OnMouseDown", center.X, center.Y);
                    Assert(Field(overlay, "_toolbarContextMenu") is null, "a second direct More click closes the menu without choosing an item");
                    OverlayZoomMouse(overlay, "OnMouseDown", center.X, center.Y);
                    using var outside = (Forms.ContextMenuStrip)Field(overlay, "_toolbarContextMenu");
                    outside.Close(Forms.ToolStripDropDownCloseReason.AppClicked);
                    OverlayZoomMouse(overlay, "OnMouseDown", 20, 20);
                    OverlayZoomMouse(overlay, "OnMouseUp", 20, 20);
                    Assert((bool)Field(overlay, "_isConfirmingSelection") && !(bool)Field(overlay, "_outsideReselectArmed")
                        && overlay.ConfirmRect == selected, "click-away only dismisses More and never retries or redraws the selection");
                }
                Forms.Application.DoEvents(); Pump();
                SetField(overlay, "_toolbarKeyboardFocusId", "confirm:options");
                Call(overlay, "OnKeyDown", new Forms.KeyEventArgs(Forms.Keys.Space));
                Assert(Field(overlay, "_toolbarContextMenu") is Forms.ContextMenuStrip { Visible: true },
                    "Space still opens More after keyboard navigation");
                Call(overlay, "OnKeyDown", new Forms.KeyEventArgs(Forms.Keys.Escape));
                Assert(Field(overlay, "_toolbarContextMenu") is null && (bool)Field(overlay, "_isConfirmingSelection"),
                    "Escape dismisses the clicked menu without canceling the capture");
                Call(overlay, "OnKeyUp", new Forms.KeyEventArgs(Forms.Keys.Space));
                Call(overlay, "ClearToolbarKeyboardFocus");

                // Popups still fit their actual native host when explicitly opened.
                foreach (string popup in new[] { "Color", "Stroke", "Emoji" })
                {
                    string flag = "_" + popup.ToLowerInvariant() + "PickerOpen";
                    SetField(overlay, flag, true);
                    Call(overlay, "UpdateToolbarSurfaceOnly");
                    var bounds = (Rectangle)Call(overlay, "Get" + popup + "PickerBounds")!;
                    bounds.Offset(overlay.Location);
                    Assert(toolbar!.Bounds.Contains(bounds), "annotation popup remains inside the native host: " + popup);
                    SetField(overlay, flag, false);
                }
                Call(overlay, "UpdateToolbarSurfaceOnly");
                CheckCaptureModalTooltips(overlay, language, renders);
                if (renders is not null)
                {
                    System.IO.Directory.CreateDirectory(renders);
                    using var picture = new Bitmap(source.Width, source.Height);
                    overlay.DrawToBitmap(picture, new Rectangle(Point.Empty, picture.Size));
                    picture.Save(System.IO.Path.Combine(renders, "confirm-more-" + language + ".png"));
                }
            }
        }
        finally
        {
            typeof(SettingsService).GetProperty("Settings")!.SetValue(settings, System.Text.Json.JsonSerializer.Deserialize<AppSettings>(previous)!);
            settings.Save(); settings.FlushPendingWrites();
            UiScale.Set(previousScale); Theme.SetMode(AppThemeMode.Dark);
            LocalizationService.ApplyCurrentCulture(settings.Settings.InterfaceLanguage);
        }
    }

    private static void CheckAnnotationToolbarReshow(RegionOverlayForm overlay, bool show)
    {
        var selection = overlay.ConfirmRect;
        var nativeToolbar = show ? (ToolbarForm)Field(overlay, "_toolbarForm") : null;
        uint overlayAffinity = 0, toolbarAffinity = 0;
        if (show)
            Assert(GetWindowDisplayAffinity(overlay.Handle, out overlayAffinity)
                && GetWindowDisplayAffinity(nativeToolbar!.Handle, out toolbarAffinity), "the synthetic confirmation exclusions can be read");
        try
        {
            if (show)
                Assert(SetWindowDisplayAffinity(overlay.Handle, 0) && SetWindowDisplayAffinity(nativeToolbar!.Handle, 0),
                    "the synthetic confirmation windows allow inspection of their presented pixels");
            for (int attempt = 0; attempt < 3; attempt++)
            {
                foreach (bool visible in new[] { false, true })
                {
                    if (show)
                    {
                        var options = (Rectangle)Field(overlay, "_confirmOptionsPillRect");
                        Call(overlay, "OpenConfirmOptionsMenu", new Point(options.Right, options.Top));
                        using var menu = (Forms.ContextMenuStrip)Field(overlay, "_toolbarContextMenu");
                        ConfirmOption(menu, "annotation-toolbar").PerformClick();
                        Forms.Application.DoEvents(); Pump();
                    }
                    else Call(overlay, "ToggleAnnotationToolbar");
                    Assert((bool)Field(overlay, "_showAnnotationToolbar") == visible && overlay.ConfirmRect == selection,
                        "annotation visibility can be toggled repeatedly without moving the selection");
                    if (show)
                    {
                        var toolbar = (ToolbarForm)Field(overlay, "_toolbarForm");
                        Assert(toolbar.Visible == visible, "the native annotation window follows its visibility setting");
                        if (visible)
                        {
                            var dock = (Rectangle)Field(overlay, "_toolbarRect");
                            var pixel = new Point(overlay.Left + dock.Left + dock.Width / 2 - toolbar.Left,
                                overlay.Top + dock.Top + dock.Height / 2 - toolbar.Top);
                            Assert(toolbar.SurfaceAlpha == 255 && ((Bitmap)Field(toolbar, "_surface")).GetPixel(pixel.X, pixel.Y).A > 0,
                                "showing annotations immediately restores an opaque, painted toolbar without a frame drag");
                            var screenPoint = new Point(overlay.Left + dock.Left + 10, overlay.Top + dock.Top + 10);
                            var expected = ((Bitmap)Field(toolbar, "_surface")).GetPixel(screenPoint.X - toolbar.Left, screenPoint.Y - toolbar.Top);
                            using var snapshot = new Bitmap(1, 1);
                            Color actual;
                            var deadline = DateTime.UtcNow.AddSeconds(1);
                            do
                            {
                                Forms.Application.DoEvents(); Pump();
                                System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(FlushZoomTransitionComposition());
                                using (var graphics = Graphics.FromImage(snapshot))
                                    graphics.CopyFromScreen(screenPoint.X, screenPoint.Y, 0, 0, snapshot.Size);
                                actual = snapshot.GetPixel(0, 0);
                                if (Math.Abs(actual.R - expected.R) <= 2 && Math.Abs(actual.G - expected.G) <= 2 && Math.Abs(actual.B - expected.B) <= 2) break;
                                Thread.Sleep(16);
                            } while (DateTime.UtcNow < deadline);
                            Assert(Math.Abs(actual.R - expected.R) <= 2 && Math.Abs(actual.G - expected.G) <= 2 && Math.Abs(actual.B - expected.B) <= 2,
                                $"the reshown annotation toolbar is actually presented on screen without moving selection: actual={actual}, expected={expected}");
                        }
                    }
                }
            }
        }
        finally
        {
            if (show)
                Assert(SetWindowDisplayAffinity(overlay.Handle, overlayAffinity)
                    && SetWindowDisplayAffinity(nativeToolbar!.Handle, toolbarAffinity), "synthetic confirmation exclusions are restored after pixel inspection");
        }
    }

    private static void CheckSelectionReadoutInteraction(RegionOverlayForm overlay, string language, string? renders, bool show)
    {
        Call(overlay, "SetMode", CaptureMode.Draw, "draw", false);
        CheckSelectionReadoutGripHover(overlay);
        var chip = (Rectangle)Field(overlay, "_confirmSizeReadoutChipRect");
        var point = new Point(chip.X + chip.Width / 2, chip.Y + chip.Height / 2);
        Assert((bool)Call(overlay, "HitTestConfirmSizeReadout", point)!, "the dimensions text intercepts clicks just like its drag grip");
        OverlayZoomMouse(overlay, "OnMouseMove", point.X, point.Y);
        Assert(overlay.Cursor == Forms.Cursors.Default, "the dimensions pill uses the normal cursor rather than a capture crosshair");
        var selected = overlay.ConfirmRect;
        OverlayZoomMouse(overlay, "OnMouseDown", point.X, point.Y);
        Assert((bool)Field(overlay, "_isConfirmDragging") && !(bool)Field(overlay, "_outsideReselectArmed"),
            "clicking dimensions starts a frame drag even when a drawing tool is active");
        OverlayZoomMouse(overlay, "OnMouseMove", point.X + 20, point.Y + 15);
        OverlayZoomMouse(overlay, "OnMouseUp", point.X + 20, point.Y + 15);
        Assert(overlay.ConfirmRect == new Rectangle(selected.X + 20, selected.Y + 15, selected.Width, selected.Height)
            && ((List<Annotation>)Field(overlay, "_undoStack")).Count == 0,
            "dragging dimensions moves the existing selection without drawing or retrying");

        Call(overlay, "ToggleAnnotationToolbar");
        Call(overlay, "RefreshConfirmSizeReadoutRect");
        chip = (Rectangle)Field(overlay, "_confirmSizeReadoutChipRect");
        Assert(((Rectangle)Field(overlay, "_confirmSizeReadoutGripRect")).IsEmpty && !chip.IsEmpty
            && !((Rectangle)Field(overlay, "_confirmOptionsPillRect")).IsEmpty,
            "hiding annotations removes the redundant top grip but retains dimensions and More");
        point = new Point(chip.X + chip.Width / 2, chip.Y + chip.Height / 2);
        OverlayZoomMouse(overlay, "OnMouseDown", point.X, point.Y);
        Assert((bool)Field(overlay, "_isConfirmDragging"), "the dimensions pill remains draggable without the dedicated top grip");
        OverlayZoomMouse(overlay, "OnMouseUp", point.X, point.Y);
        if (show && renders is not null)
        {
            System.IO.Directory.CreateDirectory(renders);
            using var picture = new Bitmap(overlay.Width, overlay.Height);
            overlay.DrawToBitmap(picture, new Rectangle(Point.Empty, picture.Size));
            picture.Save(System.IO.Path.Combine(renders, "dimensions-hidden-annotations-" + language + ".png"));
        }
        Call(overlay, "ToggleAnnotationToolbar");
        Call(overlay, "RefreshConfirmSizeReadoutRect");
        Assert(!((Rectangle)Field(overlay, "_confirmSizeReadoutGripRect")).IsEmpty, "showing annotations restores the dedicated top grip");
        if (show)
            Assert(Field(overlay, "_toolbarForm") is ToolbarForm { Visible: true, SurfaceAlpha: 255 },
                "showing annotations after a hidden frame drag restores the native toolbar opacity");
        CheckAnnotationToolbarReshow(overlay, show);

        var readout = typeof(RegionOverlayForm).Assembly.GetType("CyberSnap.Capture.SelectionSizeReadout")!;
        var draw = readout.GetMethod("DrawConfirmDragPillCached", BindingFlags.Public | BindingFlags.Static)!;
        using var font = UiChrome.ChromeFont(11);
        using var red = new Bitmap(220, 60);
        using var blue = new Bitmap(220, 60);
        foreach (var pair in new[] { (red, Color.Red), (blue, Color.Blue) })
        {
            using var g = Graphics.FromImage(pair.Item1);
            g.Clear(pair.Item2);
            draw.Invoke(null, new object[] { g, new Rectangle(10, 10, 180, 32), Rectangle.Empty, 440, 320, font });
        }
        Assert(red.GetPixel(25, 14) == UiChrome.SurfaceTier1 && red.GetPixel(25, 14) == blue.GetPixel(25, 14),
            "the confirmation dimensions pill has a solid surface independent of the screen behind it");
    }

    private static void CheckSelectionReadoutGripHover(RegionOverlayForm overlay)
    {
        var grip = (Rectangle)Field(overlay, "_confirmSizeReadoutGripRect");
        var chip = (Rectangle)Field(overlay, "_confirmSizeReadoutChipRect");
        using var normal = new Bitmap(overlay.Width, overlay.Height);
        using var hovered = new Bitmap(overlay.Width, overlay.Height);
        foreach (var theme in new[] { AppThemeMode.Dark, AppThemeMode.Light })
        {
            Theme.SetMode(theme);
            OverlayZoomMouse(overlay, "OnMouseMove", 20, 20);
            overlay.DrawToBitmap(normal, new Rectangle(Point.Empty, normal.Size));
            foreach (var target in new[] { chip, grip })
            {
                OverlayZoomMouse(overlay, "OnMouseMove", target.X + target.Width / 2, target.Y + target.Height / 2);
                overlay.DrawToBitmap(hovered, new Rectangle(Point.Empty, hovered.Size));
                Assert(Enumerable.Range(0, grip.Width * grip.Height).All(i =>
                        normal.GetPixel(grip.X + i % grip.Width, grip.Y + i / grip.Width)
                        == hovered.GetPixel(grip.X + i % grip.Width, grip.Y + i / grip.Width)),
                    "the selection grip never brightens when hovering dimensions or the grip itself: " + theme);
            }
        }
        Theme.SetMode(AppThemeMode.Dark);
    }

    private static void CheckConfirmationKeycapShape()
    {
        var badge = new CyberSnap.UI.Controls.HotkeyBadge { Kind = CyberSnap.UI.Controls.HotkeyBadgeKind.Enter };
        badge.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = typeof(RegionOverlayForm).GetMethod("DoneKeyBadgeSize", BindingFlags.Static | BindingFlags.NonPublic)!;
        object[] args = { 34f, 0f, 0f };
        size.Invoke(null, args);
        Assert(Math.Abs((float)args[1] / (float)args[2] - badge.DesiredSize.Width / badge.DesiredSize.Height) < .01,
            "confirmation uses the same compact Enter keycap proportions as Preview");
    }

    private static void CheckCaptureModalTooltips(RegionOverlayForm overlay, string language, string? renders)
    {
        var kinds = ((Array)Field(overlay, "_confirmChromeKinds")).Cast<object>().ToArray();
        int cancel = Array.FindIndex(kinds, kind => kind.ToString() == "Cancel");
        SetField(overlay, "_hoveredConfirmButton", cancel);
        Call(overlay, "ShowConfirmTooltip");
        Assert((bool)Field(overlay, "_tooltipVisible"), "the underlying capture tooltip is visible before the modal opens");
        bool seen = false, clean = false, noRedundantTips = false;
        Exception? failure = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        timer.Tick += (_, _) =>
        {
            var dialog = System.Windows.Application.Current.Windows.Cast<Window>().FirstOrDefault(w => w.GetType().Name == "ThemedConfirmDialog");
            if (dialog is null) return;
            timer.Stop();
            try
            {
                seen = (bool)Field(overlay, "_overlayConfirmOpen");
                SetField(overlay, "_hoveredConfirmButton", cancel);
                SetField(overlay, "_hoveredConfirmOptionsPill", true);
                Call(overlay, "ShowConfirmTooltip");
                Call(overlay, "ShowConfirmOptionsTooltip");
                Call(overlay, "ShowToolbarTooltip");
                Call(overlay, "HoverHoldTimer_Tick", null!, EventArgs.Empty);
                clean = !(bool)Field(overlay, "_tooltipVisible") && Field(overlay, "_toolbarToolTip") is Forms.Form { Visible: false };
                noRedundantTips = VisualDescendants(dialog).OfType<Button>().All(b => b.ToolTip is null);
                Render(dialog, renders, "capture-modal-" + language + ".png");
            }
            catch (Exception ex) { failure = ex; }
            finally { dialog.DialogResult = false; }
        };
        timer.Start();
        try
        {
            bool accepted = (bool)Call(overlay, "ShowOverlayConfirm", "Cancel capture?", "This will discard the annotations on this capture.",
                "Confirm cancellation", "Continue selection", "question", true)!;
            if (failure is not null) throw failure;
            Assert(!accepted && seen && clean && noRedundantTips,
                "the discard modal has no redundant button tooltip or lingering capture tooltip: " + language);
            Assert(!(bool)Field(overlay, "_overlayConfirmOpen") && !(bool)Field(overlay, "_tooltipVisible"),
                "closing the modal clears its tooltip suppression state without reviving a stale tooltip");
        }
        finally { timer.Stop(); }
    }
}
