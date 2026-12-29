using System;
using System.Globalization;
using System.IO;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using H=Knight.HeroController;
using Slash=Knight.NailSlash;

namespace GodhomeSage
{
    // Observe native callbacks. Calling CanJump in a diagnostic can consume the ledge buffer.
    internal sealed partial class CombatTrace : IDisposable
    {
        internal const int Attack=0, Jump=1, Dash=2, Art=3, Evade=4, Phase=5;
        static readonly string[] names={"attack","jump","dash","art","evade","phase"};
        static readonly string[] blades=Enum.GetNames(typeof(Blade)),stages=Enum.GetNames(typeof(Stage)),skills=Enum.GetNames(typeof(Skill));
        static readonly string[] labels={"ground","busy","attacking","dashing","jumping","wall","recoil","dead",
            "casting","focusing","locked","no_input","dash_cd","air_dashed","double_used","charging",
            "transition","double_jump","back_dash","water","wall_locked","dash_block","super_dash","paused"};
        static class K
        {
            internal static readonly AccessTools.FieldRef<H,float> attack=F("attack_cooldown"),dash=F("dashCooldownTimer"),timer=F("attack_time");
            internal static readonly AccessTools.FieldRef<H,bool> aq=B("attackQueuing"),dq=B("dashQueuing"),jq=B("jumpQueuing"),dj=B("doubleJumpQueuing"),
                usedDash=B("airDashed"),usedDouble=B("doubleJumped");
            internal static readonly AccessTools.FieldRef<H,int> a=I("attackQueueSteps"),d=I("dashQueueSteps"),j=I("jumpQueueSteps"),
                djump=I("doubleJumpQueueSteps"),amax=I("ATTACK_QUEUE_STEPS"),jmax=I("JUMP_QUEUE_STEPS"),djmax=I("DOUBLE_JUMP_QUEUE_STEPS");
            static AccessTools.FieldRef<H,bool> B(string name)=>AccessTools.FieldRefAccess<H,bool>(name);
            static AccessTools.FieldRef<H,float> F(string name)=>AccessTools.FieldRefAccess<H,float>(name);
            static AccessTools.FieldRef<H,int> I(string name)=>AccessTools.FieldRefAccess<H,int>(name);
        }
        readonly Plugin plugin;
        readonly string folder;
        Player p;
        H h=>p.hero;
        TraceStore writer;
        internal bool enabled,display;
        bool active,failed,quiet,suspended;
        string scene="",held="",skill="None",stage="Idle",blade="Off",last="-",hud;
        string flags="",failure;
        int flagBits=-1,previous=-1,heldBits,frame=-1,lastFrame=-1,step,seq,marks,current,queued1,queued2,brake,frames,over33,over50;
        readonly int[] press=new int[6],fresh=new int[6],waiting=new int[6];
        readonly bool[] buffered=new bool[6];
        readonly double[] downAt=new double[64];
        string response="-";
        bool firstBlade;
        int lastDropped;
        int fps,axisDir;
        double nextHud;
        float span,peak;
        Vector2 axis;
        Sensors sensors;
        Slash native;
        GUIStyle box;
        bool Live=>active && !failed && !suspended;
        internal CombatTrace(Plugin plugin,string directory,bool enabled)
        {
            this.plugin=plugin;this.enabled=enabled;
            folder=directory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SilksongProfiles","SlyCombat");
        }
        internal void Attach(Player player){p=player;player.Trace=this;frame=-1;}
        static string Bits(int value,string[] keys)
        {
            if(value==0)return "";
            var b=new StringBuilder(64);
            for(int i=0;i<keys.Length;i++)if((value&(1<<i))!=0){if(b.Length>0)b.Append('|');b.Append(keys[i]);}
            return b.ToString();
        }
        int Flags()
        {
            var s=h.cState;
            return (s.onGround?1:0)|(p.Busy?2:0)|(s.attacking?4:0)|(s.dashing?8:0)|(s.jumping||s.wallJumping?16:0)|
                (s.wallSliding?32:0)|(s.recoiling||s.recoilFrozen?64:0)|(s.dead||s.hazardDeath?128:0)|
                (s.casting?256:0)|(s.focusing?512:0)|(h.controlReqlinquished?1024:0)|(!h.acceptingInput?2048:0)|
                (s.dashCooldown?4096:0)|(K.usedDash(h)?8192:0)|(K.usedDouble(h)?16384:0)|(s.nailCharging?32768:0)|
                (s.transitioning?65536:0)|(s.doubleJumping?131072:0)|(s.backDashing?262144:0)|(s.swimming||s.inAcid?524288:0)|
                (h.wallLocked?1048576:0)|(s.preventDash?2097152:0)|(s.superDashing?4194304:0)|(s.isPaused?8388608:0);
        }
        void Fault(Exception ex){failed=true;failure=ex.GetType().Name;}
        void Emit(string evt,string action="",int id=0,string reason="",string extra="")
        {
            if(!active || failed)return;
            try
            {
                var row=new TraceRow{ms=Time.realtimeSinceStartupAsDouble*1000,play_ms=Time.timeAsDouble*1000,
                    fixed_ms=Time.fixedTimeAsDouble*1000,frame=Time.frameCount,step=step,evt=evt,action=action,id=id,
                    reason=reason,skill=skill,stage=stage,blade=blade,held=held,axis_x=axis.x,axis_y=axis.y,
                    scale=Time.timeScale,dt_ms=1000*Time.unscaledDeltaTime,scene=scene,extra=extra};
                if(p!=null && h && h.cState!=null)
                {
                    var m=p.motor;
                    row.phase=p.PhaseII?2:1;
                    int now=Flags();
                    if(flagBits!=now){flagBits=now;flags=Bits(now,labels);}
                    row.flags=flags;row.face=h.cState.facingRight?1:-1;
                    row.stage_ms=p.Busy?m.clock*1000:0;row.queued=m.queued;
                    if(p.rb)
                    {
                        Vector2 pos=p.rb.position,vel=p.rb.linearVelocity;
                        row.x=pos.x;row.y=pos.y;row.vx=vel.x;row.vy=vel.y;
                    }
                    if(sensors.enemy){row.target_dx=sensors.dx;row.target_dy=sensors.dy;}
                    row.attack_cd=K.attack(h)*1000;row.dash_cd=K.dash(h)*1000;row.attack_age=K.timer(h)*1000;
                    string q="",steps="";
                    void Q(string key,int age,int limit)
                    {
                        q+=(q.Length==0?"":"|")+key;
                        steps+=(steps.Length==0?"":"|")+key+"="+age+"/"+limit;
                    }
                    if(K.aq(h))Q("attack",K.a(h),K.amax(h));
                    if(K.dq(h))Q("dash",K.d(h),h.DASH_QUEUE_STEPS);
                    if(K.jq(h))Q("jump",K.j(h),K.jmax(h));
                    if(K.dj(h))Q("double",K.djump(h),K.djmax(h));
                    row.kis_queue=q;row.queue_steps=steps;
                }
                if(!writer.Push(row) && writer.Error!=null){failed=true;failure=writer.Error;}
            }
            catch(Exception ex){Fault(ex);}
        }
        void Open(string room)
        {
            bool first=writer==null;
            if(first)writer=new TraceStore(folder);
            plugin.NewDisplayLog();
            scene=room;active=true;suspended=false;monitorFault=false;
            if(first)Emit("session","SlyPlayer",0,Plugin.Version,string.Format(CultureInfo.InvariantCulture,
                "fixed={0:0.###}|combo={1:0.###}|shortcut={2:0.###}|reach={3:0.##}|ink={4}|responsive={5}|rageMs={6}|flightSpeed={7}|releaseGraceMs={8}|sawBeats=3|sawSpeed={9}|groundRate={10}|wallMs={11}|sawInset={12}|sawRecoil={13}|airMatch=True|knockback=1.2|sawTransfer=True|pushTravel=False|clashLink=False|clashGuardMs={29:0}|firstMs={14:0.###}|thirdBeats=3|spinPlunge=False|recoveryI=True|guardLeadMs={30:0}|guardGraceMs={31:0}|guardSwingLeadMs={32:0}|guardSettleMs={35:0}|guardRepeatDelayMs={36:0}|guardRepeatWindowMs={37:0}|stanceMs={33:0}|plungeTrimMs={34:0}|cycloneLift={15}|cycloneSpeed={15}|cycloneAccel={16}|downArt=great|fourthStops=True|extraSides=True|flightResume=True|directionalI=True|secondLinkMs={17:0}|sawCooldownMs={18:0}|earlyDiveMs={19:0}|stationaryPushCap=0.0625|slopeGrip=True|roofDiagonal=True|thirdSpacing=True|dropInputLock=True|plungeQuery=True|earlySpacing=True|bodyGrip=True|roofInvert=True|dashJ=False|straightFlight=True|kickBlendMs={20}|awayMs={21}|exitLimit={22}|rejoinMs={23}|secondMs={24:0}|thirdMs={25:0}|feelTrace={26}|bankInput=True|sectorAssist=True|manualSaw=True|manualLiftMs={27:0}|manualSawSpeed={28:0.##}|format=1",
                Time.fixedDeltaTime*1000,plugin.Window.Value*1000,0f,plugin.Reach.Value,plugin.ExtraAnimations.Value,p.motor.Responsive,(int)Math.Round(1000f*(p.motor.Responsive?SageMotor.PhaseBrake:Tuning.RageDelay)),p.motor.Responsive?SageMotor.FlightSpeed:Tuning.RageSpeed,p.motor.Responsive?FeelOptions.Grace*1000:0,p.motor.Responsive?SageMotor.SawSpeed:Tuning.RageSpeedHit,Footsteps.Rate,Tuning.WallTime*1000,p.motor.Responsive?SageMotor.SawInset:0,p.motor.Responsive?plugin.SawOpeningRecoil.Value:1,p.motor.Span(Stage.Draw1)*1000,
                FeelOptions.CycSpeed,FeelOptions.CycForce,FeelOptions.Link*1000,FeelOptions.SawCooldown*1000,FeelOptions.Dive*1000,
                FlightOptions.KickBlendMs.Value,FlightOptions.ExitMs.Value,FlightOptions.ExitLimit.Value,FlightOptions.RejoinMs.Value,
                SageMotor.SecondWindup*1000,SageMotor.ThirdWindup*1000,FeelOptions.Trace,SageMotor.SawLiftDelay*1000,SageMotor.SawSpeed,Player.ClashProtection*1000,
                BladeGuardBuffer.Lead*1000,Player.GuardGrace*1000,BladeGuardBuffer.SwingLead*1000,
                Player.StanceDuration*1000,p.motor.Responsive?FeelOptions.PlungeTrim*1000:0,BladeGuardBuffer.Settle*1000,
                Player.RepeatDelay*1000,Player.RepeatDuration*1000));
            Emit("scene",scene,0,"attached");
            nextFeel=0;lastBeat=-1;priorBlock=priorAssist=feelFault=false;
            if(first)SettingsSnapshot();
            Mode();
            if(p.Busy)StartMove(skills[(int)p.motor.skill],0,"resume",default);
        }
        internal void Detach(string why)
        {
            Close(why);
            if(p!=null)p.Trace=null;
            p=null;
        }
        internal void Close(string why)
        {
            if(active)
            {
                // Ending observation does not mean that the game cancelled the move.
                // Leave unfinished windows and outstanding presses explicitly unresolved.
                Array.Clear(waiting,0,6);
                Array.Clear(buffered,0,6);
                FlushPerf();
                Emit("stop","",0,why,"dropped="+writer.Dropped);
            }
            skill="None";stage="Idle";native=null;current=0;sensors=default;blade="Off";
            clashFrom=Skill.None;plungeId=secondPlungeId=queued1=queued2=brake=riseId=0;response=last="-";fps=0;
            active=suspended=false;lastFrame=previous=-1;
            ClearEncounter();
            heldBits=axisDir=attackId=0;upFrame=-1;held="";axis=default;
            Array.Clear(press,0,6);Array.Clear(fresh,0,6);
        }
        public void Dispose()
        {
            try{Detach("quit");writer?.Dispose();}catch(Exception ex){Fault(ex);}
        }
        internal void Step(){if(Live){step++;simulation+=Time.fixedDeltaTime*1000.0;}}
        static bool Down(KeyCode k)=>k!=KeyCode.None && Input.GetKeyDown(k);
        static bool Held(KeyCode k)=>k!=KeyCode.None && Input.GetKey(k);
        internal void Poll()
        {
            if(p==null || frame==Time.frameCount)return;
            if(failed)
            {
                if(Application.isFocused && Down(plugin.PanelKey.Value))display=!display;
                frame=Time.frameCount;return;
            }
            frame=Time.frameCount;
            try
            {
                if(!Application.isFocused){if(active)Close("focus");return;}
                var g=GameManager.UnsafeInstance;
                var s=h.cState;
                if(Down(Opt.mode.Value))Cycle();
                if(Down(plugin.PanelKey.Value)){display=!display;nextHud=0;}
                if(Down(plugin.RecordKey.Value))
                {
                    enabled=!enabled;if(!enabled){Close("toggle");frame=Time.frameCount;}
                    plugin.Message(enabled?"SLY  /  REC ON":"SLY  /  REC OFF");
                }
                bool mark=Down(plugin.MarkKey.Value);
                if(!enabled){if(mark)plugin.Message("SLY  /  REC OFF");return;}
                if(!g || s==null || s.transitioning || g.IsInSceneTransition || g.IsLoadingSceneTransition || !g.HasFinishedEnteringScene)
                {if(active)Close("transition");return;}
                if(g.isPaused || s.isPaused || g.GameState!=GlobalEnums.GameState.PLAYING || g.playerData==null ||
                    g.playerData.isInventoryOpen || g.inputHandler==null || g.inputHandler.inputActions==null || InGameCutsceneInfo.IsInCutscene)
                {
                    if(active && !suspended){Emit("pause");FlushPerf();suspended=true;lastFrame=-1;ClearEncounter();}
                    if(mark && active)Mark();
                    return;
                }
                if(!active)
                {
                    if(!g.IsGameplayScene())return;
                    Open(SceneManager.GetActiveScene().name);
                }
                if(suspended){suspended=false;Emit("resume");Mode();}
                var a=g.inputHandler.inputActions;
                axis=a.MoveVector.Vector;
                bool keyI=Down(KeyCode.I);
                int dirI=Player.IDirection(keyI,axis.y);
                var t=plugin.EvadeKey.Value;var f=plugin.PhaseKey.Value;
                int bits=(a.Attack.IsPressed || p.JHeld?1:0)|(a.Jump.IsPressed?2:0)|(a.Dash.IsPressed?4:0)|
                    (Held(KeyCode.I) && (keyI || press[Art]!=0)?8:0)|(Held(t)?16:0)|(Held(f)?32:0);
                if(bits!=heldBits){heldBits=bits;held=Bits(bits,names);}
                Button(Attack,a.Attack.WasPressed || p.JDown,a.Attack.WasReleased && !p.JHeld);
                Button(Jump,a.Jump.WasPressed,a.Jump.WasReleased);
                Button(Dash,a.Dash.WasPressed,a.Dash.WasReleased);
                Button(Art,keyI,false);IPress(dirI);
                Button(Evade,Down(t),false);Button(Phase,Down(f),false);
                int dir=(axis.x>.35f?1:axis.x<-.35f?-1:0)+3*(axis.y>.4f?1:axis.y<-.4f?-1:0);
                if(axisDir!=dir){axisDir=dir;Emit("direction","move",current);}
                if(mark)Mark();
            }
            catch(Exception ex){Fault(ex);}
        }
        internal void Mark()
        {
            if(!active || failed)return;
            Emit("mark","",++marks,"manual");
            if(!failed)plugin.Message("SLY  /  MARK #"+marks);
        }
        void Button(int i,bool down,bool up)
        {
            if(down)
            {
                Lost(i,"replaced");
                press[i]=fresh[i]=waiting[i]=++seq;
                downAt[seq&63]=Time.realtimeSinceStartupAsDouble;
                if(i==Attack){attackId=seq;upFrame=-1;}
                Emit("press",names[i],seq);
            }
            if(press[i]!=0 && (up || (heldBits&(1<<i))==0))
            {
                if(i==Attack)upFrame=Time.frameCount;
                Emit("release",names[i],press[i]);
                press[i]=0;
            }
        }
        void Lost(int i,string why)
        {
            if(waiting[i]!=0)
            {
                Emit("lost",names[i],waiting[i],why);
                last=names[i]+"  "+why;
            }
            waiting[i]=0;buffered[i]=false;
        }
        internal int Route(int i,string why)
        {
            if(!Live || fresh[i]==0)return 0;
            int id=fresh[i];fresh[i]=0;
            Emit("route",names[i],id,why);
            InputWindow(i,id,why);
            last=names[i]+"  "+why;
            if(why!="native" && why!="cancel_to_native" && why!="special" && why!="phase")
                waiting[i]=0;
            return id;
        }
        internal void Forward(bool cancel)
        {
            if(!Live)return;
            for(int i=0;i<3;i++)Route(i,cancel?"cancel_to_native":"native");
        }
        internal void Accept(int i,string method)
        {
            if(!Live)return;
            int id=waiting[i];
            if(id==0 && i>=3)return;
            if(fresh[i]!=0 && i<=Dash)Route(i,"native");
            Emit("accept",names[i],id,method);
            waiting[i]=0;buffered[i]=false;
            last=names[i]+"  "+method;
            if(i==Jump || i==Dash || i==Evade)Response(id,names[i]);
        }
        internal void OnQueue(int before)
        {
            if(!Live)return;
            var m=p.motor;
            if(m.queued>before)
            {
                int id=Route(Attack,"queued");
                if(before==0)queued1=id;else queued2=id;
            }
            else if(m.skill==Skill.Rage && (m.stage==Stage.Fly || m.stage==Stage.Bounce))
            {
                if(brake==0)brake=Route(Attack,"early_brake");
                else Route(Attack,"full");
            }
            else Route(Attack,before>0?"full":"busy");
        }
        internal void ThirdBeat(int beat,Sensors f,Pose pose)
        {
            if(!Live)return;
            Emit("third_pulse","Third",current,beat>0?"open":"gap","thirdBeat="+beat);
            if(beat<=0 || !Opt.enemies.Value)return;
            var enemy=p.TraceVictim;
            Emit("third_space","Third",current,p.motor.ThirdMode,
                "beat="+beat+"|enemy="+(f.enemy && enemy?enemy.GetInstanceID():0)+
                "|gap="+(f.enemy?Num(f.Gap):"")+"|reach="+Num(f.Reach)+
                "|rimX="+(f.enemy?Num(f.rimX):"")+"|rimY="+(f.enemy?Num(f.rimY):"")+
                "|vx="+Num(pose.vx)+"|vy="+Num(pose.vy));
        }
        int plungeId;
        bool witnessedFreeze;
        internal void Link(string source)
        {
            witnessedFreeze=Time.timeScale<.01f;
            plungeId=Route(Art,"to_plunge");
            if(plungeId==0)plungeId=press[Art];
            if(Live)Emit("air_plunge",source,plungeId,"queued");
        }
        internal void HoldFourth()
        {
            if(witnessedFreeze || !Live || plungeId==0)return;
            witnessedFreeze=true;
            Emit("air_plunge","Third",plungeId,"preserved");
        }
        internal void LostDrop()
        {
            if(plungeId!=0 && Live)Emit("lost",names[Art],plungeId,"drop_cancel","air_plunge");
            plungeId=0;
        }
        internal void LostGuard(int id,bool fromTail)
        {
            if(id!=0 && Live)Emit("lost",names[Art],id,"guard_cancel",fromTail?"guard_settle":"guard_lead");
        }
        internal void BeginLink(Sensors f)
        {
            if(!Live)return;
            Emit("accept",names[Art],plungeId,"AirPlunge");
            StartMove("Plunge",plungeId,"air_plunge",f);
            plungeId=0;
        }
        internal void CycloneMotion(string why,float timer,Vector2 before,Vector2 after)
        {
            if(Live)Emit("cyclone_motion","Cyclone",attackId,why,"timerMs="+Num(timer*1000)+
                "|beforeX="+Num(before.x)+"|beforeY="+Num(before.y)+"|afterX="+Num(after.x)+"|afterY="+Num(after.y));
        }
        internal void SawBeat(int beat,int round,Sensors f)
        {
            if(!Live)return;
            bool known=Opt.enemies.Value && f.hasEdge && p.motor.Guided;
            Emit("rage_pulse","Rage",current,beat>0?"open":"gap","round="+round+"|beat="+beat+
                "|reach="+Num(f.Reach)+"|gap="+(Opt.enemies.Value && f.hasEdge?Num(f.Gap):"")+
                (known?"|reserve="+Num(p.motor.SawReserve)+"|rimX="+Num(f.rimX)+"|rimY="+Num(f.rimY)+
                    "|leadX="+Num(f.leadX)+"|leadY="+Num(f.leadY)+
                    "|secondAlive="+(f.sawSecond?1:0)+"|reacquired="+(f.sawReacquired?1:0):""));
        }
        int attackId,upFrame=-1;
        internal void Charge(string what,float elapsed,float need,float timer)
        {
            if(!Live)return;
            int id=waiting[Attack];
            if(id==0 && (what=="fired" || what=="grace") &&
                (press[Attack]==attackId || upFrame==Time.frameCount))id=attackId;
            if(id==0 && what!="fired")return;
            Emit("charge","attack",id,what,"heldMs="+Num(elapsed*1000)+"|needMs="+Num(need*1000)+"|timerMs="+Num(timer*1000));
            if(what=="fired" && waiting[Attack]!=0)Accept(Attack,"CanNailArt");
            else if(what=="cancel" || what=="short")
            {waiting[Attack]=0;buffered[Attack]=false;}
        }
        void Resolve()
        {
            for(int i=0;i<6;i++)
            {
                if(fresh[i]!=0)Route(i,!h.acceptingInput || h.controlReqlinquished?"blocked":
                    (p.Busy?"busy":"ignored"));
                if(waiting[i]==0 || (i==Attack && p.Choosing))continue;
                bool q=false,valid=false;
                if(i==Attack){q=K.aq(h);valid=q && K.a(h)<=K.amax(h);}
                if(i==Jump){q=K.jq(h) || K.dj(h);valid=(K.jq(h) && K.j(h)<=K.jmax(h)) || (K.dj(h) && K.djump(h)<=K.djmax(h));}
                if(i==Dash){q=K.dq(h);valid=q && K.d(h)<=h.DASH_QUEUE_STEPS;}
                if(valid && !buffered[i]){buffered[i]=true;Emit("queue",names[i],waiting[i],"native");}
                if(press[i]==0)Lost(i,"released");
                else if(!valid)Lost(i,q?"expired":buffered[i]?"cleared":"no_callback");
            }
        }

