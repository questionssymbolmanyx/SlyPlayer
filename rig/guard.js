// Guard key drawings. 5 stance drawings at 15 fps, then 3 contact
// drawings at 20 fps or 2 release drawings. Units are atlas pixels.
'use strict'
const path=require('path'),fs=require('fs')
const {createCanvas}=require('@napi-rs/canvas')
const {paint,pose}=require('./ink'),parts=require('./parts')
const W=400,H=368,X=222,Y=284
// The native counter wind-up extends past the right edge of a standard
// guard cell. Move the atlas pivot only, keeping the hero fixed in world space.
const pivot=i=>i%10===7?174:X
const planted=[-25,60,-6,31,60,-4],step=[-17,60,-3,24,60,-4]
const recoil=[-25,60,-6,34,60,-4],air=[-15,49,-7,29,24,8]
const lift=[-9,48,-4,24,34,9],hit=[-19,48,-6,32,25,7]
function key(head,hip,feet,grip,coat,face=64,elbow=-4){
 const [x,y,angle,width=74,neck=30]=grip
 // Bind the three held drawings to one grip. Only the collar panels
 // settle. Keep the butt and the heel at a constant separation.
 return pose({head:[...head,-.5],hip,feet,nail:[x,y,angle,276-neck,width,neck],
  coat,face,elbow,brace:true,guardRecoil:coat.startsWith('drift:')})
}
const hold=coat=>key([-12,13,-12],[3,44],planted,[-31,39,-129,72],coat)
const float=coat=>key([-10,-7,-15],[3,27],air,[-30,17,-119,72],coat)
const frames=[
 key([-11,3,-10],[2,37],[-21,60,-5,27,60,-4],[-39,27,-68,73],'idleLow:-12:1.01',7),
 key([-9,7,-9],[3,41],planted,[-32,34,-105,71],'runLift:2'),
 hold('ready:5:1.04'),hold('run:15:1.03'),hold('runLift:7'),
 key([-5,12,-9],[6,42],recoil,[-28,33,-118,73],'strike:0:1.20'),
 key([-7,6,-12],[7,40],recoil,[6,28,-80,74],'drift:11:0.98',7,4),
 {native:43},
 key([-7,9,-5],[5,41],planted,[-28,35,-102,73],'idleLow:4:0.87'),
 key([-7,1,-4],[1,35],step,[-28,24,-58],'idle:-8',7),
 key([-11,-8,-13],[2,26],[-16,47,-6,31,26,7],[-38,16,-70,73],'leap:-29',7),
 key([-10,-6,-12],[3,27],air,[-30,18,-99,71],'runLift:-13'),
 float('ready:-9:1.08'),float('run:-3:1.04'),float('runLift:-17'),
 key([-4,-6,-10],[7,27],hit,[-27,17,-113,73],'strike:-9:1.22'),
 key([-7,-7,-15],[7,25],[-19,48,-7,33,30,7],[7,17,-80,74],'drift:17:1.02',64,4),
 {native:43,dy:-11,aloft:true},
 key([-5,-6,-6],[3,27],lift,[-28,19,-90],'leap:-29',7),
 key([-7,-4,-7],[1,28],lift,[-27,22,-51],'leap:-16',7)]
// Frame 43 already includes the back hand, hilt, face and both folds.
// Keep its entire upper body. In air, tuck the two feet behind the hem.
function liftCounter(ctx,p){
 ctx.save();ctx.translate(0,p.dy)
 ctx.fillStyle='#06050b'
 const {Path2D}=require('@napi-rs/canvas')
 ctx.fill(new Path2D('M-12 37 Q-11 50 -24 58 Q-12 60 6 41 L8 35 Z M1 34 Q14 33 20 39 Q31 47 37 39 Q35 49 25 49 Q14 49 6 43 L1 41Z'))
 // Preserve the hooked tip of the near fold, without the planted toes.
 ctx.clip(new Path2D('M-85 -238 H222 V35 H31 Q24 43 19 42 Q7 39 -2 43 Q-14 48 -21 50 Q-34 52 -41 43 L-85 45Z'))
 parts.native(ctx,{native:p.native})
 ctx.restore()
}
module.exports={frames,W,H,X,Y,pivot}
if(require.main===module)parts.load().then(()=>{
 const art=createCanvas(W*5,H*4),sheet=art.getContext('2d')
 for(let i=0;i<frames.length;i++){
  // Draw separately so a long nail can never leak into a neighbour.
  const cell=createCanvas(W,H),ctx=cell.getContext('2d')
  ctx.translate(pivot(i),Y)
  if(frames[i].aloft)liftCounter(ctx,frames[i])
  else if(frames[i].native!=null)parts.native(ctx,frames[i])
  else {paint(ctx,{...frames[i],stride:true},'steel');paint(ctx,frames[i],'body')}
  const data=ctx.getImageData(0,0,W,H).data
  for(let y=0;y<H;y++)for(let x=0;x<W;x++)
   if((x<3||x>=W-3||y<3||y>=H-3)&&data[(y*W+x)*4+3])throw Error('Guard clipping '+i+' at '+x+','+y)
  sheet.drawImage(cell,i%5*W,Math.floor(i/5)*H)
 }
 const dir=path.join(__dirname,fs.existsSync(path.join(__dirname,'../mod/build.py'))?'../mod':'..')
 fs.writeFileSync(path.join(dir,'Guard.png'),art.toBuffer('image/png'))
 const board=createCanvas(1390,706),b=board.getContext('2d')
 b.fillStyle='#444454';b.fillRect(0,0,1390,706)
 for(let i=0;i<20;i++){
  const x=i%5*278,y=Math.floor(i/5)*176
  b.drawImage(art,i%5*W,Math.floor(i/5)*H+209,W,159,x+128-pivot(i),y,400,159)
  b.fillStyle='#c7c6d6';b.font='14px Arial';b.fillText(i+'',x+10,y+160)
 }
 fs.writeFileSync(path.join(__dirname,'Guard-board.png'),board.toBuffer('image/png'))
}).catch(e=>{console.error(e);process.exitCode=1})
