using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CyberSnap.Capture;
using CyberSnap.Helpers;
using CyberSnap.Services;

namespace CyberSnap.UI;

public partial class VideoTrimmerWindow
{
    private TrimmerExportJob? _currentExport;

    private TrimmerExportJob CaptureExportJob(string output, double start, double end) =>
        new(_active, _mediaFilePath, output, start, end, _hasAudioTrack,
            VolumeControl.Volume, VolumeControl.IsExportMuted, _preciseCut, _settingsService.Settings.InterfaceLanguage);

    private void BeginExport()
    {
        _isExporting = true;
        _exportCts = new CancellationTokenSource();
        PausePlayback();
        TrimmerTabStrip.IsEnabled = false;
        SetDocumentControlsEnabled(false);
        ShowExportProgress();
    }

    private void EndExport()
    {
        _currentExport = null;
        _exportCts?.Dispose();
        _exportCts = null;
        _isExporting = false;
        TrimmerTabStrip.IsEnabled = true;
        SetDocumentControlsEnabled(_previewReady);
        if (_previewReady) HideProgressOverlay();
        RefreshTabs();
        if (_closeAfterExport) Close();
    }

    private async void TrimBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isExporting || !_previewReady) return;
        CommitPendingTimeInputs();
        if (!IsSegmentValid()) return;
        string lang = _settingsService.Settings.InterfaceLanguage;
        _documentPromptOpen = true;
        bool confirmed;
        try { confirmed = ThemedConfirmDialog.Confirm(this, LocalizationService.Translate(lang, "Confirm Overwrite"),
            string.Format(LocalizationService.Translate(lang, "Are you sure you want to overwrite the original file '{0}'?\nThis action cannot be undone."), Path.GetFileName(_mediaFilePath)),
            LocalizationService.Translate(lang, "Yes"), LocalizationService.Translate(lang, "No"), danger: false); }
        finally { _documentPromptOpen = false; }
        if (!confirmed) return;
        await ExportToFileAsync(_mediaFilePath);
    }

    private async void SaveAsNewBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isExporting || !_previewReady) return;
        CommitPendingTimeInputs();
        if (!IsSegmentValid()) return;
        string ext = Path.GetExtension(_mediaFilePath);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            InitialDirectory = Path.GetDirectoryName(_mediaFilePath),
            FileName = Path.GetFileNameWithoutExtension(_mediaFilePath) + "_edited" + ext,
            DefaultExt = ext,
            Filter = $"{(_isGif ? "GIF" : "MP4")} (*{ext})|*{ext}"
        };
        _documentPromptOpen = true;
        bool? accepted;
        try { accepted = dialog.ShowDialog(this); }
        finally { _documentPromptOpen = false; }
        if (accepted != true) return;
        if (string.Equals(Path.GetFullPath(dialog.FileName), _mediaFilePath, StringComparison.OrdinalIgnoreCase))
        { TrimBtn_Click(sender, e); return; }
        await ExportToFileAsync(dialog.FileName);
    }

    // The lock covers encoding, cancellation, file replacement and reload, including
    // every await after FFmpeg exits. A newly arriving file can only enqueue a tab.
    private async Task<bool> ExportToFileAsync(string destination)
    {
        if (_isExporting || !_previewReady) return false;
        // A context-menu command can leave a time editor focused. Validate the
        // committed range so the job always matches the user's latest marks.
        CommitPendingTimeInputs();
        if (!IsSegmentValid()) return false;
        destination = Path.GetFullPath(destination);
        var source = _active;
        bool Conflicts() => _sessions.Any(s => !ReferenceEquals(s, source)
            && string.Equals(s.FilePath, destination, StringComparison.OrdinalIgnoreCase));
        if (Conflicts())
        {
            ShowBanner(LocalizationService.Translate("This file is open in another tab. Choose a different destination."));
            return false;
        }
        CaptureSession();
        string staging = Path.Combine(Path.GetDirectoryName(destination)!, $"cybersnap-trim-{Guid.NewGuid():N}{Path.GetExtension(destination)}");
        var job = CaptureExportJob(staging, _startTimeSeconds, _endTimeSeconds);
        bool overwrite = string.Equals(destination, job.SourcePath, StringComparison.OrdinalIgnoreCase);
        BeginExport();
        var ct = _exportCts!.Token;
        try
        {
            if (!await RunFfmpegTrimAsync(job, ct)) return false;
            await WaitForDocumentPromptAsync(ct);
            ct.ThrowIfCancellationRequested();
            if (Conflicts())
            {
                ShowBanner(LocalizationService.Translate("This file is open in another tab. Choose a different destination."));
                return false;
            }
            TeardownPreviewForReload();
            await Task.Delay(200, ct);
            await WaitForDocumentPromptAsync(ct);
            ct.ThrowIfCancellationRequested();
            if (Conflicts())
            {
                ShowBanner(LocalizationService.Translate("This file is open in another tab. Choose a different destination."));
                return false;
            }
            if (overwrite) File.Replace(job.OutputPath, job.SourcePath, null);
            else File.Move(job.OutputPath, destination, overwrite: true);
            LoadMediaFile(destination);
            if (Application.Current is App app) app.RefreshHistoryWindowIfOpen();
            bool gif = job.SourcePath.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
            string titleKey = overwrite ? (gif ? "GIF trimmed" : "Video trimmed") : (gif ? "GIF saved" : "Video saved");
            string bodyKey = overwrite ? "Original file overwritten successfully." : "Saved as a new file and opened in this tab.";
            ToastWindow.Show(LocalizationService.Translate(job.Language, titleKey),
                LocalizationService.Translate(job.Language, bodyKey), destination);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("trimmer.export", ex);
            ThemedConfirmDialog.Alert(this, LocalizationService.Translate(job.Language, "Error"), ex.Message, error: true);
            return false;
        }
        finally
        {
            TryDeleteFile(staging);
            try
            {
                if (!_closeAfterExport && _gifSequence is null && _mp4Sequence is null) LoadActiveSession();
            }
            finally { EndExport(); }
        }
    }

    private async void MenuExportAudio_Click(object sender, RoutedEventArgs e) => await ExportAudioWithDialogAsync();

    private async Task ExportAudioWithDialogAsync()
    {
        if (_isExporting || !_previewReady) return;
        CommitPendingTimeInputs();
        if (!IsSegmentValid()) return;
        string lang = _settingsService.Settings.InterfaceLanguage;
        if (_isGif || !_hasAudioTrack)
        {
            ShowBanner(LocalizationService.Translate(lang,
                _isGif ? "GIF files do not contain audio" : "No audio track in this file"));
            return;
        }
        string stem = Path.GetFileNameWithoutExtension(_mediaFilePath);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = LocalizationService.Translate(lang, "Export audio"),
            InitialDirectory = Path.GetDirectoryName(_mediaFilePath),
            FileName = stem + "_audio",
            DefaultExt = ".wav",
            Filter = "WAV (*.wav)|*.wav|MP3 (*.mp3)|*.mp3"
        };
        _documentPromptOpen = true;
        bool? accepted;
        try { accepted = dialog.ShowDialog(this); }
        finally { _documentPromptOpen = false; }
        if (accepted != true) return;
        string destination = NormalizeAudioDestination(dialog.FileName, dialog.FilterIndex);
        await ExportAudioAsync(destination);
    }

    internal static string NormalizeAudioDestination(string fileName, int filterIndex)
    {
        string extension = Path.GetExtension(fileName);
        if (string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase))
            return fileName;
        return fileName + (filterIndex == 2 ? ".mp3" : ".wav");
    }

    internal static IReadOnlyList<string> BuildAudioExportArguments(string input, string output, double start, double end, bool mp3)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        var args = new List<string>
        {
            "-y", "-ss", start.ToString("0.000", invariant), "-to", end.ToString("0.000", invariant),
            "-i", input, "-vn", "-map", "0:a:0"
        };
        if (mp3)
        {
            args.Add("-c:a");
            args.Add("libmp3lame");
            args.Add("-q:a");
            args.Add("2");
        }
        else
        {
            args.Add("-c:a");
            args.Add("pcm_s16le");
        }
        args.Add(output);
        return args;
    }

    private async Task<bool> ExportAudioAsync(string destination)
    {
        if (_isExporting || !_previewReady) return false;
        CommitPendingTimeInputs();
        if (!IsSegmentValid()) return false;
        string lang = _settingsService.Settings.InterfaceLanguage;
        if (_isGif || !_hasAudioTrack)
        {
            ShowBanner(LocalizationService.Translate(lang,
                _isGif ? "GIF files do not contain audio" : "No audio track in this file"));
            return false;
        }
        destination = Path.GetFullPath(destination);
        string givenExtension = Path.GetExtension(destination);
        bool mp3 = string.Equals(givenExtension, ".mp3", StringComparison.OrdinalIgnoreCase);
        bool wav = string.Equals(givenExtension, ".wav", StringComparison.OrdinalIgnoreCase);
        // An existing file extension that is not an audio format is never an audio
        // destination, so a video passed by mistake cannot be overwritten.
        if (givenExtension.Length > 0 && !mp3 && !wav) return false;
        if (_sessions.Any(s => string.Equals(s.FilePath, destination, StringComparison.OrdinalIgnoreCase)))
        {
            ShowBanner(LocalizationService.Translate(lang, "Choose a destination other than the open file."));
            return false;
        }
        string extension = mp3 ? ".mp3" : ".wav";
        if (givenExtension.Length == 0) destination += extension;
        bool DestinationIsOpenFile() => _sessions.Any(s =>
            string.Equals(s.FilePath, destination, StringComparison.OrdinalIgnoreCase));
        if (DestinationIsOpenFile())
        {
            ShowBanner(LocalizationService.Translate(lang, "Choose a destination other than the open file."));
            return false;
        }
        string? ffmpeg = VideoRecorder.FindFfmpeg();
        if (ffmpeg == null)
        {
            ThemedConfirmDialog.Alert(this, LocalizationService.Translate(lang, "Error"),
                LocalizationService.Translate(lang, "FFmpeg binary not found."), error: true);
            return false;
        }
        if (!File.Exists(_mediaFilePath))
        {
            ThemedConfirmDialog.Alert(this, LocalizationService.Translate(lang, "Error"),
                LocalizationService.Translate(lang, "The source file no longer exists."), error: true);
            return false;
        }
        CaptureSession();
        string source = _mediaFilePath;
        double start = _startTimeSeconds, end = _endTimeSeconds;
        string staging = Path.Combine(Path.GetDirectoryName(destination)!,
            $"cybersnap-audio-{Guid.NewGuid():N}{extension}");
        IReadOnlyList<string> args = BuildAudioExportArguments(source, staging, start, end, mp3);
        double expectedSeconds = Math.Max(end - start, 0.05);
        BeginExport();
        var ct = _exportCts!.Token;
        var progress = new Progress<double>(f => { if (_isExporting) UpdateExportProgress(f); });
        try
        {
            if (!await RunFfmpegPassAsync(ffmpeg, args, expectedSeconds, progress, lang, ct, "Audio export failed"))
                return false;
            await WaitForDocumentPromptAsync(ct);
            ct.ThrowIfCancellationRequested();
            if (DestinationIsOpenFile())
            {
                ShowBanner(LocalizationService.Translate(lang, "Choose a destination other than the open file."));
                return false;
            }
            File.Move(staging, destination, overwrite: true);
            ToastWindow.Show(LocalizationService.Translate(lang, "Audio exported"),
                LocalizationService.Translate(lang, "Audio track saved successfully."), destination);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("trimmer.export-audio", ex);
            ThemedConfirmDialog.Alert(this, LocalizationService.Translate(lang, "Error"), ex.Message, error: true);
            return false;
        }
        finally
        {
            TryDeleteFile(staging);
            EndExport();
        }
    }

    private async Task WaitForDocumentPromptAsync(CancellationToken ct)
    {
        // Modal WPF dialogs run a nested Dispatcher loop. Encoding may finish
        // there, but a pending close decision must settle before committing files.
        while (_documentPromptOpen) await Task.Delay(25, ct);
    }
}

internal sealed record TrimmerExportJob(TrimmerSession Session, string SourcePath, string OutputPath,
    double Start, double End, bool HasAudio, double Volume, bool Muted, bool Precise, string Language);
