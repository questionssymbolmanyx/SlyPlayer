from pathlib import Path
import json, wave, struct, subprocess, os
HERE=Path(__file__).resolve().parent
def locate_source():
 if 'SLY_ASSETS' in os.environ: return Path(os.environ['SLY_ASSETS']).resolve()
 for d in (HERE,*HERE.parents):
  for candidate in (d/'GG_Sly',d/'outputs'/'GG_Sly'):
   if (candidate/'07_原图与数据'/'GG_Sly.json').is_file(): return candidate
 return HERE/'GG_Sly'
SOURCE=locate_source()
game=Path(os.environ.get('SILKSONG_GAME',r'D:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong'))
man=game/'Hollow Knight Silksong_Data'/'Managed'
bep=game/'BepInEx';kis=bep/'plugins'/'KnightInSilkSong'
out=HERE/'build';out.mkdir(exist_ok=True)
def pack():
 if not (SOURCE/'07_原图与数据'/'GG_Sly.json').is_file():
  raise FileNotFoundError('Set SLY_ASSETS to your GG_Sly source folder')
 if not (kis/'KIS.dll').is_file() or not (man/'Assembly-CSharp.dll').is_file():
  raise FileNotFoundError('Set SILKSONG_GAME to the game folder with KIS 0.6.7 installed')
 m=json.loads((SOURCE/'07_原图与数据'/'GG_Sly.json').read_text('utf8'))
 ids={0,1,2,3,4,5,6,7,8,9,10,11,12,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,32,33,34,35,36,37,42,43,45,46,47,48,51,52}
 clips=[c for c in m['clips'] if c['clip_id'] in ids]
 base={s['sprite_id']:s for s in m['sprites']}
 extras={(s['collection_id'],s['sprite_id']):159+n for n,s in enumerate(m['extra_sprites'])}
 base.update({159+n:s for n,s in enumerate(m['extra_sprites'])})
 for n,c in enumerate(m['extra_clips']):
  assert c['name']==['NA Charge','NA Charged Effect','Sharp Flash','Slam'][n]
  c['clip_id']=53+n
  for f in c['frames']:
   f['sprite_id']=extras[c['collection_id'],f['sprite_id']]
   f['transparent']=base[f['sprite_id']]['transparent']
  clips.append(c)
 sprites=sorted({f['sprite_id'] for c in clips for f in c['frames'] if not f['transparent']})
 voices=['Sly_attack_01','Sly_attack_02','Sly_attack_03','Sly_attack_04','Sly_attack_long_01',*[f'Sly_rage_{i:02}' for i in range(1,15) if i!=9],'sly_stun_01','Sly_bow','sly_death_01','Sly_New_Roar']
 sounds=['ruin_sentry_sword_3','ruin_sentry_sword_2','hero_nail_art_cyclone_slash_short','hornet_ground_land','brkn_wand_horizontal_dash_dash','hornet_wall_land','blocker_open','false_knight_swing','brkn_wand_down_stab_dash','false_knight_land_1st_time','hero_nail_art_charge_initiate','hero_nail_art_charge_complete','hero_nail_art_great_slash','hero_nail_art_cyclone_slash_long','hornet_small_jump','ruin_sentry_sword_1']
 audio=[('01_斯莱',i) for i in voices]+[('02_共用音效',i) for i in sounds]
 with (out/'Sly.pack').open('wb') as w:
  def ints(*v):w.write(struct.pack('<'+'i'*len(v),*v))
  def blob(v):ints(len(v));w.write(v)
  ints(0x534C5931,len(sprites))
  for i in sprites:
   sp=base[i];ints(i,*sp['pivot_px']);blob((SOURCE/sp['path']).read_bytes())
  ints(len(clips))
  for c in clips:
   ints(c['clip_id']);w.write(struct.pack('<f',c['fps']))
   loop=0 if c['wrap']=='Loop' else (c['loop_start'] if c['wrap']=='LoopSection' else -1)
   ints(loop,len(c['frames']),*(f['sprite_id'] if not f['transparent'] else -1 for f in c['frames']))
  ints(len(audio))
  for folder,v in audio:
   with wave.open(str(SOURCE/'05_声音'/folder/(v+'.wav')),'rb') as src:
    assert src.getsampwidth()==2
    ints(src.getnchannels(),src.getframerate());blob(src.readframes(src.getnframes()))
 print('Source:',len(sprites),'sprites,',len(clips),'clips,',len(audio),'clips of audio')
