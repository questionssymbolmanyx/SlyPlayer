const {pose}=require('./ink')
const clips=[]
const tips=(f,b)=>({f,b})
const legs=(a,b,c,d,e,f)=>[a,b,c,d,e,f]
const deg=Math.PI/180
const seq=(n,fn)=>Array.from({length:n},(_,i)=>fn(i,i/n,Math.sin(Math.PI*2*i/n),Math.cos(Math.PI*2*i/n)))
const frame=(head,hip,feet,F,B,nail,opts={})=>pose({head,hip,feet,tips:tips(F,B),nail,...opts})
function add(key,title,group,fps,loop,poses,ticks=[],split=false){
 if(clips.some(c=>c.key===key))throw Error(key)
 if(!poses.length || loop>=poses.length || (ticks.length && ticks.length!==poses.length))throw Error('count '+key)
 clips.push({key,title,group,fps,loop,poses,ticks:ticks.length?ticks:poses.map(()=>1),split})
}
const ground=legs(-12,60,-4,22,60,-5),tuck=[-14,45,-5,20,56,-4],air=[-15,53,-6,16,55,-6]
const wind=[-29,14,-16,263,76,28],back=[-7,16,5,254,74,29]
const fall=frame([-11,-3,-6,-.84],[0,34],air,[11,-31,12,5],[52,-20,18,8],[-14,4,4,258,76,28],{drag:-4})
const take=frame([-11,0,-15,-.8],[-4,33],[-15,55,-2,25,49,-1],[5,57,10,5],[36,43,15,-8],[-21,3,20,250,74,35],{drag:6,antY:9})
const crouch=frame([-19,14,-11,-.79],[0,43],[-20,60,-6,29,60,-5],[1,56,10,3],[39,50,14,-5],[-22,24,-6,259,70,31],{drag:-3,antY:5})
const low=frame([-19,23,-14,-.83],[-3,47],[-23,60,-6,30,60,-5],[12,58,10,1],[51,52,14,-3],[-25,26,-4,253,64,31],{drag:10,antY:11,scaleY:.89})
const up1=frame([-12,8,13,-.72],[0,42],ground,[-15,55,11,7],[29,50,15,-10],[-30,18,8,240,75,31],{gaze:-3,drag:6})
const up2=frame([5,6,29,-.55],[2,39],[-27,60,-9,17,60,-2],[31,37,10,-4],[-18,50,14,4],[-29,1,-142,151,57,23],{gaze:-6,drag:11,antY:4,other:[-18,16,4],trail:[-12,0,196,-210,-143,.7,.79],light:true})
const up3=frame([11,0,34,-.46],[5,34],[-21,60,-10,18,60,-2],[21,54,13,-7],[-32,47,15,2],[-14,-18,-101,163,59,20],{gaze:-6,drag:9,antY:9,other:[-11,-4,7],trail:[-6,-2,201,-167,-88,1,1.05],light:true})
const up4=frame([14,-4,33,-.37],[2,31],[-17,59,-9,21,59,-4],[31,53,12,-6],[-44,36,17,1],[-7,-19,-76,167,61,20],{gaze:-6,drag:-2,antY:7,other:[-7,-12,7],trail:[-4,-2,202,-142,-55,1,.95],light:true})
const up5=frame([8,0,18,-.43],[-2,32],[-14,60,-9,17,60,-3],[27,47,12,-8],[-36,43,14,3],[9,-12,-67,168,51,21],{gaze:-4,drag:-9,trail:[-1,-3,199,-126,-52,.44,.49],light:true})
const up6=frame([-3,4,14,-.71],[0,37],ground,[3,50,11,6],[-30,46,17,1],[22,9,-59,187,57,22],{gaze:-3,drag:-8})
const up7=frame([-10,6,2,-.77],[1,40],ground,[-19,51,10,8],[29,40,14,-6],[8,22,-28,231,65,23],{drag:3})
add('UpCut','上斩','刀法',100,-1,[up1,up2,up3,up4,up5,up6,up7,pose()],[2,3,3,4,4,5,6,8],true)
const down1=frame([-13,-6,-22,-.88],[2,29],tuck,[9,48,11,4],[47,22,14,-7],[-28,7,-13,237,72,30],{drag:10,gaze:4})
const down2=frame([1,-16,-27,-.62],[4,17],[-10,36,6,26,31,-3],[26,20,12,-5],[51,-2,14,-7],[-24,14,136,146,62,24],{drag:16,antY:4,gaze:5,other:[-15,16,4],trail:[-10,10,187,203,133,.69,.78],light:true})
const down3=frame([-5,-12,-17,-.33],[5,13],[-19,25,-3,32,21,-4],[37,-18,12,-2],[52,-52,16,-5],[-13,20,104,165,61,22],{drag:7,gaze:5,other:[-6,21,2],trail:[-6,7,202,165,92,1,1],light:true})
const down4=frame([-7,-9,-8,-.14],[4,12],[-16,29,5,34,22,-9],[34,-34,10,1],[31,-72,14,-7],[3,22,83,165,61,20],{drag:-6,gaze:5,other:[9,17,4],trail:[5,6,203,132,48,1,.98],light:true})
const down5=frame([-11,-3,-21,-.46],[4,19],[-15,37,-4,32,28,-8],[17,-34,11,-2],[49,-57,17,6],[13,25,72,166,60,20],{drag:-6,gaze:3,trail:[4,8,202,125,49,.5,.44],light:true})
const down6=frame([-16,0,-23,-.76],[1,27],[-17,47,-5,26,38,-6],[18,-37,12,-4],[54,-38,16,8],[18,24,54,190,59,23],{gaze:2})
const down7=frame([-14,-1,-15,-.78],[1,32],air,[25,-30,11,4],[57,-19,17,9],[11,15,23,232,67,20])
add('DownCut','空中下劈','刀法',100,-1,[down1,down2,down3,down4,down5,down6,down7,fall],[2,3,3,4,4,5,6,8],true)
const rebound=[
 frame([-1,-15,-9,-.23],[2,9],[-25,19,-4,25,16,-6],[41,7,13,-5],[-36,21,13,-9],[0,20,91,160,57,16],{gaze:5,light:true,speed:[-11,41,88,84],drag:11,antY:9}),
 frame([-5,-12,-17,-.56],[0,19],[-19,36,2,27,28,-4],[-28,34,11,1],[38,50,14,-7],[9,19,67,174,61,19],{gaze:4,antY:10,drag:14}),
 frame([-12,-6,-22,-.77],[-1,27],tuck,[4,49,12,2],[43,54,13,-6],[7,17,42,212,64,23],{antY:13,drag:10}),take]
