import { execFileSync } from 'node:child_process';
// Minimal deterministic smoke check for CyberSnap.
// Verifies that the repo still has its entry points and the core domain vocabulary.
import fs from 'node:fs';
import path from 'node:path';

// Release workflow hardening (SUITE-SECURITY.md section 6): pinned actions,
// build provenance, SBOM and reusable-workflow pins must stay in place.
execFileSync(process.execPath, ['scripts/check-release-workflow.mjs'], { stdio: 'inherit' });

const APP = path.basename(process.cwd());
const CHECKS = {
  "CyberClock": {
    "files": [
      "src-tauri/tauri.conf.json",
      "src"
    ],
    "keywords": [
      "clock",
      "timer",
      "calendar"
    ]
  },
  "CyberFeeds": {
    "files": [
      "package.json",
      "src"
    ],
    "keywords": [
      "rss",
      "feed",
      "youtube"
    ]
  },
  "CyberFiles": {
    "files": [
      "src-tauri/tauri.conf.json",
      "src"
    ],
    "keywords": [
      "dual",
      "pane",
      "file"
    ]
  },
  "CyberGo": {
    "files": [
      "package.json",
      "src"
    ],
    "keywords": [
      "reminder",
      "agenda",
      "task"
    ]
  },
  "CyberLauncher": {
    "files": [
      "package.json",
      "src"
    ],
    "keywords": [
      "hotkey",
      "launcher",
      "terminal"
    ]
  },
  "CyberManager": {
    "files": [
      "Directory.Build.props",
      "src"
    ],
    "keywords": [
      "process",
      "task manager",
      "compact"
    ]
  },
  "CyberNotes": {
    "files": [
      "package.json",
      "src"
    ],
    "keywords": [
      "note",
      "folder",
      "floating"
    ]
  },
  "CyberPaste": {
    "files": [
      "src-tauri/tauri.conf.json",
      "frontend"
    ],
    "keywords": [
      "clipboard",
      "history",
      "local"
    ],
    "walk": [
      "frontend",
      "src-tauri",
      "scripts"
    ]
  },
  "CyberSnap": {
    "files": [
      "Directory.Build.props",
      "tests/CyberSnap.ResultTabs.Smoke"
    ],
    "keywords": [
      "capture",
      "annotation",
      "ocr"
    ]
  },
  "CyberTray": {
    "files": [
      "package.json",
      "src"
    ],
    "keywords": [
      "hotspot",
      "tray",
      "shortcut"
    ]
  },
  "CyberViewer": {
    "files": [
      "package.json",
      "main.js"
    ],
    "keywords": [
      "viewer",
      "video",
      "audio"
    ],
    "walk": [
      "."
    ]
  },
  "CyberWall": {
    "files": [
      "Directory.Build.props",
      "src"
    ],
    "keywords": [
      "firewall",
      "mode",
      "connection"
    ]
  }
};
const cfg = CHECKS[APP];
if (!cfg) {
  console.error(`No smoke config for ${APP}`);
  process.exit(1);
}

const problems = [];
for (const rel of cfg.files) {
  if (!fs.existsSync(path.resolve(rel))) problems.push(`missing: ${rel}`);
}

const skip = new Set(['node_modules', 'dist', 'target', 'bin', 'obj', '.git', 'artifacts']);
const exts = new Set(['.ts', '.tsx', '.js', '.jsx', '.mjs', '.cjs', '.cs', '.rs', '.json', '.html', '.css']);
const chunks = [];
function walk(dir, depth = 0) {
  if (depth > 8 || !fs.existsSync(dir)) return;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (skip.has(entry.name)) continue;
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full, depth + 1);
    else if (exts.has(path.extname(entry.name))) {
      try { chunks.push(fs.readFileSync(full, 'utf8')); } catch {}
    }
  }
}
for (const dir of cfg.walk ?? ['src', 'tests', 'src-tauri']) walk(dir);
const corpus = chunks.join('\n').toLowerCase();

for (const kw of cfg.keywords) {
  if (!corpus.includes(kw.toLowerCase())) problems.push(`missing keyword: ${kw}`);
}

if (fs.existsSync('package.json')) {
  try {
    const pkg = JSON.parse(fs.readFileSync('package.json', 'utf8'));
    if (!pkg.scripts?.build && !pkg.scripts?.dev && !pkg.scripts?.start) problems.push('package.json has no build/dev/start script');
  } catch (err) {
    problems.push(`invalid package.json: ${err.message}`);
  }
}

if (fs.existsSync('src-tauri/Cargo.toml')) {
  const cargo = fs.readFileSync('src-tauri/Cargo.toml', 'utf8');
  if (!cargo.includes('[package]')) problems.push('src-tauri/Cargo.toml has no [package] section');
}

if (!fs.existsSync('LICENSE')) problems.push('missing: LICENSE');

// A file that is both ignored and tracked is always a mistake: the ignore rule
// says it is generated, and git keeps shipping it anyway. Tracking generated
// output was undone twice elsewhere in this suite, so ask git for the whole
// class instead of naming one folder.
const trackedIgnored = execFileSync('git', ['ls-files', '-ci', '--exclude-standard'], {
  encoding: 'utf8',
})
  .split(/\r?\n/)
  .filter(Boolean);
for (const file of trackedIgnored) {
  problems.push(`file is ignored but still tracked: ${file} (run git rm -r --cached ${file})`);
}

