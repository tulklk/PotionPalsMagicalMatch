// Derives a "closed" wizard hat from an extracted hat that is seen from below (e.g. VictoryCat_Hat_Main.png; the source
// sheet is never touched). The dark opening under the crown is removed column by column and everything under it (the
// front of the brim with its gold lip) slides up against the band: crown → band → a thick brim that curves down at the
// sides, the hat seen from the front as it is worn (no dark inside showing). The rig draws it over the top of the head.
// usage: node derive_hat_closed.js <hat.png> <out.png> [grow px, default 1]
const P = require('./png.js');
const [src, out] = process.argv.slice(2);
const GROW = +(process.argv[4] || 1);
const { W, H, img } = P.decode(src);
const lum = i => img[i] * 0.3 + img[i + 1] * 0.59 + img[i + 2] * 0.11;

// 1. the dark opening: flood fill from the lower middle (dark = luminance < 62 on opaque pixels)
const inside = new Uint8Array(W * H);
let seed = -1;
for (let y = Math.floor(H * 0.8); y > H * 0.5 && seed < 0; y--) {
  const i = y * W + (W >> 1);
  if (img[i * 4 + 3] > 200 && lum(i * 4) < 62) seed = i;
}
if (seed < 0) throw new Error('dark opening not found');
const stack = [seed]; inside[seed] = 1; let count = 0;
while (stack.length) {
  const i = stack.pop(); count++;
  const x = i % W, y = (i / W) | 0;
  for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
    const X = x + dx, Y = y + dy; if (X < 0 || Y < 0 || X >= W || Y >= H) continue;
    const j = Y * W + X; if (inside[j]) continue;
    if (img[j * 4 + 3] > 200 && lum(j * 4) < 62) { inside[j] = 1; stack.push(j); }
  }
}
// 2. grow the opening by GROW px vertically (its dark anti-aliased outline goes too)
const cut = Uint8Array.from(inside);
for (let g = 0; g < GROW; g++) {
  const prev = Uint8Array.from(cut);
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
    const i = y * W + x; if (prev[i]) continue;
    if ((y > 0 && prev[i - W]) || (y < H - 1 && prev[i + W])) cut[i] = 1;
  }
}
// the brim's own purple: sampled on the back of the brim, just above the opening in the middle column
const KEEP = +(process.env.KEEP || 0.4); // share of the opening's height kept as a solid brim (thickness)
let ring = [120, 50, 190];
{
  const x = W >> 1; let top = -1; for (let y = 0; y < H; y++) if (cut[y * W + x]) { top = y; break; }
  const acc = [0, 0, 0]; let n = 0;
  for (let y = Math.max(0, top - 5); y < top; y++) { const i = (y * W + x) * 4; if (img[i + 3] > 200 && img[i + 2] > img[i + 1]) { acc[0] += img[i]; acc[1] += img[i + 1]; acc[2] += img[i + 2]; n++; } }
  if (n) ring = acc.map(v => Math.round(v / n));
}
// the front lip's purple: just under the opening in the middle column
let lip = ring.map(v => Math.round(v * 0.85));
{
  const x = W >> 1; let bot = -1; for (let y = H - 1; y >= 0; y--) if (cut[y * W + x]) { bot = y; break; }
  const acc = [0, 0, 0]; let n = 0;
  for (let y = bot + 1; y < Math.min(H, bot + 4); y++) { const i = (y * W + x) * 4; if (img[i + 3] > 200) { acc[0] += img[i]; acc[1] += img[i + 1]; acc[2] += img[i + 2]; n++; } }
  if (n) lip = acc.map(v => Math.round(v / n));
}
// 3. per column: the top KEEP of the opening becomes solid brim (shaded darker downwards), the rest is dropped and
//    everything under it slides up
const o = Buffer.alloc(W * H * 4);
let maxH = 0;
for (let x = 0; x < W; x++) {
  let h = 0; for (let y = 0; y < H; y++) if (cut[y * W + x]) h++;
  const keep = Math.round(h * KEEP);
  let Y = 0, k = 0;
  for (let y = 0; y < H; y++) {
    const s = (y * W + x) * 4, d = (Y * W + x) * 4;
    if (cut[y * W + x]) {
      if (k >= keep) { k++; continue; }
      const u = k / Math.max(1, keep); k++;
      for (let c = 0; c < 3; c++) o[d + c] = Math.round(ring[c] + (lip[c] - ring[c]) * u);
      o[d + 3] = 255;
    } else img.copy(o, d, s, s + 4);
    if (o[d + 3] > 8) maxH = Math.max(maxH, Y + 1);
    Y++;
  }
}
// 3b. the front edge of the brim, across its whole width: one gentle curve (the middle at the collapsed lip, the tips
//     DROOP px lower) instead of the original sides that hook down, finished with a gold lip + a dark outline
const DROOP = +(process.env.DROOP || 6);
const opened = []; for (let x = 0; x < W; x++) { let h = 0; for (let y = 0; y < H; y++) if (cut[y * W + x]) { h = 1; break; } if (h) opened.push(x); }
if (opened.length) {
  const bottom = x => { for (let y = H - 1; y >= 0; y--) if (o[(y * W + x) * 4 + 3] > 128) return y; return -1; };
  const b = new Float32Array(W); for (let x = 0; x < W; x++) b[x] = bottom(x);
  // the brim's lip in the middle: median bottom of the central 40% of the opened columns
  const x0 = opened[0], x1 = opened[opened.length - 1], c0 = Math.round(x0 + (x1 - x0) * 0.3), c1 = Math.round(x0 + (x1 - x0) * 0.7);
  const mids = []; for (let x = c0; x <= c1; x++) if (b[x] >= 0) mids.push(b[x]); mids.sort((p, q) => p - q);
  const mid = mids[mids.length >> 1];
  let xa = 0, xb = W - 1; while (xa < W && b[xa] < 0) xa++; while (xb > 0 && b[xb] < 0) xb--;
  const LIP = [[253, 236, 130], [252, 210, 60], [246, 180, 36], [210, 122, 28]], LINE = [96, 20, 92];
  for (let x = xa; x <= xb; x++) {
    const u = (x - xa) / Math.max(1, xb - xa), end = mid + DROOP * (2 * u - 1) * (2 * u - 1);
    const top = (() => { for (let y = 0; y < H; y++) if (o[(y * W + x) * 4 + 3] > 128) return y; return H; })();
    if (top > end) { for (let y = 0; y < H; y++) o[(y * W + x) * 4 + 3] = 0; continue; } // nothing of the brim above the edge here
    const from = Math.max(0, Math.floor(b[x]));
    const base = (from * W + x) * 4;
    const fill = [o[base], o[base + 1], o[base + 2]];
    for (let y = 0; y < H; y++) {
      const d = (y * W + x) * 4;
      if (y > from && y <= end + 2) { o[d] = fill[0]; o[d + 1] = fill[1]; o[d + 2] = fill[2]; o[d + 3] = 255; }
      if (y < top) continue;
      // anti-aliased: k = distance (px) from the pixel's centre up to the edge; the lip colour is interpolated along k,
      // the last lip row and the outline get fractional coverage
      const k = end - (y + 0.5);
      if (k >= 4) continue;
      let c, a;
      if (k >= 0) { const t = Math.max(0, Math.min(3, 3 - k)), i0 = Math.floor(t), i1 = Math.min(3, i0 + 1), f = t - i0; c = LIP[i0].map((v, i) => v + (LIP[i1][i] - v) * f); a = 1; }
      else if (k >= -1) { c = LIP[3].map((v, i) => v + (LINE[i] - v) * (-k)); a = 1; }
      else if (k >= -2) { c = LINE; a = (2 + k) * 0.85; }
      else { o[d + 3] = 0; continue; }
      for (let i = 0; i < 3; i++) o[d + i] = Math.round(c[i]);
      o[d + 3] = Math.round(255 * a);
    }
  }
}
maxH = 0;
for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) if (o[(y * W + x) * 4 + 3] > 8) maxH = Math.max(maxH, y + 1);
// 4. trim the empty rows at the bottom (keep a 2 px margin)
const outH = Math.min(H, maxH + 2);
P.encode(out, W, outH, o.subarray(0, W * outH * 4));
console.log('closed hat ' + W + 'x' + outH + ' (opening ' + count + ' px removed) -> ' + out);
