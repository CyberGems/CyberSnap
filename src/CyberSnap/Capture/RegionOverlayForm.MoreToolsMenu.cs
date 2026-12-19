using System;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
using System.Collections.Generic;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.Capture;

public sealed partial class RegionOverlayForm
{
    public event Action<List<string>>? EnabledToolsChanged;

    private ContextMenuStrip? _toolbarContextMenu;
    private ContextMenuStrip? _confirmContextMenu;
    private QuickStartGuide? _quickStartGuide;
    private bool _quickStartGuideWasCapture;
    private bool _highlightMenuActivatorForGuide;
    private DateTime _menuActivatorPulseStart;
    private System.Windows.Forms.Timer? _menuActivatorPulseTimer;

    private void ShowQuickStartGuide() => ShowQuickStartGuideAt(GetQuickStartAnchorLocal());

    /// <summary>Opens the modal shortcuts sheet above the topmost capture overlay.</summary>
    private void OpenShortcutsSheet()
    {
        if (IsDisposed || Disposing || !Visible)
            return;

        DismissQuickStartGuide();
        HideToolbarTooltip();
        if (_toolbarContextMenu is { Visible: true })
            _toolbarContextMenu.Close();
        if (_confirmContextMenu is { Visible: true })
            _confirmContextMenu.Close();

        bool previousAllowDeactivation = _allowDeactivation;
        bool previousConfirmOpen = _overlayConfirmOpen;
        _allowDeactivation = true;
        _overlayConfirmOpen = true;

        var hook = _escapeHook;
        bool hookSuspended = false;
        void Restore()
        {
            if (hook is not null && hookSuspended)
                hook.Suspended = false;
            _overlayConfirmOpen = previousConfirmOpen;
            _allowDeactivation = previousAllowDeactivation;
            if (!IsDisposed && !Disposing && Visible && !_allowDeactivation)
            {
                try { Activate(); Focus(); } catch { }
            }
        }

        if (hook is not null)
        {
            hook.Suspended = true;
            hookSuspended = true;
        }

        if (System.Windows.Application.Current is not App app)
        {
            Restore();
            return;
        }
        try { app.ShowShortcuts(ownerHandle: Handle, closed: Restore); }
        catch { Restore(); }
    }

    private void ShowQuickStartGuideAt(Rectangle anchorLocal)
    {
        if (_quickStartGuide != null && _quickStartGuide.Visible)
        {
            _quickStartGuide.Close();
            return;
        }

        if (anchorLocal.Width <= 0 || anchorLocal.Height <= 0)
            return;

        _quickStartGuide ??= new QuickStartGuide();

        var anchorScreen = new Rectangle(
            _virtualBounds.X + anchorLocal.X,
            _virtualBounds.Y + anchorLocal.Y,
            anchorLocal.Width,
            anchorLocal.Height);

        // Bubble above the logo when the toolbar is at the bottom or side; below when docked top.
        var tailDir = CaptureDockSide != CaptureDockSide.Top
            ? QuickStartGuide.TailDirection.Down
            : QuickStartGuide.TailDirection.Up;

        _quickStartGuideWasCapture = !_isConfirmingSelection;
        _quickStartGuide.ShowNear(this, anchorScreen, tailDir,
            _isConfirmingSelection ? QuickStartGuide.GuideMode.Confirmation : QuickStartGuide.GuideMode.Capture,
            _isConfirmingSelection ? GetConfirmationGuideContext() : null);
        _quickStartGuide.FormClosed -= OnQuickStartGuideClosed;
        _quickStartGuide.FormClosed += OnQuickStartGuideClosed;
        StartMenuActivatorPulse();
    }

    private void OnQuickStartGuideClosed(object? sender, FormClosedEventArgs e)
    {
        if (_quickStartGuide != null)
        {
            _quickStartGuide.FormClosed -= OnQuickStartGuideClosed;
            _quickStartGuide = null;
        }

        StopMenuActivatorPulse();

        // First dismissal (auto or manual) marks the guide as seen so it does not re-auto-open.
        if (_quickStartGuideWasCapture) QuickStartGuideDismissed?.Invoke();
    }

    private void StartMenuActivatorPulse()
    {
        _highlightMenuActivatorForGuide = true;
        _menuActivatorPulseStart = DateTime.UtcNow;
        if (_menuActivatorPulseTimer == null)
        {
            _menuActivatorPulseTimer = new System.Windows.Forms.Timer { Interval = UiChrome.FrameIntervalMs };
            _menuActivatorPulseTimer.Tick += (_, _) =>
            {
                if (!_highlightMenuActivatorForGuide || IsDisposed || Disposing)
                {
                    StopMenuActivatorPulse();
                    return;
                }
                InvalidateMenuActivatorArea();
            };
        }
        _menuActivatorPulseTimer.Start();
        InvalidateMenuActivatorArea();
    }

