# Bundled FFmpeg

The installer and the portable zip include `ffmpeg.exe` and `ffprobe.exe`. They are not committed to this repository. `scripts/Get-BundledFfmpeg.ps1` downloads a pinned archive during the release build, checks its SHA256, and copies four files next to `CyberSnap.exe`:

| File | Role |
|---|---|
| `ffmpeg.exe` | The encoder CyberSnap runs |
| `ffprobe.exe` | Duration probing and preview frames for the trimmer |
| `FFmpeg-LICENSE.txt` | Upstream license text from that archive |
| `FFmpeg-NOTICE.txt` | Version, source link, checksum, and what CyberSnap uses |

## Which build, and why

Pin: **FFmpeg 9.0.2 essentials**, Windows x64, from [GyanD/codexffmpeg 9.0.2](https://github.com/GyanD/codexffmpeg/releases/tag/9.0.2).

Upstream source: [FFmpeg commit 946fcce07b](https://github.com/FFmpeg/FFmpeg/commit/946fcce07b).

Archive SHA256: `60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba`

This build is GPLv3 because it includes [x264](https://www.videolan.org/developers/x264.html). CyberSnap's MP4 recorder calls `libx264` and AAC. GIF encoding calls `palettegen` and `paletteuse`. The trimmer and the audio waveform use the same encoder. The essentials archive also contains `ffplay.exe`; it is not shipped. `ffprobe.exe` from the same archive is included.

A smaller private build would drop codecs CyberSnap never calls. That binary would be ours to rebuild for every FFmpeg security fix. The essentials archive is a published, checksummed build of a known source commit; its two shipped executables account for about 78 MB of the compressed portable package.

## How CyberSnap finds it

`VideoRecorder.FindFfmpeg` checks these locations, in order:

1. The folder that contains `CyberSnap.exe`
2. `%AppData%\CyberSnap\ffmpeg.exe`
3. `ffmpeg.exe` in a folder on the process `PATH`
4. `ffmpeg.exe` in a folder on the persisted user or machine `PATH` (registry), then in `%LocalAppData%\Microsoft\WinGet\Links`

CyberSnap scans these directories directly rather than launching `where.exe`, so it also works when a launcher starts the app with a stripped process `PATH`. Found paths are cached while the file exists; misses are retried on the next call, so installing or placing `ffmpeg.exe` does not require restarting the app.

`ffprobe.exe` is looked up beside `ffmpeg.exe` first, then on the same `PATH` locations.

MP4 recording checks for `ffmpeg.exe` before starting the capture and shows a localized alert if it is missing, keeping the selection open for another try. GIF recording falls back to the built-in encoder when `ffmpeg.exe` is absent.

A developer build from `dotnet build` does not contain `ffmpeg.exe`. Recording then uses whatever FFmpeg is on `PATH`. To put the pinned binary next to a local publish:

```powershell
dotnet publish src/CyberSnap/CyberSnap.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./publish-win64
./scripts/Get-BundledFfmpeg.ps1 -Destination ./publish-win64
```

Replacing the shipped `ffmpeg.exe` and `ffprobe.exe` with another build is supported. The replacement has to provide `libx264`, AAC, the GIF muxer, and the `palettegen` and `paletteuse` filters.
