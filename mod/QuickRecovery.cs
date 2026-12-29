using System;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using H=Knight.HeroController;

namespace GodhomeSage
{
    // A quick strike, followed by KIS taking control in the same update, is
    // distinct from a normal recoil. Do not extend an arbitrary RegainControl.
    internal struct QuickRecovery
    {
        enum Phase:byte { Empty, Charged, Locked, Released }
        Phase phase;
        int chargedFrame,releaseFrame,wounder;
        double since,until,contactAt;
        float attackStart;
        bool paired,spent;
        internal const double Duration=.120,Reentry=.040;
        internal bool Pending=>phase!=Phase.Empty;
        internal void Arm(double now,int frame,int sourceId=0)
        {
            this=default;wounder=sourceId;
            phase=Phase.Charged;since=now;chargedFrame=frame;
        }
        internal void Lock(double now,int frame)
        {
            if(phase==Phase.Locked)return;
            if(phase==Phase.Charged && frame>=chargedFrame && frame-chargedFrame<=1 &&
               now>=since-.025 && now-since<=.060)phase=Phase.Locked;
            else phase=Phase.Empty;
        }
        internal bool Recover(double now,int frame)
        {
            if(phase==Phase.Released)return false;
            bool ok=phase==Phase.Locked && now>=since-.025 && now-since<=.600;
            phase=ok?Phase.Released:Phase.Empty;
            if(ok){until=now+Duration;releaseFrame=frame;}
            return ok;
        }
        internal bool Covers(double now,int frame,int hazard,int amount,bool source)
        {
            if(phase!=Phase.Released)return false;
            if(frame!=releaseFrame && (now+.000001>=until || now<until-Duration-.025))
            {phase=Phase.Empty;return false;}
            return hazard==1 && amount>0 && source;
        }
        // Only a first debit, lock, return and blocked second contact from
        // the same wounder can arm one short, non-renewing interval.
        internal bool PairContact(double now,int frame,int hazard,int amount,int id,float started)
        {
            if(paired || id==0 || id!=wounder || !Covers(now,frame,hazard,amount,true))return false;
            contactAt=now;attackStart=started;paired=true;
            return true;
        }
        internal bool CheckReentry(double now)=>phase==Phase.Released && paired && !spent &&
            now>=contactAt && now+.000001<until && now+.000001<contactAt+Reentry;
        internal bool ConsumeReentry(double now,int id,float started,out double ms)
        {
            ms=0;
            if(!CheckReentry(now) || id!=wounder || started!=attackStart)return false;
            spent=true;ms=(now-contactAt)*1000;
            return true;
        }
    }

    internal sealed partial class Player
    {
        internal QuickRecovery recovery;
        internal bool CanRecover
        {
            get
            {
                var s=hero.cState;
                return s!=null && !s.dead && !s.hazardDeath && !s.hazardRespawning &&
                    !s.transitioning && hero.playerData!=null && hero.playerData.health>0;
            }
        }
        // RealStartTime changes even when the enemy enters the same named
        // Control state again. A fresh attack must not reuse this interval.
        internal bool DoubleStrikeStart(GameObject source,out float started)
        {
            started=0;
            if(!source || !source.activeInHierarchy || !source.TryGetComponent<DamageHero>(out var hit) ||
               (int)hit.hazardType!=1 || GuardExclusion(source,1,out _)!=null)return false;
            var enemy=source.GetComponentInParent<HealthManager>();
            if(!enemy || enemy.isDead)return false;
            var control=FSMUtility.LocateFSM(enemy.gameObject,"Control");
            if(!control || !control.isActiveAndEnabled || control.Fsm?.ActiveState==null)return false;
            started=control.Fsm.ActiveState.RealStartTime;
            return true;
        }
    }
    internal sealed partial class CombatTrace
    {
        internal void Recovered(string reason,GameObject source=null,int amount=0,bool paired=false,double afterMs=-1)
        {
            if(!Live || !CanDamage)return;
            try
            {
                Emit("quick_recovery",skill,current,reason,
                    "windowMs="+(afterMs>=0?"40":"120")+"|amount="+amount+"|source="+(source?source.name:"")+
                    (source?"|uid="+source.GetInstanceID():"")+(paired?"|paired=1":"")+
                    (afterMs>=0?"|route=double_strike|afterMs="+Num(afterMs):""));
            }
            catch(Exception ex){Fault(ex);}
        }
    }
    public sealed partial class Plugin
    {
        internal static Player ActiveRecovery(H h)=>instance!=null && instance.selected?Get(h):null;
        internal static void RecoveryWarning(string reason)
            =>instance?.Logger.LogWarning("Double Strike repeat check unavailable. "+reason);
    }

