// CCStudios Mod Hub - mod list builder (no dependencies, Node 18+).
//
// Scans mods/<folder>/ for a People Playground mod (it has a mod.json), zips each one into downloads/,
// and writes mods.json, which the front page reads.
// Drop a new mod folder into mods/ and run this (publish.bat and preview.bat do it for you).
//
//   node tools/build-mods.mjs            build mods.json + downloads/
//   node tools/build-mods.mjs --serve    build, then serve the site at http://localhost:8080/
//
// Per-mod details come from, in order: hub.json overrides -> the mod's own mod.json
// (Name, Description, ModVersion, GameVersion, Author, ThumbnailPath) -> the folder name.
import fs from 'node:fs';
import path from 'node:path';
import http from 'node:http';
import zlib from 'node:zlib';
import { exec } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const MODS_DIR = path.join(ROOT, 'mods');
const DL_DIR = path.join(ROOT, 'downloads');
const OUT = path.join(ROOT, 'mods.json');
const SKIP_DIRS = new Set(['.git', '.github', '.claude', '.vscode', '.idea', 'node_modules', 'certs', '__pycache__']);
const SKIP_FILES = /\.(pem|key|pyc|bat)$|^(\.gitignore|\.gitattributes|desktop\.ini|thumbs\.db|\.ds_store)$/i;

const readJson = (file, fallback) => {
  try { return JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '')); }
  catch (e) { if (e.code !== 'ENOENT') console.warn(`  ! Could not read ${path.relative(ROOT, file)}: ${e.message}`); return fallback; }
};
const exists = (p) => { try { return fs.statSync(p).isFile(); } catch { return false; } };
const urlPath = (...parts) => parts.join('/').split('/').filter(Boolean).map(encodeURIComponent).join('/');
const prettify = (s) => s.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/[-_]+/g, ' ').trim();
const slugify = (s) => s.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '') || 'mod';

// ---- tiny zip writer (deflate) so no tools are needed ----
const CRC = (() => { const t = new Uint32Array(256); for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; } return t; })();
const crc32 = (b) => { let c = 0xFFFFFFFF; for (let i = 0; i < b.length; i++) c = CRC[(c ^ b[i]) & 255] ^ (c >>> 8); return (c ^ 0xFFFFFFFF) >>> 0; };

function walk(dir, rel = '') {
  const out = [];
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const r = rel ? rel + '/' + e.name : e.name;
    if (e.isDirectory()) { if (!SKIP_DIRS.has(e.name)) out.push(...walk(path.join(dir, e.name), r)); }
    else if (e.isFile() && !SKIP_FILES.test(e.name)) out.push(r);
  }
  return out;
}

function zipFiles(entries, outFile) {
  const parts = [], central = [];
  let offset = 0, newest = 0, count = 0;
  for (const { full, name: zname } of entries) {
    const data = fs.readFileSync(full), st = fs.statSync(full);
    newest = Math.max(newest, st.mtimeMs);
    const name = Buffer.from(zname, 'utf8');
    const comp = zlib.deflateRawSync(data), crc = crc32(data), d = new Date(st.mtimeMs);
    const time = (d.getHours() << 11) | (d.getMinutes() << 5) | (d.getSeconds() >> 1);
    const date = (Math.max(d.getFullYear(), 1980) - 1980 << 9) | ((d.getMonth() + 1) << 5) | d.getDate();
    const lh = Buffer.alloc(30);
    lh.writeUInt32LE(0x04034b50, 0); lh.writeUInt16LE(20, 4); lh.writeUInt16LE(0x0800, 6); lh.writeUInt16LE(8, 8);
    lh.writeUInt16LE(time, 10); lh.writeUInt16LE(date, 12); lh.writeUInt32LE(crc, 14);
    lh.writeUInt32LE(comp.length, 18); lh.writeUInt32LE(data.length, 22); lh.writeUInt16LE(name.length, 26);
    const ch = Buffer.alloc(46);
    ch.writeUInt32LE(0x02014b50, 0); ch.writeUInt16LE(20, 4); ch.writeUInt16LE(20, 6); ch.writeUInt16LE(0x0800, 8); ch.writeUInt16LE(8, 10);
    ch.writeUInt16LE(time, 12); ch.writeUInt16LE(date, 14); ch.writeUInt32LE(crc, 16);
    ch.writeUInt32LE(comp.length, 20); ch.writeUInt32LE(data.length, 24); ch.writeUInt16LE(name.length, 28); ch.writeUInt32LE(offset, 42);
    parts.push(lh, name, comp); central.push(ch, name);
    offset += 30 + name.length + comp.length; count++;
  }
  const cd = Buffer.concat(central), end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(count, 8); end.writeUInt16LE(count, 10);
  end.writeUInt32LE(cd.length, 12); end.writeUInt32LE(offset, 16);
  fs.mkdirSync(path.dirname(outFile), { recursive: true });
  fs.writeFileSync(outFile, Buffer.concat([...parts, cd, end]));
  return { size: fs.statSync(outFile).size, newest };
}
const folderEntries = (dir, top) => walk(dir).map((rel) => ({ full: path.join(dir, ...rel.split('/')), name: top + '/' + rel }));
const zipFolder = (dir, top, outFile) => zipFiles(folderEntries(dir, top), outFile);

