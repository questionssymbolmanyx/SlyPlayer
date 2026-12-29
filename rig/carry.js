// The coordinate system is 64 px/unit. Height is the change in the
// Knight's resting baseline relative to Idle, never an actor translation.
const off=[7,3,1,0,0]
function seatRise(key,i){
 switch(key){
  case 'SitDown':return [3,19,16][i]
  case 'SitLean':return [1,17,14][i]
  case 'StandUp':return off[i]
  case 'Rouse':return i<9?16:off[i-9]
  case 'Sit':case 'BenchMap':case 'BenchOpen':case 'BenchAway':case 'MapUpdate':
  case 'Doze':case 'WakeBench':case 'SleepBench':case 'WakeSeated':return 16
  default:return 0
 }
}
function adjust(c,p,i){
 const lift=seatRise(c.key,i)
 const bench=lift>0 || c.key==='StandUp' || c.key==='Rouse'
 // Whole Godhome attack frames, sweeping steel, shadows and spell effects
 // keep their own perspective. Only clean carry art uses these two grips.
 if(c.split || p.artFX || p.trail || p.shadow || p.speed || p.void ||
    (p.scene && !p.scene.halo) || !p.nail || (p.native!=null&&!p.parked))return p
 let [x,y,a,len=264,width=76,grip=31]=p.nail
 const change=len+grip<269 || len+grip>291 || width<67 || width>75
 if(!change && !bench && !p.scene?.halo)return p
 if(change){
  // Both profiles come from the same native #51. Preserve the hand and
  // shorten only the visible pommel on poses viewed from behind.
  ;[len,width,grip]=p.stride?[254,68,27]:[252,69,27]
  if(p.back && a>10 && a<18)a=9.6+(a-12)*.24
  if(p.stride && a>0 && a<16 && y>=17)a=Math.min(a,Math.asin((60-y)/282)*180/Math.PI)
 }
 return {...p,nail:[x,y,a,len,width,grip],lift,carryFix:true}
}
module.exports=function(clips){
 for(const c of clips)c.poses=c.poses.map((p,i)=>adjust(c,p,i))
}
