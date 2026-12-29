// KIS locomotion, looking, bench and surface-water tracks. Coordinates are
// in the Sly rig's left-facing 64 px/unit system. Change the poses on these
// tracks only: the source keys are also reused in unrelated attack poses.
'use strict'
module.exports=function life(clips){
 const byName=new Map(clips.map(c=>[c.key,c]))
 const sample=(name,i=0)=>byName.get(name).poses[i]
 function track(name,fps,loop,poses){
  const c=byName.get(name)
  c.poses=poses.map(p=>({...p}))
  c.fps=fps
  c.loop=loop
  c.ticks=poses.map(()=>1)
 }
 const native=id=>id===149 || id===147?{native:id,pin:'ground',parked:true,nail:[10,21,-23,252,69,27]}:{native:id,pin:'ground'}
 const idle=sample('Walk'),sit=sample('Sit'),water=sample('Swim')
 const base=(changes={})=>({...idle,face:7,head:[-16,-1,-7,-.9],
  hip:[-1,36],feet:[-13,60,-4,23,60,-4],nail:[-29,18,-15,264,75,26],
  coat:'idle',drag:0,...changes})

 // 55 Walk. The two passing poses are narrower and higher than the
 // planted feet. Keep one toe on the same ground plane on every frame.
 // 94 Map Walk and 82 Lantern Run each have an extra passing frame.
 const steps=[
  [-21,60,-3, 21,60,-5],[-13,60,-5, 8,51,-7],
  [-2,60,-5, -5,54,-6],[12,60,-4,-16,56,-5],
  [21,60,-4,-21,60,-4],[8,51,-8,-13,60,-5],
  [-5,54,-6,-2,60,-4],[-16,56,-6,12,60,-4]
 ]
 const bob=[1,-2,0,2,1,-2,0,2]
 const hems=['idle:-5','idleLow:2','idleLow:-2','idle:6',
             'idle:-3','idleLow:-4','idleLow:2','idle:5']
 function step(i,dy=bob[i]){
  const sway=[-1,0,1,1,0,-1,-1,0][i]
  return base({head:[-15+sway,dy,-7+sway,-.91],hip:[-1+sway,36+dy],
   feet:steps[i].slice(),coat:hems[i],nail:[-28+sway,18+dy,-15+sway,264,75,26]})
 }
 track('Walk',10,0,[0,1,2,3,4,5,6].map(i=>step(i)))

 // 211 Sprint opens with four launch poses, then two three-frame steps.
 // The six frames in GG_Sly Run already have those exact foot phases.
 const launch=[
  [-20,6,-10,[-14,59,-4,29,60,0],'run:4',-10],
  [-24,12,-14,[-7,60,-8,30,46,-5],'runLift:-8',-4],
  [-28,14,-15,[6,60,-7,35,50,-7],'runLift:3',-1],
  [-28,17,-15,[16,60,-6,-6,54,-7],'run:5',2]
 ].map(([x,y,r,feet,coat,a],i)=>base({head:[x,y,r,-.99],hip:[1,35+i],
  feet,coat,face:[7,32,35,30][i],stride:true,nail:[-4+i,22+i,a,254,68,27]}))
 track('Sprint',12,4,[...launch,...[30,32,35,31,34,33].map(native)])
 // 48 Run To Idle. The hem overtakes the feet, then hangs back at rest.
 track('RunStop',24,-1,[
  native(31),
  base({head:[-22,9,-9,-.92],hip:[4,39],feet:[-22,60,-5,27,60,-4],
   coat:'brake:-14:0.8',nail:[-12,21,-4,259,71,26]}),
  base({head:[-13,3,-3,-.85],hip:[3,37],feet:[-15,60,-4,21,60,-6],
   coat:'brake:-5:0.8',nail:[-22,19,-10,263,72,27]}),
  base({head:[-14,0,-5,-.86],coat:'idleLow:8',nail:[-26,18,-14,264,75,26]}),
  native(8),native(7)
 ])

 // 13 / 12 look. Only the first cel tips into the hold. The gaze and
 // feelers move together, leaving grip, planted feet and blade stationary.
 const watch=(up,half=false,i=0)=>{
  const breathe=[0,-1,0,1,0][i]
  const head=up?(half?[-13,-2,6,-.85]:[-9,-4+breathe,19,-.84])
               :(half?[-18,3,-14,-.86]:[-22,7+breathe,-24,-.85])
  return base({head,coat:up?'idle:'+(-3+breathe):'idleLow:'+(1+breathe)})
 }
 const both=(up)=>[watch(up,true),...[0,1,2,3,4].map(i=>watch(up,false,i))]
 track('LookUp',12,1,both(true))
 track('LookDown',12,1,both(false))
 track('LookEndUp',20,-1,[watch(true),watch(true,true),native(7)])
 track('LookEndDown',20,-1,[watch(false),watch(false,true)])

 // 58 / 101 / 59. Unfold at the hands. The folded and fully open poses
 // are shared across the transitions so that the page cannot pop.
 const page=(i,book=1)=>{
  const y=[0,1,1,0,-1,-1,0][i]
  return base({head:[-17,5+y,-18,-.8],coat:'idleLow:'+y,park:true,
   nail:[9,19,-20,252,69,27],prop:'map',book,mapX:-4,mapY:29,
   booktilt:[4,5,6,5,4,3,3][i],other:[-30,33+y,3]})
 }
 const fold=page(0,.53)
 track('MapIdle',12,0,[0,1,2,3,4,5,6].map(i=>page(i)))
 track('MapOpen',12,-1,[watch(false,true),fold,page(6)])
 track('MapAway',12,-1,[fold,watch(false,true)])
 track('MapWalk',10,0,steps.map((_,i)=>{
  const p=step(i),dy=p.head[1]
  return {...page(i%7),head:[-18+(i===1?1:0),5+dy,-18,-.84],feet:p.feet,hip:p.hip,
   coat:p.coat,nail:[10,19+dy,-20,252,69,27],other:[-32,34+dy,2]}
 }))
 // 200 Map Turn. Keep the paper visible through the turn, foreshorten the
 // blade while the shoulder passes behind the face and trade support legs.
 track('MapTurn',18,-1,[
  {...page(0),face:49,head:[-6,6,-11,-.28],coat:'front:7:0.87',
   mapX:7,mapY:29,feet:steps[2],other:[-25,35,3],nail:[6,20,-48,183,59,23]},
  {...page(0),face:49,head:[6,8,10,.28],coat:'front:-7:0.87',
   mapX:17,mapY:29,feet:steps[6],other:[25,37,-3],nail:[-6,20,-132,183,59,23],booktilt:-4}
 ])

 // The encounter's actual Rest cel (149) has its eyes shut. Match its
 // seat and folded legs with the open-eyed Docile face (80) while awake.
 // 193 Sit Idle holds a single still pose. No separate blinking loop.
 function seated(y=17,r=0,hem=0){
  return {...sit,head:[0,y,r,-.08],face:80,hip:[0,46],
   feet:[-11,60,1,11,60,-1],nail:[10,21,-23,252,69,27],blink:1,park:true,
   coat:'front:'+hem+':0.83',drag:0}
 }
 const seat=seated()
 track('Sit',30,0,[seat])
 track('SitLean',12,-1,[seated(17,-1,1),seated(16,0,0),
  {...seated(19,10,-6),head:[5,19,10,-.08]}])
 track('SitDown',10,-1,[
  base({head:[-4,1,-1,-.15],face:80,hip:[0,38],feet:[-12,60,-3,12,60,-4],
   coat:'front:5:0.94',park:true,nail:[7,18,-19,252,69,27]}),
  seated(13,1,-3),seat
 ])
 track('StandUp',12,-1,[
  seated(15,1,-2),seated(20,-6,4),
  base({head:[-15,11,-13,-.88],hip:[-2,43],feet:[-20,60,-4,12,54,-3],
   coat:'runLift:-3',park:true,nail:[1,21,-21,252,69,27]}),
  base({head:[-17,8,-11,-.93],hip:[-1,40],feet:[-15,60,-3,21,60,-6],
   coat:'ready:12:0.88',nail:[-20,21,-18,255,73,27]}),
  native(7)
 ])
 // 57 / 43 / 76. A single nod leads into the resting sprite. After the
 // waking overshoot there are six equal hold cels in Wake To Sit.
 track('Doze',12,1,[seated(19,-8,3),native(149)])
 const wake=[native(147),seated(10,4,-4),seated(15,1,-1),
   seat,seat,seat,seat,seat,seat]
 track('WakeSeated',12,-1,wake)
 track('Rouse',12,-1,[...wake,...byName.get('StandUp').poses])
 // 75 / 77. A seated reader faces the camera. Centre the sheet between
 // both hands, not at the forward hand used by Map Walk.
 const reading=(book=1,tilt=0)=>({...seated(18,0,1),prop:'map',mapX:12*book,mapY:27,
   booktilt:tilt,book,other:[-17,43,2]})
 const leaf=[seated(17),reading(.45),reading(.84),reading()]
 track('BenchOpen',12,-1,leaf)
 track('BenchAway',12,-1,[leaf[3],leaf[2],leaf[1],leaf[0],seat])
 const writing=[-2,1,2,-1].map((a,i)=>({...reading(1,a),
  mapX:[12,10,12,13][i],mapY:[27,26,26,27][i],other:[-16+i*4,42,4]}))
 track('BenchMap',12,0,writing)
 track('MapUpdate',12,-1,[...leaf,...writing,...writing,...leaf.slice().reverse()])

 // 128 / 129. The shoulders stay near the waterline while the knees
 // and cloak follow the stroke. Float has a lead-in and six idle cels.
 const flat=(y,roll,feet,coat,hand,angle)=>({...water,face:7,head:[-16,y,roll,-.92],
  hip:[8,39+y*.26],feet,coat,other:hand,nail:[12,17+y*.35,angle,246,66,30],
  // The scene supplies the waterline. A painted stripe would follow the
  // torso as the swimmer emerges, leaving a second line above the water.
  park:true,drag:0,swim:false})
 const swimming=[
  flat(8,-8,[5,64,-3,20,68,-2],'run:-1',[-41,33,2],-10),
  flat(6,-7,[10,66,-1,29,64,-4],'runLift:2',[-37,40,6],-10),
  flat(4,-5,[0,69,-2,37,55,-4],'ready:1',[-23,43,5],-9),
  flat(6,-6,[-3,69,-3,29,54,-7],'runLift:6',[-19,40,-2],-9),
  flat(7,-8,[2,65,-4,21,65,-2],'run:1',[-31,34,-3],-10)
 ]
 const floating=[
  flat(7,-6,[4,68,-5,13,66,-3],'run:5',[-28,32,1],-13),
  flat(6,-5,[6,65,-3,19,67,-3],'runLift:5',[-33,31,2],-13),
  flat(5,-4,[4,68,-2,25,57,-3],'ready:1',[-36,32,2],-12),
  flat(6,-5,[1,68,-2,28,55,-3],'run:3',[-36,33,2],-12),
  flat(7,-6,[0,67,-3,20,59,-3],'runLift:7',[-34,34,2],-13),
  flat(8,-7,[1,68,-3,9,66,-2],'ready:3',[-31,33,2],-14),
  flat(8,-7,[3,68,-4,10,66,-4],'run:6',[-29,32,2],-14)
 ]
 track('Swim',12,0,swimming)
 track('Float',12,1,floating)
 // 130 Surface In. Roll the head up through the surface over seven
 // exposures; don't reuse the airborne plunge with its vertical streaks.
 const entering=[
  [33,-45,'runLift:-38',-34],[30,-27,'runLift:-26',-29],
  [24,-20,'ready:-16',-24],[18,-15,'run:-9',-19],
  [12,-11,'run:1',-15],[8,-7,'run:5',-13]
 ].map(([y,r,coat,a],i)=>flat(y,r,[9,69,-4,21-i,65,-4],coat,[-22-i,36,2],a))
 track('Splash',12,-1,[...entering,floating[0]])
 // 209 and 210 start at 842 and 844 respectively. The entry plays once.
 track('WaterIdle',12,7,[...entering,...floating])
 track('WaterSwim',12,4,[...entering.slice(2),...swimming])

 // 22 lights the lantern over three cels, 82 carries it throughout
 // the stride. Hand and loop are anchored to the same moving point.
 function lantern(p,x,y,tilt,light){
  return {...p,prop:'lamp',nail:[6,17+p.head[1],-16,252,70,26],park:true,
   lampX:x,lampY:y,lampAlpha:light,booktilt:tilt,
   other:[p.head[0]+x,p.head[1]+y-16,2]}
 }
 const lightRest=[[-2,46,3,.28],[-10,44,5,.64],[-22,40,6,1],
  [-19,37,3,1],[-20,36,1,1],[-20,36,-1,1],[-20,37,-2,1],
  [-20,38,-3,1],[-19,38,-2,1],[-19,37,-1,1],[-19,36,1,1],[-19,36,2,1]]
 track('LanternIdle',12,3,lightRest.map(([x,y,r,a],i)=>lantern(
  base({coat:'idleLow:'+([1,2,0,-1,-3,-2,0,2,3,2,1,0][i])}),x,y,r,a)))
 track('LanternRun',12,0,steps.map((_,i)=>{
  const p=step(i,[0,1,4,1,0,1,4,1][i])
  return lantern({...p,coat:'idleLow:'+[-9,-12,-8,-5,-8,-11,-9,-6][i]},
   -28,37,[1,3,5,3,0,-3,-5,-2][i],1)
 }))
 // 35 Idle Wind: the silhouette of the head stays still throughout.
 // Only the hem catches the gust, unlike the full-body sprint.
 track('Breeze',12,0,['idle:-5','idleLow:-12','idleLow:-19','idleLow:-11','idle:-3']
  .map(coat=>base({coat})))
}
