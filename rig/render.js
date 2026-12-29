// Rebuild the hand-drawn atlas. All coordinates and pivots use the same 64 px/unit grid.
'use strict'
const fs=require('fs'),path=require('path'),{createCanvas,loadImage}=require('@napi-rs/canvas')
const {paint}=require('./ink'),{clips}=require('./poses')
const root=path.resolve(__dirname,fs.existsSync(path.resolve(__dirname,'../mod/build.py'))?'../mod':'..')
const out=path.join(root,'moves')
fs.mkdirSync(out,{recursive:true})
// Reuse the installed atlas byte-for-byte for a focused gesture rebuild.
// In particular, moving a gradient to a different atlas position can change
// its rasterization, even if its rig and timing have not changed.
const focused=process.argv.includes('--gestures')
const updateCarry=process.argv.includes('--carry')
const changes=new Set(['Challenge','ChallengeEnd','Prone','FullyProne','Rise','Recover','GroundWake','RegainFeet'])
for(const c of clips.slice(152))changes.add(c.key)
if((focused||updateCarry)&&!process.env.SLY_PREVIOUS_MOD)throw Error('Set SLY_PREVIOUS_MOD to the base atlas folder')
const previous=path.join(process.env.SLY_PREVIOUS_MOD||root,'moves')
const bank=updateCarry?JSON.parse(fs.readFileSync(path.join(previous,'moves.json'),'utf8')):null
if(bank && (focused || bank.clips.length!==clips.length || bank.pages.length!==7))throw Error('Expected the seven-page carry base atlas')
const prior=focused?JSON.parse(fs.readFileSync(path.join(previous,'moves.json'),'utf8')):null
const original=prior?.pages.slice(4)
const lifts=new Map()
if(prior){
 if(prior.pages.length!==7)throw Error('Expected the seven-page gesture base atlas')
 // The contextual gestures occupy the last three sheets.
 prior.pages.length=4
}
const size=840,origin=size>>1,S=focused||bank?1024:2048,pad=3
const canvas=createCanvas(size,size),g=canvas.getContext('2d')
require('./parts').load().then(async()=>{
const tiles=[],cache=new Map(),samples=[]
function renderAt(g,x,y,p,layer){
 g.save();g.translate(x,y);paint(g,p,layer);g.restore()
}
function register(p,layer){
 const key=JSON.stringify([layer,p],(k,v)=>{if(typeof v==='number'&&!Number.isFinite(v))throw Error('Invalid '+k);return v})
 if(cache.has(key))return cache.get(key)
 g.clearRect(0,0,size,size)
 renderAt(g,origin,origin,p,layer)
 const a=g.getImageData(0,0,size,size).data
 let l=size,r=-1,t=size,b=-1
 for(let y=0,i=3;y<size;y++){
  let row0=size,row1=-1
  for(let x=0;x<size;x++,i+=4)if(a[i]){if(x<row0)row0=x;row1=x}
  if(row1<0)continue
  l=Math.min(l,row0);r=Math.max(r,row1);t=Math.min(t,y);b=y
 }
 if(r<0||Math.min(l,t,size-1-r,size-1-b)<4)throw Error('Empty or clipped pose '+key)
 const id=tiles.length
 tiles.push({page:-1,x:0,y:0,w:r-l+9,h:b-t+9,px:origin-l+4,py:origin-t+4})
 cache.set(key,id);samples.push({p,layer})
 return id
}
let tracks=clips.filter(c=>!focused||changes.has(c.key)).map(c=>{
 const {key,title,group,fps,loop,poses,ticks,split}=c
 const frames=poses.map((p,i)=>{
  if(bank && !p.carryFix){
   const frame={...bank.clips.find(x=>x.key===key).frames[i]}
   // Negative temporary references keep untouched tiles on their old pages.
   for(const k of ['body','steel','tool'])if(frame[k]>=0)frame[k]=-frame[k]-2
   return frame
  }
  // Only rotate a clean, stationary nail. Fast smears stay in the source frame.
  const carry=!split && (!p.scene || p.scene.halo) && !p.artFX && (p.native==null||p.parked) && !!p.nail && !p.trail && !p.speed && !p.shadow && p.nailFade==null
  const separate=carry || split
  const existing=bank?.clips.find(x=>x.key===key).frames[i]
  // Only the two faded transition bodies and the halo poses have a
  // previously baked-in weapon. Reuse all other original body pixels.
  const baked=p.scene?.halo || key==='SitDown' && i===0 ||
    key==='StandUp' && i===2 || key==='Rouse' && i===11
  if(existing && !baked)lifts.set(existing.body,p.lift||0)
  if(split && p.native!=null)throw Error('Cannot split whole drawing '+key)
  return {
   body:existing && !baked?-existing.body-2:register(p.native!=null&&!p.scene&&!p.artFX?{native:p.native,pin:p.pin,mirror:p.mirror,dx:p.dx,dy:p.dy,lift:p.lift}:p,separate?'body':'both'),
   native:p.native,
   steel:split?register(p,'steel'):-1,
   tool:carry?register({nail:[0,0,0,...p.nail.slice(3)],stride:p.stride},'steel'):-1,
   angle:carry?p.nail[2]:0,
   hx:separate?p.nail[0]:0,hy:separate?p.nail[1]-(p.lift||0):0,ticks:ticks[i]
  }
 })
 return {key,title,group,fps,loop,frames,fallback:c.fallback}
})
// Keep the exact old artwork for every unrelated pose even if the
// packing changed. Rasterizing at a different origin can change edge AA.
const sheets=focused?await Promise.all(original.map(s=>loadImage(path.join(previous,s.file)))):[]
const fixedTiles=new Map()
if(focused)for(const c of tracks){
 const old=prior.clips.find(q=>q.key===c.key)
 c.frames.forEach((f,i)=>{
  const t=tiles[f.body],k=samples[f.body].p?.scene?.gesture?.id
  if(k===46 || k===53)return
  const a=prior.tiles[old.frames[i].body]
  if(a.w!==t.w || a.h!==t.h || a.px!==t.px || a.py!==t.py || a.page<4)
   throw Error('Unexpected change '+c.key+' frame '+(i+1))
  fixedTiles.set(f.body,a)
 })
}
// MaxRects, no rotation. Each tile keeps four transparent pixels and an extra separation.
function inside(a,b){return a.x>=b.x&&a.y>=b.y&&a.r<=b.r&&a.b<=b.b}
function overlap(a,b){return a.x<b.r&&a.r>b.x&&a.y<b.b&&a.b>b.y}
function place(page,t){
 const w=t.w+pad,h=t.h+pad
 let chosen=null,best=Infinity
 for(const f of page.free){
  const x=f.r-f.x-w,y=f.b-f.y-h
  if(x<0||y<0)continue
  const score=Math.min(x,y)*(S+1)+Math.max(x,y)
  if(score<best){best=score;chosen=f}
 }
 if(!chosen)return false
 const a={x:chosen.x,y:chosen.y,r:chosen.x+w,b:chosen.y+h}
 t.x=a.x;t.y=a.y;t.page=page.id
 page.used.push(a)
 const next=[]
 for(const f of page.free){
  if(!overlap(a,f)){next.push(f);continue}
  if(a.x>f.x)next.push({...f,r:a.x})
  if(a.r<f.r)next.push({...f,x:a.r})
  if(a.y>f.y)next.push({...f,b:a.y})
  if(a.b<f.b)next.push({...f,y:a.b})
 }
 page.free=next.filter((a,i)=>!next.some((b,j)=>j!==i&&inside(a,b)&&(!inside(b,a)||j<i)))
 return true
}
const bins=[]
for(const t of [...tiles].sort((a,b)=>b.h-a.h||b.w-a.w)){
 if(bins.some(p=>place(p,t)))continue
 const p={id:bins.length,free:[{x:0,y:0,r:S,b:S}],used:[]}
 bins.push(p);if(!place(p,t))throw Error('Oversized tile')
}
const round=x=>Math.ceil(x/4)*4
const pages=bins.map(({id,used})=>{
 const w=round(Math.max(...used.map(a=>a.r))),h=round(Math.max(...used.map(a=>a.b)))
 const file='ink'+String(id+(prior?.pages.length||bank?.pages.length||0)).padStart(2,'0')+'.png'
 const page=createCanvas(w,h),ctx=page.getContext('2d')
 for(let i=0;i<tiles.length;i++){
  const t=tiles[i]
  if(t.page!==id)continue
  const {p,layer}=samples[i]
  const a=fixedTiles.get(i)
  if(a)ctx.drawImage(sheets[a.page-4],a.x,a.y,a.w,a.h,t.x,t.y,t.w,t.h)
  else renderAt(ctx,t.x+t.px,t.y+t.py,p,layer)
 }
 const data=ctx.getImageData(0,0,w,h).data
 for(const a of used){
  if(used.some(b=>a!==b&&overlap(a,b)))throw Error('Overlap')
  let mass=0
  for(let y=a.y;y<a.b;y++)for(let x=a.x;x<a.r;x++){
   const alpha=data[(y*w+x)*4+3]
   if(alpha&&(x===a.x||y===a.y||x>=a.r-1-pad||y>=a.b-1-pad))throw Error(JSON.stringify({id,a,x,y,alpha,s:samples[tiles.findIndex(q=>q.page===id&&q.x===a.x&&q.y===a.y)]}))
   mass+=alpha
  }
  if(mass<255*20)throw Error('Blank tile')
 }
 fs.writeFileSync(path.join(out,file),page.toBuffer('image/png'))
 return {file,w,h}
})
if(focused){
 if(prior.ppu!==64||prior.version!==2||prior.clips.length!==clips.length||tracks.length!==changes.size)throw Error('Expected the seven-page gesture base atlas')
 const edited=new Map(tracks.map(c=>[c.key,c]))
 const pageOffset=prior.pages.length
 for(const page of prior.pages)fs.copyFileSync(path.join(previous,page.file),path.join(out,page.file))
 pages.unshift(...prior.pages)
 for(const tile of tiles)tile.page+=pageOffset
 const oldTiles=new Map()
 tracks=prior.clips.map((c,i)=>{
  if(c.key!==clips[i].key)throw Error('Motion order '+c.key)
  if(edited.has(c.key))return edited.get(c.key)
  for(const frame of c.frames)for(const layer of ['body','steel','tool']){
   const n=frame[layer];if(n<0)continue
   if(prior.tiles[n].page>=pageOffset)throw Error("Non-gesture changed "+c.key)
   if(!oldTiles.has(n))oldTiles.set(n,tiles.push(prior.tiles[n])-1)
   frame[layer]=oldTiles.get(n)
  }
  return c
 })

}
if(bank){
 for(const page of bank.pages)fs.copyFileSync(path.join(previous,page.file),path.join(out,page.file))
 pages.unshift(...bank.pages)
 for(const t of tiles)t.page+=bank.pages.length
 const keep=new Map()
 for(const [id,lift]of lifts)bank.tiles[id].py+=lift
 for(const c of tracks)for(const f of c.frames)for(const k of ['body','steel','tool']){
  if(f[k]>=-1)continue
  const old=-f[k]-2
  if(!keep.has(old))keep.set(old,tiles.push(bank.tiles[old])-1)
  f[k]=keep.get(old)
 }
}
fs.writeFileSync(path.join(out,'moves.json'),JSON.stringify({version:2,ppu:64,pages,tiles,clips:tracks})+'\n')
const keys=tracks.map(t=>t.key)
if(keys.some(k=>!/^[A-Za-z]+$/.test(k)||k.length>=128)||new Set(keys).size!==keys.length)throw Error('Invalid keys')
fs.writeFileSync(path.join(root,'MotionIds.cs'),'// Generated by rig/render.js from the animation list.\nnamespace GodhomeSage\n{\n    internal enum Motion\n    {\n        None = -1,\n        '+keys.join(',\n        ')+'\n    }\n}\n')
console.log(tracks.length+' motions, '+tracks.reduce((a,c)=>a+c.frames.length,0)+' poses, '+tiles.length+' tiles on '+pages.length+' pages, '+(pages.reduce((n,p)=>n+p.w*p.h,0)/262144).toFixed(1)+' MiB RGBA')
}).catch(ex=>{console.error(ex);process.exitCode=1})
