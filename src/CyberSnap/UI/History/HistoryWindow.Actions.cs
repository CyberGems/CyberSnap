using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;

namespace CyberSnap.UI;

public partial class HistoryWindow
{
    private void UpdateImageSearchActionButtons()
    {
        if (!IsLoaded)
            return;

        var isImages = HistoryCategoryCombo.SelectedIndex == 0;
        var (statusCategory, statusCompleted, statusTotal) = _imageSearchIndexService.GetStatusSnapshot();
        var isIndexing = statusCategory == ImageSearchStatus.IndexingInProgress;

        ReindexAllProgressBar.Visibility = isIndexing ? Visibility.Visible : Visibility.Collapsed;

        var entries = _allImageHistoryEntries.Count > 0
            ? _allImageHistoryEntries
            : _historyService.ImageEntries;
        var ocrTag = _settingsService.Settings.OcrLanguageTag;
        int total = entries.Count;
        ReindexAllBtn.SetResourceReference(StyleProperty, "HistoryActionButton");

        if (isIndexing)
        {
            ReindexAllProgressPanel.Visibility = Visibility.Visible;
            // Localized here (not in the service) so the count updates immediately
            // without rebuilding the entire pipeline — the X/Y numbers stay universal.
            string statusText = string.Format(
                LocalizationService.Translate("Indexing screenshots {0}/{1}"),
                statusCompleted,
                statusTotal);
            ReindexAllBtn.Content = statusText;
            ReindexAllBtn.IsEnabled = false;
            UpdateReindexAllButtonLabel(statusText, LocalizationService.Translate("Image search indexing is already running."));
        }
        else if (total >= HistoryVirtualizationThreshold)
        {
            ReindexAllProgressPanel.Visibility = Visibility.Collapsed;
            ReindexAllBtn.Content = LocalizationService.Translate("Refresh index");
            ReindexAllBtn.IsEnabled = total > 0;
            UpdateReindexAllButtonLabel(
                LocalizationService.Translate("Refresh image search index"),
                LocalizationService.Translate("Refresh the image search index for all screenshot gallery items."));
        }
        else
        {
            int indexed = _imageSearchIndexService.CountReadyEntries(entries, ocrTag);
            if (indexed < total)
            {
                ReindexAllBtn.SetResourceReference(StyleProperty, "HistoryAccentButton");
                ReindexAllProgressPanel.Visibility = Visibility.Visible;
                ReindexAllBtn.Content = string.Format(
                    LocalizationService.Translate("Index {0} remaining"),
                    total - indexed);
                ReindexAllBtn.IsEnabled = true;
                UpdateReindexAllButtonLabel(
                    LocalizationService.Translate("Index remaining screenshots"),
                    string.Format(
                        LocalizationService.Translate("Index {0} screenshots for gallery search."),
                        total - indexed));
            }
            else
            {
                ReindexAllProgressPanel.Visibility = Visibility.Collapsed;
                ReindexAllBtn.Content = string.Format(
                    LocalizationService.Translate("{0}/{1} indexed"),
                    indexed,
                    total);
                ReindexAllBtn.IsEnabled = false;
                UpdateReindexAllButtonLabel(
                    LocalizationService.Translate("Image search index complete"),
                    LocalizationService.Translate("All visible screenshot gallery items are indexed."));
            }
        }
    }

    private void UpdateReindexAllButtonLabel(string automationName, string helpText)
    {
        ReindexAllBtn.ToolTip = helpText;
        AutomationProperties.SetName(ReindexAllBtn, automationName);
        AutomationProperties.SetHelpText(ReindexAllBtn, helpText);
    }

