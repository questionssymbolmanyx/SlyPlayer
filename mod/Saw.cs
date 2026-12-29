using System;
using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;

namespace GodhomeSage
{
    internal static class Saw
    {
        // On a 50 Hz clock we allow 11 steps between contacts. Only
        // the damage collider drops between them, never the clash path.
        internal static int At(float time)=>Pulse(time,.5f);
        internal static int ThirdAt(float time)=>Pulse(time,.6f);
        static int Pulse(float time,float duration)
        {
            time+=.00001f;
            if(time<0 || time>=duration)return 0;
            return time<.18f?1:time<.22f?0:time<.40f?2:time<.44f?0:3;
        }
    }
    internal sealed partial class HitShape
    {
        readonly LimitSendEvents limiter;
        static readonly Action<LimitSendEvents> synchronize=(Action<LimitSendEvents>)
            Delegate.CreateDelegate(typeof(Action<LimitSendEvents>),AccessTools.Method(typeof(LimitSendEvents),"Update"));
        HashSet<int> contacted;
        internal int Beat {get;private set;}
        // A held flight reuses its blade over many rounds. Keep this mark over
        // the second gap only. Clear it on a real last hit or a new opener.
        internal HealthManager SawSecond {get;private set;}
        internal void SawContact(HealthManager pool)
        {
            if(Beat==2 && pool.hp>0 && !pool.isDead && !SawSecond)SawSecond=pool;
            if(Beat==3 && SawSecond==pool)SawSecond=null;
        }
        void SyncLimit()
        {
            // Physics can advance multiple times before Update is called.
            if(limiter && limiter.monitorCollider==hit)synchronize(limiter);
        }
        internal bool SetBeat(int beat)
        {
            if(blade!=Blade.Spin || Beat==beat)return false;
            if(Beat>0 || beat==0){hit.enabled=false;SyncLimit();}
            if(beat==1){SawSecond=null;thirdWindows?.Clear();}
            else if(beat==0)CloseThirdWindow(Beat);
            Beat=beat;
            contacted?.Clear();
            if(beat!=0){hit.enabled=true;SyncLimit();}
            return true;
        }
        internal bool Spent(int id)=>contacted!=null && contacted.Contains(id);
        internal void Spend(int id)
        {
            if(contacted==null)contacted=new HashSet<int>();
            contacted.Add(id);
        }
    }
    public sealed partial class Plugin
    {
        // A boss can present multiple receivers for one HP pool. Count
        // only real loss, never parry, recoil or an invulnerable contact.
        struct Receipt
        {
            internal HitShape shape;
            internal HealthManager pool;
            internal int hp,beat;
            internal CombatTrace observer;
            internal int uid,receiver;
            internal float evasion;
            internal Blade dive;
            internal Player.ArtTouch art;
        }
        static bool BeforeHit(HealthManager __instance,HitInstance __0,out Receipt __state, ref IHitResponder.HitResponse __result)
        {
            __state=default;
            var player=instance?.player;
            if(player!=null && instance.selected && Balance.OriginalNail(__0) && player.view.ChargedSource(__0.Source))
            {
                if(player.BeginArtHit(__instance,__0,out __state.art))return true;
                __result=IHitResponder.Response.None;return false;
            }
            var shape=player?.active;
            if(shape==null || !shape.owner || __0.Source!=shape.owner.gameObject || !__instance)return true;
            bool observe=shape.blade!=Blade.Off && player.Trace?.RecordTouches==true;
            bool dive=Balance.Plunging(player.motor.skill,player.motor.stage,shape.blade) &&
                Balance.OriginalNail(__0);
            if(shape.Beat==0 && !observe && !dive)return true;
            var target=__instance.SendDamageTo?__instance.SendDamageTo:__instance;
            if(!target || target.isDead || target.hp<=0)return true;
            int uid=target.GetInstanceID();
            if((dive && !shape.DiveAllowed(uid)) || (shape.Beat!=0 && shape.Spent(uid)))
            {__result=IHitResponder.Response.None;return false;}
            __state=new Receipt{shape=shape,pool=target,hp=target.hp,beat=shape.Beat,dive=dive?shape.blade:Blade.Off,uid=uid};
            bool track=shape.Beat>=2 && player.motor.stage==Stage.Rise && shape.HasThirdTargets;
            if(player.motor.Stationary && player.motor.stage==Stage.Frenzy && shape.Beat>0 &&
               (shape.Beat==1 || shape.HasThirdTargets))track=true;
            if(observe || track || dive)__state.evasion=HitShape.ObserveEvasion(__instance);
            if(observe)
            {
                __state.observer=player.Trace;
                __state.receiver=__instance.GetInstanceID();
            }
            return true;
        }
        static void AfterHit(HealthManager __instance,HitInstance __0,Receipt __state,IHitResponder.HitResponse __result)
        {
            if(__state.art!=null)
            {
                instance?.player?.EndArtHit(__state.art,__result);
                return;
            }
            var s=__state.shape;
            __state.observer?.Touch(__state.uid,__state.receiver,__state.hp,
                __state.pool?Math.Max(0,__state.pool.hp):-1,__state.evasion,__state.beat);
            if(__state.dive!=Blade.Off && __state.pool)
            {
                if(instance?.player?.active!=s || s.blade!=__state.dive)return;
                if(__state.pool.hp<__state.hp)s.DiveLoss(__state.uid,__instance,__state.pool,__0,__state.hp);
                else if(__result.response==IHitResponder.Response.Invincible)s.DiveBlocked(__state.uid);
                else if(__state.pool.hp==__state.hp)
                    s.WaitForDive(__instance,__state.pool,__0,__state.evasion);
                return;
            }
            if(s==null || __state.beat==0 || s.Beat!=__state.beat || !__state.pool)return;
            var pl=instance?.player;
            if(__state.pool.hp<__state.hp)
            {
                s.Spend(__state.pool.GetInstanceID());
                if(pl?.active==s)
                {
                    if(pl.motor.stage==Stage.Rise && __state.pool.hp>0)
                    {
                        s.ThirdContact(__instance,__state.pool);
                        if(pl.motor.Responsive)s.SpinLoss(__instance,__state.pool,false);
                    }
                    else if(pl.motor.Guided)
                        s.SawContact(__state.pool);
                    else if(pl.motor.Stationary && pl.motor.stage==Stage.Frenzy)
                        s.SpinLoss(__instance,__state.pool,true);
                }
                return;
            }
            if(pl?.active!=s)return;
            bool manualSaw=pl.motor.Stationary && pl.motor.stage==Stage.Frenzy;
            if(!manualSaw && (pl.motor.stage!=Stage.Rise || !pl.motor.Responsive ||
               __state.beat<2 || !s.HasThirdTargets))return;
            // Native hit protection returns None. A block, reset or other
            // response must also close an earlier wait for this same beat.
            float remaining=__result.response==IHitResponder.Response.None && __state.pool.hp==__state.hp
                ?__state.evasion:0;
            s.SpinMiss(__instance,__state.pool,__0,remaining,manualSaw);
        }
    }
}
