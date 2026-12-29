using System;
using UnityEngine;

namespace GodhomeSage
{
    internal sealed partial class HitShape
    {
        // A linked plunge keeps the third swing's nail until it ends.
        // A new nail never adopts contacts from a cancelled previous move.
        internal FourthAim FourthGuide;
        // A boss may change its receiver on a pose change. Steering may
        // follow the same live HP pool, but cooldown checks stay receiver-specific.
        internal bool HadThirdTarget=>!ReferenceEquals(thirdPool,null);
        internal HealthManager FourthPool=>thirdPool && thirdPool.isActiveAndEnabled &&
            !thirdPool.isDead && thirdPool.hp>0 && thirdPool.hp==thirdHP &&
            Time.fixedTimeAsDouble-thirdContactAt<=.9 ? thirdPool : null;
    }

    internal struct FourthAim
    {
        internal const float MaxTravel=1.8f, MaxSpeed=11f;
        internal Collider2D body;
        internal HealthManager anchor;
        internal float travel,dx,dy,lead;
        internal bool manual,started;
        internal double nextScan;
        internal string mode;
        int carried;
        bool measured;
        float x,y,vx,vy,leapLimit;

        static int Direction(float axis)=>axis>.35f?1:axis<-.35f?-1:0;

        // Continued pressure in the original direction is common during
        // a crossing. A reverse brake or a new direction wins over auto aim.
        internal void Begin(int spinFacing,float axis)
        {
            this=default;
            started=true;
            leapLimit=float.PositiveInfinity;
            carried=Direction(axis);
            manual=carried*spinFacing<0;
        }
        internal void BeginDive(float axis)
        {
            Begin(1,axis);
            manual=carried!=0;
        }
        internal void Input(float axis)
        {
            int side=Direction(axis);
            if(side==0)carried=0;
            else if(side!=carried)manual=true;
        }

        internal Vector2 Predict(Vector2 point,float dt,float seconds)
        {
            float mx=point.x-x,my=point.y-y;
            x=point.x;y=point.y;
            if(!measured || dt<=0 || dt>.04f || mx*mx+my*my>1600f*dt*dt)
            {
                measured=true;vx=vy=0;
                return default;
            }
            float blend=1-(float)Math.Pow(FlightOptions.AimSmoothingPct.Value/100.0,dt/.02f);
            vx+=(mx/dt-vx)*blend;vy+=(my/dt-vy)*blend;
            float horizon=Math.Min(RageTracker.LeadSeconds,seconds);
            float den=Math.Max(1,(float)Math.Sqrt(vx*vx+vy*vy)*horizon/1.1f);
            return new Vector2(vx*horizon/den,vy*horizon/den);
        }

        internal void Reacquire(Collider2D next)
        {
            if(body!=next)measured=false;
            body=next;
        }
        internal void PauseLead()=>measured=false;

        // #1036 and #1493: the target crossed under the hero during
        // takeoff. Only brake the original jump, never reverse it or add
        // travel if the target disappears or moves away again.
        internal float LeapSpeed(float speed)=>Math.Sign(speed)*Math.Min(Math.Abs(speed),leapLimit);
        internal float BrakeLeap(float speed,float gap,float dt)
        {
            if(!manual && speed!=0 && dt>0 && dt<=.04f)
            {
                float remaining=Math.Max(0,gap*Math.Sign(speed)-1.05f);
                leapLimit=Math.Min(leapLimit,remaining*Math.Min(14f,1/dt));
            }
            return LeapSpeed(speed);
        }

        // The falling blade has a narrow, fixed-size core. Only correct
        // for a target still below us and reachable before passing its rim.
        internal float Intercept(Vector2 rim,float drop,float fallSpeed,float dt)
        {
            if(manual || dt<=0 || dt>.04f || fallSpeed<=0 || drop<=0 ||
                rim.y>.75f || rim.y< -drop-.8f)return 0;
            float eta=Math.Max(dt,Math.Min(drop,-rim.y+.60f)/fallSpeed);
            float gap=Math.Abs(rim.x);
            float budget=Math.Min(1.15f-travel,8f*eta);
            if(gap<=.8f || budget<=0 || gap>.87f+budget)return 0;
            dx=rim.x;dy=rim.y;mode="intercept";
            return Math.Sign(rim.x)*Math.Min(budget,gap-.68f)/eta;
        }