    private void UpdateImageSearchPlaceholderText()
    {
        if (!IsLoaded)
            return;

        string placeholder;
        string helpText;

        if (HistoryCategoryCombo.SelectedIndex == 3)
        {
            placeholder = LocalizationService.Translate("Search text captures");
            helpText = LocalizationService.Translate("Search saved OCR text captures.");
        }
        else if (HistoryCategoryCombo.SelectedIndex == 2)
        {
            placeholder = LocalizationService.Translate("Search videos and GIFs...");
            helpText = LocalizationService.Translate("Search saved video recordings and GIF captures.");
        }
        else if (HistoryCategoryCombo.SelectedIndex == 4)
        {
            placeholder = LocalizationService.Translate("Search hex, RGB, or color names");
            helpText = LocalizationService.Translate("Search saved colors by hex value, RGB values, or color names.");
        }
        else if (HistoryCategoryCombo.SelectedIndex == 5)
        {
            placeholder = LocalizationService.Translate("Search QR & Barcode text, links, or formats");
            helpText = LocalizationService.Translate("Search saved QR and barcode text, links, or code formats.");
        }
        else
        {
            var (statusCategory, _, _) = _imageSearchIndexService.GetStatusSnapshot();
            var isIndexing = statusCategory == ImageSearchStatus.IndexingInProgress;
            placeholder = isIndexing
                ? LocalizationService.Translate("Search... (indexing)")
                : LocalizationService.Translate("Search...");
            helpText = isIndexing
                ? LocalizationService.Translate("Search your capture gallery while the index continues updating.")
                : LocalizationService.Translate("Search your capture gallery by file name, OCR text, color hex, or code content.");
        }

        ImageSearchPlaceholder.Text = placeholder;
        ImageSearchBox.ToolTip = helpText;
    }

    private void UpdateImageSearchSourceSummary()
    {
        var parts = new List<string>(3);
        if (ImageSearchFileNameCheck.IsChecked)
            parts.Add("Name");
        if (ImageSearchOcrCheck.IsChecked)
            parts.Add("OCR");
        if (ImageSearchExactMatchCheck.IsChecked)
            parts.Add("Exact");

        ImageSearchFiltersSummaryText.Text = parts.Count == 0 ? "None" : string.Join(", ", parts);
        UpdateSearchFilterIcon();
    }

    /// <summary>
    /// Localizes the search menus in code: XAML MenuItem headers are not covered by
    /// LocalizationService.ApplyTo, so they would otherwise stay in English forever.
    /// </summary>
    private void RefreshSearchMenuLabels()
    {
        var lang = _settingsService.Settings.InterfaceLanguage;
        ImageSearchSelectAllItem.Header = LocalizationService.Translate(lang, "Select all");
        ImageSearchCutItem.Header = LocalizationService.Translate(lang, "Cut");
        ImageSearchCopyItem.Header = LocalizationService.Translate(lang, "Copy");
        ImageSearchPasteItem.Header = LocalizationService.Translate(lang, "Paste");
        ImageSearchDeleteTextItem.Header = LocalizationService.Translate(lang, "Delete");
        ImageSearchFileNameCheck.Header = LocalizationService.Translate(lang, "Search file names");
        ImageSearchFileNameCheck.ToolTip = LocalizationService.Translate(lang, "Include screenshot file names in search");
        ImageSearchOcrCheck.Header = LocalizationService.Translate(lang, "Search OCR text");
        ImageSearchOcrCheck.ToolTip = LocalizationService.Translate(lang, "Include recognized screenshot text in search");
        ImageSearchExactMatchCheck.Header = LocalizationService.Translate(lang, "Exact match");
        ImageSearchExactMatchCheck.ToolTip = LocalizationService.Translate(lang, "Require exact phrase/token matches");
        ImageSearchFilterBtn.ToolTip = LocalizationService.Translate(lang, "Search filters");
        AutomationProperties.SetName(ImageSearchFilterBtn, LocalizationService.Translate(lang, "Search filters"));
    }