if (problems.length) {
  console.error(`SMOKE FAIL ${APP}`);
  for (const problem of problems) console.error(` - ${problem}`);
  process.exit(1);
}
console.log(`SMOKE PASS ${APP} (${cfg.files.length} paths, ${cfg.keywords.length} keywords)`);

if (APP === 'CyberSnap') {
  // Suite search highlight: App.xaml owns the shared SearchField template and every
  // WPF search surface hosts its TextBox inside it. The WinForms capture/editor
  // pickers stay out of this pattern by decision.
  const appXaml = fs.readFileSync('src/CyberSnap/App.xaml', 'utf8');
  const historyXaml = fs.readFileSync('src/CyberSnap/UI/HistoryWindow.xaml', 'utf8');
  const settingsXaml = fs.readFileSync('src/CyberSnap/UI/SettingsWindow.xaml', 'utf8');
  const shortcutsXaml = fs.readFileSync('src/CyberSnap/UI/ShortcutsWindow.xaml', 'utf8');
  const ocrXaml = fs.readFileSync('src/CyberSnap/UI/OcrResultWindow.xaml', 'utf8');
  if (!appXaml.includes('<Style TargetType="{x:Type controls:SearchField}">') ||
      !appXaml.includes('x:Name="UnderlineTrack"') ||
      !appXaml.includes('x:Key="SearchFieldIconStyle"') ||
      !appXaml.includes('x:Key="SearchFieldGlyphStyle"') ||
      !historyXaml.includes('<controls:SearchField x:Name="ImageSearchField"') ||
      historyXaml.includes('x:Name="ImageSearchBorder"') ||
      !settingsXaml.includes('<controls:SearchField x:Name="SettingsSearchBar"') ||
      !shortcutsXaml.includes('<controls:SearchField Grid.Row="1"') ||
      !ocrXaml.includes('<controls:SearchField x:Name="SearchBoxShell"')) {
    console.error('SMOKE FAIL CyberSnap - search fields must share the App.xaml SearchField template');
    process.exit(1);
  }
  console.log('SMOKE PASS CyberSnap search field pattern (4 surfaces)');
}

execFileSync(process.execPath, ['scripts/check-github-star.mjs'], { stdio: 'inherit' });

// Exercises the actual producer without changing the system clipboard.
execFileSync('dotnet', ['test', 'tests/CyberSnap.Tests/CyberSnap.Tests.csproj', '--no-restore', '--filter', 'FullyQualifiedName~ClipboardImageIntentTests', '--verbosity', 'quiet'], { stdio: 'inherit' });

// Keeps the start-with-Windows contract: fresh profiles off, OS state wins,
// and installer updates preserve the existing registration.
execFileSync('dotnet', ['test', 'tests/CyberSnap.Tests/CyberSnap.Tests.csproj', '--no-restore', '--filter', 'FullyQualifiedName~StartupContractTests', '--verbosity', 'quiet'], { stdio: 'inherit' });

// MP4 recording locates ffmpeg.exe without where.exe, retries misses, and blocks
// before starting the capture (with localized text) when FFmpeg is absent.
execFileSync('dotnet', ['test', 'tests/CyberSnap.Tests/CyberSnap.Tests.csproj', '--no-restore', '--filter', 'FullyQualifiedName~FfmpegResolutionTests', '--verbosity', 'quiet'], { stdio: 'inherit' });

// Keep the capture visible at the minimum window width in every theme and language.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--preview-layout-only', '--quick'], { stdio: 'inherit' });

// Keep settings search reachable in the sidebar across themes, languages and UI scales.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--settings-search-only'], { stdio: 'inherit' });

// Keep Settings window scaling, scrollbar gutter and tool sub-tabs stable.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--settings-layout-only'], { stdio: 'inherit' });

// Theme and accent tint share one card and every swatch exposes its localized name.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--accent-tint-only'], { stdio: 'inherit' });

// The annotation editor follows the active accent tint and live theme changes.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--editor-tint-only'], { stdio: 'inherit' });

// Toasts follow the active accent tint too, including their progress sheen and edge.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--toast-tint-only'], { stdio: 'inherit' });

// Result windows, the capture preview and capture banners follow the active tint too.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--result-banner-tint-only'], { stdio: 'inherit' });

// The quick panel widget, the Gallery and the recording bar follow the active tint too.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--chrome-tint-only'], { stdio: 'inherit' });

// Keep every release highlight reachable without scrolling update actions away.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--update-notice-only'], { stdio: 'inherit' });

// Match the suite's compact update shortcut in both entry points and every theme.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--update-shortcuts-only'], { stdio: 'inherit' });

// About, Gallery and Configuration show the shared startup splash and release it once visible.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--about-only'], { stdio: 'inherit' });

// The tray and in-app Help submenus follow the suite standard in six languages and three themes.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--help-standard-only'], { stdio: 'inherit' });

// The toast, tray menu and update notice exist in every theme; their inks must
// clear WCAG contrast there.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--theme-contrast-only'], { stdio: 'inherit' });

// Every window icon keeps a native frame for each display scale, so the tray
// icon is never scaled up from a smaller size.
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--icons-only'], { stdio: 'inherit' });

// Keyboard Everywhere pilot: default hotkey scope rules, preview Escape/P
// keys, and editor F6/Escape tool handling in-process (no tray or OS input).
execFileSync('dotnet', ['run', '--project', 'tests/CyberSnap.ResultTabs.Smoke', '--no-restore', '--', '--keyboard-only'], { stdio: 'inherit' });
