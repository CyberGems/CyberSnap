# Privacy — CyberSnap

CyberSnap runs on your PC and has **no account, no telemetry, no analytics SDK and no ads**. Capturing, editing, and saving locally does not upload your screenshots.

Local data (captures, recordings, OCR text and settings) is stored in `%APPDATA%\CyberSnap\` (settings, logs and gallery), the save folder you choose for captures, and backups. The standard uninstaller leaves app data. The in-app `--uninstall` routine removes `%APPDATA%\CyberSnap`.

## When CyberSnap goes online

These are all the connections CyberSnap makes by itself. None of them sends your captures, recordings, OCR text or settings. Like any request on the internet, the server sees your IP address.

| When | Where | What for | How to turn it off |
|---|---|---|---|
| On startup, when enabled | `api.github.com/repos/CyberGems/CyberSnap/releases/latest` | Check for a newer version | `AutoCheckForUpdates` |

Translations go to MyMemory (`api.mymemory.translated.net`) by default; Google Translate (`translation.googleapis.com`) is used only when you select it and add your own API key. Uploads go to the provider you choose (CyberSnap Share, ImgBB, Imgur, S3, FTP/SFTP or a webhook). OCR uses the recognizer languages installed in Windows; CyberSnap does not download language packs. If a language is missing, install the corresponding language feature from Windows Settings.

If you use **CyberSnap Share**, the app sends the screenshot you share to the server to create a link. On the official CyberGems service, the link expires after 48 hours. Until then, anyone with the link can view the image. If you choose a different upload provider, its own access and retention rules apply.

## What CyberSnap reads on your PC

CyberSnap reads the screen area you choose to capture. The capture is processed locally. Anything that changes the system asks for confirmation first and, where possible, is backed up so it can be undone.

## Questions

Open an issue: https://github.com/CyberGems/CyberSnap/issues

For a privacy-specific question, use the [contact page](https://cybergems.org/contact). The suite-wide statement is at [cybergems.org/privacy](https://cybergems.org/privacy).