    private void StopMenuActivatorPulse()
    {
        _highlightMenuActivatorForGuide = false;
        try { _menuActivatorPulseTimer?.Stop(); } catch { }
        if (_menuActivatorPulseTimer != null)
        {
            try { _menuActivatorPulseTimer.Dispose(); } catch { }
            _menuActivatorPulseTimer = null;
        }
        if (!IsDisposed && !Disposing)
            InvalidateMenuActivatorArea();
    }

    private void InvalidateMenuActivatorArea()
    {
        // Toolbar is a separate layered form that only redraws when render version bumps.
        // Invalidate alone does nothing — must MarkToolbarRenderDirty + UpdateSurface.
        UpdateToolbarSurfaceOnly();
    }

    private Rectangle GetQuickStartAnchorLocal()
    {
        // Prefer the painted logo; brand column is a solid fallback after CalcToolbar.
        if (_logoRect.Width > 0 && _logoRect.Height > 0)
            return _logoRect.Width > 0 && _brandRect.Width > 0
                ? Rectangle.Union(_logoRect, _brandRect)
                : _logoRect;
        if (_brandRect.Width > 0 && _brandRect.Height > 0)
            return _brandRect;
        // Last resort: left edge of the toolbar surface.
        if (_toolbarRect.Width > 0)
            return new Rectangle(_toolbarRect.X + 4, _toolbarRect.Y + 4, 24, 24);
        return Rectangle.Empty;
    }

    /// <summary>
    /// First-run: open the talk-bubble guide once the toolbar logo has a valid anchor.
    /// </summary>
    private void TryAutoShowQuickStartGuide()
    {
        if (IsDisposed || Disposing || !Visible || _isConfirmingSelection)
            return;

        var settings = SettingsService.LoadStatic();
        if (settings == null || settings.HasSeenQuickStartGuide)
            return;

        if (_quickStartGuide != null && _quickStartGuide.Visible)
            return;

        // Ensure logo/brand rects exist (painted during toolbar surface update).
        EnsureToolbarReady();
        try { _toolbarForm?.UpdateSurface(); } catch { }

        if (GetQuickStartAnchorLocal().IsEmpty)
            return;

        ShowQuickStartGuide();
    }

    private void DismissQuickStartGuide()
    {
        if (_quickStartGuide != null && _quickStartGuide.Visible)
            _quickStartGuide.Close();
    }

    private void ShowToolbarContextMenu(int buttonIndex, Point clickLocation)
    {
        HideToolbarTooltip();
        if (_isConfirmingSelection && buttonIndex < 0)
        {
            ShowConfirmationOptionsMenu(clickLocation);
            return;
        }
        ToolDef? tool = null;
        bool isHideable = buttonIndex >= 0 &&
                          buttonIndex != ColorButtonIndex &&
                          buttonIndex != StrokeWidthButtonIndex &&
                          buttonIndex != CloseButtonIndex;

        if (isHideable)
        {
            if (buttonIndex < _mainBarTools.Length)
            {
                tool = _mainBarTools[buttonIndex];
            }
            else if (buttonIndex >= CloseButtonIndex + 1 && buttonIndex < BtnCount)
            {
                int flyoutIdx = buttonIndex - (CloseButtonIndex + 1);
                if (flyoutIdx >= 0 && flyoutIdx < _flyoutTools.Length)
                    tool = _flyoutTools[flyoutIdx];
            }
        }

        var settings = Services.SettingsService.LoadStatic();
        if (settings == null) return;

        var currentlyEnabled = settings.EnabledTools ?? ToolDef.DefaultEnabledIds();

        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 200);
        menu.Font = UiChrome.ChromeFont(11.0f); // unified style with confirm context menu
        _toolbarContextMenu = menu;
        menu.Closed += (s, e) => {
            _lastContextMenuClosedTime = DateTime.UtcNow;
            _lastContextMenuBtnIndex = buttonIndex;
            _toolbarContextMenu = null;
        };

