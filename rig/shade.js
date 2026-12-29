// Shadow-only animation pass, authored at 64 px per world unit.
// Local -x is travel. The native burst, motes, cooldown and damage remain in KIS.
'use strict'
const {createCanvas,loadImage,Path2D}=require('@napi-rs/canvas')
const path=require('path')
let ink
const K='#010104',R=Math.PI/180
async function load(){ink=await loadImage(path.join(__dirname,'undertow.png'))}
function shape(g,d,col=K){
 const p=new Path2D(d);g.fillStyle=col;g.fill(p)
}
function oval(g,x,y,w,h,c=K,angle=0){
 g.beginPath();g.ellipse(x,y,w,h,angle*R,0,2*Math.PI);g.fillStyle=c;g.fill()
}
function prepare(p,key,i){
 const down=key==='ShadeDown'||key==='ShadeDrill',quake=key==='QuakeDark'
 const sharp=key==='ShadeSharp'||key==='ShadeDrill'
 // Alternate dashes share the compact onset and the final recovery.
 const point=sharp && i>=1 && i<=(down?4:3)
 const axis=quake||down&&i!==0
 const h=axis?[0,quake?22:26,-75]:[[-15,-21,-26,-24,-18,-15,-9][i],[7,7,8,7,6,5,4][i],-11]
 p.head=[...h,-.91];p.hip=axis?[0,-4]:[4,19]
 p.void={down,axis,point,quake,id:i}
}
// Black velvet core, with open cuts between the flying ends of the cloak.
// Four differently phased line drawings, also used for the rising plume.
const hems=[
 'M-13 -13 C15 -12 38 -43 70 -31 Q101 -18 126 -36 C106 -8 83 -23 69 -17 C56 -11 58 -4 44 -4 C79 -13 103 8 143 -10 Q125 9 94 6 Q69 3 61 9 C93 12 95 28 127 17 Q104 38 76 23 Q62 16 49 19 Q69 31 86 28 Q51 45 20 20 L-10 13Z',
 'M-10 -10 C24 -18 40 -43 79 -33 Q52 -33 47 -16 C78 -28 104 -17 130 -34 Q110 -11 82 -9 Q63 -7 55 2 C90 -7 98 14 146 -10 Q115 19 81 12 Q62 9 54 14 C76 11 97 36 120 22 Q91 45 60 25 Q38 21 14 19 L-18 10Z',
 'M-13 -14 C26 -14 39 -35 68 -30 Q104 -26 122 -36 C107 -14 81 -27 65 -12 Q89 -15 104 -10 145 -24 Q126 -3 100 -1 Q82 0 62 8 C98 3 115 21 151 8 Q130 26 93 20 Q63 14 49 19 Q79 26 91 39 C71 27 44 40 16 21 L-10 12Z',
 'M-11 -14 C24 -13 55 -45 97 -36 Q74 -35 60 -20 C93 -31 103 -12 141 -25 Q125 -9 101 -10 C78 -10 75 0 60 2 Q99 -8 144 9 C109 3 85 21 60 14 Q88 30 119 17 C103 34 78 36 56 25 Q42 22 29 25 L-12 14Z'
]
function plume(g,s,drive){
 const {id:i,axis:v,quake:q,point:a,down}=s
 let row=(i+(v?1:0))%4
 const len=q?[146,138,144][i]:v?[72,113,146,149,134,98][i]:[68,134,188,180,150,112,52][i]
 const tall=q?1.11:v?(a?.93:1.03):[.69,.96,.69,.74,.91,.87,.52][i]
 g.save()
 g.translate(-1,v?0:5)
 g.scale(len/145,tall)
 // Fine texture is kept inside the trailing third, not across the eyes.
 if(drive>.12){
   g.save();g.globalAlpha=.72;g.drawImage(ink,0,row*256,1536,256,5,-37,167,74);g.restore()
 }
 shape(g,hems[row])
 oval(g,11,1,37,19)
 if(v&&down&&i<6){
   for(const [x,y,r] of [[130,-42,3.1],[146,26,2],[151,-28,2.8],[119,39,2.9],[114,-39,1.8],[154,0,2.3]]){
     const j=Math.sin(x*3+i*2)
     oval(g,x+j*8,y+j*5,r*1.6,r,K,j*18)
   }
 }
 g.restore()
}
// The nail's base vanishes into the cape at speed. Keep a single taper,
// varying its projection independently of the three main fabric folds.
function trailingNail(g,s){
 const {id:i,axis:v,quake:q}=s
 const len=q?[158,152,161][i]:v?[0,161,184,180,171,160][i]:[204,229,250,244,230,210,191][i]
 const half=q?17:v?19:[31,26,17,18,26,30,32][i]
 g.save()
 g.translate(v?7:13,v?8:4)
 if(s.down&&!v)g.scale(.53,.77)
 g.rotate((v?(q?1:[0,9,4,2,4,9][i]):[-9,-4,0,0,-4,-8,-14][i])*R)
 const x=v?17:30
 shape(g,'M-17 -7 L'+(x+5)+' -8 L'+(x+5)+' 8 L-17 7Z')
 shape(g,'M'+x+' '+(-half)+' L'+len+' 0 L'+(x+2)+' '+half+' Q'+(x-7)+' 1 '+x+' '+(-half)+'Z')
 if(!v&&(i===0||i>=5)){
  shape(g,'M'+(x+3)+' '+(4-half)+' L'+(len-7)+' 0 L'+(x+7)+' '+(8-half)+'Z','#10101d')
 }
 g.restore()
}
function halo(g,x,y,rx,ry,c){
 g.save();g.translate(x,y);g.scale(rx,ry)
 const gr=g.createRadialGradient(0,0,.02,0,0,1)
 gr.addColorStop(0,c);gr.addColorStop(1,'#d7e4ff00')
 oval(g,0,0,1,1,gr);g.restore()
}
function eye(g,x,y,rx,ry,reach,tilt,cold=false){
 const t=cold?'#9bb9ff95':'#f8f7ff88'
 halo(g,x+reach*.36,y,rx*2.1+reach*.66,ry*1.86,t)
 if(cold)halo(g,x+20,y,rx*2.2+13,ry*2.35,'#819ff785')
 if(reach>0){
  const gr=g.createLinearGradient(x-5,y,x+reach,y)
  gr.addColorStop(0,'#fffefd89');gr.addColorStop(.20,'#faffff68');gr.addColorStop(1,'#f7faff00')
  oval(g,x+reach*.47,y,reach*.59,ry*.94,gr)
 }
 oval(g,x,y,rx,ry,'#fffefb',tilt)
}
// Sharp Shadow has an unbroken point. Sly's swept feelers come back out
// of the folded hilt on release, with no metallic glint or drawn hit arc.
function wedge(g,s){
 const {id:i,axis:v}=s
 const d=v?[0,54,103,113,100][i]:[0,117,141,139][i]
 if(v&&i===1){
  // The blunt chin turns down a beat before it sharpens.
  oval(g,-16,0,32,33)
  shape(g,'M-33 -27 Q5 -43 47 -23 L55 17 Q15 39 -33 28Z')
  eye(g,-37,-12,8.2,5.1,11,-14)
  eye(g,-36,11,9,6.3,13,15)
  eye(g,-14,-17,5,3,9,-9)
  eye(g,-13,17,5.8,3.2,8,8)
  return
 }
 g.save();g.scale(d/133,v?1:[0,1,.82,.86][i])
 shape(g,'M-133 5 Q-93 -14 -56 -22 Q-66 -20 -39 -35 Q-40 -30 -30 -26 Q5 -34 49 -15 L79 2 Q44 28 4 25 Q-39 24 -66 32 L-57 25 Q-98 18 -133 5')
 shape(g,'M-75 -9 C-40 -15 -26 -48 11 -42 Q-10 -37 -27 -16 M-29 -18 Q10 -46 41 -39 Q11 -25 -2 -11')
 if(v)shape(g,'M-75 12 Q-27 27 -12 45 Q-21 27 7 21 L2 0Z')
 g.restore()
 if(v){
   for(let n=0;n<3;n++){
     const x=-d*(.78-.225*n),r=(i===1?1.12:.91)*(1-n*.095)
     for(const j of [-1,1])eye(g,x,2+j*(6+6.5*n),8*r,4.25*r,19,-j*12)
   }
 }else{
   const h=i===1?7:4.7
   for(let n=0;n<3;n++)eye(g,-d*(.80-n*.193),5-n*4,10-n,h-.65*n,39-4*n,-12)
 }
}
function face(g,s,drive){
 const {id:i,axis:v,quake:q}=s
 g.save()
 g.translate(v?(q?-23:-25):[-15,-21,-28,-26,-20,-17,-11][i],v?0:[6,8,10,10,8,6,3][i])
 // The two swept feelers are part of the silhouette even when the
 // front eye is compressed to a sliver in the smear drawing.
 if(v){
  shape(g,'M-17 -15 Q17 -57 47 -43 Q16 -46 -9 -11Z')
  shape(g,'M-13 14 C15 42 25 32 48 43 Q21 28 -5 11Z')
  oval(g,0,-1,24,30);oval(g,-1,-19,17,12);oval(g,-3,12,19,17)
  const w=q?6.4:6.7-drive*1.9
  eye(g,-15,-14,w*.92,5.2,q?14:drive*13,-21,q)
  eye(g,-15,10,w+1.6,7.2,q?17:drive*16,23,q)
 }else{
  const flat=1-.34*drive
  g.scale(1+.20*drive,flat);g.rotate((-10+10*drive)*R)
  shape(g,'M-15 -11 Q-12 -36 11 -38 Q-6 -32 -7 -11Z')
  shape(g,'M-4 -15 Q12 -46 43 -38 Q18 -35 3 -13Z')
  oval(g,-1,0,26,20);oval(g,-21,-1,9.5,16.6,K,10);oval(g,8,-5,17.7,18.7,K,-7)
  if(i===0||i>=4)shape(g,'M2 11 Q9 20 27 32 Q16 31 10 28 Q19 37 21 40 Q-8 30 -8 17Z')
  const r=drive*drive
  g.save();g.translate(-2,1)
  halo(g,drive*13,1,31+18*r,14+2*r,i===6?'#afcfff70':'#fffef936')
  eye(g,-21,1,3.2+2.3*r,6.3-r,4+31*r,-20,i===6)
  eye(g,2,-2,5.2+1.2*r,8.1-2*r,6+41*r,-19,i===6)
  g.restore()
 }
 g.restore()
}
// Bake a short shutter along the dash axis. The weighted slices are
// composited only when building the sprite sheet, never in the game.
const block=createCanvas(544,192),ctx=block.getContext('2d')
function draw(g,p){
 const s=p.void,{id:i,axis:v,point:a,quake:q}=s
 const drive=q?.4:v?[0,.49,.98,1,.84,.35][i]:[0,.48,1,.90,.34,.15,0][i]
 ctx.clearRect(0,0,544,192);ctx.save();ctx.translate(192,96)
 if(!a)trailingNail(ctx,s)
 plume(ctx,s,drive)
 if(a)wedge(ctx,s)
 else face(ctx,s,drive)
 ctx.restore()
 const blur=q?3:(v?9:15)*drive
 g.save()
 if(v)g.rotate(-90*R)
 else if(s.down)g.rotate(-37*R)
 if(blur>1){
   // A lightly feathered leading edge with progressively softer aft marks.
   for(const [dx,k] of [[1.8,.043],[1.23,.086],[.83,.15],[.51,.26],[.25,.43],[-.19,.25]]){
     g.globalAlpha=k;g.drawImage(block,-192+dx*blur,-96)
   }
 }
 g.globalAlpha=1-.28*drive
 g.drawImage(block,-192,-96)
 g.restore()
}
module.exports={load,prepare,draw}
