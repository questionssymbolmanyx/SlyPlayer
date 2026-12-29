using UnityEngine;

namespace GodhomeSage
{
    // Last step before velocity is handed back to the real controller.
    // Sweep the body, not the much larger blade. No teleport or invulnerability.
    internal sealed class RageSafety
    {
        readonly RageHazards hazards=new RageHazards();
        readonly RageHazards gripHazards=new RageHazards(true);
        readonly ContactFilter2D terrain;
        readonly RaycastHit2D[] walls=new RaycastHit2D[4];
        internal string Kind {get;private set;}
        internal string Action {get;private set;}
        internal float Clearance {get;private set;}
        const float Margin=.55f;

        internal RageSafety()
        {
            var f=new ContactFilter2D{useTriggers=false};f.SetLayerMask(1<<8);
            terrain=f;
        }
        internal void Reset(){Kind=Action=null;Clearance=0;}

        internal bool SafeWall(PhysicsScene2D world,BoxCollider2D box,Vector2 direction)
        {
            gripHazards.Clearance(world,box,direction,Margin,out string hit);
            return hit==null;
        }

        bool CanSlide(PhysicsScene2D world,BoxCollider2D box,Vector2 direction,float ahead)
        {
            // Only take a short detour when the entire diagonal is clear.
            var bounds=box.bounds;
            if(world.BoxCast(bounds.center,(Vector2)bounds.size*.92f,0,direction,ahead,terrain,walls)>0)return false;
            hazards.Clearance(world,box,direction,ahead,out string hit);
            return hit==null;
        }

        // A foot can catch a lip below the centre ray. Only lift into an
        // unobstructed corridor after checking the full body and both sweeps.
        float LipLift(PhysicsScene2D world,BoxCollider2D box,Sensors f,Vector2 dir,float dt)
        {
            if(!f.checkedWalls || f.left==f.right || f.roof || f.enemy || !f.held ||
                f.axisX*dir.x<.5f || Mathf.Abs(f.axisY)>.18f)return 0;
            var b=box.bounds;
            Vector2 center=b.center,size=b.size;
            float side=b.extents.x+.09f;
            if(world.Linecast(center,center+dir*side,terrain,walls)>0)return 0;
            int n=world.BoxCast(center,new Vector2(.04f,size.y*.74f),0,dir,side,terrain,walls);
            if(n==0 || n==walls.Length)return 0;
            for(int i=0;i<n;i++)
            {
                var c=walls[i].collider;
                if(!c || c.GetComponent<NonSlider>() || c.GetComponent<SteepSlope>() ||
                   walls[i].point.y>=center.y || Vector2.Dot(dir,walls[i].normal)>-.85f)return 0;
            }
            if(!SafeWall(world,box,dir))return 0;
            for(float lift=.25f;lift<.51f && lift<=SageMotor.FlightSpeed*dt;lift+=.25f)
            {
                Vector2 step=Vector2.up*lift;
                if(world.BoxCast(center,size,0f,Vector2.up,lift+.035f,terrain,walls)>0)return 0;
                if(world.BoxCast(center+step,size,0f,dir,1.1f,terrain,walls)>0)continue;
                hazards.Clearance(world,box,Vector2.up,lift+Margin,out string top);
                hazards.ClearanceFrom(world,box,step,dir,1.1f+Margin,out string forward);
                if(top!=null || forward!=null)return 0;
                return lift;
            }
            return 0;
        }

        // When release would immediately drop the hero onto a hazard, only
        // allow a short horizontal exit if the side path AND landing are clear.
        string exitKind;
        float exitGap;
        float Floor(PhysicsScene2D world,BoxCollider2D box,Vector2 offset)
        {
            var bounds=box.bounds;
            int n=world.BoxCast((Vector2)bounds.center+offset,(Vector2)bounds.size*.90f,0,Vector2.down,5f,terrain,walls);
            float d=99;
            for(int i=0;i<n;i++)
                if(walls[i].normal.y>.65f)d=Mathf.Min(d,walls[i].distance);
            return d;
        }
        internal float Landing(PhysicsScene2D world,BoxCollider2D box,Sensors f)
        {
            float d=hazards.Clearance(world,box,Vector2.down,2.8f,out string below);
            if(below==null || Floor(world,box,Vector2.zero)+.1f<d)return 0;
            exitKind=below;exitGap=d;
            int side=f.axisX<-.3f?-1:1;
            if(Mathf.Abs(f.axisX)<=.3f && f.enemy && f.dx>0)side=-1;
            for(int i=1;i<=3;i++)
            for(int j=0;j<2;j++)
            {
                float x=side*(j==0?1:-1)*1.5f*i;
                if(f.enemy && x*f.dx>0 && Mathf.Abs(f.dx)<Mathf.Abs(x)+2f)continue;
                Vector2 dir=Vector2.right*Mathf.Sign(x), offset=Vector2.right*x;
                if(!CanSlide(world,box,dir,Mathf.Abs(x)+Margin))continue;
                float floor=Floor(world,box,offset);
                if(floor>5f)continue;
                hazards.ClearanceFrom(world,box,offset,Vector2.down,floor+.25f,out string risk);
                if(risk==null)return x;
            }
            return 0;
        }

