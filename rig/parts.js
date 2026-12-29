// Native parts of the supplied GG_Sly sheets. Coordinates are in the unscaled
// single-frame PNGs. Masks stop at the outline, excluding the previous body.
'use strict'
const {loadImage,Path2D,createCanvas}=require('@napi-rs/canvas')
const fs=require('fs'),path=require('path')
const rad=Math.PI/180,shade=require('./shade')
const images=new Map(),pivots=new Map()
const pen='#050307'
// Fast poses share the eye shapes and swept feelers of their movement family.
// Positions are the face centres in each PNG, with the original roll in degrees.
const faces=new Map([
 [7,65,75,-7,'M38 86 C30 75 34 57 44 55 Q51 54 54 58 L53 56 C50 50 47 39 54 25 L56 27 Q51 41 58 54 L65 53 C74 43 75 37 74 23 L78 23 C80 36 73 47 69 51 L70 55 C78 44 97 48 99 65 C100 77 94 85 85 85 Q69 101 48 90 Q41 90 38 86Z'],
 [18,46,47,-13,'M15 37 Q21 28 32 29 L34 29 Q21 16 34 11 Q39 9 42 16 Q27 13 40 27 L48 26 Q62 1 70 6 Q73 8 71 15 Q66 5 56 25 Q73 15 83 30 C93 51 79 56 69 57 Q58 68 36 67 Q14 62 12 48 Q12 40 15 37Z'],
 [25,45,55,-11,'M9 53 Q11 33 28 37 Q22 30 16 9 L19 10 Q28 31 36 35 L44 34 Q54 25 57 4 L61 5 Q58 26 51 33 L54 34 Q67 24 77 37 Q90 57 67 64 Q51 77 31 76 Q11 69 9 53Z'],
 [30,24,40,-13,'M0 37 Q2 25 18 21 Q26 6 43 0 L45 4 Q32 12 26 19 Q48 4 59 4 L59 7 Q50 9 37 16 Q51 20 53 34 Q55 50 35 55 Q21 66 6 52 Q-1 47 0 37Z'],
 [32,25,42,-14,'M0 37 Q4 27 17 23 Q21 14 36 0 L37 4 Q33 11 24 22 Q42 9 47 0 L51 1 Q47 12 33 19 Q51 16 54 34 Q56 53 36 57 Q26 67 10 56 Q-1 51 0 37Z'],
 [35,25,45,-13,'M0 39 Q4 28 16 26 Q20 9 29 0 L32 4 Q23 13 21 24 Q32 8 47 1 L47 7 Q39 10 29 22 Q51 20 54 36 Q55 54 36 59 Q24 70 10 58 Q-1 53 0 39Z'],
 [49,329,311,-1,'M290 306 Q296 287 316 292 Q308 279 314 263 L317 264 Q313 284 324 289 L329 289 Q341 275 335 261 L339 262 Q346 278 335 291 Q355 279 365 298 C374 314 359 322 348 324 Q329 335 305 326 Q289 324 290 306Z'],
 // Lock the brace to the very same eyes and feelers as slash_recover0005.
 [64,156,187,-4,'M118 187 Q118 171 132 171 L144 171 Q132 155 146 142 L149 145 Q138 155 147 170 L157 169 Q153 156 171 141 L173 144 Q160 155 161 169 Q181 159 191 175 Q199 193 181 201 L174 201 Q153 213 136 204 Q118 203 118 187Z'],
 [80,36,49,0,'M0 0H74V57L54 63Q37 73 15 60L0 57Z']
].map(([id,x,y,roll,cut])=>[id,{x,y,roll,cut:new Path2D(cut)}]))
const family={
 UpCut:[7,7,49,49,7,7,7,7],
 DownCut:[18,25,49,49,25,18,7,7],
 AirCut:[18,7,30,32,35,49,18,7],
 AirReturn:[18,25,35,30,32,49,7,7],
 WallCut:[7,25,7,30,32,35,7,7],
 WallSlide:[7],
 WallKick:[7,25,30,32,18,7],
 DoubleJump:[7,25,25,18,18,25,7,7],
 Pogo:[49,25,18,18],
 Sprint:[30,32,35,32,30,32,35,30],
 Superdash:[30,32,35,32],
 DashDown:[18,25,25,18,25],
 Skid:[35,25,7,7],
 AirBrake:[35,25,49,18,18,7],
 RunStop:[30,32,7,7,7,7],
 Walk:[7],LanternRun:[7],LanternIdle:[7],
 DreamCut:[7,7,30,49,49,7,7,7],
 SpinStart:[7,49,49],SpinEnd:[49,7,7],
 DreamReady:[7],LookEndUp:[0,0,7],LookEndDown:[0,7],
 CrystalLoad:[7],CrystalWall:[7],
 Breeze:[30,32,35,32,30],
 QuakePrep:[18,25,25,18,18],QuakeFall:[25,18,25],
 Fireball:[7,49,18,25,7,7],ShadeSoul:[7,49,18,25,7,7],
 Splash:[18,7,7,7,7],Swim:[7],
 DreamLift:[80],GateOut:[80],GateIn:[80]
}
function face(ctx,p){
 if(!p.face || p.shadow || p.back || (p.blink??1)<.96)return false
 const [x,y,roll,yaw]=p.head
 const h=faces.get(p.face),flip=yaw>0?-1:1
 ctx.save();ctx.translate(x,y)
 ctx.rotate((roll-flip*h.roll)*rad);ctx.scale(flip*(p.scaleX||1),p.scaleY||1)
 ctx.translate(-h.x,-h.y);masked(ctx,p.face,h.cut);ctx.restore()
 return true
}

