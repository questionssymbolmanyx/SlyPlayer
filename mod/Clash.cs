using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using H=Knight.HeroController;

namespace GodhomeSage
{
    // KIS routes a layer-16 child tagged Nail Attack to DamageHero.NailClash.
    // Leave enemy eligibility, parry events, hit stop and invulnerability to
    // that route. The damage FSM must remain on the immediate parent.
    internal sealed class ClashRig : IDisposable
    {
        const int ClashLayer=16;
        const string Nail="Nail Attack";
        readonly List<Vector2> path=new List<Vector2>(64);
        readonly List<Mirror> arts=new List<Mirror>(4);
        readonly List<Original> changed=new List<Original>(5);

        struct Original
        {
            internal GameObject obj;
            internal string tag;
            internal int layer;
        }
        sealed class Mirror
        {
            internal PolygonCollider2D source,parry;
            internal uint hash;
        }

        internal ClashRig(Transform attacks)
        {
            if(!attacks)return;
            try
            {
                // Slashes already have a separate path. KIS toggles it itself,
                // or HitShape keeps it up through both gaps between saw hits.
                foreach(var name in new[]{"Slash","AltSlash","UpSlash","DownSlash","WallSlash"})
                {
                    var existing=attacks.Find(name+"/Clash Tink");
                    if(existing)Bind(existing.gameObject);
                }
                foreach(var name in new[]{"Great Slash","Dash Slash",
                    "Cyclone Slash/Hits/Hit L","Cyclone Slash/Hits/Hit R"})
                {
                    var parent=attacks.Find(name);
                    if(!parent)continue;
                    var native=parent.Find("Clash Tink");
                    if(native){Bind(native.gameObject);continue;}
                    var source=parent.GetComponent<PolygonCollider2D>();
                    if(!source)continue;
                    var child=new GameObject("Sly Clash Tink");
                    try
                    {
                        child.SetActive(false);
                        child.transform.SetParent(parent,false);
                        child.layer=ClashLayer;child.tag=Nail;
                        var parry=child.AddComponent<PolygonCollider2D>();
                        parry.enabled=false;parry.isTrigger=true;
                        arts.Add(new Mirror{source=source,parry=parry});
                        child.SetActive(true);
                    }
                    catch{UnityEngine.Object.Destroy(child);throw;}
                }
            }
            catch{Dispose();throw;}
        }
        void Bind(GameObject obj)
        {
            if(obj.layer==ClashLayer && obj.CompareTag(Nail))return;
            changed.Add(new Original{obj=obj,layer=obj.layer,tag=obj.tag});
            obj.layer=ClashLayer;obj.tag=Nail;
        }
        internal void Sync(bool allow)
        {
            foreach(var item in arts)
            {
                var source=item.source;var target=item.parry;
                if(!target)continue;
                if(!allow || !source || !source.enabled || !source.gameObject.activeInHierarchy || source.pathCount==0)
                {
                    if(target.enabled)target.enabled=false;
                    continue;
                }
                // Read the final hit polygon after KIS and the art projection.
                // The child's local TRS is identity, even at parent scale.z=0.
                uint hash=source.GetShapeHash();
                if(target.enabled && item.hash==hash && target.offset==source.offset && target.pathCount==source.pathCount)continue;
                target.enabled=false;
                target.pathCount=source.pathCount;
                target.offset=source.offset;
                for(int i=0;i<source.pathCount;i++)
                {
                    path.Clear();
                    source.GetPath(i,path);
                    target.SetPath(i,path);
                }
                item.hash=hash;
                target.enabled=true;
            }
        }
        internal string LiveArt()
        {
            foreach(var item in arts)
                if(item.parry && item.parry.enabled && item.parry.gameObject.activeInHierarchy &&
                   item.source && item.source.enabled)return item.source.name;
            return null;
        }
        public void Dispose()
        {
            foreach(var item in arts)if(item.parry)
            {
                item.parry.enabled=false;
                item.parry.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.parry.gameObject);
            }
            arts.Clear();
            foreach(var item in changed)if(item.obj)
            {
                if(item.obj.layer==ClashLayer)item.obj.layer=item.layer;
                if(item.obj.CompareTag(Nail))item.obj.tag=item.tag;
            }
            changed.Clear();
        }
    }

    internal sealed partial class Player
    {
        ClashRig clashRig;
        NativeShapes nativeShapes;
        float lastSlyParry=-10;
        Skill parried;
        internal const float ClashProtection=.45f;
        double clashUntil;
        void ClearCounter(){parried=Skill.None;}
        bool GuardedClash=>parried!=Skill.None && parried==motor.skill && active!=null &&
            hero.parryInvulnTimer>0 && Time.time-lastSlyParry<=hero.INVUL_TIME_PARRY;
        // This edge is also used in the zero-timescale portion of a nail
        // clash. Never pass a captured press into the native attack buffer.
        void QueueJ()
        {
            int before=motor.queued;
            motor.Queue();
            Trace?.OnQueue(before);
        }
        internal bool FrozenClash(bool pressed,bool movement)
        {
            var s=hero.cState;
            if(!GuardedClash || !hero.acceptingInput || hero.controlReqlinquished ||
                s==null || s.isPaused || Interrupted(s))return false;
            if(movement)return false;
            if(pressed && !DropInput(true,true))
            {
                bufferedAttack(hero)=false;
                QueueJ();
            }
            return true;
        }
        // A spell may overwrite the same native timer. Keep only the unused
        // part of the last real clash, with no extension on switching skills.
        internal void KeepClashRemainder()
        {
            float rest=(float)(clashUntil-Time.timeAsDouble);
            if(rest>hero.parryInvulnTimer && rest>0 && !Lost(hero.cState))
                hero.parryInvulnTimer=rest;
        }
        internal void SyncClashPhysics()
        {
            if(!hero)return;
            if(clashRig==null)clashRig=new ClashRig(((Component)hero).transform.Find("Attacks"));
            if(nativeShapes==null)nativeShapes=new NativeShapes(hero,view.PivotY);
            bool allow=hero.isActiveAndEnabled && !Busy && !Lost(hero.cState);
            // The mirror needs the final projected path on the opening tick.
            nativeShapes.Sync(allow,hero.dashingDown);
            clashRig.Sync(allow);
        }
        internal void ResetClashes()
        {
            lastSlyParry=-10;clashUntil=0;ClearCounter();
            nativeShapes?.Dispose();nativeShapes=null;
            clashRig?.Dispose();clashRig=null;
        }
        internal void OnClash()
        {
            // KIS has already granted the native guard. Extend this instance
            // only. Repeated clashes refresh the window without stacking it.
            if(hero.parryInvulnTimer>0)
            {
                hero.parryInvulnTimer=Mathf.Max(hero.parryInvulnTimer,ClashProtection);
                clashUntil=Time.timeAsDouble+ClashProtection;
            }
            string art=clashRig?.LiveArt();
            bool managed=art!=null || (Busy && active!=null && active.blade!=Blade.Off);
            lastSlyParry=managed?Time.time:-10;
            ClearCounter();
            if(managed && Busy && motor.Responsive && hero.parryInvulnTimer>0)
                parried=motor.skill;
            Trace?.Clashed(art??(managed?active.blade.ToString():"Nail"),active?.Beat??0,hero.parryInvulnTimer,managed?motor.skill:Skill.None);
        }
        internal bool ProtectClash()
        {
            // The original callback calls CancelAttack after 100 ms. Sly
            // owns timed attack cleanup. Do not cut off a later saw pulse,
            // the next combo stage, or a native art that is still playing.
            return Time.time-lastSlyParry<=.25f && hero && !Lost(hero.cState) &&
                ((Busy && active!=null) || clashRig?.LiveArt()!=null);
        }
    }

    public sealed partial class Plugin
    {
        void InstallClashes()
        {
            hooks.Patch(AccessTools.Method(typeof(H),"NailParry"),postfix:Patch(nameof(ObserveClash)));
            hooks.Patch(AccessTools.Method(typeof(H),"NailParryRecover"),prefix:Patch(nameof(RecoverClash)));
            foreach(string name in new[]{"CancelParryInvuln","CycloneInvuln","QuakeInvuln"})
                hooks.Patch(AccessTools.Method(typeof(H),name),postfix:Patch(nameof(RetainClash)));
        }
        static void RetainClash(H __instance)=>Get(__instance)?.KeepClashRemainder();
        static void ObserveClash(H __instance)=>Get(__instance)?.OnClash();
        static bool RecoverClash(H __instance,ref float ___attack_cooldown)
        {
            if(Get(__instance)?.ProtectClash()!=true)return true;
            // Keep the native cooldown reset. Skip the cancellation
            // that would destroy a borrowed nail in the linked move.
            ___attack_cooldown=0f;
            return false;
        }
    }

    internal sealed partial class CombatTrace
    {
        double parryAt;
        Skill clashFrom;
        internal void Clashed(string attack,int beat,float guard,Skill from)
        {
            if(!Live)return;
            parryAt=simulation;
            clashFrom=from==Skill.First || from==Skill.Second?from:Skill.None;
            Emit("clash",attack,current,"parry","beat="+beat+"|guardMs="+Num(guard*1000));
        }
        // Observe ordinary follow-ups. Never force them or reset their forecast.
        void ClashOpening(Stage opening)
        {
            if(clashFrom==Skill.None || (clashFrom==Skill.First?opening!=Stage.Cut2A:opening!=Stage.Rise))return;
            float guard=Mathf.Max(0,h.parryInvulnTimer);
            Emit("clash_link",skill,current,guard>0?"normal_guard":"normal_expired",
                "from="+clashFrom+"|guardMs="+Num(guard*1000)+"|waitMs="+Num(simulation-parryAt));
            clashFrom=Skill.None;
        }
    }
}
