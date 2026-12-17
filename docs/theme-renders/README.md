# Theme reference renders

These PNGs are `RenderTargetBitmap` captures of real CyberSnap windows, saved by the contrast guard in the smoke suite. They are references for visual review of the themes, not golden images that tests compare against.

The two committed files show the achievement toast and the update notice in the light theme, the surfaces where fixed bright inks used to be unreadable.

Regenerate them (or capture other windows and themes) into any directory:

```
dotnet run --project tests/CyberSnap.ResultTabs.Smoke -- --theme-contrast-only <directory>
```

The guard writes one PNG per window and theme, for example `toast-achievement-Light.png` or `update-notice-Grayscale.png`, and fails when any text falls below 4.5:1 contrast.
