using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI.Controls;

namespace CyberSnap.UI.Editor;

public sealed partial class EditorForm
{
    private const int SoftTabLimit = 8;
    private readonly List<EditorDocument> _documents = new();
    private EditorDocument _activeDocument = null!;
    private EditorDocument? _lastClosed;
    private Panel _canvasInner = null!;
    private EditorTabStrip _tabStrip = null!;
    private bool _tabLimitWarned;

    private AnnotationCanvas _canvas => _activeDocument.Canvas;

    private string? _savedFilePath
    {
        get => _activeDocument.SavedFilePath;
        set => _activeDocument.SavedFilePath = value;
    }

    private bool ShouldReplaceActiveDocument =>
        _canvas is { IsDisposed: false, IsDefaultBlank: true };

    private EditorDocument CreateDocument(Bitmap bitmap, string? savedFilePath, AnnotationCanvas? cloneFrom)
    {
        var settings = SettingsService.LoadStatic();
        var canvas = new AnnotationCanvas(bitmap)
        {
            Dock = DockStyle.Fill,
            BackColor = EditorColors.CanvasBg,
            FitToWindowOnLoad = settings?.EditorFitToWindowOnOpen ?? true,
            ShowBanners = settings?.EditorShowBanners ?? true,
            ShowWelcomeBanner = settings?.EditorShowWelcomeBanner ?? true,
            ShowHints = settings?.EditorShowHints ?? true,
            EditorAutoCropControls = settings?.EditorAutoCropControls ?? true,
            EditorShowResizeHandles = settings?.EditorShowResizeHandles ?? true,
            EditorShowRulers = settings?.EditorShowRulers ?? true,
            ResizeHandlesScaleContent = settings?.EditorResizeHandlesScaleContent ?? false,
            PanModeLockObjects = settings?.EditorPanModeLockObjects ?? true,
            UndoLimit = settings?.EditorUndoLimit ?? 100,
            ShowScrollbarsAlways = settings?.EditorShowScrollbars ?? false,
        };

        if (cloneFrom is not null)
        {
            canvas.CopySharedToolStateFrom(cloneFrom);
        }
        else
        {
            var resolvedColor = ResolvePersistedToolColor(settings?.EditorToolColorArgb ?? 0);
            canvas.ToolColor = resolvedColor;
            if (settings != null && settings.EditorToolColorArgb != resolvedColor.ToArgb()
                && System.Windows.Application.Current is CyberSnap.App persistApp)
                persistApp.PersistEditorToolColor(resolvedColor.ToArgb());
            canvas.StrokeWidth = settings?.StrokeWidth ?? 4f;
            canvas.TextFontSize = settings?.EditorTextFontSize ?? 24f;
            canvas.TextMaxWidth = settings?.EditorTextMaxWidth ?? 0f;
            if (settings != null)
            {
                canvas.ApplyTextStyle(
                    settings.EditorTextFontSize,
                    settings.EditorTextFontFamily ?? "Segoe UI",
                    settings.EditorTextBold,
                    settings.EditorTextItalic,
                    settings.EditorTextStroke,
                    settings.EditorTextShadow,
                    settings.EditorTextBackground,
                    settings.EditorTextAlignment);
            }
        }

        canvas.LoadRecentFonts(settings?.EditorTextRecentFonts, settings?.EditorTextFavoriteFonts);
        var doc = new EditorDocument(canvas, savedFilePath);
        EnsureUntitledNumber(doc);
        return doc;
    }

    /// <summary>
    /// Gives an unsaved document a stable untitled number that no other open untitled
    /// document currently holds. Used numbers come from open unsaved documents only,
    /// so closing a tab or saving it to a file path frees its number for the next tab.
    /// </summary>
    private void EnsureUntitledNumber(EditorDocument doc)
    {
        if (!string.IsNullOrWhiteSpace(doc.SavedFilePath))
            return;

        bool collision = _documents.Any(other => !ReferenceEquals(other, doc)
            && string.IsNullOrWhiteSpace(other.SavedFilePath)
            && other.UntitledNumber == doc.UntitledNumber);
        if (doc.UntitledNumber <= 0 || collision)
        {
            var used = new HashSet<int>(_documents
                .Where(d => !ReferenceEquals(d, doc) && string.IsNullOrWhiteSpace(d.SavedFilePath) && d.UntitledNumber > 0)
                .Select(d => d.UntitledNumber));
            int candidate = 1;
            while (used.Contains(candidate)) candidate++;
            doc.UntitledNumber = candidate;
        }
    }

