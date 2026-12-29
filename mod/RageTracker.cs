using System;

namespace GodhomeSage
{
    // Fixed-step measurements from the selected collider only. This is
    // independent of recording, radar settings and their sampling interval.
    internal sealed class RageTracker
    {
        internal static float LeadSeconds=>FlightOptions.AimLeadMs.Value/1000f;
        internal static float Score(Sensors f,float dx,float dy,int facing)
        {
            float d2=dx*dx+dy*dy;
            if(d2<=3.62f*3.62f)return d2;
            float stick=f.axisX*f.axisX+f.axisY*f.axisY;
            if(stick<=.35f*.35f)return dx*facing<-.5f?d2*2.25f:d2;
            // In a crowd prefer the stick direction. Keep a lone target
            // available for a turn-around, including one behind the hero.
            float dot=(f.axisX*dx+f.axisY*dy)/(float)Math.Sqrt(stick*d2);
            return d2*(1f+(FlightOptions.AimBiasPct.Value/100f)*(1f-Math.Min(1f,dot)));
        }

        bool seen,hasVelocity;
        float x,y,vx,vy;
        internal void Reset(){seen=hasVelocity=false;vx=vy=0;}
        internal void Measure(ref Sensors f,float px,float py,float dt)
        {
            f.leadX=f.leadY=0;
            float dx=px-x,dy=py-y;
            x=px;y=py;
            if(!seen || dt<=0 || dt>.05f || dx*dx+dy*dy>40f*40f*dt*dt)
            {
                seen=true;hasVelocity=false;
                return;
            }
            float blend=hasVelocity?1f-(float)Math.Pow(FlightOptions.AimSmoothingPct.Value/100d,dt/.02f):1f;
            vx+=(dx/dt-vx)*blend;vy+=(dy/dt-vy)*blend;hasVelocity=true;
            float speed2=vx*vx+vy*vy;
            if(speed2<.25f || f.Distance<=3.62f)return;
            float ahead=LeadSeconds;
            if(speed2*ahead*ahead>1.2f*1.2f)ahead=1.2f/(float)Math.Sqrt(speed2);
            f.leadX=vx*ahead;f.leadY=vy*ahead;
        }
    }
}