function readReadme(dir) {
  for (const n of ['README.txt', 'README.md', 'readme.txt', 'readme.md']) {
    try { return fs.readFileSync(path.join(dir, n), 'utf8').replace(/^\uFEFF/, '').replace(/\r\n/g, '\n').trim().slice(0, 8000); } catch { /* next */ }
  }
  return '';
}

/** Top-level files of a mod for the page; runs like Human01.cs ... Human15.cs collapse into one line. */
function listFiles(dir) {
  const es = fs.readdirSync(dir, { withFileTypes: true }).filter((e) => !/^[._]/.test(e.name) && !SKIP_FILES.test(e.name) && !SKIP_DIRS.has(e.name))
    .sort((a, b) => (b.isDirectory() - a.isDirectory()) || a.name.localeCompare(b.name, undefined, { numeric: true }));
  const key = (n) => { const m = n.match(/^(.*?)(\d+)(\.[^.]+)$/); return m ? m[1] + '#' + m[3] : null; };
  const groups = new Map();
  for (const e of es) if (e.isFile() && key(e.name)) (groups.get(key(e.name)) || groups.set(key(e.name), []).get(key(e.name))).push(e.name);
  const out = [], done = new Set();
  for (const e of es) {
    if (e.isDirectory()) { out.push(['d', e.name]); continue; }
    const k = key(e.name), g = k && groups.get(k);
    if (g && g.length >= 3) { if (!done.has(k)) { done.add(k); out.push(['f', `${g[0]} ... ${g[g.length - 1]}`]); } }
    else out.push(['f', e.name]);
  }
  return out;
}