    private void AttachCanvas(AnnotationCanvas canvas)
    {
        canvas.StateChanged += OnCanvasStateChanged;
        canvas.BlankBitmapFactory = CreateBlankCheckerboard;
        canvas.ConfirmResizeByHandle = ConfirmCanvasResizeByHandle;
        canvas.TextFontSizeChanged += OnCanvasTextFontSizeChanged;
        canvas.TextMaxWidthChanged += OnCanvasTextMaxWidthChanged;
        canvas.TextStyleChanged += OnCanvasTextStyleChanged;
        canvas.FavoriteFontsChanged += OnCanvasFavoriteFontsChanged;
        canvas.MouseMove += OnCanvasMouseMove;
        canvas.MouseUp += OnCanvasMouseUp;
        canvas.DoubleClick += OnCanvasDoubleClick;
        canvas.EmojiPlacementRequested += OnCanvasEmojiPlacementRequested;
        canvas.EmojiPlaced += OnCanvasEmojiPlaced;
        canvas.AllowDrop = true;
        canvas.DragEnter += OnEditorDragEnter;
        canvas.DragLeave += OnEditorDragLeave;
        canvas.DragDrop += OnEditorDragDrop;
        canvas.WelcomeNewCanvasRequested = () => DoNewCanvas();
        canvas.WelcomeOpenRequested = () => DoOpen();
        canvas.WelcomePasteRequested = () => DoPaste();
        canvas.WelcomeCaptureRequested = () =>
        {
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.OnHotkeyPressedProxy();
        };
        canvas.WelcomeGuideRequested = () => ShowEditorQuickStartGuide();
    }

    private void DetachCanvas(AnnotationCanvas canvas)
    {
        if (canvas.IsDisposed) return;
        canvas.StateChanged -= OnCanvasStateChanged;
        canvas.TextFontSizeChanged -= OnCanvasTextFontSizeChanged;
        canvas.TextMaxWidthChanged -= OnCanvasTextMaxWidthChanged;
        canvas.TextStyleChanged -= OnCanvasTextStyleChanged;
        canvas.FavoriteFontsChanged -= OnCanvasFavoriteFontsChanged;
        canvas.MouseMove -= OnCanvasMouseMove;
        canvas.MouseUp -= OnCanvasMouseUp;
        canvas.DoubleClick -= OnCanvasDoubleClick;
        canvas.EmojiPlacementRequested -= OnCanvasEmojiPlacementRequested;
        canvas.EmojiPlaced -= OnCanvasEmojiPlaced;
        canvas.DragEnter -= OnEditorDragEnter;
        canvas.DragLeave -= OnEditorDragLeave;
        canvas.DragDrop -= OnEditorDragDrop;
        canvas.WelcomeNewCanvasRequested = null;
        canvas.WelcomeOpenRequested = null;
        canvas.WelcomePasteRequested = null;
        canvas.WelcomeCaptureRequested = null;
        canvas.WelcomeGuideRequested = null;
        canvas.ConfirmResizeByHandle = null;
        canvas.BlankBitmapFactory = null;
    }

    private bool ConfirmCanvasResizeByHandle(int w, int h)
    {
        var s = SettingsService.LoadStatic();
        if (s?.EditorSuppressResizeConfirm == true)
            return true;

        var title = LocalizationService.Translate("Resize canvas");
        var message = string.Format(
            LocalizationService.Translate("The canvas will be resized to {0} × {1} px. Continue?"),
            w, h);
        bool confirmed = ThemedConfirmDialog.Confirm(Handle, title, message, out bool dontShowAgain,
            danger: false, iconId: "maximize");
        if (dontShowAgain && System.Windows.Application.Current is CyberSnap.App app)
            app.PersistEditorSuppressResizeConfirm(true);
        return confirmed;
    }