        internal void Begin(Skill kind,bool special,Sensors f)
        {
            if(!Live)return;
            int button=kind==Skill.Dodge?Evade:special?Art:Attack;
            int id=waiting[button];
            Accept(button,kind==Skill.Dodge?"Dodge":"StartSlash");
            string why=p.motor.Stationary?"stationary":button!=Attack?"special":kind==Skill.Rage?"phase2":
                kind==Skill.Second || kind==Skill.Third?"continue":"direct";
            StartMove(skills[(int)kind],id,why,f);
        }
        internal void BeginNative(Strike move,Slash slash)
        {
            if(!Live)return;
            int id=waiting[Attack];Accept(Attack,"StartSlash");
            StartMove(move.ToString(),id,"native",default);
            native=slash;
        }
        internal void NativeStep(Slash slash,PolygonCollider2D poly)
        {
            if(!Live || !ReferenceEquals(native,slash))return;
            try{BladeState(poly && poly.enabled?"Native":"Off");}
            catch(Exception ex){Fault(ex);}
        }
        internal void NativeEnd(Slash slash)
        {
            if(active && ReferenceEquals(native,slash))Finish("end","native_release");
        }
        void StartMove(string what,int id,string why,Sensors f)
        {
            if(skill!="None")Finish("cancel","replaced");
            wallId=wallDir=verticalId=0;wallReason=verticalSkip=null;
            sensors=f;skill=what;current=id;firstBlade=false;aimId=0;aimName="";lastGuard=null;lastAction=null;
            stage=p.Busy?stages[(int)p.motor.stage]:"Native";
            Emit("begin",skill,id,why);
            Emit("stage",stage,id,why,stage=="Native"?"":Surface(f));
            if(what=="Rage")LogRage(f,true);
        }
        string lastGuard,lastAction;
        internal void Guard(RageSafety safety)
        {
            if(!Live || !Opt.terrain.Value)return;
            if(lastGuard==safety.Kind && lastAction==safety.Action)return;
            lastGuard=safety.Kind;lastAction=safety.Action;
            if(lastGuard!=null)
                Emit("rage_guard","Rage",current,lastAction,"kind="+lastGuard+"|action="+lastAction+
                    "|clearance="+Num(safety.Clearance));
        }
        int aimId;
        string aimName="";
        void LogRage(Sensors f,bool entered)
        {
            var m=p.motor;
            if(Opt.enemies.Value)
            {
                var enemy=p.TraceVictim;
                int next=f.enemy && enemy?enemy.GetInstanceID():0;
                if(aimId!=next)
                {
                    string change=next==0?"lost":aimId==0?"lock":"switch";
                    if(next!=0)aimName=Clean(enemy.name);
                    Emit("rage_aim","Rage",current,change,"action="+change+"|enemy="+(next==0?aimId:next)+
                        "|name="+aimName+"|dist="+(next==0?"":Num(f.Distance)));
                    aimId=next;
                }
            }
            WallDiagnostic(f);
            if(m.Guided && m.stage==Stage.Fly && m.CourseChange!=null)
                Emit("rage_course","Rage",current,m.CourseChange,
                    "axisX="+Num(f.axisX)+"|axisY="+Num(f.axisY)+"|lineX="+Num(m.LineX)+
                    "|lineY="+Num(m.LineY)+"|count="+m.bounces+"|round="+m.Round+
                    "|gap="+(Opt.enemies.Value && f.hasEdge?Num(f.Gap):"")+"|reach="+Num(f.Reach)+
                    "|budget="+Num(m.ExitBudget));
            if(entered && m.Guided && m.VerticalSide!=0)
                Emit(m.stage==Stage.Bounce?"rage_surface":"rage_depart","Rage",current,m.VerticalSide<0?"floor":"ceiling",
                    "count="+m.bounces+"|held="+(f.held?1:0)+"|surfaceY="+Num(f.planeY)+(Opt.terrain.Value?WallDetail(f.verticalFace):""));
            if(entered && m.Guided && m.WallSide!=0)
                Emit("rage_wall","Rage",current,m.WallSide<0?"left":"right",
                    "plane="+Num(f.WallPlane(m.WallSide))+"|count="+m.bounces+"|held="+(f.held?1:0)+(Opt.terrain.Value?WallDetail(f.sideFace):""));
            if(entered && m.Guided && m.WallLaunch)
                Emit("rage_leave","Rage",current,"launch","count="+m.bounces+"|held="+(f.held?1:0)+
                    "|input="+(Math.Abs(f.axisY)>.18f?"angle":f.axisX*m.face>.25f?"out":"neutral"));
            if(entered && m.Guided && m.stage==Stage.Frenzy)
            {
                bool known=Opt.enemies.Value && f.hasEdge;
                Emit("rage_edge","Rage",current,"spin","gap="+(known?Num(f.Gap):"")+"|reach="+Num(f.Reach)+
                    "|margin="+(known?Num(f.Reach-f.Gap):"")+"|held="+(f.held?1:0)+"|round="+m.Round);
            }
            if(entered && m.stage==Stage.Brake)
            {
                string why=m.BrakeReason??"resume";
                Emit("rage_brake","Rage",current,why,"reason="+why+"|dist="+(f.enemy && Opt.enemies.Value?Num(f.Distance):"")+
                    "|extended="+(m.Extended?"1":"0")+"|windupMs="+Num(m.Span(Stage.Brake)*1000));
            }
        }
        string Surface(Sensors f)=> (f.grounded?"floor|":"air|")+(f.roof?"roof|":"")+(f.left?"left|":"")+
            (f.right?"right|":"")+(f.edge?"edge|":"")+(p.motor.Fourth?"fourth|":"")+(p.motor.AllowAirSpin?"spin_ready":"spin_spent");
        void Response(int id,string name)
        {
            if(id<=0 || seq-id>=64)return;
            double delta=(Time.realtimeSinceStartupAsDouble-downAt[id&63])*1000;
            response=name+"  "+delta.ToString("0",CultureInfo.InvariantCulture)+" ms";
        }
        void BladeState(string value)
        {
            if(blade==value)return;
            blade=value;
            Emit("blade",skill,current);
            if(value!="Off")VerifyOpening();
            if(!firstBlade && value!="Off")
            {
                firstBlade=true;
                Response(current,skill+" blade");
            }
        }
        internal void Motor(Sensors f,Blade b)
        {
            if(!Live)return;
            var m=p.motor;
            string next=skills[(int)m.skill],state=stages[(int)m.stage];
            sensors=f;
            bool entered=stage!=state;
            if(skill!=next)
            {
                int id=queued1;queued1=queued2;queued2=0;
                bool secondDrop=secondPlungeId!=0 && m.skill==Skill.Plunge;
                if(secondDrop){id=secondPlungeId;secondPlungeId=0;}
                StopMove("end","chain");
                if(secondDrop)Emit("accept","art",id,"SecondPlunge");
                StartMove(next,id,secondDrop?"plunge_second":id==0?"auto":"chain",f);
            }
            else if(stage!=state)
            {
                stage=state;
                if(m.stage==Stage.Brake && brake!=0)
                {
                    Emit("stage",stage,current,"manual",Surface(f)+"|brake_id="+brake);brake=0;
                }
                else Emit("stage",stage,current,"",Surface(f));
            }
            if(m.skill==Skill.Rage)LogRage(f,entered);
            if(entered && m.Fourth && (m.stage==Stage.FourthLand || m.stage==Stage.Impact))
                Emit("fourth_timing",next,current,m.stage==Stage.FourthLand?"settle":"open",
                    "uid="+(Opt.enemies.Value?p.active?.ThirdUid??0:0)+"|evadeMs="+Num(f.fourthEvasion*1000)+
                    "|waitMs="+Num(m.FourthDelay*1000));
            if(entered && m.Responsive && Opt.enemies.Value &&
               (m.stage==Stage.Cut1A || m.stage==Stage.Step2))
            {
                var enemy=p.TraceVictim;
                Emit("slash_space",next,current,m.EarlyMode,"enemy="+(f.enemy && enemy?enemy.GetInstanceID():0)+
                    "|gap="+Num(m.EarlyGap)+"|goal="+Num(m.EarlyGoal)+"|reach="+Num(m.EarlyReach));
            }
            BladeState(blades[(int)b]);
            ClashOpening(m.stage);
            PredictOpening();
        }
        internal void PhysicsSample()
        {
            if(!Live)return;
            Emit("sample","",current);
            EncounterStep();
        }
        void StopMove(string evt,string why)
        {
            if(skill!="None")
            {
                RememberMove();
                BladeState("Off");
                Emit(evt,skill,current,why);
            }
            skill="None";stage="Idle";native=null;current=0;sensors=default;
        }
        internal void Finish(string evt,string why)
        {
            if(!active)return;
            StopMove(evt,why);
            string loss=evt=="cancel"?"interrupted":why=="complete"?"branch_closed":why;
            if(secondPlungeId!=0)Emit("lost","art",secondPlungeId,loss,why);
            if(queued1!=0)Emit("lost","attack",queued1,loss,why);
            if(queued2!=0)Emit("lost","attack",queued2,loss,why);
            if(brake!=0)Emit("lost","attack",brake,loss,why);
            // ChainDrop closes the spin before starting the dive. Keep
            // the originating S+I id until BeginLink records that handoff.
            clashFrom=Skill.None;secondPlungeId=queued1=queued2=brake=riseId=0;
        }
        void FlushPerf()
        {
            if(frames>0 && span>0)
            {
                fps=(int)Math.Round(frames*1000.0/span);
                Emit("perf","",0,"",string.Format(CultureInfo.InvariantCulture,
                    "frames={0}|span={1:0.###}|max={2:0.###}|over33={3}|over50={4}",frames,span,peak,over33,over50));
            }
            frames=over33=over50=0;span=peak=0;
        }
        void Perf()
        {
            if(lastFrame==frame-1 && lastFrame>=0)
            {
                float dt=Time.unscaledDeltaTime*1000;
                frames++;span+=dt;peak=Math.Max(peak,dt);
                if(dt>=33)over33++;
                if(dt>=50){over50++;Emit("frame_spike","",current);}
                if(span>=1000)FlushPerf();
            }
            lastFrame=frame;
        }
        internal void Tick()
        {
            Poll();
            try
            {
                if(writer!=null && writer.Error!=null){failed=true;failure=writer.Error;}
                if(failed && !quiet){quiet=true;plugin.TraceWarning(failure);plugin.Message("SLY  /  REC ERROR");}
                if(!Live)return;
                Resolve();
                if(writer.Dropped!=lastDropped)
                {
                    lastDropped=writer.Dropped;
                    Emit("overflow","",0,"dropped","dropped="+lastDropped);
                }
                int now=Flags();
                if(previous!=now)
                {
                    if((now&192)!=0 && (previous&192)==0)
                        Emit("hurt","",current,h.cState.dead?"death":h.cState.hazardDeath?"hazard":"recoil",
                             "dead="+(h.cState.dead?1:0)+"|hazardDeath="+(h.cState.hazardDeath?1:0));
                    Emit("state",h.hero_state.ToString(),current);
                    previous=now;
                }
                Perf();
            }
            catch(Exception ex){Fault(ex);}
        }
        internal void Paint()
        {
            if(!display || p==null || !h || h.cState==null || !Application.isFocused)return;
            try
            {
                double now=Time.realtimeSinceStartupAsDouble;
                if(hud==null || now>=nextHud)
                {
                    nextHud=now+.08;
                    string rec=failed?"ERROR":!enabled?"OFF":!Live?"WAIT":"LIVE";
                    hud=string.Format(CultureInfo.InvariantCulture,
                        "SLY    {0}     {1} fps     #{2}     drop {3}\n{4}  /  {5}    {6:0} ms\nBlade {7}    Queue {8}    {9}\n{10}\nInput to {14}\n{11} Mark     {12} HUD     {13} Rec",
                        rec,fps,marks,writer?.Dropped??0,skill,stage,p.Busy?1000*p.motor.clock:0,blade,p.motor.queued,
                        p.PhaseII?"II":"I",enabled?last:"Recording disabled",plugin.MarkKey.Value,plugin.PanelKey.Value,plugin.RecordKey.Value,response);
                }
                if(box==null)box=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleLeft,fontStyle=FontStyle.Normal,
                    padding=new RectOffset(12,8,6,6),richText=false};
                int size=box.fontSize=Mathf.Clamp(Screen.height/68,12,22);
                DrawEncounter(size);
                float height=size*8.9f;
                GUI.Box(new Rect(16,Screen.height-height-20,Math.Min(Screen.width-32,size*22f),height),hud,box);
            }
            catch(Exception){display=false;}
        }
    }
}
