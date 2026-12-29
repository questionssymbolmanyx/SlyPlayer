'use strict'
const fs=require('fs'),path=require('path'),{createCanvas,loadImage}=require('@napi-rs/canvas')
const dir=path.join(__dirname,fs.existsSync(path.join(__dirname,'../mod/build.py'))?'../mod':'..')
const {W,H,pivot,Y}=require('./guard')
;(async()=>{
 const im=await loadImage(path.join(dir,'Guard.png'))
 const sheet=createCanvas(1440,912),g=sheet.getContext('2d')
 const bg=g.createLinearGradient(0,0,0,912)
 bg.addColorStop(0,'#171723');bg.addColorStop(.55,'#363649');bg.addColorStop(1,'#222330')
 g.fillStyle=bg;g.fillRect(0,0,1440,912)
 const gold='#f3cd98',silver='#cccddd'
 function text(v,x,y,sz,fill='#f6f3ef',align='left'){g.fillStyle=fill;g.textAlign=align;g.font=sz+'px "Microsoft YaHei"';g.fillText(v,x,y)}
 function line(x,y,x2,y2,color='#515469'){g.strokeStyle=color;g.lineWidth=1;g.beginPath();g.moveTo(x,y);g.lineTo(x2,y2);g.stroke()}
 function actor(id,x,y,k){
  g.save();g.translate(x,y-62*k);g.scale(k,k)
  g.drawImage(im,id%5*W,Math.floor(id/5)*H,W,H,-pivot(id),-Y,W,H)
  g.restore()
 }
 text('斯莱   /   弹反',40,54,31)
 text('地面与空中架势',298,52,18,silver)
 text('SLY PLAYER     1.0.0',1397,53,18,gold,'right')
 line(40,78,1400,78)
 const caps=['抬刀','压身','架稳','落褶','衣摆扬起','接招','卸力','提刀']
 for(let i=0;i<8;i++){
  const x=190+i*156
  text(caps[i],x,112,19,i<5?silver:gold,'center')
  for(let j=0;j<2;j++){
   const bottom=326+j*218
   actor(i+j*10,x+[0,20,43,43,43,31,4,-14][i],bottom,.59)
   if(!j)line(x-42,327,x+71,327,'#878797')
  }
 }
 text('地面',39,285,20,gold);text('空中',39,500,20,gold)
 line(40,344,1400,344);line(40,558,1400,558)
 text('披风与握刀',40,613,25)
 text('接招时前脚撑地，卸力时把骨钉带回肩后。提刀直接接神居原版的反击姿势。',245,610,18,silver)
 for(let i=0;i<5;i++){
  const x=40+i*274,y=640
  g.save();g.beginPath();g.roundRect(x,y,258,203,14);g.clip()
  const halo=g.createRadialGradient(x+130,y+106,10,x+130,y+106,165)
  halo.addColorStop(0,'#68687a');halo.addColorStop(1,'#37384c');g.fillStyle=halo;g.fillRect(x,y,258,203)
  actor([0,4,5,6,7][i],x+125,y+184,1.58)
  g.restore();text(caps[[0,4,5,6,7][i]],x+129,880,18,i>=2?gold:silver,'center')
 }
 fs.writeFileSync(path.join(__dirname,'Parry-poses.png'),sheet.toBuffer('image/png'))
})().catch(e=>{console.error(e);process.exitCode=1})
