// tiny PNG RGBA8 decode / encode (no deps)
const fs=require('fs'),zlib=require('zlib');
function decode(path){const b=fs.readFileSync(path);const W=b.readUInt32BE(16),H=b.readUInt32BE(20);let p=8,idat=[];while(p<b.length){const len=b.readUInt32BE(p),t=b.toString('ascii',p+4,p+8);if(t==='IDAT')idat.push(b.slice(p+8,p+8+len));p+=12+len;}
 const ct=b[25],bpp=ct===2?3:4;const raw=zlib.inflateSync(Buffer.concat(idat)),stride=W*bpp,img=Buffer.alloc(H*stride);
 for(let y=0;y<H;y++){const f=raw[y*(stride+1)],o=y*(stride+1)+1;for(let x=0;x<stride;x++){const a=x>=bpp?img[y*stride+x-bpp]:0,up=y>0?img[(y-1)*stride+x]:0,c=(x>=bpp&&y>0)?img[(y-1)*stride+x-bpp]:0;let v=raw[o+x];if(f===1)v+=a;else if(f===2)v+=up;else if(f===3)v+=(a+up)>>1;else if(f===4){const pp=a+up-c,pa=Math.abs(pp-a),pb=Math.abs(pp-up),pc=Math.abs(pp-c);v+=(pa<=pb&&pa<=pc)?a:(pb<=pc?up:c);}img[y*stride+x]=v&255;}}
 if(bpp===4)return {W,H,img};const rgba=Buffer.alloc(W*H*4);for(let i=0;i<W*H;i++){rgba[i*4]=img[i*3];rgba[i*4+1]=img[i*3+1];rgba[i*4+2]=img[i*3+2];rgba[i*4+3]=255;}return {W,H,img:rgba};}
const T=[];for(let n=0;n<256;n++){let c=n;for(let k=0;k<8;k++)c=c&1?0xedb88320^(c>>>1):c>>>1;T[n]=c>>>0;}
const crc=buf=>{let r=0xffffffff;for(const x of buf)r=T[(r^x)&255]^(r>>>8);return (r^0xffffffff)>>>0;};
const chunk=(t,d)=>{const l=Buffer.alloc(4);l.writeUInt32BE(d.length);const td=Buffer.concat([Buffer.from(t),d]);const c=Buffer.alloc(4);c.writeUInt32BE(crc(td));return Buffer.concat([l,td,c]);};
function encode(path,W,H,img){const rows=Buffer.alloc(H*(W*4+1));for(let y=0;y<H;y++){rows[y*(W*4+1)]=0;img.copy(rows,y*(W*4+1)+1,y*W*4,(y+1)*W*4);}
 const ih=Buffer.alloc(13);ih.writeUInt32BE(W,0);ih.writeUInt32BE(H,4);ih[8]=8;ih[9]=6;
 fs.writeFileSync(path,Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),chunk('IHDR',ih),chunk('IDAT',zlib.deflateSync(rows,{level:9})),chunk('IEND',Buffer.alloc(0))]));}
module.exports={decode,encode};
