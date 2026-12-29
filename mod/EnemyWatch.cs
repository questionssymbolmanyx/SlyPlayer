using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GodhomeSage
{
    // Snapshots have no Unity object references. All queries and component reads
    // are confined to the caller's physics scene and the game thread.
    internal struct EnemySample
    {
        internal int uid,hp,colliderId;
        internal string name,state;
        internal bool targeted,visible;
        internal float x,y,dx,dy,gap,extent;
    }

    internal sealed class EnemyWatch
    {
        const int MaxTracked=8;
        readonly Collider2D[] bodies=new Collider2D[96];
        readonly RaycastHit2D[] walls=new RaycastHit2D[1];
        readonly ContactFilter2D enemies=Filter(11,true),terrainOnly=Filter(8,false);
        readonly Candidate[] top=new Candidate[MaxTracked];
        readonly Metadata[] cache=new Metadata[MaxTracked*2];
        readonly List<PlayMakerFSM> controllers=new List<PlayMakerFSM>(12);
        int scan;

        struct Candidate
        {
            internal HealthManager owner;
            internal Bounds bounds;
            internal int uid,colliderId;
            internal bool targeted;
            internal float distance2;
            internal bool Before(Candidate other)
            {
                if(targeted!=other.targeted)return targeted;
                if(distance2!=other.distance2)return distance2<other.distance2;
                return uid!=other.uid?uid<other.uid:colliderId<other.colliderId;
            }
        }

        struct Metadata
        {
            internal HealthManager owner;
            internal string name,clip,animation;
            internal int last,refresh;
            internal PlayMakerFSM fsm;
            internal tk2dSpriteAnimator animator;
        }

        static ContactFilter2D Filter(int layer,bool triggers)
        {
            var filter=new ContactFilter2D{useTriggers=triggers};
            filter.SetLayerMask(1<<layer);
            return filter;
        }

        internal void Reset()
        {
            Array.Clear(cache,0,cache.Length);
            Array.Clear(top,0,top.Length);
            Array.Clear(bodies,0,bodies.Length);
            Array.Clear(walls,0,walls.Length);
            controllers.Clear();
            scan=0;
        }

        // A HealthManager may own several overlapping hurtboxes. Keep the nearest
        // centre and use the collider ID to resolve ties independent of query order.
        int Insert(Candidate item,int count,int limit)
        {
            for(int i=0;i<count;i++)
            {
                if(top[i].uid!=item.uid)continue;
                if(!item.Before(top[i]))return count;
                for(int j=i+1;j<count;j++)top[j-1]=top[j];
                count--;
                break;
            }
            if(count==limit && !item.Before(top[count-1]))return count;
            if(count<limit)count++;
            int at=count-1;
            while(at>0 && item.Before(top[at-1])){top[at]=top[at-1];at--;}
            top[at]=item;
            return count;
        }

        static int Priority(string name)
        {
            const StringComparison mode=StringComparison.OrdinalIgnoreCase;
            if(string.IsNullOrEmpty(name))return 0;
            if(name.Equals("Control",mode))return 5;
            if(name.Equals("Boss Control",mode) || name.Equals("Enemy Control",mode))return 4;
            if(name.Equals("Combat",mode) || name.Equals("Behaviour",mode) ||
               name.Equals("Behavior",mode) || name.Equals("AI",mode))return 3;
            if(name.EndsWith(" Control",mode))return 2;
            return 0;
        }

        // Prefer the owner's main combat controller. Auxiliary FSMs for particles,
        // audio and damage are not reliable indicators of an upcoming attack.
        void FindController(ref Metadata slot)
        {
            slot.refresh=scan+20;
            slot.fsm=null;
            slot.animator=slot.owner.GetComponent<tk2dSpriteAnimator>();
            slot.owner.GetComponents(controllers);
            int best=0;
            for(int i=0;i<controllers.Count;i++)
            {
                var fsm=controllers[i];
                if(!fsm || !fsm.isActiveAndEnabled)continue;
                int rank;
                try{rank=Priority(fsm.FsmName);}
                catch(NullReferenceException){continue;}
                if(rank>best){slot.fsm=fsm;best=rank;}
                if(best==5)break;
            }
            controllers.Clear();
        }

        string ReadState(ref Metadata slot)
        {
            if(slot.refresh<=scan)FindController(ref slot);
            if(slot.fsm && slot.fsm.isActiveAndEnabled)
            {
                var current=slot.fsm.ActiveStateName;
                if(!string.IsNullOrEmpty(current))return current;
            }
            if(slot.animator && slot.animator.isActiveAndEnabled)
            {
                var clip=slot.animator.CurrentClip;
                if(clip!=null && !string.IsNullOrEmpty(clip.name))
                {
                    if(slot.clip!=clip.name)
                    {
                        slot.clip=clip.name;
                        slot.animation="anim:"+slot.clip;
                    }
                    return slot.animation;
                }
            }
            return "";
        }

        void Describe(ref EnemySample sample,HealthManager owner,bool state)
        {
            int index=0;
            for(int i=0;i<cache.Length;i++)
            {
                if(ReferenceEquals(cache[i].owner,owner)){index=i;break;}
                if(cache[i].last<cache[index].last)index=i;
            }
            ref Metadata slot=ref cache[index];
            if(!ReferenceEquals(slot.owner,owner) || slot.last<scan-1)
                slot=new Metadata{owner=owner,name=owner.name};
            slot.last=scan;
            sample.name=slot.name;
            sample.state="";
            if(!state)return;
            try{sample.state=ReadState(ref slot);}
            catch(Exception)
            {
                // A pooled actor may be changing FSMs during the sample. Its
                // geometry and HP are still useful without a state annotation.
                slot.fsm=null;slot.animator=null;slot.refresh=scan+20;
                controllers.Clear();
            }
        }

        internal void Scan(Player p,float radius,int limit,bool state,bool terrain,Action<EnemySample> deliver)
        {
            if(p==null || !p.rb || !p.TraceBox || !p.TraceBox.enabled || deliver==null ||
                limit<=0 || !(radius>0) || float.IsInfinity(radius))return;
            var world=p.rb.gameObject.scene.GetPhysicsScene2D();
            if(!world.IsValid())return;
            if(scan>=int.MaxValue-32)Reset();
            scan++;
            limit=Math.Min(MaxTracked,limit);
            var player=p.TraceBox.bounds;
            Vector2 origin=player.center;
            var root=p.rb.transform;
            var hero=p.hero?p.hero.transform:null;
            var selected=p.TraceVictim;
            int count=0;
            int found=world.OverlapCircle(origin,radius,enemies,bodies);
            for(int i=0;i<found;i++)
            {
                var collider=bodies[i];bodies[i]=null;
                if(!collider || !collider.enabled || !collider.gameObject.activeInHierarchy)continue;
                var transform=collider.transform;
                if(transform.IsChildOf(root) || (hero && hero!=root && transform.IsChildOf(hero)))continue;
                var hp=collider.GetComponentInParent<HealthManager>();
                if(!hp || !hp.isActiveAndEnabled || hp.isDead || hp.hp<=0)continue;
                var bounds=collider.bounds;
                var delta=(Vector2)bounds.center-origin;
                count=Insert(new Candidate{owner=hp,bounds=bounds,uid=hp.GetInstanceID(),
                    colliderId=collider.GetInstanceID(),targeted=hp==selected,distance2=delta.sqrMagnitude},count,limit);
            }
            for(int i=0;i<count;i++)
            {
                var c=top[i];top[i]=default;
                if(!c.owner)continue;
                Vector2 centre=c.bounds.center,delta=centre-origin;
                Vector2 combined=player.extents+c.bounds.extents;
                float ax=Math.Abs(delta.x),ay=Math.Abs(delta.y);
                float gx=Math.Max(0,ax-combined.x),gy=Math.Max(0,ay-combined.y);
                float gap=(float)Math.Sqrt(gx*gx+gy*gy);
                float distance=(float)Math.Sqrt(c.distance2);
                float extent=distance>1e-5f?(ax*combined.x+ay*combined.y)/distance:Math.Max(combined.x,combined.y);
                var sample=new EnemySample{uid=c.uid,hp=c.owner.hp,colliderId=c.colliderId,targeted=c.targeted,
                    x=centre.x,y=centre.y,dx=delta.x,dy=delta.y,gap=gap,extent=extent,
                    visible=!terrain || world.Linecast(origin,centre,terrainOnly,walls)==0};
                Describe(ref sample,c.owner,state);
                deliver(sample);
            }
        }
    }
}
