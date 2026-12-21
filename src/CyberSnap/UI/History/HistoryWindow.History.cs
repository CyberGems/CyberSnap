using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CyberSnap.Helpers;
using CyberSnap.Models;
using CyberSnap.Services;
using Image = System.Windows.Controls.Image;
using WpfButton = System.Windows.Controls.Button;
using WpfPoint = System.Windows.Point;

namespace CyberSnap.UI;

public partial class HistoryWindow
{
    private bool _selectMode;
    private bool _wasSelectAllDelete; // tracks if Select All was used before Delete Selected
    private bool _selectAllActive;    // when true, lazy-loaded cards auto-select in All tab
    private List<HistoryItemVM> _historyItems = new();
    private List<HistoryItemVM> _filteredHistoryItems = new();
    private List<HistoryItemVM> _gifItems = new();
    private IReadOnlyList<HistoryEntry> _allImageHistoryEntries = Array.Empty<HistoryEntry>();
    private List<HistoryItemVM> _allHistoryItems = new();
    private Dictionary<string, HistoryItemVM> _allHistoryItemsByPath = new(StringComparer.OrdinalIgnoreCase);
    private List<HistoryItemVM> _allGifItems = new();
    private List<HistoryItemVM> _filteredGifItems = new();
    private bool _mediaHistoryCacheReady;
    private string? _mediaHistoryCacheKey;
    private string _imageSearchQuery = "";
    private bool _suppressImageSearchSourceEvents;
    private CancellationTokenSource? _searchFilterCts;
    private int _searchFilterVersion;
    private string _lastImmediateSearchQuery = "";
    private ImageSearchSourceOptions _lastImmediateSearchSources = ImageSearchSourceOptions.None;
    private bool _lastImmediateSearchExactMatch;
    private List<HistoryItemVM> _lastImmediateSearchResults = new();
    private int _historyRenderCount;
    private int _gifRenderCount;
    private bool _suppressHistorySearchBoxTextEvents;
    private const int HistoryPageSize = 60;
    private const int HistoryInitialPageSize = 18;
    private const int ImageHistoryPageSize = HistoryInitialPageSize;
    private const int HistoryAppendPageSize = 18;
    private const int HistoryLookaheadCount = 6;
    private const int HistoryVirtualizationThreshold = 240;
    private const double HistoryCardMargin = 3d;
    private const double HistoryCardPreferredWidth = 192d;
    private const double HistoryCardMinWidth = 164d;
    private const double HistoryCardMaxWidth = 256d;
    private const double HistoryCardHorizontalGap = HistoryCardMargin * 2d;
    private const double HistoryCardFullWidth = HistoryCardPreferredWidth + HistoryCardHorizontalGap;
    private const double HistoryCardImageAspectRatio = 100d / HistoryCardPreferredWidth;
    private const double HistoryVirtualRowHeight = 156d;
    private const int HistoryVirtualRowBuffer = 3;
    private const int HistoryPrefetchRowBuffer = 2;
    private const int HistoryPrefetchLimit = 48;
    private bool _useVirtualizedImageHistory;
    private bool _imageHistoryLoadFailed;
    private int _virtualizedHistoryColumns = 1;
    private int _virtualizedHistoryStartIndex = -1;
    private int _virtualizedHistoryEndIndex = -1;
    private Border? _historyTopSpacer;
    private Border? _historyBottomSpacer;
    private WrapPanel? _historyVirtualizedPanel;
    private readonly Dictionary<OcrHistoryEntry, string> _ocrSearchTextCache = new();
    private readonly Dictionary<ColorHistoryEntry, string> _colorSearchTextCache = new();
    private readonly Dictionary<CodeHistoryEntry, string> _codeSearchTextCache = new();

    private bool ShouldUseVirtualizedImageHistory(IReadOnlyCollection<HistoryItemVM> items)
        => items.Count >= HistoryVirtualizationThreshold;

    private void ShowHistoryEmptyState(string title, string detail, bool showRetry = false)
    {
        var translatedTitle = LocalizationService.Translate(title);
        var translatedDetail = LocalizationService.Translate(detail);
        HistoryEmptyTitle.Text = translatedTitle;
        HistoryEmptyTitle.ToolTip = translatedTitle;
        AutomationProperties.SetHelpText(HistoryEmptyTitle, translatedTitle);
        HistoryEmptyLabel.Text = translatedDetail;
        HistoryEmptyLabel.ToolTip = translatedDetail;
        AutomationProperties.SetHelpText(HistoryEmptyLabel, translatedDetail);
        HistoryEmptyRetryButton.Visibility = showRetry ? Visibility.Visible : Visibility.Collapsed;
        HistoryEmptyText.Visibility = Visibility.Visible;
    }

    private void HideHistoryEmptyState()
    {
        HistoryEmptyRetryButton.Visibility = Visibility.Collapsed;
        HistoryEmptyText.Visibility = Visibility.Collapsed;
    }

