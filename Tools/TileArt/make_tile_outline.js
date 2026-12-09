// Tutorial tile outline: derives T_TileOutline_Glow.png from the tile's own silhouette (T_TileBase_Thick.png, read only).
// Same 512 canvas as the tile, so an Image the size of the tile rect lays the outline exactly on the tile's edge: the same
// rounded corners and the thick 3-layer bottom. A thin bright band hugs the edge (a few px inside, a few outside) with a
// soft glow fading outwards; the inside is transparent (the tile shows through).
// usage: node make_tile_outline.js [bandOutPx] [glowPx]
const path = require('path');
const P = require('../WizardCatExtractor/png.js');
const ROOT = path.resolve(__dirname, '../..');
const SRC = path.join(ROOT, 'Assets/_PotionPals/Art/Tiles/T_TileBase_Thick.png');
const OUT = process.env.OUT || path.join(ROOT, 'Assets/_PotionPals/Art/Tiles/T_TileOutline_Glow.png');
const BAND_IN = 6;                               // px of the band inside the tile's edge
const BAND_OUT = +(process.argv[2] || 6);        // px of the band outside the edge
const GLOW = +(process.argv[3] || 16);           // soft glow beyond the band
const FADE_IN = 5;                               // soft inner edge of the band

const { W, H, img } = P.decode(SRC);
const inside = new Uint8Array(W * H);
for (let i = 0; i < W * H; i++) inside[i] = img[i * 4 + 3] > 128 ? 1 : 0;

// two-pass chamfer distance (3-4 weights / 3 ≈ Euclidean px) to the nearest pixel of the other side
function dist(target) {
  const INF = 1e9, d = new Float64Array(W * H);
  for (let i = 0; i < W * H; i++) d[i] = inside[i] === target ? 0 : INF;
  const a = 1, b = Math.SQRT2;
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
    const i = y * W + x; let v = d[i];
    if (x > 0) v = Math.min(v, d[i - 1] + a);
    if (y > 0) { v = Math.min(v, d[i - W] + a); if (x > 0) v = Math.min(v, d[i - W - 1] + b); if (x < W - 1) v = Math.min(v, d[i - W + 1] + b); }
    d[i] = v;
  }
  for (let y = H - 1; y >= 0; y--) for (let x = W - 1; x >= 0; x--) {
    const i = y * W + x; let v = d[i];
    if (x < W - 1) v = Math.min(v, d[i + 1] + a);
    if (y < H - 1) { v = Math.min(v, d[i + W] + a); if (x < W - 1) v = Math.min(v, d[i + W + 1] + b); if (x > 0) v = Math.min(v, d[i + W - 1] + b); }
    d[i] = v;
  }
  return d;
}
const toInside = dist(1), toOutside = dist(0);
const CORE = [255, 240, 170], RIM = [255, 196, 70];
const o = Buffer.alloc(W * H * 4);
for (let i = 0; i < W * H; i++) {
  const s = inside[i] ? -(toOutside[i] - 0.5) : toInside[i] - 0.5; // signed distance to the edge, + outside
  let a = 0, t = 0;
  if (s >= -BAND_IN && s <= BAND_OUT) { a = 1; t = Math.abs(s) / Math.max(BAND_IN, BAND_OUT); }
  else if (s > BAND_OUT && s <= BAND_OUT + GLOW) { const u = (s - BAND_OUT) / GLOW; a = 0.8 * Math.pow(1 - u, 1.8); t = 1; }
  else if (s < -BAND_IN && s >= -BAND_IN - FADE_IN) { a = (s + BAND_IN + FADE_IN) / FADE_IN; t = 1; }
  if (a <= 0) continue;
  for (let c = 0; c < 3; c++) o[i * 4 + c] = Math.round(CORE[c] + (RIM[c] - CORE[c]) * t);
  o[i * 4 + 3] = Math.round(255 * Math.min(1, a));
}
P.encode(OUT, W, H, o);
console.log('tile outline ' + W + 'x' + H + ' (band -' + BAND_IN + '..+' + BAND_OUT + ' px, glow ' + GLOW + ' px) -> ' + OUT);
