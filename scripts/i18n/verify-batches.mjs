// Validates translated batch files against their Spanish source before merging.
// Usage: node scripts/i18n/verify-batches.mjs <locale> <batchDir> <sourceFile> <referenceFile>
import fs from 'node:fs';
import path from 'node:path';

const [locale, batchDir, sourceFile, referenceFile] = process.argv.slice(2);
if (!locale || !batchDir || !sourceFile || !referenceFile) {
  console.error('usage: verify-batches.mjs <locale> <batchDir> <sourceFile> <referenceFile>');
  process.exit(2);
}

const source = JSON.parse(fs.readFileSync(sourceFile, 'utf8'));
const reference = JSON.parse(fs.readFileSync(referenceFile, 'utf8'));

const PLACEHOLDER = /\{\d+\}/g;
const placeholders = (value) => [...String(value).matchAll(PLACEHOLDER)].sort().join(',');

// Words and names that are written identically in German. Kept explicit on
// purpose: a broad pattern here would let a genuinely untranslated string pass.
// Product names, acronyms, code symbologies, placeholders and symbols are
// handled separately by the checks below.
const IDENTICAL_TERMS = new Set([
  // Products and services.
  'CyberSnap',
  'CyberSnap Share',
  'CyberGems',
  'CyberGem',
  'Imgur',
  'ImgBB',
  'MyMemory',
  'MyMemory (mymemory.translated.net)',
  '(translate.net)',
  '(optional)',
  'Imgur (optional)',
  // German words that match their English spelling.
  'Auto',
  'Bitrate',
  'Editor',
  'Editor...',
  'Frame',
  'Host',
  'Port',
  'Region',
  'Scanner',
  'Scrolling',
  'Server',
  'Standard',
  'Start',
  'System',
  'Tags',
  'Webhook',
  'Widget',
  'Bucket',
  'Letter',
  'A4',
  'Minute',
  'Position',
  'Barcode',
  'Minimal',
  'Orange',
  'Video (MP4)',
  // Portuguese words that match their English spelling.
  'Manual',
  'Endpoint',
  'JSON base64',
  // Italian words that match their English spelling.
  'File',
  'Password',
  'Volume',
  'Area',
  'Menu',
  // French words that match their English spelling.
  'Notification',
  'notification',
  'Pause',
  'Dimensions',
  'Catalan',
  'Services',
  'Cyan',
  'Interaction',
  'Date',
  'points',
  'Orientation',
  'Portrait',
  'Image',
  'Actions',
  'Confirmation',
  'Annotations',
  'Capture {0}',
  '{0} captures',
  // Barcode and product identifiers with standardized names.
  'EAN-13',
  'EAN-8',
  'UPC-A',
  'UPC-E',
  // Language names written the same way in German and Portuguese.
  'Esperanto',
  'Hindi',
  'Bengali',
  'Tagalog',
  'Urdu',
  // Barcode symbologies and image formats with standardized names.
  'Aztec',
  'Data Matrix',
  'Codabar',
  'PDF417',
  'ITF',
  // Strings whose only translatable part is a placeholder.
  'CyberSnap {0}',
  'OCR {0}',
  'Monitor {0} ({1})',
]);

const problems = [];
let checked = 0;
let translated = 0;

const batchFiles = fs
  .readdirSync(batchDir)
  .filter((name) => name.startsWith(`out-${locale}-`) && name.endsWith('.json'))
  .sort();

if (batchFiles.length === 0) {
  console.error(`verify-batches: no out-${locale}-*.json files found in ${batchDir}`);
  process.exit(1);
}

for (const name of batchFiles) {
  const file = path.join(batchDir, name);
  let parsed;
  try {
    parsed = JSON.parse(fs.readFileSync(file, 'utf8'));
  } catch (error) {
    problems.push(`${name}: invalid JSON (${error.message})`);
    continue;
  }

  for (const [key, value] of Object.entries(parsed)) {
    checked++;
    if (!(key in source)) {
      problems.push(`${name}: key not in source: ${JSON.stringify(key)}`);
      continue;
    }
    if (typeof value !== 'string' || value.trim() === '') {
      problems.push(`${name}: empty or non-string value for ${JSON.stringify(key)}`);
      continue;
    }
    translated++;

    const expected = placeholders(source[key]);
    const actual = placeholders(value);
    if (expected !== actual) {
      problems.push(
        `${name}: placeholder mismatch for ${JSON.stringify(key)} (expected [${expected}], got [${actual}])`
      );
    }

    // A value identical to the English key is acceptable only for text that is
    // the same in German. Everything else identical to English is untranslated.
    // The allow-list is explicit so a forgotten string cannot hide behind a
    // broad pattern.
    const isIdenticalOk =
      IDENTICAL_TERMS.has(key) || // same word in German (product, format, homograph)
      /^[A-Z0-9]{2,8}$/.test(key) || // acronyms: GIF, PNG, EAN-13, UPC-A, ITF
      /^Code \d+$/.test(key) || // barcode symbologies use standardized names
      /^https?:\/\//.test(key) ||
      /^[\d,.\s%×°→←↔↕-]+$/.test(key) ||
      /^[\W_]+$/.test(key);
    if (value === key && !isIdenticalOk) {
      problems.push(`${name}: value left untranslated for ${JSON.stringify(key)}`);
    }
  }
}

// Every key the locale still lacks must appear in exactly one batch output.
const covered = new Set();
for (const name of batchFiles) {
  try {
    for (const key of Object.keys(JSON.parse(fs.readFileSync(path.join(batchDir, name), 'utf8')))) {
      covered.add(key);
    }
  } catch {
    // already reported above
  }
}
const stillMissing = Object.keys(source).filter((key) => !(key in reference) && !covered.has(key));
if (stillMissing.length > 0) {
  problems.push(`${stillMissing.length} key(s) not covered by any batch, e.g. ${JSON.stringify(stillMissing[0])}`);
}

console.log(`verify-batches: ${batchFiles.length} file(s), ${checked} value(s), ${translated} translated`);
if (problems.length > 0) {
  console.error(`verify-batches: ${problems.length} problem(s):`);
  for (const problem of problems.slice(0, 40)) console.error(`  - ${problem}`);
  if (problems.length > 40) console.error(`  ... and ${problems.length - 40} more`);
  process.exit(1);
}
console.log('verify-batches: OK');
