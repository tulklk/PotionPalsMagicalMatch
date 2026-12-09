// Wizard Cat part extractor (Node ≥ 18, no dependencies).
//   node Tools/WizardCatExtractor/extract_parts.js [manifest.json]   (run from the Unity project root; default parts.json)
//   Manifests: parts.json (Daily Magic Streak sheet), victory_parts.json (Win Panel sheet).
//   Per part (optional): "th" alpha threshold of its labelling (default the manifest's), "rim" px of soft edge kept around
//   the mask (default 2; VFX use a wide rim to keep their glow), "clip" [x0,y0,x1,y1] keeps only pixels inside a rectangle
//   (two parts drawn touching each other), "cutRight" fraction (body tail stub), "head" (normalised face canvas).
//
// The source sheet packs ~130 parts of different sizes at irregular positions, so a grid cut is impossible.
// 1. Label 8-connected components of alpha > threshold (the transparent background separates every part; the group
//    titles are their own components and are simply never listed).
// 2. Each manifest entry keeps ONLY the pixels of its listed components (+ their anti-aliased rim), so neighbours that
//    sit inside the bounding box are never copied. The box in the manifest must match the labelled bounds (guard).
// 3. Clean-up: faint haze (alpha ≤ 10) removed; solid alpha (the sheet tops out at ~251) remapped to 255; for character
//    / prop parts the colour of semi-transparent edge pixels is taken from the nearest solid pixels (the sheet's
//    coloured backdrop sits under them → no tinted fringe). VFX keep their glow untouched.
// 4. The 12 head expressions are resampled to one width and placed on one canvas with the chin at the same point, so a
//    face swap never jumps (scale factors are reported; the smaller rows are enlarged ≤ 1.19×).
// 5. Writes PNGs, a contact sheet and a CSV of source rectangles next to the art.
const fs = require('fs'), path = require('path');
const P = require('./png.js');
const MANIFEST = process.argv[2] ? path.resolve(process.argv[2]) : path.join(__dirname, 'parts.json');
const M = JSON.parse(fs.readFileSync(MANIFEST, 'utf8'));
const PREFIX = M.prefix || 'WizardCat';
const { W, H, img } = P.decode(M.source);
const TH = M.alphaThreshold;

// ---------------------------------------------------------------- labelling
const labellings = {};
function labelling(th) {
  if (labellings[th]) return labellings[th];
  const TH = th;
  const lab = new Int32Array(W * H).fill(-1); const comps = [];
for (let s = 0; s < W * H; s++) {
  if (lab[s] >= 0 || img[s * 4 + 3] <= TH) continue;
  const id = comps.length; let x0 = 1e9, y0 = 1e9, x1 = -1, y1 = -1; const st = [s]; lab[s] = id;
  while (st.length) {
    const q = st.pop(), x = q % W, y = (q - x) / W;
    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
    for (let dy = -1; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) {
      const nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
      const r = ny * W + nx; if (lab[r] < 0 && img[r * 4 + 3] > TH) { lab[r] = id; st.push(r); }
    }
  }
  comps.push({ id, x0, y0, x1, y1 });
}
  return (labellings[th] = { lab, comps });
}

