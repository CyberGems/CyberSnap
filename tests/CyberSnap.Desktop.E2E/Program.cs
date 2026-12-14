using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace CyberSnap.Desktop.E2E;

/// <summary>
/// Desktop end-to-end test for CyberSnap.
///
/// It starts the real built application with an isolated profile
/// (<c>CYBERSNAP_USER_DATA_DIR</c>), drives the real Settings window through UI
/// Automation (FlaUI), opens the Gallery, About and Achievements windows from
/// the title-bar More menu, closes the app and then reads settings.json to prove
/// the change reached disk. The profile is removed in a finally block, so a
/// failure never leaves user-visible state behind.
///
/// The window is frameless (WindowStyle=None), so windows are located by their
/// AutomationProperties names and window titles rather than by native chrome.
/// </summary>
internal static class Program
{
    private const string UserDataVariable = "CYBERSNAP_USER_DATA_DIR";
    private const int StartupTimeoutMs = 60_000;

    private static int Main()
    {
        var repoRoot = ResolveRepoRoot();
        var exePath = Path.Combine(repoRoot, "src", "CyberSnap", "bin", "Debug",
            "net10.0-windows10.0.19041.0", "CyberSnap.exe");
        if (!File.Exists(exePath))
        {
            Fail($"CyberSnap.exe not found at {exePath}. Build src/CyberSnap first.");
            return 1;
        }

        var profile = Path.Combine(Path.GetTempPath(), "cybersnap-desktop-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        try
        {
            RunScenario(exePath, profile);
            Console.WriteLine("E2E PASS: isolated profile, Settings, Gallery, About and Achievements windows, theme change persisted and reloaded");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("E2E FAIL: " + ex);
            return 1;
        }
        finally
        {
            TryDelete(profile);
        }
    }

    private static void RunScenario(string exePath, string profile)
    {
        // A profile that already completed setup and starts in Dark. The wizard
        // would otherwise be modal on first run and block every interaction.
        WriteSettings(profile, themeMode: 1, hasCompletedSetup: true);

        var startInfo = new ProcessStartInfo(exePath)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exePath)!,
            Arguments = "--settings"
        };
        startInfo.Environment[UserDataVariable] = profile;
        // Ask the app to shut down through its own clean path when this file
        // appears. An unattended session cannot reliably reach the tray menu,
        // and killing the process would skip the settings flush this test exists
        // to verify.
        var quitFile = Path.Combine(profile, "quit-request");
        startInfo.Environment["CYBERSNAP_E2E_TEST_QUIT_FILE"] = quitFile;

        using var app = Application.Launch(startInfo);
        using var automation = new UIA3Automation();

