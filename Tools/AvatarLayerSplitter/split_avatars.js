// Splits each animated profile avatar (a flat 512x512 tile: background + rim + character) into three layers on the same
// canvas, so only the character moves while the tile stays still:
//   <name>_Plate.png      static: the tile with the character removed and filled in from the background (push-pull)
//   <name>_Character.png  moving: the character cut out (+ a bleed under the rim, so a lifted body never shows a gap)
//   <name>_Rim.png        static, drawn over the character: the tile's rim (hides the character's cut edge at the border)
// The source sprites are only read, never modified. No dependencies (Python is not installed on this machine).
// usage: node split_avatars.js [--debug <dir>] [names...]
const fs = require('fs'), path = require('path');
const P = require('../WizardCatExtractor/png.js');
const ROOT = path.resolve(__dirname, '../..');
const SRC = path.join(ROOT, 'Assets/ThirdParty/PotionPals_Profile/Avatars');
const OUT = process.env.OUT || path.join(ROOT, 'Assets/_PotionPals/Art/Profile/AvatarLayers');

const args = process.argv.slice(2);
let debugDir = null; const only = [];
for (let i = 0; i < args.length; i++) { if (args[i] === '--debug') debugDir = args[++i]; else only.push(args[i]); }
// animated avatars (06..20); 01..05 are static in the catalog
const names = fs.readdirSync(SRC).filter(f => /^Avatar_(\d+)_.*\.png$/.test(f) && +f.match(/^Avatar_(\d+)/)[1] >= 6)
  .map(f => f.replace(/\.png$/, '')).filter(n => !only.length || only.some(o => n.includes(o)));

const RIM = 25;          // rim band width (px of 512): dark outline + light band + inner line (measured 21-24 px)
const STEP = 9;          // max per-channel step between neighbours while growing the background (smoothed image)
const BG_DIST = 95;      // max distance from the background colour model
const MIN_PART = 260;    // smaller detached character bits (sparkles, snowflakes) stay static with the background

for (const name of names) split(name);

