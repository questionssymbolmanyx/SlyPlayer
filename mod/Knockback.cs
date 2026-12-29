using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using H=Knight.HeroController;

namespace GodhomeSage
{
    internal sealed partial class Player
    {
        internal readonly Knockback knockback;
    }

    internal sealed partial class HitShape
    {
        struct SavedPush
        {
            internal float amount;
            internal int beats;
        }
        // The hit shape lives for one attack. A continuous hold can open
        // several rounds on the same shape, each with its own set of victims.
        Dictionary<int,SavedPush> savedPush;
        int pushRound=-1;
        internal float Saved(int uid,int round)
        {
            return pushRound==round && savedPush!=null && savedPush.TryGetValue(uid,out var q)?q.amount:0f;
        }
        internal void Confirm(int uid,int round,int beat,float saved)
        {
            if(beat==3)
            {
                if(pushRound==round)savedPush?.Remove(uid);
                return;
            }
            if((beat!=1 && beat!=2) || saved<=0)return;
            if(savedPush==null)savedPush=new Dictionary<int,SavedPush>();
            if(pushRound!=round){pushRound=round;savedPush.Clear();}
            savedPush.TryGetValue(uid,out var q);
            if((q.beats & (1<<beat))!=0)return;
            q.amount+=saved;q.beats|=1<<beat;
            savedPush[uid]=q;
        }
    }