        // Compute hidden tools early — needed for header separators and Restore item below
        var allTools = ToolDef.AllTools;
        var hiddenTools = allTools.Where(t => !currentlyEnabled.Contains(t.Id)
            && (!_isConfirmingSelection || t.Group == 1)).ToList();
        bool isClickOnConfirmDock = _isConfirmingSelection && !_confirmChromeWrapperRect.IsEmpty && _confirmChromeWrapperRect.Contains(clickLocation);
        bool isClickOnCaptureDock = !_isConfirmingSelection;
        if (isClickOnConfirmDock || isClickOnCaptureDock)
        {
            // Exclude individual hidden annotation tools from the capture/confirm modes dock menus
            hiddenTools = hiddenTools.Where(t => t.Group != 1).ToList();
        }

        // CyberSnap header — always shown when a system button or toolbar background is clicked
        if (tool == null)
        {
            string? systemButtonName = null;
            string? systemIconId = null;
            if (buttonIndex == StrokeWidthButtonIndex)
            {
                systemButtonName = LocalizationService.Translate("Shape stroke width");
                systemIconId = "ruler";
            }
            else if (buttonIndex == ColorButtonIndex)
            {
                systemButtonName = LocalizationService.Translate("Active drawing and text color");
                systemIconId = "picker";
            }
            else if (buttonIndex == CloseButtonIndex)
            {
                systemButtonName = LocalizationService.Translate("Cancel");
                systemIconId = "signOut";
            }

            if (systemButtonName != null)
            {
                // Button reference line — shows the icon for visual context
                var sysLine = string.Format(
                    LocalizationService.Translate("{0} button · Always visible"),
                    systemButtonName);
                var refItem = WindowsMenuRenderer.Item(sysLine, iconId: systemIconId, iconSize: 24);
                refItem.Enabled = false;
                menu.Items.Add(refItem);
                menu.Items.Add(new ToolStripSeparator());
            }
            else
            {
                var headerText = $"CyberSnap  {Services.UpdateService.GetCurrentVersionLabel()}";

                var headerLabel = new ToolStripLabel(headerText)
                {
                    ForeColor = UiChrome.SurfaceTextMuted,
                    Font = UiChrome.ChromeFont(8.5f),
                    Padding = new System.Windows.Forms.Padding(10, 12, 0, 2),
                    AutoSize = true,
                };
                menu.Items.Add(headerLabel);
                menu.Items.Add(new ToolStripSeparator());
            }
        }

        // 2. Hide option (only if hideable button with tool clicked)
        if (tool != null)
        {
            var toolIconId = tool.Id switch { "crop" => "rect", "rect" => "captureRect", "scroll" => "scrollCapture", var id => id };
            var hideText = string.Format(
                LocalizationService.Translate("Hide \"{0}\""),
                LocalizationService.Translate(tool.Label));
            var hideItem = WindowsMenuRenderer.Item(hideText, iconId: toolIconId, iconSize: 24);
            hideItem.Click += (s, e) => {
                HideTool(tool.Id);
                _toolbarContextMenu?.Close();
            };

            // Don't allow hiding the last capture tool
            if (tool.Group == 0)
            {
                var captureToolsCount = currentlyEnabled.Count(id => ToolDef.AllTools.Any(t => t.Id == id && t.Group == 0));
                if (captureToolsCount <= 1)
                {
                    hideItem.Enabled = false;
                    hideItem.ToolTipText = LocalizationService.Translate("Keep at least one capture button enabled.");
                }
            }
            menu.Items.Add(hideItem);
            menu.Items.Add(new ToolStripSeparator());
        }

        // 3. Show Hidden — rendered as a flat section, NOT a nested submenu.
        // single window that spans every monitor, so on a multi-monitor setup with mixed DPI the
        // WinForms ToolStripDropDown places a second-level submenu on the wrong monitor and swallows
        // its first hover (per-monitor-DPI support for ToolStrip is known to be unreliable). Listing
        // the hidden tools inline sidesteps that entire class of bug.

        // When annotation tools are bulk-hidden, don't flood the menu with every
        // individual annotation tool. Confirmation preferences manage toolbar visibility separately.
        // Capture tools hidden one-by-one still appear here.
        var annotationToolsEnabled = currentlyEnabled.Count(id => ToolDef.AllTools.Any(t => t.Id == id && t.Group == 1));
        if (annotationToolsEnabled == 0)
            hiddenTools = hiddenTools.Where(t => t.Group != 1).ToList();

