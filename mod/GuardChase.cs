using System;
using UnityEngine;

namespace GodhomeSage
{
    // Only a single exposed health pool can stand in for an unknown shooter.
    // Count the pool, not the number of hurtboxes a boss uses on this frame.
    internal struct GuardTarget
    {
        internal const float Budget=14f,Search=Budget+5f;
        int closest,firstPool;
        float distance;
        internal bool Multiple {get;private set;}
        internal bool Consider(int pool,int collider,float d2)
        {
            if(firstPool==0)firstPool=pool;
            if(firstPool!=pool)Multiple=true;
            if(closest!=0 && (d2>distance || (d2==distance && collider>=closest)))return false;
            closest=collider;distance=d2;
            return true;
        }
        internal static bool Melee(Vector2 gap)
            =>gap.sqrMagnitude<=5.8f*5.8f || (gap.y<=2f && gap.sqrMagnitude<=8.3f*8.3f);
        internal static Vector2 Offset(Vector2 edge)
            =>new Vector2(Math.Sign(edge.x)*Math.Max(0,Math.Abs(edge.x)-3.65f),
                          Math.Sign(edge.y)*Math.Max(0,Math.Abs(edge.y)-2.15f));
        internal static bool InGreatArc(Vector2 d,int face)
        {
            // Same concave path and mirrored local X as ProjectBlade.
            return HitShape.ContainsEdge(ArtFrame.Great,-face*d.x,d.y);
        }
    }

    internal sealed partial class Player
    {
        // Travel is the last part of Contact. No Take Control, attack trigger
        // or damage until the hero has actually moved and stopped.
        const float ChaseSpeed=48f,ChaseBudget=GuardTarget.Budget,ChaseLimit=.34f;
        const float StrikeLead=.128f;
        bool chasing,groundDeparture,replacedBody;
        readonly RageHazards chaseHazards=new RageHazards(checkMaggots:true);
        Collider2D chaseBody;
        HealthManager chaseOwner;
        int chaseId;
        double chaseAt;
        float travelled,stuckTime;
        Vector2 chaseStart,lastPosition,chaseDirection,lastCenter,trackedSpeed;
        string chaseStop;
        readonly RaycastHit2D[] chaseWalls=new RaycastHit2D[12];
        static ContactFilter2D ChaseSolids()
        {
            var f=new ContactFilter2D{useTriggers=false};
            f.SetLayerMask((1<<8)|(1<<25));
            return f;
        }
        readonly ContactFilter2D chaseSolids=ChaseSolids();

