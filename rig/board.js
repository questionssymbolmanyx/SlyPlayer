// Side by side comparison of representative poses from the two compiled banks.
'use strict'
const fs=require('fs'),path=require('path'),{createCanvas,loadImage}=require('@napi-rs/canvas')
const base=path.resolve(__dirname,fs.existsSync(path.join(__dirname,'../mod/build.py'))?'../mod':'..')
const prev=process.env.SLY_PREVIOUS_MOD
if(!prev)throw Error('Set SLY_PREVIOUS_MOD to the comparison folder')
async function bank(dir){
 const m=JSON.parse(fs.readFileSync(path.join(dir,'moves/moves.json'),'utf8'))
 const sheets=await Promise.all(m.pages.map(s=>loadImage(path.join(dir,'moves',s.file))))
 return (key,i)=>{
  let clip=m.clips.find(c=>c.key===key),cel=clip.frames[i-1]
  let pic=createCanvas(960,960),g=pic.getContext('2d')
  g.translate(480,480)
  function draw(t){
   if(t<0)return
   let s=m.tiles[t]
   g.drawImage(sheets[s.page],s.x,s.y,s.w,s.h,-s.px,-s.py,s.w,s.h)
  }
  if(cel.tool>=0){g.save();g.translate(cel.hx,cel.hy);g.rotate(cel.angle*Math.PI/180);draw(cel.tool);g.restore()}
  draw(cel.steel);draw(cel.body)
  let d=g.getImageData(0,0,960,960).data,l=960,t=960,b=0,r=0
  for(let o=3;o<d.length;o+=4)if(d[o]>3){
   let x=(o>>2)%960,y=Math.floor((o>>2)/960)
   l=Math.min(l,x);r=Math.max(r,x);t=Math.min(t,y);b=Math.max(b,y)
  }
  return {pic,cx:(l+r)/2,cy:(t+b)/2,w:r-l+1,h:b-t+1,title:clip.title}
 }
}
;(async()=>{
 const parts=require('./parts')
 const [a,b]=await Promise.all([bank(prev),bank(base),parts.load()])
 const sheet=createCanvas(1536,1236),g=sheet.getContext('2d')
 const text=(s,x,y,sz,fill='#eee9e5',align='left',font='Microsoft YaHei',weight='normal')=>{
   g.font=weight+' '+sz+'px "'+font+'"';g.fillStyle=fill;g.textAlign=align;g.fillText(s,x,y)
 }
 function rect(x,y,w,h,color){g.fillStyle=color;g.fillRect(x,y,w,h)}
 function panel(x,y,w,h,lit){
  const bg=g.createLinearGradient(x,y,x,y+h)
  bg.addColorStop(0,lit?'#575971':'#50536b');bg.addColorStop(.73,lit?'#71718a':'#686b83');bg.addColorStop(1,'#484c64')
  rect(x,y,w,h,bg)
  g.save();g.beginPath();g.rect(x,y,w,h);g.clip()
 }
 const gold='#e6c99f',soft='#c4c7d7'
 rect(0,0,1536,1236,'#171924')
 text('斯莱   /   背身挑战',50,73,41,'#f4ebde','left','Microsoft YaHei','bold')
 text('SLY   PLAYER       ·       1.0.0',1485,68,26,gold,'right','Georgia')
 const xs=[48,534,1020],cw=468
 for(const [i,title] of ['神居原画','参考动作','当前动作'].entries()){
  rect(xs[i],112,cw,2,i===2?gold:'#494b5e')
  text(title,xs[i]+3,155,23,i===2?gold:soft)
 }
 for(const [n,[f,id,desc]] of [[8,53,'挥刀'],[10,46,'定势']].entries()){
  const y=174+n*327
  for(const [i,x] of xs.entries()){
   panel(x,y,cw,257,i===2)
   g.translate(x+288,y+89);g.scale(2.41,2.41)
   if(!i)parts.native(g,{native:id,pin:'air',mirror:true})
   else g.drawImage((i===1?a:b)('Challenge',f).pic,-480,-480)
   g.restore()
   rect(x,y+257,cw,52,'#282b3b')
   text(i?'第 '+f+' 帧    ·    '+desc:'GG_Sly    #'+id+'    ·    水平翻转',x+cw/2,y+291,19,i===2?gold:soft,'center')
  }
 }
 text('动作衔接',50,874,26,'#f4ebde','left','Microsoft YaHei','bold')
 text('12 帧 / 秒      ·      第 10 至 12 帧保持定势',1486,872,19,soft,'right')
 for(const [j,lab] of ['提刀','挥刀','刀尖余光','握刀站定'].entries()){
   let x=48+j*364,y=898
   panel(x,y,348,250,false)
   rect(x+14,y+228,320,1,'#ffffff45')
   g.translate(x+240,y+179);g.scale(.79,.79)
   g.drawImage(b('Challenge',j+7).pic,-480,-480);g.restore()
   text('0'.repeat(j===3?0:1)+(j+7),x+5,y+292,23,gold,'left','Georgia')
   text(lab,x+54,y+292,19,soft)
 }
 fs.writeFileSync(process.argv[2]||path.join(base,'build','斯莱1.0.0-背身握刀对照.png'),sheet.toBuffer('image/png'))
})().catch(e=>{console.error(e);process.exitCode=1})