    private void OnCanvasTextFontSizeChanged(float size)
    {
        if (System.Windows.Application.Current is CyberSnap.App app)
            app.PersistEditorTextFontSize(size);
    }

    private void OnCanvasTextMaxWidthChanged(float maxWidth)
    {
        if (System.Windows.Application.Current is CyberSnap.App app)
            app.PersistEditorTextMaxWidth(maxWidth);
    }

    private void OnCanvasTextStyleChanged(
        float size, string family, bool bold, bool italic, bool stroke, bool shadow, bool bg, int align)
    {
        if (System.Windows.Application.Current is CyberSnap.App app)
            app.PersistEditorTextStyle(size, family, bold, italic, stroke, shadow, bg, align);
    }

    private void OnCanvasFavoriteFontsChanged(string serialized)
    {
        if (System.Windows.Application.Current is CyberSnap.App app)
            app.PersistEditorTextFavoriteFonts(serialized);
    }

    private void OnCanvasEmojiPlacementRequested(object? sender, EventArgs e)
        => OpenEmojiPicker(GetEmojiToolButton());

    private void OnCanvasEmojiPlaced(object? sender, EventArgs e)
    {
        if (_emojiPicker is { IsDisposed: false })
            _emojiPicker.Close();
    }

    private void WireTabStrip()
    {
        _tabStrip = new EditorTabStrip { Visible = false };
        _tabStrip.TabSelected += (_, index) =>
        {
            if (index >= 0 && index < _documents.Count)
                ActivateDocument(_documents[index]);
        };
        _tabStrip.TabCloseRequested += (_, index) => CloseDocumentAt(index);
        _tabStrip.TabContextMenuRequested += (_, index) =>
        {
            if (index >= 0 && index < _documents.Count)
                ShowDocumentTabMenu(_documents[index], _tabStrip);
        };
        _tabStrip.BarContextMenuRequested += (_, _) =>
            ShowDocumentTabMenu(_activeDocument, _tabStrip);
        _tabStrip.EmptyAreaDoubleClicked += (_, _) => DoNewCanvas();
        RegisterHoverTooltip(
            _tabStrip,
            () => _tabStrip.TryGetHoverTooltip(out var text, out _) ? text : null,
            above: false,
            boundsProvider: () => _tabStrip.TryGetHoverTooltip(out _, out var bounds) ? bounds : null);
    }

    private void ActivateDocument(EditorDocument document)
    {
        if (ReferenceEquals(_activeDocument, document))
        {
            RefreshTabStrip();
            return;
        }

        if (_emojiPicker is { IsDisposed: false })
            _emojiPicker.Close();

        var previous = _activeDocument;
        if (previous is not null && !previous.Canvas.IsDisposed)
        {
            previous.Canvas.CommitPendingText();
            DetachCanvas(previous.Canvas);
            _canvasInner?.Controls.Remove(previous.Canvas);
            previous.Canvas.Visible = false;
        }

        _activeDocument = document;
        var canvas = document.Canvas;
        canvas.Visible = true;
        canvas.Dock = DockStyle.Fill;
        AttachCanvas(canvas);
        if (_canvasInner is not null)
        {
            _canvasInner.Controls.Add(canvas);
            _canvasInner.Controls.SetChildIndex(canvas, 0);
        }
        _leftRuler?.Retarget(canvas);
        _topRuler?.Retarget(canvas);
        _cornerBlock?.Retarget(canvas);

        if (_toggleFrameSwitch is not null)
            _toggleFrameSwitch.Checked = canvas.ShowCaptureFrame;
        if (_toggleFitSwitch is not null)
            _toggleFitSwitch.Checked = canvas.FitToWindowOnLoad;
        if (_togglePanLockSwitch is not null)
            _togglePanLockSwitch.Checked = canvas.PanModeLockObjects;

        UpdateColorSwatch();
        UpdateStrokeWidthButtons();
        RefreshUi();
        RefreshTabStrip();
        canvas.Focus();
        canvas.Invalidate();
        _leftRuler?.Invalidate();
        _topRuler?.Invalidate();
        _cornerBlock?.Invalidate();
    }

