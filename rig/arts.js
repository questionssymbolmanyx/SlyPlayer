'use strict'

// Supplementary motions B1–B6. Coordinates follow GG_Sly, 64 pixels / unit.
// Knight clip numbers below document timing and pose references only. All
// sprite samples are from Sly. None of the effects here creates a hitbox.
module.exports=function(clips){
 const byKey=new Map(clips.map(c=>[c.key,c]))
 function track(key,fps,loop,poses){
  const c=byKey.get(key)
  if(!c)throw Error('Missing art motion '+key)
  if(c.split||!poses.length||loop>=poses.length)throw Error('Invalid art motion '+key)
  // Timelines can share a drawing (e.g. Focus Get and Focus Get Once), but
  // post-processing one track must never change an adjacent track's anchors.
  c.poses=poses.map(p=>JSON.parse(JSON.stringify(p)))
  c.ticks=poses.map(()=>1)
  c.fps=fps
  c.loop=loop
 }
 const feet=[-11,60,-3,20,60,-4],brace=[-18,60,-5,25,60,-4]
 const tucked=[-14,44,-4,17,52,-4],hang=[-8,55,-2,9,56,-2]
 const one=(head,face,coat,hip,legs,nail,extra={})=>({
  head:[...head,face===80||face===49?0:-.88],face,coat,hip,feet:legs,nail,
  tips:{f:[-10,52,11,6],b:[28,48,15,-9]},...extra
 })
 const still=(id,pin='ground',coat='idle')=>
  one([-15,-1,-7],7,coat,[-1,37],feet,null,{native:id,pin})
 const air=(id,coat)=>still(id,'air',coat)
 const fx=(p,artFX)=>({...p,artFX})
 const nail=(x,y,a)=>[x,y,a,264,76,28]
 const arc=(x,y,a)=>[x,y,a,253,72,27]
 const idle=still(7),low=still(6,'ground','idleLow')

 // 49 / 50 / 51 / 53. The shoulder barely moves during a focus loop.
 // Shaking out the cape, not straightening up, signals the heal.
 const focus=[
  idle,low,
  ...['idleLow:-10','idle:-5','idleLow:-1','idle:3','idleLow:-6'].map((coat,i)=>
   one([-17,7,-12],7,coat,[0,40],brace,nail(-24,22,-14),
    {other:[-22,32,3],sparks:[-14,29,24*i,29,0,.48]}))
 ]
 const burst=['fanRise:1:.97','fanRise:10:.94','fanTrail:-4:.98','ready:9:.90','idleLow:9:.90'].map((coat,i)=>
  one([[-23,-22,-20,-18,-17][i],[10,9,7,5,6][i],[-19,-17,-13,-10,-11][i]],i<2?25:7,coat,
   [0,40],brace,nail(-24,[23,23,22,21,22][i],[-10,-10,-12,-13,-14][i]),
   {other:[-22,32,3],sparks:[-9,21,19*i,52+i*7,0,.8-i*.12]}))
 track('Focus',12,2,focus)
 track('Heal',12,6,[burst[0],...burst,...focus.slice(2)])
 track('FocusEnd',12,-1,[focus[2],low,idle])
 track('FocusPulse',21.74,-1,burst)

 // 70 and 115 use the same two opening drawings. Move the leading foot up
 // under the mask before casting. The cast itself floats almost in place.
 const prep=[
  one([-17,7,-14],7,'idleLow:4',[-2,39],[-15,52,-5,21,56,-4],nail(-25,21,-14)),
  one([-20,9,-18],7,'leap:-8:.9',[-3,40],[-18,51,-5,20,56,-4],nail(-24,23,-18)),
  one([-23,10,-22],25,'front:-19:.82',[-1,39],[-16,49,-6,17,54,-4],nail(-21,24,-24))
 ]
 track('CastPrep',30,-1,prep)
 track('WailPrep',20,-1,prep.slice(0,2))

 // 69 / 100. One anticipatory lean, four beats of recoil and a catch.
 // Do not paint an extra projectile, since the projectile is a live object.
 const shot=[
  one([-18,1,-12],25,'ready:10',[0,33],[-24,48,0,-2,56,3],arc(-11,14,-6),{other:[-42,17,0]}),
  one([9,-3,15],18,'run:3',[1,32],[-14,45,-4,1,55,1],arc(13,17,-2),{other:[-29,11,-3]}),
  one([12,-2,14],25,'rush:6',[4,32],[-2,55,-3,21,56,-2],arc(16,18,1),{other:[-27,12,-2]}),
  one([11,-3,13],25,'run:6',[4,31],[-1,49,-4,24,52,-3],arc(16,18,0),{other:[-28,10,-3]}),
  one([9,-2,10],18,'runLift:5',[3,32],[-2,52,-4,20,55,-2],arc(14,18,-2),{other:[-28,12,-1]}),
  one([-6,0,-6],7,'idleLow:-17',[0,33],tucked,arc(-2,16,-7),{other:[-30,17,-3]})
 ]
 track('Fireball',20,-1,shot)
 track('ShadeSoul',20,-1,shot.map((p,i)=>fx({...p,nail:null},{
  shade:[.59,1,1,1,1,.14][i],eyes:i===0?.65:i===5?.40:1,flow:'cast',i
 })))

 // 112 / 116. Air Roar 2 has the same three beats of lifted / flattened /
 // settling fabric. Preserve both passes, including the original mask.
 const roar=[still(157,'ground','strike'),still(154,'ground','wall'),still(151,'ground','drop')]
 const onset=one([0,4,0],80,'front:0:.84',[0,35],hang,arc(-16,19,-10))
 track('Wail',20,1,[onset,...roar,...roar])
 const scream=[
  one([0,10,0],49,'front:0:.76',[0,34],[-11,43,-2,11,44,-2],null,{scaleY:.87}),
  ...['front:2:.70','front:-5:.69','front:-4:.70'].map((cloth,i)=>
   one([0,-3+i,0],80,cloth,[0,31],hang,null))
 ]
 track('Abyss',20,1,[0,1,2,3,1,2,3].map(i=>fx(scream[i],{shade:1,eyes:1,flow:'cry',i})))
 track('WailEnd',20,-1,[shot[5]])
 track('AbyssEnd',20,-1,[fx({...shot[5],nail:null},{shade:.55,eyes:.78,flow:'cast',i:5})])

 // 91 / 92 / 93. Legs open as the mask pitches towards the floor. Use the
 // uninterrupted Godhome Stomp drawing on the dive and the impact beat.
 const lift=[
  air(29,'leap'),
  one([-8,-7,-4],25,'ready:3',[0,27],[-26,38,-3,20,52,-2],arc(-5,12,-4),{other:[-38,6,1]}),
  one([-6,-7,-1],49,'runLift:-9',[1,25],[-28,37,-4,20,50,-2],arc(0,10,-13),{other:[-37,8,0]}),
  one([-5,-9,0],49,'runLift:-12',[0,25],[-27,38,-4,16,48,-3],arc(4,8,-25),{other:[-36,8,-2]}),
  one([-3,-11,0],49,'fanRise:5:.83',[0,21],[-26,37,-6,14,42,-3],arc(9,8,-44),{other:[-32,12,-3]})
 ]
 const diving={...still(23,'ground','dive'),dy:5}
 const landed=one([0,31,0],49,'strike:4:.94',[0,47],[-27,59,-3,27,59,-2],arc(5,31,-58),
  {other:[-13,54,-3],scaleY:.92,fold:'strike!:4:.94',artFX:{}})
 const rise=one([-9,17,-5],25,'idleLow:-9:.89',[0,43],brace,nail(-21,26,-28))
 track('QuakePrep',20,-1,lift)
 track('QuakeFall',20,0,[diving,{...diving,dy:2},diving])
 track('QuakeLand',12,-1,[diving,...Array(6).fill(landed),rise,low])

 // 111. A second recoil before the final crouch belongs to the upgraded
 // landing only. Do not extend the regular Quake landing or its effects.
 const recoil=[
  [0,32,0], [0,27,0], [0,15,0], [5,-1,13], [10,-5,26], [6,-6,31],
  [-3,10,-20], [0,30,0], [0,35,0], [0,34,-3], [1,35,-6], [1,32,-9]
 ]
 const darkLanding=recoil.map((head,i)=>{
  const up=i>=2&&i<=6
  const p=one(head,up?80:49,up?'front:0:.69':'strike:0:.78',[0,up?35:47],
   up?tucked:landed.feet,null,{scaleY:up?1:.86,fold:up?null:'strike!:0:.78'})
  return fx(p,{shade:1,eyes:1,flow:'land',i})
 })
 track('QuakeLandDark',20,-1,[...darkLanding,fx({...rise,nail:null},{shade:.6,eyes:.7}),low])

 // 162 / 21 / 146. The dream focus is held at the chest, brought round
 // the near shoulder and then anchored behind the body. Its position follows
 // the hand rather than the sprite bounds, which change as the blade grows.
 function relic(p,x,y,a=0,light=0){
  return fx({...p,other:[x,y,-2]},{relic:[x,y,a,light]})
 }
 const hold=(x,y,angle,cloth,grip=[17,20],bladeAngle=-8,light=0,face=7)=>
  relic(one([x,y,angle],face,cloth,[2,39],brace,arc(grip[0],grip[1],bladeAngle)),
   ...grip,bladeAngle,light)
 const start=[
  hold(-12,1,-7,'idle',[-23,28],-14),
  hold(-7,6,-6,'idleLow',[-32,22],-10,0,49),
  hold(-12,5,-9,'idleLow',[-29,19],-12,0,25),
  hold(-14,5,-8,'idleLow',[-7,22],-10)
 ]
 const winding=['idleLow:-13','run:7:.86','runLift:4:.87','runLift:-6:.94',
  'ready:-1:.82','run:7:.86','runLift:4:.87'].map((cloth,i)=>
   hold(-17,4,-9,cloth,[20,23],-6,[.08,.09,.10,.15,.16,.18,.20][i]))
 track('DreamStart',12,-1,start)
 track('DreamCharge',12,-1,winding)
 track('DreamCancel',18,-1,[hold(-14,5,-10,'idleLow',[9,26],-8),start[0],idle])
 track('DreamReady',12,-1,[
  hold(-17,4,-9,'runLift:-6:.94',[20,23],5,.46),
  hold(-17,4,-9,'run:4:.96',[21,22],7,.72),
  hold(-19,6,-10,'runLift:0:.96',[20,15],-8,.83),
  hold(-20,10,-12,'ready:-4:.91',[18,10],-19,.93),
  hold(-22,14,-14,'ready:-9:.90',[17,6],-31,1)
 ])

 // 147 begins on the low horizontal sweep, without the high regular arc.
 // Keep the white reflection off the mask as the hand recoils.
 const cut=[
  fx(still(51,'ground','strike'),{glint:[-45,18,-.14,269,1]}),
  fx(still(51,'ground','strike'),{glint:[-45,18,-.14,228,.83]}),
  fx(still(54,'ground','idleLow'),{glint:[-43,19,-.14,153,.59]}),
  fx(still(63,'ground','strike'),{glint:[-41,19,-.04,68,.32]}),
  still(63,'ground','strike'),still(64),still(62),still(1),low,idle
 ]
 track('DreamCut',18,-1,cut)

 // 125 and 205: the first two low poses match, then the setting animation
 // drops to the floor while the warp opens into a suspended frontal loop.
 const braceGate=[
  relic(one([-8,14,-13],49,'ready:-6:.8',[0,42],[-22,60,-4,24,60,-3],null),14,31,-10,.08),
  relic(one([-10,17,-14],49,'ready:-13:.84',[1,44],[-22,60,-5,25,60,-3],null),16,21,-18,.13)
 ]
 const spread=[
  relic(one([-8,-9,-10],49,'runLift:-6:.93',[0,26],[-20,37,-4,23,49,0],null),21,0,-31,.2),
  relic(one([-6,-3,-9],49,'run:-8:.93',[1,31],[-17,43,-5,19,54,-1],null),19,14,-21,.33)
 ]
 const setLoop=['strike:2:.95','strike:-8:1','strike:-3:.97'].map((coat,i)=>
  relic({...landed,nail:null,coat,head:[-1,29,0,0]},0,50,15*i,.44+i*.13))
 track('DreamGate',12,5,[...braceGate,...spread,
  relic({...landed,nail:null,coat:'dive:0:.74'},0,49,-6,.76),...setLoop])
 track('GateSetEnd',12,-1,[relic({...rise,nail:null},-8,43,0,.12),low])
 const spring=one([-8,9,-11],49,'brake:-5:.85',[0,34],[-17,52,-4,17,50,-4],null)
 const fan=['strike:-3:1.03','strike:-10:1.06','strike:3:1.04',
  'strike:9:1.01','strike:4:1.06','strike:-7:1.05']
 const raised=(head,coat,i)=>one(head,80,coat,[0,30],hang,null,
  {fold:'strike!:'+[-6,0,7,2,-8,-11][i]+':1.02'})
 const float=fan.map((coat,i)=>
  relic(raised([0,-5+[1,0,-1,-1,0,1][i],0],coat,i),0,16,9*i,.3+.04*i))
 track('GateCharge',12,3,[...braceGate,relic(spring,12,27,0,.21),...float])
 track('GateCancel',12,-1,[spread[0],braceGate[1],braceGate[0]])

 // 206 and 208 mirror the five warp drawings. The final cel of 208 is
 // the folded landing, not a resumed stand. 164 has its own forward fold.
 const warp=[0,1,2,3,4].map(i=>fx(float[0],{...float[0].artFX,warp:i}))
 track('GateOut',15,-1,warp)
 track('GateIn',15,-1,[...warp.slice().reverse(),relic(spring,12,27,0,.21)])
 track('DreamLand',12,-1,[still(4,'ground','runLift'),still(2,'ground','ready'),
  still(0,'ground','idleLow'),still(1)])
 // 165. The head leads to the trailing side. Keep the collar attached by
 // rolling the *whole* stunned drawing, instead of turning the head alone.
 const roll=(p,turn,x,y,white=0)=>fx(p,{turn,x,y,white})
 track('DreamLift',12,-1,[
  roll(air(70,'drop'),78,0,-7,.55),roll(air(75,'drift'),76,1,-8,.39),
  roll(air(76,'drift'),65,3,-10,.24),roll(air(75,'drift'),83,1,-9),
  roll(air(70,'drop'),96,0,-6),roll(air(76,'drift'),102,4,-6)
 ])

 // 213 / 24 / 23. The same startled, open-eyed pose precedes both falls.
 // Keep impact anticipation separate: a still frame should not run through
 // the eight-beat roll before the native player starts the actual fall.
 const shock=one([1,0,-4],80,'brake:7',[0,33],[-12,55,-4,8,53,-1],null)
 track('SpikePrep',15,-1,[shock])
 track('HazardSpike',15,-1,[
  shock,air(70,'drop'),air(75,'drift'),
  roll(air(76,'drift'),45,0,5),roll(air(75,'drift'),74,0,6),
  roll(air(70,'drop'),108,1,6),roll(air(75,'drift'),136,2,5),
  roll(air(76,'drift'),159,2,4)
 ])
 track('HazardAcid',12,2,[
  shock,one([0,12,0],49,'turn:4:.94',[0,40],tucked,null),
  one([3,3,9],80,'brake!:5:.94',[0,35],[-15,52,-4,17,56,-4],null,{other:[-26,20,3]}),
  one([1,5,5],49,'wall:3:1.13',[1,34],[-12,56,-2,20,46,-5],null,{other:[14,8,-4]}),
  one([3,10,6],49,'turn:8:.91',[0,38],[-13,48,-6,18,56,-1],null,{other:[-19,6,-4]}),
  one([2,2,12],80,'brake:2:1.04',[1,33],[-17,46,-3,10,56,-2],null,{other:[22,12,2]})
 ])

 // 144. A held apex (the same KIS cel twice), then two stages of collapse.
 const thorn=[0,1,2,2,3,4].map(i=>fx(one(
  [[-4,-9,0,-2,-6][i],[-1,-9,-3,-1,5][i],[-11,15,22,11,0][i]],
  49,['fanRise:4:.89','wall:6','wall:-4','wall:-1','wall:1'][i],[0,30],tucked,null),{thorn:i}))
 track('Thorn',20,-1,thorn)

 // 163. Five beats tucked with the coat lifting, then three suspended
 // frames with an open mask and a returning soft light.
 track('DreamFade',12,5,[
  ...['runLift:-8','ready:-10','run:-9','runLift:-12','ready:-9'].map((coat,i)=>
   one([-9,4+i*.7,-13],49,coat,[0,30],[-12,41,-4,1,55,-2],null)),
  ...fan.slice(0,3).map((coat,i)=>fx(raised([0,1-i*2,6],coat,i),
   {white:[0,.42,.28][i]}))
 ])

 // 73: learning Abyss Shriek uses 747–753, another 751–753, then 754.
 // Keep the acquisition at 12 fps, separate from the 20 fps held spell.
 const cry=byKey.get('Abyss').poses
 track('LearnScream',12,-1,[...cry,...cry.slice(4,7),byKey.get('AbyssEnd').poses[0]])

 // 148: the body stays bowed as the shadow fans out over its back. The
 // eyes sit on the native bow cel's two eye centres throughout the surge.
 const bowed=still(85,'ground','idleLow')
 const veil=[.79,1,1,1,1,.79].map((shade,i)=>
  fx({...bowed,head:[-30,10,-37,-.88]},{flow:'learn',i,shade,eyes:1}))
 track('LearnShadow',12,-1,[...veil,bowed,still(86),still(87)])
}

