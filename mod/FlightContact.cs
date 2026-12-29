using UnityEngine;

namespace GodhomeSage
{
    internal struct FlightContact
    {
        internal Collider2D collider;
        internal Vector2 point,normal;
        internal string kind,skip;
        internal bool Safe=>kind!=null;
        internal bool Tilted=>Safe && Mathf.Abs(normal.x*normal.y)>.01f;
        internal float PlaneY(float x)=>point.y-normal.x*(x-point.x)/normal.y;
        internal float PlaneX(float y)=>point.x-normal.y*(y-point.y)/normal.x;
    }

    internal sealed partial class Player
    {
        // Use actual supporting contacts first, with a short sweep to
        // bridge physics skin and pre-contact frames. The shape covers both
        // corners: overhangs need not intersect the player's centre line.
        readonly RaycastHit2D[] gripHits=new RaycastHit2D[32];
        readonly ContactPoint2D[] supportHits=new ContactPoint2D[24];
        int supportCount;
        static bool Faces(Vector2 normal,Vector2 dir)
        {
            return Vector2.Dot(dir,normal)<-.68f &&
                ((dir.y!=0)==(Mathf.Abs(normal.y)+.001f>=Mathf.Abs(normal.x)));
        }
        FlightContact ProbeFace(Vector2 mid,Vector2 half,Vector2 dir)
        {
            bool vertical=dir.y!=0;
            Collider2D c=null;
            Vector2 point=default,normal=default;
            float best=float.PositiveInfinity;
            for(int i=0;i<supportCount;i++)
            {
                var h=supportHits[i];
                var other=h.collider==box?h.otherCollider:h.collider;
                if(!h.enabled || !other || other==box || other.isTrigger || h.separation>.11f ||
                   other.attachedRigidbody==rb || other.transform.IsChildOf(hero.transform))continue;
                Vector2 n=h.normal;
                if(Vector2.Dot(mid-h.point,n)<0)n=-n;
                if(!Faces(n,dir))continue;
                float score=Mathf.Abs(h.separation);
                if(score>=best || !SupportsBody(other))continue;
                c=other;point=h.point;normal=n;best=score;
            }
            if(!c)
            {
                Vector2 inset=vertical?new Vector2(.002f,.045f):new Vector2(.045f,.002f);
                int count=World.BoxCast(mid,(half-inset)*2f,0,dir,.22f,sideFilter,gripHits);
                for(int i=0;i<count;i++)
                {
                    var h=gripHits[i];
                    if(h.distance<=.0001f || h.distance>=best || !Faces(h.normal,dir))continue;
                    float gap=Vector2.Dot(mid-h.point,h.normal)-
                        half.x*Mathf.Abs(h.normal.x)-half.y*Mathf.Abs(h.normal.y);
                    if(gap>.11f || gap<-.055f || !SupportsBody(h.collider))continue;
                    c=h.collider;point=h.point;normal=h.normal;best=h.distance;
                }
            }
            if(!c)return default;
            // BoxCast includes the physics skin. Refine the anchor against
            // the same collider before placing the original contact pixels.
            int rays=World.Linecast(point+normal*.06f,point-normal*.06f,sideFilter,sideHits);
            for(int i=0;i<rays;i++)
                if(sideHits[i].collider==c && sideHits[i].distance>.001f &&
                   Vector2.Dot(sideHits[i].normal,normal)>.995f)
                {point=sideHits[i].point;break;}
            var face=new FlightContact{collider=c,point=point,normal=normal};
            bool extra=c.gameObject.layer!=8;
            bool special=c.GetComponent<NonSlider>() || c.GetComponent<SteepSlope>() ||
                (!vertical && hero.cState.touchingNonSlider);
            // Ignore native slide restrictions on solid safe scenery. Keep
            // living enemies and hazardous components out of the grip pool.
            var danger=c.GetComponentInParent<DamageHero>();
            if((danger && danger.isActiveAndEnabled) ||
               (c.GetComponentInParent<HealthManager>() && c.gameObject.layer==11) ||
               c.GetComponentInParent<SurfaceWaterRegion>() || c.GetComponentInParent<WaterfallRegion>() ||
               c.GetComponentInParent<MaggotRegion>() || c.GetComponentInParent<LavaBox>() ||
               c.GetComponentInParent<SilkAcidRegion>() || c.CompareTag("Water Surface"))
                face.skip="danger";
            else if(!safety.SafeWall(World,box,dir) ||
                    (Vector2.Dot(dir,normal)>-.9999f && !safety.SafeWall(World,box,-normal)))
                face.skip="hazard";
            else face.kind=special?"non_slider":extra?"extra_solid":"terrain";
            return face;
        }
        void FlightContacts(Bounds bounds,ref Sensors f)
        {
            Vector2 mid=bounds.center,half=bounds.extents;
            supportCount=box.GetContacts(supportHits);
            var floor=ProbeFace(mid,half,Vector2.down);
            var roof=ProbeFace(mid,half,Vector2.up);
            var left=ProbeFace(mid,half,Vector2.left);
            var right=ProbeFace(mid,half,Vector2.right);
            f.checkedWalls=true;
            f.grounded|=floor.Safe;f.roof|=roof.Safe;
            f.left|=left.Safe;f.right|=right.Safe;
            bool up=motor.VerticalSide!=0?motor.VerticalSide>0:
                f.axisY>.05f || (Mathf.Abs(f.axisY)<=.05f && f.vy>0);
            bool useLeft=motor.WallSide!=0?motor.WallSide<0:
                f.axisX<-.05f || (Mathf.Abs(f.axisX)<=.05f && f.vx<0);
            f.verticalFace=roof.Safe && (!floor.Safe || up)?roof:floor;
            f.safeVertical=f.verticalFace.Safe;
            if(f.safeVertical)f.planeY=f.verticalFace.PlaneY(f.x);
            if(!f.safeVertical && !f.verticalFace.collider)
                f.verticalFace=roof.skip!=null?roof:floor.skip!=null?floor:default;
            if(left.Safe)f.gapL=f.x-left.PlaneX(mid.y);
            if(right.Safe)f.gapR=right.PlaneX(mid.y)-f.x;
            f.sideFace=(left.Safe && (!right.Safe || useLeft)) || (!right.Safe && left.collider)?left:right;
            if(f.sideFace.collider)
            {
                f.wallObject=f.sideFace.collider;
                f.sideTest=f.sideFace.normal.x>0?-1:1;
                f.wallKind=f.sideFace.kind;f.wallReject=f.sideFace.skip;
            }
        }
    }