    /// <summary>
    /// Funnel icon state: neutral normally, accent when the scope differs from the default
    /// (file names + OCR, no exact match) so a narrowed search is visible at a glance.
    /// </summary>
    private void UpdateSearchFilterIcon()
    {
        if (ImageSearchFilterBtn == null)
            return;

        var s = _settingsService.Settings;
        var isDefault = !s.ImageSearchExactMatch &&
                        s.ImageSearchSources.HasFlag(ImageSearchSourceOptions.FileName) &&
                        s.ImageSearchSources.HasFlag(ImageSearchSourceOptions.Ocr);
        var c = isDefault ? Theme.TextSecondary : Theme.Accent;
        ImageSearchFilterBtn.Source = FluentIcons.RenderWpf(
            "filter", System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B), 16);
        ImageSearchFilterBtn.Opacity = isDefault ? 0.55 : 1;
    }

    /// <summary>Neutral idle border for the search box (no cyan tint).</summary>
    private void ApplyIdleSearchBorder()
    {
        if (ImageSearchBorder == null)
            return;

        var c = Theme.TextSecondary;
        ImageSearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(36, c.R, c.G, c.B));
    }

    private void LoadImageSearchSources()
    {
        var sources = _settingsService.Settings.ImageSearchSources;
        _suppressImageSearchSourceEvents = true;
        try
        {
            ImageSearchFileNameCheck.IsChecked = (sources & ImageSearchSourceOptions.FileName) != 0;
            ImageSearchOcrCheck.IsChecked = (sources & ImageSearchSourceOptions.Ocr) != 0;
            ImageSearchExactMatchCheck.IsChecked = _settingsService.Settings.ImageSearchExactMatch;
        }
        finally
        {
            _suppressImageSearchSourceEvents = false;
        }

        UpdateImageSearchSourceSummary();
    }

    private ImageSearchSourceOptions GetImageSearchSourcesFromUi()
    {
        var sources = ImageSearchSourceOptions.None;
        if (ImageSearchFileNameCheck.IsChecked)
            sources |= ImageSearchSourceOptions.FileName;
        if (ImageSearchOcrCheck.IsChecked)
            sources |= ImageSearchSourceOptions.Ocr;
        return sources;
    }

    private void ImageSearchExactMatchCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressImageSearchSourceEvents)
            return;

        var previous = _settingsService.Settings.ImageSearchExactMatch;
        var selected = ImageSearchExactMatchCheck.IsChecked == true;
        UpdateImageSearchPreference(
            "settings.image-search-exact-match",
            "Exact match",
            previous,
            selected,
            value => _settingsService.Settings.ImageSearchExactMatch = value,
            value => ImageSearchExactMatchCheck.IsChecked = value);
    }

    private void ImageSearchSourcesCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _suppressImageSearchSourceEvents)
            return;

        var previous = _settingsService.Settings.ImageSearchSources;
        var selected = GetImageSearchSourcesFromUi();
        UpdateImageSearchPreference(
            "settings.image-search-sources",
            "Search filters",
            previous,
            selected,
            value => _settingsService.Settings.ImageSearchSources = value,
            RestoreImageSearchSourceChecks);
    }

    private void UpdateImageSearchPreference<T>(
        string diagnosticKey,
        string label,
        T previous,
        T current,
        Action<T> setValue,
        Action<T> restoreUi)
    {
        try
        {
            setValue(current);
            _settingsService.Save();
            UpdateImageSearchSourceSummary();
            CancelImageSearchWork();

            if (HistoryCategoryCombo.SelectedIndex == 0)
                ApplyImageSearchFilter();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError(diagnosticKey, ex);
            setValue(previous);
            try
            {
                _settingsService.Save();
            }
            catch (Exception rollbackEx)
            {
                AppDiagnostics.LogError($"{diagnosticKey}-rollback", rollbackEx);
            }

            _suppressImageSearchSourceEvents = true;
            try
            {
                restoreUi(previous);
            }
            finally
            {
                _suppressImageSearchSourceEvents = false;
            }

            UpdateImageSearchSourceSummary();
            HistorySearchStatusText.Text = string.Format(
                LocalizationService.Translate("{0} change was not saved. Previous setting restored."),
                LocalizationService.Translate(label));
            ToastWindow.ShowError(
                string.Format(LocalizationService.Translate("{0} failed"), LocalizationService.Translate(label)),
                LocalizationService.Translate("The previous search setting was restored. Check Config -> Gallery and try again.") + $"\n{ex.Message}");
        }
    }

    private void RestoreImageSearchSourceChecks(ImageSearchSourceOptions sources)
    {
        ImageSearchFileNameCheck.IsChecked = (sources & ImageSearchSourceOptions.FileName) != 0;
        ImageSearchOcrCheck.IsChecked = (sources & ImageSearchSourceOptions.Ocr) != 0;
    }

    private void ImageSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            if (!IsLoaded || _suppressHistorySearchBoxTextEvents)
                return;

            var text = ImageSearchBox.Text ?? "";

            // Sync backing search query fields immediately
            if (HistoryCategoryCombo.SelectedIndex <= 1)  // All (0) or Images (1)
                _imageSearchQuery = text;
            else if (HistoryCategoryCombo.SelectedIndex == 2)
                _mediaSearchQuery = text;
            else if (HistoryCategoryCombo.SelectedIndex == 3)
                _ocrSearchQuery = text;
            else if (HistoryCategoryCombo.SelectedIndex == 4)
                _colorSearchQuery = text;
            else if (HistoryCategoryCombo.SelectedIndex == 5)
                _codeSearchQuery = text;

            ImageSearchClearBtn.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
            ImageSearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(text) && !ImageSearchBox.IsKeyboardFocused
                ? Visibility.Visible
                : Visibility.Collapsed;

            if (HistoryCategoryCombo.SelectedIndex <= 1)  // All (0) or Images (1)
            {
                ImageSearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(_imageSearchQuery) && !ImageSearchBox.IsKeyboardFocused
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                if (string.IsNullOrWhiteSpace(_imageSearchQuery))
                {
                    CancelImageSearchWork();
                    ApplyImageSearchFilter();
                    return;
                }

                SetImageSearchLoading(true);
                QueueImageSearchRefresh();
            }
            else if (HistoryCategoryCombo.SelectedIndex == 2)
            {
                ImageSearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(_mediaSearchQuery) && !ImageSearchBox.IsKeyboardFocused
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                _mediaSearchDebounceTimer.Stop();
                _mediaSearchDebounceTimer.Tick -= FlushMediaSearchDebounce;
                _mediaSearchDebounceTimer.Tick += FlushMediaSearchDebounce;
                _mediaSearchDebounceTimer.Start();
            }
            else if (HistoryCategoryCombo.SelectedIndex == 3)
            {
                ImageSearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(_ocrSearchQuery) && !ImageSearchBox.IsKeyboardFocused
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                _ocrSearchDebounceTimer.Stop();
                _ocrSearchDebounceTimer.Tick -= FlushOcrSearchDebounce;
                _ocrSearchDebounceTimer.Tick += FlushOcrSearchDebounce;
                _ocrSearchDebounceTimer.Start();
            }
            else if (HistoryCategoryCombo.SelectedIndex == 4)
            {
                ImageSearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(_colorSearchQuery) && !ImageSearchBox.IsKeyboardFocused
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                _colorSearchDebounceTimer.Stop();
                _colorSearchDebounceTimer.Tick -= FlushColorSearchDebounce;
                _colorSearchDebounceTimer.Tick += FlushColorSearchDebounce;
                _colorSearchDebounceTimer.Start();
            }
            else if (HistoryCategoryCombo.SelectedIndex == 5)
            {
                ImageSearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(_codeSearchQuery) && !ImageSearchBox.IsKeyboardFocused
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                _codeSearchDebounceTimer.Stop();
                _codeSearchDebounceTimer.Tick -= FlushCodeSearchDebounce;
                _codeSearchDebounceTimer.Tick += FlushCodeSearchDebounce;
                _codeSearchDebounceTimer.Start();
            }
        }
        catch (Exception ex)
        {
            SetImageSearchLoading(false, forceIndexed: true);
            HistorySearchStatusText.Text = LocalizationService.Translate("Search failed. Edit the query or retry from the Gallery.");
            ToastWindow.ShowError(
                LocalizationService.Translate("Search failed"),
                $"{LocalizationService.Translate("CyberSnap could not update the gallery search. Edit the query or retry from the Gallery.")}\n{ex.Message}");
        }
    }

    private void ImageSearchBox_FocusChanged(object sender, RoutedEventArgs e)
    {
        if (ImageSearchBox.IsKeyboardFocused)
        {
            // Sober focus cue (no cyan glow): slightly lifted neutral border.
            var c = Theme.TextSecondary;
            ImageSearchBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromArgb(90, c.R, c.G, c.B));
        }
        else
        {
            ApplyIdleSearchBorder();
        }

        ImageSearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(ImageSearchBox.Text) && !ImageSearchBox.IsKeyboardFocused
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ImageSearchBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape || string.IsNullOrWhiteSpace(ImageSearchBox.Text))
            return;

        try
        {
            CancelImageSearchWork();
            ImageSearchBox.Clear();
            ImageSearchBox.Focus();
            switch (HistoryCategoryCombo.SelectedIndex)
            {
                case 0: // All
                case 1: // Images
                    ApplyImageSearchFilter();
                    break;
                case 2: // Videos & GIFs
                    LoadMediaHistory();
                    break;
                case 3: // Text
                    LoadOcrHistory();
                    break;
                case 4: // Colors
                    LoadColorHistory();
                    break;
                case 5: // Codes
                    LoadCodeHistory();
                    break;
            }
            e.Handled = true;
        }
        catch (Exception ex)
        {
            SetImageSearchLoading(false, forceIndexed: true);
            HistorySearchStatusText.Text = LocalizationService.Translate("Search failed. Edit the query or retry from the Gallery.");
            ToastWindow.ShowError(
                LocalizationService.Translate("Search failed"),
                $"{LocalizationService.Translate("CyberSnap could not update the gallery search. Edit the query or retry from the Gallery.")}\n{ex.Message}");
        }
    }

    private void ReindexAllBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!ReindexAllBtn.IsEnabled)
            return;

        ReindexAllBtn.IsEnabled = false;
        ReindexAllBtn.Content = LocalizationService.Translate("Starting index...");
        ReindexAllProgressPanel.Visibility = Visibility.Visible;
        ReindexAllProgressBar.Visibility = Visibility.Visible;
        HistorySearchStatusText.Text = LocalizationService.Translate("Starting image index refresh...");

        try
        {
            _imageSearchIndexService.RequestSync(_historyService.ImageEntries, _settingsService.Settings.OcrLanguageTag);
            UpdateImageSearchStatus();
            UpdateImageSearchActionButtons();
            UpdateImageSearchPlaceholderText();
            QueueImageIndexRefresh();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.history-reindex-refresh", ex);
            SetImageSearchLoading(false, forceIndexed: true);
            HistorySearchStatusText.Text = LocalizationService.Translate("Index refresh failed. Existing search data is still available.");
            UpdateImageSearchActionButtons();
            ToastWindow.ShowError(
                LocalizationService.Translate("Index refresh failed"),
                $"{LocalizationService.Translate("CyberSnap could not refresh the image search index. Existing search data is still available; try again from the Gallery.")}\n{ex.Message}");
        }
    }

    private bool _filterMenuOpen;

    private void ImageSearchFilterBtn_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        var menu = ImageSearchFilterBtn.ContextMenu;
        if (menu == null)
            return;
        menu.Opened -= FilterMenu_Opened;
        menu.Opened += FilterMenu_Opened;
        menu.Closed -= FilterMenu_Closed;
        menu.Closed += FilterMenu_Closed;
        // Deterministic toggle driven by an explicit open flag (not the desync-prone
        // IsOpen read): always closes first so ghosts can never stack, then opens only
        // when it was not open. No timing involved.
        bool wasOpen = _filterMenuOpen;
        menu.IsOpen = false;
        _filterMenuOpen = false;
        if (wasOpen)
            return;
        // Close the tooltip if it is showing so it doesn't linger over the menu.
        if (ImageSearchFilterBtn.ToolTip is System.Windows.Controls.ToolTip tt && tt.IsOpen)
            tt.IsOpen = false;
        menu.PlacementTarget = ImageSearchFilterBtn;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
        // Opened confirms with _filterMenuOpen = true; if opening silently fails the
        // flag stays false and the next press simply retries.
    }

    private void FilterMenu_Opened(object? sender, System.Windows.RoutedEventArgs e)
    {
        _filterMenuOpen = true;
    }

    private void FilterMenu_Closed(object? sender, System.Windows.RoutedEventArgs e)
    {
        _filterMenuOpen = false;
    }

    private void ImageSearchIcon_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        ImageSearchBox.Focus();
        ImageSearchBox.SelectAll();
    }

    private void ImageSearchClear_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        ImageSearchBox.Clear();
        ImageSearchBox.Focus();
    }

    private void ImageSearchSelectAll_Click(object sender, RoutedEventArgs e)
    {
        ImageSearchBox.SelectAll();
        ImageSearchBox.Focus();
    }

    private void ImageSearchDeleteText_Click(object sender, RoutedEventArgs e)
    {
        ImageSearchBox.Clear();
        ImageSearchBox.Focus();
    }

    private void ImageSearchCut_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(ImageSearchBox.SelectedText))
        {
            System.Windows.Clipboard.SetText(ImageSearchBox.SelectedText);
            ImageSearchBox.SelectedText = "";
        }
    }

    private void ImageSearchCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(ImageSearchBox.SelectedText))
            System.Windows.Clipboard.SetText(ImageSearchBox.SelectedText);
        else if (!string.IsNullOrEmpty(ImageSearchBox.Text))
            System.Windows.Clipboard.SetText(ImageSearchBox.Text);
    }

    private void ImageSearchPaste_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.Clipboard.ContainsText())
        {
            var pasteText = System.Windows.Clipboard.GetText();
            if (!string.IsNullOrEmpty(pasteText))
            {
                var caret = ImageSearchBox.CaretIndex;
                ImageSearchBox.Text = ImageSearchBox.Text.Insert(caret, pasteText);
                ImageSearchBox.CaretIndex = caret + pasteText.Length;
            }
        }
    }

    private void HistoryPanel_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        // All view: infinite scroll
        if (HistoryCategoryCombo.SelectedIndex == 0)
        {
            if (e.VerticalOffset + e.ViewportHeight < e.ExtentHeight - 360) return;
            AppendNextAllPage();
            return;
        }

        if (_useVirtualizedImageHistory)
        {
            UpdateVirtualizedHistoryViewport();
            return;
        }

        if (e.VerticalOffset + e.ViewportHeight < e.ExtentHeight - 360)
            return;

        if (HistoryCategoryCombo.SelectedIndex == 1 && string.IsNullOrWhiteSpace(_imageSearchQuery))
        {
            AppendNextImageHistoryPage();
            return;
        }

        AppendNextFilteredImagePage();
    }

    /// <summary>Appends the next filtered-images page; false when there's nothing left to load.</summary>
    private bool AppendNextFilteredImagePage()
    {
        if (_historyRenderCount >= _filteredHistoryItems.Count)
            return false;

        var previousOffset = ImagesPanel.VerticalOffset;
        var previousCount = _historyRenderCount;
        _historyRenderCount = Math.Min(_historyRenderCount + HistoryAppendPageSize, _filteredHistoryItems.Count);
        var appendCount = _historyRenderCount - previousCount;
        if (appendCount <= 0)
            return false;
        var appended = _filteredHistoryItems.GetRange(previousCount, appendCount);

        _historyItems.AddRange(appended);
        AppendGroupedHistoryItems(HistoryStack, appended, CreateHistoryCard, _filteredHistoryItems);
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (IsLoaded && HistoryTab.IsChecked == true && HistoryCategoryCombo.SelectedIndex == 0)
                ImagesPanel.ScrollToVerticalOffset(previousOffset);
        }, System.Windows.Threading.DispatcherPriority.Background);
        return true;
    }

    /// <summary>
    /// Applies the stored retention/count limits on gallery open. The pruning controls
    /// themselves live in Configuration → Gallery; the gallery no longer edits them.
    /// </summary>
    private void LoadPruneSettings()
    {
        // Apply pruning on startup so limits take effect immediately
        _historyService.PruneByRetention(_settingsService.Settings.HistoryRetention);
        _historyService.PruneByCount(_settingsService.Settings.HistoryCountLimit, _settingsService.Settings.HistoryDeleteOriginalOnPrune);
    }
}