    // Scale the native recoil request only. No artificial movement for
    // enemies that ignore recoil, have no Recoil component or are anchored.
    internal sealed class Knockback
    {
        const float Gain=1.2f;
        static readonly AccessTools.FieldRef<Recoil,float> CurrentSpeed=
            AccessTools.FieldRefAccess<Recoil,float>("recoilSpeed");
        readonly Transform attacks,great,dash,cyclone;
        internal Knockback(H hero)
        {
            attacks=((Component)hero).transform.Find("Attacks");
            if(attacks)
            {
                great=attacks.Find("Great Slash");
                dash=attacks.Find("Dash Slash");
                cyclone=attacks.Find("Cyclone Slash");
            }
        }
        internal struct Contact
        {
            internal Player player;
            internal HealthManager victim,pool;
            internal Rigidbody2D body;
            internal Recoil native;
            internal int before,beat,direction;
            internal float original,scale,heldBack,returned;
            internal int round,uid,serial;
            internal bool art;
            internal HitShape blade;
        }
        int nextPush;
        bool Mine(Player player,HitInstance hit)
        {
            if(!hit.Source || hit.DamageDealt<=0 || !(hit.MagnitudeMultiplier>0) ||
               float.IsInfinity(hit.MagnitudeMultiplier))return false;
            if(hit.AttackType==AttackTypes.NailBeam)
                return hit.IsHeroDamage && ((int)hit.SpecialType & KIS.KnightInSilksong.KnightDamage)!=0;
            if(hit.AttackType!=AttackTypes.Nail)return false;
            var shape=player.active;
            if(shape!=null && shape.owner && shape.owner.gameObject==hit.Source)return true;
            // Includes native vertical/wall slashes, both charged arts and
            // the two child hitboxes on the native cyclone.
            return attacks && hit.Source.transform.IsChildOf(attacks);
        }
        static bool Movable(Rigidbody2D body,Recoil recoil,int direction)
        {
            if(!body || !body.simulated || !body.gameObject.activeInHierarchy ||
               body.bodyType==RigidbodyType2D.Static || direction<0 || direction>3)return false;
            bool x=(direction&1)==0;
            var lockAxis=x?RigidbodyConstraints2D.FreezePositionX:RigidbodyConstraints2D.FreezePositionY;
            if((body.constraints&lockAxis)!=0)return false;
            if(recoil && (direction==0?recoil.IsRightBlocked:direction==1?recoil.IsUpBlocked:
                         direction==2?recoil.IsLeftBlocked:recoil.IsDownBlocked))return false;
            var anchor=body.GetComponent<FixedJoint2D>();
            return !anchor || !anchor.enabled;
        }
        static bool Supports(Recoil r)=>r && r.isActiveAndEnabled && !r.FreezeInPlace && r.RecoilSpeedBase>0f;
        internal Contact Prepare(Player pl,HealthManager victim,ref HitInstance hit,float opening)
        {
            if(!victim || victim.isDead || !Mine(pl,hit))return default;
            var pool=victim.SendDamageTo?victim.SendDamageTo:victim;
            if(pool.isDead || pool.hp<=0)return default;
            int dir=DirectionUtils.GetCardinalDirection(hit.GetActualDirection(victim.transform,HitInstance.TargetType.Regular));
            var body=pool.GetComponent<Rigidbody2D>();
            if(!body && pool!=victim)body=victim.GetComponent<Rigidbody2D>();
            if(!body)return default;
            // Breakable arena anchors may still carry an unlocked rigidbody.
            if(body.GetComponent<BlackThreadCore>() ||
               (body.transform.parent && body.transform.parent.name=="Spikes" &&
                body.name.StartsWith("Splinter Queen Spike",StringComparison.Ordinal)))return default;
            var native=victim.GetComponent<Recoil>();
            var main=pool==victim?native:pool.GetComponent<Recoil>();
            if(!Supports(native) && !Supports(main))return default;
            if(!Movable(body,main,dir) || (native && native!=main && !Movable(body,native,dir)))return default;
            var blade=pl.active;
            int beat=blade!=null && blade.owner && blade.owner.gameObject==hit.Source && (pl.motor.Guided || pl.motor.Stationary || pl.motor.stage==Stage.Rise)?blade.Beat:0;
            float original=hit.MagnitudeMultiplier;
            float old=original*((beat==1 || beat==2)?opening:1f);
            // Death and currency effects keep their existing amounts.
            if(!hit.UseCorpseMagnitudeMult){hit.UseCorpseMagnitudeMult=true;hit.CorpseMagnitudeMultiplier=old;}
            if(!hit.UseCurrencyMagnitudeMult){hit.UseCurrencyMagnitudeMult=true;hit.CurrencyMagnitudeMult=old;}
            int uid=pool.GetInstanceID(),round=beat>0?pl.motor.Round:0;
            float full=old*Gain;
            // At 4 units/s the saw can follow at most .88 in 220 ms.
            // Defer charm amplification above the normal opening force.
            // An explicit stronger opening setting still has its original effect.
            // An anchored saw cannot follow an enemy pushed out by hits 1/2.
            // Hold the difference for hit 3 on that same living enemy only.
            float cap=pl.motor.Stationary?Mathf.Min(opening,.0625f):opening;
            float heldBack=(beat==1 || beat==2) && opening<=.25f?
                Mathf.Max(0f,full-cap*Gain):0f;
            float returned=beat==3?blade.Saved(uid,round):0f;
            var source=hit.Source.transform;
            bool art=source==great || source==dash || (cyclone && source.IsChildOf(cyclone));
            hit.MagnitudeMultiplier=full-heldBack+returned;
            return new Contact{player=pl,victim=victim,pool=pool,body=body,native=native,
                before=pool.hp,beat=beat,direction=dir,original=original,scale=hit.MagnitudeMultiplier,
                heldBack=heldBack,returned=returned,art=art,round=round,uid=uid,blade=beat>0?blade:null};
        }
        static bool Alive(Contact c)=>c.pool && c.victim && c.pool.isActiveAndEnabled &&
            c.victim.isActiveAndEnabled && !c.pool.isDead && !c.victim.isDead && c.pool.hp>0;
        static bool NativeMoves(Recoil recoil)=>Supports(recoil) &&
            recoil.GetIsRecoiling() && CurrentSpeed(recoil)>0f;
        internal void Finish(Contact c)
        {
            if(!Alive(c) || c.before<=c.pool.hp || c.scale<=0 || !c.body)return;
            var main=c.pool==c.victim?c.native:c.pool.GetComponent<Recoil>();
            if(!NativeMoves(c.native) && !NativeMoves(main))return;
            c.serial=++nextPush;
            if(c.blade!=null && c.blade==c.player.active && c.player.motor.Round==c.round)
                c.blade.Confirm(c.uid,c.round,c.beat,c.heldBack);
            c.player.Trace?.Pushed(c);
        }
    }
    public sealed partial class Plugin
    {
        bool pushWarned;
        void PushError(Exception e)
        {
            if(pushWarned)return;
            pushWarned=true;
            Logger.LogWarning("Sly enemy recoil: "+e);
        }
        static void BeforeImpact(HealthManager __instance,ref HitInstance __0,out Knockback.Contact __state)
        {
            __state=default;
            var pl=instance?.player;
            if(pl==null || !instance.selected)return;
            try
            {
                pl.BalanceHit(ref __0);
                pl.RewardHit(__instance,ref __0);
                __state=pl.knockback.Prepare(pl,__instance,ref __0,instance.SawOpeningRecoil.Value);
            }
            catch(Exception e){instance.PushError(e);}
        }
        static void AfterImpact(Knockback.Contact __state)
        {
            if(__state.player==null || __state.player!=instance?.player)return;
            try{__state.player.knockback.Finish(__state);}
            catch(Exception e){instance.PushError(e);}
        }
    }
    internal sealed partial class CombatTrace
    {
        internal void Pushed(Knockback.Contact c)
        {
            if(!CanDamage)return;
            Emit("knockback",Clean(c.pool.name),current,"native",
                "uid="+c.pool.GetInstanceID()+"|base="+Num(c.original)+"|scale="+Num(c.scale)+
                "|dir="+c.direction+"|beat="+c.beat+"|body="+c.body.bodyType+
                "|round="+c.round+"|push="+c.serial+"|art="+(c.art?1:0)+
                "|defer="+Num(c.heldBack)+"|return="+Num(c.returned));
        }
    }
}