// The following overlays are baked once into a complete tile by render.js.
// These small lights and afterimages are part of the player's silhouette.
// World-space projectiles, slash collisions and explosions stay in the game.
const {createCanvas}=require('@napi-rs/canvas')
const R=Math.PI/180, TAU=Math.PI*2
function ellipse(g,x,y,w,h,color,tilt=0){
 g.fillStyle=color
 g.beginPath();g.ellipse(x,y,w,h,tilt,0,TAU);g.fill()
}
function glow(g,x,y,w,h,color,alpha){
 g.save();g.translate(x,y);g.scale(w,h)
 const f=g.createRadialGradient(0,0,0,0,0,1)
 f.addColorStop(0,color);f.addColorStop(1,'#e5e6ff00')
 g.globalAlpha*=alpha
 ellipse(g,0,0,1,1,f);g.restore()
}

// A lifted cape opens on both sides, using the two edges of the original
// short slash mantle. The extra fold remains behind the shoulder.
function drawPose(g,p,paint){
 if(p.fold){
  const parts=require('./parts')
  const back={...p,coat:p.fold}
  parts.garment(g,back,0)
  parts.garment(g,back,1)
 }
 paint(g,p,'both')
}

// Tint the visible pixels only. Never composite 'source-atop' into the
// packed atlas: the silhouettes of neighbouring tiles would be affected.
let matte
function tinted(g,p,paint,color,amount){
 if(!matte)matte=createCanvas(248,216)
 const q=matte.getContext('2d')
 q.clearRect(0,0,248,216)
 q.save();q.translate(124,108);drawPose(q,p,paint);q.restore()
 q.save();q.globalCompositeOperation='source-atop'
 q.globalAlpha=amount;q.fillStyle=color;q.fillRect(0,0,248,216);q.restore()
 g.drawImage(matte,-124,-108)
}
function eyes(g,p,fx){
 const [x,y,a]=p.head
 const front=p.face===80||p.face===49
 g.save();g.translate(x,y);g.rotate(a*R);g.scale(p.scaleX||1,p.scaleY||1)
 g.globalAlpha*=fx.eyes
 for(const n of [-1,1]){
  const x0=front?n*20:n<0?-23:15,y0=front?-3:n<0?-1:-5
  const r=front?6:n<0?4:6.4
  glow(g,x0,y0,r*2.95,17,'#b8d3ff',.74)
  if(fx.flow==='cry')glow(g,x0,y0,31,10,'#eff1ff',.76)
  if(fx.flow==='land' && p.head[1]>18)glow(g,x0,y0-10,13,36,'#89aefc',.57)
  ellipse(g,x0,y0,r,front?6.8:8,'#fffefb',-.09*n)
 }
 g.restore()
}