        if (hiddenTools.Count > 0)
        {
            // Capture bar speaks in "buttons"; the confirm-dock (annotation chrome) keeps
            // "tools" for the annotation set. Same items, just localized to the bar.
            bool captionAsButtons = !_isConfirmingSelection;
            AddRestoreHiddenToolsItem(menu, hiddenTools.Count, captionAsButtons);

            var headerText = LocalizationService.Translate(
                captionAsButtons ? "Hidden buttons:" : "Hidden tools:");
            var header = WindowsMenuRenderer.Item(headerText, iconId: null, iconSize: 24);
            header.Enabled = false;
            menu.Items.Add(header);

            foreach (var hTool in hiddenTools)
            {
                var toolItem = WindowsMenuRenderer.Item(LocalizationService.Translate(hTool.Label), iconId: "add", iconSize: 24);
                toolItem.Padding = new Padding(24, 0, 0, 0);
                var targetId = hTool.Id;
                toolItem.Click += (s, e) => {
                    ShowTool(targetId);
                    _toolbarContextMenu?.Close();
                };
                menu.Items.Add(toolItem);
            }
        }

        // Toolbar dock — flat radio section (no nested submenu: multi-monitor DPI).
        // Only shown on the capture bar's general menu (⋮ activator), not when right-clicking individual tool buttons.
        if (!ShowAnnotationChrome && buttonIndex < 0)
            AddToolbarDockMenuSection(menu);

        if (!_isConfirmingSelection)
        {
            // Help banners toggle
            AddMenuSeparatorIfNeeded(menu);
            var bannersEnabled = settings.ShowToolBanners;
            var bannersText = LocalizationService.Translate("Show help banners");
            var bannersItem = WindowsMenuRenderer.Item(bannersText, iconId: bannersEnabled ? "check" : null, iconSize: 24);
            bannersItem.Click += (s, e) =>
            {
                // Toggle the shared app settings instance (a throwaway svc re-loads from disk on
                // dispose and can overwrite the very value we just wrote, so the toggle "sticks" but
                // banners never come back). Keep the live master flag in sync.
                var app = (App)Application.Current;
                app.SettingsService.Load();
                var newValue = !app.SettingsService.Settings.ShowToolBanners;
                app.SettingsService.Settings.ShowToolBanners = newValue;
                StandaloneToolBanner.Enabled = newValue;
                app.SettingsService.Save();
                app.SettingsService.FlushPendingWrites();

                _toolbarContextMenu?.Close();
            };
            menu.Items.Add(bannersItem);
        }