add('Pogo','下劈回弹','刀法',24,-1,rebound)


const attackTicks=[2,3,3,4,4,5,6,8]
const side=[
 frame([-13,-1,7,-.74],[4,31],tuck,[3,49,12,5],[44,26,16,-7],[11,8,-55,223,65,23],{drag:5}),
 frame([-15,6,2,-.77],[9,31],tuck,[20,52,12,2],[61,15,14,-4],[-21,-8,-135,156,56,23],{drag:20,antY:7,trail:[0,-1,208,-65,-149,.8,.93],light:true}),
 frame([-21,5,-11,-.86],[6,33],[-8,52,-5,39,43,-4],[30,46,11,8],[64,14,16,-3],[-31,10,-170,160,56,22],{drag:20,antY:11,trail:[-10,-3,208,-131,-193,1,1],light:true}),
 frame([-20,10,-14,-.76],[7,35],[-9,55,-3,42,40,-4],[32,49,11,3],[69,21,16,0],[-32,20,-187,162,54,20],{drag:13,antY:9,trail:[-8,1,205,-148,-216,.93,1],light:true}),
 frame([-17,11,-10,-.7],[7,37],[-7,55,-2,38,48,-2],[22,49,12,5],[62,28,15,-2],[-28,25,-196,159,49,22],{drag:9,antY:1,trail:[-7,5,201,-150,-205,.43,.66],light:true}),
 frame([-7,6,-17,-.4],[12,31],[-4,52,-4,29,53,-2],[16,49,11,7],[51,15,14,-4],[-24,19,-226,148,56,24],{drag:-6,gaze:2}),
 frame([-11,3,-20,-.5],[1,30],tuck,[14,35,12,4],[55,8,14,-4],[4,17,51,180,65,28],{drag:-12}),fall]
add('AirCut','空中横斩','刀法',100,-1,side,attackTicks,true)
const backhand=[down1,
 frame([-9,4,-17,-.68],[4,27],[-10,48,-6,28,47,-5],[13,-16,12,2],[49,-26,16,6],[-22,21,145,148,57,23],{drag:1,gaze:2,trail:[-8,6,189,63,155,.72,.9],light:true}),
 frame([-20,8,-7,-.9],[2,33],[-6,53,-5,36,49,-1],[32,24,11,7],[62,-3,17,2],[-28,20,169,162,60,22],{drag:11,gaze:1,trail:[-12,7,201,129,189,1,.94],light:true}),
 frame([-17,6,6,-.83],[6,35],[-8,54,-4,38,48,-4],[30,39,12,4],[66,13,16,5],[-31,11,188,162,57,21],{drag:12,gaze:-3,trail:[-7,0,204,148,221,.98,1.02],light:true}),
 frame([-11,2,9,-.65],[4,31],[-7,53,-3,28,53,-5],[19,49,12,5],[55,32,16,2],[-28,6,200,153,51,25],{drag:9,trail:[-5,1,203,165,228,.4,.52],light:true}),
 frame([-4,6,14,-.56],[7,31],tuck,[21,52,13,-4],[44,29,16,-6],[-13,-4,228,170,56,22],{drag:3}),up7,fall]
add('AirReturn','空中反手斩','刀法',100,-1,backhand,attackTicks,true)
const wall=seq(4,(i,t,s,c)=>frame([15,1+s*2,6+c*3,.7],[2,31+s],[-16,55,-6,-14,28,6],[31,33,10,2],[64,11-c*7,14,8],[18,23,49+s*2,235,65,27],{other:[-15,-5-s*2,-5],drag:4*c,gaze:2}))
add('WallSlide','贴墙滑落','身法',12,0,wall)
const wallCut=[wall[0],
 frame([17,3,10,.86],[-1,29],[-16,55,-5,-13,35,6],[30,33,12,-3],[54,-11,15,5],[31,-4,-41,159,55,20],{other:[-15,6,4],drag:-9,trail:[7,0,205,-100,-33,.68,.78],light:true}),
 frame([19,3,-1,.87],[2,31],[-16,55,-5,-13,35,6],[27,37,12,-6],[3,-38,12,-5],[37,10,-9,159,55,19],{other:[-15,6,4],drag:-12,trail:[8,0,206,-54,11,1,.98],light:true}),
 frame([18,7,13,.92],[4,34],[-16,55,-5,-13,38,5],[24,41,12,-6],[0,-37,14,3],[37,17,4,157,56,19],{other:[-15,6,4],drag:-8,trail:[7,1,208,-34,39,.91,.89],light:true}),
 frame([16,11,14,.74],[2,33],[-16,55,-5,-13,38,5],[23,42,11,-7],[-4,-34,14,1],[34,23,12,157,54,19],{other:[-15,6,4],drag:-2,trail:[5,0,206,-31,43,.37,.52],light:true}),
 frame([13,8,9,.69],[3,32],[-16,55,-5,-13,38,5],[29,41,11,-6],[44,-32,15,4],[27,24,29,177,57,18],{other:[-15,6,4]}),wall[2],wall[3]]
add('WallCut','贴墙离壁斩','刀法',100,-1,wallCut,attackTicks,true)
const kick=[
 frame([-5,6,-8,-.73],[3,28],[16,56,6,14,31,-5],[-26,-9,10,6],[-33,-21,12,2],[-14,24,131,206,62,21],{other:[15,4,-6],drag:5}),
 frame([-20,-4,0,-.91],[-5,24],[16,55,0,13,35,-5],[12,38,11,2],[34,12,14,-5],[-13,22,92,188,57,20],{drag:21,antY:8}),
 frame([-26,-8,8,-.96],[-5,24],[5,54,-3,29,44,-1],[31,44,10,4],[68,31,14,-2],[-6,20,33,208,57,18],{drag:26,antY:14,speed:[21,21,17,93]}),
 frame([-23,-8,-1,-.91],[0,26],[-10,47,-6,37,53,-4],[24,49,12,4],[63,39,14,-3],[-13,12,16,245,64,27],{drag:20,antY:9}),take,fall]
