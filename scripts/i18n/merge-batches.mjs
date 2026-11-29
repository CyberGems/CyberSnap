// Merges verified German batch outputs into the shipped locale file.
// Keys already present in the target locale are never overwritten, and the
// result keeps en.json ordering so the file stays reviewable in diffs.
// Usage: node scripts/i18n/merge-batches.mjs <localeFile> <batchDir> <enFile> [localePrefix]
import fs from 'node:fs';
import path from 'node:path';

const [localeFile, batchDir, enFile, localePrefix = 'de'] = process.argv.slice(2);
if (!localeFile || !batchDir || !enFile) {
  console.error('usage: merge-batches.mjs <localeFile> <batchDir> <enFile> [localePrefix]');
  process.exit(2);
}

const target = JSON.parse(fs.readFileSync(localeFile, 'utf8'));
const english = JSON.parse(fs.readFileSync(enFile, 'utf8'));

const incoming = {};
const batchFiles = fs
  .readdirSync(batchDir)
  .filter((name) => name.startsWith(`out-${localePrefix}-`) && name.endsWith('.json'))
  .sort();

if (batchFiles.length === 0) {
  console.error(`merge-batches: no out-${localePrefix}-*.json files found in ${batchDir}`);
  process.exit(1);
}

for (const name of batchFiles) {
  const parsed = JSON.parse(fs.readFileSync(path.join(batchDir, name), 'utf8'));
  for (const [key, value] of Object.entries(parsed)) {
    if (key in incoming) {
      console.error(`merge-batches: duplicate key across batches: ${JSON.stringify(key)}`);
      process.exit(1);
    }
    incoming[key] = value;
  }
}

// Rebuild in English catalog order, carrying over existing translations.
const merged = {};
let added = 0;
let kept = 0;
for (const key of Object.keys(english)) {
  if (key in target) {
    merged[key] = target[key];
    kept++;
  } else if (key in incoming) {
    merged[key] = incoming[key];
    added++;
  }
}

// Retained keys that no longer exist in English stay where they were, at the
// end, so a merge never silently drops work the maintainer chose to keep.
const retained = Object.keys(target).filter((key) => !(key in english));
for (const key of retained) merged[key] = target[key];

const unexpected = Object.keys(incoming).filter((key) => !(key in english));
if (unexpected.length > 0) {
  console.error(`merge-batches: ${unexpected.length} translated key(s) not in en.json:`);
  for (const key of unexpected.slice(0, 20)) console.error(`  - ${JSON.stringify(key)}`);
  process.exit(1);
}

fs.writeFileSync(localeFile, JSON.stringify(merged, null, 2) + '\n', 'utf8');
console.log(
  `merge-batches: kept ${kept}, added ${added}, retained ${retained.length}, total ${Object.keys(merged).length}`
);
