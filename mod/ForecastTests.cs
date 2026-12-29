using System;
using GodhomeSage;

partial class Test
{
    static void TestForecast()
    {
        EnemySample Unit(float x,float dx,string state="Idle")=>
            new EnemySample{uid=5,name="unit",hp=20,x=x,dx=dx,state=state};
        var a=Unit(6,6);var b=Unit(5,4);
        var m=MotionEstimate.Project(a,b,100,250,2);
        Ok(m.valid && m.vx==-10 && m.px==2.5,"enemy forecast");
        Near((float)m.eta.Value,100,.001f,"relative velocity crossing");
        Near((float)m.closest,200,.001f,"relative closest");
        Near((float)m.miss,0,.001f,"closest distance");
        Ok(!MotionEstimate.Project(b,a,100,250,2).eta.HasValue,"opening gap");
        Ok(!MotionEstimate.Project(a,b,100,60,2).eta.HasValue,"outside horizon");
        Ok(!MotionEstimate.Project(a,a,100,250,2).eta.HasValue,"stationary far");
        Ok(MotionEstimate.Project(b,b,100,250,5).eta==0,"stationary close");
        a.dy=b.dy=2;Near((float)MotionEstimate.Project(a,b,100,250,2).eta.Value,200,.001f,"tangent");
        a.dy=b.dy=2.1f;Ok(!MotionEstimate.Project(a,b,100,250,2).eta.HasValue,"near miss");
        Ok(!MotionEstimate.Project(a,b,0,250,2).valid,"zero time");
        Ok(!MotionEstimate.Project(a,Unit(30,30),100,250,2).valid,"teleport");
        Ok(!MotionEstimate.Project(a,b,500,250,2).valid,"pause");
        var tr=new EnemyTrack();
        void Track(int n,float x,string st="Idle")=>tr.Observe(Unit(x,x,st),n,n*100,150,3,true,true);
        Track(1,8);Ok(!tr.forecast.valid,"one point");
        Track(2,7);Track(3,6);Track(4,5);
        Near((float)tr.error.Value,0,.001f,"interpolated validation");
        Track(5,6);Track(6,7);Near((float)tr.error.Value,3,.001f,"turn error");
        Track(7,40);Ok(!tr.forecast.valid && !tr.error.HasValue,"warp reset");
        Track(9,42);Ok(!tr.forecast.valid,"gap reset");
        tr.Reset();Track(1,0);
        int scan=2;
        for(int i=0;i<3;i++)
        {
            Track(scan++,0,"windup");Ok(!tr.stateEta.HasValue,"don't guess from incomplete samples");
            Track(scan++,0,"windup");Track(scan++,0,"idle");
        }
        Track(scan++,0,"windup");Ok(tr.stateEta==200,"repeated state prediction");
        Track(scan++,0,"windup");Ok(tr.stateEta==100,"state countdown");
        Track(scan++,0,"idle");Ok(tr.stateActual==tr.stateExpected && tr.finishedState=="windup","state forecast check");
        tr.Reset();Track(1,0,"windup");Ok(!tr.stateEta.HasValue,"scene reset");
        foreach(bool fast in new[]{false,true})
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(Skill skill in new[]{Skill.First,Skill.Second,Skill.Rage,Skill.Whirl})
        {
            var trial=new Trial();trial.m.Responsive=fast;
            if(skill==Skill.Rage){trial.f.enemy=true;trial.tx=3;}
            trial.Begin(skill);
            double? wait=null;
            int tick=0,prediction=-1;
            for(;tick<300 && trial.m.Live;tick++)
            {
                trial.Tick(dt);
                if(trial.seen.Count>1)break;
                var eta=BladeTiming.Wait(trial.m,dt);
                if(!wait.HasValue && eta.HasValue){prediction=tick;wait=eta;}
            }
            Ok(wait.HasValue && tick<300 && trial.seen.Count>1,"armed timed stage");
            Near((float)wait.Value,(tick-prediction)*dt*1000,.05f,"blade ETA "+skill);
        }
        var old=Unit(1,1);old.colliderId=43;
        Ok(!MotionEstimate.Project(old,Unit(2,2),100,200,4).valid,"changed hitbox");
        foreach(bool fast in new[]{false,true})
        foreach(float dt in new[]{.02f,.01f,1f/60})
        {
            var chain=new Trial();chain.m.Responsive=fast;chain.Begin(Skill.First);
            chain.m.Queue();chain.m.Queue();
            int i=0;double? target=null;
            for(;i<300;i++)
            {
                chain.Tick(dt);
                if(chain.m.stage==Stage.Rise)break;
                var left=BladeTiming.QueuedRise(chain.m,dt);
                Ok(left.HasValue,"queued rise ETA");
                if(!target.HasValue)target=left;
                Near((float)(i*dt*1000+left.Value),(float)target.Value,.1f,"stable queued ETA");
            }
            Near(i*dt*1000,(float)target.Value,.1f,"third opening");
        }
        var fly=new Trial();fly.Begin(Skill.Rage);fly.Tick();
        Ok(!BladeTiming.Wait(fly.m,.02).HasValue,"no ETA from dynamic flight");
        Console.WriteLine("Forecast checks: relative motion, horizon, misses, state history, teleport/reset and 24 blade schedules passed.");
    }
}