    private void HistoryEmptyRetryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_historyLoadInProgress)
            return;

        _ = LoadHistoryAsync();
    }

    private sealed record PreparedHistoryItemData(
        HistoryEntry Entry,
        string ThumbPath,
        string Dimensions,
        string TimeAgo,
        string FileNameSearchText,
        string NormalizedFileNameSearchText,
        string SearchText,
        string NormalizedSearchText,
        string ImageSearchStatusText,
        string ImageSearchDiagnosticsText,
        string ImageSearchMatchText,
        bool IsSelected);

    private bool TryRefreshLoadedImageHistoryIncrementally()
    {
        if (!_historyImageCacheReady || _historyLoadInProgress || _pendingHistoryDiskRefresh)
            return false;

        var selectedPaths = _allHistoryItems
            .Where(item => item.IsSelected)
            .Select(item => item.Entry.FilePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var entries = _historyService.ImageEntries;
        
        int oldTotalCount = _allImageHistoryEntries?.Count ?? 0;
        int newTotalCount = entries.Count;
        int diff = newTotalCount - oldTotalCount;
        if (diff > 0)
        {
            _historyRenderCount += diff;
        }
        else if (newTotalCount < _historyRenderCount)
        {
            _historyRenderCount = newTotalCount;
        }

        _allImageHistoryEntries = entries;
        ResetMaterializedImageHistory();
        EnsureMaterializedImageHistoryItems(Math.Min(_historyRenderCount <= 0 ? ImageHistoryPageSize : _historyRenderCount, entries.Count), selectedPaths);
        ApplyImageSearchFilter();

        return true;
    }

    private HistoryItemVM CreateHistoryItemViewModel(HistoryEntry entry, bool isSelected, bool hydrateSearchMetadata)
    {
        var vm = new HistoryItemVM();
        UpdateHistoryItemViewModel(vm, entry, isSelected, hydrateSearchMetadata);
        return vm;
    }

    private void UpdateHistoryItemViewModel(HistoryItemVM vm, HistoryEntry entry, bool isSelected, bool hydrateSearchMetadata)
    {
        var previousEntry = vm.Entry;
        var thumbnailSourceChanged =
            previousEntry is not null &&
            string.Equals(previousEntry.FilePath, entry.FilePath, StringComparison.OrdinalIgnoreCase) &&
            (previousEntry.FileSizeBytes != entry.FileSizeBytes ||
             previousEntry.Width != entry.Width ||
             previousEntry.Height != entry.Height);

        if (thumbnailSourceChanged)
            ResetHistoryItemThumbnail(vm, entry.FilePath);

        vm.Entry = entry;
        vm.ThumbPath = entry.Kind == HistoryKind.Video
            ? GetVideoThumbnailPath(entry.FilePath)
            : entry.FilePath;
        vm.Dimensions = entry.Width > 0 ? $"{entry.Width} x {entry.Height}" : "";
        vm.TimeAgo = FormatTimeAgo(entry.CapturedAt);
        vm.FileNameSearchText = Path.GetFileNameWithoutExtension(entry.FileName);
        vm.NormalizedFileNameSearchText = ImageSearchQueryMatcher.Normalize(vm.FileNameSearchText);
        if (hydrateSearchMetadata)
            HydrateHistoryItemSearchMetadata(vm);
        else
        {
            vm.SearchText = vm.FileNameSearchText;
            vm.NormalizedSearchText = vm.NormalizedFileNameSearchText;
            vm.ImageSearchStatusText = "";
            vm.ImageSearchOcrState = null;
            vm.ImageSearchDiagnosticsText = "";
            vm.ImageSearchMatchText = "";
            vm.SearchMetadataHydrated = false;
        }
        vm.OcrSearchText = "";
        vm.SemanticSearchText = "";

        vm.IsSelected = isSelected;
        if (vm.ThumbnailLoaded && IsStaleHistoryPlaceholder(vm.ThumbnailSource, entry.Kind))
        {
            vm.ThumbnailLoaded = false;
            vm.ThumbnailSource = null;
        }
        if ((vm.ThumbnailSource is null || !vm.ThumbnailLoaded) &&
            TryGetThumbFromCache(entry.FilePath, out var cachedThumb) &&
            cachedThumb is not null && !IsStaleHistoryPlaceholder(cachedThumb, entry.Kind))
        {
            vm.ThumbnailSource = cachedThumb;
            vm.ThumbnailLoaded = true;
        }

        if (vm.ThumbnailLoaded)
            RememberHistoryItemThumbnailFingerprint(vm, entry);
    }

    private static void ResetHistoryItemThumbnail(HistoryItemVM vm, string filePath)
    {
        RemoveThumbFromCache(filePath);
        vm.ThumbnailLoaded = false;
        vm.ThumbnailSource = null;
        vm.ThumbnailFileSizeBytes = 0;
        vm.ThumbnailWidth = 0;
        vm.ThumbnailHeight = 0;
        if (vm.ThumbnailImage is Image image)
        {
            image.Source = GetHistoryPlaceholder(vm.Entry?.Kind ?? HistoryKind.Image);
            image.Opacity = 1;
        }
    }

    private static void RememberHistoryItemThumbnailFingerprint(HistoryItemVM vm, HistoryEntry entry)
    {
        vm.ThumbnailFileSizeBytes = entry.FileSizeBytes;
        vm.ThumbnailWidth = entry.Width;
        vm.ThumbnailHeight = entry.Height;
    }

    private void HydrateHistoryItemSearchMetadata(HistoryItemVM vm)
    {
        vm.SearchText = _imageSearchIndexService.BuildSearchText(vm.Entry.FilePath, vm.Entry.FileName);
        vm.NormalizedSearchText = ImageSearchQueryMatcher.Normalize(vm.SearchText);
        if (_settingsService.Settings.ShowImageSearchBar)
        {
            var diagnostics = _imageSearchIndexService.GetDiagnostics(
                vm.Entry.FilePath,
                vm.Entry.FileName,
                _imageSearchQuery,
                _settingsService.Settings.ImageSearchSources,
                _settingsService.Settings.ImageSearchExactMatch);
            vm.ImageSearchOcrState = diagnostics.OcrState;
            vm.ImageSearchStatusText = LocalizeImageSearchStatus(diagnostics.OcrState, diagnostics.HasOcrText);
            vm.ImageSearchDiagnosticsText = diagnostics.DetailsText;
            vm.ImageSearchMatchText = diagnostics.MatchText;
        }
        else
        {
            vm.ImageSearchStatusText = "";
            vm.ImageSearchOcrState = null;
            vm.ImageSearchDiagnosticsText = "";
            vm.ImageSearchMatchText = "";
        }

        vm.SearchMetadataHydrated = true;
    }

    /// <summary>
    /// The index service reports states as an enum because its text is English-only;
    /// the Gallery is what turns them into localized labels.
    /// </summary>
    private static string LocalizeImageSearchStatus(ImageSearchOcrState state, bool hasOcrText) => state switch
    {
        ImageSearchOcrState.Indexed => LocalizationService.Translate(hasOcrText ? "OCR ready" : "No text"),
        ImageSearchOcrState.RetryableError => LocalizationService.Translate("OCR error"),
        ImageSearchOcrState.Failed => LocalizationService.Translate("OCR failed"),
        _ => ""
    };

    private void HydrateHistoryItemSearchMetadataIfNeeded(HistoryItemVM vm)
    {
        if (!vm.SearchMetadataHydrated)
            HydrateHistoryItemSearchMetadata(vm);
    }

    private void HydrateHistoryItemsForSearch(IEnumerable<HistoryItemVM> items)
    {
        foreach (var item in items)
            HydrateHistoryItemSearchMetadataIfNeeded(item);
    }

    private void ResetMaterializedImageHistory()
    {
        _allHistoryItems.Clear();
        _allHistoryItemsByPath.Clear();
        _lastImmediateSearchQuery = "";
        _lastImmediateSearchResults = new List<HistoryItemVM>();
    }

    private void InvalidateHistoryCategoryCaches()
    {
        _mediaHistoryCacheReady = false;
        _mediaHistoryCacheKey = null;
    }

    private void EnsureMaterializedImageHistoryItems(int count, HashSet<string>? selectedPaths = null)
    {
        if (_allImageHistoryEntries.Count == 0)
            return;

        var targetCount = Math.Clamp(count, 0, _allImageHistoryEntries.Count);
        // The list must mirror the first N entries in order. A previous filtered
        // render (All-tab search) can leave a non-prefix subset behind, and appending
        // from Count onwards would then duplicate and misorder entries.
        if (!IsMaterializedImageHistoryPrefix(targetCount))
        {
            ResetMaterializedImageHistory();
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var startingCount = _allHistoryItems.Count;
        for (var i = _allHistoryItems.Count; i < targetCount; i++)
        {
            var entry = _allImageHistoryEntries[i];
            if (_allHistoryItemsByPath.TryGetValue(entry.FilePath, out var existing))
            {
                _allHistoryItems.Add(existing);
                continue;
            }

            var vm = CreateHistoryItemViewModel(entry, selectedPaths?.Contains(entry.FilePath) == true, hydrateSearchMetadata: false);
            _allHistoryItems.Add(vm);
            _allHistoryItemsByPath[entry.FilePath] = vm;
        }

        sw.Stop();
        if (_allHistoryItems.Count != startingCount)
        {
            AppDiagnostics.LogInfo(
                "history.materialize-images",
                $"added={_allHistoryItems.Count - startingCount} loaded={_allHistoryItems.Count}/{_allImageHistoryEntries.Count} elapsedMs={sw.ElapsedMilliseconds}");
        }
    }

    private bool IsMaterializedImageHistoryPrefix(int targetCount)
    {
        if (_allHistoryItems.Count > targetCount)
            return false;

        for (var i = 0; i < _allHistoryItems.Count; i++)
        {
            if (!string.Equals(
                    _allHistoryItems[i].Entry.FilePath,
                    _allImageHistoryEntries[i].FilePath,
                    StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private void EnsureAllImageHistoryItemsMaterialized()
    {
        EnsureMaterializedImageHistoryItems(_allImageHistoryEntries.Count);
    }

    private async Task LoadHistoryAsync(bool preserveScroll = false, double savedOffset = 0)
    {
        var loadSw = System.Diagnostics.Stopwatch.StartNew();
        _historyLoadCts?.Cancel();
        _historyLoadCts?.Dispose();
        _historyLoadCts = new CancellationTokenSource();
        var cancellationToken = _historyLoadCts.Token;
        var version = ++_historyLoadVersion;
        _historyLoadInProgress = true;
        _imageHistoryLoadFailed = false;
        _deferHistoryMonitor = true;
        var loadStartOffset = preserveScroll ? savedOffset : ImagesPanel.VerticalOffset;
        HistoryStack.Children.Clear();
        HideHistoryEmptyState();
        HistoryCountText.Text = LocalizationService.Translate("Loading captures...");
        _lastImmediateSearchQuery = "";
        _lastImmediateSearchSources = ImageSearchSourceOptions.None;
        _lastImmediateSearchExactMatch = false;
        _lastImmediateSearchResults = new List<HistoryItemVM>();

        try
        {
            await Task.Yield();
            var entries = _historyService.ImageEntries;
            var selectedPaths = _allHistoryItems
                .Where(i => i.IsSelected)
                .Select(i => i.Entry.FilePath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            _allImageHistoryEntries = entries;
            ResetMaterializedImageHistory();
            _historyRenderCount = Math.Min(ImageHistoryPageSize, entries.Count);
            EnsureMaterializedImageHistoryItems(_historyRenderCount, selectedPaths);
            ApplyImageSearchFilter();
            _historyImageCacheReady = true;
            QueueOrphanThumbnailCleanup();
            PrimeHistoryFingerprint();
            UpdateHistoryActionButtons();
            // Same-filter background reload rebuilt the tree: restore scroll unless this
            // load was superseded or a navigate-to-item has its own scroll target.
            if (preserveScroll && version == _historyLoadVersion && _pendingNavigateToPath == null)
                RestoreGalleryScroll(ImagesPanel, loadStartOffset);
            if (_settingsService.Settings.AutoIndexImages)
            {
                _ = Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        if (IsLoaded && HistoryTab.IsChecked == true && HistoryCategoryCombo.SelectedIndex == 0)
                            _imageSearchIndexService.RequestSync(entries, _settingsService.Settings.OcrLanguageTag);
                    }
                    catch (Exception ex)
                    {
                        AppDiagnostics.LogError("settings.image-search-request", ex);
                    }
                }, System.Windows.Threading.DispatcherPriority.Background);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.history-load", ex);
            _imageHistoryLoadFailed = true;
            HistoryStack.Children.Clear();
            _allImageHistoryEntries = Array.Empty<HistoryEntry>();
            _allHistoryItems.Clear();
            _allHistoryItemsByPath.Clear();
            _filteredHistoryItems.Clear();
            _historyItems.Clear();
            ShowHistoryEmptyState("Couldn't load captures", "Retry loading the Gallery. If it still fails, check the app log.", showRetry: true);
            HistoryCountText.Text = LocalizationService.Translate("Gallery unavailable");
            UpdateHistoryActionButtons();
        }
        finally
        {
            loadSw.Stop();
            AppDiagnostics.LogInfo(
                "history.load-images",
                $"loaded={_allHistoryItems.Count}/{_allImageHistoryEntries.Count} elapsedMs={loadSw.ElapsedMilliseconds}");
            if (version == _historyLoadVersion)
            {
                _historyLoadInProgress = false;
                _deferHistoryMonitor = false;
                UpdateHistoryMonitorState();
                if (_pendingHistoryDiskRefresh || _pendingHistoryUiRefresh)
                {
                    _historyRefreshTimer.Stop();
                    _historyRefreshTimer.Start();
                }

                if (_pendingNavigateToPath != null)
                    TryNavigateToPendingItem();
            }
        }
    }

    private void RenderHistoryItems()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        _useVirtualizedImageHistory = ShouldUseVirtualizedImageHistory(_filteredHistoryItems);
        if (_useVirtualizedImageHistory)
        {
            RenderVirtualizedHistoryItems(resetScrollPosition: true);
            return;
        }

        HistoryStack.Children.Clear();
        _historyItems = _filteredHistoryItems.GetRange(0, _historyRenderCount);
        AppendGroupedHistoryItems(HistoryStack, _historyItems, CreateHistoryCard, _filteredHistoryItems);
        EnsureGalleryViewportFilled();
        var renderLookahead = Math.Min(HistoryLookaheadCount, _allHistoryItems.Count - _historyRenderCount);
        PrimeHistoryThumbnailLoads(_historyItems, _allHistoryItems, _historyRenderCount, Math.Max(0, renderLookahead));
        sw.Stop();
        AppDiagnostics.LogInfo(
            "history.render-images",
            $"rendered={_historyItems.Count} filtered={_filteredHistoryItems.Count} elapsedMs={sw.ElapsedMilliseconds}");
    }

    private void AppendNextImageHistoryPage()
    {
        if (_historyRenderCount >= _allImageHistoryEntries.Count)
            return;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var previousOffset = ImagesPanel.VerticalOffset;
        var previousCount = _allHistoryItems.Count;
        _historyRenderCount = Math.Min(_historyRenderCount + ImageHistoryPageSize, _allImageHistoryEntries.Count);
        EnsureMaterializedImageHistoryItems(_historyRenderCount);

        var appendCount = _historyRenderCount - previousCount;
        if (appendCount <= 0)
            return;
        var appended = _allHistoryItems.GetRange(previousCount, appendCount);

        _filteredHistoryItems.AddRange(appended);
        _historyItems.AddRange(appended);
        AppendGroupedHistoryItems(HistoryStack, appended, CreateHistoryCard, _filteredHistoryItems);
        var lookaheadCount = Math.Min(HistoryLookaheadCount, _allHistoryItems.Count - _historyRenderCount);
        PrimeHistoryThumbnailLoads(appended, _allHistoryItems, _historyRenderCount, Math.Max(0, lookaheadCount));
        UpdateLoadedImageHistoryCountText();

        _ = Dispatcher.BeginInvoke(() =>
        {
            if (IsLoaded && HistoryTab.IsChecked == true && HistoryCategoryCombo.SelectedIndex == 0)
                ImagesPanel.ScrollToVerticalOffset(previousOffset);
        }, System.Windows.Threading.DispatcherPriority.Background);
        sw.Stop();
        AppDiagnostics.LogInfo(
            "history.append-images",
            $"appended={appended.Count} loaded={_historyRenderCount}/{_allImageHistoryEntries.Count} elapsedMs={sw.ElapsedMilliseconds}");
    }

    private void UpdateLoadedImageHistoryCountText()
    {
        var loadedCount = _filteredHistoryItems.Count;
        var totalCount = _allImageHistoryEntries.Count;
        long visibleBytes = 0;
        foreach (var item in _filteredHistoryItems)
            visibleBytes += GetHistoryItemFileSize(item);

        var loadedPrefix = totalCount > loadedCount
            ? $"{loadedCount} {LocalizationService.Translate("of")} {totalCount} {LocalizationService.Translate("captures loaded")}"
            : $"{loadedCount} {LocalizationService.Translate(loadedCount == 1 ? "capture" : "captures")}";
        HistoryCountText.Text = $"{loadedPrefix} · {FormatStorageSize(visibleBytes)}";
    }

    private void RenderVirtualizedHistoryItems(bool resetScrollPosition)
    {
        EnsureHistoryVirtualizedElements();
        _historyItems.Clear();
        _virtualizedHistoryStartIndex = -1;
        _virtualizedHistoryEndIndex = -1;

        if (resetScrollPosition)
            ImagesPanel.ScrollToVerticalOffset(0);

        UpdateVirtualizedHistoryViewport();
    }

    private void EnsureHistoryVirtualizedElements()
    {
        if (_historyTopSpacer is not null &&
            _historyBottomSpacer is not null &&
            _historyVirtualizedPanel is not null &&
            HistoryStack.Children.Count == 3 &&
            ReferenceEquals(HistoryStack.Children[0], _historyTopSpacer) &&
            ReferenceEquals(HistoryStack.Children[1], _historyVirtualizedPanel) &&
            ReferenceEquals(HistoryStack.Children[2], _historyBottomSpacer))
            return;

        _historyTopSpacer = new Border { Height = 0 };
        _historyVirtualizedPanel = new WrapPanel();
        _historyBottomSpacer = new Border { Height = 0 };

        HistoryStack.Children.Clear();
        HistoryStack.Children.Add(_historyTopSpacer);
        HistoryStack.Children.Add(_historyVirtualizedPanel);
        HistoryStack.Children.Add(_historyBottomSpacer);
    }

    private void UpdateVirtualizedHistoryViewport()
    {
        if (!_useVirtualizedImageHistory || _historyVirtualizedPanel is null || _historyTopSpacer is null || _historyBottomSpacer is null)
            return;

        var totalCount = _filteredHistoryItems.Count;
        if (totalCount == 0)
        {
            _historyVirtualizedPanel.Children.Clear();
            _historyTopSpacer.Height = 0;
            _historyBottomSpacer.Height = 0;
            _historyItems.Clear();
            UpdateHistoryActionButtons();
            return;
        }

        var availableWidth = ImagesPanel.ViewportWidth > 0 ? ImagesPanel.ViewportWidth : ImagesPanel.ActualWidth;
        var columns = Math.Max(1, (int)Math.Floor(Math.Max(HistoryCardFullWidth, availableWidth - 6) / HistoryCardFullWidth));
        _virtualizedHistoryColumns = columns;

        var totalRows = (int)Math.Ceiling(totalCount / (double)columns);
        var viewportHeight = ImagesPanel.ViewportHeight > 0 ? ImagesPanel.ViewportHeight : 600d;
        var visibleRows = Math.Max(1, (int)Math.Ceiling(viewportHeight / HistoryVirtualRowHeight));
        var firstVisibleRow = Math.Max(0, (int)Math.Floor(ImagesPanel.VerticalOffset / HistoryVirtualRowHeight));
        var startRow = Math.Max(0, firstVisibleRow - HistoryVirtualRowBuffer);
        var endRowExclusive = Math.Min(totalRows, firstVisibleRow + visibleRows + HistoryVirtualRowBuffer);
        var startIndex = Math.Min(totalCount, startRow * columns);
        var endIndex = Math.Min(totalCount, endRowExclusive * columns);

        if (startIndex == _virtualizedHistoryStartIndex && endIndex == _virtualizedHistoryEndIndex)
            return;

        _virtualizedHistoryStartIndex = startIndex;
        _virtualizedHistoryEndIndex = endIndex;
        _historyTopSpacer.Height = startRow * HistoryVirtualRowHeight;
        _historyBottomSpacer.Height = Math.Max(0, (totalRows - endRowExclusive) * HistoryVirtualRowHeight);

        var visibleCount = endIndex - startIndex;
        var visibleItems = _filteredHistoryItems.GetRange(startIndex, visibleCount);
        _historyItems = visibleItems;
        _historyVirtualizedPanel.Children.Clear();
        for (int i = 0; i < visibleItems.Count; i++)
            _historyVirtualizedPanel.Children.Add(GetOrCreateHistoryCard(visibleItems[i]));

        var prefetchAfter = Math.Min(columns * HistoryPrefetchRowBuffer, _filteredHistoryItems.Count - endIndex);
        PrimeHistoryThumbnailLoads(visibleItems, _filteredHistoryItems, endIndex, Math.Max(0, prefetchAfter));
        UpdateHistoryActionButtons();
    }

    private static void PrimeHistoryThumbnailLoads(IEnumerable<HistoryItemVM> items)
    {
        int queued = 0;
        foreach (var item in items)
        {
            if (queued >= HistoryPrefetchLimit)
                break;

            if (item.ThumbnailLoaded && item.ThumbnailSource != null)
                continue;

            queued++;
            PrimeThumbLoad(item);
        }
    }

    private static void PrimeHistoryThumbnailLoads(
        IReadOnlyList<HistoryItemVM> primary,
        IReadOnlyList<HistoryItemVM> secondary,
        int secondaryStart,
        int secondaryCount)
    {
        int queued = 0;
        var seen = secondaryCount > 0 ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;

        for (int i = 0; i < primary.Count; i++)
        {
            if (queued >= HistoryPrefetchLimit)
                return;

            var item = primary[i];
            seen?.Add(item.Entry.FilePath);

            if (item.ThumbnailLoaded && item.ThumbnailSource != null)
                continue;

            queued++;
            PrimeThumbLoad(item);
        }

        if (seen is null || secondaryCount <= 0)
            return;

        var end = secondaryStart + secondaryCount;
        for (int i = secondaryStart; i < end; i++)
        {
            if (queued >= HistoryPrefetchLimit)
                return;

            var item = secondary[i];
            if (!seen.Add(item.Entry.FilePath))
                continue;

            if (item.ThumbnailLoaded && item.ThumbnailSource != null)
                continue;

            queued++;
            PrimeThumbLoad(item);
        }
    }

    private Border CreateHistoryCard(HistoryItemVM vm)
    {
        if (ShouldShowHistoryCardStatus(vm))
            HydrateHistoryItemSearchMetadataIfNeeded(vm);

        var shell = BuildMediaCardShell(vm, () =>
        {
            try
            {
                if (!File.Exists(vm.Entry.FilePath))
                {
                    ShowHistoryFileMissingError(vm.Entry.FilePath);
                    return false;
                }

                using var bmp = BitmapPerf.LoadDetached(vm.Entry.FilePath);
                if (!ClipboardService.CopyToClipboard(bmp, vm.Entry.FilePath))
                    throw new InvalidOperationException(LocalizationService.Translate("Clipboard copy failed."));
                ToastWindow.Show(LocalizationService.Translate("Copied"), string.Format(LocalizationService.Translate("{0} screenshot copied"), vm.Dimensions));
                return true;
            }
            catch (Exception ex)
            {
                ToastWindow.ShowError(LocalizationService.Translate("Copy failed"),
                    LocalizationService.Translate("CyberSnap could not copy this capture. Try again from Config -> Gallery, or open the saved screenshot manually.") + $"\n{ex.Message}",
                    vm.Entry.FilePath);
                return false;
            }
        });

        var fileNameBlock = new TextBlock
        {
            Text = vm.Entry.FileName,
            FontSize = 11,
            FontFamily = new System.Windows.Media.FontFamily(UiChrome.PreferredFamilyName),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        vm.FileNameTextBlock = fileNameBlock;
        shell.InfoPanel.Children.Add(fileNameBlock);

        var visibleStatus = ShouldShowHistoryCardStatus(vm) ? vm.ImageSearchStatusText : "";
        var timeAndStatus = string.IsNullOrWhiteSpace(visibleStatus)
            ? vm.TimeAgo
            : $"{vm.TimeAgo} · {visibleStatus}";
        var timeStatusBlock = new TextBlock
        {
            Text = timeAndStatus,
            FontSize = 10,
            FontFamily = new System.Windows.Media.FontFamily(UiChrome.PreferredFamilyName),
            Foreground = Theme.Brush(Theme.TextMuted),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        vm.TimeStatusTextBlock = timeStatusBlock;
        shell.InfoPanel.Children.Add(timeStatusBlock);

        RefreshHistoryCardTextMetadata(vm);
        AddCategoryTint(shell.Root, Theme.GalleryImageAccent);
        return shell.Card;
    }

    private Border GetOrCreateHistoryCard(HistoryItemVM vm)
    {
        if (vm.Card is Border existing)
        {
            DetachElementFromParent(existing);
            if (ShouldShowHistoryCardStatus(vm))
                HydrateHistoryItemSearchMetadataIfNeeded(vm);
            RefreshHistoryCardTextMetadata(vm);
            UpdateCardSelection(vm);
            RefreshCardThumbnail(vm);
            return existing;
        }

        return CreateHistoryCard(vm);
    }

    private void RefreshHistoryCardTextMetadata(HistoryItemVM vm)
    {
        if (vm.FileNameTextBlock != null)
        {
            vm.FileNameTextBlock.Text = vm.Entry.FileName;
            vm.FileNameTextBlock.ToolTip = vm.Entry.FileName;
            AutomationProperties.SetName(vm.FileNameTextBlock, LocalizationService.Translate("Gallery file name"));
            AutomationProperties.SetHelpText(vm.FileNameTextBlock, vm.Entry.FileName);
        }

        if (vm.TimeStatusTextBlock != null)
        {
            var visibleStatus = ShouldShowHistoryCardStatus(vm) ? vm.ImageSearchStatusText : "";
            var timeAndStatus = string.IsNullOrWhiteSpace(visibleStatus)
                ? vm.TimeAgo
                : $"{vm.TimeAgo} · {visibleStatus}";
            vm.TimeStatusTextBlock.Text = timeAndStatus;
            AutomationProperties.SetName(vm.TimeStatusTextBlock, LocalizationService.Translate(
                string.IsNullOrWhiteSpace(visibleStatus)
                    ? "Gallery capture time"
                    : "Gallery capture time and search status"));
            AutomationProperties.SetHelpText(vm.TimeStatusTextBlock, timeAndStatus);
        }

    }

    private static void RefreshCardThumbnail(HistoryItemVM vm)
    {
        if (vm.ThumbnailImage is not Image image)
            return;

        var thumbnailFingerprintChanged =
            vm.ThumbnailLoaded &&
            (vm.ThumbnailFileSizeBytes != vm.Entry.FileSizeBytes ||
             vm.ThumbnailWidth != vm.Entry.Width ||
             vm.ThumbnailHeight != vm.Entry.Height);
        if (thumbnailFingerprintChanged)
            ResetHistoryItemThumbnail(vm, vm.Entry.FilePath);

        if (vm.ThumbnailLoaded && IsStaleHistoryPlaceholder(vm.ThumbnailSource, vm.Entry.Kind))
        {
            vm.ThumbnailLoaded = false;
            vm.ThumbnailSource = null;
        }

        if ((vm.ThumbnailSource is null || !vm.ThumbnailLoaded) &&
            TryGetThumbFromCache(vm.Entry.FilePath, out var cachedThumb) &&
            cachedThumb is not null && !IsStaleHistoryPlaceholder(cachedThumb, vm.Entry.Kind))
        {
            vm.ThumbnailSource = cachedThumb;
            vm.ThumbnailLoaded = true;
            RememberHistoryItemThumbnailFingerprint(vm, vm.Entry);
        }

        image.Source = vm.ThumbnailSource ?? GetHistoryPlaceholder(vm.Entry.Kind);
        image.Opacity = 1;

        if (!vm.ThumbnailLoaded || vm.ThumbnailSource is null || IsStaleHistoryPlaceholder(vm.ThumbnailSource, vm.Entry.Kind))
            LoadThumbAsync(image, vm);
    }

    private static bool ShouldShowHistoryCardStatus(HistoryItemVM vm) =>
        vm.ImageSearchOcrState is ImageSearchOcrState.Indexed
            or ImageSearchOcrState.RetryableError
            or ImageSearchOcrState.Failed;

    private void UpdateCardSelection(HistoryItemVM vm)
    {
        if (vm.Card is null)
            return;

        // Central store is authoritative; keep the VM flag in sync for legacy readers.
        SyncVmFromStore(vm);

        // Update card tooltip based on select mode
        if (_selectMode)
        {
            vm.Card.ToolTip = LocalizationService.Translate("Click to select this item");
            if (vm.ImageContainer is FrameworkElement imgContainer)
                imgContainer.ToolTip = LocalizationService.Translate("Click to select this item");
        }
        else
        {
            vm.Card.ToolTip = null;
            if (vm.ImageContainer is FrameworkElement imgContainer)
            {
                if (vm.Entry?.Kind is HistoryKind.Image or HistoryKind.Sticker)
                {
                    imgContainer.ToolTip = _settingsService.Settings.HistoryClickAction switch
                    {
                        HistoryClickAction.CopyToClipboard => LocalizationService.Translate("Copy to clipboard"),
                        HistoryClickAction.OpenInDefaultViewer => LocalizationService.Translate("Open in default viewer"),
                        _ => LocalizationService.Translate("Open in Annotation Editor"),
                    };
                }
                else
                {
                    imgContainer.ToolTip = _settingsService.Settings.HistoryClickAction switch
                    {
                        HistoryClickAction.CopyToClipboard => LocalizationService.Translate("Copy to clipboard"),
                        HistoryClickAction.OpenInDefaultViewer => LocalizationService.Translate("Open in default viewer"),
                        _ => LocalizationService.Translate("Open in Video & GIF Trimmer"),
                    };
                }
            }
        }

        if (vm.SelectionBadge is Border badge)
            ApplyGalleryBadgeWithMode(badge, vm.IsSelected);
    }

    private void ToggleSelectMode(object sender, RoutedEventArgs e)
    {
        _selectMode = !_selectMode;
        _wasSelectAllDelete = false;
        _selectAllActive = false;
        if (!_selectMode)
        {
            ClearCurrentHistorySelections();
        }
        // Keep search text/layout stable: selection works on the filtered set.

        UpdateSelectModeControls();
        RefreshVisibleCardSelections();
        UpdateImageSearchActionButtons();
    }

    private void SelectAllClick(object sender, RoutedEventArgs e)
    {
        _wasSelectAllDelete = true;
        RebuildSelectionStoreFromCards();
        SelectAllInCategory();
    }

    private void UnselectClick(object sender, RoutedEventArgs e)
    {
        _wasSelectAllDelete = false;
        _selectAllActive = false;
        ClearCurrentHistorySelections();
        RefreshVisibleCardSelections();
        UpdateHistoryActionButtons();
    }

    private void UpdateSelectModeControls()
    {
        RefreshSelectBtnVisual();
        SelectAllBtn.Visibility = _selectMode ? Visibility.Visible : Visibility.Collapsed;
        SelectAllBtn.ToolTip = LocalizationService.Translate("Select all items in the current filter");
        UnselectBtn.Visibility = _selectMode ? Visibility.Visible : Visibility.Collapsed;
        UnselectBtn.ToolTip = LocalizationService.Translate("Clear selection");
        UpdateHistoryActionButtons();
    }

    private void UpdateHistoryActionButtons()
    {
        if (!IsLoaded)
            return;

        var visibleCount = GetCurrentVisibleHistoryItemCount();
        var totalCount = GetCurrentTotalHistoryItemCount();
        var selectedCount = GetCurrentSelectedHistoryItemCount();
        var deletableCount = DeletableCountInCategory();
        var historyUnavailable = HistoryCategoryCombo.SelectedIndex == 0 && _imageHistoryLoadFailed;
        var categoryLabel = GetCurrentHistoryCategoryLabel(2);
        var totalCategoryLabel = GetCurrentHistoryCategoryLabel(totalCount);
        var selectedCategoryLabel = GetCurrentHistoryCategoryLabel(selectedCount);

        SelectBtn.IsEnabled = !historyUnavailable && (visibleCount > 0 || _selectMode);
        // "Vaciar categoría/filtro en un click": always visible, single confirm (not hidden in select mode).
        // Icon-only button: the live count travels in the tooltip and automation name below.
        DeleteAllBtn.Visibility = Visibility.Visible;
        DeleteAllBtn.IsEnabled = !historyUnavailable && deletableCount > 0;
        DeleteSelectedBtn.Visibility = _selectMode ? Visibility.Visible : Visibility.Collapsed;
        DeleteSelectedBtn.IsEnabled = !historyUnavailable && _selectMode && selectedCount > 0;
        // Count badge on the button: distinguishes it from Clear-all at a glance.
        DeleteSelectedCountBadge.Visibility = selectedCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        DeleteSelectedCountText.Text = selectedCount > 0 ? selectedCount.ToString() : "";

        var selectHelp = _selectMode
            ? string.Format(LocalizationService.Translate("Finish selecting {0}"), categoryLabel)
            : string.Format(LocalizationService.Translate("Select {0}"), categoryLabel);
        var selectName = selectHelp;
        var deleteAllHelp = totalCount > 0
            ? string.Format(LocalizationService.Translate("Delete all {0} {1} from the Gallery. Source files on disk will also be deleted."), totalCount, totalCategoryLabel)
            : string.Format(LocalizationService.Translate("No {0} to clear in the current category"), categoryLabel);
        var deleteAllName = totalCount > 0
            ? string.Format(LocalizationService.Translate("Delete all {0} {1} in the current gallery category"), totalCount, totalCategoryLabel)
            : string.Format(LocalizationService.Translate("Clear {0}"), categoryLabel);
        var deleteSelectedHelp = selectedCount > 0
            ? string.Format(LocalizationService.Translate("Delete {0} selected {1} from the Gallery. Source files on disk will also be deleted."), selectedCount, selectedCategoryLabel)
            : string.Format(LocalizationService.Translate("Select {0} before removing selected items"), categoryLabel);
        var deleteSelectedName = selectedCount > 0
            ? string.Format(LocalizationService.Translate("Delete {0} selected {1}"), selectedCount, selectedCategoryLabel)
            : string.Format(LocalizationService.Translate("Remove selected {0}"), categoryLabel);

        SelectBtn.ToolTip = selectHelp;
        DeleteAllBtn.ToolTip = deleteAllHelp;
        DeleteSelectedBtn.ToolTip = deleteSelectedHelp;
        AutomationProperties.SetName(SelectBtn, selectName);
        AutomationProperties.SetName(DeleteAllBtn, deleteAllName);
        AutomationProperties.SetName(DeleteSelectedBtn, deleteSelectedName);
        AutomationProperties.SetHelpText(SelectBtn, selectHelp);
        AutomationProperties.SetHelpText(DeleteAllBtn, deleteAllHelp);
        AutomationProperties.SetHelpText(DeleteSelectedBtn, deleteSelectedHelp);
    }

    private string GetCurrentHistoryCategoryLabel(int count)
        => LocalizationService.Translate(HistoryCategoryCombo.SelectedIndex switch
        {
            0 => count == 1 ? "gallery item" : "gallery items",
            1 => count == 1 ? "screenshot" : "screenshots",
            2 => count == 1 ? "video/GIF" : "videos & GIFs",
            3 => count == 1 ? "text capture" : "text captures",
            4 => count == 1 ? "color" : "colors",
            5 => count == 1 ? "QR & Barcode scan" : "QR & Barcode scans",
            _ => count == 1 ? "gallery item" : "gallery items"
        });

    private int GetCurrentVisibleHistoryItemCount()
    {
        return HistoryCategoryCombo.SelectedIndex switch
        {
            0 => CountAllCardsInVisualTree(HistoryStack),
            1 => _filteredHistoryItems.Count,
            2 => _filteredGifItems.Count,
            3 => _filteredOcrEntries.Count,
            4 => _filteredColorEntries.Count,
            5 => _filteredCodeEntries.Count,
            _ => 0
        };
    }

    private int GetCurrentTotalHistoryItemCount()
    {
        return HistoryCategoryCombo.SelectedIndex switch
        {
            0 => _historyService.ImageEntries.Count
                 + _historyService.MediaEntries.Count
                 + _historyService.OcrEntries.Count
                 + _historyService.ColorEntries.Count
                 + _historyService.CodeEntries.Count,
            1 => _historyService.ImageEntries.Count,
            2 => _historyService.MediaEntries.Count,
            3 => _historyService.OcrEntries.Count,
            4 => _historyService.ColorEntries.Count,
            5 => _historyService.CodeEntries.Count,
            _ => 0
        };
    }

    private int GetCurrentSelectedHistoryItemCount()
    {
        // Authoritative store; falls back to visual walk only before first sync.
        try { return SelectedCountInCategory(); }
        catch { return 0; }
    }

    private static int CountAllCardsInVisualTree(System.Windows.DependencyObject root)
    {
        var count = 0;
        WalkVisualBorders(root, border =>
        {
            if (border.Tag is HistoryItemVM || border.Tag is bool)
                count++;
        });
        return count;
    }

    private static void WalkVisualBorders(System.Windows.DependencyObject parent, Action<Border> action)
    {
        if (parent is Border b)
        {
            action(b);
            if (b.Child != null)
                WalkVisualBorders(b.Child, action);
            return;
        }
        var childrenCount = System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < childrenCount; i++)
            WalkVisualBorders(System.Windows.Media.VisualTreeHelper.GetChild(parent, i), action);
    }

    private void ClearCurrentHistorySelections()
    {
        ClearGallerySelection();
        PushStoreToVisibleCards();
    }

    private void RefreshVisibleCardSelections()
    {
        PushStoreToVisibleCards();
    }

    private IEnumerable<HistoryItemVM> GetCurrentHistorySelectionItems()
    {
        return HistoryCategoryCombo.SelectedIndex switch
        {
            0 => _filteredHistoryItems,
            1 => _filteredHistoryItems,
            2 => _filteredGifItems,
            _ => Enumerable.Empty<HistoryItemVM>()
        };
    }

    private IEnumerable<Border> GetCurrentSelectableCards()
    {
        return HistoryCategoryCombo.SelectedIndex switch
        {
            // Text cards live inside WrapPanels (same as Colors/Codes), not as direct children.
            3 => GetWrappedSelectableCards(OcrStack),
            4 => GetWrappedSelectableCards(ColorStack),
            5 => GetWrappedSelectableCards(CodeStack),
            _ => Enumerable.Empty<Border>()
        };
    }

    private static IEnumerable<Border> GetWrappedSelectableCards(System.Windows.Controls.Panel stack)
    {
        foreach (var child in stack.Children)
        {
            if (child is Border b && IsSelectableHistoryCard(b))
                yield return b;
            if (child is WrapPanel wrap)
            {
                foreach (var card in wrap.Children.OfType<Border>().Where(IsSelectableHistoryCard))
                    yield return card;
            }
        }
    }

    private static bool IsSelectableHistoryCard(Border card)
    {
        return card.Child is Grid root &&
               FindSelectableBadge(root) is not null;
    }

    private void ClearSelectableCardSelection(Border card)
    {
        if (HistoryCategoryCombo.SelectedIndex == 3)
            card.Tag = false;
        else if (HistoryCategoryCombo.SelectedIndex == 4)
            card.Tag = null;
        else if (HistoryCategoryCombo.SelectedIndex == 5)
            card.Tag = null;

        RefreshSelectableCardSelection(card);
    }

    private void RefreshSelectableCardSelection(Border card)
    {
        if (card.Child is not Grid root)
            return;

        var badge = FindSelectableBadge(root);
        if (badge is null)
            return;

        // Fixed mapping (was 1/3/4 -> always false for Text/Colors/Codes).
        var cat = CurrentGalleryCategory();
        bool selected;
        if (cat == GalleryCategory.Text && card.DataContext is OcrHistoryEntry ocr)
        {
            selected = _selectedOcr.Contains(ocr);
            card.Tag = selected;
        }
        else if (cat == GalleryCategory.Colors && card.DataContext is ColorHistoryEntry color)
        {
            selected = card.Tag is ColorHistoryEntry tagged && ReferenceEquals(tagged, color)
                       || _selectedColor.Contains(color);
            card.Tag = selected ? color : null;
        }
        else if (cat == GalleryCategory.Codes && card.DataContext is CodeHistoryEntry code)
        {
            selected = card.Tag is CodeHistoryEntry tagged && ReferenceEquals(tagged, code)
                       || _selectedCode.Contains(code);
            card.Tag = selected ? code : null;
        }
        else if (card.Tag is bool b && cat == GalleryCategory.Text)
        {
            selected = b;
        }
        else
        {
            selected = false;
        }

        UpdateSelectableCardSelection(card, badge, selected);
    }

    private void DeleteAllClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var cat = CurrentGalleryCategory();
            var searchActive = !string.IsNullOrWhiteSpace(ImageSearchBox?.Text);
            var deletableCount = DeletableCountInCategory();
            var tab = GetCurrentHistoryCategoryLabel(deletableCount);
            if (deletableCount <= 0)
            {
                SetHistoryDeleteStatus(string.Format(LocalizationService.Translate("No {0} to delete."), tab));
                UpdateHistoryActionButtons();
                return;
            }

            // Single confirmation (was 2-step). Filtered delete is explicit in the title.
            var scope = searchActive
                ? LocalizationService.Translate("matching the current filter")
                : LocalizationService.Translate("in the current category");
            var title = string.Format(LocalizationService.Translate("Delete {0} {1} {2}?"), deletableCount, tab, scope);
            var body = LocalizationService.Translate("This action CANNOT be undone. Source files on disk will also be deleted.");
            // Name what goes away, not just how many: a short preview keeps the
            // confirmation concrete without listing hundreds of entries.
            var targets = DescribeDeleteAllTargets(cat, searchActive);
            if (targets.Count > 0)
            {
                var preview = string.Join(", ", targets.Take(3));
                if (targets.Count > 3)
                    preview += "…";
                body += $"\n\n{preview}";
            }
            if (!ThemedConfirmDialog.Confirm(this, title, body,
                    LocalizationService.Translate("Delete"), LocalizationService.Translate("Cancel")))
            {
                SetHistoryDeleteStatus($"{LocalizationService.Translate("Delete canceled")}. {LocalizationService.Translate("Kept")} {deletableCount} {tab}.");
                UpdateHistoryActionButtons();
                return;
            }

            CancelImageSearchWork();
            if (searchActive && (cat == GalleryCategory.All || cat == GalleryCategory.Images ||
                                 cat == GalleryCategory.Media ||
                                 cat == GalleryCategory.Text || cat == GalleryCategory.Colors ||
                                 cat == GalleryCategory.Codes))
            {
                DeleteFilteredCategory(cat);
            }
            else if (HistoryCategoryCombo.SelectedIndex == 0)
            {
                // "All" tab: clear everything across all categories
                _historyService.ClearImages();
                _historyService.ClearMedia();
                _historyService.ClearOcr();
                _historyService.ClearColors();
                _historyService.ClearCodes();
                _allGifItems.Clear();
            }
            else if (HistoryCategoryCombo.SelectedIndex == 1) _historyService.ClearImages();
            else if (HistoryCategoryCombo.SelectedIndex == 2)
            {
                _historyService.ClearMedia();
                _allGifItems.Clear();
            }
            else if (HistoryCategoryCombo.SelectedIndex == 3) _historyService.ClearOcr();
            else if (HistoryCategoryCombo.SelectedIndex == 4) _historyService.ClearColors();
            else if (HistoryCategoryCombo.SelectedIndex == 5) _historyService.ClearCodes();

            ClearGallerySelection();
            _selectMode = false;
            UpdateSelectModeControls();

            InvalidateHistoryCategoryCaches();
            _historyImageCacheReady = false;
            LoadCurrentHistoryTab();
            Dispatcher.BeginInvoke(() => UpdateCategoryCounts());
            UpdateImageSearchActionButtons();
            UpdateHistoryActionButtons();
            SetHistoryDeleteStatus(string.Format(LocalizationService.Translate("Deleted all {0}."), tab));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.history-delete-all", ex);
            SetHistoryDeleteStatus(string.Format(
                LocalizationService.Translate("Delete failed for {0}. Refresh the Gallery and try again."),
                GetCurrentHistoryCategoryLabel(2)));
            ToastWindow.ShowError(
                LocalizationService.Translate("Delete failed"),
                string.Format(LocalizationService.Translate("CyberSnap could not finish deleting {0}. Refresh the Gallery and try again."), GetCurrentHistoryCategoryLabel(2)) + $"\n{ex.Message}");
        }
    }

    /// <summary>
    /// Short names of what a bulk delete will remove, so the confirmation names
    /// the captures instead of only counting them.
    /// </summary>
    private List<string> DescribeDeleteAllTargets(GalleryCategory cat, bool searchActive)
    {
        var names = new List<string>();

        void Add(object? raw)
        {
            var name = DescribeHistoryEntry(raw);
            if (!string.IsNullOrWhiteSpace(name))
                names.Add(name);
        }

        void AddRange<T>(IEnumerable<T> entries)
        {
            foreach (var entry in entries)
                Add(entry);
        }

        switch (cat)
        {
            case GalleryCategory.All when searchActive:
                AddRange(_filteredUnifiedEntries.Select(item => item.RawEntry));
                break;
            case GalleryCategory.All:
                AddRange(_historyService.ImageEntries);
                AddRange(_historyService.MediaEntries);
                AddRange(_historyService.OcrEntries);
                AddRange(_historyService.ColorEntries);
                AddRange(_historyService.CodeEntries);
                break;
            case GalleryCategory.Images:
                AddRange(searchActive ? _filteredHistoryItems.Select(vm => vm.Entry) : _historyService.ImageEntries);
                break;
            case GalleryCategory.Media:
                AddRange(searchActive ? _filteredGifItems.Select(vm => vm.Entry) : _historyService.MediaEntries);
                break;
            case GalleryCategory.Text:
                AddRange(searchActive ? _filteredOcrEntries : _historyService.OcrEntries);
                break;
            case GalleryCategory.Colors:
                AddRange(searchActive ? _filteredColorEntries : _historyService.ColorEntries);
                break;
            case GalleryCategory.Codes:
                AddRange(searchActive ? _filteredCodeEntries : _historyService.CodeEntries);
                break;
        }

        return names;
    }

    private static string DescribeHistoryEntry(object? raw)
    {
        var text = raw switch
        {
            HistoryEntry file => file.FileName,
            OcrHistoryEntry ocr => ocr.Text,
            ColorHistoryEntry color => color.Hex,
            CodeHistoryEntry code => code.Text,
            _ => ""
        };

        text = (text ?? "").ReplaceLineEndings(" ").Trim();
        return text.Length <= 40 ? text : text[..40] + "…";
    }

    private void DeleteSelectedClick(object sender, RoutedEventArgs e)
    {
        try
        {
            // Capture selections before showing the dialog. ShowDialog pumps dispatcher messages,
            // so a pending history refresh can rebuild the All view and clear selected card state.
            RebuildSelectionStoreFromCards();
            var cat = CurrentGalleryCategory();
            List<HistoryEntry> fileEntriesToDelete = new();
            List<OcrHistoryEntry> ocrEntriesToDelete = new();
            List<ColorHistoryEntry> colorEntriesToDelete = new();
            List<CodeHistoryEntry> codeEntriesToDelete = new();
            List<HistoryItemVM> mediaItemsToDelete = new();

            if (cat == GalleryCategory.All)
            {
                var files = _selectedFilePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var u in _filteredUnifiedEntries)
                {
                    switch (u.RawEntry)
                    {
                        case HistoryEntry fe when files.Contains(fe.FilePath):
                            fileEntriesToDelete.Add(fe);
                            break;
                        case OcrHistoryEntry ocr when _selectedOcr.Contains(ocr):
                            ocrEntriesToDelete.Add(ocr);
                            break;
                        case ColorHistoryEntry color when _selectedColor.Contains(color):
                            colorEntriesToDelete.Add(color);
                            break;
                        case CodeHistoryEntry code when _selectedCode.Contains(code):
                            codeEntriesToDelete.Add(code);
                            break;
                    }
                }
                // Fallback for cards materialized outside the filtered list (legacy visual set).
                foreach (var card in _selectedCardsInAllTab)
                {
                    if (card.Tag is HistoryItemVM vm && vm.Entry != null && files.Contains(vm.Entry.FilePath)
                        && !fileEntriesToDelete.Contains(vm.Entry))
                        fileEntriesToDelete.Add(vm.Entry);
                    else if (_unifiedCardEntries.TryGetValue(card, out var entry))
                    {
                        if (entry is HistoryEntry fileEntry && files.Contains(fileEntry.FilePath) && !fileEntriesToDelete.Contains(fileEntry))
                            fileEntriesToDelete.Add(fileEntry);
                        else if (entry is OcrHistoryEntry ocr && _selectedOcr.Contains(ocr) && !ocrEntriesToDelete.Contains(ocr))
                            ocrEntriesToDelete.Add(ocr);
                        else if (entry is ColorHistoryEntry color && _selectedColor.Contains(color) && !colorEntriesToDelete.Contains(color))
                            colorEntriesToDelete.Add(color);
                        else if (entry is CodeHistoryEntry code && _selectedCode.Contains(code) && !codeEntriesToDelete.Contains(code))
                            codeEntriesToDelete.Add(code);
                    }
                }
            }
            else if (cat == GalleryCategory.Images)
            {
                foreach (var vm in _filteredHistoryItems)
                {
                    if (IsFileSelected(vm.Entry))
                        fileEntriesToDelete.Add(vm.Entry);
                }
            }
            else if (cat == GalleryCategory.Media)
            {
                mediaItemsToDelete = _filteredGifItems.Where(i => IsFileSelected(i.Entry)).ToList();
            }
            else if (cat == GalleryCategory.Text)
            {
                ocrEntriesToDelete = _selectedOcr.ToList();
            }
            else if (cat == GalleryCategory.Colors)
            {
                colorEntriesToDelete = _selectedColor.ToList();
            }
            else if (cat == GalleryCategory.Codes)
            {
                codeEntriesToDelete = _selectedCode.ToList();
            }

            var selectedCount = fileEntriesToDelete.Count
                                + ocrEntriesToDelete.Count
                                + colorEntriesToDelete.Count
                                + codeEntriesToDelete.Count
                                + mediaItemsToDelete.Count;
            var selectedLabel = GetCurrentHistoryCategoryLabel(selectedCount);
            if (selectedCount <= 0)
            {
                SetHistoryDeleteStatus(string.Format(
                    LocalizationService.Translate("Select {0} to delete."),
                    GetCurrentHistoryCategoryLabel(2)));
                UpdateHistoryActionButtons();
                return;
            }

            if (!ConfirmDeleteSelected(selectedCount, selectedLabel))
            {
                // When "Select All" was used, cancel exits select mode cleanly.
                if (_wasSelectAllDelete || _selectAllActive)
                {
                    _wasSelectAllDelete = false;
                    _selectAllActive = false;
                    _selectMode = false;
                    ClearCurrentHistorySelections();
                    UpdateSelectModeControls();
                    RefreshVisibleCardSelections();
                }
                return;
            }

            _wasSelectAllDelete = false;
            _selectAllActive = false;
            CancelImageSearchWork();

            // ── Now clear UI selection state ──
            ClearGallerySelection();
            _selectMode = false;
            UpdateSelectModeControls();

            // ── Execute deletions ──
            if (fileEntriesToDelete.Count > 0)
                _historyService.DeleteEntries(fileEntriesToDelete);
            if (ocrEntriesToDelete.Count > 0)
                _historyService.DeleteOcrEntries(ocrEntriesToDelete);
            if (colorEntriesToDelete.Count > 0)
                _historyService.DeleteColorEntries(colorEntriesToDelete);
            if (codeEntriesToDelete.Count > 0)
                _historyService.DeleteCodeEntries(codeEntriesToDelete);
            if (mediaItemsToDelete.Count > 0)
                DeleteMediaItems(mediaItemsToDelete);

            InvalidateHistoryCategoryCaches();
            _historyImageCacheReady = false;
            LoadCurrentHistoryTab();
            Dispatcher.BeginInvoke(() => UpdateCategoryCounts());
            UpdateImageSearchActionButtons();
            UpdateHistoryActionButtons();
            SetHistoryDeleteStatus(string.Format(LocalizationService.Translate("Deleted {0} selected {1}."), selectedCount, selectedLabel));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.history-delete-selected", ex);
            SetHistoryDeleteStatus(string.Format(
                LocalizationService.Translate("Delete failed for selected {0}. Refresh the Gallery and try again."),
                GetCurrentHistoryCategoryLabel(2)));
            ToastWindow.ShowError(
                LocalizationService.Translate("Delete failed"),
                string.Format(LocalizationService.Translate("CyberSnap could not finish deleting the selected {0}. Refresh the Gallery and try again."), GetCurrentHistoryCategoryLabel(2)) + $"\n{ex.Message}");
        }
    }

    private void SetHistoryDeleteStatus(string message)
    {
        HistorySearchStatusText.Text = message;
    }

    private bool ConfirmDeleteSelected(int selectedCount, string categoryLabel)
    {
        var del = LocalizationService.Translate("Delete");
        var title = string.Format(LocalizationService.Translate("Delete {0} selected items?"), selectedCount);
        var body = LocalizationService.Translate("This action CANNOT be undone.");
        if (ThemedConfirmDialog.Confirm(this, title, body, del, LocalizationService.Translate("Cancel")))
            return true;

        SetHistoryDeleteStatus($"{LocalizationService.Translate("Delete canceled")}. {LocalizationService.Translate("Kept")} {selectedCount} {LocalizationService.Translate("selected")} {categoryLabel}.");
        UpdateHistoryActionButtons();
        return false;
    }

    /// <summary>Live state of one gallery date group (collapsible header + cards).</summary>
    private sealed class HistoryDateGroupState
    {
        public DateTime Date;
        public int Total;
        public bool Collapsed;
        public WpfButton Header = null!;
        public TextBlock DateText = null!;
        public TextBlock CountText = null!;
        public TextBlock Chevron = null!;
        public RotateTransform ChevronRotation = null!;
        public Border? Separator;
        public WrapPanel Wrap = null!;
    }

    private static string HistoryDateKey(DateTime date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private bool IsHistoryDateCollapsed(DateTime date) =>
        _settingsService.Settings.CollapsedHistoryDates.Contains(HistoryDateKey(date));

    private void SetHistoryDateCollapsed(DateTime date, bool collapsed)
    {
        var list = _settingsService.Settings.CollapsedHistoryDates;
        var key = HistoryDateKey(date);
        if (collapsed)
        {
            if (!list.Contains(key))
                list.Add(key);
            while (list.Count > 120)
                list.RemoveAt(0);
        }
        else
        {
            list.Remove(key);
        }
        _settingsService.Save();
    }

    private static Dictionary<DateTime, int> CountHistoryDateTotals<T>(IEnumerable<T> source, Func<T, DateTime> dateOf)
    {
        var totals = new Dictionary<DateTime, int>();
        foreach (var item in source)
        {
            var date = dateOf(item).Date;
            totals[date] = totals.TryGetValue(date, out var count) ? count + 1 : 1;
        }
        return totals;
    }

    private void AppendGroupedHistoryItems(System.Windows.Controls.Panel target, IEnumerable<HistoryItemVM> items, Func<HistoryItemVM, Border> cardFactory, IReadOnlyList<HistoryItemVM>? totalsSource = null)
    {
        var materialized = items as IReadOnlyList<HistoryItemVM> ?? items.ToList();
        var totals = CountHistoryDateTotals(totalsSource ?? materialized, static vm => vm.Entry.CapturedAt);

        WrapPanel? currentWrap = target.Children.Count > 0 ? target.Children[target.Children.Count - 1] as WrapPanel : null;
        DateTime? currentDate = currentWrap?.Tag is DateTime tagDate ? tagDate : null;

        var updatedWraps = new HashSet<WrapPanel>();
        foreach (var item in materialized)
        {
            var itemDate = item.Entry.CapturedAt.Date;
            if (currentWrap is null || currentDate != itemDate)
            {
                Border? separator = null;
                if (target.Children.Count > 0)
                {
                    separator = new Border
                    {
                        Height = 1,
                        Background = Theme.Brush(Theme.BorderSubtle),
                        Margin = new Thickness(6, 26, 6, 0)
                    };
                    target.Children.Add(separator);
                }

                totals.TryGetValue(itemDate, out int total);
                var state = CreateHistoryDateGroup(target, itemDate, total, separator);

                currentWrap = state.Wrap;
                currentDate = itemDate;
            }

            currentWrap.Children.Add(cardFactory(item));
            updatedWraps.Add(currentWrap);
        }

        foreach (var wrap in updatedWraps)
            UpdateHistoryWrapPanelCardWidths(wrap);
    }

    private HistoryDateGroupState CreateHistoryDateGroup(System.Windows.Controls.Panel target, DateTime date, int total, Border? separator)
    {
        var state = new HistoryDateGroupState
        {
            Date = date,
            Total = total,
            Collapsed = IsHistoryDateCollapsed(date),
            Separator = separator,
        };

        state.ChevronRotation = new RotateTransform(0);
        state.Chevron = new TextBlock
        {
            Text = "›",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            FontFamily = new System.Windows.Media.FontFamily(UiChrome.PreferredFamilyName),
            Foreground = Theme.Brush(Theme.Accent),
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            RenderTransformOrigin = new WpfPoint(0.5, 0.5),
            RenderTransform = state.ChevronRotation,
        };
        state.DateText = new TextBlock
        {
            Text = FormatHistoryGroupLabel(date).ToUpperInvariant(),
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            FontFamily = new System.Windows.Media.FontFamily(UiChrome.PreferredFamilyName),
            Foreground = Theme.Brush(Theme.Accent),
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Opacity = 0.9,
        };
        state.CountText = new TextBlock
        {
            Text = total.ToString(CultureInfo.InvariantCulture),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            FontFamily = new System.Windows.Media.FontFamily(UiChrome.PreferredFamilyName),
            Foreground = Theme.Brush(Theme.Accent),
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
        };
        var countPill = new Border
        {
            Background = Theme.Brush(Theme.AccentSubtle),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 2, 9, 2),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Child = state.CountText,
        };
        var row = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Children = { state.Chevron, state.DateText, countPill },
        };

        state.Header = new WpfButton
        {
            Content = row,
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(6, 18, 0, 12),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
            Cursor = System.Windows.Input.Cursors.Hand,
            FocusVisualStyle = System.Windows.Application.Current?.TryFindResource("CyberSnapFocusVisual") as Style,
            Tag = state,
        };
        state.Header.Template = CreateHistoryGroupHeaderTemplate();
        state.Header.Click += (_, _) => ToggleHistoryDateGroup(state);
        ApplyHistoryDateGroupLabel(state);
        target.Children.Add(state.Header);

        state.Wrap = CreateHistoryWrapPanel(date);
        state.Wrap.Visibility = state.Collapsed ? Visibility.Collapsed : Visibility.Visible;
        if (state.Separator is not null)
            state.Separator.Visibility = state.Wrap.Visibility;
        target.Children.Add(state.Wrap);
        ApplyHistoryDateGroupChevron(state, animate: false);
        return state;
    }

    private static ControlTemplate CreateHistoryGroupHeaderTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "Bd");
        border.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding(nameof(WpfButton.Padding)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(WpfButton)) { VisualTree = border };
        var hover = new Trigger { Property = WpfButton.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.TabHoverBg), "Bd"));
        template.Triggers.Add(hover);
        var pressed = new Trigger { Property = WpfButton.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Brush(Theme.TabActiveBg), "Bd"));
        template.Triggers.Add(pressed);
        return template;
    }

    private void ToggleHistoryDateGroup(HistoryDateGroupState state)
    {
        state.Collapsed = !state.Collapsed;
        state.Wrap.Visibility = state.Collapsed ? Visibility.Collapsed : Visibility.Visible;
        if (state.Separator is not null)
            state.Separator.Visibility = state.Wrap.Visibility;
        ApplyHistoryDateGroupLabel(state);
        ApplyHistoryDateGroupChevron(state, animate: true);
        // Persist off the critical path: the settings save hits disk and made the toggle lag.
        var date = state.Date;
        bool collapsed = state.Collapsed;
        _ = Dispatcher.BeginInvoke(
            () => SetHistoryDateCollapsed(date, collapsed),
            System.Windows.Threading.DispatcherPriority.Background);
        if (!collapsed)
        {
            // Layout just ran with width 0 while collapsed; recompute card widths once visible.
            _ = Dispatcher.BeginInvoke(
                () => UpdateHistoryWrapPanelCardWidths(state.Wrap),
                System.Windows.Threading.DispatcherPriority.Background);
        }
        EnsureGalleryViewportFilled();
    }

    private void ApplyHistoryDateGroupLabel(HistoryDateGroupState state)
    {
        state.DateText.Text = FormatHistoryGroupLabel(state.Date).ToUpperInvariant();
        string action = LocalizationService.Translate(state.Collapsed ? "Expand group" : "Collapse group");
        state.Header.ToolTip = action;
        AutomationProperties.SetName(state.Header, $"{state.DateText.Text}, {state.Total}");
        AutomationProperties.SetHelpText(state.Header, action);
    }

    private void ApplyHistoryDateGroupChevron(HistoryDateGroupState state, bool animate)
    {
        double target = state.Collapsed ? 0d : 90d;
        if (animate && !Motion.Disabled)
        {
            state.ChevronRotation.BeginAnimation(
                RotateTransform.AngleProperty, Motion.To(target, 140, Motion.SmoothOut));
        }
        else
        {
            state.ChevronRotation.BeginAnimation(RotateTransform.AngleProperty, null);
            state.ChevronRotation.Angle = target;
        }
    }

    /// <summary>Re-translates date group headers (e.g. after a language switch) without rebuilding cards.</summary>
    private void RefreshHistoryGroupHeaderLabels()
    {
        foreach (var panel in new System.Windows.Controls.Panel[] { HistoryStack, GifStack })
        {
            if (panel is null)
                continue;
            foreach (var child in panel.Children)
            {
                if (child is WpfButton header && header.Tag is HistoryDateGroupState state)
                    ApplyHistoryDateGroupLabel(state);
            }
        }
    }

    private System.Windows.Controls.ScrollViewer? ActiveGalleryScrollPanel() =>
        HistoryCategoryCombo.SelectedIndex == 2 ? GifsPanel : ImagesPanel;

    /// <summary>True when the active gallery viewport isn't filled (same 360px threshold as infinite scroll).</summary>
    private bool GalleryViewportNeedsFill()
    {
        var panel = ActiveGalleryScrollPanel();
        return panel is not null && panel.ExtentHeight <= panel.ViewportHeight + 360;
    }

    /// <summary>Appends one more page on the active tab; false when there's nothing left to load.</summary>
    private bool TryAppendNextGalleryPage()
    {
        if (HistoryCategoryCombo.SelectedIndex == 0)
        {
            if (_allLastAppendIndex >= _filteredUnifiedEntries.Count)
                return false;
            AppendNextAllPage();
            return true;
        }
        if (HistoryCategoryCombo.SelectedIndex == 2)
            return AppendNextMediaHistoryPage();
        if (_useVirtualizedImageHistory)
            return false;
        if (HistoryCategoryCombo.SelectedIndex == 1 && string.IsNullOrWhiteSpace(_imageSearchQuery))
        {
            int before = _historyRenderCount;
            AppendNextImageHistoryPage();
            return _historyRenderCount > before;
        }
        return AppendNextFilteredImagePage();
    }

    private bool _galleryFillScheduled;

    /// <summary>
    /// Collapsing groups can leave the viewport unfilled with no scrollbar (so infinite
    /// scroll never fires). Top it up with a few pages so navigation can continue.
    /// Strictly bounded and coalesced: background refreshes rebuild to the first page,
    /// and without this an unbounded fill would fight them in a loop, materializing
    /// thousands of hidden cards. Stops early when pages land in collapsed groups
    /// (no visible growth), since further pages would be invisible work.
    /// </summary>
    private void EnsureGalleryViewportFilled()
    {
        if (_galleryFillScheduled)
            return;
        _galleryFillScheduled = true;
        _ = Dispatcher.BeginInvoke(() =>
        {
            _galleryFillScheduled = false;
            for (int i = 0; i < 6 && GalleryViewportNeedsFill() && TryAppendNextGalleryPage(); i++)
            {
                var panel = ActiveGalleryScrollPanel();
                double before = panel?.ExtentHeight ?? 0;
                panel?.UpdateLayout();
                double after = panel?.ExtentHeight ?? 0;
                if (after - before < 8)
                    break;
            }
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private WrapPanel CreateHistoryWrapPanel(DateTime itemDate)
    {
        var wrap = new WrapPanel
        {
            Tag = itemDate,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch
        };
        wrap.Loaded += (_, _) => UpdateHistoryWrapPanelCardWidths(wrap);
        wrap.SizeChanged += (_, _) => UpdateHistoryWrapPanelCardWidths(wrap);
        return wrap;
    }

    private static void UpdateHistoryWrapPanelCardWidths(WrapPanel wrap)
    {
        var availableWidth = wrap.ActualWidth;
        if (double.IsNaN(availableWidth) || double.IsInfinity(availableWidth) || availableWidth <= 0)
            return;

        var minimumOuterWidth = HistoryCardMinWidth + HistoryCardHorizontalGap;
        var maxColumns = Math.Max(1, (int)Math.Floor(availableWidth / minimumOuterWidth));
        var columns = Math.Max(1, (int)Math.Round(availableWidth / HistoryCardFullWidth));
        columns = Math.Min(columns, maxColumns);

        var targetWidth = Math.Floor(availableWidth / columns) - HistoryCardHorizontalGap;
        if (availableWidth >= minimumOuterWidth)
            targetWidth = Math.Clamp(targetWidth, HistoryCardMinWidth, HistoryCardMaxWidth);
        else
            targetWidth = Math.Max(0, availableWidth - HistoryCardHorizontalGap);

        for (int i = 0; i < wrap.Children.Count; i++)
        {
            if (wrap.Children[i] is not Border card)
                continue;

            if (Math.Abs(card.Width - targetWidth) > 0.5)
                card.Width = targetWidth;
        }
    }

    private static double GetHistoryCardImageHeight(double cardWidth)
    {
        if (double.IsNaN(cardWidth) || double.IsInfinity(cardWidth) || cardWidth <= 0)
            return Math.Round(HistoryCardPreferredWidth * HistoryCardImageAspectRatio);

        return Math.Clamp(
            Math.Round(cardWidth * HistoryCardImageAspectRatio),
            88d,
            132d);
    }

    private static string FormatHistoryGroupLabel(DateTime date)
    {
        if (date == DateTime.Today) return LocalizationService.Translate("Today");
        if (date == DateTime.Today.AddDays(-1)) return LocalizationService.Translate("Yesterday");
        return date.ToString("MMMM d, yyyy");
    }

    private static void ShowHistoryFileMissingError(string? filePath = null)
    {
        var fileName = string.IsNullOrWhiteSpace(filePath) ? "" : Path.GetFileName(filePath);
        var detail = string.IsNullOrWhiteSpace(fileName)
            ? LocalizationService.Translate("The selected file is no longer on the original location.")
            : $"{LocalizationService.Translate("The selected file is no longer on the original location.")}:\n{fileName}";
        ToastWindow.ShowError(LocalizationService.Translate("File missing"), detail, filePath);
    }

    private static long TryGetFileLength(string filePath)
    {
        try { return new FileInfo(filePath).Length; }
        catch { return 0; }
    }

    private static long GetHistoryItemFileSize(HistoryItemVM item) =>
        item.Entry.FileSizeBytes > 0 ? item.Entry.FileSizeBytes : TryGetFileLength(item.Entry.FilePath);

    /// <summary>
    /// Gallery cards are focusable but not tab stops: a gallery can hold hundreds
    /// of them, so Tab must not walk every card. Arrow keys move focus instead.
    /// </summary>
    private void AddGalleryCardKeyboardNavigation(Border card)
    {
        KeyboardNavigation.SetIsTabStop(card, false);
        card.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down))
                return;

            e.Handled = true;
            MoveGalleryCardFocus(card, e.Key);
        };
    }

    /// <summary>
    /// Single keyboard entry point for the card grid: the scroll panel is the tab
    /// stop, and an arrow key moves focus to the first card. Cards themselves are
    /// not tab stops (see <see cref="AddGalleryCardKeyboardNavigation"/>).
    /// </summary>
    private void AttachGalleryKeyboardEntry()
    {
        foreach (var viewer in new[] { ImagesPanel, GifsPanel, TextPanel, ColorsPanel, CodesPanel })
        {
            viewer.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down))
                    return;

                var first = FindGalleryCards(viewer).FirstOrDefault();
                if (first is null)
                    return;

                first.Focus();
                first.BringIntoView();
                e.Handled = true;
            };
        }
    }

    private static List<Border> FindGalleryCards(DependencyObject root)
    {
        var cards = new List<Border>();
        WalkVisualBorders(root, border =>
        {
            if (border.Focusable && border.IsVisible && !KeyboardNavigation.GetIsTabStop(border))
                cards.Add(border);
        });
        return cards;
    }

    private void MoveGalleryCardFocus(Border card, Key key)
    {
        var viewer = CurrentGalleryScrollViewer();
        if (viewer is null)
            return;

        var cards = FindGalleryCards(viewer);
        var index = cards.IndexOf(card);
        if (index < 0)
            return;

        var rowSize = GetGalleryRowSize(card);
        var step = key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -rowSize,
            Key.Down => rowSize,
            _ => 0
        };

        var next = index + step;
        if (next < 0 || next >= cards.Count)
            return;

        cards[next].Focus();
        cards[next].BringIntoView();
    }

    private static int GetGalleryRowSize(Border card)
    {
        if (card.Parent is not WrapPanel wrap)
            return 1;

        var rowTop = card.TranslatePoint(new WpfPoint(0, 0), wrap).Y;
        var count = wrap.Children
            .OfType<Border>()
            .Count(child => Math.Abs(child.TranslatePoint(new WpfPoint(0, 0), wrap).Y - rowTop) < 1);
        return Math.Max(1, count);
    }

    private static readonly object CopiedBadgeTag = new();

    /// <summary>
    /// Brief inline confirmation on the card that was just copied, so the feedback
    /// appears where the action happened instead of only in a corner toast.
    /// </summary>
    private static void ShowCopiedBadge(Border? card)
    {
        if (card?.Child is not Grid root)
            return;

        foreach (var previous in root.Children
                     .OfType<Border>()
                     .Where(border => ReferenceEquals(border.Tag, CopiedBadgeTag))
                     .ToList())
        {
            root.Children.Remove(previous);
        }

        var badge = new Border
        {
            Background = new SolidColorBrush(Theme.WithAlpha(Theme.BgPrimary, 235)),
            BorderBrush = new SolidColorBrush(Theme.BorderSubtle),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 3, 10, 3),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 10),
            IsHitTestVisible = false,
            Opacity = 0,
            Tag = CopiedBadgeTag,
            Child = new TextBlock
            {
                Text = LocalizationService.Translate("Copied"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily(UiChrome.PreferredFamilyName),
                Foreground = Theme.Brush(Theme.TextPrimary),
            }
        };
        Grid.SetRow(badge, 0);
        System.Windows.Controls.Panel.SetZIndex(badge, 40);
        root.Children.Add(badge);

        if (Motion.Disabled)
        {
            badge.Opacity = 1;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                root.Children.Remove(badge);
            };
            timer.Start();
            return;
        }

        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(1120),
            FillBehavior = FillBehavior.Stop
        };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900))));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1120))));
        animation.Completed += (_, _) => root.Children.Remove(badge);
        badge.BeginAnimation(UIElement.OpacityProperty, animation);
    }
}