function split(name) {
  const { W, H, img } = P.decode(path.join(SRC, name + '.png'));
  const N = W * H, A = i => img[i * 4 + 3];
  // ---------------- tile geometry: the rounded rectangle (mode of the row / column extents ignores overhangs)
  const mode = arr => { const m = new Map(); for (const v of arr) if (v >= 0) m.set(v, (m.get(v) || 0) + 1); return [...m].sort((a, b) => b[1] - a[1])[0][0]; };
  const Ls = [], Rs = [], Ts = [], Bs = [];
  for (let y = H * 0.3 | 0; y < H * 0.7; y++) { let l = -1, r = -1; for (let x = 0; x < W; x++) if (A(y * W + x) > 128) { if (l < 0) l = x; r = x; } Ls.push(l); Rs.push(r); }
  for (let x = W * 0.3 | 0; x < W * 0.7; x++) { let t = -1, b = -1; for (let y = 0; y < H; y++) if (A(y * W + x) > 128) { if (t < 0) t = y; b = y; } Ts.push(t); Bs.push(b); }
  const L = mode(Ls), R = mode(Rs), T = mode(Ts), B = mode(Bs);
  // corner radius: fitted on the bottom-left corner profile (the bottom corners never carry an overhang)
  const ind = []; for (let k = 1; k <= 70; k++) { const y = B - k; let x0 = -1; for (let x = L; x < L + 140; x++) if (A(y * W + x) > 128) { x0 = x - L; break; } ind.push(x0); }
  let rc = 40, best = 1e18;
  for (let r = 16; r <= 140; r++) { let e = 0; for (let k = 1; k <= 70; k++) { if (ind[k - 1] < 0) continue; const exp = k < r ? r - Math.sqrt(Math.max(0, r * r - (r - k) * (r - k))) : 0; e += (exp - ind[k - 1]) ** 2; } if (e < best) { best = e; rc = r; } }
  const cx = (L + R) / 2, cy = (T + B) / 2, hx = (R - L) / 2 + 0.5, hy = (B - T) / 2 + 0.5;
  const sdf = (x, y) => { const qx = Math.abs(x - cx) - (hx - rc), qy = Math.abs(y - cy) - (hy - rc); return Math.hypot(Math.max(qx, 0), Math.max(qy, 0)) + Math.min(Math.max(qx, qy), 0) - rc; };
  const D = new Float32Array(N); for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) D[y * W + x] = sdf(x, y);

  // ---------------- smoothed colours (3x3) for robust comparisons
  const sm = new Float32Array(N * 3);
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
    let r = 0, g = 0, b = 0, n = 0;
    for (let dy = -1; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) { const X = x + dx, Y = y + dy; if (X < 0 || Y < 0 || X >= W || Y >= H) continue; const j = (Y * W + X) * 4; if (img[j + 3] < 200) continue; r += img[j]; g += img[j + 1]; b += img[j + 2]; n++; }
    const i = y * W + x; if (n) { sm[i * 3] = r / n; sm[i * 3 + 1] = g / n; sm[i * 3 + 2] = b / n; }
  }
  const dist = (i, c) => Math.hypot(sm[i * 3] - c[0], sm[i * 3 + 1] - c[1], sm[i * 3 + 2] - c[2]);
  const median = list => { const r = list.map(i => sm[i * 3]).sort((a, b) => a - b), g = list.map(i => sm[i * 3 + 1]).sort((a, b) => a - b), b = list.map(i => sm[i * 3 + 2]).sort((a, b) => a - b), k = list.length >> 1; return [r[k], g[k], b[k]]; };

  // ---------------- rim: band inside the outline; a pixel is rim when it looks like the rim at that depth (per angular sector)
  const isRim = new Uint8Array(N);
  const SECT = 48, DEP = 10, bins = Array.from({ length: SECT * DEP }, () => []);
  const sect = i => { const x = i % W, y = i / W | 0; return Math.min(SECT - 1, ((Math.atan2(y - cy, x - cx) + Math.PI) / (2 * Math.PI) * SECT) | 0); };
  const dep = i => Math.min(DEP - 1, Math.max(0, (-D[i]) / RIM * DEP | 0));
  for (let i = 0; i < N; i++) if (A(i) > 200 && D[i] <= 0 && D[i] > -RIM) bins[sect(i) * DEP + dep(i)].push(i);
  // a sector's model also looks at its neighbours, so a hat covering one sector does not become "rim"
  const model = new Array(SECT * DEP);
  for (let s = 0; s < SECT; s++) for (let d = 0; d < DEP; d++) {
    let list = []; for (let k = -2; k <= 2; k++) list = list.concat(bins[((s + k + SECT) % SECT) * DEP + d]);
    model[s * DEP + d] = list.length ? median(list) : null;
  }
  for (let i = 0; i < N; i++) if (A(i) > 0 && D[i] <= 2.5 && D[i] > -RIM) { const m = model[sect(i) * DEP + dep(i)]; if (!m || A(i) < 200 || dist(i, m) < 70) isRim[i] = 1; }

  // ---------------- background: grown from the ring just inside the rim, through smooth colour steps
  const isBg = new Uint8Array(N), seeds = [];
  for (let i = 0; i < N; i++) if (A(i) > 200 && D[i] <= -RIM - 2 && D[i] > -RIM - 8) seeds.push(i);
  // the upper half of that ring is mostly background: its median is the background colour model
  const upper = seeds.filter(i => (i / W | 0) < cy);
  const bgc = median(upper.length > 50 ? upper : seeds);
  const q = [];
  for (const i of seeds) if (dist(i, bgc) < BG_DIST * 0.6) { isBg[i] = 1; q.push(i); }
  while (q.length) {
    const i = q.pop(), x = i % W, y = i / W | 0;
    for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
      const X = x + dx, Y = y + dy; if (X < 0 || Y < 0 || X >= W || Y >= H) continue;
      const j = Y * W + X; if (isBg[j] || A(j) < 200 || D[j] > -RIM + 1) continue;
      if (Math.abs(sm[j * 3] - sm[i * 3]) > STEP || Math.abs(sm[j * 3 + 1] - sm[i * 3 + 1]) > STEP || Math.abs(sm[j * 3 + 2] - sm[i * 3 + 2]) > STEP) continue;
      if (dist(j, bgc) > BG_DIST) continue;
      isBg[j] = 1; q.push(j);
    }
  }

  // ---------------- character = everything else that is visible (incl. the parts over / beyond the rim)
  let isChar = new Uint8Array(N);
  for (let i = 0; i < N; i++) if (A(i) > 0 && !isBg[i] && !isRim[i] && (D[i] <= -RIM + 1 || D[i] > 2.5 || (D[i] > -RIM && D[i] <= 0.5))) isChar[i] = 1;
  for (let i = 0; i < N; i++) if (isRim[i]) isChar[i] = 0;
  // character pixels inside the rim band: only the parts drawn over the border (connected to an overhang beyond it);
  // the rest of the band is the static rim (the tile border is drawn over the body where the body is cut)
  {
    const keep = new Uint8Array(N), st = [];
    // interior pixels always stay; band pixels only when they lead to an overhang (a hat / ear drawn over the border)
    for (let i = 0; i < N; i++) if (isChar[i] && D[i] > 2.5) { keep[i] = 1; st.push(i); }
    while (st.length) { const k = st.pop(), x = k % W, y = k / W | 0; for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) { const X = x + dx, Y = y + dy; if (X < 0 || Y < 0 || X >= W || Y >= H) continue; const j = Y * W + X; if (isChar[j] && !keep[j] && D[j] > -RIM) { keep[j] = 1; st.push(j); } } }
    for (let i = 0; i < N; i++) if (D[i] <= -RIM && isChar[i]) keep[i] = 1;
    for (let i = 0; i < N; i++) if (isChar[i] && !keep[i]) { isChar[i] = 0; if (D[i] > -RIM && D[i] <= 2.5) isRim[i] = 1; }
  }
  // small detached bits stay with the background (decor sparkles / snowflakes)
  const comp = new Int32Array(N).fill(-1); let nComp = 0;
  for (let i = 0; i < N; i++) {
    if (!isChar[i] || comp[i] >= 0) continue;
    const st = [i], members = [i]; comp[i] = nComp;
    while (st.length) { const k = st.pop(), x = k % W, y = k / W | 0; for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) { const X = x + dx, Y = y + dy; if (X < 0 || Y < 0 || X >= W || Y >= H) continue; const j = Y * W + X; if (isChar[j] && comp[j] < 0) { comp[j] = nComp; st.push(j); members.push(j); } } }
    if (members.length < MIN_PART) for (const k of members) isChar[k] = 0;
    nComp++;
  }
  // background pockets fully enclosed by the character move with it (they are tiny gaps between arms / ears)
  // (they were never reached from the ring, so they are simply "not bg": nothing to do)

  // ---------------- soft masks (1 px feather)
  const soft = m => { const o = new Float32Array(N); for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) { let s = 0, n = 0; for (let dy = -1; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) { const X = x + dx, Y = y + dy; if (X < 0 || Y < 0 || X >= W || Y >= H) continue; s += m[Y * W + X]; n++; } o[y * W + x] = s / n; } return o; };
  const charSoft = soft(isChar), rimSoft = soft(isRim);

  // ---------------- character layer (+ bleed under the rim: the body continues under the border)
  const ch = Buffer.alloc(N * 4);
  for (let i = 0; i < N; i++) { const a = Math.round(A(i) * Math.min(1, charSoft[i] * 1.6)); if (a > 0) { ch[i * 4] = img[i * 4]; ch[i * 4 + 1] = img[i * 4 + 1]; ch[i * 4 + 2] = img[i * 4 + 2]; ch[i * 4 + 3] = a; } }
  // bleed: every rim pixel of the lower half takes the colour of the character pixel just inside the rim along the inward
  // normal, so a body cut by the tile continues under the rim (never along it)
  const gx = (x, y) => sdf(x + 1, y) - sdf(x - 1, y), gy = (x, y) => sdf(x, y + 1) - sdf(x, y - 1);
  for (let i = 0; i < N; i++) {
    if (!isRim[i] || isChar[i]) continue;
    const x = i % W, y = i / W | 0; if (y < cy + (B - T) * 0.05) continue;
    let nx = -gx(x, y), ny = -gy(x, y); const l = Math.hypot(nx, ny) || 1; nx /= l; ny /= l;
    for (let t = 1; t <= RIM + 4; t++) {
      const X = Math.round(x + nx * t), Y = Math.round(y + ny * t); if (X < 0 || Y < 0 || X >= W || Y >= H) break;
      const j = Y * W + X; if (isRim[j]) continue;
      if (isChar[j]) { ch[i * 4] = img[j * 4]; ch[i * 4 + 1] = img[j * 4 + 1]; ch[i * 4 + 2] = img[j * 4 + 2]; ch[i * 4 + 3] = 255; }
      break;
    }
  }

  // ---------------- rim layer (static, over the character)
  const rim = Buffer.alloc(N * 4);
  for (let i = 0; i < N; i++) { const a = Math.round(A(i) * Math.min(1, rimSoft[i] * 1.6)); if (isRim[i] || rimSoft[i] > 0.34) { rim[i * 4] = img[i * 4]; rim[i * 4 + 1] = img[i * 4 + 1]; rim[i * 4 + 2] = img[i * 4 + 2]; rim[i * 4 + 3] = isRim[i] ? A(i) : a; } }

  // ---------------- plate: the tile without the character, holes filled by push-pull (smooth, follows the gradient)
  const known = new Uint8Array(N);
  for (let i = 0; i < N; i++) known[i] = A(i) > 200 && charSoft[i] === 0 && D[i] <= 2.5 ? 1 : 0;
  const fill = pushPull(img, known, W, H);
  const plate = Buffer.alloc(N * 4);
  for (let i = 0; i < N; i++) {
    const inside = D[i] <= 2.5;                  // the tile only (overhangs belong to the character)
    if (!inside || A(i) === 0) continue;
    const k = known[i];
    plate[i * 4] = k ? img[i * 4] : fill[i * 3]; plate[i * 4 + 1] = k ? img[i * 4 + 1] : fill[i * 3 + 1]; plate[i * 4 + 2] = k ? img[i * 4 + 2] : fill[i * 3 + 2];
    plate[i * 4 + 3] = A(i) > 200 ? 255 : A(i);
  }

  fs.mkdirSync(OUT, { recursive: true });
  P.encode(path.join(OUT, name + '_Plate.png'), W, H, plate);
  P.encode(path.join(OUT, name + '_Character.png'), W, H, ch);
  P.encode(path.join(OUT, name + '_Rim.png'), W, H, rim);
  let c = 0, b = 0, r = 0; for (let i = 0; i < N; i++) { c += isChar[i]; b += isBg[i]; r += isRim[i]; }
  console.log(name + ': tile ' + [L, T, R, B].join(',') + ' r' + rc + ', character ' + (c / N * 100).toFixed(1) + '%, background ' + (b / N * 100).toFixed(1) + '%, rim ' + (r / N * 100).toFixed(1) + '%');

  if (debugDir) {
    const dbg = Buffer.alloc(N * 4);
    for (let i = 0; i < N; i++) {
      const col = isChar[i] ? [img[i * 4], img[i * 4 + 1], img[i * 4 + 2]] : isBg[i] ? [255, 0, 255] : isRim[i] ? [255, 230, 0] : A(i) > 0 ? [0, 255, 255] : [30, 30, 30];
      dbg[i * 4] = col[0]; dbg[i * 4 + 1] = col[1]; dbg[i * 4 + 2] = col[2]; dbg[i * 4 + 3] = 255;
    }
    fs.mkdirSync(debugDir, { recursive: true });
    P.encode(path.join(debugDir, name + '_dbg.png'), W, H, dbg);
  }
}

