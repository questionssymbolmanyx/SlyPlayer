using System;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GodhomeSage
{
    internal sealed partial class Player
    {
        internal BoxCollider2D TraceBox=>box;
        internal HealthManager TraceVictim=>victim;
    }

    internal sealed class EncounterOptions
    {
        internal readonly ConfigEntry<bool> enemies,states,los,damage,motion,blade,verify,terrain,radar;
        internal readonly ConfigEntry<int> count,period,horizon;
        internal readonly ConfigEntry<float> radius,range;
        internal readonly ConfigEntry<KeyCode> mode;
        internal bool damageReady;
        internal EncounterOptions(ConfigFile cfg)
        {
            const string section="Encounter";
            ConfigEntry<bool> Toggle(string key,string help)=>cfg.Bind(section,key,true,help);
            ConfigEntry<T> Bounded<T>(string key,T initial,T min,T max,string help) where T:IComparable
                =>cfg.Bind(section,key,initial,new ConfigDescription(help,new AcceptableValueRange<T>(min,max)));
            mode=cfg.Bind(section,"DetailKey",KeyCode.F4,"循环切换普通、详细、精简采样，仅本次启动有效。");
            enemies=Toggle("TrackEnemies","记录附近有生命值的敌人及其位置、血量和移动。");
            states=Toggle("ReadEnemyState","记录可读的敌人控制状态或动画名，供重复动作计时。");
            los=Toggle("CheckVisibility","检查双方中心连线是否被地形遮挡。");
            damage=Toggle("RecordDamage","观察实扣血量和来源，包含可识别的玩家攻击与角色受击。");
            motion=Toggle("PredictMotion","记录敌方短期位置、最近距离、进入指定距离和状态切换的时间估计。");
            blade=Toggle("PredictBlade","记录可确定阶段到开刀的物理时间估计。");
            verify=Toggle("CheckForecasts","对照预测与后续观测，记录误差。");
            terrain=Toggle("RecordTerrain","记录位置附近的地面、墙壁与天花板间距。");
            radar=Toggle("ShowRadar","F9 面板显示相对位置示意图。");
            count=Bounded("MaxEnemies",3,1,8,"普通模式最多跟踪几个敌人。优先斯莱的索敌目标。");
            period=Bounded("SampleMs",100,40,250,"普通模式敌人和地形采样间隔，单位为游戏毫秒。");
            horizon=Bounded("ForecastMs",200,60,500,"位置预测时长，单位为游戏毫秒。");
            radius=Bounded("SearchRadius",22f,4f,42f,"扫描半径，单位为游戏世界坐标。");
            range=Bounded("NearDistance",3.62f,1f,12f,"靠近时间使用的中心距阈值，仅作参考，不修改攻击范围。");
        }
    }

    internal sealed partial class CombatTrace
    {
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        static readonly string[] detailNames={"NORMAL","DETAIL","LITE"};
        EncounterOptions Opt=>plugin.Encounter;
        readonly EnemyWatch watch=new EnemyWatch();
        readonly EnemyTrack[] tracks=new EnemyTrack[16],ordered=new EnemyTrack[8];
        readonly RaycastHit2D[] terrainHit=new RaycastHit2D[1];
        readonly TraceFields fields=new TraceFields();
        Action<EnemySample> observe;
        int detail,scan,found;
        double simulation,nextScan,castAt,expected=-1,riseAt,riseWait;
        int riseId;
        bool monitorFault,empty,warning;
        string focusName="",focusState="",hpChange="",terrainText="";
        double hpAt;
        int lastMoveFrame=-1,lastMoveId;
        string previousSkill="",previousStage="";
        internal Player Owner=>p;
        internal bool CanDamage=>Live && p!=null && Opt.damage.Value;
        bool Detailed=>detail==1;
        bool Lite=>detail==2;
        int Interval=>Detailed?40:Lite?Math.Max(200,Opt.period.Value):Opt.period.Value;
        int Limit=>Detailed?Math.Max(6,Opt.count.Value):Lite?1:Opt.count.Value;
        bool Visibility=>Opt.los.Value && !Lite;
        static string Clean(string s,int n=72)
        {
            if(string.IsNullOrEmpty(s))return "";
            if(s.Length>n)s=s.Substring(0,n);
            s=s.Replace('|','/').Replace('=','~').Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            if(s.Length>0 && "=+-@".IndexOf(s[0])>=0)s="_"+s;
            return s;
        }
        static string Num(double value)=>value.ToString("0.###",Inv);
        void ClearEncounter()
        {
            scan=found=riseId=0;empty=false;nextScan=nextSide=0;side="";
            expected=-1;focusName=focusState=terrainText=hpChange="";
            lastMoveFrame=-1;
            watch.Reset();
            Array.Clear(ordered,0,ordered.Length);
            for(int i=0;i<tracks.Length;i++)tracks[i]?.Reset();
        }
        void Mode()
        {
            if(!Live)return;
            Emit("options",detailNames[detail],0,"settings",string.Format(Inv,
                "enemies={0}|limit={1}|interval={2}|radius={3}|range={4}|horizon={5}|states={6}|los={7}|terrain={8}|damage={9}|motion={10}|blade={11}|verify={12}",
                Opt.enemies.Value,Limit,Interval,Opt.radius.Value,Opt.range.Value,Opt.horizon.Value,
                Opt.states.Value && !Lite,Visibility,Opt.terrain.Value && !Lite,Opt.damage.Value && Opt.damageReady,
                Opt.motion.Value,Opt.blade.Value,Opt.verify.Value));
        }
        void Cycle()
        {
            detail=(detail+1)%3;
            ClearEncounter();Mode();nextHud=0;
            plugin.Message("SLY  /  "+detailNames[detail]);
        }
        internal void Damage(bool incoming,HealthManager enemy,string source,string kind,int before,int after)
        {
            if(!CanDamage || after<0 || before<=after)return;
            try
            {
                bool justEnded=lastMoveFrame==Time.frameCount && skill=="None";
                string action=enemy?Clean(enemy.name):"";
                string where="";
                if(enemy)
                {
                    var pos=enemy.transform.position;
                    where="|hx="+Num(pos.x)+"|hy="+Num(pos.y);
                }
                // Attach the actual Gale Wheel window only to positive blade damage.
                // Do not emit a row per contact, or conflate this with rage saw beats.
                if(!incoming && p!=null && p.cyclone.HitWindow>0 && (source=="Hit L" || source=="Hit R"))
                {
                    int window=p.cyclone.HitWindow;
                    where+="|cycloneWindow="+window+"|cycloneCycle="+(1+(window-1)/8)+
                        "|cycloneMs="+Num(p.cyclone.Age(Time.timeAsDouble)*1000);
                }
                if(!incoming && p?.active!=null && p.active.owner && source==p.active.owner.name &&
                   Balance.Plunging(p.motor.skill,p.motor.stage,p.active.blade))
                    where+=(p.motor.stage==Stage.Leap?"|diveHit=launch":p.motor.stage==Stage.Stab?"|diveHit=fall":"|diveHit=land")+
                           "|diveBeat="+(p.motor.stage==Stage.Stab && enemy?p.active.FallHits(enemy.GetInstanceID())+1:1)+
                           (p.motor.Fourth?"|fourth=1":"|fourth=0");
                Emit(incoming?"damage_in":"damage_out",action,justEnded?lastMoveId:current,Clean(kind),
                    "uid="+(enemy?enemy.GetInstanceID().ToString(Inv):"")+"|source="+Clean(source)+
                    "|before="+before+"|after="+after+"|loss="+(before-after)+where+
                      (!incoming && p?.active!=null && p.active.owner && p.active.Beat>0 && source==p.active.owner.name?
                        p.motor.stage==Stage.Rise?"|thirdBeat="+p.active.Beat:"|round="+p.motor.Round+"|beat="+p.active.Beat:"")+
                    (justEnded?"|priorSkill="+previousSkill+"|priorStage="+previousStage:""));
                hpChange=(incoming?"Taken ":"Dealt ")+(before-after)+" HP";hpAt=simulation;
            }
            catch(Exception){ /* A despawned source cannot interrupt a damage callback. */ }
        }
        void RememberMove()
        {
            previousSkill=skill;previousStage=stage;lastMoveId=current;lastMoveFrame=Time.frameCount;
            expected=-1;
        }
        void PredictRise()
        {
            if(!Opt.blade.Value || riseId!=0)return;
            var m=p.motor;
            int id=m.queued==2?queued2:queued1;
            if(id<=0)return;
            var wait=BladeTiming.QueuedRise(m,Time.fixedDeltaTime);
            if(!wait.HasValue)return;
            riseId=id;riseAt=simulation;riseWait=wait.Value;
            Emit("blade_forecast","Third",id,"queued_rise","expected="+Num(riseWait));
        }
        void VerifyRise()
        {
            if(riseId==0 || skill!="Third" || current!=riseId)return;
            double elapsed=simulation-riseAt;
            if(Opt.verify.Value)Emit("blade_check","Third",current,"queued_rise",
                "expected="+Num(riseWait)+"|actual="+Num(elapsed)+"|error="+Num(elapsed-riseWait));
            riseId=0;
        }
        void PredictOpening()
        {
            PredictRise();
            if(!Live || !Opt.blade.Value || expected>=0 || blade!="Off")return;
            double? wait=BladeTiming.Wait(p.motor,Time.fixedDeltaTime);
            if(!wait.HasValue)return;
            castAt=simulation;expected=wait.Value;
            Emit("blade_forecast",skill,current,stage,"expected="+Num(expected));
        }
        void VerifyOpening()
        {
            VerifyRise();
            if(expected<0)return;
            double actual=simulation-castAt;
            if(Opt.verify.Value)Emit("blade_check",skill,current,stage,
                "expected="+Num(expected)+"|actual="+Num(actual)+"|error="+Num(actual-expected));
            expected=-1;
        }
        double? WaitBlade=>expected>=0?(double?)Math.Max(0,expected-(simulation-castAt)):null;
        void EncounterStep()
        {
            if(monitorFault || simulation+.001<nextScan)return;
            try
            {
                nextScan=simulation+Interval;
                if(Opt.terrain.Value && !Lite)TerrainSnapshot();
                if(!Opt.enemies.Value)return;
                int prior=found;
                scan++;found=0;
                if(observe==null)observe=Observe;
                watch.Scan(p,Opt.radius.Value,Limit,Opt.states.Value && !Lite,Visibility,observe);
                if(found==0)
                {
                    focusName=focusState="";
                    if(!empty || prior>0)Emit("scan_empty","",current);
                }
                empty=found==0;
                for(int i=found;i<prior;i++)ordered[i]=null;
                for(int i=0;i<tracks.Length;i++)
                    if(tracks[i]!=null && tracks[i].seen>0 && tracks[i].seen!=scan)tracks[i].Reset();
            }
            catch(Exception ex)
            {
                monitorFault=true;
                if(!warning){warning=true;plugin.TraceWarning("encounter scan: "+ex.GetType().Name);}
                Emit("scan_error","",current,ex.GetType().Name);
            }
        }
        EnemyTrack Track(int uid)
        {
            int free=-1;
            for(int i=0;i<tracks.Length;i++)
            {
                var track=tracks[i];
                if(track==null || track.seen==0){if(free<0)free=i;continue;}
                if(track.sample.uid==uid)return track;
            }
            // Old and new scans can each contain up to eight different owners.
            if(free<0)return null;
            return tracks[free]??(tracks[free]=new EnemyTrack());
        }
        void Observe(EnemySample e)
        {
            if(found>=ordered.Length)return;
            var track=Track(e.uid);
            if(track==null)return;
            track.Observe(e,scan,simulation,Opt.horizon.Value,Opt.range.Value,Opt.motion.Value,Opt.verify.Value);
            var prediction=track.forecast;
            string name=Clean(e.name),state=Clean(e.state),reason=e.targeted?"target":found==0?"nearest":"nearby";
            if(found==0){focusName=Clean(name,26);focusState=Clean(state,26);}
            ordered[found++]=track;
            fields.Reset("uid=").Add(e.uid).Add("|hp=").Add(e.hp).Add("|state=").Add(state)
                .Add("|ex=").Number(e.x).Add("|ey=").Number(e.y)
                .Add("|dx=").Number(e.dx).Add("|dy=").Number(e.dy)
                .Add("|dist=").Number(MotionEstimate.Distance(e.dx,e.dy))
                .Add("|gap=").Number(e.gap).Add("|extent=").Number(e.extent)
                .Add("|los=").Add(Visibility?(e.visible?"1":"0"):"")
                .Add("|stateAge=").Maybe(track.observedAge).Add("|stateEta=").Maybe(track.stateEta)
                .Add("|blade=").Maybe(WaitBlade).Add("|scan=").Add(scan);
            if(prediction.valid)
            {
                fields.Add("|range=").Number(Opt.range.Value).Add("|horizon=").Add(Opt.horizon.Value)
                    .Add("|vx=").Number(prediction.vx).Add("|vy=").Number(prediction.vy)
                    .Add("|px=").Number(prediction.px).Add("|py=").Number(prediction.py)
                    .Add("|closest=").Number(prediction.closest).Add("|miss=").Number(prediction.miss)
                    .Add("|eta=").Maybe(prediction.eta);
            }
            Emit("enemy",name,current,reason,fields.ToString());
            if(track.error.HasValue)
                Emit("forecast_check",name,current,"position",fields.Reset("uid=").Add(e.uid)
                    .Add("|horizon=").Add(Opt.horizon.Value).Add("|elapsed=").Add(Opt.horizon.Value)
                    .Add("|error=").Number(track.error.Value).ToString());
            if(track.stateExpected.HasValue)
                Emit("state_check",name,current,"duration",fields.Reset("uid=").Add(e.uid)
                    .Add("|state=").Add(Clean(track.finishedState)).Add("|expected=").Maybe(track.stateExpected)
                    .Add("|actual=").Maybe(track.stateActual).Add("|error=").Maybe(track.stateActual-track.stateExpected).ToString());
        }
        void TerrainSnapshot()
        {
            if(!p.TraceBox || !p.rb)return;
            var world=p.rb.gameObject.scene.GetPhysicsScene2D();
            if(!world.IsValid())return;
            var bounds=p.TraceBox.bounds;
            Vector2 centre=bounds.center;
            var filter=new ContactFilter2D{useTriggers=false};
            filter.SetLayerMask(1<<8);
            double? Ray(Vector2 dir,float half)
            {
                int n=world.Raycast(centre,dir,12f+half,filter,terrainHit);
                return n>0?(double?)Math.Max(0,terrainHit[0].distance-half):null;
            }
            double? l=Ray(Vector2.left,bounds.extents.x),r=Ray(Vector2.right,bounds.extents.x),
                up=Ray(Vector2.up,bounds.extents.y),down=Ray(Vector2.down,bounds.extents.y);
            terrainText=fields.Reset("L ").Maybe(l,"-").Add("   R ").Maybe(r,"-").Add("   Floor ").Maybe(down,"-").ToString();
            Emit("terrain","",current,"ray",fields.Reset("left=").Maybe(l).Add("|right=").Maybe(r)
                .Add("|up=").Maybe(up).Add("|down=").Maybe(down).Add("|cx=").Number(centre.x)
                .Add("|cy=").Number(centre.y).Add("|halfW=").Number(bounds.extents.x)
                .Add("|halfH=").Number(bounds.extents.y).ToString());
        }
    }
}
