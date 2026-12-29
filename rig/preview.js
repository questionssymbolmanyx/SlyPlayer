// Self-contained catalogue. Read both sets of rendered sprites directly so that
// a change to the current rig cannot retroactively alter the previous version.
'use strict'
const fs=require('fs'),path=require('path')
const {reference}=require('./parts'),{clips}=require('./poses')
const root=path.resolve(__dirname,fs.existsSync(path.resolve(__dirname,'../mod/build.py'))?'../mod':'..')
const oldRoot=process.env.SLY_PREVIOUS_MOD
const dataFile='07_原图与数据/GG_Sly.json'
const dir=[process.env.SLY_ASSETS,path.resolve(__dirname,'../../../outputs/GG_Sly'),path.resolve(__dirname,'../../GG_Sly'),path.resolve(__dirname,'../GG_Sly')].find(d=>d&&fs.existsSync(path.join(d,dataFile)))
if(!dir)throw Error('Set SLY_ASSETS to your GG_Sly folder')
const read=file=>JSON.parse(fs.readFileSync(file,'utf8').replace(/^\uFEFF/,''))
const toData=file=>'data:image/png;base64,'+fs.readFileSync(file).toString('base64')
const meta=read(path.join(dir,dataFile))
const m={pages:[],tiles:[],refs:{},clips:[]}
function page(file){return m.pages.push({url:toData(file)})-1}
function tile(t){return m.tiles.push(t)-1}
function bank(folder,optional=false){
 const home=path.join(folder,'moves'),json=path.join(home,'moves.json')
 if(optional&&!fs.existsSync(json))return null
 const src=read(json)
 if(optional&&!src.pages.every(pg=>fs.existsSync(path.join(home,pg.file))))return null
 const pages=src.pages.map(pg=>page(path.join(home,pg.file)))
 const tiles=src.tiles.map(t=>tile({...t,page:pages[t.page]}))
 for(const c of src.clips)for(const f of c.frames)
  for(const part of ['body','steel','tool'])f[part]=f[part]>=0?tiles[f[part]]:-1
 return new Map(src.clips.map(c=>[c.key,c]))
}
const installed=bank(root),old=oldRoot?bank(oldRoot,true):null
for(const c of installed.values()){
 const orig=clips.find(p=>p.key===c.key)
 if(!orig||orig.poses.length!==c.frames.length)throw Error('Run render.js first for '+c.key)
 c.frames.forEach((f,i)=>{
  const pose=orig.poses[i],r=f.ref=reference(pose)
  if(pose.scene?.gesture){
   const [x,y]=meta.sprites.find(s=>s.sprite_id===r.cape).pivot_px
   Object.assign(r,{cx:x,cy:y,nx:0,ny:0})
   const grip=pose.scene.gesture
   if([46,47,53].includes(grip.id)){
    r.mirrored=!!grip.mirror
    r.grip=grip.id!==47
   }
  }
  if(pose.scene?.shell||pose.void)r.example=true
  if(pose.artFX||pose.scene)r.fx=true
  if(r.full){
   const {pivot_px:[px,py],size:[w,h]}=meta.sprites.find(s=>s.sprite_id===pose.native)
   Object.assign(r,{cx:px,cy:py,nx:pose.dx||0,ny:(pose.dy||0)+(pose.pin==='ground'?62-h+py:0)-(pose.lift||0)})
  }
 })
 c.type='ink'
 c.prior=old?.get(c.key)||old?.get(c.fallback)
 if(old?.has(c.key))delete c.fallback
 c.origin=require('./origins.json')[c.key]
 m.clips.push(c)
}
// IDs in additional texture collections may also occur in the base atlas.
const base=new Map(),aux=new Map()
for(const s of [...meta.sprites,...meta.extra_sprites]){
 const extra=meta.extra_sprites.includes(s)
 const k=extra?s.collection_id+':'+s.sprite_id:s.sprite_id
 const [w,h]=s.size,[px,py]=s.pivot_px
 const info={title:s.name,px,py,w,h,blank:!!s.transparent}
 info.tile=-1
 if(!info.blank){
  info.page=page(path.join(dir,s.path))
  info.tile=tile({page:info.page,x:0,y:0,w,h,px,py})
 }
 if(!extra)m.refs[k]=info
 ;(extra?aux:base).set(k,info)
}
const still=(body,ticks,caption)=>({body,ticks,caption,steel:-1,tool:-1,hx:0,hy:0,angle:0,blank:body<0})
const guardKeys=require('./guard')
function guardTiles(folder){
 const id=page(path.join(folder,'Guard.png'))
 const {W,H,pivot,Y,frames}=guardKeys
 return frames.map((_,i)=>tile({page:id,x:i%5*W,y:Math.floor(i/5)*H,w:W,h:H,px:pivot(i),py:Y}))
}
const guard=guardTiles(root)
const lastGuard=old&&fs.existsSync(path.join(oldRoot,'Guard.png'))?guardTiles(oldRoot):null
// Optional comparisons use the same frame order and timing.
function parry(air,hit,previous){
 const bank=previous?lastGuard:guard,f=[],row=air?10:0
 function pose(i,cap,t){
  const src=guardKeys.frames[i]
  const frame=still(bank[i],t,cap+' · '+(i+1))
  if(!previous){
   const r=frame.ref=reference(src)
   if(r.full){
    const {px,py}=base.get(r.cape)
    Object.assign(r,{cx:px,cy:py,nx:src.dx||0,ny:src.dy||0,full:!src.aloft})
   }
  }
  f.push(frame)
 }
 function native(i,cap,t){
  const g=base.get(i)
  f.push({...still(g.tile,t,cap+' · 神居 '+i),ref:{source:i,cape:i,cx:g.px,cy:g.py,nx:0,ny:0,full:true}})
 }
 for(let i=0;i<5;i++){
  const t=i<4?200:hit?40:320
  pose(row+i,['抬刀','压身','架稳','落褶','衣摆扬起'][i],t)
 }
 if(hit){
  pose(row+5,'接招',150);pose(row+6,'卸力',150);pose(row+7,'提刀',150)
 }else{
  pose(row+3,'松力',139);pose(row+8,'回正',113);pose(row+9,'收刀',air?378:151)
  if(!air){native(62,'回肩',144);native(1,'站定',83)}
 }
 return {frames:f,fps:3000,loop:-1}
}
for(const air of [false,true])for(const hit of [true,false]){
 const key='Parry'+(air?'Air':'Ground')+(hit?'Catch':'Miss')
 const title=(air?'空中':'地面')+'弹反 · '+(hit?'成功':'落空')
 m.clips.push({...parry(air,hit,false),key,title,group:'弹反',type:'guard',hit,
               prior:lastGuard?parry(air,hit,true):undefined})
}
// Draw the same additional rear layer as CompletePose, leaving the raw
// archive entries available below as unmodified source references.
const rear=installed.get('Sit').frames[0].tool
const hitGrip={70:[1,12,-19],75:[7,9,-25],76:[12,6,-30]}
for(const [n,key,title] of [[8,'HurtNail','受击 · 骨钉随身'],[10,'CalmNail','原生待机 · 携钉'],[46,'WakeNail','起身 · 携钉']]){
 const raw=meta.clips.find(c=>c.clip_id===n)
 const seq=raw.frames.map(f=>still(base.get(f.sprite_id).tile,1,'神居 #'+f.sprite_id))
 const prior={title,fps:raw.fps,loop:raw.wrap==='Loop'?0:-1,frames:seq}
 const frames=seq.map((f,i)=>{
  const [hx,hy,angle]=hitGrip[raw.frames[i].sprite_id]||[10,21,-23]
  return {...f,hx,hy,angle,tool:rear}
 })
 m.clips.push({...prior,key,frames,type:'carry',group:'日常'})
}
const nativeLabels=[
 '预备动作','战斗待机','旋风斩','后撤闪避','跳跃','下刺预备','下刺','收刀','空中失衡','眩晕',
 '平静待机','鞠躬','鞠躬起身','召回骨钉','接住骨钉','转身待机','奔跑','第一刀 · 起刀','第一刀 · 挥出','第一刀 · 收势',
 '第二刀 · 准备','第二刀 · 起刀','第二刀 · 挥出','第二刀 · 回扫','第二刀 · 收势','旋斩','旋斩收势','旋转下刺预备','后撤收势','地面蓄力',
 '大斩刀光','冲击波','起跳准备','贴墙','墙上蓄力','冲刺','冲刺斩刀光','下落','骨钉旋转','骨钉落地',
 '抓取骨钉','脱离眩晕','落地','战吼收势','撞击特效','休息','起身','空中战吼 · 起','空中战吼 · 持续',
 null,null,'触顶','大斩收势','蓄力特效','蓄满特效','锐光闪烁','砸落特效'
]
function original(c,id,extra=false){
 const frames=c.frames.map(f=>{
  const id=f.sprite_id,s=extra?aux.get(c.collection_id+':'+id):base.get(id)
  if(!s)throw Error('Missing sprite '+id+' in '+c.name)
  return still(s.tile,1,(s.blank?'透明占位':'素材')+' #'+id)
 })
 const loop=c.wrap==='Loop'?0:c.wrap==='LoopSection'?c.loop_start:-1
 const fx=[30,31,36,44].includes(id)||extra
 const blank=frames.every(f=>f.blank)
 m.clips.push({key:'Native'+String(id).padStart(2,'0'),title:(nativeLabels[id]||c.name)+(blank?' · 透明':''),
   original:c.name,track:id,group:'原始素材',type:'raw',fx,blank,extra,frames,loop,fps:c.fps})
}
for(const c of meta.clips)original(c,c.clip_id)
meta.extra_clips.forEach((c,i)=>original(c,53+i,true))
m.deco=['gg_sly_candle_single3','gg_sly_candle_single5','gg_sly_storeroom'].map(f=>toData(path.join(dir,'06_场景装饰',f+'.png')))
const template=fs.readFileSync(path.join(__dirname,'viewer.html'),'utf8')
const file=process.argv[2]||path.join(root,'build','斯莱补绘动作预览.html')
fs.mkdirSync(path.dirname(file),{recursive:true})
fs.writeFileSync(file,template.replace('/*EMBED*/null',()=>JSON.stringify(m).replace(/</g,'\\u003c')))
console.log(file,fs.statSync(file).size,m.clips.length+' tracks',m.clips.filter(c=>c.prior).length+' comparisons')
