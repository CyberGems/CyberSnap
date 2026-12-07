/**
 * Documentation guard for the README pair and the maintainer guide.
 *
 * The English and Spanish READMEs must keep the same heading structure and
 * the same amount of code samples and images, so a section added on one side
 * never silently disappears from the other. Every relative link and image in
 * those documents must also resolve inside the repository.
 */
import { existsSync, readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';

const root = process.cwd();
const errors = [];
const pairs = [
  ['README.md', 'README.es.md'],
  ['docs/maintainers.md', 'docs/maintainers.es.md'],
];

const read = (file) => readFileSync(resolve(root, file), 'utf8').replace(/\r\n/g, '\n');

function withoutCode(text) {
  return text
    .replace(/```[\s\S]*?```/g, '')
    .replace(/~~~[\s\S]*?~~~/g, '')
    .replace(/`[^`\n]*`/g, '')
    .replace(/<!--[\s\S]*?-->/g, '');
}

const headingLevels = (text) =>
  withoutCode(text)
    .split('\n')
    .filter((line) => /^#{1,6}\s/.test(line))
    .map((line) => line.match(/^#+/)[0].length);

const countOf = (text, pattern) => (withoutCode(text).match(pattern) ?? []).length;

function localTargets(text) {
  const clean = withoutCode(text);
  const targets = [];
  const patterns = [
    /!?\[[^\]]*\]\(([^)\s]+)(?:\s+"[^"]*")?\)/g,
    /<(?:img|source|a)[^>]+(?:src|href)="([^"]+)"/gi,
  ];
  for (const pattern of patterns) {
    for (const match of clean.matchAll(pattern)) targets.push(match[1]);
  }
  return targets;
}

function resolveTarget(document, target) {
  let href = target.trim().replace(/^<|>$/g, '');
  if (!href || href.startsWith('#')) return null;
  if (/^(?:[a-z][a-z0-9+.-]*:|\/\/)/i.test(href)) return null;
  const hash = href.indexOf('#');
  if (hash >= 0) href = href.slice(0, hash);
  const query = href.indexOf('?');
  if (query >= 0) href = href.slice(0, query);
  if (!href) return null;
  try {
    href = decodeURIComponent(href);
  } catch {
    /* keep the raw value */
  }
  return { href, path: resolve(root, dirname(document), href) };
}

let checkedLinks = 0;

for (const [english, spanish] of pairs) {
  for (const document of [english, spanish]) {
    if (!existsSync(resolve(root, document))) {
      errors.push(`${document}: file is missing.`);
    }
  }
  if (!existsSync(resolve(root, english)) || !existsSync(resolve(root, spanish))) continue;

  const en = read(english);
  const es = read(spanish);

  const enHeadings = headingLevels(en);
  const esHeadings = headingLevels(es);
  if (enHeadings.join(',') !== esHeadings.join(',')) {
    const at = enHeadings.findIndex((level, index) => level !== esHeadings[index]);
    errors.push(
      `${english} / ${spanish}: heading structure differs at heading ${at < 0 ? enHeadings.length + 1 : at + 1} ` +
        `(EN levels: ${enHeadings.length}, ES levels: ${esHeadings.length}).`,
    );
  }

  for (const [label, pattern] of [
    ['images', /!\[[^\]]*\]\([^)]*\)|<img\b/gi],
    ['code blocks', /^(?:```|~~~)/gm],
  ]) {
    const enCount = countOf(en, pattern);
    const esCount = countOf(es, pattern);
    if (enCount !== esCount) {
      errors.push(`${english} / ${spanish}: ${label} differ (EN ${enCount}, ES ${esCount}).`);
    }
  }

  for (const document of [english, spanish]) {
    const text = read(document);
    for (const target of localTargets(text)) {
      const resolved = resolveTarget(document, target);
      if (!resolved) continue;
      checkedLinks += 1;
      if (!existsSync(resolved.path)) {
        errors.push(`${document}: link target not found: ${target}`);
      }
    }
  }
}

if (errors.length > 0) {
  for (const error of errors) console.error(`::error::${error}`);
  process.exit(1);
}

console.log(`Docs check passed: ${pairs.length} document pairs, ${checkedLinks} local links.`);
