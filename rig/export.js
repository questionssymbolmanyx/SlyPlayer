// Lossless full-size, straight-alpha PNGs for review and editing.
const fs=require('fs'),path=require('path'),{createCanvas}=require('@napi-rs/canvas')
const {clips}=require('./poses'),{paint}=require('./ink'),parts=require('./parts')
const root=path.resolve(__dirname,fs.existsSync(path.resolve(__dirname,'../mod/build.py'))?'../mod':'..')
const out=path.join(root,'build','frames')
const canvas=createCanvas(864,864),g=canvas.getContext('2d')
const two=n=>String(n).padStart(2,'0')
;(async()=>{
 await parts.load()
 const list=[],csv=['类别,编号,动作,动作ID,序号,起始毫秒,时长毫秒,循环起始帧,文件路径']
 for(const [n,c] of clips.entries()){
  const frames=[],dir=c.group+'/'+two(n+1)+' '+c.title
  fs.mkdirSync(path.join(out,dir),{recursive:true})
  let at=0
  for(const [i,p] of c.poses.entries()){
   const name=dir+'/'+two(i+1)+'.png'
   g.clearRect(0,0,864,864)
   g.save();g.translate(432,432);paint(g,p);g.restore()
   fs.writeFileSync(path.join(out,name),canvas.toBuffer('image/png'))
   let stamp=Math.round(at*1000/c.fps),end=Math.round((at+c.ticks[i])*1000/c.fps)
   csv.push([c.group,n+1,c.title,c.key,i+1,stamp,end-stamp,c.loop<0?'':c.loop+1,name].join(','))
   const info=parts.reference(p)
   frames.push({file:name,ticks:c.ticks[i],startMs:stamp,durationMs:end-stamp,native:p.native??null,capeSource:(p.native!=null||p.scene?.shell)?null:info.cape,bladeSource:p.trail?info.source:null})
   at+=c.ticks[i]
  }
  list.push({origin:require("./origins.json")[c.key],key:c.key,title:c.title,group:c.group,rate:c.fps,loopFrom:c.loop<0?null:c.loop+1,frames})
 }
 fs.writeFileSync(path.join(out,'动作表.csv'),'\ufeff'+csv.join('\r\n')+'\r\n')
 fs.writeFileSync(path.join(out,'动作序列.json'),JSON.stringify({version:'1.0.0',size:[864,864],pivot:[432,432],groundY:494,ppu:64,clips:list},null,2))
 console.log(list.length+' clips, '+(csv.length-1)+' transparent frames')
})().catch(e=>{console.error(e);process.exitCode=1})