files=['QuickMap.cs','ArtDouble.cs','BodyAnchor.cs','NativeShapes.cs','RecoveryInput.cs','Balance.cs','DiveContact.cs','LateralBlade.cs','SideCuts.cs','VerticalCut.cs','VerticalArt.cs','GuardChase.cs','GuardReward.cs','ParryContact.cs','GuardArt.cs','Parry.cs','CycloneStages.cs','QuickRecovery.cs','FourthAim.cs','ThirdContact.cs','FeelOptions.cs','FeelTrace.cs','FlightOptions.cs','SageDust.cs','EarlySpacing.cs','ThirdSpacing.cs','DropInput.cs','FlightContact.cs','DirectionalArts.cs','SideWalls.cs','RageResume.cs','SurfaceWater.cs','Challenge.cs','AirControl.cs','SpinLink.cs','PlungeGuard.cs','Clash.cs','ArtInteract.cs','Knockback.cs','Visibility.cs','ArtFrame.cs','Saw.cs','Footsteps.cs','ChargeInput.cs','Encounter.cs','EnemyWatch.cs','DamageWatch.cs','Forecast.cs','EncounterHud.cs','CombatTrace.cs','TraceStore.cs','Sprites.cs','Combat.cs','SlyPlayer.cs','SageMotor.cs','RageTracker.cs','PhaseFlight.cs','RageSafety.cs','RageHazards.cs','Tuning.cs','HitShape.cs','MotionIds.cs','MotionBank.cs','MotionPlayer.cs']
def pack_moves():
 src=HERE/'moves'
 data=json.loads((src/'moves.json').read_text('utf8'))
 pages,tiles,tracks=(data[k] for k in ('pages','tiles','clips'))
 assert data['version']==2 and data['ppu']==64 and len(pages)<=32 and len(tiles)<8192
 with (out/'Sly.moves').open('wb') as w:
  def ints(*v):w.write(struct.pack('<'+'i'*len(v),*v))
  ints(0x534D5632,data['ppu'],len(pages))
  for pg in pages:
   blob=(src/pg['file']).read_bytes()
   assert struct.unpack('>II',blob[16:24])==(pg['w'],pg['h'])
   ints(pg['w'],pg['h'],len(blob))
   w.write(blob)
  ints(len(tiles))
  for t in tiles:
   pg=pages[t['page']]
   assert 0<=t['x']<t['x']+t['w']<=pg['w'] and 0<=t['y']<t['y']+t['h']<=pg['h']
   ints(*(t[k] for k in ('page','x','y','w','h','px','py')))
  ints(len(tracks))
  for c in tracks:
   name=c['key'].encode('ascii')
   assert 0<len(name)<128 and 0<c['fps']<=240 and -1<=c['loop']<len(c['frames'])
   w.write(bytes([len(name)])+name)
   w.write(struct.pack('<fii',c['fps'],c['loop'],len(c['frames'])))
   for f in c['frames']:
    assert 0<=f['body']<len(tiles) and -1<=f['steel']<len(tiles) and 0<f['ticks']<=240
    assert -1<=f['tool']<len(tiles) and not (f['steel']>=0 and f['tool']>=0)
    w.write(struct.pack('<iiifffi',f['body'],f['steel'],f['tool'],f['angle'],f['hx'],f['hy'],f['ticks']))
 print('Ink:',len(tracks),'motions,',sum(len(t['frames']) for t in tracks),'poses,',len(tiles),'tiles on',len(pages),'pages')
def compile(files,output,extra=(),options=()):
 sdk=subprocess.check_output(['dotnet','--list-sdks'],text=True).strip().splitlines()[-1]
 sdkver,sdkdir=sdk.split(' [')
 csc=Path(sdkdir[:-1])/sdkver/'Roslyn/bincore/csc.dll'
 modules=['mscorlib','System','System.Core','netstandard','System.Runtime','Assembly-CSharp','Assembly-CSharp-firstpass','PlayMaker','TeamCherry.TK2D','TeamCherry.Splines','TeamCherry.SharedUtils','UnityEngine','UnityEngine.CoreModule','UnityEngine.ImageConversionModule','UnityEngine.AudioModule','UnityEngine.Physics2DModule','UnityEngine.InputLegacyModule','UnityEngine.IMGUIModule','UnityEngine.TextRenderingModule','UnityEngine.AnimationModule','UnityEngine.UIModule','UnityEngine.UI','UnityEngine.ParticleSystemModule','UnityEngine.PhysicsModule','UnityEngine.AssetBundleModule']
 refs=[man/(n+'.dll') for n in modules]+[kis/'Knight.dll',kis/'KIS.dll',bep/'core/BepInEx.dll',bep/'core/0Harmony.dll',*extra]
 cmd=['dotnet',str(csc),'-nologo','-langversion:latest','-deterministic+','-target:library','-optimize+','-nostdlib+','-out:'+str(output)]+['-r:'+str(p) for p in refs if p.is_file()]+[str(o) for o in options]+[str(ff) for ff in files]
 subprocess.run(cmd,check=True,cwd=HERE)
 print(output,output.stat().st_size)
if __name__=='__main__':
 pack()
 pack_moves()
 compile([HERE/k for k in files],out/'SlyPlayer.dll',options=['-resource:'+str(HERE/'Guard.png')+',Sly.guard','-resource:'+str(out/'Sly.pack')+',Sly.pack','-resource:'+str(out/'Sly.moves')+',Sly.moves','-resource:'+str(SOURCE/'04_共用特效'/'粒子与波纹'/'hot_spring_smoke.png')+',Sly.smoke'])