const blade=[
 // id, grip x/y, axis, axial span, sweep direction, contour
 [59,51,279,-78,286,-1,'M0 0H406V236H106V257L14 245H0Z'],
 [49,302,315,177,302,-1,'M0 0H468V256H282L263 283L272 308Q268 322 278 324L286 368H0Z'],
 [52,337,321,-17,298,1,'M0 0H624V409H364L354 356L352 349L359 320L348 304L347 261L318 246L262 248L251 278L250 409H0Z'],
 [53,85,286,1,289,1,'M0 0H377V327H94L97 297L103 292L103 281L108 260L100 214L0 205Z']
].map(([id,x,y,angle,len,sign,d])=>({id,x,y,angle,len,sign,cut:new Path2D(d)}))
const nailCut=new Path2D('M0 0H265L276 33L271 40L275 54L281 53L285 92H0Z')
function masked(ctx,id,cut){
 ctx.save();ctx.clip(cut);ctx.drawImage(images.get(id),0,0);ctx.restore()
}
function handle(ctx,reach,shadow,short){
 const a=short?-13:reach-70
 const grip=new Path2D('M'+a+' -6.6 L'+(reach+4)+' -7 L'+(reach+4)+' 7 L'+a+' 6.6 Z')
 ctx.fillStyle=shadow?'#17101f':'#948f95';ctx.strokeStyle=pen;ctx.lineWidth=3.1
 ctx.fill(grip);ctx.stroke(grip)
 ctx.beginPath();ctx.ellipse(a,0,3.3,6.5,0,0,2*Math.PI)
 ctx.fillStyle=shadow?pen:'#575669';ctx.fill();ctx.stroke()
}
function weapon(ctx,p){
 if(!p.nail)return
 const [x,y,a,len=264,width=76,grip=31]=p.nail
 ctx.save();ctx.translate(x,y);ctx.rotate(a*rad)
 if(p.nailFade!=null)ctx.globalAlpha*=p.nailFade
 if(p.trail && !p.shadow){
  // The blade and its grey smear form a single drawing in the combat atlas.
  // The outline is deliberately not drawn through the interior of the smear.
  const b=blade[p.phaseBlade]
  const span=grip+len, m=b.sign*Math.sign(p.trail[4]-p.trail[3])
  const [nx,ny,rot]=p.head, projection=(nx-x)*Math.cos(a*rad)+(ny-y)*Math.sin(a*rad)
  const outer=Math.hypot(35*Math.cos((a-rot)*rad),20*Math.sin((a-rot)*rad))
  const clearance=Math.max(19,Math.min(49,projection+outer+15))
  const collar=[28,32,26,23][p.phaseBlade]
  const advance=Math.max(0,(clearance-span*collar/b.len)/(1-collar/b.len))
  const s=(span-advance)/b.len
  handle(ctx,advance+s*collar-1,false,true)
  ctx.translate(advance,0)
  ctx.rotate(-m*b.angle*rad);ctx.scale(s,s*m);ctx.translate(-b.x,-b.y)
  masked(ctx,b.id,b.cut)
 }else{
  handle(ctx,grip,p.shadow,!!p.stride)
  ctx.translate(grip,0)
  if(p.shadow){
   const z=new Path2D('M0 '+(-width/2)+' L'+len+' 0 L0 '+(width/2)+' Q-10 0 0 '+(-width/2)+' Z')
   ctx.fillStyle='#17131f';ctx.strokeStyle=pen;ctx.lineWidth=3.15;ctx.fill(z);ctx.stroke(z)
  }else{
   // Frame 51 has a complete nail from the bevel to the tip.
   ctx.scale(len/271,width/75);ctx.rotate(-171*rad);ctx.translate(-269,-47)
   masked(ctx,51,nailCut)
  }
 }
 ctx.restore()
}

