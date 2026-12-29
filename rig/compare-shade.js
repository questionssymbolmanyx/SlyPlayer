// Pair the two installed-size atlases at their actual frame pivots.
const fs=require('fs'),path=require('path'),{createCanvas,loadImage}=require('@napi-rs/canvas')
const base=path.resolve(__dirname,fs.existsSync(path.join(__dirname,'../mod/build.py'))?'../mod':'..')
const prev=process.env.SLY_PREVIOUS_MOD
if(!prev)throw Error('Set SLY_PREVIOUS_MOD to the comparison folder')
async function bank(dir){
 const m=JSON.parse(fs.readFileSync(path.join(dir,'moves/moves.json'),'utf8'))
 const sheets=await Promise.all(m.pages.map(s=>loadImage(path.join(dir,'moves',s.file))))
 return (g,n,f)=>{
  let cel=m.clips[n].frames[f]
  function draw(t){
   if(t<0)return
   let s=m.tiles[t]
   g.drawImage(sheets[s.page],s.x,s.y,s.w,s.h,-s.px,-s.py,s.w,s.h)
  }
  if(cel.tool>=0){g.save();g.translate(cel.hx,cel.hy);g.rotate(cel.angle*Math.PI/180);draw(cel.tool);g.restore()}
  draw(cel.steel);draw(cel.body)
 }
}
;(async()=>{
 const banks=await Promise.all([bank(prev),bank(base)])
 const sheet=createCanvas(1540,1096),g=sheet.getContext('2d')
 const text=(s,x,y,size,color='#f0ece4',font='Microsoft YaHei')=>{g.fillStyle=color;g.font=size+'px "'+font+'"';g.fillText(s,x,y)}
 const line=(x,y,b,t,color='#ffffff2a')=>{g.fillStyle=color;g.fillRect(x,y,b,t)}
 g.fillStyle='#171824';g.fillRect(0,0,1540,1096)
 text('斯莱    /    暗影动作',46,58,31)
 text('SLY PLAYER    1.0.0',1240,55,23,'#e5cda7','Georgia')
 text('同一动作、相同帧位     ·     仅显示角色图层，游戏内另有粒子和冲刺起点特效',47,98,18,'#b5bbcb')
 const cells=[[13,2,384,267,1.61,'暗影疾冲'],[16,2,772,467,1.05,'锋利之影突进'],[12,2,283,951,.94,'暗影俯冲'],[14,3,520,814,.71,'锋利之影俯冲'],[34,1,753,963,1.04,'黑暗降临']]
 for(let j=0;j<2;j++){
   let x=42+j*740
   let bg=g.createLinearGradient(0,164,0,1054);bg.addColorStop(0,'#555569');bg.addColorStop(.55,'#3c4055');bg.addColorStop(1,'#46475a')
   g.fillStyle=bg;g.beginPath();g.roundRect(x,124,716,922,16);g.fill()
   text(j?'当前动作':'参考动作',x+24,161,20,j?'#ffe3ad':'#e1e2f0')
   line(x,182,716,1);line(x,356,716,1);line(x,567,716,1)
   line(x+237,567,1,479);line(x+475,567,1,479)
   let names=[20,20,20,258,495],ys=[215,390,604,604,604],pos=[159,378,111,351,581]
   for(const [i,[n,k,,,s,name]] of cells.entries()){
     text(name,x+names[i],ys[i],18,'#f7f6f6')
     g.save();let by=cells[i][3]+(i===1?4:0)
     let scale=s
     if(j===1&&i===1){scale=1.54}
     if(j===1&&i>=2){by=[0,0,925,833,925][i];scale=[0,0,1.28,1.17,1.34][i]}
     g.translate(x+pos[i]-(j===1&&i===1?66:0),by);g.scale(scale,scale);banks[j](g,n,k);g.restore()
   }
 }
 text('SLY     /     MOTION STUDY',44,1077,15,'#aba7b6','Georgia')
 text('各图按动作轮廓缩放展示',1266,1077,16,'#aba7b6')
 fs.writeFileSync(path.join(base,'build','shade-pairs.png'),sheet.toBuffer('image/png'))
})().catch(e=>{console.error(e);process.exitCode=1})
