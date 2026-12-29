// Contextual poses. All timings are in the animation's own ticks. No physics
// or input is driven from these drawings. Coordinates are local, feet at 62.
'use strict'
const {Path2D}=require('@napi-rs/canvas')
const {pose}=require('./ink')
const Q=Math.PI/180
const whole=(native,pin='ground',patch={})=>({native,pin,...patch})
const rest=[12,22,8.45,234,65,30]
const armed=(id,nail=rest)=>whole(id,'ground',{parked:true,nail,stride:true})
const glow=(p,x,y,r,k)=>({...p,scene:{halo:[x,y,r,k]}})
module.exports=function(clips){
 function set(key,fps,loop,poses,ticks){
  const c=clips.find(v=>v.key===key)
  Object.assign(c,{fps,loop,poses,ticks:ticks||poses.map(()=>1)})
 }
 // KIS Idle Hurt takes two preparatory steps. The following ten frames
 // describe one shallow breath. Keep the gaze and roll, not a repeated blink.
 const pant=[0,2,4,5,6,6,5,4,3,2].map((n,i)=>pose({
   face:7,head:[-18-n*.65,6+n,-13-n*.8,-.8],hip:[2,38+n*.42],
   feet:[-14,60,-4,22,60,-5],coat:'idleLow:'+(-4+n*.9)+':.94',
   nail:[-21,19+n,-10+n*.67,261,72,29]
 }))
 set('HurtIdle',12,2,[whole(7),whole(6),...pant])
 const brace=[['idle',-9,2],['run:-2:.84',-4,6],['ready:4:.8',-5,7],['idleLow:1',-7,7],['idleLow:-1',-8,6],['idleLow:3',-7,6]]
 set('RoarLock',12,3,brace.map(([coat,x,y],i)=>pose({
   head:[x,y,[0,6,4,2,1,2][i],-.71],face:i===1?18:7,
   hip:[5,38],feet:[-19,60,-5,23,60,-6],coat,
   nail:[-20,22,-15-[0,8,5,4,3,4][i],259,71,28]
 })))
 const startLift=pose({head:[-21,15,-19,-.85],hip:[-1,43],face:7,coat:'idleLow:0:.82',
   nail:[-17,21,-5,254,70,29],feet:[-15,60,-3,21,60,-3]})
 const idle=[7,6,5,8,7,6,5,8,7].map(id=>whole(id))
 // Enter shows the back of the head on the third cel. Exit is from the
 // opposite camera plane, so reversing Enter would show the wrong eyes.
 function away(i){
  let y=[1,0,1,2,1,0,1,1][i],s=[0,2,3,4,1,-3,-2,-1][i]
  return pose({head:[1,y,1+s*.35,0],back:true,hip:[0,36],drag:-s,
    feet:[-11,60,-2,11,60,1],coat:'turn:'+s+':.91',
    nail:[-9,7,12+s*.42,154,52,32],park:true,stride:true})
 }
 const oblique=pose({head:[-5,2,-6,-.99],face:7,scaleX:.81,hip:[-1,35],coat:'turn:8:.92',
  nail:[-11,11,-4,216,64,31],park:true,stride:true})
 const back=Array.from({length:8},(_,i)=>away(i))
 const towards=[80,84,81,83,79,82].map(id=>armed(id,[5,12,-28,198,61,31]))
 set('TurnAway',12,-1,[whole(7),oblique,back[2]])
 set('TurnBack',12,-1,[oblique,whole(7)])
 set('Enter',12,3,[whole(7),oblique,...back])
 set('Exit',12,3,[armed(89,[4,12,-27,198,61,31]),armed(80,[5,12,-28,198,61,31]),...towards])
 set('ExitStand',12,-1,[...towards.slice(1),oblique,whole(7)])
 // Pickup #30 has three standing frames and five lowering frames. Use
 // the Godhome bow and return, with the player's nail lying behind them.
 const bow=armed(87)
 const pick=[whole(7),whole(6),whole(5),armed(88,[11,19,4,237,64,31]),armed(86),armed(85),armed(86),bow]
 const lift=[armed(86),armed(85),startLift,whole(1),whole(7)]
 set('Inspect',12,-1,pick)
 set('TakeLight',12,-1,[glow(bow,-17,28,61,.82),glow(bow,-15,24,73,.98),glow(bow,-13,23,66,.27),bow])
 set('TakeEnd',12,-1,lift)
 set('TakeStand',12,3,[armed(88),armed(89,[12,13,-9,250,70,26]),whole(7),...idle])
 const receive=[0,1,2,0,1,2].map(i=>pose({head:[-7,6+i,-12-i,-.4],face:80,
   hip:[0,39],coat:['idleLow:2:.86','front:3:.84','front:-3:.81'][i],
   feet:[-10,60,-2,11,60,1],park:true,stride:true,nail:rest}))
 set('PrepareGift',12,0,receive)
 const gathered=[armed(88),armed(85),armed(86)]
 const fan=[[-12,-4],[-15,12],[-11,10],[-10,11],[-13,9],[-11,12],[-9,13],[-13,10]].map(([y,angle],i)=>{
  const p=pose({head:[-1,y,angle,-.3],face:i===0?49:80,hip:[1,29],feet:[-10,51,-3,12,51,-5],
   coat:'brake:'+[-6,4,1,-6,3,6,1,-4][i]+':1.04',nail:rest,park:true,stride:true,
   other:[-33,4+i%3,4]})
  const k=[.72,.88,.4,0,0,0,.26,.65][i]
  return k?glow(p,-1,y+12,60,k):p
 })
 const raised=[...gathered,...fan]
 set('Collect',12,4,raised)
 set('TakeHeart',12,6,raised.slice(0,9))
 const tumble=(theta,hem,dy)=>pose({head:[21,dy,theta,.71],hip:[-14,0],feet:[-36,4,-6,-30,17,-4],
    face:18,coat:'leap!:'+hem,park:true,nail:[-14,10,176+hem*.16,201,59,28],stride:true})
 const drop=[tumble(82,57,9),tumble(91,48,11),tumble(98,42,14),tumble(100,45,14),tumble(97,47,15)]
 set('GiftRoll',12,-1,[gathered[2],{...fan[0],nail:[14,16,-59,212,62,29]},
    glow({...tumble(25,-8,-18),nail:[-14,8,-118,203,61,28]},15,-12,65,.66),
    glow({...tumble(34,4,-15),nail:[-14,9,-159,201,59,28]},17,-12,60,.48),
    glow(tumble(41,6,-12),19,-9,54,.21),tumble(49,11,-11),tumble(63,23,-8),tumble(79,41,1),drop[0]])
 set('GiftDrop',12,2,drop)
 set('GiftLand',12,-1,[{...drop[2],head:[23,22,82,.72],hip:[-10,23]}, {...drop[1],head:[28,29,87,.78],hip:[-9,32]}])
 // The last collection poses share body drawings, but their exposure
 // charts differ from normal pickups and the longer floating sequence.
 const poses=name=>clips.find(c=>c.key===name).poses
 const sleeping=poses('Doze')[1]
 set('SleepBench',30,0,[sleeping])
 set('WakeBench',12,-1,[sleeping,...poses('WakeSeated').slice(0,5)],[9,1,1,1,1,1])
 set('PickHeartEnd',16,-1,[fan[3],gathered[2],armed(88)])
 set('RaiseHead',12,1,[poses('LookUp')[0],...idle])
 set('LowerHead',12,1,[poses('LookDown')[0],...idle])
 set('WatchKing',12,-1,[{...oblique,head:[7,-3,1,.93]},back[0]])
 set('GiftRecover',12,-1,[gathered[2],fan[0],fan[1],fan[2],fan[3],{...fan[3],head:[0,-4,0,0]}])
 const reach=(x,y,a)=>pose({head:[-16,1,a,-.8],face:7,hip:[0,37],coat:'idle',
    park:true,other:[x,y,2],nail:[10,13,-19,237,68,28],stride:true})
 const get=[whole(7),reach(-32,32,-5),reach(-46,21,-9),reach(-48,20,-10)]
 set('ReachCrystal',12,-1,get)
 set('LeaveCrystal',12,-1,[get[3],get[1],get[0]])
 const leap=pose({head:[-13,-4,18,-.69],face:25,hip:[2,24],feet:[-21,39,-3,8,52,-6],
   other:[-35,22,6],coat:'runLift:12',park:true,nail:[9,15,-14,254,70,29]})
 set('DrawCrystal',12,-1,[leap,{...leap,head:[-8,-10,21,-.66],coat:'run:13'},
  {...leap,head:[-13,2,-8,-.8],coat:'fanRise'}, {...leap,head:[-13,7,-17,-.81],coat:'turn:40'},
  {...leap,head:[-11,3,-10,-.78],coat:'turn:24'}, {...leap,head:[-11,1,-6,-.92],coat:'turn:1'}, {...leap,coat:'idleLow:-2'}])
 set('AirCrystal',30,0,[{...leap,head:[-11,-5,6,-.76],coat:'ready:12'}])
 const floatIn=pose({head:[-18,-6,-20,-.79],hip:[-3,16],feet:[-13,37,-4,14,31,-4],
    face:25,coat:'runLift:6:.90',nail:[10,7,8,234,65,30],park:true,stride:true})
 const impact=pose({head:[-21,19,-34,-.79],hip:[0,44],feet:[-16,60,-4,18,59,-2],
    face:7,coat:'ready:-8:.79',nail:rest,park:true,stride:true})
 const fold=[floatIn,impact,armed(86),armed(87)]
 set('CrystalSettle',12,-1,[...fold,...poses('TakeLight')],[1,1,1,18,1,1,1,1])
 set('WingLand',12,6,[...fold,fold[3],fold[3],fold[3]])
 set('LearnAcid',12,8,[...Array(6).fill(get[3]),get[1],get[0],...idle])
 // In the mobile focus set the legs disappear inside the cape. Shape its
 // two lobes and basal seam using the original burgundy palette. The mask
 // stays round while the fabric compresses and releases around the collar.
 function wrap(x,y,a,len,bend,tilt=0){
  return pose({head:[x,y,a,-.52],hip:[0,48],nail:null,face:80,coat:'idleLow',
    scene:{shell:[len,bend,tilt]}})
 }
 const hush=[wrap(-13,30,11,64,9),wrap(-14,31,13,68,6),wrap(-15,33,14,69,3),
    wrap(-15,32,13,68,4),wrap(-13,31,12,65,7)]
 const crawl=[wrap(-17,27,7,66,14),wrap(-24,33,-1,84,5),wrap(-19,34,5,79,7),
    wrap(-15,31,14,64,12),wrap(-10,28,18,53,16),wrap(-11,27,15,55,17)]
 const enter=[whole(80),pose({head:[-7,7,13,-.33],face:80,hip:[0,41],feet:null,nail:null,coat:'turn:-15:.73'}),
    wrap(-11,21,17,59,19,-4),wrap(-11,33,2,72,8)]
 set('Curl',12,0,hush)
 set('Crawl',12,0,crawl)
 set('CurlStart',12,4,[...enter,...hush])
 set('CurlEnd',17.391304,-1,[wrap(-13,33,-4,70,5),enter[1],whole(88),whole(80)])
 set('CurlTurn',12,3,[wrap(16,30,-8,-65,11),wrap(5,31,-3,-49,12),wrap(-9,29,11,47,14),...crawl])
 const burst=[wrap(-16,30,-17,62,21,-7),wrap(-20,28,-9,70,14,-16),wrap(-20,32,4,71,8),...hush]
 set('CurlBurst',12,4,burst)
 // KIS draws one fewer passing exposure for armoured gaits. Quick versions
 // use the same drawings and sample them at the higher rate in MotionPlayer.
 for(const kind of ['Spore','Shell','Both']){
   const armoured=kind!=='Spore'
   const steps=armoured?[crawl[0],crawl[2],crawl[3],crawl[4],crawl[5]]:crawl
   const turn=poses('CurlTurn').slice(0,3)
   const outfit=seq=>seq.map((p,i)=>({...p,scene:{...p.scene,kind,phase:i}}))
   set('Curl'+kind,12,0,outfit(hush))
   set('Crawl'+kind,12,0,outfit(steps))
   set('CurlTurn'+kind,12,3,outfit([...turn,...steps]))
   set('CurlBurst'+kind,12,3,outfit(burst).map((p,i)=>i<2?{...p,scene:{...p.scene,flash:i===0?1:.62}}:p))
 }
}
module.exports.draw=function(g,p,layer,paint){
 const {scene,...base}=p
 if(scene.gesture){require("./gestures").paint(g,scene.gesture);return}
 if(scene.shell){
  const [length,r,tilt]=scene.shell,[x,y]=base.head
  const k=Math.abs(length)/70
  g.save();g.translate(x,0);g.rotate(tilt*Q);g.scale(Math.sign(length)*k,1)
  const shape=(d,c,s,w=2.9)=>{
   const path=new Path2D(d);g.fillStyle=c;g.fill(path)
   if(s){g.strokeStyle=s;g.lineWidth=w;g.stroke(path)}
  }
  const ink='#040307'
  if(scene.kind){
   const light=(base,bright,dim)=>scene.flash===1?bright:scene.flash?dim:base
   const shell=scene.kind!=='Spore',spots=scene.kind!=='Shell',h=5-r*.48
   const ellipse=(x,y,a,b,fill,w=2.6)=>{
    g.beginPath();g.ellipse(x,y,a,b,0,0,2*Math.PI)
    g.fillStyle=fill;g.fill()
    if(w){g.lineWidth=w;g.strokeStyle=ink;g.stroke()}
   }
   function cap(x,y,z){
    ellipse(x,y,z,z*.96,'#322849',2.9)
    ellipse(x+z*.34,y-z*.46,z*.20,z*.23,'#d7b477',0)
    ellipse(x+z*.64,y+z*.05,z*.12,z*.13,'#a39375',0)
   }
   if(shell){
    // Three shell lips above independently tucked segments.
    const shift=(scene.phase%3-1)*1.6
    for(let n=0;n<5;n++){
     const y=53-(n===0?r*.36:0)
     ellipse(60-11*n+shift,y,10.4,8.8,light('#6f6676','#faf1e8','#c8c1c4'))
    }
    for(let j=0;j<3;j++){
     const y=47-12*j+h,reach=65-j*6
     shape('M9 '+y+' Q19 '+(y-30)+' '+(reach-12)+' '+(y-18)+' Q'+reach+' '+(y-13)+' '+reach+' '+y+' Q39 '+(y+8)+' 9 '+y,'#1b2038',ink,3)
     shape('M37 '+(y-16)+' Q'+(reach-4)+' '+(y-19)+' '+(reach-3)+' '+(y-5)+' Q'+(reach-12)+' '+(y-13)+' 37 '+(y-12),'#46577a')
    }
    if(spots){cap(43,11+h,11);cap(61,22+h,9);cap(58,41+h,7);cap(67,49+h,5.5)}
   }else{
    cap(43,25+h,18)
    shape('M-11 38 Q17 20 39 '+(31+h)+' Q54 36 55 48 Q68 53 71 '+(48-r*.28)+' Q79 61 49 61 L12 61 Q-9 61 -11 38',light('#a39a86','#fff9e6','#dfd8bb'),ink,3.3)
    shape('M23 56 Q42 59 65 55 Q52 60 25 59',light('#6b615f','#d4cab8','#a99f8e'))
    cap(58,40+h,9);cap(37,49+h,5.2)
   }
   // Sly keeps the edge of his garnet collar in both forms.
   shape('M2 9 Q30 20 31 36 Q32 48 44 53 Q26 55 20 42Z','#642940',ink,2)
  }else{
  shape('M-10 43 Q11 '+(12-r*.35)+' 37 '+(39-r)+' Q50 '+(36-r)+' 58 44 Q64 52 68 '+(48-r*.30)+' Q78 56 62 60 Q18 66 -2 55Z','#36132a',ink)
  shape('M20 26 Q34 '+(27-r*.48)+' 45 '+(33-r*.5)+' Q52 51 65 55 Q44 63 33 61 Q18 53 20 26','#592440',ink,2.1)
  shape('M24 31 Q36 '+(27-r*.3)+' 45 '+(34-r*.45)+' L49 39 Q41 34 29 37Z','#75405b')
  shape('M-13 36 Q4 14 25 '+(28-r*.2)+' Q18 49 40 61 Q-4 65 -13 36','#632e48',ink,2.7)
  }
  g.restore()
  require('./parts').face(g,base)
  return
 }
 const [x,y,r,k]=scene.halo
 paint(g,base,layer)
 g.save()
 const bloom=g.createRadialGradient(x,y,1,x,y,r)
 bloom.addColorStop(0,'#fffdf5');bloom.addColorStop(.32,'#eee8f5b8');bloom.addColorStop(.61,'#e4dcff44');bloom.addColorStop(1,'#dfd6fa00')
 g.globalAlpha=k;g.fillStyle=bloom;g.fillRect(x-r,y-r,r*2,r*2)
 g.restore()
}