        // Quick-start guide (always available after first run; re-opens the talk bubble)
        var guideText = LocalizationService.Translate(_isConfirmingSelection ? ConfirmationGuideTitle : "Show quick start guide");
        var guideItem = WindowsMenuRenderer.Item(guideText, iconId: "info", iconSize: 24);
        guideItem.Click += (s, e) =>
        {
            _toolbarContextMenu?.Close();
            // Open after the menu has fully closed so it does not steal the first click.
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed || Disposing || !Visible)
                    return;
                if (_quickStartGuide != null && _quickStartGuide.Visible)
                    return;
                ShowQuickStartGuide();
            }));
        };
        menu.Items.Add(guideItem);

        var shortcutsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Keyboard shortcuts"), iconId: "menu", iconSize: 24);
        shortcutsItem.Name = "keyboard-shortcuts";
        shortcutsItem.Click += (s, e) =>
        {
            _toolbarContextMenu?.Close();
            BeginInvoke(new Action(OpenShortcutsSheet));
        };
        menu.Items.Add(shortcutsItem);

        WindowsMenuRenderer.NormalizeItemWidths(menu, 200, itemHeight: 46);

        var screenPoint = PointToScreen(clickLocation);

        // Anchor just outside the activator / confirm gear so the menu never covers the button.
        if (buttonIndex == -1)
        {
            if (!_menuActivatorRect.IsEmpty && _menuActivatorRect.Contains(clickLocation))
                screenPoint = PointToScreen(new Point(_menuActivatorRect.Right, _menuActivatorRect.Top));
            else if (!_confirmOptionsPillRect.IsEmpty
                     && (_confirmOptionsPillRect.Contains(clickLocation)
                         || (clickLocation.X == _confirmOptionsPillRect.Right
                             && clickLocation.Y == _confirmOptionsPillRect.Top)))
                screenPoint = PointToScreen(new Point(_confirmOptionsPillRect.Right, _confirmOptionsPillRect.Top));
        }

        WindowsMenuRenderer.SetPhysicalIconScale(menu, UI.PopupWindowHelper.GetScaleForPoint(screenPoint).X * UiChrome.UiScale);
        menu.Show(screenPoint);
    }

    /// <summary>Click toggles confirmation preferences. The native menu owns dismissal.</summary>
    private void OpenConfirmOptionsMenu(Point clickLocation)
    {
        HideToolbarTooltip();
        if (_toolbarContextMenu is { Visible: true })
        {
            _toolbarContextMenu.Close();
            return;
        }
        ShowToolbarContextMenu(-1, clickLocation);
    }

    private static void AddMenuSeparatorIfNeeded(ContextMenuStrip menu)
    {
        if (menu.Items.Count == 0) return;
        if (menu.Items[menu.Items.Count - 1] is ToolStripSeparator) return;
        menu.Items.Add(new ToolStripSeparator());
    }

    private void ShowAllTools()
    {
        var enabled = ToolDef.AllTools.Select(t => t.Id).ToList();
        EnabledToolsChanged?.Invoke(enabled);
        SetEnabledTools(enabled);
        RefreshToolbar();
    }

    private void AddRestoreHiddenToolsItem(ContextMenuStrip menu, int hiddenCount, bool captionAsButtons = false)
    {
        // On the capture bar the hidden entries are buttons; on the confirm dock they're tools.
        var restoreText = LocalizationService.Translate(
            captionAsButtons ? "Restore hidden buttons" : "Restore hidden tools");
        var restoreItem = WindowsMenuRenderer.Item(restoreText, iconId: "add", iconSize: 24);
        restoreItem.Enabled = hiddenCount > 0;
        restoreItem.Click += (s, e) => {
            if (_isConfirmingSelection) RestoreHiddenAnnotationTools();
            else ShowAllTools();
            _toolbarContextMenu?.Close();
        };
        menu.Items.Add(restoreItem);
    }

    private void HideTool(string toolId)
    {
        var settings = Services.SettingsService.LoadStatic();
        if (settings == null) return;
        var enabled = (settings.EnabledTools ?? ToolDef.DefaultEnabledIds()).ToList();
        if (enabled.Contains(toolId))
        {
            enabled.Remove(toolId);
            EnabledToolsChanged?.Invoke(enabled);
            SetEnabledTools(enabled);
            if (_isConfirmingSelection)
            {
                if (!_visibleTools.Any(t => t.Group == 1))
                {
                    _showAnnotationToolbar = false;
                    ActivateConfirmFrameMove();
                    ShowAnnotationToolbarChanged?.Invoke(false);
                }
                EnsureDefaultAnnotationTool();
            }
            RefreshToolbar();

            var tool = ToolDef.AllTools.FirstOrDefault(t => t.Id == toolId);
            var name = tool != null
                ? LocalizationService.Translate(tool.Label)
                : toolId;
            // Brief banner so the user knows how to bring the tool back.
            var msg = string.Format(
                LocalizationService.Translate("\"{0}\" hidden · Restore from ▼"),
                name);
            ShowToolBanner(msg, persistent: false);
        }
    }

    private void ShowTool(string toolId)
    {
        var settings = Services.SettingsService.LoadStatic();
        if (settings == null) return;
        var enabled = (settings.EnabledTools ?? ToolDef.DefaultEnabledIds()).ToList();
        if (!enabled.Contains(toolId))
        {
            enabled.Add(toolId);
            EnabledToolsChanged?.Invoke(enabled);
            SetEnabledTools(enabled);
            RefreshToolbar();
        }
    }

    /// <summary>
    /// Flat radio list for capture-bar edge dock. Nested ToolStrip submenus are avoided
    /// on multi-monitor mixed-DPI setups (same reason as the hidden-tools section).
    /// </summary>
    private void AddToolbarDockMenuSection(ContextMenuStrip menu)
    {
        AddMenuSeparatorIfNeeded(menu);

        var header = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Toolbar dock"),
            iconId: null,
            iconSize: 24);
        header.Enabled = false;
        menu.Items.Add(header);

        AddDockSideMenuItem(menu, CaptureDockSide.Top, "Top");
        AddDockSideMenuItem(menu, CaptureDockSide.Bottom, "Bottom");
        AddDockSideMenuItem(menu, CaptureDockSide.Left, "Left");
        AddDockSideMenuItem(menu, CaptureDockSide.Right, "Right");
    }

    private void AddDockSideMenuItem(ContextMenuStrip menu, CaptureDockSide side, string labelKey)
    {
        bool active = CaptureDockSide == side;
        var item = WindowsMenuRenderer.Item(
            LocalizationService.Translate(labelKey),
            iconId: active ? "check" : null,
            iconSize: 24);
        item.Padding = new Padding(24, 0, 0, 0);
        item.Click += (_, _) =>
        {
            _toolbarContextMenu?.Close();
            SetCaptureDockSide(side);
        };
        menu.Items.Add(item);
    }
}
