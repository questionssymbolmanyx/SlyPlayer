using System;
using UnityEngine;

namespace GodhomeSage
{
    internal static class FourthAimTests
    {
        static void Check(bool test,string context)
        {
            if(!test)throw new Exception("Fourth aiming: "+context);
        }
        internal static void Run()
        {
            int runs=0;
            foreach(int direction in new[]{-1,1})
            foreach(float scale in new[]{1f/1.2f,1f,1.4f,1.75f})
            foreach(float dt in new[]{.01f,1f/60f,.02f})
            {
                var plan=new FourthAim();
                plan.Begin(direction,0);
                float y=1.1f*scale;
                float reach=FourthAim.ReachAt(y,scale);
                Check(HitShape.InFourthBlade(new Vector2((reach-.005f)*direction,y),direction,scale),"slice interior");
                Check(!HitShape.InFourthBlade(new Vector2((reach+.005f)*direction,y),direction,scale),"slice exterior");
                Check(plan.Approach(direction*1.1f,y,scale,.16f,dt)==0,"near");
                Check(plan.Approach(direction*14.86f,y,scale,.04f,dt)==0,"#1366 no chase");
                Check(plan.Approach(direction*4.41f,8.76f,scale,.10f,dt)==0,"#85 target above landing");
                Check(plan.Approach(direction*4f,-4f*scale,scale,.10f,dt)==0,"below floor");
                float x=direction*(reach+.92f);
                for(float t=.18f;t>.0005f;t-=dt)
                {
                    float v=plan.Approach(x,y,scale,t,dt);
                    Check(v*direction>=0 && Math.Abs(v)<=FourthAim.MaxSpeed+.0001f,"bounded velocity");
                    x-=v*dt;
                    plan.travel+=Math.Abs(v)*dt;
                }
                Check(plan.travel<=FourthAim.MaxTravel+.0001f && x*direction>1,"bounded travel");
                Check(HitShape.InFourthBlade(new Vector2(x,y),direction,scale),"within natural sweep");
                Check(plan.Orient(direction,true,true)==direction,"ambiguous keeps face");
                Check(plan.Orient(direction,false,false)==direction,"no overlap");
                plan.Begin(direction,direction);
                plan.Input(direction);
                Check(plan.Orient(direction,false,true)==-direction,"#1358 crossing with carried direction");
                plan.Input(0);
                plan.Input(-direction);
                Check(plan.Orient(-direction,false,true)==-direction,"fresh input takes priority");
                Check(plan.Approach(x,y,scale,.16f,dt)==0,"manual drift");
                plan.Begin(direction,-direction);
                Check(plan.manual && plan.Orient(-direction,false,true)==-direction,"braking");
                plan.Begin(direction,0);
                Check(!plan.manual && plan.travel==0,"new drop");
                var pos=new Vector2(100,20);
                Check(plan.Predict(pos,dt,.18f).sqrMagnitude==0,"first sample");
                pos.x+=dt*direction*22;
                float forward=plan.Predict(pos,dt,.18f).x;
                Check(forward*direction>0 && Math.Abs(forward)<=1.1001f,"lead");
                pos.x+=dt*direction*22;
                Check(Math.Abs(plan.Predict(pos,dt,.01f).x)<.23f,"lead capped at impact time");
                pos.x-=8;
                Check(plan.Predict(pos,dt,.18f).sqrMagnitude==0,"no teleport extrapolation");
                plan.BeginDive(0);
                float takeoff=direction*18f;
                Check(plan.BrakeLeap(takeoff,5f*direction,dt)==takeoff,"unchanged distant jump");
                float brake=plan.BrakeLeap(takeoff,1.5f*direction,dt);
                Check(brake*direction>0 && brake*direction<18,"brake before crossing");
                Check(plan.BrakeLeap(takeoff,-.1f*direction,dt)==0,"#1036 crossed under jump");
                Check(plan.BrakeLeap(takeoff,7f*direction,dt)==0,"no renewed lunge");
                Check(plan.Orient(direction,false,true)==-direction,"#1493 face crossed target on landing");
                plan.BeginDive(direction);
                Check(plan.BrakeLeap(takeoff,-direction,dt)==takeoff,"explicit launch bypass");
                Check(plan.Orient(direction,false,true)==direction,"explicit dive direction");
                var rim=new Vector2(1.65f*direction,-7f);
                Check(plan.Intercept(rim,10,40,dt)==0,"no manual interception");
                plan.BeginDive(0);
                Check(plan.Intercept(new Vector2(direction,2),10,40,dt)==0,"already above");
                Check(plan.Intercept(new Vector2(direction,-12),10,40,dt)==0,"below floor");
                Check(plan.Intercept(new Vector2(4*direction,-7),10,40,dt)==0,"too far for stab");
                Check(plan.Intercept(new Vector2(.7f*direction,-3),10,40,dt)==0,"inside stab");
                Check(plan.Intercept(new Vector2(1.65f*direction,-.2f),10,40,dt)==0,"too late for stab");
                for(float drop=10;rim.y<.6f;drop-=dt*40)
                {
                    float v=plan.Intercept(rim,drop,40,dt);
                    Check(v*direction>=0 && Math.Abs(v)<=8.0001f,"no reversal or acceleration");
                    rim.x-=v*dt;rim.y+=40*dt;
                    plan.travel+=Math.Abs(v)*dt;
                }
                Check(plan.travel<=1.1501f && Math.Abs(rim.x)<=.9f,"inside fixed plunge core");
                plan.Input(-direction);
                Check(plan.Intercept(new Vector2(direction,-5),10,40,dt)==0,"manual release of assist");
                runs++;
            }
            Console.WriteLine("Fourth / plunge aim: "+runs+" mirrored reach, crossing, launch brake, interception, manual override and prediction tests passed.");
        }
    }
}