function build() {
  const config = readJson(path.join(ROOT, 'hub.json'), {});
  const overrides = config.mods || {};
  const firstRun = !fs.existsSync(OUT); // mods already here on the first build don't get a NEW badge
  const prev = readJson(OUT, { mods: [] });
  const prevBySlug = new Map((prev.mods || []).map((m) => [m.slug, m]));
  const now = Date.now();
  if (!fs.existsSync(MODS_DIR)) fs.mkdirSync(MODS_DIR);
  const folders = fs.readdirSync(MODS_DIR, { withFileTypes: true })
    .filter((e) => e.isDirectory() && !/^[._]/.test(e.name)).map((e) => e.name).sort((a, b) => a.localeCompare(b));

  const mods = [], slugs = new Set(), warnings = [];
  for (const folder of folders) {
    const dir = path.join(MODS_DIR, folder);
    const meta = readJson(path.join(dir, 'mod.json'), null);
    const o = overrides[folder] || {};
    if (o.hidden) { console.log(`  - ${folder} (hidden)`); continue; }
    if (!meta) { warnings.push(`${folder}: no mod.json found - skipped`); continue; }

    const title = o.title || meta.Name || prettify(folder);
    const description = o.description || meta.Description || '';
    let slug = slugify(o.slug || prettify(folder));
    for (let i = 2; slugs.has(slug); i++) slug = `${slugify(o.slug || prettify(folder))}-${i}`;
    slugs.add(slug);

    const thumb = meta.ThumbnailPath && exists(path.join(dir, meta.ThumbnailPath)) ? urlPath('mods', folder, meta.ThumbnailPath) : null;
    const images = Array.isArray(o.images) && o.images.length
      ? o.images.map((i) => ({ label: i.label || 'Picture', src: urlPath(i.src) }))
      : thumb ? [{ label: 'Icon', src: thumb }] : [];

    const zipRel = urlPath('downloads', folder + '.zip');
    let zip = null;
    try { zip = zipFolder(dir, folder, path.join(DL_DIR, folder + '.zip')); }
    catch (e) { warnings.push(`${folder}: could not make the zip (${e.message})`); }

    const old = prevBySlug.get(slug);
    const added = old ? old.added : firstRun ? 0 : now;
    const updated = zip ? Math.round(zip.newest) : now;
    const hasCs = walk(dir).some((f) => /\.cs$/i.test(f));
    mods.push({
      slug, title, description, folder,
      about: o.about || description,
      type: o.type || (hasCs ? 'Script' : 'Mod'),
      lang: o.lang || (hasCs ? 'C#' : 'Other'),
      version: meta.ModVersion || '',
      gameVersion: meta.GameVersion || '',
      author: o.author || meta.Author || null,
      status: o.status || 'Released',
      thumbnail: thumb, images,
      tags: Array.isArray(o.tags) ? o.tags : ['people-playground'],
      features: Array.isArray(o.features) ? o.features : [],
      usage: Array.isArray(o.usage) ? o.usage : null,
      files: listFiles(dir),
      readme: readReadme(dir),
      download: zip ? zipRel : null, downloadSize: zip ? zip.size : 0,
      order: typeof o.order === 'number' ? o.order : null,
      added, updated,
      released: (o.released && Date.parse(o.released)) || added || updated,
    });
    console.log(`  + ${title} v${meta.ModVersion || '?'}  ->  mods/${folder}/  (${zip ? Math.round(zip.size / 1024) + ' KB zip' : 'no zip'})`);
  }
  mods.sort((a, b) => (a.order ?? 1e9) - (b.order ?? 1e9) || b.updated - a.updated);
  const site = { title: config.title || 'CCStudios Mod Hub', tagline: config.tagline || '' };
  // One zip with every released mod, so everything can be installed in one go (extract into People Playground/Mods/).
  let bundle = null;
  const released = mods.filter((m) => m.status === 'Released' && m.download);
  if (released.length > 1) {
    try {
      const z = zipFiles(released.flatMap((m) => folderEntries(path.join(MODS_DIR, m.folder), m.folder)), path.join(DL_DIR, 'all-mods.zip'));
      bundle = { file: urlPath('downloads', 'all-mods.zip'), size: z.size, count: released.length };
      console.log(`  + all-mods.zip (${released.length} mods, ${Math.round(z.size / 1024)} KB)`);
    } catch (e) { warnings.push(`could not make all-mods.zip (${e.message})`); }
  }
  fs.writeFileSync(OUT, JSON.stringify({ generated: now, site, bundle, mods }, null, 2) + '\n');
  for (const w of warnings) console.warn('  ! ' + w);
  console.log(`mods.json: ${mods.length} mod${mods.length === 1 ? '' : 's'}`);
}

const TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8', '.json': 'application/json',
  '.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.gif': 'image/gif', '.webp': 'image/webp', '.svg': 'image/svg+xml', '.zip': 'application/zip', '.txt': 'text/plain; charset=utf-8', '.cs': 'text/plain; charset=utf-8' };

function serve(port) {
  const server = http.createServer((req, res) => {
    let rel;
    try { rel = decodeURIComponent(new URL(req.url, 'http://x').pathname); } catch { res.writeHead(400); res.end(); return; }
    let file = path.normalize(path.join(ROOT, rel));
    if (!file.startsWith(ROOT)) { res.writeHead(403); res.end(); return; }
    try { if (fs.statSync(file).isDirectory()) file = path.join(file, 'index.html'); } catch { /* 404 below */ }
    fs.stat(file, (err, st) => {
      if (err || !st.isFile()) { res.writeHead(404, { 'Content-Type': 'text/plain' }); res.end('Not found'); return; }
      res.writeHead(200, { 'Content-Type': TYPES[path.extname(file).toLowerCase()] || 'application/octet-stream', 'Cache-Control': 'no-cache' });
      fs.createReadStream(file).pipe(res);
    });
  });
  server.on('error', (e) => { if (e.code === 'EADDRINUSE') { console.log(`Port ${port} is busy, trying ${port + 1}...`); serve(port + 1); } else console.error(e); });
  server.listen(port, '127.0.0.1', () => {
    const url = `http://localhost:${port}/`;
    console.log(`\nPreview running at ${url}  (Ctrl+C to stop)`);
    if (!process.argv.includes('--no-open')) exec(process.platform === 'win32' ? `start "" "${url}"` : process.platform === 'darwin' ? `open "${url}"` : `xdg-open "${url}"`);
  });
}

console.log('Scanning mods/ ...');
build();
if (process.argv.includes('--serve')) serve(8080);
