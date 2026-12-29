using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace GodhomeSage
{
    // One budget per sword activation and actual HP holder, after target scaling.
    // Preserve the game's integer total even for odd amounts and Fury.
    internal struct ArtPair
    {
        internal const double Gap=.040;
        internal int First {get;private set;}
        internal int Second {get;private set;}
        internal bool Spent {get;private set;}
        internal bool Waiting {get;private set;}
        int hp;
        double firstAt;
        internal static bool Split(ref HitInstance hit,bool fixedDamage,out int rest)
        {
            rest=0;
            if(fixedDamage || !Balance.OriginalNail(hit))return false;
            int total=(int)Math.Round(hit.DamageDealt*hit.Multiplier);
            if(total<2)return false;
            hit.DamageDealt=total/2;
            hit.Multiplier=1f;
            rest=total-hit.DamageDealt;
            // Delay the single native push until the second contact. Leave
            // the original stun on the first and the normal soul policy on both.
            hit.MagnitudeMultiplier=0f;
            return true;
        }
        internal void Record(int before,int after,int second,double now)
        {
            if(Spent || before<=0 || after>=before)return;
            Spent=true;
            First=before-after;
            hp=after;firstAt=now;
            if(after>0 && second>0){Second=second;Waiting=true;}
        }
        internal bool Due(double now)=>Waiting && now-firstAt+.000001>=Gap;
        internal bool Take(double now,bool contact)
        {
            if(!Due(now))return false;
            Waiting=false;
            return contact && now-firstAt<=.120001;
        }
        internal bool OwnDelay(int current,int lastDamage,double now,float remaining)=>
            Spent && !Waiting && Second>0 && hp>0 && hp==current && First==lastDamage &&
            now-firstAt+.000001>=Gap && now-firstAt<=.120001 && DiveLedger.CanWait(remaining);
        internal void Finish(ref HitInstance hit)
        {
            hit.DamageDealt=Second;
            hit.Multiplier=1f;
            hit.StunDamage=0f;
        }
    }

    internal sealed partial class SlyView
    {
        internal PolygonCollider2D ArtEdge=>Live(bigBox)?bigBox:Live(dashBox)?dashBox:null;
    }

    internal sealed partial class Player
    {
        internal sealed class ArtTouch
        {
            internal ArtPair pair;
            internal HealthManager receiver,pool;
            internal HitInstance original;
            internal int before,mp,uid,remainder;
            internal bool pending,replay,scaled,dash;
        }
        readonly List<ArtTouch> artTargets=new List<ArtTouch>(3);
        readonly List<Collider2D> artOverlaps=new List<Collider2D>(16);
        PolygonCollider2D artEdge;
        ArtTouch repeatArt;
        bool ArtAllowed=>hero && hero.isActiveAndEnabled && !Busy && !Lost(hero.cState) && !Returning;
        void ClearArtHits()
        {
            foreach(var t in artTargets)
                if(t.pair.Waiting)Trace?.ArtBeat(t.dash,t.uid,2,"closed",0,-1,-1);
            artEdge=null;repeatArt=null;artTargets.Clear();
        }
        void SetArtEdge(PolygonCollider2D blade)
        {
            if(ReferenceEquals(artEdge,blade))return;
            ClearArtHits();
            artEdge=blade;
        }
        int ArtSoul()=>Trace?.RecordTouches==true && hero && hero.playerData!=null?
            hero.playerData.MPCharge+hero.playerData.MPReserve:-1;

        // An enemy can expose several body parts with one shared health pool.
        // Block recursive hits and native Enter/Stay duplicates for that pool.
        internal bool BeginArtHit(HealthManager receiver,HitInstance hit,out ArtTouch touch)
        {
            touch=null;
            if(!ArtAllowed || !receiver || receiver.isDead)return true;
            var blade=view.ArtEdge;
            if(!blade || blade.gameObject!=hit.Source)return true;
            SetArtEdge(blade);
            var pool=receiver.SendDamageTo?receiver.SendDamageTo:receiver;
            if(!pool || pool.isDead || pool.hp<=0)return true;
            ArtTouch t=null;
            foreach(var prior in artTargets)if(prior.pool==pool){t=prior;break;}
            if(t==null)
            {
                t=new ArtTouch{pool=pool,uid=pool.GetInstanceID(),dash=!view.OwnGreat(hit.Source)};
                artTargets.Add(t);
            }
            if(t.pending)return false;
            bool second=repeatArt==t && t.receiver==receiver;
            if(t.pair.Spent && !second)return false;
            if(second)repeatArt=null;
            t.pending=true;t.replay=second;t.scaled=false;t.remainder=0;
            t.receiver=receiver;t.before=pool.hp;t.mp=ArtSoul();
            if(!second)t.original=hit;
            touch=t;
            return true;
        }
        ArtTouch PendingArt(HealthManager receiver,GameObject source)
        {
            if(!artEdge || source!=artEdge.gameObject || !ArtAllowed)return null;
            foreach(var t in artTargets)
                if(t.pending && t.receiver==receiver && t.original.Source==source)return t;
            return null;
        }
        internal void ScaleArtHit(HealthManager receiver,ref HitInstance hit)
        {
            var t=PendingArt(receiver,hit.Source);
            if(t==null || t.scaled || !Balance.OriginalNail(hit))return;
            t.scaled=true;
            if(t.replay)t.pair.Finish(ref hit);
            else ArtPair.Split(ref hit,receiver.damageOverride,out t.remainder);
        }
        internal bool OwnArtDelay(HealthManager receiver,HitInstance hit,HitInstance last,float remaining)
        {
            if(!artEdge || hit.Source!=last.Source || !Balance.OriginalNail(last) ||
                last.Multiplier!=1f || hit.IgnoreBlock || hit.IgnoreInvulnerable)return false;
            var t=PendingArt(receiver,hit.Source);
            return t!=null && t.replay && t.pool &&
                t.pair.OwnDelay(t.pool.hp,last.DamageDealt,Time.fixedTimeAsDouble,remaining);
        }
        internal void EndArtHit(ArtTouch t,IHitResponder.HitResponse result)
        {
            t.pending=false;
            int hp=t.pool?Math.Max(0,t.pool.hp):-1;
            bool loss=hp>=0 && hp<t.before && result.response==IHitResponder.Response.DamageEnemy;
            if(!t.replay && loss)t.pair.Record(t.before,hp,t.remainder,Time.fixedTimeAsDouble);
            Trace?.ArtBeat(t.dash,t.uid,t.replay?2:1,loss?"loss":"no_loss",
                loss?t.before-hp:0,t.mp,ArtSoul());
        }

        // Resolve the original receiver from real contacts. The center of a
        // large concave sweep may be behind terrain even when its edge hits.
        bool ArtOverlap(HealthManager receiver)
        {
            artEdge.Overlap(new ContactFilter2D{useTriggers=true},artOverlaps);
            try
            {
                foreach(var c in artOverlaps)
                    if(c && c.enabled && !Physics2D.GetIgnoreCollision(artEdge,c) &&
                       HitTaker.TryGetHealthManager(c.gameObject,out var h) && h==receiver &&
                       artEdge.IsTouching(c))return true;
                return false;
            }
            finally{artOverlaps.Clear();}
        }
        // Re-test only the original receiver, on the existing live blade.
        // Never re-enable its collider, rescan for free targets or hit scenery.
        void StepArtHits(bool allow)
        {
            SetArtEdge(allow && !Returning?view.ArtEdge:null);
            if(!artEdge || artTargets.Count==0)return;
            double now=Time.fixedTimeAsDouble;
            for(int i=0;i<artTargets.Count;i++)
            {
                var t=artTargets[i];
                if(!t.pair.Due(now))continue;
                var c=t.receiver;var pool=t.pool;
                bool contact=ArtAllowed && artEdge && artEdge==view.ArtEdge && c && pool &&
                    c.isActiveAndEnabled && pool.isActiveAndEnabled && !c.isDead && !pool.isDead &&
                    pool.hp>0 &&
                    (c.SendDamageTo?c.SendDamageTo:c)==pool && t.original.Source==artEdge.gameObject &&
                    ArtOverlap(c);
                if(!t.pair.Take(now,contact))
                {
                    Trace?.ArtBeat(t.dash,t.uid,2,"outside",0,-1,-1);
                    continue;
                }
                repeatArt=t;
                // Let Hit decide directional shields and TakeDamage check immunity.
                var follow=t.original;
                follow.IgnoreBlock=follow.IgnoreInvulnerable=false;
                try{c.Hit(follow);}
                finally{repeatArt=null;}
            }
        }
    }

    public sealed partial class Plugin
    {
        void InstallArtPairs()
        {
            // KIS can return its own level-scaled result from a prefix.
            // The postfix sees that result before TakeDamage pays silk and HP.
            var scale=AccessTools.Method(typeof(HealthManager),"ApplyDamageScaling",new[]{typeof(HitInstance)});
            var after=Patch(nameof(ArtScaled));after.priority=Priority.Last;
            hooks.Patch(scale,postfix:after);
            // Optional Huskwing 1.7.7 charm #43 also splits a Great Slash.
            // Only suppress its second split on this player's native blade.
            if(!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(Circlet,out var modInfo) || !modInfo.Instance)return;
            var type=modInfo.Instance.GetType().Assembly.GetType("Huskwing.NailArts");
            var tempered=type?.GetMethod("TemperedGreatSlash",System.Reflection.BindingFlags.Static|
                System.Reflection.BindingFlags.NonPublic,null,new[]{typeof(HitInstance)},null);
            if(tempered?.ReturnType==typeof(bool))hooks.Patch(tempered,postfix:Patch(nameof(OneArtSplit)));
        }
        static void OneArtSplit(HitInstance __0,ref bool __result)
        {
            if(__result && instance?.selected==true && instance.player?.view.OwnGreat(__0.Source)==true)
                __result=false;
        }
        static void ArtScaled(HealthManager __instance,ref HitInstance __result)
        {
            if(instance?.selected==true && Balance.OriginalNail(__result))
                instance.player?.ScaleArtHit(__instance,ref __result);
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void ArtBeat(bool dash,int uid,int beat,string reason,int loss,int before,int after)
        {
            if(!RecordTouches || feelFault)return;
            try
            {
                Emit("art_beat",dash?"Dash Slash":"Great Slash",current,reason,
                    "uid="+uid+"|beat="+beat+"|loss="+loss+"|soul="+(before<0 || after<0?"":(after-before).ToString()));
            }
            catch(Exception e){FeelFault(e);}
        }
    }
}
