using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.UI.Controls;

namespace CyberSnap.UI.Editor;

public sealed partial class EditorForm
{

    /// <summary>Opens the title-bar More menu, shared by the button and the Alt+M gesture.</summary>
    private void ShowBurgerMenuFromButton()
    {
        if (DateTime.UtcNow - _burgerMenuLastClosed < TimeSpan.FromMilliseconds(200))
            return;

        var menu = _burgerMenu ??= BuildBurgerMenu();
        if (_menuButton is not { } menuButton)
            return;
        // Use absolute screen coordinates so the menu stays on the correct monitor
        // even when the button is near the edge (maximized window on multi-monitor).
        var screenPt = menuButton.PointToScreen(new Point(0, menuButton.Height));
        var scr = Screen.FromPoint(screenPt);
        bool nearRight = screenPt.X > scr.Bounds.Left + scr.Bounds.Width * 0.65;
        _burgerMenuNearRight = nearRight;
        menu.Show(screenPt, nearRight
            ? ToolStripDropDownDirection.BelowLeft
            : ToolStripDropDownDirection.BelowRight);
    }

    private ContextMenuStrip BuildBurgerMenu()
    {
        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 260);
        menu.Closed += (s, e) =>
        {
            _burgerMenuLastClosed = DateTime.UtcNow;
            if (_menuButton is not null)
            {
                _menuButton.HoverOverride = false;
                _menuButton.PressedOverride = false;
            }
        };

        var donateItem = WindowsMenuRenderer.Item("Donate", iconId: "heart", customColor: EditorColors.Danger);
        donateItem.Click += (_, _) => DonationLinks.Open();
        menu.Items.Add(donateItem);
        menu.Items.Add(new ToolStripSeparator());

        // ── "New" submenu ──
        var newSubmenu = WindowsMenuRenderer.Submenu(LocalizationService.Translate("New"), showImages: true, iconId: "document");

        var newCanvasItem = WindowsMenuRenderer.Item(LocalizationService.Translate("New canvas..."), shortcut: "Ctrl+N", iconId: "document");
        newCanvasItem.Click += (_, _) => DoNewCanvas();