// Neck anchors and traced visible hems. Parts that disappear under the head can
// be hidden by the live head layer, so the eyes and feelers can still turn.
const fabrics={
 // Both folds of the actual low stagger cape, with the trailing edge on the ground.
 fallen:[69,44,70,[
  'M38 76 L40 80 L46 82 L43 74Z',
  'M46 72 Q54 64 57 57 Q67 54 78 66 Q88 77 98 72 Q95 83 72 83 Q52 82 46 72Z']],
 idle:[7,68,95,[
  'M56 106 Q63 103 67 114 Q70 122 64 130 Q57 124 56 106Z',
  'M67 96 Q76 93 82 87 C102 88 115 105 109 125 Q107 130 105 124 C100 108 70 111 67 96Z']],
 idleLow:[6,69,82,[
  'M60 90 Q69 91 75 103 Q70 105 67 113 Q63 115 58 111 Q67 108 60 90Z',
  'M69 83 Q79 79 84 73 Q101 79 107 101 Q109 106 116 110 C100 116 73 97 69 83Z']],
 front:[80,34,67,[
  'M26 66 Q31 67 35 67 Q35 77 27 87 Q22 96 21 113 Q10 90 26 66Z',
  'M32 67 L47 66 Q64 85 56 112 Q33 91 32 67Z']],
 leap:[18,53,66,[
  'M43 73 Q49 73 58 81 Q49 86 60 97 L62 111 Q43 96 43 73Z',
  'M52 68 Q63 64 70 58 C86 67 95 87 92 106 Q88 95 74 87 Q52 75 52 68Z']],
 drop:[70,42,61,[
  'M42 61 Q33 61 21 67 Q6 75 1 88 Q9 82 21 82 Q37 79 42 61Z',
  'M38 99 Q34 79 42 67 Q52 61 64 55 Q74 71 57 85 Q46 91 38 99Z']],
 drift:[75,51,63,[
  'M48 64 C26 53 14 76 2 73 Q15 87 36 79 Q44 72 48 64Z',
  'M70 60 Q57 62 46 69 Q32 85 24 94 Q69 99 70 60Z']],
 run:[30,44,52,[
  'M50 33 Q59 29 71 32 Q65 34 51 36Z',
  'M30 57 Q48 53 51 40 C68 31 97 33 104 51 C75 45 57 72 30 57Z']],
 runLift:[35,42,55,[
  'M51 34 Q68 30 78 31 Q84 31 85 25 Q94 37 81 39 L52 41Z',
  'M34 60 Q51 56 54 40 C73 34 94 46 98 28 Q113 60 56 64 Q39 64 34 60Z']],
 ready:[115,49,76,[
  'M54 51 Q65 45 78 46 Q90 46 91 37 Q104 48 89 60 Q68 56 54 61Z',
  'M39 81 Q56 76 59 62 C77 56 92 70 111 59 Q94 97 39 81Z']],
 rush:[59,52,286,[
  'M69 291 Q95 275 107 287 Q80 289 69 291Z',
  'M40 290 Q57 283 64 268 C86 254 115 265 128 280 C85 268 72 305 40 290Z']],
 strike:[49,330,327,[
  'M303 328 Q314 332 318 338 Q309 337 303 328Z',
  'M329 330 Q349 324 360 319 Q370 321 373 315 Q375 334 354 336 Q337 336 329 330Z']],
 whirl:[52,311,291,[
  'M309 289 Q344 296 340 327 Q337 346 308 350 Q328 339 313 315Z',
  'M311 289 C327 321 277 321 278 343 C260 326 285 288 311 289Z']],
 brake:[53,53,260,[
  'M56 260 Q77 261 75 284 C73 297 51 304 40 293 Q51 292 49 280Z',
  'M56 260 C30 257 19 290 1 272 Q5 297 34 286 Q49 282 56 260Z']],
 turn:[46,55,41,[
  'M56 41 Q78 42 75 68 Q70 88 42 82 Q53 77 50 61Z',
  'M54 41 C32 36 28 78 1 78 Q27 92 49 59Z']],
 wall:[132,195,65,[
  'M166 55 Q183 66 192 62 Q186 77 166 55Z',
  'M193 63 Q180 79 166 75 Q162 75 158 81 Q181 91 197 83 Q217 79 220 59 Q206 66 193 63Z']],
 wallOut:[136,202,70,[
  'M212 79 Q215 87 225 90 L223 100 Q213 93 212 79Z',
  'M188 68 Q204 73 218 67 Q199 104 156 80 Q178 82 188 68Z']],
 fanRise:[25,57,68,[
  'M58 72 Q74 75 88 72 Q85 79 72 77Z',
  'M57 72 Q88 63 83 42 Q92 38 97 14 L97 32 L106 12 L113 22 L109 50 Q115 42 120 49 Q103 78 57 72Z']],
 fanTrail:[26,69,75,[
  'M66 80 L72 83 L65 83Z',
  'M70 75 Q84 72 92 79 Q112 74 106 51 L117 54 L126 49 L126 57 L130 59 L124 65 L137 62 L126 76 L136 77 Q107 99 70 75Z']],
 fanFall:[21,59,68,[
  'M57 81 L63 83 L58 84Z',
  'M59 68 L75 69 Q92 78 99 67 L122 65 L111 74 L127 80 L127 89 L122 91 L132 95 Q121 102 100 104 L106 114 Q74 109 59 68Z']],
 dive:[23,54,260,[
  'M37 260 C29 236 41 198 54 171 L64 171 L67 232 L57 260Z',
  'M49 259 C57 231 65 214 68 168 L77 163 Q93 233 70 261Z']]
}
const atlas=new Map(Object.entries(fabrics).map(([key,[id,x,y,paths]])=>[key,{id,x,y,contours:paths.map(d=>new Path2D(d))}]))
// Preserve the soft trailing edge in jump_attack0013. The original
// illustration already has blur in its centre and between its two folds.
function prepareDive(){
 const {contours,id}=atlas.get('dive')
 const c=createCanvas(120,266),ctx=c.getContext('2d')
 for(const contour of contours)masked(ctx,id,contour)
 const fade=ctx.createLinearGradient(0,167,0,230)
 fade.addColorStop(0,'#0000');fade.addColorStop(.16,'#0001');fade.addColorStop(.54,'#0008');fade.addColorStop(1,'#000f')
 ctx.globalCompositeOperation='destination-in';ctx.fillStyle=fade;ctx.fillRect(0,0,c.width,c.height)
 return c
}
let plunge,diveShadow
async function load(){
 await shade.load()
 const candidates=[process.env.SLY_ASSETS,path.resolve(__dirname,'../../../outputs/GG_Sly'),path.resolve(__dirname,'../../GG_Sly'),path.resolve(__dirname,'../GG_Sly')].filter(Boolean)
 const dir=candidates.find(d=>fs.existsSync(path.join(d,'07_原图与数据/GG_Sly.json')))
 if(!dir)throw Error('Set SLY_ASSETS to the GG_Sly folder')
 const m=JSON.parse(fs.readFileSync(path.join(dir,'07_原图与数据/GG_Sly.json'),'utf8'))
 const ids=m.sprites.filter(s=>!s.transparent).map(s=>s.sprite_id)
 await Promise.all([...ids].map(async id=>{const s=m.sprites.find(s=>s.sprite_id===id);pivots.set(id,s.pivot_px);images.set(id,await loadImage(path.join(dir,s.path)))}))
 plunge=prepareDive()
 diveShadow=createCanvas(plunge.width,plunge.height)
 const sc=diveShadow.getContext('2d')
 sc.drawImage(plunge,0,0);sc.globalCompositeOperation='source-in';sc.fillStyle='#17121f';sc.fillRect(0,0,120,266)
}


