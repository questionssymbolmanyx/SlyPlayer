using System;
using GlobalEnums;
using UnityEngine;

namespace GodhomeSage
{
    // Sweep the hero body in the physics scene that owns it. No radar, scene
    // traversal, object list creation, player teleports or changes to hazards.
    internal sealed class RageHazards
    {
        readonly RaycastHit2D[] hits=new RaycastHit2D[64];
        readonly ContactFilter2D filter;
        readonly bool grip,checkMaggots;
        // Some map spikes use ENEMY or NON_HAZARD. Read their specific
        // collider names only on a cache miss, never a generic "hit" name.
        struct Hint {internal Collider2D source;internal bool spike;}
        readonly Hint[] hints=new Hint[64];

        internal RageHazards(bool grip=false,bool checkMaggots=false)
        {
            this.grip=grip;this.checkMaggots=grip || checkMaggots;
            var f=new ContactFilter2D{useTriggers=true};
            // Includes Hero Detector (13) for actual swimming volumes, Attack
            // (17) for floor spikes/coal, Enemy Attack (22) for crushers,
            // Projectiles (12) for lava falls and Interactive Object (19).
            f.SetLayerMask((1<<0)|(1<<4)|(1<<8)|(1<<12)|(1<<13)|(1<<16)|
                (1<<17)|(1<<19)|(1<<22)|(1<<23)|(1<<24)|(1<<25)|(1<<28));
            // Grip can now use scenery on any layer. Include trigger
            // overlays on the same set of layers when checking the face.
            if(grip)f.SetLayerMask(Physics2D.AllLayers);
            filter=f;
        }

        bool NamedSpike(Collider2D c)
        {
            int index=(c.GetInstanceID()>>1)&(hints.Length-1);
            if(ReferenceEquals(hints[index].source,c))return hints[index].spike;
            string name=c.name;
            bool spike=name.IndexOf("Spike Collider",StringComparison.OrdinalIgnoreCase)>=0 ||
                       name.StartsWith("Pilgrim Trap Spike",StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("Bone Spikes",StringComparison.OrdinalIgnoreCase);
            hints[index]=new Hint{source=c,spike=spike};
            return spike;
        }

        static string WaterKind(GameObject g)
        {
            // Multiple biome scripts are attached to the same SurfaceWaterRegion
            // in Greymoor. Component presence alone does not imply maggots.
            if(g.TryGetComponent<MaggotRegion>(out var mag) && mag.isActiveAndEnabled &&
               GameManager.UnsafeInstance && GameManager.UnsafeInstance.IsGameplayScene() && mag.IsActive)
                return "maggot";
            return "water";
        }

        string Identify(Collider2D c)
        {
            var g=c.gameObject;
            if(g.TryGetComponent<SurfaceWaterRegion>(out var water))
                return water.isActiveAndEnabled?WaterKind(g):null;
            if(g.CompareTag("Water Surface"))return WaterKind(g);
            if(g.TryGetComponent<WaterfallRegion>(out var fall) && fall.isActiveAndEnabled)return "water";
            if(g.TryGetComponent<SilkAcidRegion>(out var silk) && silk.isActiveAndEnabled)return "acid";
            if(g.TryGetComponent<LavaBox>(out var lava) && lava.isActiveAndEnabled)return "lava";
            if(checkMaggots && g.TryGetComponent<MaggotRegion>(out var mag) && mag.isActiveAndEnabled &&
               GameManager.UnsafeInstance && GameManager.UnsafeInstance.IsGameplayScene() && mag.IsActive)return "maggot";
            // Enemy melee hitboxes share layers with scene traps. Match actual
            // damage categories, not arbitrary triggers or all red hitboxes.
            if(!DamageHero.TryGet(g,out var damage) || !damage || !damage.isActiveAndEnabled)return null;
            if(c.GetComponentInParent<HealthManager>())return null;
            switch(damage.hazardType)
            {
                case HazardType.SPIKES:case HazardType.COAL_SPIKES:return "spikes";
                case HazardType.ACID:return "acid";
                case HazardType.LAVA:return "lava";
                case HazardType.PIT:case HazardType.RESPAWN_PIT:case HazardType.SINK:return "pit";
                case HazardType.COAL:return "coal";
                case HazardType.STEAM:return "steam";
                case HazardType.ZAP:return "zap";
                case HazardType.NON_HAZARD:case HazardType.ENEMY:
                    if((grip || g.layer==17 || g.layer==19) && NamedSpike(c))return "spikes";
                    if(grip && damage.damageDealt>0 && !c.attachedRigidbody)return "trap";
                    break;
            }
            return null;
        }

        static bool Leaving(BoxCollider2D box,Collider2D obstacle,Vector2 center,Vector2 unit)
        {
            // A cast starting overlapped can report a normal opposite the cast,
            // regardless of actual geometry. Let the player move out or along
            // the boundary, but do not let this contact hide a second hazard.
            Vector2 toSurface=obstacle.ClosestPoint(center)-center;
            if(toSurface.sqrMagnitude>.000001f)return Vector2.Dot(unit,toSurface)<=0;
            var gap=box.Distance(obstacle);
            if(gap.isValid && gap.normal.sqrMagnitude>.1f)return Vector2.Dot(unit,gap.normal)>=0;
            return Vector2.Dot(unit,center-(Vector2)obstacle.bounds.center)>=0;
        }

        internal float Clearance(PhysicsScene2D world,BoxCollider2D box,Vector2 dir,float maxDistance,out string kind)
            =>ClearanceFrom(world,box,Vector2.zero,dir,maxDistance,out kind);
        internal float ClearanceFrom(PhysicsScene2D world,BoxCollider2D box,Vector2 offset,Vector2 dir,float maxDistance,out string kind)
        {
            kind=null;
            if(maxDistance<=0 || dir.sqrMagnitude<.000001f || !box || !box.enabled)return Mathf.Max(0,maxDistance);
            var bounds=box.bounds;
            Vector2 center=(Vector2)bounds.center+offset,size=bounds.size,unit=dir.normalized;
            float nearest=maxDistance;
            var root=box.transform;
            int n=world.BoxCast(center,size,0f,unit,maxDistance,filter,hits);
            for(int i=0;i<n;i++)
            {
                float d=hits[i].distance;
                if(d>nearest)continue;
                var c=hits[i].collider;
                if(!c || c==box || c.transform.IsChildOf(root))continue;
                string label=Identify(c);
                if(label==null || (d<=.0001f && offset==Vector2.zero && Leaving(box,c,center,unit)))continue;
                nearest=Mathf.Max(0,d);
                kind=label;
                if(nearest==0)break;
            }
            return nearest;
        }
    }
}
