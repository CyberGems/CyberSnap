<p align="center">
  English · <a href="./README.es.md">Español</a>
</p>

<p align="center">
  <a href="https://cybergems.org/apps/cybersnap/">
    <img src="https://cybergems.org/banners/cybersnap.png" alt="Capture, annotate and record your screen" />
  </a>
</p>

<p align="center">
  <a href="https://github.com/CyberGems/CyberSnap/releases/latest"><img src="https://img.shields.io/badge/dynamic/xml?url=https%3A%2F%2Fraw.githubusercontent.com%2FCyberGems%2FCyberSnap%2Fmain%2Fsrc%2FCyberSnap%2FCyberSnap.csproj&query=%2FProject%2FPropertyGroup%2FVersion&prefix=%20Download%20v&suffix=%20&style=for-the-badge&label=&labelColor=0891B2&color=0891B2" alt="Download Latest Release" /><img src="https://img.shields.io/badge/Windows_10%2F11_(64--bit)-2563EB?style=for-the-badge" alt="Windows 10/11 (64-bit)" /></a>
  &nbsp;<a href="https://github.com/CyberGems/CyberSnap/releases"><img src="https://img.shields.io/badge/All_releases-30363D?style=for-the-badge&logo=github&logoColor=white" alt="All Releases" /></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/License-GPL--3.0--only-1F2428.svg?style=flat-square&color=334155" alt="License" />&nbsp;
  <img src="https://img.shields.io/badge/Platform-Windows_10%2F11-1F2428.svg?style=flat-square&color=334155" alt="Platform" />&nbsp;
  <img src="https://img.shields.io/badge/.NET-10-1F2428.svg?style=flat-square&logo=dotnet&logoColor=white&color=334155" alt=".NET" />&nbsp;
  <a href="https://github.com/CyberGems/CyberSnap/wiki"><img src="https://img.shields.io/badge/Wiki-Documentation-1F2428?style=flat-square&logo=gitbook&logoColor=white&color=334155" alt="Wiki" /></a>&nbsp;
  <a href="https://github.com/CyberGems/CyberSnap/blob/main/CHANGELOG.md"><img src="https://img.shields.io/badge/Changelog-475569?style=flat-square" alt="Changelog" /></a>
</p>

---

<div align="center">

### Capture, edit and share screenshots, recordings, OCR, QR codes and colors in one window.

</div>

<p align="center">
  <a href="https://cybergems.org/apps/cybersnap/">
    <img src="https://cybergems.org/featured/cybersnap-en.webp" alt="CyberSnap featured desktop preview" width="840" />
  </a>
</p>

---

## 📑 Table of Contents