        // Intersect the same S2 polygon used by the physical sweep. Never
        // pull the player sideways for an enemy high above the landing.
        internal static float ReachAt(float height,float scale)
        {
            var poly=Tuning.S2;
            float y=height/scale,reach=0;
            for(int i=0,j=poly.Length-1;i<poly.Length;j=i++)
            {
                var a=poly[j];var b=poly[i];
                if((a.y>y)==(b.y>y))continue;
                float t=(y-a.y)/(b.y-a.y);
                reach=Math.Max(reach,-(a.x+(b.x-a.x)*t));
            }
            return reach*scale;
        }

        internal float Approach(float edgeX,float height,float scale,float eta,float dt)
        {
            dx=edgeX;dy=height;
            float reach=ReachAt(height,scale);
            if(manual){mode="manual";return 0;}
            if(reach<=.75f*scale){mode="height";return 0;}
            float gap=Math.Abs(edgeX);
            float required=gap-reach;
            float budget=Math.Min(MaxTravel-travel,MaxSpeed*eta);
            if(required>budget+.08f){mode="far";return 0;}
            float desired=Math.Min(budget,required+.38f*scale);
            if(desired<=.01f || gap<1.2f*scale || dt<=0 || eta<=0){mode="hold";return 0;}
            mode="assist";
            return Math.Sign(edgeX)*Math.Min(MaxSpeed,desired/Math.Max(dt,eta));
        }

        internal int Orient(int face,bool current,bool reverse)
        {
            if(manual){mode="manual";return face;}
            if(current){mode="inside";return face;}
            if(!reverse){mode="outside";return face;}
            mode="turn";
            return -face;
        }
    }

    internal sealed partial class Player
    {
        readonly RaycastHit2D[] plungeFloors=new RaycastHit2D[12];
        readonly RageHazards plungeHazards=new RageHazards(checkMaggots:true);