add('WallKick','蹬墙跳','身法',24,-1,kick,[1,1,1,2,2,2])
const jump2=[
 frame([-9,6,-17,-.45],[3,22],[-15,37,-5,26,37,-4],[21,-20,12,3],[45,-33,16,9],[-19,4,0,244,68,31],{drag:-5,antY:4}),
 frame([-8,13,-22,-.38],[0,27],[-21,36,1,24,40,-4],[20,7,12,1],[42,-15,15,8],[-23,18,13,232,65,26],{scaleY:.9,drag:4,antY:10}),
 frame([-10,-4,10,-.33],[1,27],[-22,51,-4,29,51,-5],[-29,45,13,8],[45,44,15,-10],[-9,9,21,237,67,29],{gaze:-5,drag:10,antY:12}),
 frame([-11,-17,21,-.7],[-2,26],[-11,58,1,21,61,-4],[-18,61,11,6],[33,65,15,-9],[-21,4,35,239,72,30],{gaze:-6,drag:12,antY:10,scaleY:1.03}),
 frame([-17,-12,14,-.91],[-4,23],[-18,47,-2,24,57,-3],[-8,57,12,6],[39,57,14,-4],[-25,2,24,247,74,31],{gaze:-4,drag:17,antY:9}),
 frame([-12,-8,2,-.84],[-1,29],tuck,[1,50,11,7],[55,43,14,-4],[-18,2,12,250,75,31],{drag:14,antY:7}),take,fall]
add('DoubleJump','二段跳','身法',16,-1,jump2)

const gun=['身法','法术','日常','梦境']
const downDash=seq(5,(i,t,s,c)=>{
 const [hx,hy,a]=[[-15,-1,-27],[-11,11,-46],[-6,21,-64],[-8,25,-62],[-7,22,-63]][i]
 return frame([hx,hy,a,-.6],[i<2?10:4,i===0?0:-12],[0,-26,5,16,-38,2],
   [-12,-28,10,-6],[7,-54-i*4,14,-5],[23,9,[-31,-56,-82,-85,-84][i],i===0?231:253,65,20],
   {drag:[9,17,25,21,20][i],gaze:4,antY:10,other:[17,15,2],speed:i>0?[-1,-5,-88,180+s*20]:null})
})
add('DashDown','向下冲刺',gun[0],20,2,downDash)
const landing=[
 frame([-11,23,-31,-.3],[1,46],[-23,59,-7,25,60,-6],[5,-32,10,2],[35,-51,16,2],[25,28,-73,233,73,26],{scaleY:.84,antY:11,drag:12}),
 frame([-21,28,-18,-.65],[-2,49],[-25,60,-9,31,60,-6],[25,33,10,3],[48,-19,14,2],[9,39,-36,233,62,21],{scaleY:.79,antY:14,drag:-2}),
 low,crouch,pose()]
add('DashLand','俯冲着地',gun[0],20,-1,landing)
add('HeavyLand','重落地',gun[0],12.5,-1,[landing[1],{...low,scaleY:.74,blink:.2},low,{...low,antY:6,drag:4},crouch,pose()],[1,1,2,3,2,1])
// The four shadow dash clips share one onset and two recovery poses.
 // KIS holds the last drawing for five ticks. Gameplay can end the motion earlier.
const dashTicks=[1,1,1,1,1,1,5]
const darkDown=seq(7,i=>i===6?{...downDash[0],head:[-15,5,-24,-.77],hip:[4,15],feet:[4,24,2,24,19,0],face:18,nail:[14,14,-37,184,58,24],other:[10,14,1],speed:null}:
  {...downDash[[0,1,2,3,4,2][i]],shadow:true})
add('ShadeDown','暗影俯冲',gun[0],25,-1,darkDown,dashTicks)
const dash=seq(7,(i,t,s,c)=>{
 const x=[-18,-27,-32,-38,-36,-37,-34][i],y=[9,8,6,5,6,5,7][i]
 return frame([x,y,-10-s*3,-.96],[4,22],[21,32,3,53,21,2],
   [58,38,12,1],[85+8*s,15+6*c,18,-3],[-9,10,c*3,281,65,34],{drag:i?37:27,antY:i?20:12,shadow:true,speed:[0,9,0,222+22*s]})
})
add('ShadeDash','暗影疾冲',gun[0],25,-1,dash,dashTicks)
add('ShadeDrill','锋利之影俯冲',gun[0],25,-1,darkDown.map(p=>({...p})),dashTicks)
const crystal=seq(4,(i,t,s,c)=>frame([-21,7+s*2,-14,-.94],[15,22+s],[31,33,-1,54,26,0],
  [53,37+4*s,13,1],[83+6*c,13+4*s,18,-4],[-29,24,180+s*.95,245,61,30],{drag:33,antY:17,gaze:-2,speed:[7,10,1,220+28*c],light:true}))
add('Superdash','超级冲刺',gun[0],20,0,crystal)
add('ShadeSharp','锋利之影突进',gun[0],25,-1,dash.map(p=>({...p})),dashTicks)
const slideStop=[
 frame([-27,16,-16,-1],[8,35],[-20,59,-2,44,59,-3],[29,47,12,4],[64,17,16,-3],[3,21,1,271,64,28],{drag:26,antY:16}),
 frame([-22,10,-12,-.7],[2,33],[-24,59,-6,38,58,-7],[26,49,11,8],[54,27,15,-3],[-4,20,-8,267,73,28],{drag:21,antY:8}),
 frame([-7,0,8,-.5],[3,34],[-15,59,-6,29,59,-6],[-36,44,11,-2],[29,47,17,-4],[-23,14,-22,266,75,29],{drag:-12}),
 pose({drag:-6,antY:4})]
add('Skid','冲刺收步',gun[0],20,-1,slideStop)
const brake=[
 frame([-29,8,-18,-.82],[0,27],[12,47,-1,47,32,-5],[49,38,9,4],[69,21,15,-6],[-24,18,166,246,59,24],{drag:22,antY:6}),
 frame([-16,-5,-19,-.72],[-8,23],[-33,38,-3,-4,48,-5],[16,34,12,-1],[50,17,16,-4],[-18,15,141,213,58,23],{drag:5,antY:6}),
 frame([11,-7,11,-.55],[6,27],[-23,46,-1,-2,53,-5],[-39,31,11,3],[-44,7,14,-6],[-12,5,111,228,62,16],{drag:-18}),
 frame([5,-5,13,-.45],[0,27],[-23,43,1,5,54,-3],[-35,23,11,1],[-29,6,15,4],[15,21,55,223,60,24],{drag:-16}),jump2[5],fall]
