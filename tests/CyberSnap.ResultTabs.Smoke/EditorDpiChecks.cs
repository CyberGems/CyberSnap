using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using CyberSnap.Services;
using CyberSnap.UI;
using CyberSnap.UI.Controls;
using CyberSnap.UI.Editor;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "WindowFromPoint")]
    private static extern IntPtr EditorWindowAtPoint(Point point);

    [DllImport("user32.dll", EntryPoint = "mouse_event")]
    private static extern void EditorMouseEvent(uint flags, uint dx, uint dy, uint data, nuint extraInfo);

    private static void CheckEditorTitleAbout(CyberSnap.App app)
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        using var bitmap = new Bitmap(128, 128);
        using var editor = new EditorForm(bitmap);
        var close = typeof(EditorForm).GetMethod("OnFormClosing",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!
            .CreateDelegate<Forms.FormClosingEventHandler>(editor);
        editor.FormClosing -= close;
        var instance = typeof(EditorForm).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        instance.SetValue(null, editor);
        var originalCursor = Forms.Cursor.Position;
        try
        {
            editor.Show();
            AwaitCondition(() => editor.Opacity == 1, "Editor did not finish opening");
            var work = Forms.Screen.FromControl(editor).WorkingArea;
            SetField(editor, "_isManualMaximized", false);
            editor.Bounds = new Rectangle(work.Location + new Size(40, 40), editor.MinimumSize);
            editor.Activate();
            AwaitCondition(() => GetForegroundWindow() == editor.Handle, "The fixture could not activate the Editor", 5000);
            var title = GetField<Forms.Button>(editor, "_editorTitleButton");
            var hover = Theme.TitleHover;
            Assert(title.FlatAppearance.MouseOverBackColor == Color.FromArgb(hover.R, hover.G, hover.B),
                "the Editor title uses the shared subtle hover color");
            GetField<Forms.Timer>(editor, "_tooltipTimer").Stop();
            var titleCenter = new Point(title.Width / 2, title.Height / 2);
            var start = title.PointToScreen(titleCenter);
            Forms.Cursor.Position = start;
            Assert(EditorWindowAtPoint(start) == title.Handle && Forms.Control.MouseButtons == Forms.MouseButtons.None,
                "the pointer is on the test Editor title before sending mouse input", false);

            Point originalLocation = editor.Location;
            DragTitle(start, () => title.Capture);
            Assert(editor.Location != originalLocation && !title.Focused && ZoomAppField(app, "_aboutWindow") is null,
                "dragging the title moves the Editor without opening About");

            void ClickTitle(int pressMs = 0)
            {
                Forms.Cursor.Position = title.PointToScreen(titleCenter);
                var position = (IntPtr)((titleCenter.Y << 16) | titleCenter.X);
                SendMessageW(title.Handle, 0x0201, (IntPtr)1, position);
                if (pressMs > 0) Thread.Sleep(pressMs);
                SendMessageW(title.Handle, 0x0202, IntPtr.Zero, position);
            }
            ClickTitle();
            ClickTitle();
            Assert(GetField<bool>(editor, "_isManualMaximized") && ZoomAppField(app, "_aboutWindow") is null,
                "double-clicking the Editor title maximizes without opening About");
            Thread.Sleep(Math.Max(350, Forms.SystemInformation.DoubleClickTime));
            ClickTitle();
            ClickTitle();
            Assert(!GetField<bool>(editor, "_isManualMaximized") && ZoomAppField(app, "_aboutWindow") is null,
                "double-clicking the Editor title again restores it");

            int heldMs = Math.Min(120, Forms.SystemInformation.DoubleClickTime / 2);
            ClickTitle(heldMs);
            var clickTimer = GetField<System.Windows.Threading.DispatcherTimer>(editor, "_editorTitleClickTimer");
            Assert(!clickTimer.IsEnabled || clickTimer.Interval.TotalMilliseconds <= Forms.SystemInformation.DoubleClickTime - heldMs,
                "the single title click only waits for the remainder of the Windows double-click interval");
            Assert(!(bool)title.GetType().GetProperty("ShowFocusCues", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(title)!,
                "a pointer click does not paint a keyboard focus rectangle", false);
            title.NotifyDefault(true);
            Assert(!(bool)title.GetType().GetProperty("IsDefault", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(title)!,
                "the title does not paint the default-button frame");
            bool openedWhenClickResolved = ZoomAppField(app, "_aboutWindow") is AboutWindow { IsVisible: true };
            clickTimer.Tick += (_, _) =>
                openedWhenClickResolved = ZoomAppField(app, "_aboutWindow") is AboutWindow { IsVisible: true };
            AwaitCondition(() => ZoomAppField(app, "_aboutWindow") is AboutWindow { IsVisible: true },
                "Clicking the title did not open About", 5000);
            Assert(openedWhenClickResolved, "About opens as soon as the title click is resolved");
            var about = (AboutWindow)ZoomAppField(app, "_aboutWindow")!;
            var checkNow = Element<System.Windows.Controls.Button>(about, "UpdateBtn");
            var updateRow = Element<System.Windows.Controls.Grid>(about, "UpdateHeader");
            var status = Element<System.Windows.Controls.TextBlock>(about, "AboutUpdateDesc");
            Assert(ReferenceEquals(checkNow.Parent, updateRow) && status.Parent is System.Windows.FrameworkElement statusPanel
                && ReferenceEquals(statusPanel.Parent, updateRow)
                && System.Windows.Controls.Grid.GetColumn(checkNow) > System.Windows.Controls.Grid.GetColumn(statusPanel),
                "Check Now is in the update description row");
            var aboutHandle = new System.Windows.Interop.WindowInteropHelper(about).Handle;
            AwaitCondition(() => GetForegroundWindow() == aboutHandle, "About did not come to the foreground", 5000);
            Assert(!title.Focused, "a pointer click returns focus to the canvas before About opens", false);
            Console.WriteLine("PASS: clicking the Editor title opens About in front.");
            about.Close();
            editor.Activate();
            Assert(title.Focus(), "the Editor title can receive keyboard focus", false);
            SendMessageW(title.Handle, 0x0100, (IntPtr)(int)Forms.Keys.Space, IntPtr.Zero);
            SendMessageW(title.Handle, 0x0101, (IntPtr)(int)Forms.Keys.Space, IntPtr.Zero);
            AwaitCondition(() => ZoomAppField(app, "_aboutWindow") is AboutWindow { IsVisible: true },
                "Space on the focused Editor title did not open About", 5000);
            Console.WriteLine("PASS: Space on the focused Editor title opens About.");
        }
        finally
        {
            (ZoomAppField(app, "_aboutWindow") as AboutWindow)?.Close();
            instance.SetValue(null, null);
            editor.Close();
            Forms.Cursor.Position = originalCursor;
        }
        CheckSharedTitleAbout(app);
    }

    private static void CheckSharedTitleAbout(CyberSnap.App app)
    {
        Theme.ApplyTo(app.Resources);
        var titleBar = new CyberSnap.UI.Controls.CyberSnapTitleBar
            { Title = "CyberSnap · Gallery", VerticalAlignment = System.Windows.VerticalAlignment.Top };
        var window = new System.Windows.Window { Content = titleBar, Width = 640, Height = 320, AllowsTransparency = true,
            WindowStyle = System.Windows.WindowStyle.None, WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen,
            Background = System.Windows.Media.Brushes.White };
        CyberSnapWindowChrome.Apply(window, fitMaximizedToWorkArea: true);
        Point originalPointer = Forms.Cursor.Position;
        try
        {
            window.Show();
            window.Activate();
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            AwaitCondition(() => GetForegroundWindow() == hwnd, "The shared-title fixture did not activate", 5000);
            var title = (System.Windows.Controls.Button)titleBar.FindName("TitleAboutButton");
            var text = (System.Windows.Controls.TextBlock)titleBar.FindName("TitleText");
            var surface = (System.Windows.Controls.Border)title.Template.FindName("TitleSurface", title);
            // Settings and Gallery can apply an accent to unstyled buttons when refreshing their theme.
            title.Background = Theme.Brush(Theme.AccentSubtle);
            var aboutHint = LocalizationService.Translate("Title About tooltip");
            Assert(text.Text == "Gallery" && title.ToolTip is System.Windows.Controls.StackPanel tooltip
                && tooltip.Children.OfType<System.Windows.Controls.TextBlock>().Any(label => label.Text == aboutHint),
                "the shared title displays the feature name and its About tooltip");

            Point PointAtTitle()
            {
                window.UpdateLayout();
                var p = title.PointToScreen(new System.Windows.Point(title.ActualWidth / 2, title.ActualHeight / 2));
                Forms.Cursor.Position = new Point((int)p.X, (int)p.Y);
                GetWindowRect(hwnd, out var bounds);
                var screen = Forms.Screen.FromHandle(hwnd);
                AwaitCondition(() => EditorWindowAtPoint(Forms.Cursor.Position) == hwnd,
                    $"Pointer did not reach the shared title ({window.WindowState}, target {p}, cursor {Forms.Cursor.Position}, hit {EditorWindowAtPoint(Forms.Cursor.Position)}, window {hwnd}/{bounds.Rectangle}, screen {screen.Bounds}, work {screen.WorkingArea})", 3000);
                Assert(Forms.Control.MouseButtons == Forms.MouseButtons.None, "no mouse button is held before the shared-title click", false);
                return Forms.Cursor.Position;
            }
            PointAtTitle();
            AwaitCondition(() => surface.Background is System.Windows.Media.SolidColorBrush brush && brush.Color == Theme.TitleHover,
                "The shared title did not show the subtle hover color");
            var away = window.PointToScreen(new System.Windows.Point(window.ActualWidth / 2, window.ActualHeight / 2));
            Forms.Cursor.Position = new Point((int)away.X, (int)away.Y);
            AwaitCondition(() => surface.Background is System.Windows.Media.SolidColorBrush { Color.A: 0 },
                "The shared title retained a fill after the pointer left");
            Console.WriteLine("PASS: shared title hover clears even when the window supplies an accent background.");

            void ClickTitle()
            {
                PointAtTitle();
                EditorMouseEvent(0x0002, 0, 0, 0, 0);
                EditorMouseEvent(0x0004, 0, 0, 0, 0);
                Pump();
            }
            var location = (window.Left, window.Top);
            DragTitle(PointAtTitle(), () => title.IsMouseCaptured);
            Assert(location != (window.Left, window.Top) && ZoomAppField(app, "_aboutWindow") is null,
                "dragging the shared title moves its window without opening About");
            Thread.Sleep(Forms.SystemInformation.DoubleClickTime);
            ClickTitle();
            ClickTitle();
            AwaitCondition(() => window.WindowState == System.Windows.WindowState.Maximized,
                "Double-clicking the shared title did not maximize", 5000);
            Assert(ZoomAppField(app, "_aboutWindow") is null, "the shared title maximizes without opening About");
            Thread.Sleep(Forms.SystemInformation.DoubleClickTime);
            ClickTitle();
            ClickTitle();
            AwaitCondition(() => window.WindowState == System.Windows.WindowState.Normal,
                "Double-clicking the shared title did not restore", 5000);
            Thread.Sleep(Forms.SystemInformation.DoubleClickTime);
            ClickTitle();
            AwaitCondition(() => ZoomAppField(app, "_aboutWindow") is AboutWindow { IsVisible: true },
                "Clicking the shared title did not open About", 5000);
            Console.WriteLine("PASS: the shared title restores on double-click and opens About on single click.");
        }
        finally
        {
            (ZoomAppField(app, "_aboutWindow") as AboutWindow)?.Close();
            window.Close();
            Forms.Cursor.Position = originalPointer;
        }
    }

    private static void DragTitle(Point start, Func<bool> pressCaptured)
    {
        Task? move = null;
        EditorMouseEvent(0x0002, 0, 0, 0, 0); // MOUSEEVENTF_LEFTDOWN
        try
        {
            AwaitCondition(pressCaptured, "The title did not capture the press", 5000);
            move = Task.Run(() =>
            {
                try
                {
                    Forms.Cursor.Position = start + new Size(30, 0);
                    Thread.Sleep(250);
                    Forms.Cursor.Position = start + new Size(90, 40);
                    Thread.Sleep(100);
                }
                finally { EditorMouseEvent(0x0004, 0, 0, 0, 0); } // MOUSEEVENTF_LEFTUP
            });
            AwaitCondition(() => move.IsCompleted, "The title drag did not complete", 5000);
            move.GetAwaiter().GetResult();
        }
        finally
        {
            if (move is null)
                EditorMouseEvent(0x0004, 0, 0, 0, 0);
        }
    }

    private static void CheckEditorScaleMenuTooltip()
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        using var bitmap = new Bitmap(128, 128);
        using var editor = new EditorForm(bitmap);
        var savePlacement = typeof(EditorForm).GetMethod("OnFormClosing",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!
            .CreateDelegate<Forms.FormClosingEventHandler>(editor);
        editor.FormClosing -= savePlacement;

        Point originalPointer = Forms.Cursor.Position;
        using var other = new Forms.Form { Size = new Size(240, 160), StartPosition = Forms.FormStartPosition.Manual };
        try
        {
            editor.SetShowTooltips(true);
            editor.Show();
            AwaitCondition(() => editor.Opacity == 1, "Editor did not finish opening");
            editor.Activate();
            AwaitCondition(() => GetForegroundWindow() == editor.Handle, "The fixture could not activate the Editor", 5000);

            var scale = GetField<Forms.Button>(editor, "_scaleButton");
            var menuOpen = scale.GetType().GetProperty("MenuOpen")!;
            var tick = typeof(EditorForm).GetMethod("TooltipTimer_Tick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .CreateDelegate<EventHandler>(editor);
            GetField<Forms.Timer>(editor, "_tooltipTimer").Stop();
            bool MenuIsOpen() => (bool)menuOpen.GetValue(scale)!;
            bool TipIsVisible() => Field(editor, "_hoverToolTip") is Forms.Form { Visible: true };
            Point anchor = scale.PointToScreen(new Point(scale.Width / 2, scale.Height / 2));
            Forms.Cursor.Position = anchor;
            Assert(scale.RectangleToScreen(scale.ClientRectangle).Contains(Forms.Cursor.Position),
                $"the pointer reaches the Scale button (expected {anchor}, actual {Forms.Cursor.Position})", false);
            bool TickUntilVisible()
            {
                tick(null, EventArgs.Empty);
                return TipIsVisible();
            }
            AwaitCondition(TickUntilVisible, "The Scale hover tooltip did not open", 5000);
            Assert(GetForegroundWindow() == editor.Handle, "showing the Scale tooltip keeps the Editor in the foreground");

            scale.PerformClick();
            Assert(MenuIsOpen() && !TipIsVisible(), "the Scale menu dismisses its visible tooltip");
            for (int i = 0; i < 8; i++)
                tick(null, EventArgs.Empty);
            Assert(MenuIsOpen() && !TipIsVisible(), "the Scale menu stays open past the tooltip dwell time");

            other.Location = editor.Location + new Size(30, 80);
            other.Show();
            other.Activate();
            AwaitCondition(() => GetForegroundWindow() == other.Handle && !MenuIsOpen(),
                "Switching windows did not dismiss the Scale menu", 5000);
            editor.Activate();
            AwaitCondition(() => GetForegroundWindow() == editor.Handle, "The fixture could not reactivate the Editor", 5000);
            Forms.Cursor.Position = scale.PointToScreen(new Point(scale.Width / 2, scale.Height / 2));
            AwaitCondition(TickUntilVisible, "The Scale tooltip did not return after the Editor regained focus", 5000);
            Assert(GetForegroundWindow() == editor.Handle, "the reused Scale tooltip keeps the Editor in the foreground");
            other.Activate();
            Assert(GetForegroundWindow() == other.Handle && !TipIsVisible(), "switching windows immediately hides the Scale tooltip");
        }
        finally
        {
            editor.Close();
            Forms.Cursor.Position = originalPointer;
        }
    }

    private static void CheckEditorDpi(string? renders)
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        double originalScale = UiScale.Current;
        string originalLanguage = LocalizationService.CurrentLanguageCode;
        try
        {
            foreach (string language in new[] { "es", "en" })
            foreach (double uiScale in new[] { UiScale.Max, UiScale.Default })
            {
                UiScale.Set(uiScale);
                LocalizationService.ApplyCurrentCulture(language);
                using var bitmap = new Bitmap(128, 128);
                using var editor = new EditorForm(bitmap);
                // Closing normally releases the global canvas message filter. Detach
                // placement persistence so the fixture doesn't update the user profile.
                var close = typeof(EditorForm).GetMethod("OnFormClosing",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!
                    .CreateDelegate<Forms.FormClosingEventHandler>(editor);
                editor.FormClosing -= close;
                editor.Show();
                AwaitCondition(() => editor.Opacity == 1, "Editor did not finish opening");
                var screens = Forms.Screen.AllScreens;
                var sizes = new Dictionary<int, (int Button, int Text, int Tool, int ToolText)>();
                var checkedZoomDpis = new HashSet<int>();
                var palette = GetField<Forms.Panel>(editor, "_toolbarPanel");
                var toolViewport = GetField<Forms.Panel>(editor, "_toolViewport");
                var tools = ((System.Collections.IDictionary)Field(editor, "_toolButtons")).Values.Cast<Forms.Button>()
                    .Concat(((System.Collections.IEnumerable)Field(editor, "_transformButtons")).Cast<System.Runtime.CompilerServices.ITuple>()
                        .Select(entry => (Forms.Button)entry[0]!)).ToArray();
                var swatches = ((System.Collections.IDictionary)Field(editor, "_colorButtons")).Values.Cast<Forms.Control>()
                    .Append(GetField<Forms.Control>(editor, "_customColorButton"))
                    .Concat(((System.Collections.IEnumerable)Field(editor, "_strokeWidthButtons")).Cast<Forms.Control>()).ToArray();
                foreach (var screen in screens.Append(screens[0]))
                {
                    var work = screen.WorkingArea;
                    var moveSize = new Size(Math.Min(1400, work.Width), Math.Min(920, work.Height));
                    editor.Bounds = new Rectangle(work.Left + (work.Width - moveSize.Width) / 2,
                        work.Top + (work.Height - moveSize.Height) / 2, moveSize.Width, moveSize.Height);
                    AwaitCondition(() => GetDpiForWindow(editor.Handle) == editor.DeviceDpi,
                        $"WinForms did not settle on {screen.DeviceName}: native {GetDpiForWindow(editor.Handle)}, managed {editor.DeviceDpi}", 4000);
                    editor.Bounds = work;
                    Pump();
                    CheckEditorSidebar(palette, toolViewport, tools, swatches, $"{language}, UI {uiScale}, full work area {editor.ClientSize}");
                    SaveEditorRender(editor, renders, language, uiScale, "full");
                    var min = editor.MinimumSize;
                    editor.Bounds = new Rectangle(work.Location, min);
                    Pump();
                    int dpi = editor.DeviceDpi;
                    var context = $"{language}, UI {uiScale}, DPI {dpi}, {editor.ClientSize}";
                    uint nativeDpi = GetDpiForWindow(editor.Handle);
                    string actualScreen = Forms.Screen.FromHandle(editor.Handle).DeviceName;
                    Assert(nativeDpi == dpi && actualScreen == screen.DeviceName,
                        $"the Editor uses the destination monitor DPI (native DPI {nativeDpi}, {actualScreen}, expected {screen.DeviceName}, bounds {editor.Bounds}, work area {work}): {context}", false);

                    var row = GetField<Forms.FlowLayoutPanel>(editor, "_commandActions");
                    var viewport = GetField<Forms.Panel>(editor, "_commandViewport");
                    var scroll = GetField<Forms.HScrollBar>(editor, "_commandScroll");
                    int availableHeight = viewport.ClientSize.Height - (scroll.Visible ? scroll.Height : 0);
                    foreach (var button in row.Controls.OfType<Forms.Button>().Where(button => button.Text.Length > 0))
                    {
                        using var g = button.CreateGraphics();
                        Size text = Forms.TextRenderer.MeasureText(g, button.Text, button.Font);
                        var caption = (Rectangle)button.GetType().GetProperty("CaptionBounds", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(button)!;
                        Assert(text.Width <= caption.Width && text.Height <= caption.Height
                            && button.Top >= 0 && row.Top + button.Bottom <= availableHeight,
                            $"the command caption and button fit ({button.Text}, text={text}, caption={caption}, viewport={viewport.Bounds}, bar={viewport.Parent!.Bounds}, scroll={scroll.Bounds}/{scroll.Visible}, button={button.Bounds}): {context}", false);
                    }
                    var lastCommand = row.Controls[row.Controls.Count - 1];
                    if (scroll.Visible)
                        scroll.Value = scroll.Maximum - scroll.LargeChange + 1;
                    Pump();
                    var lastCommandBounds = viewport.RectangleToClient(lastCommand.RectangleToScreen(lastCommand.ClientRectangle));
                    Assert(viewport.ClientRectangle.Contains(lastCommandBounds),
                        $"the last command is fully reachable ({lastCommandBounds} in {viewport.ClientRectangle},"
                        + $" scroll={scroll.Visible}, offset={scroll.Value}): {context}", false);
                    scroll.Value = 0;

                    CheckEditorSidebar(palette, toolViewport, tools, swatches, context);
                    CheckEditorTitleTooltip(editor, context);
                    CheckEditorStatusBar(editor, context);
                    if (language == "es" && uiScale == UiScale.Default && checkedZoomDpis.Add(dpi))
                    {
                        CheckEditorZoomInteraction(editor, context);
                        if (dpi == 144) CheckEditorMoreIcons(editor, renders);
                    }
                    SaveEditorRender(editor, renders, language, uiScale, "restored");

                    var command = GetField<Forms.Button>(editor, "_galleryButton");
                    var tool = tools[0];
                    using var graphics = command.CreateGraphics();
                    var dimensions = (command.Height, Forms.TextRenderer.MeasureText(graphics, command.Text, command.Font).Height,
                        tool.Height, tool.Font.Height);
                    Assert(command.Font.Size == tool.Font.Size, "command and tool labels use the same size: " + context, false);
                    if (sizes.TryGetValue(dpi, out var previous))
                        Assert(dimensions == previous, "returning to the same monitor restores the chrome metrics: " + context, false);
                    sizes[dpi] = dimensions;
                    Console.WriteLine($"PASS: Editor {context}, command {command.Size}, text {dimensions.Item2}px, tools {tool.Height}px.");

                    if (dpi == 144 && language == "es" && uiScale == UiScale.Default)
                    {
                        tools[0].Focus();
                        editor.MinimumSize = new Size(min.Width, 700);
                        editor.Height = 700;
                        Pump();
                        Assert(!ContainsControl(toolViewport, tools[^1]) && swatches.All(swatch => ContainsControl(palette, swatch)),
                            "a short window scrolls the tool grid while keeping the palette visible", false);
                        Assert(tools[^1].Focus() && ContainsControl(toolViewport, tools[^1]),
                            "keyboard focus reveals the last tool in the short window", false);
                        SaveEditorRender(editor, renders, language, uiScale, "short");
                        editor.MinimumSize = min;
                        editor.Height = min.Height;
                        Pump();
                        CheckEditorSidebar(palette, toolViewport, tools, swatches, "restored after scrolling");
                    }
                }
                if (sizes.Count > 1)
                {
                    int lowDpi = sizes.Keys.Min(), highDpi = sizes.Keys.Max();
                    var low = sizes[lowDpi];
                    var high = sizes[highDpi];
                    Assert(high.Button > low.Button && high.Text > low.Text && high.ToolText > low.ToolText,
                        "command buttons and all captions grow with monitor DPI");
                }
                editor.Close();
                Pump();
            }
        }
        finally
        {
            UiScale.Set(originalScale);
            LocalizationService.ApplyCurrentCulture(originalLanguage);
        }
    }

    private static bool ContainsControl(Forms.Control parent, Forms.Control child)
        => child.Visible && parent.ClientRectangle.Contains(parent.RectangleToClient(child.RectangleToScreen(child.ClientRectangle)));

    private static void CheckEditorMoreIcons(EditorForm editor, string? renders)
    {
        var menu = GetField<Forms.ContextMenuStrip>(editor, "_burgerMenu");
        var button = GetField<Forms.Control>(editor, "_menuButton");
        KeepVisibleForMeasurement(menu);
        try
        {
            menu.Show(button.PointToScreen(new Point(0, button.Height)), Forms.ToolStripDropDownDirection.BelowLeft);
            Pump();
            Assert(menu.Visible, "the Editor More menu opens on the 150% display");
            var help = menu.Items.OfType<Forms.ToolStripMenuItem>().Single(item => item.Text == LocalizationService.Translate("Help"));
            var foreground = Theme.TextPrimary;
            var color = Color.FromArgb(foreground.A, foreground.R, foreground.G, foreground.B);
            CheckNativeMenuIcon(help, "question", color, Math.Min(30, help.Height - 9));
            help.ShowDropDown();
            Pump();
            Assert(help.DropDown.Visible, "the Editor Help submenu opens on the 150% display");
            var star = help.DropDownItems.OfType<Forms.ToolStripMenuItem>()
                .Single(item => item.Text == LocalizationService.Translate("Star on GitHub"));
            CheckNativeMenuIcon(star, "star", color, Math.Min(30, star.Height - 9));
            var guide = help.DropDownItems.OfType<Forms.ToolStripMenuItem>()
                .Single(item => item.Text == LocalizationService.Translate("Editor Quick Start..."));
            CheckNativeMenuIcon(guide, "question", color, Math.Min(30, guide.Height - 9));
            var recent = menu.Items.OfType<Forms.ToolStripMenuItem>().Single(item => item.Text == LocalizationService.Translate("Open recent"));
            bool recentEnabled = recent.Enabled;
            recent.Enabled = false;
            var muted = Theme.TextMuted;
            CheckNativeMenuIcon(recent, "history", Color.FromArgb(muted.A, muted.R, muted.G, muted.B), Math.Min(30, recent.Height - 9));
            recent.Enabled = recentEnabled;
            if (renders is not null)
            {
                using var image = new Bitmap(menu.Width, menu.Height);
                menu.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
                image.Save(Path.Combine(renders, "editor-mas-150.png"));
            }
        }
        finally { menu.Close(); Pump(); }
    }

    private static void CheckEditorTitleTooltip(EditorForm editor, string context)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var titleButton = GetField<Forms.Button>(editor, "_editorTitleButton");
        Assert(titleButton.Text == LocalizationService.Translate("Annotations Editor")
            && !titleButton.Text.Contains("CyberSnap", StringComparison.OrdinalIgnoreCase),
            "the visible title only shows the editor name: " + context, false);
        Assert(titleButton.AccessibleDescription == (context.StartsWith("es,") ? "Sobre CyberSnap..." : "About CyberSnap..."),
            "the title has the localized About hint: " + context, false);
        var title = GetField<Forms.Panel>(editor, "_titleFileNameLabel");
        var indicator = (Rectangle)typeof(EditorForm).GetMethod("GetTitleStatusIndicatorBounds", flags)!.Invoke(editor, null)!;
        var hitTest = typeof(EditorForm).GetMethod("GetTitleStatusTooltipBounds", flags)!
            .CreateDelegate<Func<Point, Rectangle?>>(editor);
        int centerY = indicator.Top + indicator.Height / 2;
        Assert(hitTest(title.PointToScreen(new Point(indicator.Left + indicator.Width / 2, centerY))) == title.RectangleToScreen(indicator),
            "the status tooltip is anchored to the document indicator: " + context, false);
        Assert(hitTest(title.PointToScreen(new Point(indicator.Left - 1, centerY))) is null
            && hitTest(title.PointToScreen(new Point(indicator.Right, centerY))) is null
            && hitTest(title.PointToScreen(new Point(indicator.Left, indicator.Top - 1))) is null,
            "the rest of the title bar does not show the status tooltip: " + context, false);
    }

    private static void CheckEditorStatusBar(EditorForm editor, string context)
    {
        var status = GetField<Forms.Panel>(editor, "_statusBarPanel");
        foreach (string field in new[] { "_scaleButton", "_coordsLabel", "_zoomIcon", "_zoomSlider", "_zoomResetButton", "_zoomViewBtn", "_toggleFitSwitch", "_togglePanLockSwitch" })
        {
            var control = GetField<Forms.Control>(editor, field);
            if (control.Visible)
                Assert(ContainsControl(status, control), $"the {field} control fits the compact status bar: {context}", false);
        }
        var zoom = GetField<Forms.Button>(editor, "_zoomResetButton");
        using var graphics = zoom.CreateGraphics();
        var maxZoom = Forms.TextRenderer.MeasureText(graphics, $"{AnnotationCanvas.MaxZoomPercent}%", zoom.Font,
            Size.Empty, Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.NoPrefix);
        Assert(maxZoom.Width <= zoom.ClientSize.Width && maxZoom.Height <= zoom.ClientSize.Height,
            $"the complete zoom percentage fits ({maxZoom} in {zoom.ClientSize}): {context}", false);

        var slider = GetField<Forms.Control>(editor, "_zoomSlider");
        var rail = GetZoomRail(slider);
        AssertEditorZoomIcon(editor, context);
        Assert(rail.Width >= Math.Round(74 * editor.DeviceDpi / 120.0) && rail.Height < 6,
            $"the compact slider has a longer, thinner rail ({rail.Size}): {context}", false);
    }

    private static void AssertEditorZoomIcon(EditorForm editor, string context)
    {
        var icon = GetField<Forms.Control>(editor, "_zoomIcon");
        var slider = GetField<Forms.Control>(editor, "_zoomSlider");
        var reset = GetField<Forms.Button>(editor, "_zoomResetButton");
        var fit = GetField<Forms.Button>(editor, "_zoomViewBtn");
        Assert(icon.Visible && icon.Parent == slider.Parent && slider.Parent == reset.Parent && reset.Parent == fit.Parent
            && icon.Right == slider.Left && slider.Right == reset.Left && reset.Right == fit.Left,
            "the magnifier icon, rail, percentage and fit button share one row without gaps: " + context, false);
        using var render = new Bitmap(icon.Width, icon.Height);
        icon.DrawToBitmap(render, new Rectangle(Point.Empty, render.Size));
        var backdrop = EditorColors.TitleBar;
        var expected = EditorColors.TextSecondary;
        double wr = expected.R - backdrop.R;
        double wg = expected.G - backdrop.G;
        double wb = expected.B - backdrop.B;
        double expectedWeight = wr * wr + wg * wg + wb * wb;
        int glyphPixels = 0;
        int matchingPixels = 0;
        for (int y = 0; y < render.Height; y++)
        for (int x = 0; x < render.Width; x++)
        {
            var pixel = render.GetPixel(x, y);
            if (pixel.A < 200)
                continue;
            double dr = pixel.R - backdrop.R;
            double dg = pixel.G - backdrop.G;
            double db = pixel.B - backdrop.B;
            double alpha = (dr * wr + dg * wg + db * wb) / expectedWeight;
            if (alpha < 0.05 || alpha > 1.05)
                continue;
            glyphPixels++;
            double er = dr - alpha * wr;
            double eg = dg - alpha * wg;
            double eb = db - alpha * wb;
            if (Math.Sqrt(er * er + eg * eg + eb * eb) <= 8.0)
                matchingPixels++;
        }
        Assert(glyphPixels > 8 && matchingPixels > 8,
            $"the zoom slider magnifier icon paints visible glyph pixels in the theme color ({glyphPixels}, matching {matchingPixels}): {context}", false);
    }

    private static Rectangle GetZoomRail(Forms.Control slider)
        => (Rectangle)slider.GetType().GetMethod("GetTrackRect", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(slider, null)!;

    private static void CheckEditorZoomInteraction(EditorForm editor, string context)
    {
        var canvas = (AnnotationCanvas)typeof(EditorForm).GetProperty("_canvas", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(editor)!;
        var slider = GetField<Forms.Control>(editor, "_zoomSlider");
        var reset = GetField<Forms.Button>(editor, "_zoomResetButton");
        var rail = GetZoomRail(slider);
        int y = rail.Top + rail.Height / 2;
        var center = new Point(rail.Left + rail.Width / 2, y);
        var end = new Point(rail.Right, y);
        SendMessageW(slider.Handle, 0x0201, (IntPtr)1, MousePositionParameter(center));
        SendMessageW(slider.Handle, 0x0200, (IntPtr)1, MousePositionParameter(end));
        SendMessageW(slider.Handle, 0x0202, IntPtr.Zero, MousePositionParameter(end));
        Assert(canvas.Zoom == AnnotationCanvas.MaxZoomPercent / 100.0, "dragging the compact rail reaches maximum zoom: " + context, false);

        SendMessageW(slider.Handle, 0x020A, (IntPtr)(-120 << 16), MousePositionParameter(slider.PointToScreen(center)));
        double afterWheel = canvas.Zoom;
        Assert(afterWheel < AnnotationCanvas.MaxZoomPercent / 100.0, "the wheel still changes zoom: " + context, false);

        typeof(EditorForm).GetMethod("ShowHoverTooltip", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(editor, new object?[] { slider, "Zoom", true, null });
        var left = Forms.Message.Create(slider.Handle, 0x0100, (IntPtr)(int)Forms.Keys.Left, IntPtr.Zero);
        Assert(!((Forms.IMessageFilter)editor).PreFilterMessage(ref left), "a visible tooltip leaves the zoom key with its target: " + context, false);
        SendMessageW(left.HWnd, (uint)left.Msg, left.WParam, left.LParam);
        Assert(canvas.Zoom < afterWheel, "the focused slider responds to the arrow key: " + context, false);

        reset.PerformClick();
        Assert(canvas.Zoom == 1.0 && reset.Text == "100%", "clicking the percentage restores the canvas and label to 100%: " + context, false);
        canvas.ZoomToPercent(175);
        Assert(reset.Focus(), "the percentage button can receive keyboard focus: " + context, false);
        SendMessageW(reset.Handle, 0x0100, (IntPtr)(int)Forms.Keys.Space, IntPtr.Zero);
        SendMessageW(reset.Handle, 0x0101, (IntPtr)(int)Forms.Keys.Space, IntPtr.Zero);
        Assert(canvas.Zoom == 1.0 && reset.Text == "100%", "Space activates the focused percentage button: " + context, false);

        static IntPtr MousePositionParameter(Point point) => (IntPtr)((point.Y << 16) | (point.X & 0xffff));
    }

    private static void CheckEditorSidebar(Forms.Panel palette, Forms.Panel viewport, Forms.Button[] tools, Forms.Control[] swatches, string context)
    {
        Assert(!palette.VerticalScroll.Visible && !viewport.VerticalScroll.Visible,
            "there is no native vertical scrollbar: " + context, false);
        foreach (var swatch in swatches)
            Assert(ContainsControl(palette, swatch), $"all colors and stroke widths fit without scrolling ({palette.RectangleToClient(swatch.RectangleToScreen(swatch.ClientRectangle))} in {palette.ClientRectangle}): {context}", false);
        Assert(viewport is EditorToolViewport && viewport.Controls.Count == 1,
            "the tool grid lives in its custom scroll viewport: " + context, false);
        var scroller = (EditorToolViewport)viewport;
        var content = viewport.Controls[0];
        foreach (var tool in tools)
        {
            var mapped = viewport.RectangleToClient(tool.RectangleToScreen(tool.ClientRectangle));
            var inContent = content.RectangleToClient(tool.RectangleToScreen(tool.ClientRectangle));
            Assert(tool.Visible && tool.Height > tool.Font.Height
                && mapped.Left >= 0 && mapped.Right <= viewport.ClientSize.Width - scroller.ScrollGutter
                && inContent.Top >= 0 && inContent.Bottom <= content.ClientSize.Height,
                $"the {tool.Text} tool has room in the scrollable grid ({mapped} in {viewport.ClientSize}, content {inContent} in {content.ClientSize}): {context}", false);
        }
        var hidden = tools.Where(tool => !ContainsControl(viewport, tool)).ToArray();
        if (hidden.Length > 0)
        {
            int initialTop = content.Top;
            try
            {
                foreach (var tool in hidden)
                {
                    scroller.Reveal(tool);
                    Assert(ContainsControl(viewport, tool),
                        $"the {tool.Text} tool is reachable by scrolling ({tool.Bounds}, viewport={viewport.Bounds}): {context}", false);
                }
            }
            finally
            {
                content.Top = initialTop;
                viewport.Invalidate();
            }
        }
    }

    private static void SaveEditorRender(EditorForm editor, string? renders, string language, double uiScale, string state)
    {
        if (renders is null || language != "es" || uiScale != UiScale.Default) return;
        Directory.CreateDirectory(renders);
        using var snapshot = new Bitmap(editor.Width, editor.Height);
        editor.DrawToBitmap(snapshot, editor.ClientRectangle);
        snapshot.Save(Path.Combine(renders, $"editor-{editor.DeviceDpi}-{state}.png"));
    }
}
