# Theme reference renders

These PNGs are captures of real CyberSnap windows, saved by the smoke suite (`RenderTargetBitmap` for WPF windows and `DrawToBitmap` for the WinForms startup splash). They are references for visual review of the themes, not golden images that tests compare against.

The committed files show the achievement toast, the update notice and the About startup splash in the dark, grey and light themes, so the three faces can be compared side by side.

Regenerate them (or capture other windows and themes) into any directory:

```
dotnet run --project tests/CyberSnap.ResultTabs.Smoke -- --theme-contrast-only <directory>
```

The guard writes one PNG per window and theme, for example `toast-achievement-Light.png`, `update-notice-Grayscale.png` or `about-splash-Dark.png`, and fails when any text falls below 4.5:1 contrast.
