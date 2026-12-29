using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using GlobalEnums;
using UnityEngine;
using UnityEngine.SceneManagement;
using KIS;
using H=Knight.HeroController;
using Slash=Knight.NailSlash;

[assembly: AssemblyVersion(GodhomeSage.Plugin.Version+".0")]
namespace GodhomeSage
{
    [BepInPlugin(Id, "Sly Player", Version)]
    [BepInDependency(Kis, "0.6.7")]
    [BepInDependency("local.silksong.knightswapfix", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("local.silksong.galewheel", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(Circlet, BepInDependency.DependencyFlags.SoftDependency)]
    [DefaultExecutionOrder(19000)]
    public sealed partial class Plugin : BaseUnityPlugin
    {
        internal const string Version="1.0.0";
        public const string Id="local.silksong.slyplayer", Kis="io.github.shownyoung.knightinsilksong";
        const string Circlet="local.silksong.huskwingcirclet";
        static Plugin instance;
        KnightInSilksong mod;
        Harmony hooks;
        internal ConfigEntry<bool> ExtraAnimations,Responsive;
        internal ConfigEntry<float> Reach,Window,Volume,SoundVolume,SawOpeningRecoil;
        internal ConfigEntry<KeyCode> PhaseKey,EvadeKey;
        internal bool Rage;
        internal ConfigEntry<KeyCode> MarkKey,PanelKey,RecordKey;
        CombatTrace trace;
        internal EncounterOptions Encounter;
        internal void TraceWarning(string failure)=>Logger.LogWarning("Combat recording unavailable: "+failure);
        ConfigEntry<KeyCode> selection;
        internal Library art;
        internal Player player;
        bool selected, waiting, ready;
        float requested;
        int room;
        string notice="";
        float endNotice;
        GUIStyle style;
        ConfigEntry<float> Value(string name,float value,float min,float max,string text)
            =>Config.Bind("Sly",name,value,new ConfigDescription(text,new AcceptableValueRange<float>(min,max)));
        void Awake()
        {
            try
            {
                mod=(KnightInSilksong)Chainloader.PluginInfos[Kis].Instance;
                Responsive=Config.Bind("Handling","ResponsiveControls",true,"缩短起手和收招，允许移动和空中修正，二阶段按住攻击持续飞行，方向转向，自动控距及避险。关闭后使用神居战斗节奏。");
                SawOpeningRecoil=Config.Bind("Handling","SawOpeningRecoil",.25f,new ConfigDescription(
                    "第三刀和狂暴电锯前两段击退比例。默认 0.25 时，W＋I 电锯上限为 0.0625，保留的击退在命中同一目标的第三段释放。设为 1 可令三段都用全力。",new AcceptableValueRange<float>(0f,1f)));
                ExtraAnimations=Config.Bind("Sly","ExtraAnimations",true,"补绘动作。关闭后复用现有动作帧，战斗逻辑不变。");
                selection=Config.Bind("Sly","ToggleKey",KeyCode.F6,"斯莱切换键。请与小骑士切换键分开。");
                PhaseKey=Config.Bind("Sly","PhaseKey",KeyCode.F7,"切换常态与狂暴。");
                EvadeKey=Config.Bind("Sly","EvadeKey",KeyCode.T,"地面后撤步。");
                SoundVolume=Value("SoundVolume",.55f,0,1,"斯莱战斗音效音量。");
                Reach=Value("Reach",1.2f,1f,1.5f,"默认攻击范围倍率为 1.2，定幅攻击单独折算长度护符。");
                Window=Value("ComboWindow",.25f,.20f,1.4f,"收招开始后可续接下一斩的时间，单位为秒。");
                Volume=Value("VoiceVolume",.58f,0,1,"原版斯莱短语音的音量，设为 0 静音。");
                bool autoSave=Config.SaveOnConfigSet;
                Config.SaveOnConfigSet=false;
                try { FeelOptions.Bind(Config); FlightOptions.Bind(Config); }
                finally { Config.SaveOnConfigSet=autoSave; }
                if(autoSave)Config.Save();
                if(!mod)throw new InvalidOperationException("KIS unavailable");
                instance=this;
                hooks=new Harmony(Id);
                InstallPlungeGuard();
                RecoveryHooks.Install(hooks);
                InstallSurfaceWater();
                InstallChallenge();
                hooks.Patch(AccessTools.Method(typeof(H),"CanNailCharge"),prefix:Patch(nameof(AllowPlungeCharge)));
                hooks.Patch(AccessTools.Method(typeof(H),"DoAttack"),prefix:Patch(nameof(AllowPlungeAttack)),transpiler:Patch(nameof(DirectionReads)));
                InstallClashes();
                hooks.Patch(AccessTools.Method(typeof(H),"RecoilDown"),prefix:Patch(nameof(AllowCutRecoil)));
                InstallCycloneChoice();
                InstallCycloneBeats();
                InstallDirectionalArts();
                hooks.Patch(AccessTools.DeclaredMethod(typeof(HutongGames.PlayMaker.Actions.SendEventByName),"OnEnter"),prefix:Patch(nameof(MapRegister)));
                InstallParry();
                InstallArtInteraction();
                InstallArtPairs();
                hooks.Patch(AccessTools.Method(typeof(HealthManager),"Hit",new[]{typeof(HitInstance)}),prefix:Patch(nameof(BeforeHit)),postfix:Patch(nameof(AfterHit)),transpiler:Patch(nameof(DiveCooldownRead)));
                hooks.Patch(AccessTools.Method(typeof(HealthManager),"TakeDamage",new[]{typeof(HitInstance)}),prefix:Patch(nameof(BeforeImpact)),postfix:Patch(nameof(AfterImpact)));
                hooks.Patch(AccessTools.Method(typeof(Slash),"StartSlash"),prefix:Patch(nameof(Prepare)),postfix:Patch(nameof(Swing)));
                hooks.Patch(AccessTools.Method(typeof(Slash),"CancelAttack"),postfix:Patch(nameof(Release)));
                hooks.Patch(AccessTools.Method(typeof(Slash),"FixedUpdate"),prefix:Patch(nameof(NailStep)));
                hooks.Patch(AccessTools.Method(typeof(H),"Update"),prefix:Patch(nameof(KeepAttack)),transpiler:Patch(nameof(ChargeReads)));
                hooks.Patch(AccessTools.Method(typeof(H),"CanNailArt"),prefix:Patch(nameof(BeforeArt)),postfix:Patch(nameof(AfterArt)),transpiler:Patch(nameof(ReleaseReads)));
                hooks.Patch(AccessTools.Method(typeof(H),"Move"),prefix:Patch(nameof(WalkInput)));
                foreach(var side in new[]{"RecoilLeftLong","RecoilRightLong"})
                    hooks.Patch(AccessTools.Method(typeof(H),side),prefix:Patch(nameof(BeforePush)),postfix:Patch(nameof(AfterPush)));
                hooks.Patch(AccessTools.Method(typeof(H),"FixedUpdate"),prefix:Patch(nameof(BeforePhysics)),postfix:Patch(nameof(AfterPhysics)));
                hooks.Patch(AccessTools.Method(typeof(H),"Attack",new[]{typeof(AttackDirection)}),prefix:Patch(nameof(PilotDirection)));
                hooks.Patch(AccessTools.Method(typeof(H),"LookForQueueInput"),prefix:Patch(nameof(QueueInput)));
                hooks.Patch(AccessTools.Method(typeof(H),"CheckForTerrainThunk"),postfix:Patch(nameof(TerrainTiming)));
                hooks.Patch(AccessTools.Method(typeof(H),"JumpReleased"),prefix:Patch(nameof(AllowRelease)));
                hooks.Patch(AccessTools.Method(typeof(KnightInSilksong),"Update"),transpiler:Patch(nameof(AddSelection)));
                SceneManager.activeSceneChanged+=Changed;
                mod.OnToggleKnight+=Swapped;
                try
                {
                    MarkKey=Config.Bind("Diagnostics","MarkKey",KeyCode.F8,"标记卡手时刻，正常记录无需按键。");
                    PanelKey=Config.Bind("Diagnostics","PanelKey",KeyCode.F9,"开关实战面板，默认隐藏。");
                    RecordKey=Config.Bind("Diagnostics","RecordKey",KeyCode.F10,"在本次游戏中开关实时记录。");
                    var record=Config.Bind("Diagnostics","RecordCombat",true,"使用斯莱时实时记录本机战斗数据。关闭后默认不记录。");
                    hooks.Patch(AccessTools.Method(typeof(Slash),"FixedUpdate"),postfix:Patch(nameof(ObserveNail)));
                    foreach(string name in new[]{"HeroJump","DoWallJump","DoDoubleJump","HeroDash"})
                        hooks.Patch(AccessTools.Method(typeof(H),name),postfix:Patch(nameof(ObserveNative)));
                    Encounter=new EncounterOptions(Config);
                    trace=new CombatTrace(this,null,record.Value);
                    try{DamageWatch.Install(hooks,()=>trace);Encounter.damageReady=true;}
                    catch(Exception ex){Logger.LogWarning("HP observation disabled: "+ex.GetType().Name);}
                }
                catch(Exception e){TraceWarning(e.ToString());}
                ready=true;
                Logger.LogInfo("Godhome "+Version+" ready. Responsive="+Responsive.Value+". "+PhaseKey.Value+" Rage / I Parry / "+EvadeKey.Value+" Evade. "+selection.Value+" Sly / Knight. "+KnightInSilksong.toggleButton.Value+" KIS swap. KIS "+mod.Info.Metadata.Version+" / "+Application.version);
            }
            catch(Exception e){Logger.LogError(e);Cleanup();}
        }
        static HarmonyMethod Patch(string name)=>new HarmonyMethod(typeof(Plugin),name);
        // Only extend the key check inside KIS.Update. Its toggle procedure, event
        // and the independent KnightSwapFix input gates remain on the normal path.
        static IEnumerable<CodeInstruction> AddSelection(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo poll=AccessTools.Method(typeof(Input),"GetKeyDown",new[]{typeof(KeyCode)});
            MethodInfo combined=AccessTools.Method(typeof(Plugin),nameof(Key));
            int count=0;
            foreach(var i in instructions)
            {
                if(i.opcode==OpCodes.Call && i.operand is MethodInfo call && call==poll)
                {i.operand=combined;count++;}
                yield return i;
            }
            if(count!=1)throw new MissingMethodException("Unexpected KIS key bindings");
        }
        static bool Key(KeyCode code)
        {
            bool normal=Input.GetKeyDown(code);
            var p=instance;
            if(!p || !p.ready || !p.isActiveAndEnabled)return normal;
            try
            {
                if(normal){p.waiting=false;if(p.player?.Busy==true)p.player.Reset();return true;}
                if(!Input.GetKeyDown(p.selection.Value) || KnightInSilksong.shouldToggleKnight)return false;
                return p.Choose();
            }
            catch(Exception ex){p.Fail(ex);return normal;}
        }
        bool Choose()
        {
            var g=GameManager.UnsafeInstance;
            if(!g || g.GameState!=GameState.PLAYING || !g.IsGameplayScene() || g.isPaused ||
                !g.HasFinishedEnteringScene || g.IsInSceneTransition || g.IsLoadingSceneTransition ||
                g.RespawningHero || g.playerData==null || g.playerData.isInventoryOpen ||
                GameManager.IsWaitingForSceneReady || Time.timeScale<.05f || InGameCutsceneInfo.IsInCutscene)return false;
            var h=H.UnsafeInstance;
            if(h && h.isActiveAndEnabled)
            {
                if(player?.Busy==true)player.Reset();
                var s=h.cState;
                var body=h.GetComponent<MeshRenderer>();
                if(s==null || s.hazardRespawning || s.transitioning || s.dead || s.hazardDeath ||
                    s.attacking || s.casting || s.dashing || s.recoiling || s.focusing ||
                    s.nailCharging || h.controlReqlinquished || !h.acceptingInput || (!selected && body && body.forceRenderingOff))
                {Message("Sly  /  Wait for idle");return false;}
                waiting=false;
                Select(!selected);
                return false;
            }
            var hornet=global::HeroController.UnsafeInstance;
            if(!hornet || !hornet.isActiveAndEnabled || !hornet.acceptingInput || hornet.controlReqlinquished ||
               hornet.IsInputBlocked() || hornet.cState==null || hornet.cState.dead || hornet.cState.hazardDeath ||
               hornet.cState.transitioning || hornet.cState.attacking || hornet.cState.casting || hornet.cState.dashing)
            {Message("Sly  /  Wait for idle");return false;}
            waiting=true;
            requested=Time.realtimeSinceStartup;
            room=SceneManager.GetActiveScene().handle;
            return true;
        }
        void Swapped(bool knight)
        {
            try
            {
                bool take=knight && waiting && Time.realtimeSinceStartup-requested<.85f && room==SceneManager.GetActiveScene().handle;
                waiting=false;
                if(!knight){Select(false,false);endNotice=0;}
                else if(take)Select(true);
            }
            catch(Exception ex){Fail(ex);}
        }
        internal void Phase(bool value)
        {
            resumeReason=null;Rage=value;
            Message(value?"SLY    /    II    RAGE":"SLY    /    I    NAILSAGE");
            Logger.LogInfo(value?"Sly phase II":"Sly phase I");
        }
        internal void Message(string msg){notice=msg;endNotice=Time.realtimeSinceStartup+1.35f;}
        internal void Preload()
        {
            if(art!=null){if(ExtraAnimations.Value)art.LoadMoves();return;}
            var a=new Library();
            try{a.Load();if(ExtraAnimations.Value)a.LoadMoves();art=a;}
            catch{a.Dispose();throw;}
        }
        void Select(bool value,bool announce=true)
        {
            if(value)Preload();
            selected=value;
            if(!value){Rage=false;resumeReason=null;Detach();}
            if(announce)
            {
                Message(value?(trace?.enabled==true?"SLY   /   I   /   REC":"SLY    /    NAILSAGE"):"KNIGHT");
                Logger.LogInfo(value?"Selected Sly":"Restored Knight");
            }
        }
        void Changed(Scene from,Scene to)
        {
            try
            {
                waiting=false;endNotice=0;ResetDisplay();
                if(to.name=="Quit_To_Menu" || to.name=="Menu_Title")Select(false,false);
                else {SuspendFlight("room");trace?.Close("scene");player?.Reset();}
            }
            catch(Exception ex){Fail(ex);}
        }
        void LateUpdate()
        {
            if(!ready)return;
            try
            {
                if(waiting && Time.realtimeSinceStartup-requested>.85f)
                {waiting=false;Message("Sly  /  Wait for idle");}
                if(!selected)return;
                var h=H.UnsafeInstance;
                if(!h || !h.isActiveAndEnabled)
                {if(player!=null)Detach();return;}
                if(player==null || player.hero!=h)
                {
                    if(player!=null)Detach();
                    var body=h.GetComponent<MeshRenderer>();
                    if(body && body.forceRenderingOff && !CanReattach(h))return;
                    ResetDisplay();
                    player=new Player(h,art,this);
                    try{player.BindQuickMap();}
                    catch(Exception ex){Logger.LogWarning("Quick map compatibility: "+ex.Message);}
                    try{player.BindCyclone();}
                    catch(Exception ex){Logger.LogWarning("Native cyclone timing retained: "+ex.Message);}
                    try{player.BindGuard();}
                    catch(Exception ex){ParryWarning(ex);}
                    try{player.view.PrepareGuard(ExtraAnimations.Value);}
                    catch(Exception ex){ParryWarning(ex);}
                    trace?.Attach(player);
                    Logger.LogInfo("Sly attached. Godhome combat active, native damage and progression.");
                }
                player.MapTick();
                player.ObserveGuardHold();
                player.Tick();
                try{player.view.TickGuardEffects();}
                catch(Exception ex){player.view.HideGuard();ParryWarning(ex);}
                trace?.Tick();
                WatchDisplay(h);
            }
            catch(Exception ex){Fail(ex);}
        }
        void OnGUI()
        {
            if(!ready || Event.current.type!=EventType.Repaint)return;
            trace?.Paint();
            bool badge=Time.realtimeSinceStartup>=endNotice;
            if(badge && (!Rage || !selected || player==null || !player.hero || player.hero.cState==null ||
                player.hero.cState.isPaused || player.hero.cState.transitioning || player.hero.cState.dead))return;
            if(style==null)style=new GUIStyle(GUI.skin.box){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
            style.fontSize=Mathf.Clamp(Screen.height/62,13,26);
            float w=style.fontSize*(badge?6.25f:14f), h=style.fontSize*(badge?1.65f:2.25f);
            GUI.Box(new Rect(Screen.width-w-24,24,w,h),badge?"II   RAGE":notice,style);
        }
        static Player Get(H h)
        {
            var p=instance?.player;
            return p!=null && ReferenceEquals(h,p.hero)?p:null;
        }
        // A horizontal bounce can reset KIS's attacking bit mid-spin or
        // mid-descent. A real hurt state still tears down the attack.
        static bool KeepBlade(Player p)=>p!=null &&
            ((p.motor.Responsive && p.motor.InSpin && p.active?.blade==Blade.Spin) ||
             (p.active!=null && Balance.AirPlunge(p.motor.skill,p.motor.stage,p.active.blade)));
        static void BeforePush(H __instance,out HitShape __state)
        {
            var p=Get(__instance);
            __state=KeepBlade(p) &&
                __instance.cState!=null && __instance.cState.attacking?p.active:null;
        }
        static void AfterPush(H __instance,HitShape __state)
        {
            if(__state==null)return;
            var p=Get(__instance);var s=__instance.cState;
            if(p==null || p.active!=__state || !KeepBlade(p) || !__state.owner || s==null ||
               s.attacking || (!s.recoilingLeft && !s.recoilingRight) || s.recoiling || s.recoilFrozen ||
               s.dead || s.hazardDeath || s.hazardRespawning || s.transitioning || s.dashing ||
               s.backDashing || s.casting || s.focusing || __instance.controlReqlinquished)return;
            s.attacking=true;
        }
        static void PilotDirection(H __instance,ref AttackDirection __0)
        {
            var pl=Get(__instance);
            if(pl==null || !(pl.PilotInput || pl.Tapping))return;
            var s=__instance.cState;
            if(pl.PilotInput && s!=null && s.wallSliding && !pl.Busy)
                pl.StartOffWall(s);
            if(s!=null && !s.wallSliding && !s.swimming && !s.inAcid &&
               (__0==AttackDirection.upward || __0==AttackDirection.downward))
                __0=AttackDirection.normal;
        }
        static bool NailStep(Slash __instance,int ___stepCounter)
        {
            var plugin=instance;
            var p=plugin?.player;
            if(p==null)return true;
            if(p.Owns(__instance))return false;
            try{p.NativeSlashStep(__instance,___stepCounter);p.VerticalStep(__instance,___stepCounter);p.SideStep(__instance,___stepCounter);}
            catch(Exception e){plugin.Fail(e);}
            return true;
        }
        static void TerrainTiming(H __instance,ref IEnumerator __result)
        {
            var p=Get(__instance);
            if(p?.active!=null)__result=WhenSwinging(p,p.active,__result);
        }
        static IEnumerator WhenSwinging(Player p,HitShape nail,IEnumerator original)
        {
            // The native wall-impact coroutine normally begins on button-down.
            // Wait until a real swing is active. A canceled windup must stay silent.
            while(p.active==nail && (nail.blade==Blade.Off || nail.blade==Blade.Dive || nail.blade==Blade.Launch))yield return null;
            if(p.active==nail && nail.blade!=Blade.Spin)yield return original;
        }
        static bool AllowRelease(H __instance)
        {
            var p=Get(__instance);
            return p==null || !p.Busy || (p.motor.stage!=Stage.Leap && p.motor.stage!=Stage.Rise && p.motor.skill!=Skill.Rage);
        }
        static void KeepAttack(H __instance,ref float ___attack_time)
        {
            var p=Get(__instance);
            p?.Trace?.Poll();
            p?.ObserveGuardHold();
            if(p!=null && (p.motor.DropInputLock || p.waitForRelease))
            {
                var actions=GameManager.UnsafeInstance?.inputHandler?.inputActions;
                if(actions!=null)p.DropInput(actions.Attack.IsPressed || p.JHeld,actions.Attack.WasPressed || p.JDown);
            }
            if(p!=null)
            {
                try{p.ObserveRecoveryInput();p.PollChallenge();p.PollWater();if(p.Choosing)p.PollChoice();}
                catch(Exception e){instance.Fail(e);return;}
            }
            if(p?.active!=null)___attack_time=-Time.deltaTime;
        }
        static bool QueueInput(H __instance)
        {
            var p=Get(__instance);
            if(p==null)return true;
            p.Trace?.Poll();
            try{return p.Controls();}catch(Exception e){instance.Fail(e);return true;}
        }
        static void BeforePhysics(H __instance,ref float ___attack_time)
        {
            var p=Get(__instance);
            p?.Trace?.Step();
            if(p==null || !p.Busy)return;
            try{if(p.active!=null)___attack_time=0f;p.BeforeFixed();}
            catch(Exception e){instance.Fail(e);}
        }
        static void AfterPhysics(H __instance)
        {
            var p=Get(__instance);
            if(p==null)return;
            try{p.Physics();p.GuardPhysics();p.Trace?.PhysicsSample();}catch(Exception e){instance.Fail(e);}
        }
        static void ObserveNative(H __instance,MethodBase __originalMethod)
        {
            var tr=Get(__instance)?.Trace;
            if(tr!=null)tr.Accept(__originalMethod.Name=="HeroDash"?CombatTrace.Dash:CombatTrace.Jump,__originalMethod.Name);
        }
        static void ObserveNail(Slash __instance,PolygonCollider2D ___poly)
            =>instance?.player?.Trace?.NativeStep(__instance,___poly);
        static void Prepare(Slash __instance)
        {
            var p=instance;
            if(!p || p.player==null)return;
            try{p.player.Release(__instance);}catch(Exception e){p.Fail(e);}
        }
        static void Swing(Slash __instance)
        {
            var p=instance;
            if(!p || !p.selected || p.player==null)return;
            try{p.player.Begin(__instance);}catch(Exception e){p.Fail(e);}
        }
        static void Release(Slash __instance)=>Prepare(__instance);
        void Detach(){ResetDisplay();trace?.Detach("detach");var old=player;player=null;old?.Dispose();}
        void Fail(Exception e)
        {
            resumeReason=null;Rage=selected=waiting=false;
            Logger.LogError(e);
            try{Detach();}catch(Exception x){Logger.LogError(x);}
            Message("Sly  /  See BepInEx log");
        }
        void OnDisable(){if(ready){resumeReason=null;Rage=waiting=selected=false;Detach();}}
        void OnApplicationFocus(bool focused){if(!focused){player?.CancelCounterJ();trace?.Close("focus");}}
        void OnApplicationQuit(){trace?.Dispose();trace=null;}
        void OnDestroy(){Cleanup();}
        void Cleanup()
        {
            ready=selected=waiting=false;
            if(instance==this)instance=null;
            SceneManager.activeSceneChanged-=Changed;
            if(mod)mod.OnToggleKnight-=Swapped;
            try{Detach();}finally{trace?.Dispose();trace=null;hooks?.UnpatchSelf();hooks=null;art?.Dispose();art=null;}
        }
    }
}