        try
        {
            var window = WaitForWindow(automation, app, TimeSpan.FromMilliseconds(StartupTimeoutMs), "Configuration");
            Console.WriteLine("Opened: " + window.Title);

            // Resolve the window again on every pass while waiting for its
            // children: a frameless window found by caption can stay empty.
            // The lookup can time out while the window is busy (for example
            // right after a theme change), which the caller retries.
            AutomationElement? ResolveWindow()
            {
                var handle = FindWindowHandle(app.ProcessId, "Configuration");
                if (handle == IntPtr.Zero)
                    return null;
                try
                {
                    return automation.FromHandle(handle);
                }
                catch (Exception)
                {
                    return null;
                }
            }

            // Real input: click the Light theme card by its accessible name.
            var lightCard = WaitForElement(automation, ResolveWindow, "Light theme", TimeSpan.FromSeconds(30));
            Click(lightCard);
            Thread.Sleep(1500); // let the debounced settings write flush

            // The click must also change the running UI, not only a variable.
            var selected = WaitForElement(automation, ResolveWindow, "Light theme", TimeSpan.FromSeconds(10));
            Assert(IsSelected(selected), "The Light theme card should be selected after clicking it.");

            // The More menu is the real entry point to the other windows, so
            // drive it instead of calling app internals: each window is opened
            // the same way a user opens it.
            OpenMenuPath(automation, app.ProcessId, ResolveWindow, "Capture Gallery...");
            var gallery = WaitForWindow(automation, app, TimeSpan.FromSeconds(30), "Gallery");
            Console.WriteLine("Opened: " + gallery.Title);
            WaitForElement(automation, () => WindowByTitle(automation, app.ProcessId, "Gallery"),
                "Select gallery items", TimeSpan.FromSeconds(20));
            CloseAndWaitForWindow(gallery, app.ProcessId, "Gallery");

            OpenMenuPath(automation, app.ProcessId, ResolveWindow, "Help", "About CyberSnap...");
            var about = WaitForWindow(automation, app, TimeSpan.FromSeconds(30), "About");
            Console.WriteLine("Opened: " + about.Title);
            WaitForElement(automation, () => WindowByTitle(automation, app.ProcessId, "About"),
                "Check Now", TimeSpan.FromSeconds(20));
            CloseAndWaitForWindow(about, app.ProcessId, "About");

            OpenMenuPath(automation, app.ProcessId, ResolveWindow, "Achievements...");
            var achievements = WaitForWindow(automation, app, TimeSpan.FromSeconds(30), "Achievements");
            Console.WriteLine("Opened: " + achievements.Title);
            CloseAndWaitForWindow(achievements, app.ProcessId, "Achievements");

            CloseWindow(window, automation, quitFile);
            WaitForExit(app, TimeSpan.FromSeconds(20));
        }
        finally
        {
            if (!app.HasExited)
                app.Kill();
        }

        // Provenance: the value must be in settings.json, not just in the UI.
        var saved = ReadThemeMode(profile);
        Assert(saved == 2, $"settings.json should store Light (2) but stores {saved}");

