import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { dirname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const repo = fileURLToPath(new URL('../../', import.meta.url));
const guide = join(repo, 'docs/player-guides/field-guide');
const review = resolve(repo, process.argv[2] ?? 'TestResults/Unity/BetaReview-20261213');
const home = join(review, 'index.html');
const heading = /^# (.+)$/m;
const { people } = JSON.parse(readFileSync(join(repo, 'Assets/Blockiverse/UI/Resources/People/guide.json'), 'utf8'));
const reviewAssets = join(review, 'FieldGuide/Assets');

function pagesIn(directory) {
  return readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
    const path = join(directory, entry.name);
    return entry.isDirectory() ? pagesIn(path) : entry.name.endsWith('.md') ? [path] : [];
  });
}

if (!existsSync(home)) throw new Error('The existing review homepage was not found.');
const homeHtml = readFileSync(home, 'utf8');
const nav = '<nav aria-label="Review">';
if (!homeHtml.includes(nav)) throw new Error('The review navigation could not be located.');
const paths = pagesIn(guide);
const entries = Object.fromEntries(paths.map(path => {
  const key = relative(guide, path).split(sep).join('/');
  const body = readFileSync(path, 'utf8');
  return [key, { title: body.match(heading)[1], body }];
}));

mkdirSync(reviewAssets, { recursive: true });
for (const { id } of people) {
  copyFileSync(join(repo, 'Assets/Blockiverse/UI/Resources/People', id + '.png'), join(reviewAssets, id + '.png'));
  entries['people/' + id + '.md'].portrait = 'Assets/' + id + '.png';
}
copyFileSync(join(repo, 'docs/player-guides/living-settlements/People-of-Blockiverse.pdf'), join(reviewAssets, 'People-of-Blockiverse.pdf'));
copyFileSync(join(guide, 'Blockiverse-Field-Guide.pdf'), join(reviewAssets, 'Blockiverse-Field-Guide.pdf'));
const payload = JSON.stringify(entries).replaceAll('<', '\\u003c');
const template = readFileSync(join(dirname(fileURLToPath(import.meta.url)), 'field-guide-review.html'), 'utf8');
writeFileSync(join(review, 'FieldGuide/index.html'), template.replace('/* FIELD_GUIDE_DATA */', () => payload));
const fieldGuideLink = '<a href="FieldGuide/index.html">Field Guide</a>';
if (!homeHtml.includes(fieldGuideLink)) writeFileSync(home, homeHtml.replace(nav, nav + fieldGuideLink));
console.log('Built the review with ' + paths.length + ' guide pages.');