// Each cue selects an existing pose of the cape. The values after the name
// are a small rotation about the collar and optional foreshortening.
const sheet={
 UpCut:'idle ready:12 rush:18 whirl:-7 leap:-8 idleLow:6 idleLow idle',
 DownCut:'leap:-28 run:-15 fanRise:-17 dive:10:0.85 fanRise:-28 fanTrail:-32 leap:-27 idleLow:-18',
 Pogo:'whirl:6:0.78 leap:-5 idleLow leap',
 AirCut:'leap run:-7 rush:-2 rush:7 runLift:4 ready:6 idleLow:-16 leap:-22',
 AirReturn:'leap:-28 runLift:-31 ready:-8 rush:-7 run:0 leap:-10 idleLow leap:-22',
 WallSlide:'wall! wallOut! wall!:3 wallOut!:-3',
 WallCut:'wall! wallOut! wall!:12 run!:-13 runLift!:8 ready!:-3 wall!:3 wallOut!',
 WallKick:'wall:-7 brake:11 rush run:10 leap leap:-16',
 DoubleJump:'leap:-20 fanRise:6 fanTrail:11 fanFall:12 leap:4 idleLow:3 leap:-10 leap:-19',
 DashDown:'leap:-34 runLift:-57 dive:4 dive:-5 dive:0',
 DashLand:'dive:2:0.75 run:-27:0.84 run:-12:0.94 idleLow idle',
 HeavyLand:'run:-14:0.8 ready:-3:0.74 strike:0:0.82 idleLow:0:0.84 idleLow idle',
 ShadeDown:'run:-40 dive:12 dive:-4 dive:0 dive:5 dive:2 leap:-31',
 Fireball:'ready:4 run:2 rush:0 run:-4 idleLow:-3 idle',
 ShadeSoul:'ready:4 run:2 rush:0 run:-4 idleLow:-3 idle',
 Wail:'front:0:0.8 front:0:0.85 front:-3:0.85 front:-2:0.85 front:1:0.85 front:3:0.85 front:2:0.85',
 Abyss:'front:0:0.8 front:0:0.85 front:-3:0.85 front:-2:0.85 front:1:0.85 front:3:0.85 front:2:0.85',
 WailEnd:'front:-3:0.85 front:0:0.8 idleLow idle',
 ShadeDash:'runLift rush ready rush run runLift rush',
 ShadeDrill:'run:-40 dive:12 dive:-4 dive:0 dive:5 dive:2 leap:-31',
 Superdash:'rush runLift run ready',
 ShadeSharp:'rush runLift run ready',
 Skid:'brake:-18:0.84 turn:5:0.8 idleLow idle',
 AirBrake:'runLift run:-37 whirl:8 drop:12 drop:-9 leap:-18',
 WallBrake:'wall! wallOut! wall! wallOut!',
 CrystalWall:'wall! wallOut! wall! wallOut! wall!:4 wallOut!:-3 wall!',
 Sprint:'run runLift runLift:-4 run:-3 ready:1 run:7 runLift:2 runLift:-3',
 Walk:'idle idleLow:-5 idleLow idle:3 idle:-4 idleLow idleLow:2 idle:1',
 RunStop:'runLift ready:12 brake:3:0.82 idleLow idle:-4 idle',
 DreamCut:'ready runLift rush strike:0:1.05 idleLow:5 idleLow idle idle',
 Breeze:'ready:-12 runLift:-9 run:-11 run:-8 ready:-9',
 Enter:'idle idleLow turn:-8 turn turn:3 brake:2 brake:-3 turn:-1',
 Exit:'turn brake:4 front:0:0.88 idleLow idle',
 SpinStart:'idleLow ready whirl:3:0.83',
 SpinEnd:'brake:4:0.91 idleLow idle',
 QuakeFall:'dive:-5 dive:0 dive:5',
 QuakePrep:'leap leap:-13 run:-36 run:-56 dive',
 QuakeDark:'dive:-5 dive:0 dive:5',
 HazardSpike:'idleLow drop:12 drift:4 drop:8 drift drop:7 drift:-4 drop:-2'
}
function cue(p){
 if(p.coat)return p.coat
 if(!p.tips)return 'idle'
 const [nx,ny,roll,yaw]=p.head
 const dx=p.tips.b[0]-nx,dy=p.tips.b[1]-ny
 if(p.back)return 'turn'
 if(p.swim)return 'run:7:0.82'
 if(dy<-27)return 'runLift:-39'
 if(dy<1)return 'runLift:-22'
 if(p.hip[1]>45 || ny>22)return 'idleLow:0:0.72'
 if(Math.abs(yaw)<.43 && dx<48)return ny>9?'front:0:0.70':'front:0:0.88'
 if(dx>75)return 'run'
 if(dx>60)return 'ready:4'
 if(dx<15 && yaw<-.45)return 'drift:-9'
 if(dy<38)return 'idleLow:0:0.91'
 return p.tips.b[3] < -6?'idle':'idleLow'
}
function collar(p,name){
 const [nx,ny]=p.head
 const bx=p.hip[0]
 // The live collar stays behind the mask, with the hem moving freely.
 let x=nx+(bx-nx)*.24,y=ny+15*(p.scaleY||1)
 if(name==='dive'){x=nx+(bx-nx)*.51;y=ny-9}
 if(name==='run'||name==='rush'||name==='runLift'||name==='ready')x+=3
 if(p.stride&&['run','runLift','ready'].includes(name))x+=7.5
 if(name==='wall!'||name==='wallOut!')x-=5
 if(name==='strike')y+=1
 if(name==='front')y+=1
 return [x,y]
}
function garment(ctx,p,panel){
 if(!p.tips)return
 const [nx,ny,roll,yaw]=p.head
 const [name,angle='0',scale='1']=cue(p).split(':')
 const flip=name.endsWith('!')?-1:1
 const source=atlas.get(name.replace('!',''))
 if(!source)throw Error('Unknown garment '+name)
 const [x,y]=collar(p,name)
 let sy=Number(scale)
 if(p.feet && p.feet[1]>=58 && sy>0 && !['rush','dive','strike','wall','wall!','wallOut!'].includes(name)){
  const tail=({idle:33,idleLow:32,front:45,leap:42,whirl:60,turn:42,brake:38,drop:38,drift:33})[name]
  if(tail)sy=Math.min(sy,Math.max(.57,(60-y)/tail))
 }
 const contour=source.contours[panel]
 ctx.save();ctx.translate(x,y)
 ctx.rotate((Number(angle)+Math.max(-4,Math.min(4,(p.tips.b[2]-15)*.45+(p.drag||0)*.096)))*rad)
 ctx.scale(flip*Number(scale),sy);ctx.translate(-source.x,-source.y)
 ctx.strokeStyle=pen;ctx.lineWidth=2.15
 if(panel===0&&p.stride&&['run','runLift','ready'].includes(name)){
  const under=name==='run'?'M48 32 Q61 29 71 32 L78 39 L49 46Z':
   name==='runLift'?'M51 37 L83 32 L89 45 L53 51Z':'M55 54 L87 54 L97 72 L52 78Z'
  ctx.fillStyle=pen;ctx.fill(new Path2D(under))
 }
 if(name==='dive'){
  if(panel===1)ctx.drawImage(p.shadow?diveShadow:plunge,0,0)
 }else if(p.shadow){ctx.fillStyle='#17121f';ctx.fill(contour);ctx.stroke(contour)}
 else{
  if(name.startsWith('fan'))masked(ctx,source.id,contour)
  else{
   ctx.fillStyle=pen;ctx.fill(contour)
   masked(ctx,source.id,contour)
   ctx.lineWidth=name==='rush'?1.1:1.85;ctx.stroke(contour)
  }
 }
 ctx.restore()
}
function assign(clips){
 for(const c of clips){
  const keys=sheet[c.key]?.split(' ')
  c.poses=c.poses.map((p,i)=>{
   const next={...p}
   if(next.shadow)shade.prepare(next,c.key,i)
   const patterns=family[c.key]
   if(patterns)next.face=patterns[i%patterns.length]
   if(c.key==='Sprint'){
    // Hide the grip between the two folds and the shoulder as in run0000.
    next.stride=true
    const [x,y,r,l,w,h]=p.nail
    next.nail=[x,y+9,r-1.9,l,w,h]
   }
   if(keys)next.coat=keys[i%keys.length]
   if(next.trail && next.phaseBlade==null)next.phaseBlade=c.key==='DreamCut'?[0,0,2,3][i]:[0,0,1,1,3][i]
   return next
  })
 }
}
// Raw Godhome poses retain their exact pixels and measured pivot.
function native(g,p){
 const pic=images.get(p.native)
 if(!pic)throw Error('Missing GG_Sly frame '+p.native)
 const [x,y]=pivots.get(p.native)
 g.save();g.translate(p.dx||0,p.dy||0)
 if(p.mirror)g.scale(-1,1)
 g.drawImage(pic,-x,p.pin==='ground'?62-pic.height:-y)
 g.restore()
}
function reference(p){
 if(p.scene?.gesture){
  const {id,rest}=p.scene.gesture
  return {source:id,cape:rest?69:id,cx:0,cy:0,nx:0,ny:0}
 }
 if(p.native!=null)return {source:p.native,cape:p.native,cx:0,cy:0,nx:0,ny:0,full:true}

 if(!p.head||!p.hip)return {source:p.face||7,cape:7,cx:68,cy:95,nx:0,ny:15}
 const name=cue(p).split(':')[0]
 const cape=atlas.get(name.replace('!',''))
 const [nx,ny]=collar(p,name)
 return {cape:cape.id,source:p.trail&&blade[p.phaseBlade]?blade[p.phaseBlade].id:cape.id,cx:cape.x,cy:cape.y,nx,ny}
}
module.exports={load,native,face,weapon,garment,assign,reference}
