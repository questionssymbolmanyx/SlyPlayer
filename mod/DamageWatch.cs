using System;
using HarmonyLib;
using UnityEngine;
using H=Knight.HeroController;

namespace GodhomeSage
{
    // Damage requests, collisions, parries and immunity do not establish damage.
    // Observe the actual HP holder before and after the game handles each call.
    internal static class DamageWatch
    {
        static Func<CombatTrace> getTrace;
        [ThreadStatic] static Observation top;

        internal static void Install(Harmony hooks,Func<CombatTrace> active)
        {
            getTrace=active;
            var after=new HarmonyMethod(typeof(DamageWatch),nameof(After)){priority=Priority.Last};
            var cleanup=new HarmonyMethod(typeof(DamageWatch),nameof(Cleanup));
            void Watch(Type type,string method,Type[] args,string prefix)
            {
                var site=AccessTools.Method(type,method,args);
                if(site==null)throw new MissingMethodException(type.Name,method);
                var before=new HarmonyMethod(typeof(DamageWatch),prefix){priority=Priority.First};
                hooks.Patch(site,prefix:before,postfix:after,finalizer:cleanup);
            }
            Watch(typeof(H),"TakeDamage",null,nameof(BeforeHero));
            Watch(typeof(HealthManager),"TakeDamage",new[]{typeof(HitInstance)},nameof(BeforeDirect));
            Watch(typeof(HealthManager),"ApplyExtraDamage",new[]{typeof(HitInstance)},nameof(BeforeExtra));
        }

        sealed class Observation
        {
            internal CombatTrace trace;
            internal H hero;
            internal Knight.PlayerData data;
            internal HealthManager enemy;
            internal GameObject source;
            internal int before;
            internal bool incoming,attributed;
            internal int hazard;
            internal AttackTypes attack;
            internal Observation outer,same;
            internal object Target=>incoming?(object)data:enemy;
            internal int Read()
            {
                if(!incoming)return enemy?Math.Max(0,enemy.hp):-1;
                if(!hero || !ReferenceEquals(hero.playerData,data))return -1;
                return data.health<0 || data.healthBlue<0?-1:checked(data.health+data.healthBlue);
            }
            internal void Deliver(int hp)
            {
                if(!attributed || hp<0 || before<=hp || !trace.CanDamage || !ReferenceEquals(getTrace?.Invoke(),trace))return;
                string kind=incoming?"hazard_"+hazard:attack.ToString();
                trace.Damage(incoming,enemy,source?source.name:"",kind,before,hp);
            }
        }
        static Observation Parent(object target)
        {
            for(var node=top;node!=null;node=node.outer)
                if(ReferenceEquals(node.Target,target))return node;
            return null;
        }
        // Child hits can be triggered synchronously by damage callbacks. Split
        // the parent's interval at the boundary instead of counting the child twice.
        static Observation Push(Observation item)
        {
            item.before=item.Read();
            if(item.before<=0)return null;
            item.outer=top;item.same=Parent(item.Target);
            if(item.same!=null)
            {
                item.same.Deliver(item.before);
                item.same.before=-1;
            }
            top=item;
            return item;
        }
        static void BeforeHero(H __instance,GameObject __0,int __3,ref Observation __state)
        {
            try
            {
                var tr=getTrace?.Invoke();
                if(tr==null || !tr.CanDamage || !ReferenceEquals(tr.Owner?.hero,__instance) || __instance.playerData==null)return;
                // The object that dealt the hit can be a hazard or an unparented projectile.
                var enemy=__0?__0.GetComponentInParent<HealthManager>():null;
                __state=Push(new Observation{trace=tr,hero=__instance,data=__instance.playerData,
                    enemy=enemy,source=__0,hazard=__3,incoming=true,attributed=true});
            }
            catch(Exception){__state=null;}
        }
        static void BeforeDirect(HealthManager __instance,HitInstance __0,ref Observation __state)
            =>BeforeEnemy(__instance,__0,true,ref __state);
        static void BeforeExtra(HealthManager __instance,HitInstance __0,ref Observation __state)
            =>BeforeEnemy(__instance,__0,false,ref __state);
        static void BeforeEnemy(HealthManager victim,HitInstance hit,bool direct,ref Observation state)
        {
            try
            {
                var tr=getTrace?.Invoke();
                if(tr==null || !tr.CanDamage || !victim || victim.isDead)return;
                var hero=tr.Owner?.hero;
                if(!hero)return;
                // HealthManager forwards direct hits one level. ApplyExtraDamage
                // always subtracts from the receiving component itself.
                var pool=direct && victim.SendDamageTo?victim.SendDamageTo:victim;
                if(pool.isDead || pool.hp<=0)return;
                var source=hit.Source;
                bool mine=source && source.transform.IsChildOf(((Component)hero).transform);
                if(!mine && hit.IsHeroDamage)
                {
                    // Accept detached player-tagged effects, but never another knight.
                    var owner=source?source.GetComponentInParent<H>():null;
                    mine=!owner || ReferenceEquals(owner,hero);
                }
                if(!mine && Parent(pool)==null)return;
                state=Push(new Observation{trace=tr,hero=hero,enemy=pool,source=source,attack=hit.AttackType,attributed=mine});
            }
            catch(Exception){state=null;}
        }
        static void After(Observation __state)
        {
            if(__state==null || !ReferenceEquals(top,__state))return;
            top=__state.outer;
            try
            {
                int hp=__state.Read();
                if(__state.same!=null)__state.same.before=hp;
                __state.Deliver(hp);
            }
            catch(Exception){ /* An invalidated Unity object must not interrupt combat. */ }
        }
        // Runs if an original method or another patch throws. Do not consume the
        // exception or claim an HP change for an incomplete operation.
        static void Cleanup(Observation __state)
        {
            if(__state!=null && ReferenceEquals(top,__state))top=__state.outer;
        }
    }
}