        // Relaunch over the same profile: the UI must come up in Light, which can
        // only happen if the value was read back from disk. The previous quit
        // request must be cleared first, or the new instance would leave at once.
        File.Delete(quitFile);
        using var second = Application.Launch(startInfo);
        using var automation2 = new UIA3Automation();
        try
        {
            var window = WaitForWindow(automation2, second, TimeSpan.FromMilliseconds(StartupTimeoutMs), "Configuration");
            var light = WaitForElement(window, automation2, "Light theme", TimeSpan.FromSeconds(20));
            Assert(light.Patterns.SelectionItem.PatternOrDefault is not null ||
                   light.Patterns.Selection.PatternOrDefault is not null,
                   "Light theme card should expose a selection pattern");
            var isSelected = IsSelected(light);
            Assert(isSelected, "Light theme card should be selected after the relaunch");

            CloseWindow(window, automation2, quitFile);
            WaitForExit(second, TimeSpan.FromSeconds(20));
        }
        finally
        {
            if (!second.HasExited)
                second.Kill();
        }
    }

    private static bool IsSelected(AutomationElement element)
    {
        if (element.Patterns.SelectionItem.PatternOrDefault is { } item)
            return item.IsSelected.Value;
        return false;
    }

    private static void Click(AutomationElement element)
    {
        if (element.Patterns.Invoke.PatternOrDefault is { } invoke)
        {
            invoke.Invoke();
            return;
        }
        element.Click();
    }

    private static Window WaitForWindow(UIA3Automation automation, Application app, TimeSpan timeout, string titleFragment)
    {
        var deadline = DateTime.UtcNow + timeout;
        string? lastError = null;
        while (DateTime.UtcNow < deadline)
        {
            if (app.HasExited)
                throw new InvalidOperationException("The app exited before its Settings window appeared.");

            try
            {
                // Resolve the window from its native handle. Enumerating the whole
                // UIA tree of a busy frameless window can time out, while a handle
                // lookup addresses exactly one window.
                var handle = FindWindowHandle(app.ProcessId, titleFragment);
                if (handle == IntPtr.Zero)
                {
                    Thread.Sleep(300);
                    continue;
                }
                var element = automation.FromHandle(handle);
                if (element is not null && SafeTitle(element).Contains(titleFragment, StringComparison.OrdinalIgnoreCase))
                {
                    var window = element.AsWindow();
                    window.WaitUntilClickable(TimeSpan.FromSeconds(10));
                    return window;
                }
            }
            catch (Exception ex)
            {
                // The window may exist but not be ready for automation yet.
                lastError = ex.Message;
            }
            Thread.Sleep(300);
        }
        throw new TimeoutException(
            $"Window containing '{titleFragment}' did not appear." + (lastError is null ? "" : $" Last error: {lastError}"));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    /// <summary>First visible top-level window of the process whose caption contains the fragment.</summary>
    private static IntPtr FindWindowHandle(int processId, string titleFragment)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            GetWindowThreadProcessId(hWnd, out var owner);
            if (owner != processId)
                return true;

            var caption = new System.Text.StringBuilder(512);
            GetWindowText(hWnd, caption, caption.Capacity);
            var text = caption.ToString();
            if (text.Contains(titleFragment, StringComparison.OrdinalIgnoreCase))
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// A window can be destroyed between enumeration and the property read,
    /// which surfaces as HRESULT 0x80040201. Such an entry is simply skipped;
    /// the polling loop picks the real window up on the next pass.
    /// </summary>
    private static string SafeTitle(AutomationElement window)
    {
        try
        {
            return window?.Name ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static AutomationElement WaitForElement(Window window, UIA3Automation automation, string name, TimeSpan timeout)
    {
        return WaitForElement(automation, () => window, name, timeout);
    }

    /// <summary>
    /// Polls for a descendant by accessible name.
    ///
    /// The resolver is invoked on every pass: a frameless WPF window can be
    /// found by its caption before it has published any UI Automation children,
    /// and holding on to that early element keeps it empty forever. Re-resolving
    /// from the native handle makes each pass look at the current tree.
    /// </summary>
    private static AutomationElement WaitForElement(UIA3Automation automation, Func<AutomationElement?> resolve, string name, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        var seen = new List<string>();
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                var root = resolve();
                if (root is not null)
                {
                    var element = root.FindFirstDescendant(cf => cf.ByName(name));
                    if (element is not null)
                        return element;
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // The window is still settling; retry on the next pass.
            }
            Thread.Sleep(300);
        }

        try
        {
            var root = resolve();
            seen = root is null
                ? new List<string>()
                : root.FindAllDescendants()
                    .Where(e => !string.IsNullOrWhiteSpace(e.Name))
                    .Select(e => e.Name)
                    .Distinct()
                    .Take(40)
                    .ToList();
        }
        catch (Exception)
        {
            // Diagnostics must not mask the real timeout.
        }
        throw new TimeoutException($"Element '{name}' not found. Visible names: {string.Join(", ", seen)}");
    }

    /// <summary>
    /// Resolve a top-level window by a fragment of its caption. Returns null
    /// while the window is busy or still settling, so callers can retry.
    /// </summary>
    private static AutomationElement? WindowByTitle(UIA3Automation automation, int processId, string titleFragment)
    {
        var handle = FindWindowHandle(processId, titleFragment);
        if (handle == IntPtr.Zero)
            return null;
        try
        {
            return automation.FromHandle(handle);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the title-bar More menu and follows a path of menu items. The last
    /// item is invoked; earlier items are expanded as submenus.
    /// </summary>
    private static void OpenMenuPath(UIA3Automation automation, int processId, Func<AutomationElement?> resolveWindow, params string[] items)
    {
        var more = WaitForElement(automation, resolveWindow, "More", TimeSpan.FromSeconds(10));
        Click(more);

        for (var i = 0; i < items.Length; i++)
        {
            var item = WaitForElementInProcessWindows(automation, processId, items[i], TimeSpan.FromSeconds(15));
            if (i == items.Length - 1)
                Click(item);
            else
                Expand(item);
        }
    }

    private static void Expand(AutomationElement element)
    {
        if (element.Patterns.ExpandCollapse.PatternOrDefault is { } expand)
        {
            expand.Expand();
            return;
        }
        Click(element);
    }

    /// <summary>
    /// Polls every top-level window of the process for a descendant with the
    /// given accessible name. Menu popups are separate top-level windows, so a
    /// search scoped to the main window would never see them.
    /// </summary>
    private static AutomationElement WaitForElementInProcessWindows(UIA3Automation automation, int processId, string name, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                foreach (var root in automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(processId)))
                {
                    try
                    {
                        var element = root.FindFirstDescendant(cf => cf.ByName(name));
                        if (element is not null)
                            return element;
                    }
                    catch (System.Runtime.InteropServices.COMException)
                    {
                        // The popup is still settling; retry on the next pass.
                    }
                }
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // The desktop tree changed while enumerating; retry.
            }
            Thread.Sleep(200);
        }

        var seen = new List<string>();
        try
        {
            foreach (var root in automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(processId)))
            {
                try
                {
                    seen.Add("[window] " + (root.Name ?? ""));
                    seen.AddRange(root.FindAllDescendants()
                        .Where(e => !string.IsNullOrWhiteSpace(e.Name))
                        .Select(e => e.Name)
                        .Distinct()
                        .Take(40));
                }
                catch (System.Runtime.InteropServices.COMException)
                {
                    // A window can vanish while the dump is collected.
                }
            }
        }
        catch (Exception)
        {
            // Diagnostics must not mask the real timeout.
        }
        throw new TimeoutException($"Element '{name}' not found in any window of process {processId}. Visible names: {string.Join(", ", seen)}");
    }

    /// <summary>
    /// Closes a window and waits until its native handle is gone, so the next
    /// lookup cannot match a stale window.
    /// </summary>
    private static void CloseAndWaitForWindow(Window window, int processId, string titleFragment)
    {
        window.Close();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (FindWindowHandle(processId, titleFragment) == IntPtr.Zero)
                return;
            Thread.Sleep(200);
        }
        throw new TimeoutException($"Window '{titleFragment}' did not close.");
    }

    private static void CloseWindow(Window window, UIA3Automation automation, string quitFile)
    {
        // The app keeps running in the tray when Settings closes, and an
        // unattended session cannot reliably open the tray menu. The watcher
        // registered by CYBERSNAP_E2E_TEST_QUIT_FILE runs the same clean
        // Shutdown() the tray Quit item uses, which flushes settings first.
        window.Close();
        File.WriteAllText(quitFile, "quit");
    }

    private static void WaitForExit(Application app, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (app.HasExited)
                return;
            Thread.Sleep(200);
        }
        throw new TimeoutException("The app did not exit after closing its Settings window.");
    }

    private static void WriteSettings(string profile, int themeMode, bool hasCompletedSetup)
    {
        // InterfaceLanguage is pinned to English so the window title is the
        // documented "CyberSnap · Configuration" constant regardless of the
        // machine's locale, keeping the locator deterministic.
        var payload = new
        {
            HasCompletedSetup = hasCompletedSetup,
            ThemeMode = themeMode,
            InterfaceLanguage = "en"
        };
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(profile, "settings.json"), JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static int ReadThemeMode(string profile)
    {
        var path = Path.Combine(profile, "settings.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("ThemeMode").GetInt32();
    }

    private static string ResolveRepoRoot()
    {
        // Walk up to the directory that holds the solution. .git is a file in a
        // worktree, so test for the solution marker instead of a directory.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CyberSnap.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static void TryDelete(string directory)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, recursive: true);
                return;
            }
            catch (IOException)
            {
                // The app may still hold a log or settings handle briefly.
                Thread.Sleep(300);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(300);
            }
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void Fail(string message)
    {
        Console.Error.WriteLine("E2E FAIL: " + message);
    }
}