        bool DiveTarget(Collider2D c,HealthManager pool)
        {
            if(!c || !c.enabled || !c.gameObject.activeInHierarchy || c.transform.IsChildOf(hero.transform))return false;
            var h=c.GetComponentInParent<HealthManager>();
            return Alive(h,c) && PoolOf(h)==pool && !h.IsInvincible &&
                !(h.hp>=9999999 && h.name=="Pierce Dmg Receiver");
        }
        // An independent plunge borrows its own launch target. A linked
        // fourth can only follow the pool actually damaged by the spin.
        Collider2D FourthBody(HealthManager pool,Vector2 center,bool grounded,ref FourthAim plan)
        {
            var old=plan.body;
            if(DiveTarget(old,pool))
            {
                var point=old.ClosestPoint(center);
                if((point-center).sqrMagnitude<225f && Sight(center,point))return old;
            }
            if(!grounded && Time.fixedTimeAsDouble<plan.nextScan)return null;
            var count=World.OverlapCircle(center,15f,enemies,nearby);
            float best=225f;
            Collider2D match=null;
            for(int i=0;i<count;i++)
            {
                var c=nearby[i];nearby[i]=null;
                if(!DiveTarget(c,pool))continue;
                var rim=c.ClosestPoint(center);
                float distance=(rim-center).sqrMagnitude;
                if(distance>=best || !Sight(center,rim))continue;
                best=distance;match=c;
            }
            plan.Reacquire(match);
            plan.nextScan=match?0:Time.fixedTimeAsDouble+.055;
            return match;
        }
        bool FourthFloor(Bounds b,float offset,out float drop)
        {
            drop=14;
            var size=new Vector2(b.size.x*.85f,.04f);
            var mid=(Vector2)b.center+Vector2.right*offset;
            int n=World.BoxCast(mid,size,0,Vector2.down,drop+b.extents.y,terrain,plungeFloors);
            if(n<=0 || n==plungeFloors.Length)return false;
            bool usable=false;
            for(int i=0;i<n;i++)
            {
                float d=Math.Max(0,plungeFloors[i].distance-b.extents.y+.02f);
                if(d>=drop)continue;
                drop=d;usable=plungeFloors[i].normal.y>.65f && plungeFloors[i].distance>.05f;
            }
            return usable;
        }
        bool FourthSafe(Bounds b,float drop,float step)
        {
            if(!FourthFloor(b,step,out float floor) || Math.Abs(floor-drop)>.26f)return false;
            var side=Vector2.right*Math.Sign(step);
            if(Surface(b.center,new Vector2(.04f,b.size.y*.92f),side,b.extents.x+Math.Abs(step)+.04f))return false;
            var movement=new Vector2(step,-drop);
            plungeHazards.Clearance(World,box,movement,movement.magnitude+.12f,out string hazard);
            if(hazard!=null)return false;
            plungeHazards.ClearanceFrom(World,box,Vector2.right*step,Vector2.down,floor+.18f,out hazard);
            return hazard==null;
        }
        bool FourthInside(Collider2D c,Vector2 pivot,float scale,int face)
        {
            // Sample the low tip and the shoulder as well as the centre.
            // Every vote still needs an actual point inside the S2 polygon.
            bool At(float x,float y)
            {
                var point=c.ClosestPoint(pivot+new Vector2(face*x,y)*scale);
                return HitShape.InFourthBlade(point-pivot,face,scale) && Sight(pivot,point);
            }
            return At(2.1f,1.1f) || At(4.3f,-.45f) || At(1.2f,2.8f);
        }
        // If nothing was locked, only turn the already grounded sweep.
        // Never pull toward a bystander or turn away from a hittable enemy.
        void FreeLanding(Vector2 pivot,float scale,ref FourthAim plan)
        {
            int n=World.OverlapCircle(pivot,5f*scale,enemies,nearby);
            bool front=false,back=false;
            for(int i=0;i<n;i++)
            {
                var c=nearby[i];nearby[i]=null;
                if(front || !c)continue;
                var pool=PoolOf(c.GetComponentInParent<HealthManager>());
                if(!pool || !pool.isActiveAndEnabled || pool.hp<=0 || pool.isDead || pool.IsInvincible ||
                    active.LandingSpent(pool.GetInstanceID()) || !DiveTarget(c,pool))continue;
                front=FourthInside(c,pivot,scale,motor.face);
                if(!front && !back)back=FourthInside(c,pivot,scale,-motor.face);
            }
            motor.face=plan.Orient(motor.face,front,back);
        }
        void StartDirectDive(Sensors f,ref FourthAim plan)
        {
            plan.BeginDive(f.axisX);
            if(!Alive(victim,target))return;
            plan.anchor=PoolOf(victim);
            plan.Reacquire(target);
        }
        float GuideLeap(Sensors f,float dt,float speed,Vector2 pivot,ref FourthAim plan)
        {
            if(!plan.started)StartDirectDive(f,ref plan);
            plan.Input(f.axisX);
            float previous=plan.LeapSpeed(speed);
            if(previous==0 || plan.manual || !plan.anchor || plan.anchor.isDead || plan.anchor.hp<=0 ||
                plan.anchor.IsInvincible || !DiveTarget(plan.body,plan.anchor) ||
                !Sight(pivot,plan.body.ClosestPoint(pivot)))return previous;
            Vector2 center=plan.body.bounds.center;
            var lead=plan.Predict(center,dt,.06f);
            var next=plan;
            float slowed=next.BrakeLeap(speed,center.x+lead.x-pivot.x,dt);
            // Avoid arresting a leap directly above a pit or hazard.
            if(slowed!=previous)
            {
                if(!box || !box.enabled || !FourthFloor(box.bounds,slowed*dt,out float floor))return previous;
                plungeHazards.ClearanceFrom(World,box,Vector2.right*(slowed*dt),Vector2.down,
                    floor+.18f,out string risk);
                if(risk!=null)return previous;
            }
            plan=next;
            return slowed;
        }
        float PlanFourth(Sensors f,float dt,Vector2 pivot,ref FourthAim plan)
        {
            if(!plan.started)StartDirectDive(f,ref plan);
            plan.Input(f.axisX);
            plan.dx=plan.dy=plan.lead=0;
            if(plan.manual){plan.mode="manual";return 0;}
            float scale=active.GroundScale;
            int uid=motor.Fourth?active.ThirdUid:plan.anchor?plan.anchor.GetInstanceID():0;
            if(uid!=0 && active.LandingSpent(uid)){plan.mode="spent";return 0;}
            var pool=motor.Fourth?active.FourthPool:plan.anchor;
            if(!pool || !pool.isActiveAndEnabled || pool.isDead || pool.hp<=0 || pool.IsInvincible)
            {
                plan.mode="expired";
                if(f.grounded && (motor.Fourth?!active.HadThirdTarget:ReferenceEquals(plan.anchor,null)))
                    FreeLanding(pivot,scale,ref plan);
                return 0;
            }
            var c=FourthBody(pool,pivot,f.grounded,ref plan);
            if(!c)
            {plan.mode="lost";return 0;}
            if(f.grounded)
            {
                var rim=c.ClosestPoint(pivot)-pivot;
                plan.dx=rim.x;plan.dy=rim.y;
                motor.face=plan.Orient(motor.face,FourthInside(c,pivot,scale,motor.face),
                    FourthInside(c,pivot,scale,-motor.face));
                return 0;
            }
            if(motor.stage!=Stage.Stab || dt<=0 || dt>.04f || !box || !box.enabled ||
                !FourthFloor(box.bounds,0,out float drop) || drop<=.05f)
            {plan.mode="floor";return 0;}
            float fallSpeed=Math.Max(-Tuning.StompSpeed,-f.vy);
            float eta=Math.Max(dt,drop/fallSpeed);
            var end=pivot+Vector2.down*drop;
            Vector2 center=c.bounds.center;
            var ahead=plan.Predict(center,dt,eta);
            plan.lead=ahead.x;
            int side=center.x+ahead.x>=end.x?1:-1;
            var probe=end+new Vector2(2.1f*side,1.1f)*scale;
            var edge=c.ClosestPoint(probe-ahead)+ahead-end;
            // Aim at the closest point along the descent first. The slam
            // still covers wider targets if the narrow blade cannot reach.
            var line=new Vector2(pivot.x,Math.Max(end.y,Math.Min(pivot.y,center.y+ahead.y)));
            var rimPoint=c.ClosestPoint(line-ahead);
            float vx=plan.Intercept(rimPoint+ahead-pivot,drop,fallSpeed,dt);
            if(vx==0)
            {
                vx=plan.Approach(edge.x,edge.y,scale,eta,dt);
                if(vx!=0 && !Sight(end,edge+end-ahead)){plan.mode="blocked";return 0;}
            }
            else if(!Sight(pivot,rimPoint)){plan.mode="blocked";return 0;}
            if(vx==0)return 0;
            // A new floor, ledge, wall, or hazardous column cancels lateral
            // help only. Never change the vertical trajectory or move by warp.
            if(f.Blocked(vx) || !FourthSafe(box.bounds,drop,vx*dt))
            {plan.mode="blocked";return 0;}
            return vx;
        }
        Pose StepWithFourth(ref Sensors f,float dt)
        {
            if(motor.skill!=Skill.Plunge || !motor.Responsive || active==null)
                return motor.Step(f,dt);
            var center=new Vector2(f.x,f.y+view.PivotY);
            ref var plan=ref active.FourthGuide;
            int before=motor.face;
            float speed=0;
            bool dropping=motor.stage==Stage.Stab || motor.stage==Stage.FourthLand;
            if(dropping)
            {
                speed=PlanFourth(f,dt,center,ref plan);
                if(f.grounded && motor.Fourth)f.fourthEvasion=FourthCooldown(center);
            }
            var pose=motor.Step(f,dt);
            if(!dropping)
            {
                if(motor.stage==Stage.Crouch && pose.starts)plan=default;
                if(motor.stage==Stage.Leap)pose.vx=GuideLeap(f,dt,pose.vx,center,ref plan);
                if(motor.stage==Stage.Apex){plan.Input(f.axisX);plan.PauseLead();}
                if(motor.stage!=Stage.Stab || f.grounded)return pose;
                speed=PlanFourth(f,dt,center,ref plan);
            }
            if(motor.stage==Stage.Stab && !f.grounded && speed!=0)
            {
                pose.vx=speed;
                plan.travel+=Math.Abs(speed)*dt;
            }
            if(pose.starts || motor.face!=before)
                Trace?.FourthPlan(motor.Fourth,motor.Fourth?active.ThirdUid:plan.anchor?plan.anchor.GetInstanceID():0,
                    plan,before,motor.face,speed);
            return pose;
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void FourthPlan(bool fourth,int uid,FourthAim plan,int before,int after,float speed)
        {
            if(!FeelOptions.Trace || !Live || !Opt.enemies.Value)return;
            Emit(fourth?"fourth_aim":"plunge_aim","Plunge",current,plan.mode,
                "uid="+uid+"|from="+before+"|to="+after+"|dx="+Num(plan.dx)+"|dy="+Num(plan.dy)+
                "|leadX="+Num(plan.lead)+"|vx="+Num(speed)+"|travel="+Num(plan.travel));
        }
    }
}