// ---------------------------------------------------------------- one part
function cut(part) {
  const { lab, comps } = labelling(part.th || TH);
  const ids = new Set(part.ids);
  let [bx0, by0, bx1, by1] = part.box;
  // guard: the union of the listed components must be exactly the manifest box
  let ux0 = 1e9, uy0 = 1e9, ux1 = -1, uy1 = -1;
  for (const id of part.ids) { const c = comps[id]; if (!c) throw new Error(part.name + ': no component ' + id); ux0 = Math.min(ux0, c.x0); uy0 = Math.min(uy0, c.y0); ux1 = Math.max(ux1, c.x1); uy1 = Math.max(uy1, c.y1); }
  if (ux0 !== bx0 || uy0 !== by0 || ux1 !== bx1 || uy1 !== by1) throw new Error(`${part.name}: source changed (labelled ${ux0},${uy0}-${ux1},${uy1} ≠ manifest ${part.box})`);
  const R = part.rim || 2, PAD = Math.max(4, R + 2); // rim of soft / anti-aliased pixels kept around the mask; padding
  const x0 = Math.max(0, bx0 - PAD), y0 = Math.max(0, by0 - PAD), x1 = Math.min(W - 1, bx1 + PAD), y1 = Math.min(H - 1, by1 + PAD);
  const w = x1 - x0 + 1, h = y1 - y0 + 1;
  const keep = new Uint8Array(w * h);
  const clip = part.clip; // [x0,y0,x1,y1] in source pixels: only this part of the components (two parts drawn touching)
  const inClip = (sx, sy) => !clip || (sx >= clip[0] && sy >= clip[1] && sx <= clip[2] && sy <= clip[3]);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) if (ids.has(lab[(y0 + y) * W + x0 + x]) && inClip(x0 + x, y0 + y)) keep[y * w + x] = 2;
  // rim: unlabelled low-alpha pixels touching the part (its anti-aliasing), never pixels of another component
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    if (keep[y * w + x] || !inClip(x0 + x, y0 + y)) continue; const L = lab[(y0 + y) * W + x0 + x]; if (L >= 0) continue;
    let near = false;
    for (let dy = -R; dy <= R && !near; dy++) for (let dx = -R; dx <= R; dx++) { const nx = x + dx, ny = y + dy; if (nx >= 0 && ny >= 0 && nx < w && ny < h && keep[ny * w + nx] === 2) { near = true; break; } }
    if (near) keep[y * w + x] = 1;
  }
  const out = Buffer.alloc(w * h * 4);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    if (!keep[y * w + x]) continue;
    const si = ((y0 + y) * W + x0 + x) * 4, di = (y * w + x) * 4;
    let a = img[si + 3]; if (a <= 10) continue;
    a = Math.min(255, Math.round(a * 255 / 251));
    out[di] = img[si]; out[di + 1] = img[si + 1]; out[di + 2] = img[si + 2]; out[di + 3] = a;
  }
  if (!part.fx && !part.reference) decontaminate(out, w, h);
  let res = { w, h, px: out, src: [x0, y0, w, h] };
  if (part.cutRight) res = cutRight(res, part.cutRight);
  else if (part.clip || R > 2) res = trim(res);
  if (part.head) res = normaliseHead(res);
  return res;
}

/** Semi-transparent edge pixels take the average colour of solid pixels within 3 px (removes the backdrop tint). */
function decontaminate(px, w, h) {
  const src = Buffer.from(px);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const i = (y * w + x) * 4, a = src[i + 3]; if (a === 0 || a >= 230) continue;
    let r = 0, g = 0, b = 0, n = 0;
    for (let dy = -3; dy <= 3; dy++) for (let dx = -3; dx <= 3; dx++) {
      const nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
      const j = (ny * w + nx) * 4; if (src[j + 3] >= 240) { r += src[j]; g += src[j + 1]; b += src[j + 2]; n++; }
    }
    if (n) { px[i] = Math.round(r / n); px[i + 1] = Math.round(g / n); px[i + 2] = Math.round(b / n); }
  }
}

/** Removes everything right of a fraction of the width with a soft 6 px fade (the body's built-in tail stub). */
function cutRight(r, frac) {
  const cx = Math.round(r.w * frac), out = Buffer.from(r.px);
  for (let y = 0; y < r.h; y++) for (let x = cx - 6; x < r.w; x++) { if (x < 0) continue; const i = (y * r.w + x) * 4; const k = x >= cx ? 0 : (cx - x) / 6; out[i + 3] = Math.round(out[i + 3] * k); }
  return trim({ ...r, px: out });
}

function trim(r) {
  let x0 = r.w, y0 = r.h, x1 = -1, y1 = -1;
  for (let y = 0; y < r.h; y++) for (let x = 0; x < r.w; x++) if (r.px[(y * r.w + x) * 4 + 3] > 0) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
  x0 = Math.max(0, x0 - 4); y0 = Math.max(0, y0 - 4); x1 = Math.min(r.w - 1, x1 + 4); y1 = Math.min(r.h - 1, y1 + 4);
  const w = x1 - x0 + 1, h = y1 - y0 + 1, out = Buffer.alloc(w * h * 4);
  for (let y = 0; y < h; y++) r.px.copy(out, y * w * 4, ((y0 + y) * r.w + x0) * 4, ((y0 + y) * r.w + x1 + 1) * 4);
  return { ...r, w, h, px: out };
}

