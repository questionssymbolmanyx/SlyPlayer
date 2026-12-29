'use strict'

// A1–A6. Keep the runtime's attack clock and independent steel layer.
// The remaining tracks use the Knight's drawing order and exposure counts.
module.exports=function martial(clips){
 const byKey=new Map(clips.map(c=>[c.key,c]))
 const ground=native=>({native,pin:'ground'})
 const air=(native,dx=0,dy=0)=>({native,pin:'air',dx,dy})
 const wall=id=>({...air(id),mirror:true})
 const pose=(face,head,hip,feet,coat,nail,extra={})=>({
  face,head,hip,feet,coat,...(nail?{nail}:{}),...extra
 })
 // Some source tracks reuse the very same jump or crouch drawing.
 // Only replace a pose in the owning track, never mutate an inherited array.
 function track(key,keys,clock){
  const c=byKey.get(key),old=c.poses
  if(!clock && keys.length!==old.length)throw Error('Changed attack length '+key)
  c.poses=keys.map((key,i)=>key.native!=null?{...key}:{...old[i],...key})
  if(clock){
   const [fps,loop,ticks=keys.map(()=>1)]=clock
   c.fps=fps;c.loop=loop;c.ticks=ticks
  }
 }

 // In the split attacks only the wind-up and recovery get new nail positions.
 // Keep the four hit drawings and their grip origins intact for extended reach.
 const still=()=>pose(7,[-16,-1,-7,-.92],[-1,36],[-9,59,-4,23,59,-4],'idle',[-26,17,-15.5,264,77,26])
 const falling=()=>pose(25,[-10,-7,-11,-.86],[0,27],[-12,43,-5,19,52,-4],'fanRise',[-17,2,2,258,76,29])
 track('UpCut',[
  pose(7,[-17,8,-12,-.84],[0,42],[-12,59,-4,23,59,-6],'idleLow',[-24,21,-9,252,73,30]),
  pose(7,[3,-2,24,-.68],[0,32],[-17,48,-8,14,54,0],'turn:-9:0.81'),
  pose(49,[9,-8,34,-.48],[3,25],[-18,45,-7,11,49,-3],'whirl:6:0.78'),
  pose(49,[11,-9,35,-.48],[4,25],[-17,46,-7,12,50,-4],'turn:6:0.85'),
  pose(49,[10,-8,32,-.49],[3,26],[-16,47,-6,13,51,-3],'brake:2:0.86'),
  pose(7,[-1,-3,13,-.71],[1,31],[-13,53,-6,17,55,-5],'idleLow:-9',[15,9,-49,199,59,24]),
  pose(7,[-12,1,-1,-.8],[0,36],[-10,59,-4,21,59,-5],'idleLow:-3',[-6,18,-26,240,71,26]),
  still()
 ])
 track('DownCut',[
  pose(18,[-11,-4,-14,-.81],[1,29],[-8,47,-5,18,46,-2],'leap:-10',[-21,9,-17,246,71,29]),
  pose(25,[-6,-9,-24,-.72],[4,22],[-2,42,7,19,31,-7],'brake:-11:0.89'),
  pose(25,[-6,-12,-28,-.74],[7,16],[6,38,6,20,24,-5],'runLift:-19'),
  pose(25,[-7,-12,-27,-.77],[6,16],[5,37,6,20,25,-6],'fanTrail:-21'),
  pose(25,[-7,-11,-27,-.76],[6,18],[4,39,6,20,28,-6],'fanTrail:-24'),
  pose(25,[-11,-8,-21,-.8],[2,21],[-6,40,-4,18,43,-6],'fanRise:-6',[14,20,49,192,58,25]),
  pose(25,[-10,-7,-14,-.85],[0,26],[-11,43,-5,19,50,-4],'fanRise:3',[6,10,19,233,69,25]),
  falling()
 ])
 // The bounce is entered at contact, possibly in the middle of DownCut.
 // Lift the feet first. The last drawing is Godhome's takeoff, including
 // the descending tip and the two curled antennae.
 track('Pogo',[
  pose(25,[-6,-14,-26,-.78],[6,14],[1,35,7,20,25,-5],'fanTrail:-27',[1,21,89,164,60,20],{speed:null}),
  pose(25,[-9,-16,-21,-.79],[2,16],[-9,37,5,22,29,-5],'runLift:13',[6,18,64,181,63,22]),
  pose(18,[-11,-13,-17,-.84],[0,22],[-14,41,-3,24,42,-3],'idleLow:3',[-5,10,40,218,66,27]),
  air(18)
 ])
 track('AirCut',[
  pose(7,[-12,-4,-6,-.84],[3,29],[-10,49,-3,25,51,-4],'leap',[-3,11,-34,241,70,27]),
  pose(30,[-17,2,-5,-.97],[6,31],[-4,47,-4,31,48,-3],'runLift:3'),
  pose(32,[-20,2,-10,-.97],[5,32],[-5,47,-4,32,49,-4],'rush:10'),
  pose(35,[-18,6,-9,-.94],[5,32],[-7,48,-5,31,50,-4],'run:13'),
  pose(35,[-17,7,-8,-.94],[5,33],[-8,48,-5,30,51,-4],'run:16'),
  pose(25,[-13,3,-11,-.82],[4,32],[-8,48,-4,25,50,-4],'idleLow:-8',[-20,20,-236,167,56,23]),
  pose(25,[-11,-4,-13,-.84],[1,28],[-10,44,-5,20,51,-4],'fanTrail:4',[0,12,51,215,66,26]),
  falling()
 ])
 track('AirReturn',[
  pose(32,[-15,-3,-12,-.96],[6,29],[-10,45,-4,26,50,-4],'idleLow:-11',[3,14,-49,225,69,25]),
  pose(35,[-21,-2,-17,-.95],[3,25],[-9,43,-6,30,43,-3],'runLift:-14'),
  pose(30,[-19,1,-12,-.92],[4,28],[-11,47,-5,29,49,-4],'rush:2'),
  pose(7,[-13,2,-4,-.77],[2,31],[-12,49,-5,24,53,-4],'leap:-8'),
  pose(7,[-12,2,-3,-.76],[2,31],[-12,49,-5,23,53,-4],'leap:-5'),
  pose(7,[-8,-1,6,-.71],[1,31],[-12,49,-5,22,53,-4],'idleLow:-5',[-20,2,-116,178,60,22]),
  pose(25,[-10,-6,-4,-.83],[1,29],[-12,45,-5,20,52,-4],'fanTrail:8',[-5,10,-49,221,67,24]),
  falling()
 ])

 // The wall is on the left in Knight's source clips. GG_Sly grabs the
 // opposite side. Mirror the complete drawing here, but not the push-off.
 // Keep the nail on the same diagonal across the sliding loop.
 track('WallSlide',[133,136,135,136].map(wall),[12,0])
 const cling=()=>pose(7,[14,-3,6,.83],[-3,29],[-35,56,-6,-31,26,7],
  'wallOut!',[16,37,48,251,82,47],{other:[-32,2,-5]})
 const brace={other:[-32,2,-5]}
 track('WallCut',[
  cling(),
  pose(30,[20,3,14,.97],[-2,28],[-35,56,-6,-30,28,6],'wallOut!:7',null,brace),
  pose(32,[23,5,11,.94],[0,31],[-35,56,-6,-30,29,6],'run!:4',null,brace),
  pose(7,[19,3,7,.81],[-1,30],[-35,56,-6,-30,28,7],'idleLow!:-8',null,brace),
  pose(7,[19,3,7,.81],[-1,30],[-35,56,-6,-30,28,7],'idleLow!:-6',null,brace),
  pose(7,[16,1,6,.82],[-2,30],[-35,56,-6,-31,27,7],'wallOut!:7',[27,29,29,184,61,24],brace),
  pose(7,[14,-2,6,.83],[-3,29],[-35,56,-6,-31,26,7],'wall!',[20,34,44,228,69,27],brace),
  cling()
 ])
 track('WallKick',[
  air(133),
  pose(25,[-18,-4,-20,-.8],[-1,22],[25,49,2,28,30,-4],'ready:18',[-14,26,96,225,67,23]),
  pose(18,[-22,-10,-19,-.9],[-1,21],[3,45,-2,31,43,0],'runLift:14',[-7,13,52,223,65,24],{speed:null}),
  air(18),air(29),air(22)
 ],[24,-1,[1,1,1,2,2,2]])
 // The Knight's Wings are already an independent effect. Never bake a
 // second set into the cloak or stretch Sly's eyes during the upward beat.
 track('DoubleJump',[
  pose(25,[-13,3,-24,-.85],[0,24],[-7,43,4,21,39,-4],'fanRise:-12',[-12,7,-3,245,71,27]),
  pose(25,[-13,7,-16,-.85],[0,27],[-10,45,-3,22,41,-4],'fanTrail:3',[-15,12,9,244,71,27],{scaleY:1}),
  pose(7,[-10,-7,19,-.76],[0,26],[-13,55,-4,22,54,-4],'leap:10',[-13,7,19,241,70,28]),
  pose(7,[-11,-13,24,-.75],[0,24],[-12,54,-3,23,55,-4],'fanFall:8',[-17,4,28,240,71,29],{scaleY:1}),
  pose(7,[-10,-11,17,-.75],[0,25],[-13,53,-4,24,54,-4],'leap:4',[-19,4,25,245,71,29]),
  air(18),air(29),air(22)
 ],[16,-1])
 // #23 contains the entire downward blur. Locked head height and no
 // additional streaks keep the three-tick loop from vibrating.
 track('DashDown',[
  pose(25,[-13,1,-26,-.84],[4,20],[-6,38,4,24,33,-4],'fanRise:-12',[17,11,-35,237,67,23],{other:null}),
  pose(18,[-8,19,-58,-.8],[6,-7],[4,-23,4,20,-31,1],'dive:11:0.84',[20,14,-61,239,64,23],{speed:null}),
  air(23,0,-17),air(23,0,-17),air(23,0,-17)
 ],[20,2])
 track('DashLand',[2,0,1,7].map(ground),[20,-1])
 track('HeavyLand',[114,2,0,1,7].map(ground),[12.5,-1,[2,2,3,2,1]])
 track('Superdash',[101,102,103,102].map(id=>air(id)),[20,0])
 track('Skid',[
  pose(35,[-23,14,-14,-.96],[7,37],[-19,59,-3,40,59,-3],'brake:3:0.8',[4,22,-1,267,66,29]),
  pose(25,[-18,7,-11,-.82],[1,36],[-16,59,-5,31,59,-4],'drift:-14:0.91',[-8,20,-8,264,72,28]),
  ground(1),ground(7)
 ],[20,-1])
 // The cape overtakes the head while the nail continues to trail. The
 // eight drawings include the same three airborne exposures as Walljump.
 track('AirBrake',[
  pose(35,[-20,5,-15,-.94],[5,30],[-9,49,-1,33,45,-3],'turn:1:0.74',[9,17,0,254,68,29]),
  pose(25,[-14,3,-17,-.83],[-1,26],[-19,46,-4,15,49,-3],'brake:12:0.79',[3,13,-7,255,70,28]),
  pose(25,[-11,2,-14,-.82],[0,26],[-19,45,-3,15,48,-4],'drift:16',[-4,10,-13,252,69,28]),
  pose(25,[-9,0,-10,-.83],[0,28],[-17,47,-4,16,50,-4],'turn:4:0.85',[-12,10,-7,249,69,27]),
  pose(18,[-10,-5,-9,-.87],[1,27],[-13,48,-5,20,49,-4],'leap:-3',[-18,7,12,246,70,27]),
  air(18),air(29),air(22)
 ],[15,-1])
 track('WallBrake',[wall(133)],[30,0])
 track('CrystalLoad',[7,6,1,0,114,117,116,115].map(ground),[20,4])
 // #134's tip ends at the very edge of the original atlas. Hold the
 // folded cloak of #133 through the second and third settle beats instead.
 track('CrystalWall',[132,133,133,136,133,136,135,136,132].map(wall),[20,6])
 // #87 reverses the four lead-in drawings of #84, no charge loop.
 track('CrystalEnd',[0,1,6,7].map(ground),[12,-1])
 // #203 finishes low. Getting up belongs to the following state.
 track('CrashLand',[114,117,0,2].map(ground),[12,-1])
 // #117 consists of the five dissipating FX frames only. Hold a visible
 // actor underneath, going from Godhome dash to fall without a second FX.
 track('CrystalBreak',[102,29,22,19,25].map(id=>air(id)),[25,-1])

 // Only entry and recovery, leaving rotation time and all hit cues alone.
 track('SpinStart',[ground(7),ground(114),air(103)])
 track('SpinEnd',[ground(115),ground(1),ground(7)])
}
