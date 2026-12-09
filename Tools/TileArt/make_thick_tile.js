// Thicker tile: derives T_TileBase_Thick.png from the production Tile_Base.png (read only).
// The whole tile is squashed a little from the top, then its own silhouette is extruded downwards in two stacked slabs,
// so the side reads as three layers getting darker towards the bottom:
//   layer 1 = the tile's own orange edge (unchanged colour), layer 2 = a darker slab, layer 3 = the thickest, darkest slab
// (a thin light line opens each slab, a dark lip outlines the bottom). The canvas and the opaque bounds are unchanged, so
// the board pitch, the hitbox and the tray layout stay valid.
// usage: node make_thick_tile.js [extraThicknessPx] [layer2Px]
const fs = require('fs'), path = require('path');
const P = require('../WizardCatExtractor/png.js');
const ROOT = path.resolve(__dirname, '../..');
const SRC = path.join(ROOT, 'Assets/ThirdParty/PotionPals_Production_Assets/Tile/Tile_Base.png');
const OUT = process.env.OUT || path.join(ROOT, 'Assets/_PotionPals/Art/Tiles/T_TileBase_Thick.png');

const { W, H, img } = P.decode(SRC);
const TOP = 37, BOTTOM = 477;                  // opaque rows of Tile_Base (512)
const D = +(process.argv[2] || 42);            // extra side thickness in px (layers 2 + 3)
const L2 = +(process.argv[3] || 15);           // layer 2 thickness; layer 3 takes the rest (thicker)
const s = (BOTTOM - TOP) / (BOTTOM - TOP - D); // vertical squash of the original tile

// squashed copy (rows TOP..BOTTOM-D), bilinear in y
const sq = Buffer.alloc(W * H * 4);
for (let y = TOP; y < BOTTOM - D; y++) {
  const ys = TOP + (y - TOP) * s, y0 = Math.floor(ys), y1 = Math.min(H - 1, y0 + 1), t = ys - y0;
  for (let x = 0; x < W; x++) for (let c = 0; c < 4; c++) sq[(y * W + x) * 4 + c] = Math.round(img[(y0 * W + x) * 4 + c] * (1 - t) + img[(y1 * W + x) * 4 + c] * t);
}
const A = (x, y) => x >= 0 && y >= 0 && x < W && y < H ? sq[(y * W + x) * 4 + 3] / 255 : 0;

// extrusion: the silhouette shifted down by 1..D (coverage + how far below the face this pixel is)
const ext = new Float32Array(W * H), depth = new Float32Array(W * H);
for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
  let a = 0, k0 = -1;
  for (let k = 1; k <= D; k++) { const v = A(x, y - k); if (v > a) a = v; if (v > 0.5 && k0 < 0) k0 = k; }
  ext[y * W + x] = a; depth[y * W + x] = k0 < 0 ? D : k0;
}
const E = (x, y) => x >= 0 && y >= 0 && x < W && y < H ? ext[y * W + x] : 0;
const LAYER2 = [188, 110, 66], LAYER3 = [150, 78, 42], LIP = [104, 50, 26]; // layer 1 (the edge) is ~[216,139,93]
const lighten = (c, k) => c.map(v => Math.min(255, v + (255 - v) * k));

const o = Buffer.alloc(W * H * 4);
for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
  const i = y * W + x, al = ext[i];
  let side = [0, 0, 0];
  if (al > 0) {
    const k = depth[i];                                                    // 1 right under the tile's own edge … D at the bottom
    const inL2 = k <= L2, k0 = inL2 ? k : k - L2, len = inL2 ? L2 : D - L2;
    side = (inL2 ? LAYER2 : LAYER3).map(v => v * (1 - 0.06 * (k0 / len)));   // each slab a touch darker towards its bottom
    if (k0 <= 2) side = lighten(side, 0.22 - 0.07 * (k0 - 1));              // thin light line opening each slab
    const edge = Math.max(1 - E(x, y + 2), 1 - Math.min(E(x - 2, y), E(x + 2, y))); // outline of the side → dark lip
    side = side.map((v, c) => v + (LIP[c] - v) * Math.min(1, edge * (inL2 ? 0.5 : 0.85)));
  }
  const ta = sq[i * 4 + 3] / 255, outA = ta + al * (1 - ta);
  if (outA <= 0) continue;
  for (let c = 0; c < 3; c++) o[i * 4 + c] = Math.round((sq[i * 4 + c] * ta + side[c] * al * (1 - ta)) / outA);
  o[i * 4 + 3] = Math.round(outA * 255);
}
fs.mkdirSync(path.dirname(OUT), { recursive: true });
P.encode(OUT, W, H, o);
console.log('T_TileBase_Thick: tile squashed x' + (1 / s).toFixed(3) + ', layers 2 + 3: ' + L2 + ' + ' + (D - L2) + ' px -> ' + OUT);
