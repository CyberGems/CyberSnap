using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
using Cursors = System.Windows.Input.Cursors;
using Brushes = System.Windows.Media.Brushes;
using Image = System.Windows.Controls.Image;
using CyberSnap.Models;
using CyberSnap.Helpers;
using CyberSnap.Services;
using CyberSnap.Services.Upload;
using CyberSnap.UI.Share;

namespace CyberSnap.UI;

public partial class HistoryWindow
{
    private sealed record MediaCardShell(Border Card, Grid ImageContainer, StackPanel InfoPanel, System.Windows.Controls.Image Image, Border SelectionBadge, Grid Root);

    private static bool IsDraggableFile(string? path) =>
        !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    private static bool HasHistoryFilePath(string? path) =>
        !string.IsNullOrWhiteSpace(path);

    private static void DetachElementFromParent(FrameworkElement element)
    {
        switch (element.Parent)
        {
            case System.Windows.Controls.Panel panel:
                panel.Children.Remove(element);
                break;
            case Decorator decorator when ReferenceEquals(decorator.Child, element):
                decorator.Child = null;
                break;
            case ContentControl contentControl when ReferenceEquals(contentControl.Content, element):
                contentControl.Content = null;
                break;
        }
    }

    private MediaCardShell BuildMediaCardShell(HistoryItemVM vm, Func<bool> copyAction)
    {
        bool suppressOpenAction = false;
        // Translated here because the accessible name is composed at runtime and
        // never passes through ApplyTo's element walk.
        var kindLabel = LocalizationService.Translate(GetHistoryKindLabel(vm.Entry.Kind));
        var badgeColor = KindAccent(vm.Entry.Kind);
        var normalBorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(90, badgeColor.R, badgeColor.G, badgeColor.B));
        var hoverBorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(230, badgeColor.R, badgeColor.G, badgeColor.B));
        normalBorderBrush.Freeze();
        hoverBorderBrush.Freeze();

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
        var img = new System.Windows.Controls.Image
        {
            // Screenshots keep their whole frame; video and GIF previews fill the tile.
            Stretch = vm.Entry.Kind is HistoryKind.Video or HistoryKind.Gif
                ? Stretch.UniformToFill
                : Stretch.Uniform,
            Opacity = 1
        };
        vm.ThumbnailImage = img;
        img.Source = vm.ThumbnailSource ?? GetHistoryPlaceholder(vm.Entry.Kind);
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        img.Loaded += (_, _) => RefreshCardThumbnail(vm);

        var selectionBadge = CreateSelectionBadge(vm.IsSelected);

        var root = new Grid();
        var imageRow = new RowDefinition { Height = new GridLength(GetHistoryCardImageHeight(HistoryCardPreferredWidth)) };
        root.RowDefinitions.Add(imageRow);
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var imgContainer = new Grid { Background = Brushes.Transparent };
        imgContainer.Children.Add(img);
        imgContainer.Children.Add(selectionBadge);
        Grid.SetRow(imgContainer, 0);
        root.Children.Add(imgContainer);

        var info = new StackPanel { Margin = new Thickness(12, 8, 12, 12) };
        var infoBorder = new Border
        {
            BorderBrush = Theme.Brush(Theme.BorderSubtle),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Background = vm.Entry.Kind == HistoryKind.Image ? Theme.Brush(Theme.BgCard) : Theme.Brush(Theme.BgSecondary),
            Child = info
        };
        infoBorder.PreviewMouseLeftButtonDown += (_, e) => { e.Handled = true; };
        infoBorder.PreviewMouseLeftButtonUp += (_, e) => { e.Handled = true; };
        Grid.SetRow(infoBorder, 1);
        root.Children.Add(infoBorder);

        var card = new Border
        {
            Width = HistoryCardPreferredWidth,
            MinWidth = HistoryCardMinWidth,
            MaxWidth = HistoryCardMaxWidth,
            Margin = new Thickness(HistoryCardMargin),
            CornerRadius = new CornerRadius(8),
            Background = Theme.Brush(Theme.BgCard),
            BorderBrush = normalBorderBrush,
            BorderThickness = new Thickness(1),
            Focusable = true,
            Child = root,
            Tag = vm,
        };
        AddGalleryCardKeyboardNavigation(card);
        void CopyWithFeedback()
        {
            if (copyAction())
                ShowCopiedBadge(card);
        }
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // Selection is committed on click-up via ActivateCard through the central
            // store; no pre-tracking here (avoids double bookkeeping in the All tab).
            if (!_selectMode)
                return;
            e.Handled = false;
        };
        // The accessible name composes a translated kind label with a suffix, so
        // each language can order the phrase its own way instead of appending to
        // a fixed English template.
        AutomationProperties.SetName(card, string.Format(
            LocalizationService.Translate("{0} gallery item"), kindLabel));
        AutomationProperties.SetHelpText(card, LocalizationService.Translate(
            "Press Enter or Space to open this gallery item. Press Ctrl+C to copy it. In select mode, press Enter or Space to select it."));

        imgContainer.Cursor = Cursors.Hand;

        // Dynamic tooltip for cards based on the configured click action.
        if (vm.Entry.Kind is HistoryKind.Image or HistoryKind.Sticker)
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

        // Context menu
        var actionMenu = CreateCardActionMenu();
        if (HasHistoryFilePath(vm.Entry.FilePath))
        {
            actionMenu.Items.Add(CreateCardActionMenuItem("Open in default viewer", () =>
            {
                suppressOpenAction = true;
                OpenFileWithDefaultApp(vm.Entry.FilePath);
            }, "Open the saved file in the system default viewer.", "arrow"));
        }
        if (vm.Entry.Kind == HistoryKind.Image && HasHistoryFilePath(vm.Entry.FilePath))
        {
            actionMenu.Items.Add(CreateCardActionMenuItem("Pin to screen", () =>
            {
                suppressOpenAction = true;
                if (Application.Current is CyberSnap.App app) app.PinImageFile(vm.Entry.FilePath);
            }, null, "pin"));
            actionMenu.Items.Add(CreateCardActionMenuItem("Open in editor", () =>
            {
                suppressOpenAction = true;
                try
                {
                    using var bmp = new System.Drawing.Bitmap(vm.Entry.FilePath);
                    CyberSnap.UI.Editor.EditorForm.ShowEditor(
                        new System.Drawing.Bitmap(bmp),
                        vm.Entry.FilePath,
                        CyberSnap.Helpers.ImageOpenSource.History);
                }
                catch (Exception ex)
                {
                    ToastWindow.ShowError(LocalizationService.Translate("Editor failed"), string.Format(LocalizationService.Translate("Could not open editor: {0}"), ex.Message));
                }
            }, "Open this image in the Editor.", "draw"));

            var shareToSub = new MenuItem { Header = LocalizationService.Translate("Share to…") };
            shareToSub.SetResourceReference(MenuItem.StyleProperty, "HistoryActionsMenuItem");
            PopulateShareToSubmenu(shareToSub, vm.Entry, actionMenu);
            actionMenu.Items.Add(shareToSub);

            var openWithSub = new MenuItem { Header = LocalizationService.Translate("Open with…") };
            openWithSub.SetResourceReference(MenuItem.StyleProperty, "HistoryActionsMenuItem");
            
            var wordInstalled = OfficeExportService.IsTargetInstalled(OfficeExportTarget.Word);
            var pptInstalled = OfficeExportService.IsTargetInstalled(OfficeExportTarget.PowerPoint);
            var excelInstalled = OfficeExportService.IsTargetInstalled(OfficeExportTarget.Excel);

            var wordItem = CreateCardActionMenuItem("Word", () =>
            {
                suppressOpenAction = true;
                try
                {
                    OfficeExportService.SendBitmap(null, vm.Entry.FilePath, OfficeExportTarget.Word);
                    actionMenu.IsOpen = false;
                }
                catch (Exception ex)
                {
                    ToastWindow.ShowError(LocalizationService.Translate("Send to failed"), string.Format(LocalizationService.Translate("Could not send to Word: {0}"), ex.Message));
                }
            }, "Insert into Word.", "arrow");
            wordItem.IsEnabled = wordInstalled;
            openWithSub.Items.Add(wordItem);

            var pptItem = CreateCardActionMenuItem("PowerPoint", () =>
            {
                suppressOpenAction = true;
                try
                {
                    OfficeExportService.SendBitmap(null, vm.Entry.FilePath, OfficeExportTarget.PowerPoint);
                    actionMenu.IsOpen = false;
                }
                catch (Exception ex)
                {
                    ToastWindow.ShowError(LocalizationService.Translate("Send to failed"), string.Format(LocalizationService.Translate("Could not send to PowerPoint: {0}"), ex.Message));
                }
            }, "Insert into PowerPoint.", "arrow");
            pptItem.IsEnabled = pptInstalled;
            openWithSub.Items.Add(pptItem);

            var excelItem = CreateCardActionMenuItem("Excel", () =>
            {
                suppressOpenAction = true;
                try
                {
                    OfficeExportService.SendBitmap(null, vm.Entry.FilePath, OfficeExportTarget.Excel);
                    actionMenu.IsOpen = false;
                }
                catch (Exception ex)
                {
                    ToastWindow.ShowError(LocalizationService.Translate("Send to failed"), string.Format(LocalizationService.Translate("Could not send to Excel: {0}"), ex.Message));
                }
            }, "Insert into Excel.", "arrow");
            excelItem.IsEnabled = excelInstalled;
            openWithSub.Items.Add(excelItem);

            openWithSub.Items.Add(new Separator());

            var openWithPickerItem = CreateCardActionMenuItem("Others...", () =>
            {
                suppressOpenAction = true;
                try
                {
                    OfficeExportService.ShowOpenWithDialog(vm.Entry.FilePath);
                    actionMenu.IsOpen = false;
                }
                catch (Exception ex)
                {
                    ToastWindow.ShowError(LocalizationService.Translate("Open with failed"), ex.Message);
                }
            }, "Open the screenshot with another app.", "arrow");
            openWithSub.Items.Add(openWithPickerItem);

            actionMenu.Items.Add(openWithSub);
        }
        if ((vm.Entry.Kind == HistoryKind.Video || vm.Entry.Kind == HistoryKind.Gif) && HasHistoryFilePath(vm.Entry.FilePath))
        {
            actionMenu.Items.Add(CreateCardActionMenuItem("Video & GIF Trimmer", () =>
            {
                suppressOpenAction = true;
                try
                {
                    VideoTrimmerWindow.ShowFile(vm.Entry.FilePath, _settingsService);
                }
                catch (Exception ex)
                {
                    ToastWindow.ShowError(LocalizationService.Translate("Trimmer failed"), string.Format(LocalizationService.Translate("Could not open video trimmer: {0}"), ex.Message));
                }
            }, "Open this video/GIF in the Trimmer.", "compose"));
        }
        actionMenu.Items.Add(CreateCardActionMenuItem(GetHistoryCopyMenuLabel(vm.Entry), () =>
        {
            suppressOpenAction = true;
            CopyWithFeedback();
        }, GetHistoryCopyMenuHelpText(vm.Entry, kindLabel), "copy"));

        if (vm.Entry.Kind == HistoryKind.Image && HasHistoryFilePath(vm.Entry.FilePath))
        {
            actionMenu.Items.Add(CreateCardActionMenuItem("Extract text", async () =>
            {
                suppressOpenAction = true;
                if (!File.Exists(vm.Entry.FilePath))
                {
                    ShowHistoryFileMissingError(vm.Entry.FilePath);
                    return;
                }
                try
                {
                    string? text = null;
                    if (_imageSearchIndexService != null &&
                        _imageSearchIndexService.TryGetRecord(vm.Entry.FilePath, out var record) &&
                        !string.IsNullOrWhiteSpace(record.OcrText))
                    {
                        text = record.OcrText;
                    }
                    else
                    {
                        using var bmp = new System.Drawing.Bitmap(vm.Entry.FilePath);
                        var langTag = _settingsService.Settings.OcrLanguageTag;
                        text = await OcrService.RecognizeAsync(bmp, langTag);
                    }

                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        ImageSource? previewSource = null;
                        try
                        {
                            using var previewBitmap = BitmapPerf.LoadDetached(vm.Entry.FilePath);
                            previewSource = BitmapPerf.ToBitmapSource(previewBitmap);
                        }
                        catch (Exception previewEx)
                        {
                            AppDiagnostics.LogWarning("history.ocr-preview", previewEx.Message);
                        }

                        bool copied = ResultDelivery.ForOcr(_settingsService.Settings).Copy
                            && ResultDelivery.TryCopyText(text);
                        OcrResultWindow.ShowResult(
                            text,
                            _settingsService,
                            previewSource,
                            alreadyCopiedText: copied ? text : null);
                    }
                    else
                    {
                        ToastWindow.Show(LocalizationService.Translate("OCR"), LocalizationService.Translate("No text found"));
                    }
                }
                catch (Exception ex)
                {
                    ToastWindow.ShowError(LocalizationService.Translate("OCR failed"), string.Format(LocalizationService.Translate("Failed to extract text: {0}"), ex.Message));
                }
            }, "Extract text from this image using OCR.", "ocr"));
        }

        if (HasHistoryFilePath(vm.Entry.FilePath))
        {
            actionMenu.Items.Add(CreateCardActionMenuItem("Show in folder", () =>
            {
                suppressOpenAction = true;
                ShowFileInFolder(vm.Entry.FilePath);
            }, "Show this file in File Explorer.", "folder"));
        }
        // Delete section
        actionMenu.Items.Add(new Separator());

        bool hasFile = HasHistoryFilePath(vm.Entry.FilePath);

        // 1. Delete from Gallery only (keep file on disk) — not destructive
        var delGalleryItem = CreateCardActionMenuItem("Delete from Gallery", () =>
        {
            suppressOpenAction = true;
            _historyService.RemoveEntry(vm.Entry);
            LoadCurrentHistoryTab();
        }, "Remove this item from the gallery, but keep the file on disk.", "trash");

        // 2. Delete from Gallery + file
        var delBothItem = CreateCardActionMenuItem("Delete from Gallery + file", () =>
        {
            suppressOpenAction = true;
            var title = string.Format(LocalizationService.Translate("Delete {0}?"), vm.Entry.FileName);
            var body = string.Format(
                LocalizationService.Translate("This will permanently delete the file and its gallery entry.\n\n{0}"),
                vm.Entry.FilePath);
            if (!ThemedConfirmDialog.Confirm(this, title, body,
                    LocalizationService.Translate("Delete"), LocalizationService.Translate("Cancel")))
                return;
            _historyService.DeleteEntry(vm.Entry);
            LoadCurrentHistoryTab();
        }, "Permanently delete the file from disk and remove from gallery.", "trash", danger: true);
        delBothItem.IsEnabled = hasFile;

        actionMenu.Items.Add(delGalleryItem);
        actionMenu.Items.Add(delBothItem);
        actionMenu.PlacementTarget = card;
        card.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            suppressOpenAction = true;
            actionMenu.PlacementTarget = card;
            actionMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            actionMenu.HorizontalOffset = 0;
            actionMenu.VerticalOffset = 0;
            actionMenu.IsOpen = true;
        };

        var kindColor = KindAccent(vm.Entry.Kind);
        var overflowBtn = CreateCardOverflowButton(actionMenu, card, kindColor);
        Grid.SetRow(overflowBtn, 0);
        root.Children.Add(overflowBtn);
        AddCardPressAnimation(card);

        card.SizeChanged += (s, _) =>
        {
            var b = (Border)s!;
            imageRow.Height = new GridLength(GetHistoryCardImageHeight(b.ActualWidth));
        };
        root.SizeChanged += (s, _) =>
        {
            var g = (Grid)s!;
            g.Clip = new System.Windows.Media.RectangleGeometry(
                new System.Windows.Rect(0, 0, g.ActualWidth, g.ActualHeight), 7.0, 7.0);
        };

        card.MouseEnter += (s, _) =>
        {
            card.BorderBrush = hoverBorderBrush;
        };
        card.MouseLeave += (s, _) =>
        {
            if (!card.IsKeyboardFocusWithin)
                card.BorderBrush = normalBorderBrush;
        };
        card.GotKeyboardFocus += (_, _) =>
        {
            card.BorderBrush = hoverBorderBrush;
        };
        card.LostKeyboardFocus += (_, _) =>
        {
            if (card.IsKeyboardFocusWithin)
                return;

            card.BorderBrush = normalBorderBrush;
        };

        void ActivateCard(RoutedEventArgs e)
        {
            if (suppressOpenAction)
            {
                suppressOpenAction = false;
                e.Handled = true;
                return;
            }

            if (!_selectMode)
            {
                switch (_settingsService.Settings.HistoryClickAction)
                {
                    case HistoryClickAction.OpenInEditor:
                        if (vm.Entry.Kind == HistoryKind.Video || vm.Entry.Kind == HistoryKind.Gif)
                        {
                            try
                            {
                                VideoTrimmerWindow.ShowFile(vm.Entry.FilePath, _settingsService);
                            }
                            catch (Exception ex)
                            {
                                ToastWindow.ShowError(LocalizationService.Translate("Trimmer failed"), string.Format(LocalizationService.Translate("Could not open video trimmer: {0}"), ex.Message));
                            }
                        }
                        else
                        {
                            try
                            {
                                using var bmp = new System.Drawing.Bitmap(vm.Entry.FilePath);
                                CyberSnap.UI.Editor.EditorForm.ShowEditor(
                                    new System.Drawing.Bitmap(bmp),
                                    vm.Entry.FilePath,
                                    CyberSnap.Helpers.ImageOpenSource.History);
                            }
                            catch (Exception ex)
                            {
                                ToastWindow.ShowError(LocalizationService.Translate("Editor failed"), string.Format(LocalizationService.Translate("Could not open editor: {0}"), ex.Message));
                            }
                        }
                        break;
                    case HistoryClickAction.CopyToClipboard:
                        CopyWithFeedback();
                        break;
                    case HistoryClickAction.OpenInDefaultViewer:
                    default:
                        OpenFileWithDefaultApp(vm.Entry.FilePath);
                        break;
                }
                e.Handled = true;
                return;
            }

            var next = !IsFileSelected(vm.Entry);
            SetFileSelected(vm.Entry, next);
            vm.IsSelected = next;
            if (HistoryCategoryCombo.SelectedIndex == 0)
            {
                if (next)
                    _selectedCardsInAllTab.Add(card);
                else
                    _selectedCardsInAllTab.Remove(card);
            }
            UpdateCardSelection(vm);
            UpdateImageSearchActionButtons();
            UpdateHistoryActionButtons();
            e.Handled = true;
        }

        imgContainer.MouseLeftButtonUp += (_, e) => ActivateCard(e);
        card.KeyDown += (_, e) =>
        {
            if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                CopyWithFeedback();
                return;
            }

            if (!IsHistoryCardActivationKey(e))
                return;

            ActivateCard(e);
        };

        // Drag-and-drop support: drag the file out of the history card (image area only)
        System.Windows.Point? dragStart = null;
        imgContainer.PreviewMouseLeftButtonDown += (_, e) =>
        {
            dragStart = e.GetPosition(imgContainer);
        };
        imgContainer.PreviewMouseMove += (_, e) =>
        {
            if (dragStart is null || e.LeftButton != MouseButtonState.Pressed)
                return;

            var pos = e.GetPosition(imgContainer);
            var diff = pos - dragStart.Value;
            if (Math.Abs(diff.X) < 5 && Math.Abs(diff.Y) < 5)
                return;

            var filePath = vm.Entry.FilePath;
            if (!IsDraggableFile(filePath))
                return;

            dragStart = null;
            suppressOpenAction = true;
            var data = new System.Windows.DataObject();
            data.SetFileDropList(new System.Collections.Specialized.StringCollection { filePath });
            System.Windows.DragDrop.DoDragDrop(imgContainer, data, System.Windows.DragDropEffects.Copy | System.Windows.DragDropEffects.Move);
        };
        imgContainer.PreviewMouseLeftButtonUp += (_, _) => { dragStart = null; };

        vm.Card = card;
        vm.SelectionBadge = selectionBadge;
        vm.ImageContainer = imgContainer;
        UpdateCardSelection(vm);

        return new MediaCardShell(card, imgContainer, info, img, selectionBadge, root);
    }

    private static System.Windows.Media.Color KindAccent(HistoryKind kind) => kind switch
    {
        HistoryKind.Video => Theme.GalleryVideoAccent,
        HistoryKind.Gif => Theme.GalleryGifAccent,
        _ => Theme.GalleryImageAccent,
    };

    private static string GetHistoryKindLabel(HistoryKind kind) => kind switch
    {
        HistoryKind.Gif => "GIF",
        HistoryKind.Video => "video",
        HistoryKind.Sticker => "sticker",
        _ => "screenshot"
    };

    private static string GetHistoryCopyMenuLabel(HistoryEntry entry)
    {
        string key = entry.Kind switch
        {
            HistoryKind.Gif => "Copy GIF",
            HistoryKind.Video => "Copy video",
            HistoryKind.Image or HistoryKind.Sticker => "Copy image",
            _ => "Copy"
        };
        // The context menu is built after the localization pass runs, so these
        // labels are translated at creation time rather than by ApplyTo.
        return LocalizationService.Translate(key);
    }

    private static string GetHistoryCopyMenuHelpText(HistoryEntry entry, string kindLabel)
    {
        return string.Format(LocalizationService.Translate("Copy this {0} gallery item."), kindLabel);
    }

    private async Task ShareHistoryImageAsync(HistoryEntry entry, UploadProviderKind? provider = null)
    {
        if (entry.Kind != HistoryKind.Image || !HasHistoryFilePath(entry.FilePath))
        {
            ToastWindow.ShowError(
                LocalizationService.Translate("Upload failed"),
                LocalizationService.Translate("Upload failed"));
            return;
        }

        var settings = SettingsService.LoadStatic() ?? new AppSettings();
        var resolved = provider ?? ImageUploadService.GetDefaultProvider(settings);

        if (!ImageShareFlow.ConfirmThirdPartyUploadIfNeeded(this, IntPtr.Zero, resolved, settings))
            return;

        try
        {
            var result = await ImageShareFlow.ShareFileAsync(entry.FilePath, resolved).ConfigureAwait(true);
            ImageShareFlow.PresentResult(result, settings);

            // Best-effort metadata: keep last share URL on the entry for future Gallery filters.
            if (result.Success)
            {
                entry.UploadUrl = result.PublicUrl ?? result.ClipboardText;
                entry.UploadProvider = result.Provider.ToString();
                entry.UploadedAtTicks = DateTime.UtcNow.Ticks;
                entry.UploadError = null;
                try { _historyService.SaveEntry(entry); }
                catch (Exception ex) { AppDiagnostics.LogWarning("history.upload-meta", ex.Message, ex); }
            }
            else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                entry.UploadError = result.ErrorMessage;
                try { _historyService.SaveEntry(entry); }
                catch { /* ignore */ }
            }
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("history.share", ex);
            ToastWindow.ShowError(
                LocalizationService.Translate("Upload failed"),
                ex.Message);
        }
    }

    private ContextMenu CreateCardActionMenu()
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(ContextMenu.StyleProperty, "HistoryActionsMenuStyle");
        return menu;
    }

    private MenuItem CreateCardActionMenuItem(string label, Action action, string? helpText = null,
        string? iconId = null, bool danger = false)
    {
        var translatedLabel = LocalizationService.Translate(label);
        var translatedHelpText = helpText != null ? LocalizationService.Translate(helpText) : "";
        var item = new MenuItem
        {
            Header = translatedLabel,
        };
        if (iconId != null)
        {
            var dangerColor = Theme.Danger;
            var iconColor = danger
                ? System.Drawing.Color.FromArgb(210, dangerColor.R, dangerColor.G, dangerColor.B)
                : System.Drawing.Color.FromArgb(210, Theme.TextSecondary.R, Theme.TextSecondary.G, Theme.TextSecondary.B);
            item.Icon = new System.Windows.Controls.Image
            {
                Source = Helpers.FluentIcons.CreateWpfImageSource(iconId, iconColor),
                Width = 16,
                Height = 16
            };
        }
        if (danger)
        {
            item.Foreground = new SolidColorBrush(Theme.Danger);
        }
        item.SetResourceReference(MenuItem.StyleProperty, "HistoryActionsMenuItem");
        AutomationProperties.SetName(item, translatedLabel);
        AutomationProperties.SetHelpText(item, translatedHelpText);
        item.Click += (_, e) =>
        {
            e.Handled = true;
            action();
        };
        return item;
    }

    /// <summary>
    /// Shared card "more" (⋯) overflow button: ghost idle state (bare dots with a twin
    /// offset shadow so they read on any content without a backing pill), category-tinted
    /// pill fading in when the card or the button is hovered (or the menu is open), and menu
    /// toggle with the same contract as the title-bar burgers (a second click closes
    /// instead of reopening). Replaces the old hover-only chevron in both card factories.
    /// </summary>
    private static Border CreateCardOverflowButton(ContextMenu menu, Border card, System.Windows.Media.Color? accent = null)
    {
        // Twin icon: near-black copy offset 1px behind the light dots = cheap drop shadow
        // with no DropShadowEffect cost (effects would hurt scroll performance over many cards).
        var iconGrid = new Grid
        {
            Width = 14,
            Height = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        iconGrid.Children.Add(new Image
        {
            Source = Helpers.FluentIcons.CreateWpfImageSource(
                "more", System.Drawing.Color.FromArgb(200, 8, 8, 10)),
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0.8, 0.8, 0, 0),
            IsHitTestVisible = false,
        });
        iconGrid.Children.Add(new Image
        {
            Source = Helpers.FluentIcons.CreateWpfImageSource(
                "more", System.Drawing.Color.FromArgb(230, 238, 241, 245)),
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 0.8, 0.8),
            IsHitTestVisible = false,
        });

        var pillBg = new Border
        {
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(accent.HasValue
                ? System.Windows.Media.Color.FromArgb(190, accent.Value.R, accent.Value.G, accent.Value.B)
                : System.Windows.Media.Color.FromArgb(175, 12, 12, 14)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(90, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Opacity = 0,
            IsHitTestVisible = false,
        };

        var content = new Grid { IsHitTestVisible = false };
        content.Children.Add(pillBg);
        content.Children.Add(iconGrid);

        var button = new Border
        {
            Width = 26,
            Height = 24,
            CornerRadius = new CornerRadius(6),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 6, 6, 0),
            Cursor = Cursors.Hand,
            Opacity = 0.7,
            Child = content,
            ToolTip = new System.Windows.Controls.ToolTip { Content = LocalizationService.Translate("Actions") },
        };
        System.Windows.Controls.Panel.SetZIndex(button, 999);

        bool hovered = false;
        bool cardHovered = false;
        void Refresh()
        {
            var active = hovered || cardHovered || menu.IsOpen;
            pillBg.BeginAnimation(
                UIElement.OpacityProperty,
                Motion.FromTo(pillBg.Opacity, active ? 1d : 0d, 140, Motion.SmoothOut));
            button.BeginAnimation(
                UIElement.OpacityProperty,
                Motion.FromTo(button.Opacity, active ? 1d : 0.7d, 140, Motion.SmoothOut));
        }

        bool menuOpen = false;

        button.PreviewMouseLeftButtonDown += (_, e) => { e.Handled = true; };
        button.PreviewMouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            // Deterministic toggle driven by an explicit open flag (not the desync-prone
            // IsOpen read): always closes first so ghosts can never stack, then opens
            // only when it was not open. No timing involved.
            bool wasOpen = menuOpen;
            menu.IsOpen = false;
            menuOpen = false;
            if (!wasOpen)
            {
                menu.PlacementTarget = button;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.HorizontalOffset = 0;
                menu.VerticalOffset = 2;
                menu.IsOpen = true;
                // Opened confirms with menuOpen = true; if opening silently fails the
                // flag stays false and the next press simply retries.
            }
            Refresh();
        };
        button.MouseEnter += (_, _) => { hovered = true; Refresh(); };
        button.MouseLeave += (_, _) => { hovered = false; Refresh(); };
        card.MouseEnter += (_, _) => { cardHovered = true; Refresh(); };
        card.MouseLeave += (_, _) => { cardHovered = false; Refresh(); };

        menu.Opened += (_, _) =>
        {
            menuOpen = true;
            if (button.ToolTip is System.Windows.Controls.ToolTip tt)
                tt.IsOpen = false;
            ToolTipService.SetIsEnabled(button, false);
            Refresh();
        };
        button.ToolTipOpening += (_, e) =>
        {
            if (menu.IsOpen)
                e.Handled = true;
        };
        menu.Closed += (_, _) =>
        {
            menuOpen = false;
            ToolTipService.SetIsEnabled(button, true);
            Refresh();
        };

        return button;
    }

    /// <summary>
    /// Subtle press feedback for cards: quick shrink on mouse-down, smooth release.
    /// RenderTransform only (no layout shift), safe for virtualized/recycled cards.
    /// </summary>
    private static void AddCardPressAnimation(Border card)
    {
        var scale = new ScaleTransform(1, 1);
        card.RenderTransform = scale;
        card.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left)
                return;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                Motion.FromTo(scale.ScaleX, 0.97d, 110, Motion.SmoothOut));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                Motion.FromTo(scale.ScaleY, 0.97d, 110, Motion.SmoothOut));
        };
        card.PreviewMouseLeftButtonUp += (_, _) =>
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                Motion.FromTo(scale.ScaleX, 1d, 160, Motion.SmoothOut));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                Motion.FromTo(scale.ScaleY, 1d, 160, Motion.SmoothOut));
        };
    }

    private Border CreateSelectionBadge(bool isSelected)
    {
        var checkPath = new System.Windows.Shapes.Path
        {
            Data = System.Windows.Media.Geometry.Parse("M6,14 L11,19 L22,8"),
            Stroke = Brushes.White,
            StrokeThickness = 2.6,
            StrokeStartLineCap = System.Windows.Media.PenLineCap.Round,
            StrokeEndLineCap = System.Windows.Media.PenLineCap.Round,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(7),
            Visibility = isSelected ? Visibility.Visible : Visibility.Hidden
        };

        var selectedBg = new SolidColorBrush(Theme.GallerySelectionAccent);
        var selectedBorder = new SolidColorBrush(Theme.GallerySelectionAccent);
        // Scrim + ring so the badge reads on white previews (QR) and dark shots alike.
        var ringBg = new SolidColorBrush(Theme.GalleryBadgeScrim);
        var ringBorder = new SolidColorBrush(Theme.GalleryBadgeRing);

        var badge = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Background = isSelected ? selectedBg : ringBg,
            BorderBrush = isSelected ? selectedBorder : ringBorder,
            BorderThickness = new Thickness(isSelected ? 1.5 : 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(6),
            IsHitTestVisible = false,
            Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed,
            Opacity = isSelected ? 1 : 0.45,
            Child = checkPath,
            Tag = (UIElement)checkPath
        };
        UpdateSelectionBadgeAccessibility(badge, isSelected);
        Grid.SetRowSpan(badge, 2);
        System.Windows.Controls.Panel.SetZIndex(badge, 30);
        return badge;
    }

    private static void UpdateSelectionBadgeAccessibility(FrameworkElement badge, bool isSelected)
    {
        var name = LocalizationService.Translate(isSelected ? "Selected history item" : "History item selection marker");
        var help = LocalizationService.Translate(isSelected
            ? "This history item is selected."
            : "Shows whether this history item is selected in select mode.");
        badge.ToolTip = name;
        AutomationProperties.SetName(badge, name);
        AutomationProperties.SetHelpText(badge, help);
    }

    private static bool ShowFileInFolder(string filePath)
    {
        if (!File.Exists(filePath))
        {
            ShowHistoryFileMissingError(filePath);
            return false;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{filePath}\"",
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex)
        {
            ToastWindow.ShowError(LocalizationService.Translate("Open failed"),
                LocalizationService.Translate("CyberSnap could not open the file location. Try again from Config -> Gallery, or open the folder manually.") + $"\n{ex.Message}",
                filePath);
            return false;
        }
    }

    private static bool OpenFileWithDefaultApp(string filePath)
    {
        if (!File.Exists(filePath))
        {
            ShowHistoryFileMissingError(filePath);
            return false;
        }

        try
        {
            // UseShellExecute=true may return null when the shell reuses an already-running
            // process (e.g., opening a video in a player that's already open). This is normal
            // and not an error — the file was opened successfully.
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = filePath,
                UseShellExecute = true
            })?.Dispose();

            return true;
        }
        catch (Exception ex)
        {
            ToastWindow.ShowError(
                LocalizationService.Translate("Open failed"),
                LocalizationService.Translate("CyberSnap could not open the saved file. Try again from Config -> Gallery, or open it from disk manually.") + $"\n{ex.Message}",
                filePath);
            return false;
        }
    }

    private void PopulateShareToSubmenu(MenuItem shareToSub, HistoryEntry entry, ContextMenu actionMenu)
    {
        var settings = SettingsService.LoadStatic() ?? new AppSettings();
        var defaultKind = ImageUploadService.GetDefaultProvider(settings);
        var providers = ImageUploadService.GetMenuProviders(settings);

        foreach (var (kind, available, label) in providers)
        {
            if (kind == UploadProviderKind.Custom)
            {
                shareToSub.Items.Add(new Separator());
            }

            var display = label;
            
            var item = CreateCardActionMenuItem(display, () =>
            {
                actionMenu.IsOpen = false;
                if (!available)
                {
                    if (System.Windows.Application.Current is CyberSnap.App app)
                        app.ShowSettings("uploads");
                }
                else
                {
                    Services.SettingsService.SetUploadDefaultProvider(kind);
                    _ = ShareHistoryImageAsync(entry, kind);
                }
            }, available ? "Upload and copy a shareable link." : "Configure in Settings…", null);

            if (kind == defaultKind)
            {
                item.IsChecked = true;
            }

            shareToSub.Items.Add(item);
        }

        shareToSub.Items.Add(new Separator());
        var settingsItem = CreateCardActionMenuItem("Upload settings…", () =>
        {
            actionMenu.IsOpen = false;
            if (System.Windows.Application.Current is CyberSnap.App app)
                app.ShowSettings("uploads");
        }, "Configure upload settings.", "gear");
        shareToSub.Items.Add(settingsItem);
    }
}