add('AirBrake','空中急停',gun[0],15,-1,brake,[1,1,1,1,2,2])
add('WallBrake','撞墙收刀',gun[0],20,-1,[{...wall[1],scaleX:.81,drag:14,antY:9},wall[2],wall[3],wall[0]])
const supWait=seq(6,(i,t,s,c)=>frame([-19,15-2*s,-11,-.83],[1,40],ground,[13,56,10,6],[51,37+c*5,16,-2],[-26,23,-30+s*1.1,246,75,21],{gaze:-2,drag:6*s,antY:8,sparks:[-15,10,42*t,69,1,.75]}))
add('CrystalLoad','水晶蓄势',gun[0],20,2,[crouch,low,...supWait])
add('CrystalWall','壁上蓄势',gun[0],20,3,[...wall.slice(0,3),...wall.map((p,i)=>({...p,head:[15,4,5,.78],nail:[23,20,24-i,233,64,21],sparks:[26,14,60*i,66,1,.85]}))])

// Healing. Angle the heavy nail away from the mask, then draw the cloak back in.
const restNail=[11,22,8.45,234,65,30]
const focus=seq(5,(i,t,s,c)=>frame([-10,11+1.5*c,-13+s,-.28],[0,41],[-16,61,-3,15,61,-5],
 [-20+s*2,54,13,6],[14+s*3,55,14,-6],[9,18+c,8.8,239,68,31],
 {other:[-14,37,4],drag:4*s,antY:2*s,gaze:6,blink:.9,sparks:[-9,27,60*t,29+4*s,0,.52+.25*c]}))
add('Focus','凝神回血',gun[1],12,2,[pose({head:[-15,1,-7,-.59],nail:[-13,20,-5,253,73,30]}),crouch,...focus])
const recover=seq(6,(i,t,s,c)=>frame([-9,2-c*2,12+3*c,-.36],[1,36],ground,
 [-32-s*6,42,14,2],[27+4*s,38-c*4,16,-8],[13,18,8.8,239,68,31],
 {other:[-18,28,4],drag:5*s,antY:2*c,gaze:-5,sparks:[-8,6,90*t,60+8*s,2,.88]}))
add('Heal','回血成功',gun[1],12,5,[focus[1],focus[4],{...recover[0],scaleY:1.08},{...recover[1],gaze:-6},recover[3],...recover])
add('FocusEnd','收势起身',gun[1],14,-1,[focus[3],crouch,pose({head:[-14,2,4,-.6],nail:[-20,21,-7,258,69,26],drag:5}),pose()])
const castStart=frame([-11,8,-11,-.63],[1,40],[-21,60,-4,27,60,-5],[8,48,10,3],[38,42,14,-5],[-9,23,-23,245,71,25],{gaze:-1,other:[-22,28,6],drag:-6})
add('CastPrep','法术起手',gun[1],30,-1,[crouch,castStart,{...castStart,head:[-10,3,5,-.65],drag:-8,sparks:[-33,9,2,24]}])
const orb=[
 frame([-18,4,-9,-.9],[2,35],[-17,60,-2,27,60,-3],[23,47,13,1],[50,28,15,-5],[11,19,-7,244,74,31],{other:[-48,16,-1],drag:15,sparks:[-43,12,1,36]}),
 frame([-10,-1,8,-.88],[7,35],[-23,60,-3,25,60,-6],[40,48,11,1],[72,8,17,-4],[17,20,2,250,73,26],{other:[-47,14,2],drag:28,antY:5,sparks:[-48,9,-10,60]}),
 frame([9,-7,16,-.74],[11,32],[-19,60,-6,22,60,-7],[32,41,11,1],[77,-9,15,5],[24,13,0,244,77,24],{other:[-30,9,3],drag:26,gaze:-2,antY:7}),
 frame([10,-1,12,-.72],[12,34],[-18,60,-8,23,60,-6],[35,42,11,1],[69,10,17,1],[21,17,-2,244,77,24],{other:[-25,16,4],drag:18,gaze:-2}),
 frame([-1,4,1,-.7],[4,37],[-14,60,-7,21,60,-5],[22,48,12,3],[52,33,15,-2],[4,18,-9,252,76,27],{other:[-23,20,3],drag:12}),pose()]
add('Fireball','灵魂飞弹',gun[1],20,-1,orb)
add('ShadeSoul','暗影之魂',gun[1],20,-1,orb.map((p,i)=>({...p,head:[p.head[0]+(i<4?4:0),p.head[1],p.head[2]-3,p.head[3]],sparks:i<4?[-42,13,35*i,80-i*7,1,.95-i*.17]:null,drag:p.drag+4||1})))
const wail=seq(6,(i,t,s,c)=>frame([1+s*1.1,-9+c,27+s*3,-.22],[4,33],[-25,59,-4,25,59,-5],
 [-50+s*5,34+c*6,13,7],[47+c*6,33+s*5,14,-7],[16,22,7,253,72,22],
 {gaze:-9,drag:6*s,antY:-2,other:[-27,15,7],sparks:[-4,-19,85*t,87+18*c,0,.72]}))
add('WailPrep','仰啸蓄势',gun[1],20,-1,[low,crouch])
add('Wail','上吼',gun[1],20,1,[up1,...wail])
add('Abyss','深渊尖啸',gun[1],20,1,[up1,...wail.map((p,i)=>({...p,head:[p.head[0],p.head[1]-3,29,-.25],sparks:[-2,-26,45*i,110,1,.88],drag:p.drag+5}))])
add('WailEnd','上吼收势',gun[1],20,-1,[wail[1],up1,crouch,pose()])
const dive=seq(3,(i,t,s,c)=>frame([-10,16+c,-20,-.29],[0,-8],[-10,-32,4,23,-39,-2],
 [-23,-60,13,-6],[26,-77+8*s,17,6],[23,12,-79+c,249,63,20],
 {drag:13,gaze:4,antY:-4,other:[-21,34,1],speed:[-5,-16,-90,169+20*s]}))
