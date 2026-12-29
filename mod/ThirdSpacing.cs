using System;
using UnityEngine;
using static GodhomeSage.Tuning;

namespace GodhomeSage
{
    internal sealed partial class Player
    {
        // A second swing covers several body lengths. Reacquire at the
        // takeoff tick, never inherit its stale lock or steer to a new enemy
        // halfway through the spin. Use the same origin and radius as HitShape.
        void ThirdTarget(ref Sensors f,Vector2 center)
        {
            f.reach=active?.SpinRadius??Radius;
            bool first=motor.ThirdTakeoff;
            int face=motor.face;
            if(first)
            {
                ClearAim();
                int n=World.OverlapCircle(center,13f+f.Reach,enemies,nearby);
                float best=float.MaxValue;
                for(int i=0;i<n;i++)
                {
                    var c=nearby[i];nearby[i]=null;
                    if(!c || c.transform.IsChildOf(hero.transform))continue;
                    var h=c.GetComponentInParent<HealthManager>();
                    if(!Alive(h,c) || (h.SendDamageTo && (h.SendDamageTo.isDead || h.SendDamageTo.hp<=0)) ||
                       (h.hp>=9999999 && h.name=="Pierce Dmg Receiver"))continue;
                    Vector2 d=(Vector2)c.bounds.center-center;
                    Vector2 rim=c.ClosestPoint(center)-center;
                    if(!SageMotor.ThirdInRange(rim.x,rim.y,face,f.Reach))continue;
                    float score=rim.sqrMagnitude+.03f*Math.Min(100,d.sqrMagnitude);
                    if(d.x*face<-.35f)score+=10;
                    if(score>=best || !Sight(center,center+rim))continue;
                    best=score;target=c;victim=h;
                }
            }
            if(!Alive(victim,target) || (victim.SendDamageTo && (victim.SendDamageTo.isDead || victim.SendDamageTo.hp<=0)))
            {if(!first)ClearAim();return;}
            var end=(Vector2)target.bounds.center;
            Vector2 edge=target.ClosestPoint(center)-center;
            if(!first && (edge.sqrMagnitude>256 || !Sight(center,center+edge)))
            {ClearAim();return;}
            f.enemy=f.hasEdge=true;f.rimX=edge.x;f.rimY=edge.y;
            f.dx=end.x-center.x;f.dy=end.y-center.y;
            tracker.Measure(ref f,end.x,end.y,Time.fixedDeltaTime);
        }
    }

    internal sealed partial class SageMotor
    {
        internal bool ThirdTakeoff=>(stage==Stage.Draw3 && clock+Epsilon>=Span(Stage.Draw3)) ||
            (stage==Stage.Rise && entry);
        internal bool ReadThird=>Responsive && (ThirdTakeoff || (stage==Stage.Rise && ThirdAdjusted));
        internal bool ThirdAdjusted {get;private set;}
        internal string ThirdMode {get;private set;}="free";
        bool thirdHigh,thirdManual;
        float thirdX0,thirdY0,highGap;
        internal static bool ThirdInRange(float x,float y,int facing,float radius)
        {
            // Outside the original flight envelope keep the original leap.
            float ahead=x*facing,rx=Math.Max(0,ahead-7.8f),ry=Math.Max(0,y-9.4f);
            float margin=Math.Max(.75f,radius-.65f);
            return ahead>=-Math.Min(2f,margin) && y>=-Math.Min(2.25f,margin*.72f) &&
                rx*rx+ry*ry<=margin*margin;
        }
        void SpaceThird(Sensors f,float dt)
        {
            if(entry)
            {
                ThirdAdjusted=Responsive && f.enemy && ThirdInRange(f.hasEdge?f.rimX:f.dx,f.hasEdge?f.rimY:f.dy,face,f.Reach);
                thirdManual=false;
                highGap=Math.Max(1.16f,(f.hasEdge?f.rimY:f.dy)-.80f);
                thirdHigh=(f.hasEdge?f.rimY:f.dy)>1.35f;
                ThirdMode=!ThirdAdjusted?"free":thirdHigh?"high":"low";
                thirdX0=f.x;thirdY0=f.y;
            }
            if(!ThirdAdjusted)return;
            if(clock+Epsilon>=FlightOptions.ThirdSteerMs.Value/1000f && f.axisX*face<-.35f)thirdManual=true;
            if(!f.enemy)
            {
                ThirdMode="lost";ThirdAdjusted=false;
                return; // decay from the last safe velocity, no new launch
            }
            float x=(f.hasEdge?f.rimX:f.dx)*face;
            float y=f.hasEdge?f.rimY:f.dy;
            float goal=Math.Max(.72f,f.Reach-Clamp(f.Reach*(FlightOptions.ThirdInsetPct.Value/100f),.38f,.85f));
            float lead=Clamp(f.leadX*face,-.55f,.55f);
            float dy=y+Clamp(f.leadY,-.32f,.32f);
            // On low targets approach the upper outside of the hurtbox.
            // On overhead targets stay below it. Reserve more vertical room
            // when already close enough that a forward step would cross it.
            float side=Clamp(x+lead,0,goal*.68f);
            float vertical=(float)Math.Sqrt(Math.Max(0,goal*goal-side*side));
            float up=thirdHigh?dy-Math.Min(vertical,highGap):dy+vertical;
            float lateral=goal*.68f;
            // For a high target also approach horizontally while still low.
            if(thirdHigh && y>goal)lateral=goal*.48f;
            if(!thirdHigh && y<0)
                lateral=Math.Min(lateral,(float)Math.Sqrt(Math.Max(0,goal*goal-y*y)));
            float advance=Math.Max(0,x+lead-lateral);
            float ageFactor=Retain(ThirdDrag,clock+dt);
            float xCap=Math.Max(7,ThirdX*ageFactor);
            float yCap=Math.Max(5,ThirdY*ageFactor);
            // Relax smoothly into blade range. Do not teleport, dive, cross
            // the target, or override the player's reverse brake.
            float rate=(1f-(float)Math.Exp(-17f*dt))/dt;
            if(!thirdManual)
            {
                float available=Math.Max(0,7.85f-(f.x-thirdX0)*face);
                float vx=Math.Min(Math.Min(xCap,available/dt),Math.Max(0,x-.95f)/dt);
                sx=face*Math.Min(vx,Math.Max(0,advance-.025f)*rate);
                if(f.Blocked(sx))sx=0;
            }
            else ThirdMode="manual";
            float lift=Math.Min(Math.Max(0,9.41f-f.y+thirdY0)/dt,yCap);
            sy=f.roof?0:Math.Min(lift,Math.Max(0,up-.025f)*rate);
        }
    }
}