    private void WarnIfManyTabs()
    {
        if (_documents.Count < SoftTabLimit || _tabLimitWarned)
            return;
        _tabLimitWarned = true;
        ThemedConfirmDialog.Alert(
            Handle,
            LocalizationService.Translate("Editor"),
            LocalizationService.Translate("Several documents are open. Close some tabs if the editor feels slow."),
            error: false);
    }

    private static AnnotationCanvas.CanvasTool EntryToolFor(ImageOpenSource source)
        => source == ImageOpenSource.Capture
            ? AnnotationCanvas.CanvasTool.Pan
            : AnnotationCanvas.CanvasTool.Move;

    private void ApplyEntryTool(ImageOpenSource source)
    {
        if (_canvas is { IsDisposed: false })
            _canvas.ActiveTool = EntryToolFor(source);
    }

    private void OpenDocumentInTab(
        Bitmap bitmap,
        string? savedFilePath,
        bool autoMaximize,
        bool performanceWarning,
        ImageOpenSource source = ImageOpenSource.FilePath)
    {
        if (ShouldReplaceActiveDocument)
        {
            LoadCapture(bitmap, savedFilePath, autoMaximize, showOpenedBanner: true, performanceWarning);
            ApplyEntryTool(source);
            return;
        }

        WarnIfManyTabs();
        var clone = new Bitmap(bitmap);
        var doc = CreateDocument(clone, savedFilePath, _canvas);
        _documents.Add(doc);
        ActivateDocument(doc);
        ApplyEntryTool(source);
        if (autoMaximize)
            MaybeAutoMaximizeForCapture();
        if (performanceWarning)
            ShowLargeImagePerformanceBanner(ImageOpenPolicy.EvaluateBitmap(bitmap, source));
        UpdateTabStripVisibility();
    }

    private void OpenProjectInTab(Bitmap baseBitmap, ProjectData data, string filePath, bool autoMaximize, bool performanceWarning)
    {
        if (ShouldReplaceActiveDocument)
        {
            LoadCaptureProject(baseBitmap, data, filePath, autoMaximize, performanceWarning);
            return;
        }

        WarnIfManyTabs();
        var clone = new Bitmap(baseBitmap);
        baseBitmap.Dispose();
        var doc = CreateDocument(clone, filePath, _canvas);
        doc.Canvas.LoadProjectState(clone, data.Annotations, data.HorizontalGuides, data.VerticalGuides);
        _documents.Add(doc);
        ActivateDocument(doc);
        AddRecentFile(filePath);
        if (autoMaximize)
            MaybeAutoMaximizeForCapture();
        if (performanceWarning)
            ShowLargeImagePerformanceBanner(ImageOpenPolicy.EvaluateBitmap(clone, ImageOpenSource.FilePath));
        else
            _canvas.ShowToolBanner(LocalizationService.Translate("Project opened"));
        UpdateTabStripVisibility();
    }

    private void OpenBlankTab(Bitmap? blank = null)
    {
        WarnIfManyTabs();
        blank ??= CreateBlankCheckerboard();
        var doc = CreateDocument(blank, null, _canvas);
        doc.Canvas.IsDefaultBlank = true;
        doc.Canvas.IsBlankCanvas = true;
        _documents.Add(doc);
        ActivateDocument(doc);
        _canvas.ZoomFit();
        _canvas.DismissWelcomeOverlay();
        UpdateTabStripVisibility();
    }

    private bool CloseDocumentAt(int index)
    {
        if (index < 0 || index >= _documents.Count)
            return false;
        if (!ReferenceEquals(_documents[index], _activeDocument))
            ActivateDocument(_documents[index]);
        return CloseActiveTab();
    }

