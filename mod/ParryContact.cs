using System;
using System.Collections.Generic;
using GlobalEnums;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace GodhomeSage
{
    public sealed partial class Plugin
    {
        // Only follow the wounder's own success/cancel transition. At the
        // later TakeQuickDamage call KIS has already lost the attacker.
        static string WounderExit(FsmState state)
        {
            if(state==null || state.Transitions==null)return null;
            bool hit=state.Name=="Hit",start=state.Name=="Start Hit?",collide=state.Name=="Collide To Multihit";
            if(!hit && !start && !collide)return null;
            string exit=null;
            foreach(var t in state.Transitions)
            {
                if(t==null || string.IsNullOrEmpty(t.ToState))continue;
                // Direct recovery skips the duplicate PARRIED message
                // that KIS treats as a shield hit against the player.
                if(hit && t.EventName=="PARRIED" && t.ToState=="Parried Recover")return "PARRIED";
                if(t.EventName=="CROSS STITCH" && (t.ToState=="Cross Stitch Parry" || t.ToState=="Cross Stitch"))
                    exit="CROSS STITCH";
                if(exit==null && t.EventName=="CANCEL" && ((start && t.ToState=="Idle") ||
                    (collide && t.ToState=="Collide Cancel")))exit="CANCEL";
            }
            return exit;
        }
        internal static bool WounderHit(Fsm fsm)
            =>fsm!=null && WounderExit(fsm.GetState("Hit"))!=null;
        static bool GuardWounder(FsmStateAction action)
        {
            var p=instance?.player;
            if(p==null || !instance.selected || !p.GuardPending)return false;
            var state=action.State;
            var exit=WounderExit(state);
            if(exit==null || (state.Name=="Start Hit?" && exit=="CANCEL" &&
                action.Fsm.Name!="Multihitter" && action.Fsm.Name!="Multi Hitter"))return false;
            if(action.Fsm.Variables?.FindFsmBool("Hazard Hit")?.Value==true)return false;
            if(!Intercept(p,action.Owner,(int)HazardType.ENEMY,"wounder"))return false;
            action.Fsm.Event(exit);
            return true;
        }
        static bool BeforeWounderFlag(GetHeroCState __instance)
        {
            if(__instance.VariableName?.Value!="parrying" || __instance.State?.Name!="Hit")return true;
            try{return !GuardWounder(__instance);}
            catch(Exception ex){instance?.ParryWarning(ex);return true;}
        }
        static bool BeforeWounder(CanHeroTakeDamage __instance)
        {
            try
            {
                if(!GuardWounder(__instance))return true;
                __instance.Finish();
                return false;
            }
            catch(Exception ex){instance?.ParryWarning(ex);return true;}
        }
    }

    // Both rectangles use the native HeroBox as their starting point. In KIS
    // left is local -X. FaceRight mirrors the entire HeroBox through the root.
    internal struct GuardGeometry
    {
        internal const float HurtWidthScale=1.45f,HurtHeightScale=.965f;
        internal const float GuardWidthScale=3.07f,GuardHeightScale=1.43f;
        Vector2 nativeSize,nativeOffset;
        bool applied;
        internal Vector2 HurtSize=>new Vector2(nativeSize.x*HurtWidthScale,nativeSize.y*HurtHeightScale);
        internal BodyMark Mark {get;private set;}
        internal Vector2 HurtOffset=>nativeOffset+BodyAnchor.Offset(Mark);
        internal Vector2 GuardSize=>new Vector2(nativeSize.x*GuardWidthScale,nativeSize.y*GuardHeightScale);
        internal Vector2 GuardOffset=>nativeOffset+new Vector2(.025f,.010f);

        // Focus, Slug and other controllers may replace any subset of the
        // four fields. Preserve their values on reapplication and on unload.
        static Vector2 Recover(Vector2 current,Vector2 ours,Vector2 original)
        {
            if(Mathf.Approximately(current.x,ours.x))current.x=original.x;
            if(Mathf.Approximately(current.y,ours.y))current.y=original.y;
            return current;
        }
        internal void Native(ref Vector2 size,ref Vector2 offset)
        {
            if(!applied)return;
            size=Recover(size,HurtSize,nativeSize);
            offset=Recover(offset,HurtOffset,nativeOffset);
        }
        internal bool Update(Vector2 size,Vector2 offset,BodyMark next=BodyMark.Stand)
        {
            if(applied && Mark==next && size==HurtSize && offset==HurtOffset)return false;
            // Strip our PREVIOUS pose before adopting the next one. The
            // guard must never inherit an attack shift, even on a partial
            // native rewrite (Slug, Focus or scene restore).
            Native(ref size,ref offset);
            nativeSize=size;nativeOffset=offset;applied=true;
            Mark=size.y<.85f?BodyMark.Stand:next;
            return true;
        }
    }

    internal sealed partial class Player
    {
        readonly Collider2D[] guardContacts=new Collider2D[32];
        readonly List<PlayMakerFSM> guardMachines=new List<PlayMakerFSM>(4);
        readonly ContactFilter2D guardFilter=new ContactFilter2D{useTriggers=true};
        Collider2D guardBox;
        BoxCollider2D hurtTrigger;
        GuardGeometry contactGeometry;
        float nextHurtLookup;
        Vector2 HurtScaleApplied=>hurtTrigger && hurtTrigger.size==contactGeometry.HurtSize?
            new Vector2(GuardGeometry.HurtWidthScale,GuardGeometry.HurtHeightScale):Vector2.one;
        double sampledAt=-1;
        internal bool GuardPending=>guard==GuardPose.Ready || guard==GuardPose.Contact ||
            Returning || ReturnSeam || GuardTail || watchGuard || recoveryI.Pending || bladeI.Pending || Input.GetKeyDown(KeyCode.I);

        static bool ContainsGuardTerm(string name,string term)
            =>name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        static bool IsGrapple(string name)=>!string.IsNullOrEmpty(name) &&
            (ContainsGuardTerm(name,"Grab") || ContainsGuardTerm(name,"Throw Hero") ||
             ContainsGuardTerm(name,"Hero Throw") || ContainsGuardTerm(name,"Hornet Caught") ||
             ContainsGuardTerm(name,"Stab Thru"));
        static bool TrapPart(string name)
            =>ContainsGuardTerm(name,"Spike Collider") || ContainsGuardTerm(name,"Pilgrim Trap Spike") ||
              ContainsGuardTerm(name,"Bone Spikes") || ContainsGuardTerm(name,"Spike Floor") ||
              ContainsGuardTerm(name,"Floor Spikes") || ContainsGuardTerm(name,"Centipede Trap") ||
              ContainsGuardTerm(name,"Sand Centipede Hero Damager") || ContainsGuardTerm(name,"Coral Crust Tree") ||
              ContainsGuardTerm(name,"Lift Damage") || ContainsGuardTerm(name,"Lift Damager") ||
              ContainsGuardTerm(name,"Spike Trap") || ContainsGuardTerm(name,"Saw Trap") ||
              ContainsGuardTerm(name,"Lava Fall") || ContainsGuardTerm(name,"Lava Pool") ||
              ContainsGuardTerm(name,"Steam Vent") || ContainsGuardTerm(name,"Acid Pool") ||
              ContainsGuardTerm(name,"Hero Crusher") || ContainsGuardTerm(name,"Hero Burner") ||
              ContainsGuardTerm(name,"Zap Hazard Collider") || ContainsGuardTerm(name,"Closing Damager") ||
              ContainsGuardTerm(name,"Steam Damage") || ContainsGuardTerm(name,"Coal Region") ||
              ContainsGuardTerm(name,"terrain collider lift") || ContainsGuardTerm(name,"Drop Plat Control") ||
              ContainsGuardTerm(name,"cave_in") || ContainsGuardTerm(name,"Fall Hazard Collider");

        // A boss may also have a throw. Inspect the current state of its
        // active machine, never every state in the boss's move list.
        bool GrabInProgress(GameObject go)
        {
            go.GetComponents(guardMachines);
            foreach(var f in guardMachines)
            {
                if(!f || !f.isActiveAndEnabled)continue;
                if(IsGrapple(f.ActiveStateName))return true;
                var actions=f.Fsm?.ActiveState?.Actions;
                if(actions==null)continue;
                foreach(var a in actions)
                    if(a is CanHeroBeGrabbed || a is CanHeroBeGrabbedV2)return true;
            }
            return false;
        }
        string GuardExclusion(GameObject source,int kind,out Transform owner)
        {
            owner=null;
            var root=source.transform;
            if(root.IsChildOf(hero.transform) || source.layer==9)return "self";
            if(source.TryGetComponent<DamageHero>(out var hit) &&
               (hit.damagePropertyFlags&DamagePropertyFlags.Self)!=0)return "self";
            var bullet=source.GetComponentInParent<EnemyBullet>();
            if(bullet && bullet.heroBullet)return "self";
            if(source.GetComponentInParent<GrabTrigger>())return "grab";
            if(source.layer==8 || source.layer==25 || source.GetComponentInParent<BasicSpikes>() ||
               source.GetComponentInParent<CogMultiHitter>() || source.GetComponentInParent<HazardRespawnTrigger>() ||
               source.GetComponentInParent<SplineBladeTrap>() || source.GetComponentInParent<SpikeCogFall>() ||
               source.GetComponentInParent<LavaBox>() || source.GetComponentInParent<SilkAcidRegion>() ||
               source.GetComponentInParent<SurfaceWaterRegion>() || source.GetComponentInParent<WaterfallRegion>() ||
               source.GetComponentInParent<MaggotRegion>())return "terrain";

            for(var t=root;t;t=t.parent)
            {
                var name=t.name;
                if(TrapPart(name))return "terrain";
                if(IsGrapple(name) || GrabInProgress(t.gameObject))return "grab";
                if(t.TryGetComponent<HealthManager>(out _))break;
            }
            var hazard=(HazardType)kind;
            if(hazard==HazardType.PIT || hazard==HazardType.RESPAWN_PIT || hazard==HazardType.SINK)
                return "terrain";
            owner=FindRival(source);
            if(owner && owner.IsChildOf(hero.transform))return "self";
            // Don't require a melee clash flag, an attached HP component,
            // or the ENEMY code on a projectile or elemental attack.
            if(owner || bullet || source.GetComponentInParent<PaintBullet>() ||
               source.GetComponentInParent<FireballProjectile>() || source.GetComponentInParent<SimpleProjectile>() ||
               source.GetComponentInParent<HealthManager>())return null;
            if(hazard==HazardType.ENEMY || hazard==HazardType.EXPLOSION)return null;
            if(hazard!=HazardType.NON_HAZARD)return "terrain";
            if(source.layer==11 || source.layer==12 || source.layer==22 ||
               (source.layer==17 && source.GetComponentInParent<Rigidbody2D>()))return null;
            return "terrain";
        }

        // KIS registers the child HeroBox for contact and particle hits.
        // Never resize the root collider used by movement and terrain probes.
        void SyncHurtbox()=>SyncHurtbox(contactGeometry.Mark);
        void SyncHurtbox(BodyMark mark)
        {
            if(!guardBox)
            {
                if(Time.unscaledTime<nextHurtLookup)return;
                nextHurtLookup=Time.unscaledTime+.25f;
                var sensor=hero.GetComponentInChildren<Knight.HeroBox>(true);
                if(!sensor)return;
                guardBox=sensor.GetComponent<Collider2D>();
                var trigger=guardBox as BoxCollider2D;
                if(!trigger || trigger==box || trigger.transform==hero.transform || !trigger.isTrigger)return;
                hurtTrigger=trigger;
                contactGeometry=default;
            }
            if(!hurtTrigger)return;
            var size=hurtTrigger.size;
            var offset=hurtTrigger.offset;
            if(!contactGeometry.Update(size,offset,mark))return;
            if(size!=contactGeometry.HurtSize)hurtTrigger.size=contactGeometry.HurtSize;
            if(offset!=contactGeometry.HurtOffset)hurtTrigger.offset=contactGeometry.HurtOffset;
        }
        void ReleaseHurtbox()
        {
            if(hurtTrigger)
            {
                var size=hurtTrigger.size;
                var offset=hurtTrigger.offset;
                contactGeometry.Native(ref size,ref offset);
                if(size!=hurtTrigger.size)hurtTrigger.size=size;
                if(offset!=hurtTrigger.offset)hurtTrigger.offset=offset;
            }
            contactGeometry=default;
            hurtTrigger=null;
            guardBox=null;
        }

        // Stance and re-guard both use the wider probe, independent of
        // the hurt trigger's forward offset. The root is never resized.
        void ProbeGuard()
        {
            if(Knight.HeroBox.inactive || Time.timeScale<.01f || sampledAt==Time.fixedTimeAsDouble)return;
            if(guard==GuardPose.Ready)
            {
                if(Time.timeAsDouble-guardAt>=StanceDuration)return;
            }
            else if(!watchGuard || ReturnSeam || BetweenCounters)return;
            sampledAt=Time.fixedTimeAsDouble;
            SyncHurtbox();
            var sensor=guardBox?guardBox:box;
            if(!sensor || !sensor.isActiveAndEnabled || !CanParryContact())return;
            Vector2 center,size;
            if(hurtTrigger)
            {
                var t=hurtTrigger.transform;
                center=t.TransformPoint(contactGeometry.GuardOffset);
                var scale=t.lossyScale;
                size=contactGeometry.GuardSize;
                size.x*=Math.Abs(scale.x);size.y*=Math.Abs(scale.y);
            }
            else
            {
                var b=sensor.bounds;
                center=b.center;
                size=new Vector2(b.size.x*GuardGeometry.GuardWidthScale,b.size.y*GuardGeometry.GuardHeightScale);
            }
            if(size.x<=0 || size.y<=0)return;
            int count=World.OverlapBox(center,size,0f,guardFilter,guardContacts);
            try
            {
                for(int i=0;i<count && (guard==GuardPose.Ready || watchGuard);i++)
                {
                    var c=guardContacts[i];
                    if(!c || c==sensor || !c.isActiveAndEnabled || c.transform.IsChildOf(hero.transform))continue;
                    var obj=c.gameObject;
                    bool ignored=guardBox && (Physics2D.GetIgnoreLayerCollision(guardBox.gameObject.layer,obj.layer) ||
                       Physics2D.GetIgnoreCollision(guardBox,c));
                    if(!ignored && obj.TryGetComponent<DamageHero>(out var attack) && attack.isActiveAndEnabled &&
                       attack.CanCauseDamage && (attack.damageDealt>0 || attack.forceParry))
                    {
                        GuardHit(obj,(int)attack.hazardType,"probe",c);
                        continue;
                    }
                    obj.GetComponents(guardMachines);
                    int kind=-1;
                    string route=null;
                    foreach(var f in guardMachines)
                    {
                        if(!f || !f.isActiveAndEnabled)continue;
                        if(!ignored && f.FsmName=="damages_hero" && FSMUtility.GetInt(f,"damageDealt")>0)
                        {
                            kind=FSMUtility.GetInt(f,"hazardType");route="legacy";break;
                        }
                        if(f.ActiveStateName=="Idle" && Plugin.WounderHit(f.Fsm) &&
                           f.FsmVariables?.FindFsmBool("Hazard Hit")?.Value!=true)
                        {
                            kind=(int)HazardType.ENEMY;route="probe_multi";break;
                        }
                    }
                    if(route!=null)GuardHit(obj,kind,route,c);
                }
            }
            finally
            {
                Array.Clear(guardContacts,0,count);
                guardMachines.Clear();
            }
        }
    }
}
