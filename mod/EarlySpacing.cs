using System;
using UnityEngine;
using static GodhomeSage.Tuning;

namespace GodhomeSage
{
    internal sealed partial class Player
    {
        readonly RageHazards slashHazards=new RageHazards();

        // Only acquire a target once, when the forward step actually starts.
        // During Draw1/Draw2 the player can still change the swing direction.
        void EarlyTarget(ref Sensors f,Vector2 center)
        {
            // Keep the spacing sensor in normalized radius units, matching
            // SliceReach. Never infer the ground sweep from the saw halo.
            f.reach=(active?.GroundScale??1f)*Radius;
            bool initial=motor.EarlyStart;
            int facing=initial && Math.Abs(f.axisX)>.25f?(f.axisX<0?-1:1):motor.face;
            if(initial)
            {
                ClearAim();
                int n=World.OverlapCircle(center,6+5*f.Reach/Radius,enemies,nearby);
                float best=float.PositiveInfinity;
                for(int i=0;i<n;i++)
                {
                    var c=nearby[i];nearby[i]=null;
                    if(!c || c.transform.IsChildOf(hero.transform))continue;
                    var h=c.GetComponentInParent<HealthManager>();
                    if(!Alive(h,c) || (h.SendDamageTo && (h.SendDamageTo.hp<=0 || h.SendDamageTo.isDead)) ||
                        (h.hp>=9999999 && h.name=="Pierce Dmg Receiver"))continue;
                    Vector2 d=(Vector2)c.bounds.center-center;
                    if(d.x*facing<-.05f)continue;
                    Vector2 rim=c.ClosestPoint(center)-center;
                    float score=rim.sqrMagnitude;
                    if(score>=best || !motor.EarlyRange(rim.x*facing,rim.y,f.Reach) || !Sight(center,center+rim))continue;
                    best=score;target=c;victim=h;
                }
            }
            if(!Alive(victim,target) || (victim.SendDamageTo && (victim.SendDamageTo.hp<=0 || victim.SendDamageTo.isDead)))
            {if(!initial)ClearAim();return;}
            Vector2 end=target.bounds.center,edge=target.ClosestPoint(center)-center;
            if(!initial && ((end.x-center.x)*facing<-.05f || !Sight(center,center+edge)))
            {ClearAim();return;}
            f.enemy=f.hasEdge=true;f.rimX=edge.x;f.rimY=edge.y;
            f.dx=end.x-center.x;f.dy=end.y-center.y;
            tracker.Measure(ref f,end.x,end.y,Time.fixedDeltaTime);

            // Check the body path (not the blade) for this step before adding
            // any assisted travel. Never extend a grounded step across a lip.
            var b=box.bounds;
            Vector2 dir=Vector2.right*facing,mid=b.center;
            float step=motor.EarlySpeed*Time.fixedDeltaTime+.06f;
            slashHazards.Clearance(World,box,dir,step+.10f,out string risk);
            f.edge=risk!=null ||
                Surface(mid,new Vector2(.04f,b.size.y*.74f),dir,b.extents.x+step) ||
                (f.grounded && !Surface(mid+dir*(step+b.extents.x*.6f),
                    new Vector2(.12f,.04f),Vector2.down,b.extents.y+.55f));
        }
    }
    internal sealed partial class SageMotor
    {
        internal bool EarlyStart=>stage==Stage.Draw1 || stage==Stage.Draw2;
        internal bool ReadEarly=>Responsive && (skill==Skill.First || skill==Skill.Second) &&
            ((EarlyStart && clock+Epsilon>=Span(stage)) || (earlyLock &&
                (stage==Stage.Cut1A || stage==Stage.Step2 ||
                  ((stage==Stage.Cut1B || stage==Stage.Cut2A) && clock+Epsilon<Span(stage)))));
        internal string EarlyMode {get;private set;}="free";
        internal float EarlyGap {get;private set;}=-1;
        internal float EarlyGoal {get;private set;}=-1;
        internal float EarlyReach {get;private set;}=-1;
        bool earlyLock;
        internal float EarlySpeed=>(skill==Skill.First?StepOne:StepTwo)*(FlightOptions.EarlyStepPct.Value/100f);

        // S2 and S3 are the forward-facing shapes in the mirrored nail
        // hierarchy. Intersect the actual polygon at the contact height.
        float SliceReach(float y,float radius)
        {
            float scale=radius/Radius;
            var poly=skill==Skill.First?S2:S3;
            float ordinate=y/scale,reach=0;
            for(int i=0,j=poly.Length-1;i<poly.Length;j=i++)
            {
                var a=poly[j];var b=poly[i];
                if((a.y>ordinate)==(b.y>ordinate))continue;
                float t=(ordinate-a.y)/(b.y-a.y);
                reach=Math.Max(reach,-(a.x+(b.x-a.x)*t));
            }
            return scale*reach;
        }
        internal bool EarlyRange(float x,float y,float radius)
        {
            float blade=SliceReach(y,radius);
            float duration=skill==Skill.First?FirstA+FirstB:SecondA+SecondB;
            return x>=-.05f && blade>.70f && x<=blade+duration*EarlySpeed;
        }

        void SpaceEarly(Sensors f,float dt,ref Pose p)
        {
            if(!(skill==Skill.First && (stage==Stage.Cut1A || stage==Stage.Cut1B) ||
                skill==Skill.Second && (stage==Stage.Step2 || stage==Stage.Cut2A)))return;
            float x=(f.hasEdge?f.rimX:f.dx)*face,y=f.hasEdge?f.rimY:f.dy;
            if(entry && (stage==Stage.Cut1A || stage==Stage.Step2))
            {
                earlyLock=f.enemy && f.dx*face>=-.05f && EarlyRange(x,y,f.Reach);
                EarlyMode="free";EarlyGap=EarlyGoal=EarlyReach=-1;
            }
            if(!earlyLock)return;
            // Losing, defeating, or passing a target must not restore the
            // full lunge partway through a swing. No mid-swing retargeting.
            p.vx=0;
            if(EarlyMode=="lost" || !f.enemy || f.dx*face<-.05f || !EarlyRange(x,y,f.Reach))
            {
                EarlyMode="lost";EarlyGap=EarlyGoal=EarlyReach=-1;
                return;
            }
            EarlyGap=Math.Max(0,x);
            EarlyReach=SliceReach(y,f.Reach);
            float ratio=(skill==Skill.First?FlightOptions.FirstGapPct.Value:FlightOptions.SecondGapPct.Value)/100f;
            EarlyGoal=Math.Min(EarlyReach-.25f,Math.Max(.85f,EarlyReach*ratio));
            if(f.axisX*face<-.35f){EarlyMode="brake";return;}
            if(f.edge || f.Blocked(face)){EarlyMode="blocked";return;}
            float lead=Clamp(f.leadX*face,-.4f,.4f);
            float amount=Math.Min(x-.78f,x+lead-EarlyGoal);
            if(amount<=.02f){EarlyMode="near";return;}
            float remaining=Span(stage)-clock;
            if(stage==Stage.Cut1A)remaining+=FirstB;
            if(stage==Stage.Step2)remaining+=SecondB;
            float normal=skill==Skill.First?StepOne:StepTwo;
            float speed=Math.Min(EarlySpeed,amount/Math.Max(dt,remaining*.78f));
            p.vx=face*speed;
            EarlyMode=amount>normal*remaining?"reach":"space";
        }
    }
}