add('QuakePrep','砸地前摇',gun[1],20,-1,[take,jump2[5],{...down1,drag:16},downDash[1],dive[0]])
add('QuakeFall','荒芜俯冲',gun[1],20,0,dive)
add('QuakeDark','黑暗降临',gun[1],20,0,dive.map(p=>({...p,shadow:true})))
add('QuakeLand','震地收招',gun[1],12,-1,[landing[0],landing[1],{...low,tips:tips([-60,51,11,3],[58,49,14,-2]),drag:4,scaleY:.84},low,crouch,pose()],[1,1,2,2,2,1])
const chargeDream=seq(5,(i,t,s,c)=>frame([-8,7+1*c,-8,-.52],[2,39],[-13,60,-7,26,60,-4],
 [-18,56,11,4],[35,49-c*4,14,-4],[6,17,-49+s,253,69,25],
 {other:[-13,25,6],gaze:2,drag:-3+s*5,sparks:[10,8,85*t,52,2,.65]}))
add('DreamCharge','梦之钉蓄力',gun[3],12,2,[pose(),castStart,...chargeDream])
add('DreamCut','梦之钉出鞘',gun[3],18,-1,[chargeDream[1],
 frame([-15,5,-8,-.76],[8,36],ground,[29,38,12,5],[57,23,16,-3],[-21,12,-150,232,65,25],{trail:[1,14,275,-54,-155,.7,1],light:true}),
 frame([-25,12,-11,-.85],[-2,40],[-24,60,-6,39,60,-4],[11,48,11,3],[61,18,16,-4],[-29,24,-175,253,68,27],{drag:19,trail:[-1,16,298,-100,-187,.93,.92],light:true,sparks:[-53,8,0,92,2]}),
 frame([-27,18,-15,-.75],[0,43],[-28,60,-7,40,60,-3],[20,55,11,2],[57,33,14,-4],[-35,24,177,264,71,27],{drag:17,trail:[-3,16,310,-136,-188,.6,.62],light:true}),
 frame([-20,15,-12,-.69],[0,42],ground,[13,55,11,4],[42,40,14,-4],[-30,21,-177,237,67,29],{drag:9,light:true}),
 {...up7,nail:[-22,15,-135,141,56,23]},up7,pose()],[1,1,1,1,2,1,1,2])
add('DreamCancel','梦之钉收回',gun[3],18,-1,[chargeDream[1],castStart,pose()])
add('DreamGate','梦门引导',gun[3],12,3,[pose(),crouch,{...focus[0],nail:[-1,22,-31,242,68,29]},...focus.map((p,i)=>({...p,nail:[3,20,-69,246,68,29],sparks:[-2,10,i*29,82,2,.94]}))])

const walk=seq(8,(i,t,s,c)=>{
 const bob=2.4*Math.cos(4*Math.PI*t)
 // A foot stays at ground height through the support half of each stride.
 return frame([-14+s*1.7,1.5+bob,-8+c*3,-.8],[-1,35+bob],[-5-s*18,60+Math.min(0,c*11),-6,7+s*18,60-Math.max(0,c*12),-5],[-5+5*s,52+2*c,10,3],[35+6*c,44-4*s,14,-6],[-25,19+bob,-14+c*2,261,75,27],{drag:1.8+4*s,antY:2*c})
})
add('Walk','慢步',gun[2],10,0,walk)
const sprint=seq(8,(i,t,s,c)=>{
 const h=4*Math.cos(t*4*Math.PI)
 return frame([-27,15+h,-17+s*2,-.99],[3,33+h],[-3-s*26,58+Math.min(0,c*19),-8,17+s*27,58-Math.max(0,c*17),-7],[44,37+5*s,12,3],[70+c*6,18-6*s,16,-4],[1,17+h,1+c*2,255,68,29],{drag:26+5*s,antY:12})
})
add('Sprint','疾跑',gun[0],16,0,sprint)
add('RunStop','收步停身',gun[0],24,-1,[sprint[3],slideStop[0],crouch,slideStop[2],pose({drag:-4}),pose()])
const lookUp=seq(5,(i,t,s,c)=>frame([-9,-3+c,22+s*1.7,-.69],[0,34+c],ground,[-11,54+s*2,11,6],[32+c*2,48,15,-7],[-24,16+c,-10+s*.6,263,75,27],{gaze:-8,drag:-4+s*2,antY:c}))
const lookDown=seq(5,(i,t,s,c)=>frame([-20,9+c,-28+s*1.6,-.63],[0,38+c],ground,[0,55-c,10,6],[37+s*2,47,15,-6],[-22,23+c,-18+c*.55,263,74,27],{gaze:7,drag:4+c*2}))
const lift=pose({head:[-12,-2,9,-.78],gaze:-4}),lower=pose({head:[-16,4,-17,-.76],gaze:4})
add('LookUp','仰头观察',gun[2],12,1,[lift,...lookUp])
add('LookDown','低头观察',gun[2],12,1,[lower,...lookDown])
add('LookEndUp','仰视收势',gun[2],20,-1,[lookUp[0],lift,pose()])
add('LookEndDown','俯视收势',gun[2],20,-1,[lower,pose()])
const map=seq(7,(i,t,s,c)=>frame([-12,3+1.4*c,-13+3*s,-.45],[0,37],ground,[-10+c*2,53,10,3],[27+s*2,49,14,-4],[12,24,-23,247,65,21],{park:true,prop:'map',booktilt:1+3*s,gaze:6,drag:3*s,antY:2*c}))
add('MapIdle','查看地图',gun[2],12,0,map)
const mapOpen=[lower,{...map[1],book:.45},{...map[0],book:.81}]
add('MapOpen','展开地图',gun[2],12,-1,mapOpen)
add('MapAway','收起地图',gun[2],12,-1,[mapOpen[2],mapOpen[1],lower])
add('MapWalk','移动看图',gun[2],10,0,walk.map((p,i)=>({...map[i%7],head:[-13,p.head[1]+3,-17,-.5],feet:p.feet,hip:p.hip,tips:p.tips,nail:[13,22+p.head[1],-23+i%2,245,66,21]})))
const sitting=seq(6,(i,t,s,c)=>frame([-4,15+1.4*c,-4+2*s,-.23],[-1,44],[-25,56,4,12,56,-1],[-23,56,14,4],[18,56,15,-4],[15,24,-64+s*.6,245,68,20],{park:true,drag:2*c,antY:2*s,blink:i===4?.38:1}))
add('Sit','长椅休息',gun[2],9,0,sitting)
add('SitDown','入座',gun[2],10,-1,[pose(),{...crouch,nail:[-8,22,-30,253,70,25]},{...sitting[0],nail:[13,26,-49,240,61,21]},sitting[1]])
add('StandUp','从长椅起身',gun[2],12,-1,[sitting[1],{...sitting[0],nail:[13,26,-49,240,61,21]},{...crouch,nail:[-8,22,-30,253,70,25]},lift,pose()])
const sitMap=sitting.map((p,i)=>({...p,prop:'map',booktilt:i-3,gaze:4,blink:1,head:[-6,13,-9,-.43]}))
add('BenchMap','长椅查图',gun[2],10,0,sitMap)
const swim=seq(6,(i,t,s,c)=>frame([-18,17+3*c,-5+s*4,-.87],[7,36],null,[18,38,11,2],[53,30+c*6,14,-2],[14,20+s*2,-11+c*3,239,62,27],{swim:true,other:[-36-12*c,36+5*s,2],drag:9+6*s,antY:3*c}))
add('Swim','游泳划水',gun[2],12,0,swim)
add('Float','水面停留',gun[2],12,0,swim.map((p,i)=>({...p,head:[-9,16+Math.sin(i*Math.PI/3)*3,-1,-.5],nail:[9,20,-19+i*.65,239,62,30],other:[-21,40,2],drag:i-3})))
add('Splash','入水',gun[2],12,-1,[downDash[1],{...swim[0],head:[-11,33,-7,-.52]},swim[0],swim[1],swim[2]])
add('LanternIdle','提灯站立',gun[2],12,0,lookDown.map((p,i)=>({...p,head:[-12,-1+i*.5,-5,-.8],nail:[0,16,-16,246,71,29],prop:'lamp',booktilt:i*2-5,other:[-44,23,3]})))
add('LanternRun','提灯跑动',gun[2],12,0,walk.map((p,i)=>({...p,prop:'lamp',nail:[8,17+p.head[1],-5,250,67,25],booktilt:-6+7*Math.sin(i*Math.PI/4),other:[-44,23,3]})))

