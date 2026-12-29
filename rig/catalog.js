// Read-only contact sheets of the native tracks and the layered animation bank.
const fs=require('fs'),path=require('path'),{createCanvas,loadImage}=require('@napi-rs/canvas')
const root=path.resolve(__dirname,fs.existsSync(path.resolve(__dirname,'../mod/build.py'))?'../mod':'..')
const src=process.env.SLY_ASSETS||path.resolve(__dirname,'../../../outputs/GG_Sly')
const folder=path.join(root,'moves')
const dest=path.join(root,'build',process.argv[2]||'gallery')
const m=JSON.parse(fs.readFileSync(path.join(folder,'moves.json'),'utf8'))
const lib=JSON.parse(fs.readFileSync(path.join(src,'07_原图与数据/GG_Sly.json'),'utf8'))
const assets=[],native=new Map(),aux=new Map()
fs.mkdirSync(dest,{recursive:true})
const rc=(x,y,w,h)=>[x,y,x+w,y+h]
function tile(i,x=0,y=0,a=0){
 let s=m.tiles[i],img=assets[s.page]
 return {img,u:s.x,v:s.y,w:s.w,h:s.h,px:s.px,py:s.py,x,y,a:a*Math.PI/180}
}
function frame(f){
 const draws=[]
 if(f.tool>=0)draws.push(tile(f.tool,f.hx,f.hy,f.angle))
 if(f.steel>=0)draws.push(tile(f.steel))
 draws.push(tile(f.body))
 return draws
}
function paint(g,b){
 g.save();g.translate(b.x,b.y);g.rotate(b.a)
 g.drawImage(b.img,b.u,b.v,b.w,b.h,-b.px,-b.py,b.w,b.h);g.restore()
}
function bounds(frames){
 let l=0,t=0,r=0,b=62
 for(const q of frames.flat()){
  for(let a of [-q.px,q.w-q.px])for(let c of [-q.py,q.h-q.py]){
   let x=q.x+Math.cos(q.a)*a-Math.sin(q.a)*c,y=q.y+Math.sin(q.a)*a+Math.cos(q.a)*c
   l=Math.min(l,x);t=Math.min(t,y);r=Math.max(r,x);b=Math.max(b,y)
  }
 }
 return [l,t,r,b]
}
function sheet(tracks,group,n){
 const w=170,h=158,label=158,W=w*8+label+18,H=tracks.length*h+54
 const c=createCanvas(W,H),g=c.getContext('2d')
 g.fillStyle='#181b26';g.fillRect(0,0,W,H);g.font='16px "Microsoft YaHei"';g.fillStyle='#f0dfbd'
 g.fillText('SLY   /   '+(group=='M'?'补绘动作':'原装动作与特效')+'      '+group+String(n).padStart(2,'0')+'     ·     每行共用同一原点和比例',18,31)
 for(const [i,s] of tracks.entries()){
  let y=44+i*h
  g.fillStyle=i%2?'#363849':'#404255';g.fillRect(12,y,W-24,h-2)
  g.fillStyle='#dcb58e';g.font='15px "Microsoft YaHei"';g.fillText(s.id+'    /    '+s.fps.toFixed(1)+' fps',24,y+57)
  g.font='17px "Microsoft YaHei"';g.fillStyle='#f8f7f4';g.fillText(s.title,24,y+84,label-39)
  g.font='12px Arial';g.fillStyle='#c3c1d2';g.fillText(s.key,24,y+106,label-39)
  const [l,t,r,b]=s.ext, z=Math.min((w-9)/(r-l),(h-30)/(b-t),.94)
  for(const [j,f] of s.frames.entries()){
   let x=label+j*w
   g.fillStyle='#a4a9be';g.font='12px Arial';g.fillText(s.num[j]+'',x+5,y+16)
   g.save();g.translate(x+w/2-z*(l+r)/2,y+h/2+7-z*(t+b)/2);g.scale(z,z)
   g.fillStyle='#71748b';g.fillRect(-48,62,96,1/z)
   for(const k of f)paint(g,k)
   g.restore()
  }
 }
 fs.writeFileSync(path.join(dest,group+String(n).padStart(2,'0')+'.png'),c.toBuffer('image/png'))
}
function rows(items,group){
 let panel=[],i=1
 for(const s of items){
  let ext=bounds(s.frames)
  for(let a=0;a<s.frames.length;a+=8){
   panel.push({...s,frames:s.frames.slice(a,a+8),num:s.num.slice(a,a+8),ext})
   if(panel.length==6){sheet(panel,group,i++);panel=[]}
  }
 }
 if(panel.length)sheet(panel,group,i++)
 console.log(group,items.length,items.reduce((n,s)=>n+s.frames.length,0),'pages',i-1)
}
;(async()=>{
 for(const p of m.pages)assets.push(await loadImage(path.join(folder,p.file)))
 rows(m.clips.map((c,i)=>({id:i,title:c.title,key:c.key,fps:c.fps,frames:c.frames.map(frame),num:c.frames.map((f,j)=>j+1)})),'M')
 const list=[]
 for(const [id,s] of [...lib.sprites,...lib.extra_sprites].entries()){
  if(s.transparent)continue
  let img=await loadImage(path.join(src,s.path)),[px,py]=s.pivot_px
  let v={img,u:0,v:0,w:img.width,h:img.height,px,py,x:0,y:0,a:0}
  if(id<lib.sprites.length)native.set(s.sprite_id,v);else aux.set(s.collection_id+':'+s.sprite_id,v)
 }
 for(let [j,c] of [...lib.clips,...lib.extra_clips].entries()){
  let special=j>=lib.clips.length
  let frames=c.frames.map(f=>[special?aux.get(c.collection_id+':'+f.sprite_id):native.get(f.sprite_id)].filter(Boolean))
  list.push({id:special?j-lib.clips.length+53:c.clip_id,title:c.name,key:'',fps:c.fps,frames,num:c.frames.map(f=>f.sprite_id)})
 }
 rows(list,'N')
})().catch(e=>{console.error(e);process.exitCode=1})