    private bool CloseActiveTab()
    {
        _canvas.CommitPendingText();
        if (_documents.Count <= 1)
        {
            if (_canvas.IsDefaultBlank && !_canvas.IsDirty)
                return true;
            if (_activeDocument.IsDirty && !PromptSaveChanges())
                return false;
            ReplaceLastDocumentWithBlank();
            return true;
        }

        if (_activeDocument.IsDirty && !PromptSaveChanges())
            return false;

        int idx = _documents.IndexOf(_activeDocument);
        var closing = _activeDocument;
        var nextDoc = idx + 1 < _documents.Count
            ? _documents[idx + 1]
            : _documents[idx - 1];

        ActivateDocument(nextDoc);
        _documents.Remove(closing);
        ParkClosedDocument(closing);
        UpdateTabStripVisibility();
        return true;
    }

    private bool CloseAllDocuments()
    {
        if (_documents.Count <= 1)
            return CloseActiveTab();
        if (!PromptSaveAllDirtyDocuments())
            return false;

        var active = _activeDocument;
        foreach (var doc in _documents.Where(d => !ReferenceEquals(d, active)).ToList())
        {
            _documents.Remove(doc);
            try { doc.Dispose(); } catch { /* closing extras */ }
        }
        return CloseActiveTab();
    }

    private void ReplaceLastDocumentWithBlank()
    {
        var closing = _activeDocument;
        var blankBitmap = CreateBlankCheckerboard();
        // Clear the old document first so its untitled number is free for the replacement.
        _documents.Clear();
        var blank = CreateDocument(blankBitmap, null, closing.Canvas);
        blank.Canvas.IsDefaultBlank = true;
        blank.Canvas.IsBlankCanvas = true;
        _documents.Add(blank);
        ActivateDocument(blank);
        ParkClosedDocument(closing);
        blank.Canvas.ZoomFit();
        blank.Canvas.DismissWelcomeOverlay();
        UpdateTabStripVisibility();
    }

    private void ParkClosedDocument(EditorDocument doc)
    {
        if (_lastClosed != null && !ReferenceEquals(_lastClosed, doc))
        {
            try { _lastClosed.Dispose(); } catch { /* previous stash */ }
        }

        if (!doc.Canvas.IsDisposed)
        {
            try { _canvasInner?.Controls.Remove(doc.Canvas); } catch { /* already removed */ }
            doc.Canvas.Visible = false;
        }

        _lastClosed = doc;
    }

    private void ReopenLastClosedTab()
    {
        var doc = _lastClosed;
        if (doc is null || doc.Canvas.IsDisposed)
            return;

        _lastClosed = null;
        if (ShouldReplaceActiveDocument)
        {
            var blank = _activeDocument;
            _documents.Remove(blank);
            EnsureUntitledNumber(doc);
            _documents.Add(doc);
            ActivateDocument(doc);
            try { blank.Dispose(); } catch { /* replaced blank */ }
        }
        else
        {
            WarnIfManyTabs();
            EnsureUntitledNumber(doc);
            _documents.Add(doc);
            ActivateDocument(doc);
        }
        UpdateTabStripVisibility();
    }

    private static string? ExistingSavedPath(EditorDocument doc)
    {
        if (string.IsNullOrWhiteSpace(doc.SavedFilePath) || !File.Exists(doc.SavedFilePath))
            return null;
        return Path.GetFullPath(doc.SavedFilePath);
    }