- [👋 Introduction](#-introduction)
- [🖼️ Screenshots](#️-screenshots)
- [📸 Why CyberSnap?](#-why-cybersnap)
- [✨ Key Features](#-key-features)
- [⬇️ Installation](#️-installation)
- [🧭 Using the App](#-using-the-app)
- [🛠️ Tech Stack & Architecture](#️-tech-stack--architecture)
- [⌨️ Keyboard Shortcuts](#️-keyboard-shortcuts)
- [⭐ Give CyberSnap a Star](#-give-cybersnap-a-star)
- [❤️ Donate](#️-donate)
- [📄 License](#-license)
- [❓ FAQ](#-faq)
- [🔗 See also](#-see-also)

<details>
<summary><strong>🔗 Related links (outside this README)</strong></summary>

- 🌐 [CyberSnap on the web](https://cybergems.org/apps/cybersnap/) — overview, download and SmartScreen guide
- 📚 [Documentation & FAQ — Wiki](https://github.com/CyberGems/CyberSnap/wiki) — troubleshooting and deep-dives
- 💾 [Releases](https://github.com/CyberGems/CyberSnap/releases) — installers, portable builds and changelog
- 🟣 [CyberGems suite](https://github.com/CyberGems) — all open-source apps

</details>

---

## 👋 Introduction

A screenshot usually takes four tools: one to grab it, one to annotate it, one to read the text inside it and one to upload it. CyberSnap does all of that in a single window. Capture an area, a window, the full screen, a long scrolling page or the same region as last time, and record MP4 or GIF when a still is not enough. Annotate on the overlay or open the full editor for shapes, text, rulers and frames. OCR pulls text out of the image and translates it, QR reads codes, Zoom magnifies the screen under the pointer so you can capture a region of the enlarged view, Pin keeps a reference on top of your work and the color picker reads any pixel. Past captures land in a local gallery you can search by the words inside them, and can go straight to FTP, SFTP, S3, ImgBB, Imgur, a webhook or CyberSnap Share. Built with **.NET 10** and **WPF**.

*Free and open source (GPL-3.0-only): no ads, no tracking, no telemetry and no analytics SDK. Just enjoy it.*


- **Privacy:** see [PRIVACY.md](PRIVACY.md). CyberSnap does not send your data anywhere by itself. The only automatic connections are listed there, and none of them carries personal data.

> 🌐 The interface supports multiple languages. See [Languages and localization](https://github.com/CyberGems/CyberSnap/wiki/Languages-and-Localization) for the current list and how to switch.

---

## 🖼️ Screenshots

<p align="center">
  <img src="./docs/screenshots/main-en.png" alt="CyberSnap capture overlay with floating annotation dock, arrows, rectangle, ruler readout and confirmation bar" />
</p>
<p align="center"><em>On-screen region selection and annotation overlay with arrows, a rectangle, ruler measurements and quick confirmation controls.</em></p>

<p align="center">
  <img src="./docs/screenshots/editor-en.png" alt="CyberSnap Annotations Editor showing left tool palette, color swatches, rulers, and vector annotations with numbered steps, highlight, arrow, and text" />
</p>
<p align="center"><em>Full Annotations Editor with vector shapes, arrows, highlights, numbered steps, text callouts, rulers, and export tools.</em></p>

See the full screenshot gallery on [cybergems.org](https://cybergems.org/apps/cybersnap#screenshots).

---

## 📸 Why CyberSnap?

Most screenshot tools either do too little or bury features behind a paywall. CyberSnap gives you **professional-grade capture, editing, and sharing**, including vector tools, high-speed OCR, screen recording, and a color picker, all in a free, open-source package with a polished, modern design.

| Need | Solution |
|---|---|
| Capture anything | Area, window, full screen, scroll capture, MP4/GIF recording |
| Edit and annotate | Full-featured editor with shapes, text, rulers, colors, frames |
| Extract text from images | Multilingual Windows OCR + integrated translation |
| Find past captures | Local SQLite index with full-text search across OCR content |
| Multi-destination export | FTP, SFTP, S3, ImgBB, Imgur, Webhook, or CyberSnap Share |
| Work efficiently | Configurable hotkeys, floating widget, auto-start, system tray |

---

## ✨ Key Features

### 📷 Capture
- **Floating Capture Widget**: Capture Area, Screen, Window, or Repeat, start recording, open tools, and jump to Gallery or Editor. **More → Widget** lets you hide each optional section. The panel adjusts to the visible sections and remembers your choices. [Widget guide](https://github.com/CyberGems/CyberSnap/wiki/Capture-Widget)
- **Widget Monitor Following**: Choose **Follow active monitor** (default), **Follow cursor** to switch displays without clicking, or a fixed monitor. The widget hides on the display showing a fullscreen app. Its **More** menu groups clipboard, result-window, cursor, and trimmer preferences by mode.
- **Independent Auto-Copy**: Choose clipboard delivery separately for screenshots, scrolling captures, OCR, QR/barcodes, MP4, GIF, and colors. Ordinary and scrolling captures also have separate preview preferences. Image presets preserve the scrolling clipboard and preview preferences. OCR, QR, and color tools keep their result window enabled when auto-copy is off.
- **Flexible Capture Modes**: Area, active window, full screen, and scroll capture (long pages stitched into one image)
- **Screen Recording**: Record to MP4 or GIF. The recording bar prepares while you select a region and appears in its final position when you release. The tabbed trimmer offers independent trim and playback state, filmstrip, waveform, and precise cuts.
- **Precision Tools**: Crosshair guides, capture magnifier, and smart window detection
- **Scroll Capture**: Automatically stitches long scrollable pages into a single image
- **Preview Background**: Toggle the checkerboard next to the preview zoom controls or open the adjacent **Solid background and margin** button to choose a color. The picker supports HEX, RGB, HSV, palettes and screen sampling, with a **Theme default** action. Custom colors are remembered separately for the light and dark palettes, including Gray, and shared across tabs and sessions. Changing the preview background alone preserves the image's transparency.
- **Capture Outline**: Add an outline from Preview with a custom color and a thickness of 1–32 output pixels. It grows outside the capture, preserving its pixels and transparency, and is included in copied and saved images. Each tab keeps its own settings; the last choice is remembered for new captures. The color picker keeps Reset and Accept visible when scrolling at higher DPI.
- **Capture Margin**: Add 1–256 output pixels around each side using the chosen solid background color. The margin sits outside the outline and is included when copying or saving. Tabs keep their own margin sizes, and the final dimensions include output scaling, outline and margin.
- **Preview Actions**: The compact More menu can copy the active capture's existing image path or send an exported copy to Paint, including its current output scale, outline and margin. Preview remembers whether it was maximized and plays the capture sound once when closing several tabs together. Narrow windows keep the capture beside the action panel, and Fit contains even very wide or tall captures.
- **Paste in File Explorer**: Copy an image from Preview or Gallery, or copy the Editor canvas with its current edits, to paste it as a file. The clipboard also carries the image for apps that paste pixels.

### ✏️ Annotation Editor
- **Rich Canvas**: Shapes, text, image paste, rulers, custom colors, and frames
- **Auto-Open**: Opens automatically after each capture (configurable)
- **Undo/Redo**: Configurable history limit (1–200 steps)
- **Resize Handles**: Scale content or extend canvas
- **Pan Mode**: With optional object lock

### 🔤 OCR & Translation
- **Multilingual OCR**: Extract text from images using the Windows OCR engine and the recognizer languages installed on your system
- **Tabbed Results**: Keep successive OCR and QR/barcode results grouped in their respective windows
- **Language Auto-Detection**: Based on Windows display language
- **Integrated Translation**: Translate OCR-extracted text with configurable source/target languages
- **Local Search**: Full-text search across all OCR content in your capture history

### 📊 Gallery & History
- **Persistent History**: Captures, OCR text, barcodes, videos, GIFs and colors with configurable retention ages (1 day to 3 months) and capture-count limits
- **Independent Window**: Open the Gallery without opening the Editor
- **Category Tabs**: All, Images, Videos/GIFs, Text, Colors and Codes with count badges, collapsible date groups and infinite scroll
- **Search**: Full-text search across OCR text and filenames with Name, OCR and Exact filters, plus Refresh index
- **Select & Batch**: Multi-select with Ctrl+click or Shift+click, Select All for the current filter, and batch copy, delete or export
- **Click Actions**: Choose what a thumbnail click does in Settings → Gallery: open in editor (trimmer for videos and GIFs), copy to clipboard (default), or open in default viewer. Right-click for context actions such as Open with Office apps or the system picker, Extract text, Share to and Show in folder.
- **Auto-Indexing**: SQLite local index with configurable search sources

### 📤 Upload & Share
- **7 Destinations**: FTP, SFTP, S3-compatible, ImgBB, Imgur, Webhook, or CyberSnap Share
- **Encrypted Credentials**: OS-protected storage (Windows DPAPI) for upload provider credentials
- **Configurable Format**: PNG or JPEG with quality control
- **Post-Upload Actions**: Open URL in browser after successful upload

### 🛠️ Tools
- **Color Picker**: Sample any color on screen with HEX/RGB/HSL detail view and per-row copy
- **Ruler**: On-screen measurement tool
- **Barcode / QR Scanner**: Scan codes standalone or on top of a capture
- **Zoom**: Freeze the monitor under the pointer at 2×, pan with the mouse, and zoom from 1.25× to 4× using the wheel or `+` / `-`. Press `C` or your capture hotkey to select a region of the magnified view, then adjust it and add annotations in the usual capture confirmation. `Enter` opens confirmation with the full view selected. Canceling either step returns to the same Zoom level and framing. Confirmed captures follow the usual saving, clipboard, editor, and Gallery preferences; Preview remains optional. `Ctrl+C` copies the view, `Ctrl+S` saves it, and `Esc` or right-click exits. Available from the capture bar, tray, widget, and a configurable global hotkey, with initial magnification, smoothing, animation, and an optional help bar under Settings → Tools → Zoom. The optional help bar shows both direct copy/save shortcuts and arrow-key zoom controls.

- **Pin to Screen**: Keep temporary image references above other windows. Start from a region (with capture confirmation and annotations), the clipboard, a file, Preview, Gallery, the widget, or the capture bar. The capture-bar button reuses the frozen image: select a region, adjust and annotate it, then confirm to pin it directly. Drag between monitors, zoom with the wheel or `+` / `-`, change opacity with `Ctrl` + wheel or the Opacity menu, and copy the original with `Ctrl+C`. Middle-click or `0` resets zoom and opacity; `Esc` closes the focused reference. Hover for copy, options and close; right-click for saving, Editor and settings. Configure scale, smoothing, topmost behavior, capture visibility, window shadow, image border, and an optional shortcut under Settings → Tools → Pin. Shadow and border are on by default; the hover outline remains visible with the border off. References are temporary and do not automatically save to Gallery.
  File imports preserve palette colors, CMYK conversion, and transparency in TIFF images with 16-bit channels. Animated GIFs are pinned as a still image of their first frame. Damaged or unsupported images show a clear error.

### 🖥️ Desktop Integration
- **System Tray**: Runs in background with custom context menu
- **Configurable Hotkeys**: area, center, fullscreen, active-window, scroll and repeat captures, screen recording, plus one global shortcut per tool (OCR, color picker, QR, ruler, Zoom, and Pin), also shown in capture-bar tooltips. Existing assignments are preserved.
- **Keyboard Shortcuts Window**: Press `Ctrl+/` from the editor or shared title-bar windows, or choose **Keyboard shortcuts** from **Help** menus across the app, to search shortcuts grouped by context; the window stays open alongside other CyberSnap windows.
- **Auto-Start**: Launch at Windows sign-in
- **Updates**: An app-branded floating notice with all release highlights in a scrollable panel, per-version skip, and manual downloads. Compact arrow buttons in the widget and tray menu reopen it. The installed edition can restart to update, and the portable edition downloads a ZIP. The notice also identifies the installed version.
- **Welcome Guide**: 3-step first-run assistant for language, appearance, main shortcut, and after-capture saving
- **Automatic Backups**: Configuration → Backup & Data protects settings and achievements on startup, daily (default), weekly, or monthly. Choose a folder, keep 1–50 verified copies (3 by default), and create, restore, or delete backups. Missed intervals catch up when CyberSnap opens. Restoring first creates a recovery copy and keeps current credentials and backup preferences. Captures and recordings are not included; API keys and passwords are excluded.
- **Achievement Progress**: View when achievement tracking began, reset it for a fresh run, and keep progress separate from general settings. Existing history is migrated once.
- **Backup Management**: Automatic backups lists each filename, date, size, and restore/delete actions. Files use local timestamps such as `CyberSnap-backup-2026-10-20_07-39-11.json`, with short suffixes only for collisions. Manual JSON export and import are grouped under Manual backup.

### 🎨 Customization
- **Settings Search**: Search from the sidebar as soon as Settings opens. Ctrl+F returns to the field; right-click opens the themed editing commands.
- **Tray Guidance**: The first-run tip demonstrates dragging the icon from the overflow area onto the taskbar, with a static guide when Windows animations are disabled.
- **6 Languages + Auto**: English, Spanish, German, French, Italian and Portuguese (Brazil) ship at full key coverage. German, French, Italian and Portuguese wording still awaits native-speaker review. Auto follows the Windows display language.
- **3 Themes + System**: CyberSnap, Gray and Light, plus System to follow Windows (CyberSnap when dark, Light when light). Gray includes a neutral checkerboard and matching Color Picker and Ruler controls.
- **10 Accent Tints**: Choose Cyan, Blue, Violet, Pink, Rose, Red, Coral, Amber, Green or Silver under Settings → General → Interface. Tints recolor windows, the editor, Gallery, widget, recording bar, preview and result windows, with tones tuned for each theme; Silver gives a monochrome gray look.
- **Adjustable UI Scale**: Adapt to any display
- **Mixed-DPI Monitors**: Settings and Gallery open centered on the selected monitor, and notifications use the configured position from their first appearance

---

## ⬇️ Installation

### Install

Install with **WinGet** (Windows Package Manager), the official Windows package manager:

```powershell
winget install --id CyberGems.CyberSnap --exact --source winget
```

The package installs for the current user without administrator rights, like the Inno Setup installer. Keep it current with `winget upgrade --id CyberGems.CyberSnap --exact`, check it with `winget show --id CyberGems.CyberSnap --exact`, or remove it with `winget uninstall --id CyberGems.CyberSnap --exact`.

WinGet publishes each version after moderator review, so the feed can lag behind the latest GitHub release; use [Releases](https://github.com/CyberGems/CyberSnap/releases/latest) when you need the newest build immediately.

WinGet does not take over a copy that you installed by hand, so `winget upgrade` cannot update that copy. To move to WinGet, uninstall the manual copy first, then run the `winget install` command above. Your settings, Gallery and history stay in your user profile and are kept.

Download the [Inno Setup installer](https://github.com/CyberGems/CyberSnap/releases/latest) and follow the wizard. The installer registers `.csnp` file associations, creates shortcuts, and offers to start with Windows.

If CyberSnap is running when you uninstall it, choose **Exit** from the tray icon menu and then **Retry** in the uninstaller. The prompt appears before program files are removed.

Starting with version 1.20.1, CyberSnap installs for the current user in `%LocalAppData%\Programs\CyberSnap` without requesting administrator privileges. Shortcuts, file associations, and startup registration apply to that user. If you previously installed CyberSnap for all users in Program Files, uninstall that copy before switching to the per-user installer; it does not upgrade the machine-wide installation in place.

The installer and the [portable zip](https://github.com/CyberGems/CyberSnap/releases/latest) are enough on their own:

- **.NET Desktop Runtime** is inside `CyberSnap.exe`. Installing .NET separately is only required when you build CyberSnap from source.
- **FFmpeg** is the `ffmpeg.exe` and `ffprobe.exe` pair placed next to `CyberSnap.exe`. MP4 recording, GIF encoding, the video trimmer, and audio waveforms use them. You do not install FFmpeg yourself, and you do not add it to `PATH`.

If Windows shows **"You must install .NET Desktop Runtime to run this application"** for `CyberSnap.exe`, that copy was built without the runtime inside it. `dotnet build` produces that kind of exe, and so does a publish that omits `--self-contained true`. On a PC that already has the .NET 10 Desktop Runtime, both copies start, so the missing runtime only shows up on a clean machine. The release build is checked for an embedded runtime before it is packed. Details of the FFmpeg files, their license, and how to replace them are in [third-party/ffmpeg/README.md](third-party/ffmpeg/README.md).

### 🛡️ Windows SmartScreen

Windows may show a SmartScreen warning the first time you run the CyberSnap installer: this is an unsigned hobby app, so Windows hasn't built reputation for the file yet. This is expected; the source is public so you can inspect exactly what it does. The same can appear when launching the portable build.

To continue:

<details>
<summary><strong>See how to run the installer (step by step)</strong></summary>

Windows shows this warning for any installer without a paid code-signing certificate; it does not mean the file is unsafe. Do <strong>not</strong> click "Don't run":

1. Run the `CyberSnap-Setup.exe` installer. Windows may show the blue "Windows protected your PC" dialog.

![Windows SmartScreen warning](https://cybergems.org/branding/smartscreen-warning.svg)

2. Click the small **More info** link. The expanded dialog shows your installer: `CyberSnap-Setup.exe`.

![SmartScreen dialog after More info](https://cybergems.org/branding/smartscreen-runanyway.svg)

3. Click **Run anyway**. The installer starts normally.

You can verify the file independently: compare the SHA with the GitHub release, scan it on VirusTotal, or build from source. More details: [SmartScreen guide on the website](https://cybergems.org/download#smartscreen).

</details>

---

## 🧭 Using the App

CyberSnap has no main window: it lives in the **system tray**, with a floating **Capture Widget** for quick access.

1. Press `Alt+Shift+A` (the default Area Capture hotkey) or click the widget, then drag a rectangle.
2. Copy the result straight to the clipboard, or open it in the **Annotation Editor** to add arrows, text and shapes.
3. Reopen earlier captures from the **Gallery**, searchable by the words OCR read inside them.

Captures stack as tabs in Preview, so you can take several in a row without stopping. Right-click the tray icon for OCR, QR, the color picker, Zoom, Pin and **Exit**; exiting disables the hotkeys and the widget, since there is no "minimize to tray". Only Area Capture ships with a default hotkey — assign the others in **Settings → Hotkeys**.

See [How Do You Use CyberSnap?](https://github.com/CyberGems/CyberSnap/wiki/How-Do-You-Use) for everyday examples and the full guides.

---

## 🛠️ Tech Stack & Architecture


### System Requirements

| Requirement | Minimum |
|---|---|
| **Operating system** | Windows 10 version 2004 (build 19041) or later |
| **Architecture** | x64 |
| **Processor** | Dual-core 2 GHz or equivalent |
| **Memory** | 4 GB |
| **Disk space** | ~500 MB plus space for captures |
| **Runtime** | .NET 10 Desktop Runtime included |
| **Privileges** | Standard user |

- **Platform:** Windows 10 (build 19041) or later. Published installer and portable packages are x64.
- **Framework:** .NET 10 + WPF (PerMonitorV2 high DPI). The installer and the [portable zip](https://github.com/CyberGems/CyberSnap/releases/latest) include the required .NET Desktop Runtime.
- **Recording:** FFmpeg 9.0.2 essentials (`ffmpeg.exe` and `ffprobe.exe`, with libx264), shipped beside the app with its license and notice files. See [third-party/ffmpeg/README.md](third-party/ffmpeg/README.md).
- **Database:** SQLite (local history and search index)
- **Capture:** DirectX via Vortice.Direct2D1 / Vortice.Direct3D11
- **OCR:** Windows OCR (Windows.Media.Ocr)
- **Barcode:** ZXing.Net
- **Installer:** Inno Setup

```
CyberSnap/
├── src/
│   ├── CyberSnap/              Main app (WPF, entry point)
│   │   ├── App.xaml/.cs        Application definition & main entry
│   │   ├── Capture/            Capture overlay, recording, scrolling capture
│   │   ├── Services/           Business logic services
│   │   │   ├── Upload/         Upload providers (FTP, SFTP, S3-compatible, ImgBB, Imgur, Webhook, CyberSnap Share)
│   │   │   ├── History/        History management
│   │   │   ├── HotkeyService.cs
│   │   │   ├── OcrService.cs
│   │   │   ├── TranslationService.cs
│   │   │   └── SettingsService.cs
│   │   ├── UI/                 Windows and controls
│   │   │   ├── Editor/         Annotation editor
│   │   │   ├── Settings/       Settings window
│   │   │   ├── History/        Gallery/history window
│   │   │   └── Share/          Share dialogs
│   │   ├── Localization/       6 language JSON files
│   │   ├── Models/             Data models
│   │   ├── Helpers/            Utility helpers
│   │   └── Native/             Native interop
│   └── CyberSnap.AppModel/     Shared models and settings schemas
├── scripts/                    Release checks, bundled FFmpeg download, upload key helper
├── third-party/ffmpeg/         What FFmpeg build is shipped, and why
├── CyberSnap.iss               Inno Setup installer script
└── CyberSnap.sln               Solution
```

### Building from Source (Developers)

Only needed if you want to work on CyberSnap or build it yourself; regular users can skip this section.

#### Prerequisites

.NET 10 SDK, Windows 10 SDK (10.0.19041.0+), Visual Studio 2026 or `dotnet` CLI

To try changes locally, choose **Exit** from the CyberSnap tray menu and run the following command from the repository root.

```powershell
./scripts/Start-Dev.ps1
```

This builds Debug incrementally and opens the same executable in `bin/Debug` that `dotnet run` uses. Keeping its path lets Windows reuse your tray icon preference. Opening the executable directly preserves PerMonitorV2 on mixed-DPI setups.

Use `./scripts/Start-Dev.ps1 -Packaged` to run the packaged Release x64 build with the bundled .NET Desktop Runtime and FFmpeg. Use `-PrepareOnly` to prepare that package without opening the app.

To prepare the release payload in `publish-win64`, run `./scripts/Publish-CyberSnap.ps1`.

Build the installer with [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or later by running `scripts/Build-Installer.ps1` with `-AppVersion` (a numeric version or a `v`-prefixed tag). The script rejects compiler warnings, verifies the installer's numeric file version, and is also used by CI. `CyberSnap.iss` packs whatever is in `publish-win64`, including `ffmpeg.exe` and `ffprobe.exe`.

Release, CI and About-icon automation details live in the [maintainer guide](docs/maintainers.md).

### 🌍 Help translate

Found a wording issue or a better translation? Open a pull request against one language catalog in this repository. Change only the translated value, keep one language per pull request, and run the localization check before submitting. See the [translation guide](https://cybergems.org/translations/) or the [catalog path and check command](https://github.com/CyberGems/CyberSnap/wiki/Languages-and-Localization).

### 🤝 Contributing

Contributions are welcome. Please open an issue describing the change before starting large work, and submit pull requests against the main branch.

### 🙏 Acknowledgments

Originally forked from [OddSnap](https://github.com/jasperdevs/odd-snap) by [jasperdevs](https://github.com/jasperdevs). CyberSnap has since been extensively rewritten and expanded by [CyberGems](https://cybergems.org/).

This project also builds on open-source components including ZXing, SQLite, FFmpeg, x264, and Inno Setup, thanks to their authors and maintainers. The FFmpeg binaries shipped with CyberSnap are the GPLv3 essentials build documented in [third-party/ffmpeg/README.md](third-party/ffmpeg/README.md). <!-- license-check: allow -->

---

## ⌨️ Keyboard Shortcuts

Press `Ctrl+/` in the annotation editor or any standard window with the shared title bar, or choose **Keyboard shortcuts** from any **Help** menu, including Settings, to open the independent **CyberSnap keyboard shortcuts guide** window. It gathers global hotkeys plus capture, recording, editor, preview, Gallery and trimmer shortcuts; search ignores case and accents and matches tokens across groups, actions and keys, and the footer **Keyboard settings** button opens Settings → Hotkeys.

Capture, recording, and tools expose configurable global hotkeys in **Settings → Hotkeys**. Each tool has one assignment, shared with the capture bar; only Area Capture ships with a default:

| Action | Default Hotkey |
|---|---|
| Area Capture | `Alt+Shift+A` |
| From Center | Not set |
| Fullscreen capture | Not set |
| Active window | Not set |
| Scrolling Capture | Not set |
| Repeat last area | Not set |
| Screen Recorder (MP4) | Not set |
| Screen Recorder (GIF) | Not set |
| OCR | Not set |
| Color Picker | Not set |
| QR & Barcodes | Not set |
| Ruler | Not set |
| Zoom | Not set |
| Pin to Screen | Not set |

During capture, `Tab` / `Shift+Tab` moves through visible toolbar buttons; `Space` activates the focused button, while `Enter` confirms the capture. Annotation shortcuts and confirmation controls belong to their own stage: for example, `R` retries and `P` toggles Preview during confirmation.

During confirmation, the annotation toolbar logo and More → **Annotate and confirm** open contextual help for capture, Pin, and Zoom. The guide explains crop adjustment, annotations, and finishing the capture, with shortcuts and instructions that follow the current stage and annotation toolbar visibility.

Capture annotations and the Editor can reuse local shortcuts, including their default `F6` for FreeHand. Duplicate assignments are checked within each stage; Editor tools and view shortcuts share one stage. Global assignments are still checked against both stages.

Open the annotation editor directly: `CyberSnap.exe --editor`

For the full shortcut reference, see the [Keyboard Shortcuts wiki](https://github.com/CyberGems/CyberSnap/wiki/Keyboard-Shortcuts).

---

## ⭐ Give CyberSnap a Star

Enjoying **CyberSnap**? Leave a ⭐ on GitHub to support development and help others find it.

<p align="center">
  <a href="https://github.com/CyberGems/CyberSnap">
    <img src="https://cybergems.org/media/star/cybersnap-star-en.gif" alt="Give CyberSnap a Star on GitHub" width="680" />
  </a>
</p>

---

## ❤️ Donate

**CyberSnap** is 100% free and open source. If it helps you, please consider [donating](https://cybergems.org/donate) or [starring the repo on GitHub](https://github.com/CyberGems/CyberSnap) to support continued development. [Read the full story](https://cybergems.org/about/) behind the project. Thank you! 🙏

<p align="center">
  <a href="https://github.com/sponsors/CyberGems"><img src="https://img.shields.io/badge/Sponsor-GitHub-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white" alt="Sponsor CyberGems on GitHub" /></a>
</p>

<p align="center">
  <a href="https://www.paypal.com/donate/?hosted_button_id=M4PY3UPJA5Y6Q"><img src="https://img.shields.io/badge/Donate-PayPal-0070BA?style=for-the-badge&logo=paypal" alt="Donate via PayPal" /></a>
</p>

<p align="center">
  <a href="https://ko-fi.com/cybergems"><img src="https://img.shields.io/badge/Support_me_on_Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Support me on Ko-fi" /></a>
</p>

<p align="center">
  <a href="https://buymeacoffee.com/cybergems"><img src="https://img.shields.io/badge/Buy%20Me%20a%20Coffee-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=black" alt="Buy Me a Coffee" /></a>
</p>

<div align="center">

<details>
<summary><b>Crypto donations (BTC, ETH, USDT, LTC, DOGE): click to view addresses</b></summary>

| Asset | Address | QR |
|---|---|---|
| **<img src="src/CyberSnap/Assets/Donate/btc.svg" width="18" height="18" alt="" />&nbsp;&nbsp;BTC** | <pre><code>bc1q5mxzz05nmvsheqzx7970euswta3fksxzcfzag4</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-btc.png" width="90" height="90" alt="BTC QR" /> |
| **<img src="src/CyberSnap/Assets/Donate/eth.svg" width="18" height="18" alt="" />&nbsp;&nbsp;ETH** | <pre><code>0x79b703Ec0f77493679Fcd280aF3b983E20c580B8</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-eth.png" width="90" height="90" alt="ETH QR" /> |
| **<img src="src/CyberSnap/Assets/Donate/usdt.svg" width="18" height="18" alt="" />&nbsp;&nbsp;USDT (ERC20 / BEP20)** | <pre><code>0x79b703Ec0f77493679Fcd280aF3b983E20c580B8</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-eth.png" width="90" height="90" alt="USDT QR" /> |
| **<img src="src/CyberSnap/Assets/Donate/usdt.svg" width="18" height="18" alt="" />&nbsp;&nbsp;USDT (TRC20)** | <pre><code>TSVbSk1HSyZ1NprCnAYiw56ECwXgH887mD</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-usdt-tron.png" width="90" height="90" alt="USDT TRC20 QR" /> |
| **<img src="src/CyberSnap/Assets/Donate/ltc.svg" width="18" height="18" alt="" />&nbsp;&nbsp;LTC** | <pre><code>LWGnEHgcFCE2BRkzLnsdPDD8Y8ZeDK577X</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-ltc.png" width="90" height="90" alt="LTC QR" /> |
| **<img src="src/CyberSnap/Assets/Donate/doge.svg" width="18" height="18" alt="" />&nbsp;&nbsp;DOGE** | <pre><code>DRJ8XKP6PiSZ2amMWDeBawkfD2Sy2WTBsy</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-doge.png" width="90" height="90" alt="DOGE QR" /> |

> ⚠️ Send only the selected asset on the indicated network. Using the wrong network will result in permanent loss of funds.

</details>

</div>

---

## 📄 License

CyberSnap is distributed under the GNU General Public License v3.0 only (SPDX: `GPL-3.0-only`). See [`LICENSE`](LICENSE) for the full license text.

This project uses AI coding assistants. See [AI disclosure](AI-DISCLOSURE.md).

Copyright (C) 2026 CyberGems

---

## ❓ FAQ

For frequently asked questions, troubleshooting guides, and detailed configuration instructions, visit the [FAQ](https://github.com/CyberGems/CyberSnap/wiki/FAQ) or the [online documentation](https://cybergems.org/docs/cybersnap/FAQ).

---

<div align="center" style="background:#0D0F17; border:1px solid rgba(0,255,255,0.12); border-radius:12px; padding:28px 20px; margin-top:32px;">

### Thanks for using CyberSnap! 🎉

Made by [**CyberGems**](https://cybergems.org)

</div>
<p align="center">
  <a href="https://www.reddit.com/submit?url=https%3A%2F%2Fcybergems.org%2Fapps%2Fcybersnap%2F&title=CyberSnap%3A%20free%20%26%20open-source%20desktop%20tool%20for%20Windows"><img src="https://img.shields.io/badge/Share_on_Reddit-FF4500?style=for-the-badge&logo=reddit&logoColor=white" alt="Share on Reddit" /></a>
  &nbsp;<a href="https://twitter.com/intent/tweet?text=CyberSnap%3A%20free%20%26%20open-source%20desktop%20tool%20for%20Windows&url=https%3A%2F%2Fcybergems.org%2Fapps%2Fcybersnap%2F"><img src="https://img.shields.io/badge/Share_on_X-1DA1F2?style=for-the-badge&logo=x&logoColor=white" alt="Share on X" /></a>
  &nbsp;<a href="https://www.facebook.com/sharer/sharer.php?u=https%3A%2F%2Fcybergems.org%2Fapps%2Fcybersnap%2F"><img src="https://img.shields.io/badge/Share_on_Facebook-1877F2?style=for-the-badge&logo=facebook&logoColor=white" alt="Share on Facebook" /></a>
  &nbsp;<a href="mailto:?subject=CyberSnap%3A%20free%20%26%20open-source%20desktop%20tool%20for%20Windows&body=CyberSnap%3A%20free%20%26%20open-source%20desktop%20tool%20for%20Windows%20https%3A%2F%2Fcybergems.org%2Fapps%2Fcybersnap%2F"><img src="https://img.shields.io/badge/Share_by_Email-EA4335?style=for-the-badge&logo=gmail&logoColor=white" alt="Share by Email" /></a>
  &nbsp;<a href="https://t.me/share/url?url=https%3A%2F%2Fcybergems.org%2Fapps%2Fcybersnap%2F&text=CyberSnap%3A%20free%20%26%20open-source%20desktop%20tool%20for%20Windows"><img src="https://img.shields.io/badge/Share_on_Telegram-26A5E4?style=for-the-badge&logo=telegram&logoColor=white" alt="Share on Telegram" /></a>
  &nbsp;<a href="https://www.linkedin.com/sharing/share-offsite/?url=https%3A%2F%2Fcybergems.org%2Fapps%2Fcybersnap%2F"><img src="https://img.shields.io/badge/Share_on_LinkedIn-0A66C2?style=for-the-badge&logo=linkedin&logoColor=white" alt="Share on LinkedIn" /></a>
</p>

---

## 🔗 See also

More free, open-source, privacy-first apps from [**CyberGems**](https://github.com/CyberGems):

| App | Description |
|:---:|---|
| 🕐&nbsp;[**CyberClock**](https://github.com/CyberGems/CyberClock#readme) | Desktop clock with analog & digital display, calendar, timer, stopwatch and relaxation module. |
| 📢&nbsp;[**CyberFeeds**](https://github.com/CyberGems/CyberFeeds#readme) | High-performance, local-first RSS and Atom reader built for speed, privacy and clean reading. |
| 🚀&nbsp;[**CyberLauncher**](https://github.com/CyberGems/CyberLauncher#readme) | Windows application launcher with hot corners, scheduler, system monitor and integrated terminal. |
| 💻&nbsp;[**CyberManager**](https://github.com/CyberGems/CyberManager#readme) | Lightweight, high-performance task manager, virtualized and NT-native, a powerful Task Manager alternative. |
| 📝&nbsp;[**CyberNotes**](https://github.com/CyberGems/CyberNotes#readme) | Privacy-focused note-taking app with rich text, folders, tabs and bcrypt-protected local storage. |
| ⚡&nbsp;[**CyberPaste**](https://github.com/CyberGems/CyberPaste#readme) | Privacy-first clipboard manager for text, code, images, HTML and files. |
| ⭐&nbsp;[**CyberTray**](https://github.com/CyberGems/CyberTray#readme) | High-performance tray launcher with hotspots, system monitoring, process manager and a searchable shelf for apps, files and links. |
| 💫&nbsp;[**CyberViewer**](https://github.com/CyberGems/CyberViewer#readme) | Full-featured image viewer and editor engineered for casual and power users. |
| 🛡️&nbsp;[**CyberWall**](https://github.com/CyberGems/CyberWall#readme) | User-friendly Windows firewall with real-time per-app rules powered by the WFP kernel engine. |

➡️ **[Browse all apps at cybergems.org](https://cybergems.org)**