        var newCaptureItem = WindowsMenuRenderer.Item(LocalizationService.Translate("New capture..."), iconId: "captureRect");
        newCaptureItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.OnHotkeyPressedProxy();
        };

        var newFromClipboardItem = WindowsMenuRenderer.Item(LocalizationService.Translate("New from clipboard"), iconId: "paste");
        newFromClipboardItem.Click += (_, _) =>
        {
            if (!Clipboard.ContainsImage()) return;
            if (_canvas.IsDefaultBlank)
                _canvas.DismissWelcomeOverlay();
            using (var img = Clipboard.GetImage())
            {
                if (img != null)
                {
                    var bmp = new Bitmap(img);
                    var eval = ImageOpenPolicy.EvaluateBitmap(bmp, ImageOpenSource.Clipboard);
                    if (!eval.IsAllowed)
                    {
                        bmp.Dispose();
                        ThemedConfirmDialog.Alert(Handle, eval.ErrorTitle, eval.FormatErrorMessage(), error: true);
                        return;
                    }
                    OpenDocumentInTab(bmp, null, autoMaximize: true, performanceWarning: eval.ShouldWarn, ImageOpenSource.Clipboard);
                    bmp.Dispose();
                    _canvas.ZoomFit();
                    _canvas.IsDefaultBlank = false;
                    RefreshUi();
                }
            }
        };

        newSubmenu.DropDownItems.Add(newCanvasItem);
        newSubmenu.DropDownItems.Add(newCaptureItem);
        newSubmenu.DropDownItems.Add(newFromClipboardItem);
        WindowsMenuRenderer.NormalizeDropDownWidths(newSubmenu, minWidth: 200);

        var openItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Open..."), shortcut: "Ctrl+O", iconId: "folder");
        openItem.Click += (_, _) => DoOpen();

        var openRecentItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Open recent"), showImages: true, iconId: "history");

        var saveItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Save"), shortcut: "Ctrl+S", iconId: "save");
        saveItem.Click += (_, _) => DoSave();

        var saveProjectAsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Save project as..."), iconId: "save");
        saveProjectAsItem.Click += (_, _) => DoSaveProjectAs();

        // Single submenu per family (no redundant top-level Export / Share rows).
        var exportAsItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Export as…"), showImages: true, iconId: "export");

        var shareToItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Share to…"), showImages: true, iconId: "share");

        var sendToItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Open with…"), showImages: true);

        var resizeCanvasItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Resize canvas..."), iconId: "maximize");
        resizeCanvasItem.Click += (_, _) => DoResizeCanvas();

        // ── Transform (rotate / flip; always flattens annotations) ──
        var transformSubmenu = BuildTransformSubmenu();

        var closeDocumentItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Close document"), shortcut: "Ctrl+W", iconId: "documentClose");
        closeDocumentItem.Click += (_, _) => DoCloseDocument();

        // ── Standard edit actions ──
        var copySubmenu = BuildCopySubmenu();
        copySubmenu.DropDownOpening += (_, _) => UpdateCopySubmenuVisibility(copySubmenu);

        var pasteItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Paste"), shortcut: "Ctrl+V", iconId: "paste");
        pasteItem.Click += (_, _) => DoPaste();

        var duplicateItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Duplicate"), shortcut: "Ctrl+D", iconId: "copy");
        duplicateItem.Click += (_, _) => _canvas.DuplicateSelectionInternal();

        var deleteItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Delete"), shortcut: "Del", iconId: "trash", danger: true);
        deleteItem.Click += (_, _) =>
        {
            if (_canvas.MultiSelectedIndicesInternal.Count > 1)
            {
                _canvas.DeleteMultiSelectedAnnotationsInternal();
            }
            else if (_canvas.SelectedAnnotationIndexInternal >= 0)
            {
                _canvas.DeleteAnnotationAtInternal(_canvas.SelectedAnnotationIndexInternal);
            }
        };

        var objectSubmenu = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Object"), showImages: true, iconId: "select");
        objectSubmenu.DropDownItems.Add(deleteItem);
        objectSubmenu.DropDownItems.Add(new ToolStripSeparator());
        objectSubmenu.DropDownItems.Add(duplicateItem);

        // ── "View" submenu: all toggles ──
        var viewItem = WindowsMenuRenderer.Submenu(LocalizationService.Translate("View"), showImages: true);

        var borderItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show canvas outline"), iconId: null);
        var fitItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Auto-fit image to window"), iconId: null);
        var lockObjectsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Lock object editing in Pan mode"), iconId: null);
        var cropHandlesItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Auto-show crop handles"), iconId: null);
        var resizeHandlesItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show resize handles"), iconId: null);
        var resizeScaleItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Resize stretches content"), iconId: null);
        var bannersItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show instruction banners"), iconId: null);
        var welcomeBannerItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show welcome banner"), iconId: null);
        var rulersItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show measurement rulers"), iconId: null);
        var hintsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show hints"), iconId: null);
        var coordinatesItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show coordinates"), iconId: null);
        var tooltipsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Show tooltips"), iconId: null);
        var scrollbarsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Always show scrollbars"), iconId: null);
        var settingsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Configuration..."), iconId: "gear");
        var achievementsItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Achievements..."), iconId: "trophy");

        // ── Help submenu: wiki / homepage / updates / about ──
        var helpSubmenu = WindowsMenuRenderer.Submenu(LocalizationService.Translate("Help"), showImages: true, iconId: "question");
        var starItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Star on GitHub"), iconId: "star");
        starItem.Click += async (_, _) => await GitHubStarService.StarAsync();
        helpSubmenu.DropDownItems.Add(starItem);
        helpSubmenu.DropDownItems.Add(new ToolStripSeparator());

        var shortcutsItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Keyboard shortcuts"), shortcut: "Ctrl+/", iconId: "menu");
        shortcutsItem.Click += (_, _) => ShowShortcutsSheet();
        helpSubmenu.DropDownItems.Add(shortcutsItem);

        var quickStartItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Editor Quick Start..."), iconId: "question");
        quickStartItem.Click += (_, _) => ShowEditorQuickStartGuide();

        var wikiItem = WindowsMenuRenderer.Item(
            LocalizationService.Translate("Wiki: Annotation Editor..."), iconId: "question");
        wikiItem.Click += (_, _) => WikiLinks.Open(WikiLinks.AnnotationEditorPage);

        var homepageItem = WindowsMenuRenderer.Item(LocalizationService.Translate("CyberGems Website..."), iconId: "home");
        homepageItem.Click += (_, _) => WikiLinks.OpenUrl(WikiLinks.HomepageUrl);

        var updatesItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Check for Updates..."), iconId: "redo");
        updatesItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.ShowAboutAndCheckForUpdates();
        };

        var aboutItem = WindowsMenuRenderer.Item(LocalizationService.Translate("About CyberSnap..."), iconId: "info");
        aboutItem.Click += OpenEditorAbout;

        helpSubmenu.DropDownItems.Add(quickStartItem);
        helpSubmenu.DropDownItems.Add(wikiItem);
        helpSubmenu.DropDownItems.Add(homepageItem);
        helpSubmenu.DropDownItems.Add(updatesItem);
        helpSubmenu.DropDownItems.Add(aboutItem);
        WindowsMenuRenderer.NormalizeDropDownWidths(helpSubmenu);

        var exitItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Close window"), iconId: "close", danger: true, dangerIconOnly: true);
        settingsItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.ShowSettings("editor");
        };
        achievementsItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.ShowAchievements();
        };
        exitItem.Click += (_, _) => Close();

        // Toggle handlers
        borderItem.Click += (_, _) =>
        {
            _toggleFrameSwitch.Checked = !_toggleFrameSwitch.Checked;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowFrame(_toggleFrameSwitch.Checked);
            }
        };
        fitItem.Click += (_, _) =>
        {
            _toggleFitSwitch.Checked = !_toggleFitSwitch.Checked;
        };
        lockObjectsItem.Click += (_, _) =>
        {
            _togglePanLockSwitch.Checked = !_togglePanLockSwitch.Checked;
        };
        cropHandlesItem.Click += (_, _) =>
        {
            _canvas.EditorAutoCropControls = !_canvas.EditorAutoCropControls;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorAutoCropControls(_canvas.EditorAutoCropControls);
            }
        };
        resizeHandlesItem.Click += (_, _) =>
        {
            _canvas.EditorShowResizeHandles = !_canvas.EditorShowResizeHandles;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowResizeHandles(_canvas.EditorShowResizeHandles);
            }
        };
        resizeScaleItem.Click += (_, _) =>
        {
            _canvas.ResizeHandlesScaleContent = !_canvas.ResizeHandlesScaleContent;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorResizeHandlesScaleContent(_canvas.ResizeHandlesScaleContent);
            }
        };
        bannersItem.Click += (_, _) =>
        {
            _canvas.ShowBanners = !_canvas.ShowBanners;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowBanners(_canvas.ShowBanners);
            }
        };
        welcomeBannerItem.Click += (_, _) =>
        {
            _canvas.ShowWelcomeBanner = !_canvas.ShowWelcomeBanner;
            _canvas.Invalidate();
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowWelcomeBanner(_canvas.ShowWelcomeBanner);
            }
        };
        rulersItem.Click += (_, _) =>
        {
            bool nextState = !_rulersEnabled;
            ToggleRulers(nextState);
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowRulers(nextState);
            }
        };
        hintsItem.Click += (_, _) =>
        {
            _canvas.ShowHints = !_canvas.ShowHints;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowHints(_canvas.ShowHints);
            }
            if (_hintArea != null)
                _hintArea.Visible = _canvas.ShowHints && ClientSize.Width >= 950;
        };
        coordinatesItem.Click += (_, _) =>
        {
            SetShowCoordinates(!_coordsPanel.Visible);
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowCoordinates(_coordsPanel.Visible);
            }
        };
        tooltipsItem.Click += (_, _) =>
        {
            SetShowTooltips(!_showTooltips);
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowTooltips(_showTooltips);
            }
        };
        scrollbarsItem.Click += (_, _) =>
        {
            _canvas.ShowScrollbarsAlways = !_canvas.ShowScrollbarsAlways;
            if (System.Windows.Application.Current is CyberSnap.App app)
            {
                app.PersistEditorShowScrollbars(_canvas.ShowScrollbarsAlways);
            }
        };

        // View submenu: behavior toggles, then all "show …" visibility toggles, then canvas resize mode.
        viewItem.DropDownItems.Add(fitItem);
        viewItem.DropDownItems.Add(lockObjectsItem);
        viewItem.DropDownItems.Add(new ToolStripSeparator());
        viewItem.DropDownItems.Add(borderItem);
        viewItem.DropDownItems.Add(rulersItem);
        viewItem.DropDownItems.Add(resizeHandlesItem);
        viewItem.DropDownItems.Add(cropHandlesItem);
        viewItem.DropDownItems.Add(scrollbarsItem);
        viewItem.DropDownItems.Add(bannersItem);
        viewItem.DropDownItems.Add(welcomeBannerItem);
        viewItem.DropDownItems.Add(hintsItem);
        viewItem.DropDownItems.Add(coordinatesItem);
        viewItem.DropDownItems.Add(tooltipsItem);
        viewItem.DropDownItems.Add(new ToolStripSeparator());
        viewItem.DropDownItems.Add(resizeScaleItem);

        // Main menu layout — object actions stay together, with View immediately above
        // the separator that leads into the application-level commands.
        menu.Items.Add(newSubmenu);
        menu.Items.Add(openItem);
        menu.Items.Add(openRecentItem);
        menu.Items.Add(saveItem);
        menu.Items.Add(saveProjectAsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(closeDocumentItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exportAsItem);
        menu.Items.Add(shareToItem);
        menu.Items.Add(sendToItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(copySubmenu);
        menu.Items.Add(pasteItem);
        menu.Items.Add(resizeCanvasItem);
        menu.Items.Add(transformSubmenu);
        menu.Items.Add(objectSubmenu);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(viewItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(achievementsItem);
        menu.Items.Add(helpSubmenu);
        menu.Items.Add(exitItem);

        menu.Opened += (_, _) =>
        {
            if (_menuButton is not null)
            {
                _menuButton.HoverOverride = true;
                _menuButton.PressedOverride = true;
            }

            RebuildExportAsSubmenu(exportAsItem);
            RebuildShareToSubmenu(shareToItem);
            RebuildSendToSubmenu(sendToItem);
            UpdateBurgerCheckmarks(borderItem, fitItem, lockObjectsItem, cropHandlesItem, resizeHandlesItem, resizeScaleItem, bannersItem, welcomeBannerItem, rulersItem, hintsItem, coordinatesItem, tooltipsItem, scrollbarsItem);
            bool hasSelection = _canvas.SelectedAnnotationIndexInternal >= 0 || _canvas.MultiSelectedIndicesInternal.Count > 0;
            bool multi = _canvas.MultiSelectedIndicesInternal.Count > 1;
            pasteItem.Enabled = Clipboard.ContainsImage();
            duplicateItem.Enabled = hasSelection;
            deleteItem.Enabled = hasSelection;
            if (multi)
            {
                deleteItem.Text = LocalizationService.Translate("Delete selection");
                duplicateItem.Text = LocalizationService.Translate("Duplicate selection");
            }
            else
            {
                deleteItem.Text = LocalizationService.Translate("Delete");
                duplicateItem.Text = LocalizationService.Translate("Duplicate");
            }

            // Rebuild the "Open recent" submenu from the persisted list each time the burger
            // opens (paths change as the user opens/saves files in this or another session).
            RebuildOpenRecentSubMenu(openRecentItem);

            // Normalize widths of submenus to prevent truncation and layout gaps (crucial when aligned Left)
            WindowsMenuRenderer.NormalizeDropDownWidths(viewItem);
            WindowsMenuRenderer.NormalizeDropDownWidths(openRecentItem);

            // Save reflects the current document's save-ability: disabled for a pristine
            // blank canvas, enabled when there's something to save.
            saveItem.Enabled = !(_canvas.IsDefaultBlank && !_canvas.IsDirty);

            // Close is a no-op on the pristine welcome canvas unless another tab is open.
            closeDocumentItem.Enabled = _documents.Count > 1 || !(_canvas.IsDefaultBlank && !_canvas.IsDirty);

            WindowsMenuRenderer.NormalizeDropDownWidths(transformSubmenu);
            WindowsMenuRenderer.NormalizeDropDownWidths(objectSubmenu);
            WindowsMenuRenderer.NormalizeDropDownWidths(exportAsItem);

            // Keep the submenus on the same monitor as the burger menu: when the burger button
            // is near the right edge of its screen (same condition that opens the menu with
            // BelowLeft), drop the submenus to the LEFT so they don't spill onto the adjacent
            // monitor. Uses the same coordinate signal as the burger's own open direction
            // (robust under mixed-DPI multi-monitor).
            var dir = _burgerMenuNearRight
                ? ToolStripDropDownDirection.Left
                : ToolStripDropDownDirection.Right;
            viewItem.DropDownDirection = dir;
            openRecentItem.DropDownDirection = dir;
            WindowsMenuRenderer.SetPhysicalIconScale(menu, DeviceDpi / 96.0 * UiChrome.UiScale);
        };

        WindowsMenuRenderer.NormalizeItemWidths(menu);
        return menu;
    }

    /// <summary>Repopulates the "Open recent" submenu from <see cref="SettingsService"/>. Shows up
    /// to 6 entries (full path as tooltip, file name as label); if none, a disabled placeholder.</summary>
    private void RebuildOpenRecentSubMenu(ToolStripMenuItem openRecentItem)
    {
        openRecentItem.DropDownItems.Clear();

        var recents = SettingsService.LoadStatic()?.RecentFilePaths
            ?.Where(p => !string.IsNullOrWhiteSpace(p))
            .Take(6)
            .ToList();

        bool any = recents is { Count: > 0 };
        openRecentItem.Enabled = any;

        if (!any)
        {
            var placeholder = WindowsMenuRenderer.Item(LocalizationService.Translate("No recent files"));
            placeholder.Enabled = false;
            openRecentItem.DropDownItems.Add(placeholder);
            return;
        }

        foreach (var path in recents!)
        {
            var item = WindowsMenuRenderer.Item(
                Path.GetFileName(path),
                iconId: Path.GetExtension(path).Equals(".csnp", StringComparison.OrdinalIgnoreCase) ? "save" : null);
            item.ToolTipText = path;
            var capturedPath = path;
            item.Click += (_, _) => ShowEditorFromFile(capturedPath);
            openRecentItem.DropDownItems.Add(item);
        }

        // "Clear recent" at the end, behind a separator; empties the list and rebuilds.
        openRecentItem.DropDownItems.Add(new ToolStripSeparator());
        var clearItem = WindowsMenuRenderer.Item(LocalizationService.Translate("Clear recent"), iconId: "trash", danger: true);
        clearItem.Click += (_, _) =>
        {
            if (System.Windows.Application.Current is App app)
                app.ClearRecentFiles();
            openRecentItem.DropDownItems.Clear();
            openRecentItem.Enabled = false;
            var placeholder = WindowsMenuRenderer.Item(LocalizationService.Translate("No recent files"));
            placeholder.Enabled = false;
            openRecentItem.DropDownItems.Add(placeholder);
        };
        openRecentItem.DropDownItems.Add(clearItem);
    }

    private void UpdateBurgerCheckmarks(ToolStripMenuItem borderItem, ToolStripMenuItem fitItem, ToolStripMenuItem lockObjectsItem, ToolStripMenuItem cropHandlesItem, ToolStripMenuItem resizeHandlesItem, ToolStripMenuItem resizeScaleItem, ToolStripMenuItem bannersItem, ToolStripMenuItem welcomeBannerItem, ToolStripMenuItem rulersItem, ToolStripMenuItem hintsItem, ToolStripMenuItem coordinatesItem, ToolStripMenuItem tooltipsItem, ToolStripMenuItem scrollbarsItem)
    {
        WindowsMenuRenderer.SetMenuCheckmark(borderItem, _toggleFrameSwitch.Checked);
        WindowsMenuRenderer.SetMenuCheckmark(fitItem, _toggleFitSwitch.Checked);
        WindowsMenuRenderer.SetMenuCheckmark(lockObjectsItem, _togglePanLockSwitch.Checked);
        WindowsMenuRenderer.SetMenuCheckmark(cropHandlesItem, _canvas.EditorAutoCropControls);
        WindowsMenuRenderer.SetMenuCheckmark(resizeScaleItem, _canvas.ResizeHandlesScaleContent);
        WindowsMenuRenderer.SetMenuCheckmark(resizeHandlesItem, _canvas.EditorShowResizeHandles);
        WindowsMenuRenderer.SetMenuCheckmark(bannersItem, _canvas.ShowBanners);
        WindowsMenuRenderer.SetMenuCheckmark(welcomeBannerItem, _canvas.ShowWelcomeBanner);
        WindowsMenuRenderer.SetMenuCheckmark(rulersItem, _rulersEnabled);
        WindowsMenuRenderer.SetMenuCheckmark(hintsItem, _canvas.ShowHints);
        WindowsMenuRenderer.SetMenuCheckmark(coordinatesItem, _coordsPanel.Visible);
        WindowsMenuRenderer.SetMenuCheckmark(tooltipsItem, _showTooltips);
        WindowsMenuRenderer.SetMenuCheckmark(scrollbarsItem, _canvas.ShowScrollbarsAlways);
    }

}