// Short-lived transitions still have a distinct body pose, even if the host skips frames.
const flag=seq(5,(i,t,s,c)=>frame([-11,12+3*c,-19+s,-.57],[1,41],ground,[-9,55,10,3],[31,52+s,13,-6],[-17,25,-8+c*2,251,66,27],{gaze:5,drag:-6+s,antY:5,blink:i===0?.5:.89}))
add('HurtIdle','虚弱喘息',gun[2],10,0,flag)
const flinch=seq(5,(i,t,s,c)=>frame([4,4+2*s,19+s*2,-.6],[7,39],[-18,60,-7,22,60,-6],[-26-c*2,49,11,4],[42+s*6,41,13,-6],[-9,17,-19+s*2,255,71,29],{gaze:-5,drag:-13+4*s,antY:6}))
add('RoarLock','受吼后仰',gun[2],12,1,[low,...flinch])
add('Recover','受险重新起身',gun[2],16,-1,[{...low,blink:.1,nail:restNail},{...low,blink:.25,nail:restNail},flag[1],flag[2],crouch,lower,pose()],[4,3,2,2,2,3,4])
const dazed=[
 frame([-7,25,-14,-.41],[3,46],[-24,60,1,24,60,2],[-30,53,13,4],[32,52,15,-2],restNail,{park:true,antY:9,blink:.45}),
 frame([-10,27,-18,-.22],[2,44],[-16,60,-3,19,60,-4],[-28,57,11,3],[22,55,14,0],restNail,{park:true,antY:9,blink:.1}),
 frame([-8,29,-18,-.22],[0,44],[-15,60,-4,17,60,-4],[-25,57,11,2],[21,57,15,0],restNail,{park:true,antY:15,blink:.1})]
