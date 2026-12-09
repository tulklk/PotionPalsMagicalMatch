// Derives Cat_Hat_Front.png from Cat_Hat_Main.png (an extracted part; the source sheet is never touched).
// Cat_Hat_Main is seen slightly from below: its lower half is the dark inside of the hat (the opening the head goes into).
// The rig draws this sprite (the same canvas) in front of the head: the crown, band, back brim and the upper part of the
// dark opening stay (they hide the top of the head and the ears), the lower part of the opening and the front lip are cut
// along the opening's ellipse, so the forehead and the face show: the head is inside the hat instead of the hat covering the face.
// usage: node derive_hat_front.js [<Cat_Hat_Main.png> <out.png>]
// Victory cat: KEEP=0.6 node derive_hat_front.js Assets/_PotionPals/Art/VictoryCat/Character/Hat/VictoryCat_Hat_Main.png \
//              Assets/_PotionPals/Art/VictoryCat/Character/Hat/VictoryCat_Hat_Front.png
const path = require('path');
const P = require('./png.js');
const HAT = path.resolve(__dirname, '../../Assets/_PotionPals/Art/WizardCat/Characters/Hat');
const src = process.argv[2] || path.join(HAT, 'Cat_Hat_Main.png');
const out = process.argv[3] || path.join(HAT, 'Cat_Hat_Front.png');
const { W, H, img } = P.decode(src);
const lum = i => img[i] * 0.3 + img[i + 1] * 0.59 + img[i + 2] * 0.11;

// 1. flood fill the dark opening from its centre (lower part of the hat), dark = luminance < 62 on opaque pixels
const inside = new Uint8Array(W * H);
let seed = -1;
for (let y = Math.floor(H * 0.8); y > H * 0.6 && seed < 0; y--) {
  const i = y * W + (W >> 1);
  if (img[i * 4 + 3] > 200 && lum(i * 4) < 62) seed = i;
}
if (seed < 0) throw new Error('dark opening not found: the hat sprite changed');
const stack = [seed]; inside[seed] = 1; let count = 0, minY = H, maxY = 0, minX = W, maxX = 0;
while (stack.length) {
  const i = stack.pop(); count++;
  const x = i % W, y = (i / W) | 0;
  minX = Math.min(minX, x); maxX = Math.max(maxX, x); minY = Math.min(minY, y); maxY = Math.max(maxY, y);
  for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
    const X = x + dx, Y = y + dy; if (X < 0 || Y < 0 || X >= W || Y >= H) continue;
    const j = Y * W + X; if (inside[j]) continue;
    if (img[j * 4 + 3] > 200 && lum(j * 4) < 62) { inside[j] = 1; stack.push(j); }
  }
}
// guard: the opening is the lower part of the hat, never the crown
if (minY < H * 0.5 || count < W * H * 0.08) throw new Error('unexpected opening ' + JSON.stringify({ minX, maxX, minY, maxY, count }));

// 2. per column of the opening: its top / bottom. The cut follows the opening's ellipse at KEEP of its height from the top:
//    above the cut the dark inside stays (the shadow inside the hat, over the top of the head and the ears), below it the
//    hat is removed (the lower part of the opening and the front lip), so the forehead and the face show
const KEEP = +(process.env.KEEP || 0.6), FEATHER = 2.5;
const top = new Float32Array(W).fill(-1), bot = new Float32Array(W).fill(-1);
for (let x = 0; x < W; x++) for (let y = 0; y < H; y++) if (inside[y * W + x]) { if (top[x] < 0) top[x] = y; bot[x] = y; }
const cut = new Float32Array(W).fill(-1);
for (let x = 0; x < W; x++) if (top[x] >= 0) cut[x] = top[x] + KEEP * (bot[x] - top[x]);
// smooth the cut line (the opening's outline is anti-aliased)
const sm = Float32Array.from(cut);
for (let x = 0; x < W; x++) { if (cut[x] < 0) continue; let s = 0, n = 0; for (let k = -4; k <= 4; k++) { const X = x + k; if (X >= 0 && X < W && cut[X] >= 0) { s += cut[X]; n++; } } sm[x] = s / n; }
const o = Buffer.from(img);
for (let x = 0; x < W; x++) {
  if (sm[x] < 0) continue;
  for (let y = 0; y < H; y++) {
    const k = Math.min(1, Math.max(0, (y - sm[x]) / FEATHER + 0.5)); // 0 above the cut, 1 below
    const i = (y * W + x) * 4; o[i + 3] = Math.round(img[i + 3] * (1 - k));
  }
}
P.encode(out, W, H, o);
console.log('Cat_Hat_Front ' + W + 'x' + H + ', opening x ' + minX + '..' + maxX + ', y ' + minY + '..' + maxY + ' (' + count + ' px) -> ' + out);
