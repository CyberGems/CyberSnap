using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CyberSnap.Models;
using CyberSnap.Native;
using CyberSnap.Services;
using CyberSnap.UI;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    /// <summary>
    /// Verifies the shared modal backdrop contract: source guard for custom modal
    /// call sites, the light theme alpha, native WinForms owners with bounds
    /// tracking and non-activation, and that real modal loops close their veil.
    /// </summary>
    private static void CheckModalBackdrops(string temp)
    {
        CheckModalBackdropSourceGuard();
        CheckModalBackdropWpfRuntime();
        CheckModalBackdropNativeRuntime();
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "CyberSnap.iss")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Could not locate the CyberSnap repository root.");
    }

    private static void CheckModalBackdropSourceGuard()
    {
        string root = FindRepositoryRoot();
        string[] customModalFiles =
        {
            "src/CyberSnap/UI/ThemedConfirmDialog.cs",
            "src/CyberSnap/UI/ThemedResizeDialog.cs",
            "src/CyberSnap/UI/ThemedNewCanvasDialog.cs",
            "src/CyberSnap/UI/ThemedPdfExportDialog.cs",
            "src/CyberSnap/UI/MediaPropertiesWindow.xaml.cs",
            "src/CyberSnap/UI/SettingsWindow.xaml.cs",
            "src/CyberSnap/App/App.Startup.cs",
        };
        foreach (var relative in customModalFiles)
        {
            var text = File.ReadAllText(Path.Combine(root, relative));
            Assert(text.Contains("ModalBackdrop.ShowModal", StringComparison.Ordinal),
                $"custom modal routes through ModalBackdrop: {relative}");
        }

        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(
                     Path.Combine(root, "src", "CyberSnap"), "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative is "src/CyberSnap/UI/ModalBackdrop.cs"
                or "src/CyberSnap/Capture/ZoomCaptureRequest.cs"
                or "src/CyberSnap/App/App.Capture.cs")
                continue;

            var lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                if (lines[index].TrimStart().StartsWith("//", StringComparison.Ordinal))
                    continue;
                if (!lines[index].Contains(".ShowDialog(", StringComparison.Ordinal))
                    continue;
                string context = string.Join("\n", lines.Skip(Math.Max(0, index - 60)).Take(61));
                if (Regex.IsMatch(context, @"\b(?:OpenFileDialog|SaveFileDialog|OpenFolderDialog|FolderBrowserDialog|PrintDialog)\b"))
                    continue;
                violations.Add($"{relative}:{index + 1}");
            }
        }
        Assert(violations.Count == 0,
            "every custom modal call site uses ModalBackdrop instead of raw ShowDialog"
            + (violations.Count > 0 ? ": " + string.Join(", ", violations) : string.Empty));
    }

    private static void CheckModalBackdropWpfRuntime()
    {
        var owner = new Window
        {
            Width = 300,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 90,
            Top = 90,
            ShowInTaskbar = false
        };
        owner.Show();
        Pump();
        try
        {
            Theme.SetMode(AppThemeMode.Light);
            Theme.ApplyTo(Application.Current.Resources);
            var dialog = new Window
            {
                Width = 170,
                Height = 110,
                Owner = owner,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false
            };
            bool sawBackdrop = false;
            Color? dim = null;
            string? failure = null;
            int ticks = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            timer.Tick += (_, _) =>
            {
                try
                {
                    if (!dialog.IsVisible)
                    {
                        if (++ticks > 200) { timer.Stop(); dialog.Close(); }
                        return;
                    }
                    var backdrop = Application.Current.Windows.Cast<Window>().FirstOrDefault(w =>
                        !ReferenceEquals(w, dialog) && w.Owner == owner && w.IsVisible);
                    if (backdrop is null)
                    {
                        if (++ticks > 200) { timer.Stop(); dialog.Close(); }
                        return;
                    }
                    sawBackdrop = true;
                    if (backdrop.Content is Border { Background: SolidColorBrush brush })
                        dim = brush.Color;
                    Assert(!backdrop.ShowInTaskbar && !backdrop.ShowActivated && !backdrop.IsHitTestVisible,
                        "WPF modal veil is non-activating, hit-test-free and absent from the taskbar");
                    timer.Stop();
                    dialog.Close();
                }
                catch (Exception ex)
                {
                    failure = ex.ToString();
                    timer.Stop();
                    try { dialog.Close(); } catch { }
                }
            };
            timer.Start();
            ModalBackdrop.ShowModal(dialog);
            timer.Stop();
            Assert(failure is null, failure ?? "WPF modal loop did not fail");
            Assert(sawBackdrop && dim is not null &&
                   Math.Abs(dim.Value.A - Math.Round(0.36 * 255)) <= 1,
                "light WPF modal shows a plain 36% black veil while open");
            Assert(!Application.Current.Windows.Cast<Window>().Any(w => w.Owner == owner && w.IsVisible),
                "WPF modal veil closes with the dialog");
        }
        finally
        {
            owner.Close();
            Pump();
            Theme.SetMode(AppThemeMode.Dark);
            Theme.ApplyTo(Application.Current.Resources);
        }
    }

    private static void CheckModalBackdropNativeRuntime()
    {
        Theme.SetMode(AppThemeMode.Dark);
        Theme.ApplyTo(Application.Current.Resources);
        using var owner = new Forms.Form
        {
            AutoScaleMode = Forms.AutoScaleMode.None,
            StartPosition = Forms.FormStartPosition.Manual,
            Location = new Drawing.Point(160, 140),
            Size = new Drawing.Size(320, 220),
            ShowInTaskbar = false,
            FormBorderStyle = Forms.FormBorderStyle.FixedSingle,
            Text = "Modal owner"
        };
        owner.Show();
        Pump();
        try
        {
            var backdrop = ModalBackdrop.CreateNativeBackdrop(owner.Handle);
            Assert(backdrop is not null, "native WinForms owner receives a modal veil");
            Assert(!typeof(Forms.Form).IsAssignableFrom(backdrop!.GetType()),
                "native modal veil is a plain layered window, not a WinForms form with an unpainted white first frame");
            backdrop!.Show();
            Pump();
            try
            {
                Assert(backdrop.Visible && !backdrop.ShowInTaskbar,
                    "native modal veil is visible without a taskbar entry");
                Assert(Math.Abs(backdrop.Opacity - 0.52) < 0.02,
                    "native dark modal veil uses 52% black");
                int style = User32.GetWindowLongA(backdrop.Handle, User32.GWL_EXSTYLE);
                Assert((style & User32.WS_EX_NOACTIVATE) != 0 &&
                       (style & User32.WS_EX_TOOLWINDOW) != 0 &&
                       (style & User32.WS_EX_LAYERED) != 0 && !backdrop.ShowInTaskbar,
                    "native modal veil is layered, never activates and stays out of Alt+Tab");
                Assert(User32.GetWindow(backdrop.Handle, 4) == owner.Handle,
                    "native modal veil is owned by the WinForms window");
                var bounds = owner.Bounds;
                Assert(Math.Abs(backdrop.Left - bounds.Left) <= 2 &&
                       Math.Abs(backdrop.Top - bounds.Top) <= 2 &&
                       Math.Abs(backdrop.Width - bounds.Width) <= 2 &&
                       Math.Abs(backdrop.Height - bounds.Height) <= 2,
                    "native modal veil covers the owner bounds");
                owner.Left += 35;
                owner.Top += 20;
                Pump();
                Assert(Math.Abs(backdrop.Left - owner.Left) <= 2 &&
                       Math.Abs(backdrop.Top - owner.Top) <= 2,
                    "native modal veil follows owner movement");
            }
            finally
            {
                backdrop.Close();
                Pump();
                Assert(!backdrop.Visible || backdrop.IsDisposed,
                    "native modal veil closes with the modal");
            }

            Theme.SetMode(AppThemeMode.Light);
            Theme.ApplyTo(Application.Current.Resources);
            var dialog = new Window
            {
                Width = 180,
                Height = 120,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false
            };
            bool sawVeil = false;
            bool nonActivating = false;
            string? failure = null;
            int ticks = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            timer.Tick += (_, _) =>
            {
                try
                {
                    if (!dialog.IsVisible)
                    {
                        if (++ticks > 200) { timer.Stop(); dialog.Close(); }
                        return;
                    }
                    var owned = VisibleWindowsOwnedBy(owner.Handle);
                    var dialogHandle = new WindowInteropHelper(dialog).Handle;
                    var veil = owned.FirstOrDefault(hwnd => hwnd != dialogHandle);
                    if (veil == IntPtr.Zero)
                    {
                        if (++ticks > 200) { timer.Stop(); dialog.Close(); }
                        return;
                    }
                    sawVeil = true;
                    int style = User32.GetWindowLongA(veil, User32.GWL_EXSTYLE);
                    nonActivating = (style & User32.WS_EX_NOACTIVATE) != 0 &&
                                    (style & User32.WS_EX_TOOLWINDOW) != 0;
                    timer.Stop();
                    dialog.Close();
                }
                catch (Exception ex)
                {
                    failure = ex.ToString();
                    timer.Stop();
                    try { dialog.Close(); } catch { }
                }
            };
            timer.Start();
            ModalBackdrop.ShowModal(dialog, owner.Handle);
            timer.Stop();
            Assert(failure is null, failure ?? "native modal loop did not fail");
            Assert(sawVeil && nonActivating,
                "native-owned modal shows its non-activating veil while open");
            Pump();
            Assert(VisibleWindowsOwnedBy(owner.Handle).Count == 0,
                "native-owned modal veil closes with the dialog");
        }
        finally
        {
            owner.Close();
            Pump();
            Theme.SetMode(AppThemeMode.Dark);
            Theme.ApplyTo(Application.Current.Resources);
        }
    }

    private static List<IntPtr> VisibleWindowsOwnedBy(IntPtr ownerHandle)
    {
        var result = new List<IntPtr>();
        User32.EnumWindows((hwnd, _) =>
        {
            if (User32.IsWindowVisible(hwnd) && User32.GetWindow(hwnd, 4) == ownerHandle)
                result.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return result;
    }
}
