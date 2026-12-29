'use strict'
// Preserve the Godhome face, eye reflections, cloak and lines. The actor's
// forward side is screen left in the atlas. Only mirror an entire silhouette.
const {Path2D}=require('@napi-rs/canvas'),parts=require('./parts')
const N=(native,mirror=false,dy=0)=>({native,mirror,dy,pin:'air'})
const G=gesture=>({scene:{gesture}})
const rest=(tilt,y,x=-33)=>G({id:118,rest:true,tilt,y,x})
const back=(id,a,mirror=false,sweep=false)=>G({id,a,mirror,sweep})
const front=(id,a,mirror=false,sweep=false,len=233)=>G({id,a,mirror,sweep,len,front:true})
const ground=(id,y=55,a=0,w=12)=>G({id,ground:true,y,a,w})
const upBack=raise=>G({id:46,a:7,raise})
const strong=beat=>G({id:beat===5?78:54,strong:beat})
function through(g,cut,id,x,y){
 g.save();g.clip(new Path2D(cut));parts.native(g,{native:id,pin:'air',dx:x,dy:y});g.restore()
}
module.exports=function(clips){
 function set(key,fps,poses,ticks,loop=-1,title,fallback='Challenge'){
  let c=clips.find(c=>c.key===key)
  if(!c){
   c={key,title,group:clips.find(v=>v.key==='Challenge').group,fallback}
   clips.push(c)
  }
  Object.assign(c,{fps,poses,ticks:ticks||poses.map(()=>1),loop,split:false})
 }
 // Hornet's flat hold, then the Knight's supported pause before standing.
 // 69 supplies the long hem and supporting hand. Keep the resting face
 // in the same three-quarter view as 118, the first intact kneeling drawing.
 const flat=rest(-34,33,-26),settle=rest(-18,32,-28),elbow=rest(-7,32,-29)
 const kneel=ground(118),brace=ground(74),ready=ground(69,47,-3,25),liftNail=ground(67,34,-16,53)
 const push=[kneel,ready,liftNail,N(2),N(0),N(1),N(7),N(6)]
 const rise=[flat,flat,settle,elbow,kneel,brace,...Array(7).fill(brace),...push]
 set('Prone',12,[N(0),N(2),liftNail,settle,flat])
 set('FullyProne',30,[flat])
 set('Rise',12,rise)
 set('GroundWake',18,[flat,rest(-33,32,-26),rest(-31,32,-27),...rise.slice(2)],[25,1,1,...rise.slice(2).map(()=>1)])
 set('Recover',16,[brace,...push],[12,1,1,1,1,1,1,1,1])
 set('RegainFeet',12,[ready,liftNail,N(2),N(0),N(1),...[7,6,5,8,7,6,5,8,7].map(id=>N(id))],null,5)
 // #137 and #139 retain their original timing. For the host's back
 // variants the opposite shoulder leads. The Q variant has no cut at all.
 const right=back(46,6),left=back(46,6,true)
 const wind=back(47,-24),up=back(47,-74)
 const swing=back(53,-11,false,true),follow=back(46,4,false,2)
 const lift=back(47,-74,true),stroke=back(53,-11,true,true),end=back(46,4,true,2)
 set('Challenge',12,[N(1),wind,wind,wind,wind,back(47,-40),lift,stroke,end,left,left,left])
 set('ChallengeEnd',12,[back(47,-57,true),N(1)])
 const held=[right,back(46,6.3),back(46,6.5),back(46,6.3),right]
 const straight=[wind,up,swing,follow,...held]
 set('TauntBack',12,[N(7),N(0),...straight],null,6,'挑战 · 回身')
 set('TauntStraight',12,straight,null,4,'挑战 · 背身')
 set('TauntQuiet',12,[wind,up,...held],null,2,'挑战 · 快速背身')
 set('TauntUp',12,[upBack(0),upBack(2),upBack(4),upBack(4),upBack(3)],null,1,'挑战 · 背身抬头')
 set('BackReturn',12,[wind,N(0),N(1),N(7)],null,-1,'挑战 · 回身收刀','ChallengeEnd')
 // Normal Taunt has 23 exposures at 24 Hz. Only two ticks show a slash.
 set('Taunt',24,[N(7),N(6),N(0),N(62),N(64),front(54,-16,false,true),front(54,3,false,2),N(54),N(63),N(63),N(63),N(54),front(54,-12)],
     [2,2,2,2,1,1,1,2,2,2,2,2,2],-1,'挑战 · 正面')
 set('TauntReturn',12,[front(54,-28),N(62),N(1),N(7)],null,-1,'挑战 · 正面收刀','ChallengeEnd')
 set('ChallengeStrong',12,[N(7),front(54,-16),strong(3),strong(4),strong(5),front(78,-9),front(78,-9.3),front(78,-9.5),front(78,-9.3),front(78,-9)],null,5,'挑战 · 强势')
 set('StrongReturn',12,[front(78,-10),N(1),N(7),N(6)],null,-1,'挑战 · 强势收刀','ChallengeEnd')
}
// A single Godhome nail turns edge-on behind the supporting hand.
// Its length stays fixed as the body rolls and the shoulder rises.
function floorNail(g,y=55,a=0,w=12){
 parts.weapon(g,{nail:[-17,y,a,253,w,32],stride:true})
}
const body54='M-40 -30 H72 V90 H-31 V31 Q-23 31 -26 22 Q-30 10 -22 2Z'
function sweepBlade(g,p,nail){
 const base={nail,stride:true,head:[4,11,0]}
 if(p.sweep!==2){
  parts.weapon(g,p.sweep?{...base,phaseBlade:3,trail:[0,0,0,-60,0]}:base)
  return
 }
 // At release only a short reflection remains over the last third.
 parts.weapon(g,base)
 g.save()
 const [x,y,a,len]=nail
 g.translate(x,y);g.rotate(a*Math.PI/180)
 g.scale((len+24)/289,.30)
 g.globalAlpha=.76
 g.translate(-85,-286)
 through(g,'M168 0 H377 V263 L169 236Z',53,35,243)
 g.restore()
}
// Godhome's backswing is foreshortened into the horizontal plane.
// The three masks follow the chest, outer edge and tip in that order.
function crossFlash(g,beat){
 g.save()
 // Sample the unbroken top of the original Godhome sweep. Taper the
 // projected ends rather than clipping an upright fan at the ground.
 const cut=beat===3?
  'M-148 -19 Q-37 43 125 32 Q77 43 16 43 L39 47 Q-75 43 -148 -19Z':
  beat===4?
  'M-20 34 C92 26 197 -10 46 -21 C284 -35 234 43 -22 38 Q42 34 65 26Z':
  'M63 -4 Q214 -33 280 -7 Q231 -19 139 -7 L164 -12 Q124 -11 63 -4Z'
 g.clip(new Path2D(cut))
 g.translate(beat===3?-20:beat===4?80:180,beat===3?168:beat===4?181:171)
 g.scale(beat===3?.80:.77,.72)
 parts.native(g,N(52))
 g.restore()
}
module.exports.paint=function(g,p){
 g.save()
 if(p.ground){
  floorNail(g,p.y,p.a,p.w);parts.native(g,N(p.id))
 }else if(p.strong){
  if(p.strong===5){
   parts.weapon(g,{nail:[17,24,-9,233,64,26],stride:true})
   crossFlash(g,5)
   parts.native(g,N(78))
  }else{
   through(g,body54,54,0,0)
   crossFlash(g,p.strong)
  }
 }else if(p.rest){
  floorNail(g)
  g.translate(-62,-26)
  through(g,'M23 75 L44 65 L57 53 Q75 54 109 64 V94 H23Z',69,61,26)
  g.translate(62+p.x,26+p.y);g.rotate(p.tilt*Math.PI/180);g.translate(-34,-49)
  through(g,'M0 0 H74 V44 Q63 55 55 56 Q42 71 23 71 L0 72Z',118,63,17)
 }else if(p.front){
  if(p.mirror)g.scale(-1,1)
  if(p.id===54)g.scale(-1,1)
  const x=p.id===54?26:17
  const y=p.id===54?18:24
  sweepBlade(g,p,[x,y,p.a,p.len,Math.round(p.len*.276),26])
  if(p.id===54){
   g.scale(-1,1)
   through(g,body54,54,0,0)
  }else parts.native(g,N(p.id))
 }else{
  if(p.mirror)g.scale(-1,1)
  if(p.id===47){
   sweepBlade(g,p,[42,30,p.a,210,58,24])
   through(g,'M-51 -50 H47 V21 L52 45 L48 87 H-51Z',47,0,0)
  }else drawGrip(g,p)
 }
 g.restore()
}
// The hand, near half of the shaft, shoulder, head and cloak are a
// single unscaled native drawing. #53 is the actual cut, #46 its rest.
// Projection begins inside the exposed metal, away from the fingers.
function drawGrip(g,p){
 const cut=p.id===53
 const px=cut?35:36,py=cut?243:25
 const ax=cut?94:101,ay=cut?286:69
 const w=cut?281:283,sx=(270-ax+px)/w
 const slope=cut?9/w:-16/w
 const tip=cut?3:p.sweep===2?52:Math.min(60,57+(p.a-6)*3)
 const pitch=(tip-(ay-py))/w
 g.translate(-px,-py)
 if(p.raise){
  const a=-p.raise*.015
  g.translate(36,84);g.rotate(a);g.translate(-36,-84)
 }
 // Project the two faces about the blade axis. Its underside rests on
 // the ground without raising the wrist. Follow-through has a short glint.
 const weapon=cut?'M94 277 H100 L104 269 L108 248 L106 215 H94 V0 H390 V350 H94Z':
    'M101 59 L104 56 L104 19 H390 V115 H101Z'
 for(const top of [true,false]){
  const sy=top ? .84 : .44
  g.save();g.translate(ax,ay)
  g.transform(sx,pitch-slope*sy,0,sy,0,0)
  g.beginPath();g.moveTo(0,top?1:-.5)
  g.lineTo(300,slope*300+(top?1:-.5))
  g.lineTo(300,top?-350:145);g.lineTo(0,top?-350:145);g.closePath();g.clip()
  g.translate(-ax,-ay)
  through(g,weapon,p.id,px,py)
  g.restore()
 }
 const body=cut?'M0 0 H106 V253 L103 265 L100 272 L97 276 Q106 275 106 285 Q106 294 96 294 L94 295 V310 H0Z':
   'M0 0 H104 V52 L101 57 L102 59 Q115 58 115 68 Q115 78 105 77 L101 78 V92 H0Z'
 through(g,body,p.id,px,py)
 if(p.sweep===2){
  g.save();g.translate(ax,ay)
  g.rotate(Math.atan2(tip-ay+py+8.7,270-ax+px))
  g.scale((270-ax+px)/280,.30)
  g.globalAlpha=.76
  g.translate(-94,-294)
  through(g,'M168 0 H377 V263 L169 236Z',53,35,243)
  g.restore()
 }
}