        static bool ReachedByGreat(Collider2D c,Vector2 pivot,int face,Vector2 lead)
        {
            Vector2 from=pivot-lead;
            return GuardTarget.InGreatArc(c.ClosestPoint(from)-from,face) ||
                GuardTarget.InGreatArc(c.ClosestPoint(from+new Vector2(face*3.6f,1.4f))-from,face);
        }
        static bool LiveCounterPool(HealthManager pool)
            =>pool && pool.isActiveAndEnabled && !pool.isDead && pool.hp>0;
        Collider2D FindCounterBody(HealthManager pool,Vector2 mid,out bool ambiguous)
        {
            int n=World.OverlapCircle(mid,pool?24f:GuardTarget.Search,enemies,nearby);
            Collider2D best=null;
            var pick=new GuardTarget();
            for(int i=0;i<n;i++)
            {
                var c=nearby[i];nearby[i]=null;
                if(!c || c.transform.IsChildOf(hero.transform))continue;
                var h=c.GetComponentInParent<HealthManager>();
                if(!Alive(h,c) || h.name=="Pierce Dmg Receiver")continue;
                var hp=PoolOf(h);
                if(!LiveCounterPool(hp) || (pool && hp!=pool) || hp.transform.IsChildOf(hero.transform))continue;
                if(h.IsInvincible || hp.IsInvincible)continue;
                if(!pool && (c.GetComponentInParent<EnemyBullet>() ||
                    c.GetComponentInParent<SimpleProjectile>() || c.GetComponentInParent<FireballProjectile>() ||
                    c.GetComponentInParent<PaintBullet>()))continue;
                var rim=c.ClosestPoint(mid);
                if(!Sight(mid,rim))continue;
                if(pick.Consider(hp.GetInstanceID(),c.GetInstanceID(),(rim-mid).sqrMagnitude))best=c;
            }
            ambiguous=!pool && (pick.Multiple || n==nearby.Length);
            return best;
        }
        static Vector2 ChaseLead(Vector2 speed)=>Vector2.ClampMagnitude(speed*StrikeLead,1.25f);
        static Vector2 ChaseOffset(Collider2D c,Vector2 pivot,Vector2 lead)
        {
            // Aim for the near edge, not the boss pivot. Straight up/down
            // stays vertical. Never push away to force a minimum distance.
            return GuardTarget.Offset(c.ClosestPoint(pivot-lead)+lead-pivot);
        }
        string ChaseRisk(Vector2 offset)
        {
            float dist=offset.magnitude;
            if(dist<.001f)return null;
            var b=box.bounds;
            Vector2 mid=b.center,dir=offset/dist;
            // Inset slightly so a parallel floor is not a wall. Sweep the
            // real footprint against triggers as well as the solid shell.
            if(World.BoxCast(mid,(Vector2)b.size*.92f,0,dir,dist+.08f,chaseSolids,chaseWalls)>0)
                return "wall";
            chaseHazards.Clearance(World,box,dir,dist+.10f,out string risk);
            if(risk!=null)return risk;
            // Look down only to the first solid floor. Don't reject a safe
            // platform just because a hazard is underneath it.
            float drop=groundDeparture?Mathf.Max(1.5f,rb.position.y-chaseStart.y+offset.y+1.6f):2f;
            Vector2 feet=mid+offset+Vector2.down*(b.extents.y-.07f);
            int count=World.BoxCast(feet,new Vector2(b.size.x*.78f,.06f),0,Vector2.down,
                                    drop,chaseSolids,chaseWalls);
            for(int i=0;i<count;i++)drop=Mathf.Min(drop,chaseWalls[i].distance);
            chaseHazards.ClearanceFrom(World,box,offset,Vector2.down,Mathf.Max(.04f,drop-.04f),out risk);
            if(risk!=null)return risk;
            return groundDeparture && count==0?"ledge":null;
        }
        bool BeginChase()
        {
            // A detached damager often has no health component. Resolve at
            // the end of the clash, before deciding whether travel is needed.
            // An expired known owner must never redirect to another enemy.
            if(!box || !box.enabled)return false;
            var owner=rival?PoolOf(rival.GetComponentInParent<HealthManager>(true)):null;
            if((!ReferenceEquals(rival,null) && !rival) || (!ReferenceEquals(owner,null) && !LiveCounterPool(owner)))
            {
                Trace?.GuardLock(guardId,chainNumber,0,"expired",Vector2.zero);
                rival=null;return false;
            }
            Vector2 mid=box.bounds.center;
            var c=FindCounterBody(owner,mid,out bool ambiguous);
            if(!c)
            {
                Trace?.GuardLock(guardId,chainNumber,0,owner?"hidden":"empty",Vector2.zero);
                rival=null;return false;
            }
            var receiver=c.GetComponentInParent<HealthManager>();
            int id=receiver.GetInstanceID();
            Vector2 centers=c.bounds.center-box.bounds.center;
            Vector2 pivot=rb.position+Vector2.up*view.PivotY;
            int face=Mathf.Abs(centers.x)<.05f?guardFace:centers.x>0?1:-1;
            trackedSpeed=c.attachedRigidbody?c.attachedRigidbody.linearVelocity:Vector2.zero;
            var lead=ChaseLead(trackedSpeed);
            bool reached=ReachedByGreat(c,pivot,face,Vector2.zero) || ReachedByGreat(c,pivot,face,lead);
            if(ambiguous && !reached)
            {
                Trace?.GuardLock(guardId,chainNumber,0,"ambiguous",centers);
                rival=null;return false;
            }
            Trace?.GuardLock(guardId,chainNumber,id,owner?"owner":ambiguous?"melee":"visible",centers);
            owner=PoolOf(receiver);rival=owner.transform;guardFace=face;
            Vector2 extents=c.bounds.extents+box.bounds.extents;
            var gap=new Vector2(Mathf.Max(0,Mathf.Abs(centers.x)-extents.x),
                                Mathf.Max(0,Mathf.Abs(centers.y)-extents.y));
            if(reached || GuardTarget.Melee(gap))return false;
            var offset=ChaseOffset(c,pivot,lead);
            if(offset.sqrMagnitude<.04f)return false;
            chaseStart=lastPosition=rb.position;groundDeparture=hero.cState.onGround;
            string risk=offset.sqrMagnitude>ChaseBudget*ChaseBudget?"limit":ChaseRisk(offset);
            if(risk!=null)
            {
                Trace?.GuardChase(guardId,"skip",chainNumber,id,centers,0,risk);
                return false;
            }
            chaseBody=c;chaseOwner=owner;chaseId=id;replacedBody=false;
            chaseAt=Time.timeAsDouble;chasing=true;chaseStop=null;
            travelled=stuckTime=0;lastCenter=c.bounds.center;chaseDirection=offset.normalized;
            Trace?.GuardChase(guardId,"start",chainNumber,id,centers,0,"target");
            view.EndGuardPose();
            return true;
        }
        bool HasChaseTarget()
        {
            if(!rival || !chaseOwner || !chaseOwner.isActiveAndEnabled || chaseOwner.isDead ||
               chaseOwner.hp<=0 || !box || !box.enabled)return false;
            if(chaseBody && chaseBody.isActiveAndEnabled && chaseBody.gameObject.layer==11)
            {
                var receiver=chaseBody.GetComponentInParent<HealthManager>();
                if(Alive(receiver,chaseBody) && PoolOf(receiver)==PoolOf(chaseOwner))return true;
            }
            // Some bosses replace the hurtbox on a pose change. Reacquire
            // once from the SAME health pool, never from a nearby attacker.
            if(replacedBody)return false;
            replacedBody=true;
            var other=FindCounterBody(chaseOwner,box.bounds.center,out _);
            if(!other)return false;
            chaseBody=other;chaseId=other.GetComponentInParent<HealthManager>().GetInstanceID();
            lastCenter=other.bounds.center;trackedSpeed=Vector2.zero;
            return true;
        }
        Vector2 BrakeCounter(string why)
        {
            chaseStop=why;
            return Vector2.zero;
        }
        Vector2 ChaseStep()
        {
            if(chaseStop!=null)return Vector2.zero;
            if(!HasChaseTarget())return BrakeCounter("lost");
            float dt=Time.fixedDeltaTime;
            double age=Time.timeAsDouble-chaseAt;
            if(dt<=0 || age>=ChaseLimit)return BrakeCounter("timeout");
            float moved=(rb.position-lastPosition).magnitude;
            lastPosition=rb.position;travelled+=moved;
            stuckTime=moved<.015f?stuckTime+dt:0;
            if(stuckTime>.065f)return BrakeCounter("stall");
            Vector2 mid=box.bounds.center,pivot=rb.position+Vector2.up*view.PivotY;
            if(!Sight(mid,chaseBody.ClosestPoint(mid)))return BrakeCounter("sight");
            Vector2 center=chaseBody.bounds.center;
            Vector2 observed=Vector2.ClampMagnitude((center-lastCenter)/dt,24f);
            lastCenter=center;
            trackedSpeed=Vector2.Lerp(trackedSpeed,observed,Mathf.Clamp01(dt*22));
            var remaining=ChaseOffset(chaseBody,pivot,ChaseLead(trackedSpeed));
            float distance=remaining.magnitude;
            if(distance<=.19f)return BrakeCounter("range");
            if(Vector2.Dot(remaining,chaseDirection)<0)return BrakeCounter("retreat");
            // Revisit the destination as the shooter climbs or dives. Keep
            // the path, duration and total distance bounded even if it flees.
            float budget=ChaseBudget-travelled;
            if(budget<.06f)return BrakeCounter("limit");
            chaseDirection=remaining/distance;
            float route=Mathf.Min(distance,budget);
            float speed=Mathf.Min(ChaseSpeed,Mathf.Sqrt(1350f*distance));
            float step=Mathf.Min(route,speed*dt);
            // The target can die or disappear after any tick. Check the
            // actual next foothold as well as the initial planned endpoint.
            var offset=chaseDirection*step;
            string risk=ChaseRisk(offset);
            if(risk!=null)return BrakeCounter(risk);
            return offset/dt;
        }
        void EndChase(string why)
        {
            if(!chasing)return;
            if(why=="lost" || why=="sight" || !LiveCounterPool(chaseOwner))rival=null;
            else if(why!="cancel" && chaseBody && box)
            {
                float dx=chaseBody.bounds.center.x-box.bounds.center.x;
                if(Mathf.Abs(dx)>.05f)guardFace=dx>0?1:-1;
            }
            chasing=false;
            if(rb && (why!="cancel" || (hero && !Lost(hero.cState) && !hero.controlReqlinquished &&
               !hero.cState.dashing && !hero.cState.swimming && GuardScene())))rb.linearVelocity=Vector2.zero;
            Trace?.GuardChase(guardId,"stop",chainNumber,chaseId,rb?rb.position-chaseStart:Vector2.zero,
                              (Time.timeAsDouble-chaseAt)*1000,why);
            chaseBody=null;chaseOwner=null;chaseStop=null;
        }
        bool TravelCounter(Color tint)
        {
            if(!chasing && !BeginChase())return false;
            if(chaseStop==null && !HasChaseTarget())chaseStop="lost";
            if(chaseStop==null && ChaseOffset(chaseBody,rb.position+Vector2.up*view.PivotY,
                ChaseLead(trackedSpeed)).sqrMagnitude<=.19f*.19f)chaseStop="range";
            if(chaseStop==null && Time.timeAsDouble-chaseAt>=ChaseLimit)chaseStop="timeout";
            if(chaseStop!=null){EndChase(chaseStop);return false;}
            GuardFacing(true);
            float t=(float)Math.Max(0,Time.timeAsDouble-chaseAt);
            float angle=-Mathf.Atan2(chaseDirection.y,chaseDirection.x*guardFace)*Mathf.Rad2Deg;
            view.Draw(lib.clips[35].Sample(t),1f,-1,0,tint,angle);
            current=-1;
            return true;
        }
    }
    internal sealed partial class CombatTrace
    {
        internal void GuardLock(int id,int cycle,int target,string why,Vector2 delta)
        {
            if(Live)Emit("parry_lock","Parry",id,why,"cycle="+cycle+"|target="+target+
                "|dx="+Num(delta.x)+"|dy="+Num(delta.y));
        }
        internal void GuardChase(int id,string why,int cycle,int target,Vector2 delta,double ms,string end)
        {
            if(Live)Emit("parry_chase","Parry",id,why,"cycle="+cycle+"|target="+target+
                "|end="+end+"|ms="+Num(Math.Max(0,ms))+"|dx="+Num(delta.x)+"|dy="+Num(delta.y));
        }
    }
}