// Four folds in the void mantle have individually staggered tips. Separate
// left/right fans for the upward cast, a single wake for a horizontal cast,
// and an upward plume that closes around the body after the second impact.
function stream(g,x,y,angle,length,width,k){
 g.save();g.translate(x,y);g.rotate(angle*R)
 g.scale(length/100,width/50)
 g.fillStyle='#030207'
 for(let j=0;j<4;j++){
  const d=j-1.5,t=k*1.31+j*1.83
  const x=[81,104,93,76][j]+9*Math.sin(t)
  const y=d*18+8*Math.cos(t),curl=13*Math.sin(t+.7)
  // Taper each ribbon along one continuous spline. Leave an open wedge
  // between tips so the folds read separately at normal scale.
  const a=d*4,b=d*13+7*Math.sin(t),c=y+curl
  g.beginPath();g.moveTo(-10,a-6)
  g.bezierCurveTo(23,a-9,34,b-7,49,b-4)
  g.bezierCurveTo(61,b-3, x-13,c-4,x,y)
  g.bezierCurveTo(x-11,c+3,62,b+3,49,b+5)
  g.bezierCurveTo(34,b+8,21,a+10,-10,a+6)
  g.closePath();g.fill()
 }
 g.restore()
}
function mantle(g,p,fx){
 const {flow,i}=fx
 const [x,y]=p.head
 if(flow==='cast'){
  stream(g,x+14,y+18,[-3,1,-7,1,9,6][i],[53,128,117,109,94,66][i],
   [33,71,44,56,51,34][i],i)
 }else if(flow==='cry'){
  const reach=[130,94,79,83][i]
  stream(g,10,y+18,-9,reach,46,i)
  stream(g,-10,y+18,189,reach*.96,46,i+1)
 }else if(flow==='learn'){
  // A tight fold, two rising lashes, and a retreat around the mask.
  // The last two beats expose the native hem before the light goes out.
  if(i===0||i===5){
   stream(g,-6,28,-2,55,34,i)
  }else{
   stream(g,-4,25,[-1,-52,-24,-35,-43][i],[0,115,113,109,84][i],61,i)
   stream(g,2,24,[0,-114,-123,-84,-69][i],[0,111,113,102,86][i],57,i+2)
  }
 }else if(flow==='land'){
  if(i<2||i>6){
   const angle=[-90,-89,0,0,0,0,0,-86,-94,-91,-87,-83][i]
   const span=[116,91,0,0,0,0,0,96,107,94,88,68][i]
   stream(g,x,y-4,angle,span,64,i)
  }else{
   stream(g,x-8,y+12,[0,0,188,184,193,207,215][i],59,42,i)
   stream(g,x+8,y+12,[0,0,-7,6,12,24,-19][i],76,46,i+1)
  }
 }
}