    private void CopyDocumentLocation(EditorDocument doc)
    {
        var path = ExistingSavedPath(doc);
        if (path is null)
            return;
        var folder = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(folder))
            return;
        ClipboardService.CopyTextToClipboard(folder);
        ToastWindow.Show(LocalizationService.Translate("Copied"), folder);
    }

    private void CopyDocumentFullName(EditorDocument doc)
    {
        var path = ExistingSavedPath(doc);
        if (path is null)
            return;
        ClipboardService.CopyTextToClipboard(path);
        ToastWindow.Show(LocalizationService.Translate("Copied"), path);
    }

    private void OpenDocumentInFolder(EditorDocument doc)
    {
        var path = ExistingSavedPath(doc);
        if (path is null)
            return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ThemedConfirmDialog.Alert(Handle, LocalizationService.Translate("Error"), ex.Message, error: true);
        }
    }

    private void ShowDocumentTabMenu(EditorDocument doc, Control host)
    {
        var menu = WindowsMenuRenderer.Create(showImages: true, minWidth: 220);
        bool canClose = _documents.Count > 1 || !(doc.Canvas.IsDefaultBlank && !doc.Canvas.IsDirty);
        if (canClose)
        {
            var closeItem = WindowsMenuRenderer.Item("Close", iconId: "close", danger: true, dangerIconOnly: true);
            closeItem.Click += (_, _) =>
            {
                int index = _documents.IndexOf(doc);
                if (index >= 0)
                    CloseDocumentAt(index);
            };
            menu.Items.Add(closeItem);
        }

        if (_documents.Count > 1)
        {
            var closeAllItem = WindowsMenuRenderer.Item("Close all", iconId: "close", danger: true, dangerIconOnly: true);
            closeAllItem.Click += (_, _) => CloseAllDocuments();
            menu.Items.Add(closeAllItem);
        }

        if (_lastClosed is not null && !_lastClosed.Canvas.IsDisposed)
        {
            var reopenItem = WindowsMenuRenderer.Item("Reopen last closed tab", iconId: "undo");
            reopenItem.Click += (_, _) => ReopenLastClosedTab();
            menu.Items.Add(reopenItem);
        }

        var savedPath = ExistingSavedPath(doc);
        if (savedPath is not null)
        {
            if (menu.Items.Count > 0)
                menu.Items.Add(new ToolStripSeparator());

            if (!string.IsNullOrWhiteSpace(Path.GetDirectoryName(savedPath)))
            {
                var copyLoc = WindowsMenuRenderer.Item("Copy location", iconId: "folder");
                copyLoc.Click += (_, _) => CopyDocumentLocation(doc);
                menu.Items.Add(copyLoc);
            }

            var copyName = WindowsMenuRenderer.Item("Copy full name", iconId: "copy");
            copyName.Click += (_, _) => CopyDocumentFullName(doc);
            menu.Items.Add(copyName);

            var openFolder = WindowsMenuRenderer.Item("Open in folder", iconId: "folder");
            openFolder.Click += (_, _) => OpenDocumentInFolder(doc);
            menu.Items.Add(openFolder);
        }

        if (menu.Items.Count == 0)
        {
            menu.Dispose();
            return;
        }

        WindowsMenuRenderer.NormalizeItemWidths(menu, 220);
        menu.Show(host, host.PointToClient(Cursor.Position));
    }

    private void AppendDocumentChromeMenuItems(ContextMenuStrip menu, bool includeOpenInFolder = false)
    {
        var doc = _activeDocument;
        int start = menu.Items.Count;
        var savedPath = ExistingSavedPath(doc);
        if (savedPath is not null)
        {
            if (!string.IsNullOrWhiteSpace(Path.GetDirectoryName(savedPath)))
            {
                var copyLoc = WindowsMenuRenderer.Item("Copy location", iconId: "folder");
                copyLoc.Click += (_, _) => CopyDocumentLocation(doc);
                menu.Items.Add(copyLoc);
            }
            var copyName = WindowsMenuRenderer.Item("Copy full name", iconId: "copy");
            copyName.Click += (_, _) => CopyDocumentFullName(doc);
            menu.Items.Add(copyName);
            if (includeOpenInFolder)
            {
                var openFolder = WindowsMenuRenderer.Item("Open in folder", iconId: "folder");
                openFolder.Click += (_, _) => OpenDocumentInFolder(doc);
                menu.Items.Add(openFolder);
            }
        }

        if (menu.Items.Count > start && start > 0)
            menu.Items.Insert(start, new ToolStripSeparator());
    }

    private void AppendDocumentCloseItems(ContextMenuStrip menu)
    {
        var doc = _activeDocument;
        bool canClose = _documents.Count > 1 || !(doc.Canvas.IsDefaultBlank && !doc.Canvas.IsDirty);
        if (canClose)
        {
            var closeItem = WindowsMenuRenderer.Item("Close document", shortcut: "Ctrl+W", iconId: "documentClose");
            closeItem.Click += (_, _) => CloseActiveTab();
            menu.Items.Add(closeItem);
        }

        if (_documents.Count > 1)
        {
            var closeAllItem = WindowsMenuRenderer.Item("Close all", iconId: "close", danger: true, dangerIconOnly: true);
            closeAllItem.Click += (_, _) => CloseAllDocuments();
            menu.Items.Add(closeAllItem);
        }
    }

    private void ResetActiveToBlank()
    {
        var blank = CreateBlankCheckerboard();
        LoadCapture(blank, null, autoMaximize: false);
        blank.Dispose();
        _canvas.IsDefaultBlank = true;
        _canvas.IsBlankCanvas = true;
        _canvas.ZoomFit();
        _canvas.DismissWelcomeOverlay();
        _canvas.Invalidate();
        UpdateTabStripVisibility();
    }

    private void CycleTab(int delta)
    {
        if (_documents.Count < 2) return;
        int idx = _documents.IndexOf(_activeDocument);
        if (idx < 0) idx = 0;
        int next = (idx + delta) % _documents.Count;
        if (next < 0) next += _documents.Count;
        ActivateDocument(_documents[next]);
    }

    private void UpdateTabStripVisibility()
    {
        ApplyRulerAndTabLayout();
        _canvasInner?.PerformLayout();
        _canvas?.Invalidate();
        _leftRuler?.Invalidate();
        _topRuler?.Invalidate();
        _cornerBlock?.Invalidate();
    }

    private void ApplyRulerAndTabLayout()
    {
        if (_tabStrip is null) return;
        bool tabs = _documents.Count > 1;
        bool rulers = _rulersEnabled;

        _tabStrip.Visible = tabs;
        if (_tabRow is not null)
        {
            _tabRow.Height = _tabStrip.PreferredHeight;
            _tabRow.Visible = tabs;
        }
        if (_topRuler is not null)
            _topRuler.Visible = rulers;
        if (_rulerRow is not null)
            _rulerRow.Visible = rulers;
        if (_leftRuler is not null)
            _leftRuler.Visible = rulers;
        if (_cornerBlock is not null)
            _cornerBlock.Visible = rulers;

        if (_topRulerContainer is not null)
        {
            int height = (tabs ? _tabStrip.PreferredHeight : 0) + (rulers ? 28 : 0);
            _topRulerContainer.Height = height;
            _topRulerContainer.Visible = height > 0;
        }

        RefreshTabStrip();
    }

    private void RefreshTabStrip()
    {
        if (_tabStrip is null) return;
        var tabs = new EditorTabInfo[_documents.Count];
        for (int i = 0; i < _documents.Count; i++)
        {
            var doc = _documents[i];
            tabs[i] = new EditorTabInfo(
                doc.TabTitle,
                doc.Canvas is { IsDisposed: false, IsDirty: true },
                !string.IsNullOrWhiteSpace(doc.SavedFilePath),
                ReferenceEquals(doc, _activeDocument));
        }
        _tabStrip.SetTabs(tabs);
    }

    private bool PromptSaveAllDirtyDocuments()
    {
        foreach (var doc in _documents.ToList())
        {
            if (!doc.Canvas.IsDisposed)
                doc.Canvas.CommitPendingText();
            if (!doc.IsDirty) continue;
            ActivateDocument(doc);
            if (!PromptSaveChanges())
                return false;
        }
        return true;
    }

    private void DisposeAllDocuments()
    {
        foreach (var doc in _documents)
        {
            try
            {
                if (!doc.Canvas.IsDisposed)
                    DetachCanvas(doc.Canvas);
            }
            catch { /* closing */ }
            try { doc.Dispose(); } catch { /* closing */ }
        }
        _documents.Clear();
        if (_lastClosed != null)
        {
            try { _lastClosed.Dispose(); } catch { /* closing */ }
            _lastClosed = null;
        }
    }
}