    internal sealed partial class SageMotor
    {
        static bool Toward(FlightContact face,float x,float y)
        {
            float dot=-(x*face.normal.x+y*face.normal.y);
            return dot>0 && dot*dot>=.012f*(x*x+y*y);
        }
        bool TryIncline(Sensors f)
        {
            if(!f.held || Ready(f))return false;
            float x=f.Steering?f.axisX:sx,y=f.Steering?f.axisY:sy;
            if(!f.Steering && x*x+y*y<1f)
            {
                x=headingX;y=headingY;
                if(x*x+y*y<.1f)return false;
            }
            int side=0;
            if(f.verticalFace.Tilted && f.VerticalGrip(f.VerticalDirection) && Toward(f.verticalFace,x,y))
                side=2*f.VerticalDirection;
            else if(f.sideFace.Tilted && f.Grip(f.sideTest) && Toward(f.sideFace,x,y))
                side=f.sideTest;
            if(side==0 || (wallFlight && wall==side && clock<GripRepeatTime))return false;
            heldAtWall=true;wallFlight=false;Touch(side);
            return true;
        }
        // A velocity can point down the slope AND away from it. Release
        // only the matching cardinal stop for the first separating step.
        // The physics body, other contacts and the hazard sweep stay active.
        internal void DepartBank(ref Sensors f,Pose p)
        {
            if(!p.starts || !Launch)return;
            var contact=Abs(wall)==1?f.sideFace:f.verticalFace;
            if(!contact.Tilted || p.vx*contact.normal.x+p.vy*contact.normal.y<FlightSpeed*.34f)return;
            if(Abs(wall)==1 && f.sideTest==wall)
            {
                if(wall>0)f.right=false;else f.left=false;
            }
            if(Abs(wall)==2 && f.VerticalDirection*2==wall)
            {
                if(wall>0)f.roof=false;else f.grounded=false;
            }
        }
        // On a bank, "along" and "out" refer to the actual contact plane.
        // Retain the requested tangent, reflecting only an inward component.
        void ClearIncline(Sensors f)
        {
            var contact=Abs(wall)==1?f.sideFace:f.verticalFace;
            if(!contact.Tilted)return;
            float nx=contact.normal.x,ny=contact.normal.y;
            float x=sx/Tuning.RageSpeed,y=sy/Tuning.RageSpeed;
            if(f.Steering)Aim(f.axisX,f.axisY,1,face,out x,out y);
            else if(Abs(wall)==1 && f.enemy && bounces<Tuning.RageBounces)
            {
                // A slanted wall's 45-degree cone is centred on its own normal.
                float tx=f.dx+f.leadX,ty=f.dy+f.leadY;
                if(ty*f.dy<0)ty=f.dy;
                float normal=nx*tx+ny*ty;
                if(normal>.1f)
                {
                    float tangent=Clamp(nx*ty-ny*tx,-normal,normal);
                    Aim(nx*normal-ny*tangent,ny*normal+nx*tangent,1,face,out x,out y);
                }
            }
            float outSpeed=x*nx+y*ny;
            float along=y*nx-x*ny;
            if(outSpeed<.35f)
            {
                float lift=f.Steering?System.Math.Max(.42f,-outSpeed):.42f;
                Aim(nx*lift-ny*along,ny*lift+nx*along,1,face,out x,out y);
            }
            // A second face can block the chosen tangent at a corner.
            if(Abs(wall)==1 && ((f.grounded && y<0) || (f.roof && y>0)))
            {x=-wall;y=0;}
            if(Abs(wall)==2 && f.Blocked(x))
            {x=0;y=-System.Math.Sign(wall);}
            sx=x*Tuning.RageSpeed;sy=y*Tuning.RageSpeed;
        }
    }
}


namespace GodhomeSage
{
    internal sealed partial class SlyView
    {
        // Rotate the existing cel about its contact edge in the mirrored
        // render hierarchy. The knight collider and the physics root stay upright.
        internal void SlopePose(int id,int side,Vector2 normal,Vector2 contact,Color tint)
        {
            bool wall=Mathf.Abs(side)==1;
            var axis=wall?Vector2.left*side:Vector2.down*Mathf.Sign(side);
            float edge=wall?WallEdge(id):LandEdge(id)/Library.Pixels;
            float mirror=Mathf.Sign(holder.transform.TransformVector(Vector3.right).x);
            DrawBody(id,1f,-1,0,tint,Vector2.SignedAngle(axis,normal)*mirror,side==2?-1f:1f);
            float shift=Vector2.Dot(contact-new Vector2(0,y),normal)+edge;
            body.transform.localPosition+=new Vector3(mirror*normal.x*shift,normal.y*shift,0);
        }
    }
}