// Keep a central, legible Sly during the thorn reflex. Long barbs occur on
// only two of the six cels and never become a permanent ring round the body.
function thorns(g,i){
 const length=[48,178,255,204,144][i]
 const spread=[.51,.85,1,.91,.81][i]
 g.save();g.translate(0,18);g.fillStyle='#020105'
 const angles=[-162,-122,-93,-68,-21,-6,32,59,82,115,151,180]
 for(let n=0;n<angles.length;n++){
  if(i===0 && n%2)continue
  g.save();g.rotate((angles[n]+(i-2)*5*Math.cos(n))*R)
  const l=length*(.78+.18*Math.cos(n*2.9+i)),s=n%2?1:-1
  g.scale(l/200,spread*s)
  g.beginPath();g.moveTo(0,-10)
  g.quadraticCurveTo(42,-22,91,-18)
  g.lineTo(84,-24);g.lineTo(105,-19)
  g.quadraticCurveTo(139,-19,152,-24)
  g.lineTo(148,-28);g.lineTo(161,-26)
  g.quadraticCurveTo(188,-32,200,-45)
  g.quadraticCurveTo(184,-18,139,-11)
  g.lineTo(155,-8);g.lineTo(119,-7)
  g.quadraticCurveTo(90,-4,77,0)
  g.lineTo(91,4);g.lineTo(64,3)
  g.quadraticCurveTo(33,4,0,14);g.closePath();g.fill()
  g.restore()
 }
 g.restore()
}