    // Its own patch class keeps the per-call observation separate from
    // BeforeRageDamage and the optional damage logger when Harmony nests hits.
    internal static class RecoveryHooks
    {
        static bool repeatEnabled;
        static void DisableRepeat(Exception failure)
        {
            if(!repeatEnabled)return;
            repeatEnabled=false;
            Plugin.RecoveryWarning(failure.GetType().Name+" "+failure.Message);
        }
        internal static void Install(Harmony hooks)
        {
            HarmonyMethod Hook(string name,int order=Priority.Normal)
                =>new HarmonyMethod(typeof(RecoveryHooks),name){priority=order};
            hooks.Patch(AccessTools.Method(typeof(H),"TakeDamage"),
                prefix:Hook(nameof(Before),Priority.First+20),postfix:Hook(nameof(After)));
            hooks.Patch(AccessTools.Method(typeof(H),"RelinquishControl"),postfix:Hook(nameof(Locked)));
            hooks.Patch(AccessTools.Method(typeof(H),"RegainControl"),postfix:Hook(nameof(Returned)));
            // GuardWounder gets first refusal at Priority.First+50.
            repeatEnabled=true;
            try
            {
                var check=AccessTools.DeclaredMethod(typeof(CanHeroTakeDamage),"OnEnter",Type.EmptyTypes);
                if(check==null || check.IsStatic || check.ReturnType!=typeof(void))
                    throw new MissingMethodException("CanHeroTakeDamage.OnEnter()");
                hooks.Patch(check,prefix:Hook(nameof(BeforeRepeat),Priority.First+40));
            }
            catch(Exception ex){DisableRepeat(ex);}
        }
        internal struct Snapshot
        {
            internal Knight.PlayerData data;
            internal int hp,kind;
            internal GameObject wounder;
        }
        // KIS calls TakeDamage(null, ..., 4096) from the hero's wound FSM.
        // Only the Double Strike pair carries the attack through both callbacks.
        static GameObject Wounder(string state)
        {
            if(!repeatEnabled)return null;
            try
            {
                var f=FsmExecutionStack.ExecutingFsm;
                if(f==null || f.Name!="Roar and Wound States" || f.ActiveStateName!=state)return null;
                var grabbed=f.Variables?.FindFsmBool("Is Grabbed");
                var hit=f.Variables?.FindFsmGameObject("Multi Wounder");
                if(grabbed==null || hit==null)throw new MissingFieldException("Roar and Wound States variables");
                return grabbed.Value?null:hit.Value;
            }
            catch(Exception ex){DisableRepeat(ex);return null;}
        }
        static bool BeforeRepeat(CanHeroTakeDamage __instance)
        {
            if(!repeatEnabled)return true;
            try{return AllowStrike(__instance);}
            catch(Exception ex){DisableRepeat(ex);return true;}
        }
        static bool AllowStrike(CanHeroTakeDamage action)
        {
            var h=H.UnsafeInstance;
            var p=Plugin.ActiveRecovery(h);
            double now=Time.timeAsDouble;
            if(p==null || !p.recovery.CheckReentry(now) || !h || !h.isActiveAndEnabled || !p.CanRecover ||
               h.cState.isPaused || !h.acceptingInput || h.controlReqlinquished)return true;
            var f=action.Fsm;
            if(f==null || action.State?.Name!="Hit" || f.ActiveState!=action.State ||
               action.cannotTakeDmgEvent?.Name!="CANCEL" ||
               f.Variables?.FindFsmBool("Hazard Hit")?.Value!=false ||
               f.Variables.FindFsmString("Hero Event")?.Value!="MULTI DOUBLE STRIKE" ||
               action.State.Transitions==null || !Array.Exists(action.State.Transitions,
                   t=>t!=null && t.EventName=="CANCEL" && t.ToState=="Idle"))return true;
            var source=action.Owner;
            if(!p.DoubleStrikeStart(source,out float started) ||
               !p.recovery.ConsumeReentry(now,source.GetInstanceID(),started,out double ms))return true;
            // Use the attack's own failed-damage transition before it can
            // send MULTI DOUBLE STRIKE and lock the hero a second time.
            f.Event(action.eventTarget,action.cannotTakeDmgEvent);
            action.Finish();
            p.Trace?.Recovered("reentry_blocked",source,afterMs:ms);
            return false;
        }
        // Read 4096 before KIS rewrites it into the knight's internal type 4.
        static void Before(H __instance,GameObject __0,ref int __2,int __3,out Snapshot __state)
        {
            __state=default;
            var p=Plugin.ActiveRecovery(__instance);
            if(p==null)return;
            if(!p.CanRecover){p.recovery=default;return;}
            if(__2<=0)return;
            if(p.recovery.Pending && p.recovery.Covers(Time.timeAsDouble,Time.frameCount,__3,__2,__0))
            {
                // KIS's native zero-amount path skips both the debit and recoil;
                // other hooks can still observe a normal return with no HP loss.
                int n=__2;__2=0;
                bool paired=false;
                try
                {
                    paired=__0==Wounder("Double Strike 2") && p.DoubleStrikeStart(__0,out float started) &&
                        p.recovery.PairContact(Time.timeAsDouble,Time.frameCount,__3,n,__0.GetInstanceID(),started);
                }
                catch(Exception ex){DisableRepeat(ex);}
                p.Trace?.Recovered("blocked",__0,n,paired);
                return;
            }
            if(__3!=4096 && !p.recovery.Pending)return;
            var pd=__instance.playerData;
            __state=new Snapshot{data=pd,hp=pd.health+pd.healthBlue,kind=__3,
                wounder=__3==4096 && ReferenceEquals(__0,null)?Wounder("Double Strike 1"):null};
        }
        static void After(H __instance,Snapshot __state)
        {
            var pd=__state.data;
            if(pd==null || !ReferenceEquals(pd,__instance.playerData))return;
            int loss=__state.hp-pd.health-pd.healthBlue;
            if(loss<=0)return;
            var p=Plugin.ActiveRecovery(__instance);
            if(p==null)return;
            p.recovery=default;
            if(__state.kind!=4096 || !p.CanRecover)return;
            var wounder=__state.wounder;
            p.recovery.Arm(Time.timeAsDouble,Time.frameCount,wounder?wounder.GetInstanceID():0);
            p.Trace?.Recovered("loss",wounder,loss);
        }
        static void Locked(H __instance)
        {
            var p=Plugin.ActiveRecovery(__instance);
            if(p==null || !p.recovery.Pending)return;
            if(!p.CanRecover || !__instance.controlReqlinquished){p.recovery=default;return;}
            p.recovery.Lock(Time.timeAsDouble,Time.frameCount);
        }
        static void Returned(H __instance)
        {
            var p=Plugin.ActiveRecovery(__instance);
            if(p==null || !p.recovery.Pending)return;
            if(!p.CanRecover || __instance.controlReqlinquished || !__instance.acceptingInput)
            {p.recovery=default;return;}
            if(p.recovery.Recover(Time.timeAsDouble,Time.frameCount))p.Trace?.Recovered("ready");
        }
    }
}