add('Prone','倒地屈膝',gun[2],12,-1,[crouch,low,...dazed])
add('Rise','伏地起身',gun[2],12,-1,[dazed[2],dazed[1],dazed[0],flag[1],flag[3],crouch,slideStop[2],pose()],[3,2,2,2,1,1,1,2])
const turn=seq(5,(i,t,s,c)=>frame([1+c*.8,0+s,0,0],[1,36],[-10,61,-4,12,61,-2],[-24,51,11,6],[20+c*2,49,14,-5],[14,19,-32+i*.45,245,71,24],{back:true,drag:c,park:true}))
add('Enter','转身进门',gun[2],12,3,[pose(),{...lift,head:[-6,2,0,-.23]}, {...turn[0],head:[0,0,1,.54]},...turn])
add('Exit','离开门洞',gun[2],12,-1,[turn[1],turn[2],{...lift,head:[-2,2,0,-.11]},lower,pose()])
const item=seq(6,(i,t,s,c)=>frame([-4,-2+c,15+s*2,-.32],[2,34],ground,[-17,49,13,5],[31,44-s*2,14,-5],[10,24,6,251,66,28],{park:true,other:[-39,-30+c*2,-5],gaze:-7,drag:3*s,sparks:[-39,-34+c*2,33*t,43,2,.94]}))
add('Collect','接取物品',gun[2],12,2,[crouch,lift,...item])
add('Inspect','端详物品',gun[2],12,1,[lower,...item.map((p,i)=>({...p,head:[-8,2+i*.2,-15,-.49],gaze:6,other:[-35,29,4],sparks:[-32,20,12*i,17,2,.8]}))])
add('Challenge','挑战起势',gun[2],12,4,[low,crouch,castStart,chargeDream[1],...lookUp.map((p,i)=>({...p,nail:[-13,12,-76+i*.68,242,69,23],drag:7-i}))])
const liftArt=frame([-4,3,5,-.43],[3,36],[-26,60,0,28,60,-1],[16,54,12,4],[43,37,16,-5],[12,4,-27,255,70,26],{drag:13,other:[4,18,3]})
add('SpinStart','蓄力旋风起手','刀法',30,-1,[crouch,liftArt,frame([1,1,-2,-.3],[3,34],tuck,[-44,27,12,2],[56,16,15,-2],[14,17,-6,257,67,21],{light:true,spread:7})])
add('SpinEnd','蓄力旋风收势','刀法',30,-1,[{...liftArt,head:[6,4,7,.23],nail:[23,16,3,255,68,24]},slideStop[2],pose()])
// Alternate low-profile focus gait used when a mobile-healing animation is actually selected.
const curl=seq(6,(i,t,s,c)=>frame([-11+3*s,33+c*2,-4,-.76],[3,48],[-14,60,-2,22+s*4,60,-3],[8,56,11,1],[45+s*6,57,17,-6],[13,42,-11+s,209,45,27],{scaleY:.76,antY:13,drag:5+c*6,park:true}))
add('Crawl','低姿移动回血',gun[1],12,0,curl.map((p,i)=>{
 const a=deg*i*60,u=Math.sin(a),v=Math.cos(a)
 return {...p,feet:[-14+8*v,60-6*Math.max(0,u),-2,22-8*v,60-6*Math.max(0,-u),-3]}
}))
add('Curl','低姿回血',gun[1],12,0,curl.map((p,i)=>({...p,head:[-9,32+Math.sin(deg*i*60),-6,-.4],drag:0,feet:null,sparks:[0,32,21*i,32,2,.67]})))
add('CurlStart','低姿收拢',gun[1],17,-1,[focus[0],crouch,low,curl[0]])
add('CurlEnd','低姿起身',gun[1],17,-1,[curl[1],low,crouch,focus[1],pose()])
// Secondary states. KIS has separate tracks for these, including the bench versions.
const benchDrift=seq(5,(i,t,s,c)=>({...sitting[i],head:[-14,26+1.5*c,-17+2*s,-.35],blink:.08,drag:-3+s,antY:8+2*s}))
add('Doze','长椅打盹',gun[2],9,2,[{...sitting[3],blink:.62},{...sitting[2],blink:.26,head:[-8,20,-10,-.3]},...benchDrift])
add('Rouse','长椅醒来',gun[2],12,-1,[benchDrift[0],benchDrift[1],{...benchDrift[2],blink:.41},sitting[4],{...sitting[0],head:[-6,8,5,-.72],drag:-2},sitting[1],sitting[2]],[2,1,1,1,1,1,2])
add('BenchOpen','坐姿展图',gun[2],12,-1,[sitting[1],{...sitMap[1],book:.32},{...sitMap[2],book:.72},sitMap[3]])
add('BenchAway','坐姿收图',gun[2],12,-1,[sitMap[3],{...sitMap[2],book:.79},{...sitMap[1],book:.39},{...sitting[0],gaze:5},sitting[0]])
const breeze=seq(5,(i,t,s,c)=>frame([-16,3+1.3*s,-12,-.77],[1,38],ground,[26+5*s,41+6*c,11,6],[56+c*3,22-9*s,15,-5],[-20,19,-10+c*1.4,259,74,27],{drag:20+5*c,antY:7+2*s,gaze:-1}))
add('Breeze','逆风站立',gun[2],12,0,breeze)
add('FocusPulse','单次回复',gun[1],21.74,-1,[focus[1],recover[0],{...recover[2],head:[-6,-4,7,-.35],scaleY:1.06},recover[4],focus[2]])
add('Thorn','受击反刺',gun[1],20,-1,[{...low,blink:.21},frame([-2,9,5,-.2],[0,37],ground,[-36,39,14,4],[43,31,17,-4],[-3,18,-19,253,69,26],{spread:5,sparks:[-4,2,0,70,1]}),{...recover[0],sparks:[-2,10,30,109,1]}, {...recover[1],sparks:[-2,10,72,98,1,.71]},flinch[1],lower])
const braceDream=frame([-12,6,2,-.81],[8,39],[-17,60,-6,31,60,-5],[23,42,12,5],[55,22,17,-7],[14,6,-26,242,79,22],{light:true,drag:9,gaze:-4,sparks:[12,4,22,68,2]})
add('DreamReady','梦之钉出手前摇',gun[3],12,-1,[chargeDream[2],chargeDream[4],{...braceDream,head:[-10,5,1,-.76],nail:[12,16,-42,250,69,26]},braceDream,{...braceDream,drag:12,sparks:[23,8,49,98,2]}])
const liftDream=seq(6,(i,t,s,c)=>frame([-5,-8+3*c,11+3*s,-.42],[2,26+c],[-14,49+3*s,-3,16,54-2*s,-3],[-21,53-c*3,13,2],[29,52+s*4,14,-3],[10,15,-59+c*2,241,70,22],{park:true,gaze:-6,drag:-c*4,spread:3+s,other:[-28,6,-5],sparks:[6,24,41*i,94,2,.78]}))
add('DreamLift','梦境浮升',gun[3],12,2,[crouch,{...focus[2],nail:[9,18,-29,239,68,26]},...liftDream])
add('GateOut','穿入梦门',gun[3],15,-1,[focus[2],{...liftDream[0],nail:[9,18,-29,239,68,26],blink:.28},liftDream[2],{...liftDream[3],scaleX:.81,scaleY:1.14,speed:[0,12,90,92]},{...liftDream[5],blink:.1,scaleX:.66,scaleY:1.26,speed:[0,12,90,144]}])
add('GateIn','梦门落定',gun[3],15,-1,[{...liftDream[5],blink:.15,speed:[2,-3,-90,126]},liftDream[2],{...liftDream[0],nail:[9,18,-29,239,68,26],gaze:3},low,crouch,pose()])
const knocked=seq(5,(i,t,s,c)=>frame([7+3*s,-7+3*c,32+6*s,-.59],[2,24+c],[-22,36-s*3,-4,17,48-c*6,-6],[-38,24+c*3,11,5],[32,38+s*4,15,-3],[15,16,46+s*6,236,64,28],{drag:-17+6*c,antY:4,blink:i<2?.09:.48,gaze:-4}))
add('HazardSpike','触刺弹开',gun[2],15,-1,[low,
 {...knocked[0],nail:[-3,20,18,243,66,28]}, {...knocked[1],speed:[0,33,91,81]},
 knocked[2],knocked[2],knocked[3],knocked[4],{...knocked[4],nail:[9,14,24,242,67,28],head:[5,-3,19,-.61]}])
