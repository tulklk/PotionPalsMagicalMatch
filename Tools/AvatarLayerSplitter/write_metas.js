// Writes Unity .meta files for the generated avatar layers (only when missing: an existing GUID is never changed).
// Import settings copy the source avatars: single sprite, no mipmaps, 512 max, ASTC on Android.
const fs = require('fs'), path = require('path'), crypto = require('crypto');
const ROOT = path.resolve(__dirname, '../..');
const OUT = path.join(ROOT, 'Assets/_PotionPals/Art/Profile/AvatarLayers');
const folderMeta = dir => { const m = dir + '.meta'; if (!fs.existsSync(m)) fs.writeFileSync(m, 'fileFormatVersion: 2\nguid: ' + crypto.randomBytes(16).toString('hex') + '\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'); };
folderMeta(path.dirname(OUT)); folderMeta(OUT);
const plat = (target, size, fmt, comp, over) => `  - serializedVersion: 4
    buildTarget: ${target}
    maxTextureSize: ${size}
    resizeAlgorithm: 0
    textureFormat: ${fmt}
    textureCompression: ${comp}
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: ${over}
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
`;
let n = 0;
for (const f of fs.readdirSync(OUT).filter(f => f.endsWith('.png'))) {
  const meta = path.join(OUT, f + '.meta'); if (fs.existsSync(meta)) continue;
  fs.writeFileSync(meta, `fileFormatVersion: 2
guid: ${crypto.randomBytes(16).toString('hex')}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 1
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {x: 0.5, y: 0.5}
  spritePixelsToUnits: 100
  spriteBorder: {x: 0, y: 0, z: 0, w: 0}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: 8
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
${plat('DefaultTexturePlatform', 512, -1, 2, 0)}${plat('Standalone', 2048, -1, 1, 0)}${plat('Android', 512, 48, 1, 1)}  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData: 
    physicsShape: []
    bones: []
    spriteID: ${crypto.randomBytes(8).toString('hex')}0800000000000000
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomMetadata:
      entries: []
    nameFileIdTable: {}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
`);
  n++;
}
console.log('metas written: ' + n);