// Small fluted pommel at the player's hand, with a soft near-white
// reflection along the existing blade. No extra arc beyond the swing.
function gem(g,[x,y,a,t],blade){
 g.save();g.translate(x,y);g.rotate(a*R)
 if(t>0)glow(g,0,0,20+t*15,20+t*15,'#ffe9ee',t*.74)
 if(blade && t>.3){
  const l=(t-.3)*149
  glow(g,l*.46,0,l*.74,14,'#ffe2f1',t*.84)
  g.globalAlpha=t*.85
  g.fillStyle='#fff8f3';g.beginPath()
  g.moveTo(2,-5);g.quadraticCurveTo(l*.5,-3,l,0)
  g.quadraticCurveTo(l*.46,2,2,5);g.fill()
  g.globalAlpha=1
 }
 ellipse(g,0,0,10.3,10.6,'#090712')
 ellipse(g,0,0,8.1,8.5,'#bcb0c1')
 ellipse(g,0,0,6.9,7.2,'#292535')
 for(let j=0;j<6;j++){
  g.rotate(TAU/6)
  ellipse(g,4,0,2.6,.9,'#e1dbe8',-.34)
 }
 ellipse(g,0,0,2,2,'#fffbf6')
 if(t>.12)glow(g,0,0,14,14,'#fff6eb',t)
 g.restore()
}
function gleam(g,[x,y,r,len,opacity]){
 g.save();g.translate(x,y);g.rotate(r)
 glow(g,-len*.52,0,len*.57,20,'#ffeaf4',opacity*.71)
 g.globalAlpha*=opacity
 ellipse(g,-len*.48,0,len*.48,3.5,'#fffdf5')
 for(const [u,v] of [[.1,-8],[.17,8],[.22,-3],[.39,-16],[.32,6],[.56,-10],[.61,-19]]){
  ellipse(g,-u*len,v,1.8,1.8,'#f9f1fa')
 }
 g.restore()
}
function portal(g,i){
 const w=i===3?6.4:2,h=i===3?132:100
 glow(g,0,0,w*6,h*1.19,'#ffdffa',.72)
 glow(g,0,0,w*2,h,'#fff5fb',.94)
 ellipse(g,0,0,w*.45,h*.91,'#fffdf5')
 if(i===3){
  ellipse(g,-3,-7,.86,94,'#ffe4f8',.025)
  ellipse(g,3,9,.86,103,'#fff6fe',-.026)
 }
}
module.exports.draw=function(g,p,layer,paint){
 const {artFX:f,...base}=p
 if(layer==='steel')return
 g.save()
 if(f.turn){
  g.translate(f.x,f.y);g.rotate(f.turn*R)
 }
 if(f.warp>=3){
  portal(g,f.warp)
 }else{
  if(f.flow)mantle(g,p,f)
  if(f.thorn!=null)thorns(g,f.thorn)
  const light=f.warp!=null?[.18,.77,1][f.warp]:f.white||0
  if(light)glow(g,0,1,91,90,'#f8efff',Math.min(.79,light))
  if(f.shade)tinted(g,base,paint,'#020106',f.shade)
  else if(light)tinted(g,base,paint,'#fffdfd',light)
  else drawPose(g,base,paint)
  if(f.relic && f.warp!==2){
   g.save()
   if(f.warp!=null)g.globalAlpha*=(1-light)
   gem(g,f.relic,!!p.nail);g.restore()
  }
  if(f.glint)gleam(g,f.glint)
  if(f.eyes)eyes(g,p,f)
 }
 g.restore()
}