        // Spacing may only shorten an assisted rise. Never pick a detour
        // or change a normal unassisted third swing into a guided flight.
        internal void LimitThird(PhysicsScene2D world,BoxCollider2D box,ref Pose p,float dt)
        {
            var v=new Vector2(p.vx,p.vy);
            float distance=v.magnitude*dt;
            if(distance<.0001f)return;
            float gap=hazards.Clearance(world,box,v,distance+.18f,out string risk);
            if(risk==null)return;
            float factor=Mathf.Clamp01((gap-.18f)/distance);
            p.vx*=factor;p.vy*=factor;
        }

        internal void Apply(PhysicsScene2D world,BoxCollider2D box,Stage stage,Sensors f,ref Pose p,float dt)
        {
            Reset();
            if(stage==Stage.Away && exitKind!=null){Kind=exitKind;Clearance=exitGap;Action="slide";}
            Vector2 velocity=new Vector2(f.Blocked(p.vx)?0:p.vx,
                (f.grounded && p.vy<0)||(f.roof && p.vy>0)?0:p.vy);
            if(stage==Stage.Fly && f.Blocked(p.vx) && Mathf.Abs(p.vy)<.1f)
            {
                float lift=LipLift(world,box,f,Vector2.right*Mathf.Sign(p.vx),dt);
                if(lift>0){velocity.y=lift/dt;Kind="ledge";Action="lift";Clearance=lift;}
            }
            // Skim up from a low pass instead of allowing a grazing contact.
            if(stage!=Stage.Bounce && !f.grounded && !f.roof && f.held && Mathf.Abs(velocity.y)<.1f)
            {
                float floor=hazards.Clearance(world,box,Vector2.down,.95f,out string below);
                if(below!=null)
                {
                    velocity.y=Mathf.Min(12f,(.95f-floor)/dt);
                    Kind=below;Clearance=floor;Action="slide";
                }
            }
            // Even the upward correction over a pool respects the saw cap.
            if(stage==Stage.Frenzy)SageMotor.LimitSaw(ref velocity.x,ref velocity.y);
            float speed=velocity.magnitude;
            if(speed>.001f)
            {
                Vector2 unit=velocity/speed;
                float ahead=Margin+speed*dt+Mathf.Min(speed*.045f,2.4f);
                float gap=hazards.Clearance(world,box,unit,ahead,out string hit);
                if(hit!=null)
                {
                    Kind=hit;Clearance=gap;
                    bool slide=false;
                    if(stage==Stage.Fly && f.held && Mathf.Abs(unit.x)>.32f)
                    {
                        // Prefer going up and forward. Never spontaneously dive.
                        var up=new Vector2(Mathf.Sign(unit.x)*.6f,.8f);
                        var flat=new Vector2(Mathf.Sign(unit.x),0f);
                        if(!f.roof && CanSlide(world,box,up,ahead))
                        {velocity=up*Mathf.Min(speed,32f);slide=true;}
                        else if(Mathf.Abs(unit.y)>.25f && CanSlide(world,box,flat,ahead))
                        {velocity=flat*Mathf.Min(speed,28f);slide=true;}
                    }
                    if(slide)Action="slide";
                    else
                    {
                        float capped=Mathf.Clamp((gap-Margin)/(dt+.045f),0,speed);
                        if(capped<.65f)capped=0;
                        velocity=unit*capped;
                        Action=capped>0?"brake":"stop";
                    }
                }
            }
            p.vx=velocity.x;p.vy=velocity.y;
            if(stage==Stage.Fly && velocity.sqrMagnitude>.01f)
                p.angle=-Mathf.Atan2(velocity.y,velocity.x*p.facing)*Mathf.Rad2Deg;
        }
    }
}