/** Bilinear resample in premultiplied alpha (no dark / light fringes). */
function resample(r, nw, nh) {
  const out = Buffer.alloc(nw * nh * 4);
  const at = (x, y, c) => { x = Math.max(0, Math.min(r.w - 1, x)); y = Math.max(0, Math.min(r.h - 1, y)); const i = (y * r.w + x) * 4; const a = r.px[i + 3] / 255; return c === 3 ? r.px[i + 3] : r.px[i + c] * a; };
  for (let y = 0; y < nh; y++) for (let x = 0; x < nw; x++) {
    const fx = (x + 0.5) * r.w / nw - 0.5, fy = (y + 0.5) * r.h / nh - 0.5, ix = Math.floor(fx), iy = Math.floor(fy), tx = fx - ix, ty = fy - iy;
    const v = [0, 0, 0, 0];
    for (let c = 0; c < 4; c++) v[c] = (at(ix, iy, c) * (1 - tx) + at(ix + 1, iy, c) * tx) * (1 - ty) + (at(ix, iy + 1, c) * (1 - tx) + at(ix + 1, iy + 1, c) * tx) * ty;
    const o = (y * nw + x) * 4, a = v[3];
    out[o + 3] = Math.round(a);
    if (a > 0) for (let c = 0; c < 3; c++) out[o + c] = Math.max(0, Math.min(255, Math.round(v[c] / (a / 255))));
  }
  return out;
}

const headScale = {};
/** All faces: same width, centred, chin bottomPad px above the canvas bottom → identical pivot / attachment for every swap. */
function normaliseHead(r) {
  const t = trim(r); const [CW, CH] = M.heads.canvas; const s = M.heads.width / (t.w - 8);
  const nw = Math.round(t.w * s), nh = Math.round(t.h * s);
  const px = resample(t, nw, nh), out = Buffer.alloc(CW * CH * 4);
  const ox = Math.round((CW - nw) / 2), oy = CH - M.heads.bottomPad - nh + 4;
  for (let y = 0; y < nh; y++) for (let x = 0; x < nw; x++) {
    const X = ox + x, Y = oy + y; if (X < 0 || Y < 0 || X >= CW || Y >= CH) continue;
    px.copy(out, (Y * CW + X) * 4, (y * nw + x) * 4, (y * nw + x) * 4 + 4);
  }
  return { ...r, w: CW, h: CH, px: out, scale: s };
}

// ---------------------------------------------------------------- run
const csv = ['name,folder,source_x,source_y,source_w,source_h,output_w,output_h,head_scale'];
const results = [];
for (const part of M.parts) {
  const r = cut(part);
  const dir = path.join(M.output, part.dir);
  fs.mkdirSync(dir, { recursive: true });
  P.encode(path.join(dir, part.name + '.png'), r.w, r.h, r.px);
  csv.push([part.name, part.dir, ...r.src, r.w, r.h, r.scale ? r.scale.toFixed(3) : ''].join(','));
  results.push({ part, r });
}
fs.writeFileSync(path.join(M.output, PREFIX + '_SourceRects.csv'), csv.join('\n') + '\n');

// contact sheet: every part on a dark checker, 10 per row
const cell = 150, cols = 10, rows = Math.ceil(results.length / cols), SW = cols * cell, SH = rows * cell, sheet = Buffer.alloc(SW * SH * 4);
for (let i = 0; i < SW * SH; i++) { const cx = Math.floor((i % SW) / cell), cy = Math.floor(Math.floor(i / SW) / cell); const v = (cx + cy) % 2 ? 40 : 30; sheet[i * 4] = v; sheet[i * 4 + 1] = v - 12; sheet[i * 4 + 2] = v + 20; sheet[i * 4 + 3] = 255; }
results.forEach(({ r }, k) => {
  const s = Math.min(1, (cell - 10) / r.w, (cell - 10) / r.h), w = Math.round(r.w * s), h = Math.round(r.h * s);
  const ox = (k % cols) * cell + ((cell - w) >> 1), oy = Math.floor(k / cols) * cell + ((cell - h) >> 1);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const si = (Math.min(r.h - 1, Math.floor(y / s)) * r.w + Math.min(r.w - 1, Math.floor(x / s))) * 4, a = r.px[si + 3] / 255, di = ((oy + y) * SW + ox + x) * 4;
    for (let c = 0; c < 3; c++) sheet[di + c] = Math.round(r.px[si + c] * a + sheet[di + c] * (1 - a));
  }
});
fs.mkdirSync(path.join(M.output, 'Source'), { recursive: true });
P.encode(path.join(M.output, 'Source', PREFIX + '_ContactSheet.png'), SW, SH, sheet);
console.log(`extracted ${results.length} sprites → ${M.output} (contact sheet + ${PREFIX}_SourceRects.csv)`);
const hs = results.filter(x => x.r.scale).map(x => x.part.name.replace(/^.*_Head_/, '') + ' ×' + x.r.scale.toFixed(3));
console.log('head scales: ' + hs.join(', '));