/** Push-pull hole filling: averages known pixels down a pyramid, then fills unknown pixels from the coarser levels. */
function pushPull(img, known, W, H) {
  const levels = [];
  let w = W, h = H, col = new Float32Array(W * H * 3), wt = new Float32Array(W * H);
  for (let i = 0; i < W * H; i++) if (known[i]) { col[i * 3] = img[i * 4]; col[i * 3 + 1] = img[i * 4 + 1]; col[i * 3 + 2] = img[i * 4 + 2]; wt[i] = 1; }
  levels.push({ w, h, col, wt });
  while (w > 1 || h > 1) {
    const nw = Math.max(1, w >> 1), nh = Math.max(1, h >> 1), nc = new Float32Array(nw * nh * 3), nwt = new Float32Array(nw * nh);
    for (let y = 0; y < nh; y++) for (let x = 0; x < nw; x++) {
      let s0 = 0, s1 = 0, s2 = 0, sw = 0;
      for (let dy = 0; dy < 2; dy++) for (let dx = 0; dx < 2; dx++) { const X = Math.min(w - 1, x * 2 + dx), Y = Math.min(h - 1, y * 2 + dy), j = Y * w + X; const k = wt[j]; s0 += col[j * 3] * k; s1 += col[j * 3 + 1] * k; s2 += col[j * 3 + 2] * k; sw += k; }
      const i = y * nw + x; if (sw > 0) { nc[i * 3] = s0 / sw; nc[i * 3 + 1] = s1 / sw; nc[i * 3 + 2] = s2 / sw; } nwt[i] = Math.min(1, sw);
    }
    w = nw; h = nh; col = nc; wt = nwt; levels.push({ w, h, col, wt });
  }
  for (let l = levels.length - 2; l >= 0; l--) {
    const f = levels[l], c = levels[l + 1];
    for (let y = 0; y < f.h; y++) for (let x = 0; x < f.w; x++) {
      const i = y * f.w + x; const k = f.wt[i]; if (k >= 1) continue;
      // bilinear sample of the coarser level
      const fx = Math.min(c.w - 1, Math.max(0, (x + 0.5) / 2 - 0.5)), fy = Math.min(c.h - 1, Math.max(0, (y + 0.5) / 2 - 0.5));
      const x0 = fx | 0, y0 = fy | 0, x1 = Math.min(c.w - 1, x0 + 1), y1 = Math.min(c.h - 1, y0 + 1), ax = fx - x0, ay = fy - y0;
      for (let ch = 0; ch < 3; ch++) {
        const v = (c.col[(y0 * c.w + x0) * 3 + ch] * (1 - ax) + c.col[(y0 * c.w + x1) * 3 + ch] * ax) * (1 - ay) + (c.col[(y1 * c.w + x0) * 3 + ch] * (1 - ax) + c.col[(y1 * c.w + x1) * 3 + ch] * ax) * ay;
        f.col[i * 3 + ch] = f.col[i * 3 + ch] * k + v * (1 - k);
      }
      f.wt[i] = 1;
    }
  }
  return levels[0].col;
}
