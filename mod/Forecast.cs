using System;
using System.Collections.Generic;

namespace GodhomeSage
{
    // All forecasts use the simulation clock. No sampling calls into the input
    // controller or mutates a motor, a rigid body or an enemy FSM.
    internal struct MotionEstimate
    {
        internal bool valid;
        internal double vx,vy,px,py,closest,miss;
        internal double? eta;
        internal static double Distance(double x,double y)=>Math.Sqrt(x*x+y*y);
        internal static MotionEstimate Project(EnemySample prev,EnemySample now,double spanMs,double horizonMs,double range)
        {
            var q=new MotionEstimate();
            if(spanMs<1 || spanMs>360 || prev.uid!=now.uid || prev.colliderId!=now.colliderId || horizonMs<=0)return q;
            double span=spanMs*.001,horizon=horizonMs*.001;
            double x=now.dx,y=now.dy;
            double vx=(x-prev.dx)/span,vy=(y-prev.dy)/span;
            q.vx=(now.x-prev.x)/span;q.vy=(now.y-prev.y)/span;
            // Don't bridge teleport-like jumps, a different hurtbox or a room warp.
            if(Distance(q.vx,q.vy)>100 || Distance(vx,vy)>180 ||
               Distance(q.vx*span,q.vy*span)>12 || double.IsNaN(vx+vy+q.vx+q.vy))return default;
            q.valid=true;q.px=now.x+q.vx*horizon;q.py=now.y+q.vy*horizon;
            double v2=vx*vx+vy*vy,dot=x*vx+y*vy,c=x*x+y*y-range*range;
            double best=v2<.000001?0:Math.Max(0,Math.Min(horizon,-dot/v2));
            q.closest=1000*best;q.miss=Distance(x+vx*best,y+vy*best);
            if(c<=0)q.eta=0;
            else if(v2>.000001 && dot<0)
            {
                double d=dot*dot-v2*c;
                if(d>=0)
                {
                    double enter=c/(-dot+Math.Sqrt(d));
                    if(enter<=horizon+.000001)q.eta=1000*enter;
                }
            }
            return q;
        }
    }
    internal sealed class EnemyTrack
    {
        // Median of the last five fully observed visits. Discard the first
        // state after acquisition, which may have begun outside the scan.
        sealed class Visits
        {
            readonly double[] times=new double[5],sorted=new double[5];
            int n,cursor;
            internal void Add(double value)
            {
                times[cursor]=value;cursor=(cursor+1)%5;n=Math.Min(5,n+1);
            }
            internal double? Median()
            {
                if(n<3)return null;
                Array.Copy(times,sorted,n);Array.Sort(sorted,0,n);
                return (sorted[n/2]+sorted[(n-1)/2])*.5;
            }
        }
        readonly Dictionary<string,Visits> visits=new Dictionary<string,Visits>(StringComparer.Ordinal);
        internal EnemySample sample;
        internal MotionEstimate forecast;
        internal int seen;
        internal double at;
        internal double? error,observedAge,stateEta,stateExpected,stateActual;
        internal string finishedState;
        double start,forecastAt,predX,predY;
        double? duration;
        bool fullState,checking;
        internal void Reset()
        {
            visits.Clear();sample=default;seen=0;forecast=default;
            fullState=checking=false;duration=error=observedAge=stateEta=stateExpected=stateActual=null;
            finishedState=null;
        }
        internal void Observe(EnemySample next,int scan,double now,int horizon,double range,bool predict,bool verify)
        {
            bool continuous=seen>0 && seen+1==scan && sample.uid==next.uid && sample.name==next.name && now>at && now-at<=360;
            if(!continuous)Reset();
            error=stateExpected=stateActual=observedAge=stateEta=null;finishedState=null;
            forecast=continuous && predict?MotionEstimate.Project(sample,next,now-at,horizon,range):default;
            if(!forecast.valid)checking=false;
            if(verify && checking && now>=forecastAt+horizon-.0001)
            {
                // Interpolate the two observations spanning the requested horizon.
                double alpha=Math.Min(1,Math.Max(0,(forecastAt+horizon-at)/(now-at)));
                double x=sample.x+(next.x-sample.x)*alpha,y=sample.y+(next.y-sample.y)*alpha;
                error=MotionEstimate.Distance(x-predX,y-predY);checking=false;
            }
            if(verify && forecast.valid && !checking)
            {
                forecastAt=now;predX=forecast.px;predY=forecast.py;checking=true;
            }
            if(!continuous || next.state!=sample.state)
            {
                if(continuous && predict && fullState && !string.IsNullOrEmpty(sample.state) && !string.IsNullOrEmpty(next.state))
                {
                    if(duration.HasValue && verify)
                    {
                        finishedState=sample.state;stateExpected=duration;stateActual=now-start;
                    }
                    if(!visits.TryGetValue(sample.state,out var bin) && visits.Count<48)
                        visits[sample.state]=bin=new Visits();
                    bin?.Add(now-start);
                }
                start=now;fullState=continuous && !string.IsNullOrEmpty(sample.state) && !string.IsNullOrEmpty(next.state);
                duration=predict && fullState && visits.TryGetValue(next.state,out var history)?history.Median():null;
            }
            if(!string.IsNullOrEmpty(next.state))
            {
                observedAge=now-start;
                if(duration.HasValue && duration.Value>=now-start)stateEta=duration.Value-(now-start);
            }
            sample=next;seen=scan;at=now;
        }
    }
    internal static class BladeTiming
    {
        // Call just after Motor.Step. clock already includes the next step.
        // Only project deterministic portions. Approach, tracking, flight and
        // contact-dependent moves wait until they reach a timed stage.
        // Once both presses are known, the path to the first spinning tick
        // is deterministic unless interrupted or the branch becomes unavailable.
        internal static double? QueuedRise(SageMotor m,double dt)
        {
            if(m.stage==Stage.Draw3)return Wait(m,dt);
            if(dt<=0 || !m.Live ||
               !(m.skill==Skill.First && m.queued==2 || m.skill==Skill.Second && m.queued==1))return null;
            double left=dt-m.clock;
            switch(m.stage)
            {
                case Stage.Draw1:left+=m.Span(Stage.Draw1);goto case Stage.Cut1A;
                case Stage.Cut1A:left+=m.Span(Stage.Cut1A);goto case Stage.Cut1B;
                case Stage.Cut1B:left+=m.Span(Stage.Cut1B);goto case Stage.Follow1;
                case Stage.Follow1:left+=m.Span(Stage.Follow1);goto case Stage.Draw2;
                case Stage.Draw2:left+=m.Span(Stage.Draw2);goto case Stage.Step2;
                case Stage.Step2:left+=m.Span(Stage.Step2);goto case Stage.Cut2A;
                case Stage.Cut2A:left+=m.Span(Stage.Cut2A);goto case Stage.Cut2B;
                case Stage.Cut2B:left+=m.Span(Stage.Cut2B);goto case Stage.Follow2;
                case Stage.Follow2:
                    left+=m.Span(Stage.Follow2);
                    if(m.Responsive)left+=m.Span(Stage.Draw3);
                    break;
                default:return null;
            }
            return Math.Max(1,Math.Ceiling((left-.00001)/dt))*dt*1000;
        }
        internal static double? Wait(SageMotor m,double dt)
        {
            if(!m.Live || dt<=0)return null;
            double left=m.Span(m.stage)-(m.clock-dt);
            switch(m.stage)
            {
                case Stage.Draw1:case Stage.Draw3:case Stage.Step2:case Stage.Brake:
                case Stage.CycReady:break;
                case Stage.Draw2:left+=m.Span(Stage.Step2);break;
                case Stage.CycLoad:left+=m.Span(Stage.CycReady);break;
                default:return null;
            }
            return Math.Max(1,Math.Ceiling((left-.00001)/dt))*dt*1000;
        }
    }
}
