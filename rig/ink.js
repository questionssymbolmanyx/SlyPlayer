const parts=require('./parts'),shade=require('./shade')
// Vector animation rig, measured in artwork pixels (64 per game unit).
// +x is the trailing side of a left-facing player. Feet meet ground at y=62.
const {Path2D}=require('@napi-rs/canvas')
let g
const rad=Math.PI/180, tau=Math.PI*2
const K='#030206', face='#99919e', blade='#948f95', flap='#5b2a44', edge='#77435e'
function path(d,fill,stroke='',w=3){
 const p=new Path2D(d)
 if(fill){g.fillStyle=fill;g.fill(p)}
 if(stroke&&w>0){g.lineWidth=w;g.strokeStyle=stroke;g.stroke(p)}
}
function e(x,y,rx,ry,fill,tilt=0,stroke='',w=2.6){
 g.beginPath();g.ellipse(x,y,rx,ry,tilt*rad,0,tau)
 if(fill){g.fillStyle=fill;g.fill()}
 if(stroke){g.strokeStyle=stroke;g.lineWidth=w;g.stroke()}
}
function grad(x,y,u,v,stops){
 const gr=g.createLinearGradient(x,y,u,v)
 for(const [pos,col] of stops)gr.addColorStop(pos,col)
 return gr
}
function at(x,y,angle,fn,sx=1,sy=1){
 g.save();g.translate(x,y);g.rotate(rad*angle);g.scale(sx,sy);fn();g.restore()
}
function limb(x0,y0,x1,y1,bend,weight=7,rounded=false){
 const dx=x1-x0,dy=y1-y0,len=Math.hypot(dx,dy)
 if(len<.25)return
 at(x0,y0,Math.atan2(dy,dx)/rad,()=>{
  const w=weight
  path('M 0 '+(-w)+' Q '+len*.58+' '+(bend*2-w*.68)+' '+len+' '+(rounded?-w*.6:-1)+
    ' Q '+(len+(rounded?w*.7:2))+' 0 '+len+' '+(rounded?w*.6:1.5)+' Q '+len*.46+' '+(bend*1.8+w*.72)+' 0 '+w+' Z',K,K,.8)
 })
}
function antennae(a,w,s){
 // The feelers bend independently of the head on turns, ascent and reversal.
 for(const n of [-1,1]){
  const x=n*6.5,y=-15, end=n*(13+w)+a, tip=-45+s+n*w*.23
  path('M '+(x-2.4)+' '+y+' Q '+(x+n*9+a*.35-2.7)+' -29 '+(end-.8)+' '+tip+
    ' Q '+end+' '+(tip-1.9)+' '+(end+1.1)+' '+tip+' Q '+(x+n*9+a*.38+2.1)+' -27 '+(x+2.5)+' '+y+' Z',K)
 }
}
function head(p){
 if(parts.face(g,p))return
 const [x,y,rot=0,yaw=-.77]=p.head
 const z=p.shadow,aim=p.gaze||0,eye=p.blink??1,far=Math.abs(yaw),dir=Math.sign(yaw)||-1
 at(x,y,rot,()=>{
  antennae(p.drag||0,p.spread??.4,p.antY??-1)
  const fill=grad(0,-19,0,16,[[0,'#e4cfd9'],[.19,'#cdbdc9'],[.3,face],[1,face]])
  const shell='M-23 -9 Q-14 -22 3 -19 C19 -18 27 -8 24 5 C19 16 8 20 -2 20 C-14 19 -22 13 -25 4 Q-27 -3 -23 -9 Z'
  path(shell,z?'#0b0712':fill,K,3.4)
  const noseX=dir*far*6
  if(!z){
   e(noseX-3.95,7+aim*.28,2.05,2.65,K,27)
   e(noseX+3.55,7.6+aim*.28,2.48,2.06,K,19)
  }
  for(const n of [-1,1]){
   const front=n===dir,xx=n*(front?22.4:21.9-3.8*far),yy=-3+aim*.33+(front?.9:-1.3)*far
   const w=front?14.9-6.8*far:14.8+2.25*far,h=17.2+(!front?.94:0)
   if(p.back)continue
   if(eye<.17 && !z){path('M '+(xx-w*.81)+' '+yy+' q '+(w*.8)+' 5 '+(w*1.68)+' -1','',K,3.6);continue}
   let col=z?'#f8f6ff':'#010103'
   e(xx,yy,w,h*(z?.79:eye),col,n===1?9:-8)
   if(!z){
    if(far<.49 && eye>.5)path('M '+(xx-w*.91)+' '+(yy+3)+' q 3 12 14 12 q -10 -4 -14 -12','#232339')
    const hx=xx+dir*(front?1.5:6.1)*far+n*(1-far)*4.2
    const hy=yy-6.1*eye+aim*.47
    e(hx,hy,(front?3.35:4.05)*eye,5.05*eye,'#fffdfc',22)
   }
  }
  if(p.back){
   path(shell,'#918793',K,3)
   path('M-20 -9 Q-4 -23 17 -13 Q-3 -17 -20 -6','#c7b8c8')
   // A turned-away insect still has two protruding compound eyes.
   e(-23,-1,9,16,'#030206',8,K,2.4);e(22,-1,10.4,16.7,'#030206',-9,K,2.4)
   e(-26,-6,1.6,2.3,'#76727e',24);e(25,-6,1.7,2.1,'#76727e',24)
  }
 },p.scaleX||1,p.scaleY||1)
}
function streaks(p){
 const [x,y,a=0,l=160]=p.speed
 at(x,y,a,()=>{
  for(const [u,v,k,w] of [[10,-19,.95,2.5],[24,-10,.66,1.2],[52,3,1.12,3.6],[20,16,.59,2.1],[56,23,.85,1.4]]){
   const col=p.shadow?'#151025dc':'#f7f3ffb0'
   path('M '+u+' '+v+' Q '+(u+l*.37)+' '+(v-w)+' '+(u+k*l)+' '+v+' Q '+(u+l*.32)+' '+(v+w)+' '+u+' '+v,col)
  }
 })
}
function drawBody(p){
 const [hx,hy]=p.hip,[nx,ny]=p.head,neckX=nx*.61+hx*.39,neckY=ny+13
 const z=p.shadow
 const feet=p.feet
 if(p.swim) {
  path('M-54 46 Q -35 32 -16 38 Q9 44 22 40 Q34 36 60 41 Q24 48 5 46 Q-25 41 -54 46','#e3e9fda6')
 }
 limb(neckX,neckY-3,hx,hy,0,14.8,true)
 if(feet)e(hx,hy-3,13.4,10.1,K)
 if(feet){
  const [fx,fy,fb,bx,by,bb]=feet
  limb(hx-4,hy-5,fx,fy,fb,5.65)
  limb(hx+4,hy-5,bx,by,bb,6.15)
 }
 if(p.other){
  const [qx,qy,qb]=p.other
  limb(neckX,neckY+2,qx,qy,qb,4.3,true)
  e(qx,qy,4.7,4.7,K)
 }
 const tips=p.tips
 if(tips)parts.garment(g,p,0)
 if(p.guardRecoil){
  // The free hem flies towards the hit, behind the wrist. Re-expose
  // just the grip, not the broad blade behind the face.
  parts.garment(g,p,1)
  const [x,y,a,,,handle]=p.nail
  g.save();g.translate(x,y);g.rotate(rad*a)
  g.beginPath();g.rect(-19,-10,handle+22,20);g.clip()
  g.rotate(-rad*a);g.translate(-x,-y)
  parts.weapon(g,{...p,stride:true});g.restore()
 }
 if(p.nail){
  const [x,y,angle]=p.nail
  if(!p.park){
   limb(neckX,neckY+2,x,y,p.elbow??-3,4.8,true)
   if(p.brace)at(x,y,angle,()=>e(0,0,5.8,7.3,K))
   else at(x,y,angle,()=>{e(0,1,6,8,K);e(8,1,4,6.4,K)})
  }
 }
 if(tips&&!p.guardRecoil)parts.garment(g,p,1)
 if(p.prop==='book'||p.prop==='map'){
  const x=nx+(p.mapX??-12),y=ny+(p.mapY??30)
  at(x,y,p.booktilt??5,()=>{
   // The map is being read almost edge-on. A curved lip and a dark
   // reverse side stay below the nose, with the fingers beneath the paper.
   const front=p.face===80
   g.translate(0,front?-2:-1)
   path('M-38 -9 Q-18 -1 11 -7 L13 6 Q-19 12 -38 -9Z','#9c939e',K,3)
   path('M-31 -5 Q-13 1 10 -5 L10 -2 Q-9 2 -31 -5Z','#c4b9c1')
   path('M-9 -2 L-7 5 L-6 -2Z','#796e7f')
   e(10,5,3,3.4,K);e(-22,5,3.3,3.1,K)
  },p.book||1,p.book||1)
 }
 if(p.prop==='lamp'){
  const x=nx+(p.lampX??-29),y=ny+(p.lampY??41)
  at(x,y,p.booktilt||0,()=>{
   g.globalAlpha*=p.lampAlpha??1
   path('M-4 -6 Q-6 -15 0 -16 Q5 -15 4 -7','',K,2.1)
   const glow=g.createRadialGradient(0,0,1,0,0,30)
   glow.addColorStop(0,'#fffdf4ff');glow.addColorStop(.26,'#fffdeedc')
   glow.addColorStop(.52,'#fffbec77');glow.addColorStop(1,'#fff9df00')
   e(0,0,30,30,glow)
   e(0,0,8.6,8.8,'#fbf9f2',0,'#d3cfd481',1.8)
   e(-1,-1,6.7,6.7,'#ffffff')
  })
 }
 head(p)
}
function sparks(p){
 const [x,y,angle,r,kind=0,opacity=1]=p.sparks
 at(x,y,angle,()=>{
  g.globalAlpha=opacity
  const c=kind===1?'#cab2f8':kind===2?'#fef3d7':'#e7eefc'
  for(const [a,b,sz] of [[-r*.25,-r*.08,3],[r*.28,-r*.49,2.7],[-r*.65,-r*.85,1.8],[r*.52,.22*r,2.5]]){
   path('M '+a+' '+(b-sz*2)+' q 0 '+(sz*2)+' '+sz+' '+(sz*2)+' q '+(-sz)+' 0 '+(-sz)+' '+(sz*2)+' q 0 '+(-sz*2)+' '+(-sz)+' '+(-2*sz)+' q '+sz+' 0 '+sz+' '+(-sz*2),c)
  }
 })
}
function pose(f={}){
 return {head:[-15,-1,-7,-.92],hip:[-1,37],feet:[-9,59,-4,23,58,-4],
  tips:{f:[-9,52,11,6],b:[28,48,16,-9]},nail:[-26,17,-15.5,264,77,26],...f}
}
function paint(ctx,p,layer='both'){
 if(p.lift && layer!=='steel'){
  ctx.save();ctx.translate(0,-p.lift);paint(ctx,{...p,lift:0},layer);ctx.restore();return
 }
 g=ctx;g.lineJoin='round';g.lineCap='round'
 if(p.scene){require('./situations').draw(ctx,p,layer,paint);return}
 if(p.artFX){require('./arts').draw(ctx,p,layer,paint);return}
 if(p.native!=null){
  if(p.parked && layer!=='body')parts.weapon(g,p)
  if(layer!=='steel')parts.native(g,p)
  return
 }
 if(p.void){shade.draw(g,p);return}
 if(layer!=='body'){
  if(p.speed)streaks(p)
  parts.weapon(g,p)
 }
 if(layer!=='steel'){drawBody(p);if(p.sparks)sparks(p)}
}
module.exports={paint,pose}
