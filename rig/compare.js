// Confirm the assembled view matches the artist's drawing after grip/rotation packing.
const {createCanvas,loadImage}=require('@napi-rs/canvas'),path=require('path')
const {clips}=require('./poses'),{paint}=require('./ink')
const root=path.resolve(__dirname,require('fs').existsSync(path.resolve(__dirname,'../mod/build.py'))?'../mod/moves':'../moves')
const m=require(path.join(root,'moves.json'))
;(async()=>{
 await require('./parts').load()
 const pages=await Promise.all(m.pages.map(p=>loadImage(path.join(root,p.file))))
 const A=createCanvas(840,840).getContext('2d'),B=createCanvas(840,840).getContext('2d')
 function put(i){
  if(i<0)return
  const t=m.tiles[i]
  B.drawImage(pages[t.page],t.x,t.y,t.w,t.h,-t.px,-t.py,t.w,t.h)
 }
 let worst=0,who='',total=0
 for(const [i,c] of clips.entries())for(const [j,p] of c.poses.entries()){
  total++
  const a=m.clips[i],f=a.frames[j]
  if(a.key!==c.key)throw Error('Motion ordering')
  for(const g of [A,B]){g.clearRect(0,0,840,840);g.save();g.translate(420,420)}
  paint(A,p)
  if(f.tool>=0){
   B.save();B.translate(f.hx,f.hy);B.rotate(f.angle*Math.PI/180);put(f.tool);B.restore()
  }
  put(f.steel);put(f.body)
  const [v,w]=[A,B].map(g=>{g.restore();return g.getImageData(0,0,840,840).data})
  let mass=0,delta=0
  for(let k=3;k<v.length;k+=4){if(!v[k]&&!w[k])continue;mass+=v[k];delta+=Math.abs(v[k]-w[k])}
  let ratio=delta/mass
  if(ratio>worst){worst=ratio;who=c.key+'/'+j}
  if(ratio>(f.tool>=0?.045:.01))throw Error(c.key+' frame '+j+': alpha deviation '+ratio)
 }
 console.log(total+' assembly tests OK. Worst relative alpha deviation '+(100*worst).toFixed(3)+'% at '+who)
})().catch(err=>{console.error(err);process.exitCode=1})