add('HazardAcid','落入酸池',gun[2],12,2,[fall,swim[2],...swim.slice(0,4).map((p,i)=>({...p,head:[-13,28+i*1.7,14+2*i,-.48],blink:.12,other:[-35,7+i*6,-6],antY:5-i*3,sparks:[0,31,20*i,51,0,.68]}))])
add('DreamFade','梦境消散',gun[3],12,5,[knocked[0],{...knocked[1],nailFade:.64},{...knocked[2],nailFade:.26,park:true},...liftDream.slice(0,5).map((p,i)=>({...p,nail:null,blink:.06,head:[3,2-i*1.8,17,-.16],sparks:[1,18,37*i,67+13*i,2,.85]}))])
// Split distinct host clips that previously shared a fallback animation.
const branches=[["QuakeLandDark","黑暗降临着地",1,"QuakeLand","Quake Land 2"],
 ["AbyssEnd","尖啸收势",1,"WailEnd","Scream End 2"],
 ["DreamStart","梦之钉起势",3,"DreamCharge","DN Start"],
 ["GateCharge","梦门传送蓄力",3,"DreamGate","DG Warp Charge"],
 ["GateCancel","取消梦门传送",3,"DreamCancel","DG Warp Cancel"],
 ["GateSetEnd","设置梦门收势",3,"GateIn","DG Set End"],
 ["DreamLand","梦境落地",3,"GateIn","Dreamer Land"],
 ["SpikePrep","触刺起势",2,"HazardSpike","Spike Death Antic"],
 ["MapTurn","持图转身",2,"MapWalk","Map Turn"],
 ["MapUpdate","补绘地图",2,"MapIdle","Map Update"],
 ["SitLean","长椅前倾",2,"Sit","Sit Lean"],
 ["WaterIdle","入水后停留",2,"Float","Surface InToIdle"],
 ["WaterSwim","入水后起游",2,"Swim","Surface InToSwim"],
 ["WakeSeated","长椅醒后坐起",2,"Rouse","Wake To Sit"],
 ["FullyProne","伏地静卧",2,"Prone","Prostrate"],
 ["GroundWake","倒地后醒来",2,"Rise","Wake Up Ground"],
 ["RegainFeet","起身站稳",2,"Rise","GetUpToIdle"],
 ["TurnAway","转向背景",2,"Enter","TurnToBG"],
 ["TurnBack","转回前景",2,"Exit","TurnFromBG"],
 ["ExitStand","离门站定",2,"Exit","Exit Door To Idle"],
 ["TakeLight","拾取闪光",2,"Inspect","Collect Normal 2"],
 ["TakeEnd","拾取起身",2,"Inspect","Collect Normal 3"],
 ["PrepareGift","接取前低头",2,"Collect","Collect Magical 1"],
 ["GiftRoll","接取后翻身",2,"Collect","Collect Magical 3"],
 ["GiftDrop","接取后落下",2,"DreamLift","Collect Magical Fall"],
 ["GiftLand","接取后着地",2,"HeavyLand","Collect Magical Land"],
 ["ChallengeEnd","挑战收刀",2,"FocusEnd","Challenge End"],
 ["CurlTurn","低姿转向",1,"Crawl",null],
 ["CurlBurst","低姿回复脉冲",1,"FocusPulse",null],
 ["TakeStand","拾取后站定",2,"FocusEnd","Collect StandToIdle"],
 ["TakeHeart","拾取面具碎片",2,"Inspect","Collect Heart Piece"],
 ["CrystalEnd","水晶蓄力收势",0,"CrystalLoad","SD Charge Ground End"],
 ["CrashLand","极重落地",0,"HeavyLand","Super Hard Land"],
 ["CrystalBreak","水晶冲刺消散",0,"AirBrake","SD Break"],
 ["LearnScream","领悟深渊尖啸",1,"Collect","Scream 2 Get"],
 ["LearnShadow","获得暗影披风",0,"Collect","Collect Shadow"],
 ["WakeBench","复生后醒来",2,"Rouse","Respawn Wake"],
 ["SleepBench","长椅熟睡",2,"Doze","Sitting Asleep"],
 ["PickHeartEnd","碎片收势",2,"FocusEnd","Collect Heart Piece End"],
 ["RaiseHead","抬头复位",2,"LookEndUp","LookUpToIdle"],
 ["LowerHead","低头复位",2,"LookEndDown","LookDownToIdle"],
 ["WatchKing","回望王座",2,"LookUp","Look At King"],
 ["GiftRecover","接取后恢复",2,"Collect","Collect Magical 3b"],
 ["ReachCrystal","伸手接取水晶",2,"Inspect","Collect SD 1"],
 ["DrawCrystal","水晶蓄势",2,"Inspect","Collect SD 2"],
 ["AirCrystal","接取水晶腾空",2,"Collect","Collect SD 3"],
 ["CrystalSettle","接取水晶落定",2,"Collect","Collect SD 4"],
 ["LeaveCrystal","收回手臂",2,"Inspect","Collect SD 1 Back"],
 ["WingLand","获得二段跳落地",2,"HeavyLand","DJ Get Land"],
 ["LearnAcid","获得酸液抗性",2,"Inspect","Collect Acid"],
 ["CurlSpore","孢子 · 停留",1,"Curl","Slug Idle S"],
 ["CrawlSpore","孢子 · 爬行",1,"Crawl","Slug Walk S"],
 ["CurlTurnSpore","孢子 · 转向",1,"Crawl","Slug Turn S"],
 ["CurlBurstSpore","孢子 · 回复",1,"FocusPulse","Slug Burst S"],
 ["CurlShell","硬壳 · 停留",1,"Curl","Slug Idle B"],
 ["CrawlShell","硬壳 · 爬行",1,"Crawl","Slug Walk B"],
 ["CurlTurnShell","硬壳 · 转向",1,"Crawl","Slug Turn B"],
 ["CurlBurstShell","硬壳 · 回复",1,"FocusPulse","Slug Burst B"],
 ["CurlBoth","孢子硬壳 · 停留",1,"Curl","Slug Idle BS"],
 ["CrawlBoth","孢子硬壳 · 爬行",1,"Crawl","Slug Walk BS"],
 ["CurlTurnBoth","孢子硬壳 · 转向",1,"Crawl","Slug Turn BS"],
 ["CurlBurstBoth","孢子硬壳 · 回复",1,"FocusPulse","Slug Burst BS"] ]
for(const [key,title,group,fallback] of branches){
 add(key,title,gun[group],12,-1,[pose()])
 clips[clips.length-1].fallback=fallback
}
require('./parts').assign(clips)
for(const file of ['martial','arts','life','situations','gestures'])require('./'+file)(clips)
for(const c of clips){
 if(c.ticks.length!==c.poses.length || c.ticks.some(t=>!Number.isInteger(t)||t<1)||c.loop>=c.poses.length)
   throw Error('Invalid pose sequence '+c.key)
}
require('./carry')(clips)
module.exports={clips}
