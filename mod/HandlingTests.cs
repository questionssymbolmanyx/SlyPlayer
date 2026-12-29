using System;
using System.IO;
using System.Linq;
using System.Globalization;
using GodhomeSage;

partial class Test
{
    static float At(Trial t,Stage stage)
    {
        Ok(t.entered.Contains(stage),"missing "+stage);
        return t.entered.TakeWhile(s=>s!=stage).Sum(s=>t.times[s]);
    }
    static Trial Profile(bool fast,Skill skill,bool chain=false,float dt=.02f)
    {
        var t=new Trial();
        t.m.Responsive=fast;t.Begin(skill,1);
        if(chain){t.m.Queue();t.m.Queue();}
        t.Run(dt);
        return t;
    }
    static void TestCounterPress()
    {
        Ok(CounterPress.Plain(true,true,false,false,0,.2f),"plain grounded J");
        Ok(!CounterPress.Plain(false,true,false,false,0,0) &&
            !CounterPress.Plain(true,false,false,false,0,0) &&
            !CounterPress.Plain(true,true,true,false,0,0) &&
            !CounterPress.Plain(true,true,false,true,0,0) &&
            !CounterPress.Plain(true,true,false,false,-1,0) &&
            !CounterPress.Plain(true,true,false,false,0,1),"exclude F7 air conflict plunge and directional J");
        var key=new CounterPress();
        var choice=new PressChoice();
        // Lead to actual counter finish and total hold in seconds, from
        // 2.67.2 #381, #416, #469. Keep held native arts on their own timer.
        foreach(var sample in new[]{(.100001,.1333,"tap"),(.041665,.1375,"tap"),
            (.020831,.1083,"tap"),(.074925,.645,"release"),(.037505,1.225,"release")})
        {
            key.Arm(10,1,381);
            double end=10+sample.Item1;
            Ok(!key.Take(10,true,true) && key.Active,"no J during return");
            Ok(key.Finish(end,true) && !key.Finish(end,true),"one finish");
            Ok(!key.Take(end,true,false) && key.Active,"await control");
            double start=key.Start;
            Ok(key.Take(end+.008,true,true) && !key.Take(end+.016,true,true),"one transfer");
            choice.Begin(start,.45f,true);choice.StartDraw(end+.008);
            choice.Sample(end+.008);
            Near(choice.DrawAge,0,.00001f,"finish is not a free draw");
            choice.Sample(10+sample.Item2);
            Near(choice.DrawAge,(float)(10+sample.Item2-end-.008),.00001f,"count visible anticipation only");
            Ok(choice.Decide((float)(sample.Item2-sample.Item1))==sample.Item3,"counter hold "+sample.Item2);
        }
        key.Arm(10,1,1);
        Ok(key.Finish(10.11,true) && key.Take(10.16,true,true),"counter J inclusive boundaries");
        foreach(double age in new[]{-.01,0,.11001,.433})
        {
            key.Arm(10,1,1);
            Ok(!key.Finish(10+age,true) && !key.Active,"no outside J "+age);
        }
        key.Arm(10,1,1);
        Ok(!key.Finish(10.03,false) && !key.Active,"early release");
        foreach(int why in new[]{0,1,2})
        {
            key.Arm(10,1,1);
            Ok(key.Finish(10.06,true),"counter J crossing");
            if(why==0)key=default; // interrupted
            Ok(!key.Take(why==2?10.11001:10.065,why!=1,true) && !key.Active,"cancel release timeout "+why);
        }
        key.Arm(10,1,1);key.Arm(10.02,2,2);
        Ok(key.Id==2 && key.Frame==2 && key.Finish(10.12,true) && key.Take(10.12,true,true),
            "fresh edge replaces old key");
        choice.Begin(10,.45f,true);choice.Sample(10.42);
        Near(choice.DrawAge,.42f,.00001f,"no stale lock deduction");
        Ok(choice.Decide(.32f)=="short","no charge credit for locked frames");
        Console.WriteLine("Counter J: held through finish, 110 ms lead, no replay or free charge.");
    }
    static void TestGuidance()
    {
        foreach(float dt in new[]{.02f,.01f,1f/60})
        {
            var t=new Trial{tx=4};t.f.enemy=true;t.m.Responsive=true;t.Begin(Skill.Rage);
            t.Tick(dt);
            var wait=BladeTiming.Wait(t.m,dt);
            Ok(wait.HasValue,"brake prediction");
            int i=0;
            while(t.m.stage==Stage.Brake && i<30){t.Tick(dt);i++;}
            Near(i*dt*1000,(float)wait.Value,.1f,"phase opening forecast");
            Near(t.times[Stage.Brake],.12f,dt+.0001f,"targeted F7");
            while(t.m.stage==Stage.Frenzy){Ok(!t.m.CanReattack,"no mid-spin cancel");t.Tick(dt);}
            Near(t.times[Stage.Frenzy],.5f,dt+.0001f,"phase active window");
            Ok(t.m.CanReattack,"F7 recovery cancel");t.Run(dt);
        }
        var axis=new Sensors{axisX=-1};
        Ok(RageTracker.Score(axis,-13,0,1)<RageTracker.Score(axis,9,0,1),"direction over facing");
        Ok(RageTracker.Score(axis,-13,0,1)>RageTracker.Score(axis,2,0,1),"point blank priority");
        var lead=new RageTracker();axis.dx=10;
        lead.Measure(ref axis,30,40,.02f);
        lead.Measure(ref axis,30,40.2f,.02f);
        Near(axis.leadY,.6f,.001f,"60 ms lead");
        for(int i=1;i<=7;i++)lead.Measure(ref axis,30,40.2f+i*.7f,.02f);
        Near(axis.leadY,1.2f,.001f,"lead cap");
        lead.Measure(ref axis,90,90,.02f);Near(axis.leadY,0,0,"teleport");
        lead.Reset();lead.Measure(ref axis,90.2f,90,.02f);Near(axis.leadX,0,0,"target change");
        foreach(int sign in new[]{-1,1})
        {
            var late=new Trial{tx=sign*24};late.f.held=true;late.m.Responsive=true;
            late.f.axisX=sign;late.Begin(Skill.Rage,sign);
            for(int i=0;i<21;i++){if(i==15)late.f.enemy=true;late.Tick();}
            late.f.held=false;
            while(late.m.stage==Stage.Fly)late.Tick();
            Ok(late.m.Extended && late.m.BrakeReason=="close" && late.f.Distance<=6.2f,"late lock");
            Ok(late.times[Stage.Fly]<=.601f && late.times[Stage.Fly]>.44f,"release cap");
            late.Run();
            var high=new Trial{tx=sign*17,ty=0};
            high.m.Responsive=high.f.enemy=true;high.Begin(Skill.Rage,sign);high.Tick();
            high.ty=6;high.Tick();
            Ok(high.f.vx*sign>32f && high.f.vy>11f && high.f.vy<13.5f,"lateral lead");
            high.m.Queue();high.Tick();
            Ok(high.m.BrakeReason=="manual","manual priority");
        }
        var lateRun=new Trial();lateRun.m.Responsive=lateRun.f.held=true;lateRun.f.axisX=1;lateRun.Begin(Skill.Rage);
        for(int i=0;i<21;i++)lateRun.Tick();
        lateRun.f.held=false;lateRun.f.enemy=true;
        for(int i=0;i<20 && lateRun.m.stage==Stage.Fly;i++){lateRun.tx=lateRun.f.x+17;lateRun.Tick();}
        Ok(lateRun.m.BrakeReason=="release" && lateRun.m.Extended && lateRun.times[Stage.Fly]<=.601f,"escaping target");
        var m=new SageMotor(1){Responsive=true};
        var f=new Sensors{held=false};m.Start(Skill.Rage,1,f);
        for(int i=0;i<3;i++){m.Step(f,.02f);Ok(m.stage==Stage.Fly,"short pause");}
        m.Step(f,.02f);Ok(m.stage==Stage.Brake && m.BrakeReason=="stalled","snagged ledge");
        var bounce=new Trial{right=4};bounce.m.Responsive=true;
        bounce.Begin(Skill.Rage);bounce.Run();Ok(bounce.entered.Contains(Stage.Bounce),"tap wall bounce");
        var chain=new Trial{tx=14,ty=1};chain.m.Responsive=chain.f.held=chain.f.enemy=true;chain.Begin(Skill.Rage);
        for(int tick=0;tick<1000;tick++)chain.Tick();
        Ok(chain.m.Live && chain.entered.Count(s=>s==Stage.Frenzy)>20,"no 3-round or 12-second limit");
        chain.f.held=false;chain.Run();
        Ok(!chain.entered.Contains(Stage.Away),"release has no forced rebound");
        PilotTests();
        TestCourse();
        TestExitAndLines();
        Console.WriteLine("F7: 120ms brake, 500ms spin, 140ms recovery, extended flight, release, turns, edge control and manual input passed.");
    }
    static void TestCourse()
    {
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int side in new[]{-1,1})
        {
            foreach(bool lateral in new[]{true,false})
            foreach(bool tangent in new[]{true,false})
            {
                var f=new Sensors{held=true,axisX=lateral?side:0,axisY=lateral?0:side,
                    left=lateral && side<0,right=lateral && side>0,
                    roof=!lateral && side>0,grounded=!lateral && side<0};
                var m=new SageMotor(87){Responsive=true};
                m.Start(Skill.Rage,side,f);m.Step(f,dt);
                Ok(m.stage==Stage.Bounce,"take contact");
                if(tangent){f.axisX=lateral?0:1;f.axisY=lateral?1:0;}
                Pose p=default;
                for(int i=0;i<32 && m.stage==Stage.Bounce;i++)p=m.Step(f,dt);
                Ok(m.stage==Stage.Fly && (lateral?p.vx:p.vy)*side<0,"kick");
                f.left=f.right=f.roof=f.grounded=false;
                var initial=p;
                for(int i=1;i*dt<=.36f;i++)
                {
                    var next=m.Step(f,dt);
                    Near(next.vx*next.vx+next.vy*next.vy,1225,.01f,"no kick speed loss");
                    if(!tangent || i*dt<.06001f)
                        Near(next.vx*initial.vx+next.vy*initial.vy,1225,.01f,"fixed kick heading");
                    if(tangent && i*dt>=.14f)
                        Near(lateral?next.vy:next.vx,35,.001f,"blend complete");
                    Ok(next.vx*p.vx+next.vy*p.vy>1170,"no abrupt direction snap");
                    p=next;
                }
                if(!tangent)
                {
                    if(lateral){f.left=side>0;f.right=side<0;}
                    else{f.grounded=side>0;f.roof=side<0;}
                    Ok(m.Step(f,dt).gravity==0 && m.stage==Stage.Bounce,"reach opposite face with old key held");
                }
                else
                {
                    f.axisX=lateral?0:-1;f.axisY=lateral?-1:0;
                    var reverse=m.Step(f,dt);
                    Near(lateral?reverse.vy:reverse.vx,-35,.001f,"fresh steering");
                }
                f.held=false;m.Step(f,dt);Ok(!m.Live,"kick release");
            }
            var ricochet=new SageMotor(13){Responsive=true};
            var c=new Sensors{held=true,grounded=true,axisY=-1};
            ricochet.Start(Skill.Rage,side,c);
            foreach(int contact in new[]{-2,-side,side})
            {
                c.grounded=contact==-2;c.left=contact==-1;c.right=contact==1;
                c.axisX=c.grounded?0:contact;c.axisY=c.grounded?-1:0;
                ricochet.Step(c,dt);
                Ok(ricochet.stage==Stage.Bounce,"ricochet contact");
                c.axisX=c.axisY=0;
                c.enemy=true;c.dx=(contact<0?13:-13);c.dy=3;
                Pose departure=default;
                for(int i=0;i<42 && ricochet.stage==Stage.Bounce;i++)departure=ricochet.Step(c,dt);
                bool third=ricochet.bounces==3;
                Ok(ricochet.CourseChange==(third?"intercept":"sector"),"floor counts for aimed third rebound");
                if(third)Near(departure.vy/departure.vx,2.5f/c.dx,.001f,"aim once at offset");
                c.left=c.right=c.grounded=false;c.dy=-5;
                for(int i=0;i<18;i++)
                    Near(ricochet.Step(c,dt).vy,departure.vy,.01f,"neutral sector holds line");
            }
            var flight=new SageMotor(19){Responsive=true};
            var free=new Sensors{held=true,grounded=true};
            flight.Start(Skill.Rage,side,free);
            var lift=flight.Step(free,dt);
            Ok(lift.vy>24 && lift.vx*side>24,"open floor 45 degree neutral launch");
            var input=new Sensors{axisX=side,axisY=1,held=true,enemy=true,dx=14*side,dy=-3};
            flight.Start(Skill.Rage,side,input);
            for(int i=0;i<30;i++)
            {
                input.dy=i%2==0?-3:4;
                var p=flight.Step(input,dt);
                Ok(p.vy>24 && p.vx*side>24,"Coral_27 and Shadow_18 crossed target");
            }
            input.axisX=input.axisY=0;input.dy=4;
            var line=flight.Step(input,dt);input.dy=-4;
            for(int i=0;i<18;i++)
            {
                var next=flight.Step(input,dt);
                Near(next.vy,line.vy,.001f,"no homing on held neutral line");
            }
            input.dx=3*side;input.dy=0;
            for(int k=0;k<120 && flight.stage!=Stage.Breathe;k++)flight.Step(input,dt);
            Ok(flight.stage==Stage.Breathe,"reach recovery");
            Pose away=default;
            for(int k=0;k<20 && flight.stage==Stage.Breathe;k++)away=flight.Step(input,dt);
            Ok(away.vx*side< -20 && away.vx*side> -33 && flight.stage==Stage.Fly,"bounded neutral launch away");
            input.axisY=1;
            Near(flight.Step(input,dt).vy,35,.01f,"override launch away");
            input.held=false;input.enemy=false;flight.Step(input,dt);
            Ok(!flight.Live,"release on away");
        }
        Console.WriteLine("F7: 24 wall, floor and roof courses, 360 ms hold, tangents, reversal, target crossing, aim and exit passed.");
    }
    static void TestExitAndLines()
    {
        int trials=0;
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int side in new[]{-1,1})
        {
            foreach(float height in new[]{7.9f,-7f,0f,-12.4f})
            for(int seed=1;seed<=12;seed++)
            {
                var m=new SageMotor(seed){Responsive=true};
                var f=new Sensors{held=true,axisX=side,right=side>0,left=side<0};
                m.Start(Skill.Rage,side,f);m.Step(f,dt);
                f.enemy=true;f.axisX=0;f.dx=-side*13;f.dy=height;
                Pose kick=default;
                for(int i=0;i<40 && m.stage==Stage.Bounce;i++)kick=m.Step(f,dt);
                Ok(kick.vx*side<0 && kick.vy*height>=0 && Math.Abs(kick.vy)<=Math.Abs(kick.vx)+.001f,"Fire L/R half-sector");
                Ok(Math.Abs(kick.vx*f.dy-kick.vy*f.dx)/35<3,"neutral sector passes target");
                trials++;
            }
            foreach(float gap in new[]{4.1f,5.6f,6.5f,7.4f,13.45f})
            foreach(float drift in new[]{0,.6f})
            {
                const float reach=5.068f;
                var m=new SageMotor(1){Responsive=true};
                var f=new Sensors{held=true,enemy=true,hasEdge=true,reach=reach,dx=side*6,rimX=side*5};
                m.Start(Skill.Rage,side,f);
                for(int i=0;i<100 && m.stage!=Stage.Breathe;i++)m.Step(f,dt);
                Ok(m.stage==Stage.Breathe,"exit recovery");
                f.leadX=side*drift;f.rimX=gap*side;f.dx=(gap+.75f)*side;
                Pose p=default;
                for(int i=0;i<30 && m.stage==Stage.Breathe;i++)p=m.Step(f,dt);
                if(gap>7.2f || (gap==6.5f && drift>.5f))
                {
                    Ok(m.stage==Stage.Fly && m.CourseChange=="chase","Bone_05 far exit");
                    Near(p.vx*side,8,.001f,"no unnecessary retreat");
                }
                else
                {
                    Ok(m.stage==Stage.Fly && p.vx*side<0,"near exit");
                    float retreat=0,prev=33;
                    for(int i=0;i<20 && m.stage==Stage.Fly && p.vx*side<0;i++)
                    {
                        float speed=-p.vx*side;
                        Ok(speed<=prev+.001f,"monotone withdrawal");prev=speed;
                        retreat+=speed*dt;f.dx-=p.vx*dt;f.rimX-=p.vx*dt;
                        p=m.Step(f,dt);
                    }
                    Ok(retreat>0 && retreat<=1.601f && prev<7,"measured exit cap, slow before turning");
                    if(m.stage==Stage.Fly)Ok(p.vx*side>=0 && p.vx*side<=8.01f,"soft rejoin");
                }
                trials++;
            }
            var late=new SageMotor(23){Responsive=true};
            var a=new Sensors{held=true,axisX=side,right=side>0,left=side<0};
            late.Start(Skill.Rage,side,a);late.Step(a,dt);a.axisX=0;
            Pose v=default;
            for(int i=0;i<40 && late.stage==Stage.Bounce;i++)v=late.Step(a,dt);
            a.right=a.left=false;
            for(int i=0;i<12;i++)v=late.Step(a,dt);
            // Place a late target 30 degrees toward the middle of the room.
            a.enemy=true;a.dx=-side*(.8660254f*Math.Abs(v.vx)+.5f*Math.Abs(v.vy))*.5f;
            a.dy=(v.vy<0?-1:1)*(.8660254f*Math.Abs(v.vy)-.5f*Math.Abs(v.vx))*.5f;
            var sight=late.Step(a,dt);
            float cosine=(sight.vx*v.vx+sight.vy*v.vy)/1225;
            Ok(cosine>.96f && cosine<.999f && late.CourseChange=="sight","late sight single deflection");
            a.dy=-a.dy;
            for(int i=0;i<9;i++)Near(late.Step(a,dt).vy,sight.vy,.001f,"no repeated tracking");
        }
        Console.WriteLine("F7: "+trials+" targeted wall and measured exit cases, late sight, ramp and steering passed.");
    }
    static void PilotTests()
    {
        foreach(float dt in new[]{.02f,.01f,1f/60})
        {
            var m=new SageMotor(1){Responsive=true};
            var f=new Sensors{held=true,axisY=1};
            m.Start(Skill.Rage,-1,f);
            for(int i=0;i<2300;i++)
            {
                int k=(i/17)%5;
                f.axisX=k==1?1:k==3?-1:k==4?1:0;
                f.axisY=k==0?1:k==2?-1:k==4?1:0;
                var p=m.Step(f,dt);
                Ok(m.Live && m.stage==Stage.Fly && p.clip==35 && p.blade==Blade.Off,"uninterrupted flight");
                Near(p.vx*p.vx+p.vy*p.vy,35*35,.01f,"constant speed on diagonals");
                Ok(Math.Sign(p.vx)==Math.Sign(f.axisX) && Math.Sign(p.vy)==Math.Sign(f.axisY),"live steering");
                f.x+=p.vx*dt;f.y+=p.vy*dt;
            }
            f.held=false;m.Step(f,dt);
            Ok(!m.Live,"release after hold");
            foreach(float radius in new[]{3.62f,3.8372f,3.982f,4.1992f,4.163f,5.068f})
            foreach(float half in new[]{.18f,.8f,3f})
            foreach(int sign in new[]{-1,1})
            {
                float tx=(14+half)*sign;
                m=new SageMotor(4){Responsive=true};
                f=new Sensors{enemy=true,hasEdge=true,reach=radius,dx=tx,rimX=sign*14};
                m.Start(Skill.Rage,sign,f);
                int spins=0;
                for(int i=0;i<220 && m.Live;i++)
                {
                    f.dx=tx-f.x;f.rimX=f.dx-sign*half;
                    var p=m.Step(f,dt);
                    if(p.blade==Blade.Spin)
                    {
                        if(spins*dt<=.48001f)Near(f.Gap,radius-.40f,.012f,"real rim");
                        else Ok(f.Gap>=radius-.42f && f.Gap<=radius+.55f,"bounded disengage");
                        spins++;
                    }
                    f.x+=p.vx*dt;
                }
                Ok(spins>0 && !m.Live,"rim test completes");
                Near(Math.Abs(tx-f.x)-half,radius+.54f,.03f,"pre-close separation");
            }
        }
        foreach(int sign in new[]{-1,1})
        foreach(bool pull in new[]{false,true})
        foreach(float speed in new[]{0f,2f,3.5f,4f,5f,6f})
        {
            var motor=new SageMotor(7){Responsive=true};
            const float radius=5.068f,dt=.02f;
            float rim=sign*(radius-.40f);
            Sensors f=new Sensors{enemy=true,hasEdge=true,held=true,reach=radius,dx=rim+sign*.6f,rimX=rim};
            motor.Start(Skill.Rage,sign,f);
            var tracker=new RageTracker();
            int spins=0;
            for(int i=0;i<80;i++)
            {
                f.dx=rim+sign*.6f-f.x;f.rimX=rim-f.x;
                if(spins==16 && pull)f.axisX=-sign;
                tracker.Measure(ref f,rim+sign*.6f,0,dt);
                Pose p=motor.Step(f,dt);
                if(p.blade==Blade.Spin)
                {
                    Ok(Math.Abs(p.vx)<=4.001f,"saw follow speed");
                    if(spins==16 && pull)Ok(p.vx*sign< -3.99f,"reverse while tracking");
                    if(!pull && spins>=22 && speed<=3.5f)
                    {
                        Ok(f.Gap<=radius-.395f && f.Gap>=radius-.55f,"hold last pulse at rim");
                        if(speed>0)Ok(f.Gap<=radius-.46f,"follow moving target");
                    }
                    if(spins>=1)rim+=dt*speed*sign;
                    spins++;
                }
                else if(spins>0)break;
                f.x+=p.vx*dt;
            }
            Ok(spins==25,"preserve pulse duration");
        }
        Console.WriteLine("F7: 24 saw trials, target speeds 0 to 6, pull-away, rim tracking and final contact passed.");
        var track=new Trial{tx=10};track.f.held=track.m.Responsive=track.f.enemy=true;
        track.Begin(Skill.Rage);
        for(int i=0;i<30 && track.m.stage!=Stage.Frenzy;i++)track.Tick();
        Ok(track.m.stage==Stage.Frenzy,"lock reached");
        track.f.enemy=false;track.f.axisX=-1;track.Tick();
        Ok(track.f.vx<0 && track.m.Live,"kill retains live steering");
        Near(track.f.vx,-4f,.01f,"release speed after target loss");
        while(track.m.stage==Stage.Frenzy)track.Tick();
        Near(track.f.vx,-4f,.01f,"exit without surge");
        while(track.m.stage==Stage.Breathe)track.Tick();
        Near(track.f.vx,-14f,.01f,"flight ramps back in");
        for(int i=0;i<7;i++)track.Tick();
        Near(track.f.vx,-35f,.01f,"flight speed restored");
        Ok(track.m.stage==Stage.Fly && track.f.vx<0,"resume on kill");
        track.f.held=false;track.Run();
        var run=new Trial{tx=10};run.m.Responsive=run.f.enemy=true;run.Begin(Skill.Rage);
        for(int i=0;i<18;i++)run.Tick();
        for(int i=0;i<18;i++){run.tx-=.07f;run.Tick();Ok(run.tx-run.f.x>2.8f,"retreat within saw speed");}
        run.Run();
        var steer=new Sensors{axisY=1,held=true};
        Ok(!SageMotor.Wants(steer,12,0) && SageMotor.Wants(steer,1,7),"up input overrides lateral target");
        Ok(!SageMotor.Wants(steer,0,-7),"do not aim backwards");
    }
    static void WallAndSaw()
    {
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int sign in new[]{-1,1})
        {
            var f=new Sensors{held=true,axisX=sign,checkedWalls=true,gapL=.27f,gapR=.27f};
            var m=new SageMotor(26){Responsive=true};
            m.Start(Skill.Rage,sign,f);
            for(int turn=0;turn<5;turn++)
            {
                int side=turn%2==0?sign:-sign;
                f.left=f.right=false;f.axisX=side;f.axisY=0;
                for(int i=0;i<16;i++)
                {
                    var leg=m.Step(f,dt);Ok(leg.vx*side>0 && leg.clip==35,"approach wall");
                }
                f.left=side<0;f.right=side>0;
                int ticks=0;
                Pose p;
                do
                {
                    p=m.Step(f,dt);
                    if(m.stage!=Stage.Bounce)break;
                    Ok(p.clip==33 && p.gravity==0 && p.vx==0 && p.vy==0 && p.angle==0 &&
                       p.blade==Blade.Off && p.facing==-side && p.gripOffset<0,"wall land");
                    f.axisY=side;
                    ticks++;
                }while(ticks<40);
                Ok(ticks*dt>=.24999f && ticks*dt<.25001f+dt && m.bounces==turn+1,"wall span");
                Ok(p.clip==35 && p.vx*side<0 && p.vy*side>0,"wall launch sector");
                Near(p.vx*p.vx+p.vy*p.vy,1225,.01f,"wall launch speed");
                Near(Math.Abs(p.vx),Math.Abs(p.vy),.001f,"wall launch angle");
                Ok(m.Step(f,dt).vx*side<0,"leave against held input");
            }
            f.held=false;f.enemy=true;f.dx=-sign*3;m.Step(f,dt);Ok(!m.Live,"release upon leaving wall");
            f=new Sensors{axisX=sign,held=true,left=sign<0,right=sign>0,checkedWalls=true};
            m.Start(Skill.Rage,sign,f);m.Step(f,dt);m.Step(f,dt);
            Ok(m.stage==Stage.Fly,"unsafe wall excluded");
            f.axisX=0;f.axisY=1;f.gapL=f.gapR=.27f;m.Step(f,dt);m.Step(f,dt);
            Ok(m.stage==Stage.Fly,"allow vertical travel");
            f.axisX=sign;f.axisY=0;m.Step(f,dt);m.Step(f,dt);
            Ok(m.stage==Stage.Bounce,"take wall");f.held=false;m.Step(f,dt);
            Ok(!m.Live,"early release during wall");

            foreach(float dy in new[]{0f, -6.4f, 2.44f, 15f})
            {
                f=new Sensors{held=true,axisX=sign,left=sign<0,right=sign>0};
                m.Start(Skill.Rage,sign,f);m.Step(f,dt);
                f.axisX=-sign;f.enemy=dy!=0;f.dx=-sign*12.5f;f.dy=dy;
                Pose leave=default;
                for(int i=0;i<40 && m.stage==Stage.Bounce;i++)leave=m.Step(f,dt);
                Ok(m.stage==Stage.Fly && leave.vx*sign<0,"out input on first tick");
                Near(leave.vy,0,.002f,"manual outward angle beats aim");
            }
            {
                f=new Sensors{enemy=true,dx=sign*3,held=true};
                m.Start(Skill.Rage,sign,f);
                int count=0,beats=0;
                for(int i=0;i<100;i++)
                {
                    var p=m.Step(f,dt);
                    if(m.stage==Stage.Breathe)break;
                    if(m.stage!=Stage.Frenzy)continue;
                    float v2=p.vx*p.vx+p.vy*p.vy;
                    Ok(v2<16.001f && p.clip==25,"saw cap");
                    if(count>0 && count<7)Ok(p.vx*sign<0,"retreat against faster foe");
                    if(count>7 && count<14)Near(v2,16,.001f,"diagonal steering");
                    if(count>15)Near(v2,0,.001f,"neutral stop");
                    if(p.beat>beats)beats++;
                    if(count<7)f.dx-=sign*8*dt;
                    else{f.enemy=false;f.axisY=count<14?1:0;f.axisX=sign*f.axisY;}
                    count++;
                }
                Ok(beats==3 && Math.Abs(.50f-count*dt)<dt+.00001f,"full slow saw");
            }
        }
        Console.WriteLine("Wall: five alternating grips, launch and release, unsafe walls and parallel input. Saw cap 4 at 50/60/100 Hz.");
    }
    static void VerticalSurfaces()
    {
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int dir in new[]{-1,1})
        foreach(int face in new[]{-1,1})
        {
            var m=new SageMotor(785){Responsive=true};
            var f=new Sensors{held=true,axisY=dir,checkedWalls=true,safeVertical=true};
            m.Start(Skill.Rage,face,f);
            for(int i=0;i<12;i++){var track=m.Step(f,dt);Ok(track.vy*dir>34.99f,"vertical approach");}
            f.roof=dir>0;f.grounded=dir<0;
            var p=m.Step(f,dt);int steps=0;
            while(m.stage==Stage.Bounce && steps<40)
            {
                Ok(m.WallSide==0 && m.VerticalSide==dir && p.surfaceY==dir &&
                    p.clip==42 && p.angle==0 && p.gravity==0 &&
                    p.vx==0 && p.vy==0 && p.blade==Blade.Off,"vertical grip");
                f.axisX=face;steps++;p=m.Step(f,dt);
            }
            Ok(steps*dt>=.24999f && steps*dt<.25001f+dt && m.stage==Stage.Fly,"vertical span");
            Ok(p.clip==35 && p.vx*face>0 && p.vy*dir<0 && p.facing==face &&
               m.VerticalSide==dir && !m.WallLaunch,"vertical kick");
            Near(p.vx*p.vx+p.vy*p.vy,1225,.01f,"vertical kick speed");
            Near(Math.Abs(p.vx/p.vy),1.428148f,.001f,"55 degree kick");
            Ok(m.Step(f,dt).vy*dir<0,"protect first steps");
            f.held=false;m.Step(f,dt);Ok(!m.Live,"release on kick");

            f.held=true;f.axisX=face;f.axisY=dir;
            m.Start(Skill.Rage,face,f);
            if(dir>0)
            {
                m.Step(f,dt);Ok(m.stage==Stage.Bounce,"diagonal ceiling grip");
                f.held=false;m.Step(f,dt);Ok(!m.Live,"release diagonal ceiling");
                f.held=true;f.axisY=0;m.Start(Skill.Rage,face,f);
            }
            else for(int i=0;i<5;i++){p=m.Step(f,dt);Ok(m.stage==Stage.Fly && p.vx*face>0,"diagonal floor skim");}
            f.axisY=0;
            for(int i=0;i<5;i++){p=m.Step(f,dt);Ok(m.stage==Stage.Fly && p.vx*face>34,"horizontal skim");}
            f.axisX=0;f.axisY=dir;m.Step(f,dt);Ok(m.stage==Stage.Bounce,"turn into surface");
            f.held=false;m.Step(f,dt);Ok(!m.Live,"release during vertical grip");
            f.held=true;f.safeVertical=false;m.Start(Skill.Rage,face,f);
            for(int i=0;i<9;i++){m.Step(f,dt);Ok(m.stage==Stage.Fly,"hazard or edge");}
            f.safeVertical=true;f.grounded=f.roof=true;m.Step(f,dt);
            Ok(m.stage==Stage.Fly,"avoid pinning in low tunnel");
            f.grounded=dir<0;f.roof=dir>0;m.Step(f,dt);Ok(m.stage==Stage.Bounce,"enter vertical grip");
            f.grounded=f.roof=false;f.axisY=0;p=m.Step(f,dt);
            Ok(m.stage==Stage.Fly && p.vy*dir<0,"lost platform");
            f.axisY=dir;m.Start(Skill.Rage,face,f);m.Step(f,dt);
            f.grounded=dir<0;f.roof=dir>0;f.enemy=true;f.dy=dir*3f;
            m.Step(f,dt);Ok(m.stage==Stage.Brake,"close target priority");
        }
        foreach(float step in new[]{.02f,.01f,1f/60})
        foreach(int side in new[]{-1,1})
        foreach(int sign in new[]{-1,1})
        for(int mode=0;mode<6;mode++)
        {
            var motor=new SageMotor(420){Responsive=true};
            var f=new Sensors{held=true,axisY=side,checkedWalls=true,safeVertical=true};
            motor.Start(Skill.Rage,-sign,f);
            for(int i=0;i<7;i++)motor.Step(f,step);
            f.roof=side>0;f.grounded=side<0;motor.Step(f,step);
            Ok(motor.stage==Stage.Bounce,"new grip");
            f.axisY=mode==4?-side:0;
            f.axisX=mode==1 || mode==3?sign:0;
            f.enemy=true;f.dx=(mode==1 || mode==3?-18:mode==5?.6f:18)*sign;f.dy=-side*10;
            if(mode==5)f.leadX=-sign*1.2f;
            if(mode==2){f.left=sign<0;f.right=sign>0;}
            Pose p=default;
            for(int i=0;i<45 && motor.stage==Stage.Bounce;i++)p=motor.Step(f,step);
            Ok(motor.stage==Stage.Fly && p.vy*side<0,"leaves the surface");
            Ok(mode==2 || mode==4?Math.Abs(p.vx)<.01f:p.vx*sign>0,"stick, neutral, lead or obstruction");
            Near(p.vx*p.vx+p.vy*p.vy,1225,.01f,"guided speed");
            Ok(Math.Abs(p.vx/p.vy)<1.4282f,"within 55 degrees");
            f.roof=f.grounded=false;
            if(mode==3){f.axisX=-sign;Ok(motor.Step(f,step).vx*sign<0,"immediate reverse");}
            if(mode==1)
            {
                for(int j=1;j*step<.05999f;j++)
                {
                    var q=motor.Step(f,step);
                    Near(q.vy,p.vy,.01f,"retain launch while steering horizontally");
                }
                var transition=motor.Step(f,step);
                Ok(transition.vy*side<-14,"avoid 60 ms snap");
                for(int k=0;k<10;k++)transition=motor.Step(f,step);
                Near(transition.vy,0,.01f,"return to tangent");
            }
        }
        Console.WriteLine("Vertical: Land, inverted Land, timing, exit, parallel steering, obstacles, target and 55-degree launch passed.");
        Console.WriteLine("F7: 72 guided kicks, crossing prediction, blocked side, manual override and reversal passed.");
    }
    static void TestSpacingAndDive()
    {
        int total=0;
        foreach(var dt in new[]{.01f,1f/60,.02f})
        foreach(int side in new[]{-1,1})
        foreach(float x in new[]{.8f,3f,6.8f,8f})
        foreach(float y in new[]{0f,5f,8f})
        {
            var t=new Trial{tx=side*x,ty=y};
            t.m.Responsive=true;t.f.enemy=true;t.Begin(Skill.Third,side);
            var overlap=new System.Collections.Generic.HashSet<int>();
            int tick=0;
            while(t.m.stage==Stage.Draw3 && !t.m.ThirdTakeoff)t.Tick(dt);
            while(t.m.HoldForSpin && tick++<80)
            {
                int beat=t.m.stage==Stage.Draw3?1:Saw.ThirdAt(t.m.clock);
                t.Tick(dt);
                if(t.m.stage!=Stage.Rise)break;
                Ok(t.m.ThirdAdjusted && t.f.x*side>=0 && t.f.x*side<x && t.f.y>0,"third overshoot");
                var d=Math.Sqrt(Math.Pow(t.tx-t.f.x,2)+Math.Pow(y-t.f.y,2));
                if(beat!=0 && d<3.62)overlap.Add(beat);
            }
            Ok(overlap.Contains(2) && overlap.Contains(3),"later beats "+dt+" "+x+" "+y);
            if(x<=6.8f && y<=5f)Ok(overlap.Count==3,"three contacts "+dt+" "+x+" "+y);
            Near(t.times[Stage.Rise],.60f,.001f,"spin duration");
            Ok(t.top>1f && (y>1.5f?t.top<y:t.top<3.1f),"jump height");
            t.Run(dt);total++;
        }
        var far=new Trial{tx=16,ty=0};far.m.Responsive=true;far.f.enemy=true;far.Begin(Skill.Third);far.Run();
        Near(far.top,Profile(true,Skill.Third).top,.001f,"far natural ascent");
        var reverse=new Trial{tx=6,ty=0};reverse.m.Responsive=true;reverse.f.enemy=true;reverse.Begin(Skill.Third);
        for(int j=0;j<6;j++)reverse.Tick();
        reverse.f.axisX=-1;
        for(int j=0;j<12;j++)reverse.Tick();
        Ok(reverse.f.vx<0 && reverse.m.ThirdMode=="manual","manual distance override");
        var lost=new Trial{tx=4};lost.m.Responsive=true;lost.f.enemy=true;lost.Begin(Skill.Third);
        for(int j=0;j<5;j++)lost.Tick();
        float prior=lost.f.vx;
        lost.f.enemy=false;lost.Tick();
        Ok(!lost.m.ThirdAdjusted && lost.f.vx<=prior && lost.m.ThirdMode=="lost","lost target");
        foreach(bool responsive in new[]{false,true})
        foreach(bool near in new[]{false,true})
        {
            var t=new Trial{tx=2};t.m.Responsive=responsive;t.f.enemy=near;t.Begin(Skill.Plunge);
            for(int j=0;j<170 && t.m.Live;j++)
            {
                Ok(t.m.DropInputLock,"lock in "+t.m.stage);
                t.m.Queue();Ok(t.m.queued==0,"J queued in "+t.m.stage);
                t.Tick();
            }
            Ok(!t.m.Live && !t.m.DropInputLock && !t.entered.Contains(Stage.Draw2),"no extra sweep near or far");
        }
        int endings=0;
        foreach(float dt in new[]{.02f,1f/60f,.01f})
        foreach(bool responsive in new[]{false,true})
        foreach(int dir in new[]{-1,1})
        foreach(float gap in new[]{0f,2f,8.685534f,9f,9.01f})
        {
            var t=new Trial();
            t.m.Responsive=responsive;t.f.y=6;t.f.grounded=false;
            t.m.StartDrop(dir,t.f,true);
            for(int i=0;i<200 && t.m.Live;i++)
            {
                if(t.m.stage==Stage.Impact){t.f.enemy=true;t.tx=t.f.x+gap*dir;}
                t.m.Queue();
                Ok(t.m.Fourth && t.m.DropInputLock && t.m.queued==0,"fourth command leak");
                t.Tick(dt);
            }
            Ok(!t.m.Live && !t.m.Fourth &&
                t.entered.SequenceEqual(new[]{Stage.Stab,Stage.Impact,Stage.Follow1,Stage.Recover}),
                "fourth should end without an extra attack");
            Ok(t.poses[Stage.Impact].blade==Blade.Two,"fourth lost landing blade");
            Near(t.times[Stage.Impact],Tuning.FirstB,dt+.0001f,"complete impact");
            float tail=t.times[Stage.Follow1]+t.times[Stage.Recover];
            Near(tail,responsive?.18f:.4166667f,dt+.0001f,"landing to input, blade excluded");
            if(dt==.02f)Near(tail,responsive?.18f:.42f,.0001f,"fourth input lock at 50Hz");
            t.entered.Clear();
            t.m.StartDrop(dir,t.f);
            t.Run(dt);
            Ok(!t.entered.Contains(Stage.Draw2) && t.entered.Contains(Stage.Recover),"S+I stops after fourth");
            foreach(bool normal in new[]{true,false})
            {
                var stop=new Trial();stop.m.Responsive=normal;
                stop.f=new Sensors{enemy=true,grounded=true,dx=.25f};
                stop.m.StartDrop(dir,stop.f);
                int guard=0;
                while(stop.m.Live && guard++<100)
                {
                    stop.m.Queue();stop.Tick(dt);
                    Ok(!stop.m.Fourth && stop.m.queued==0,"no fifth during spin dive");
                }
                Ok(!stop.m.Live && stop.entered.Contains(Stage.Impact) && !stop.entered.Contains(Stage.Draw2),"spin dive stops");
                stop.entered.Clear();stop.m.StartDrop(dir,stop.f);stop.Run(dt);
                Ok(!stop.entered.Contains(Stage.Draw2),"air S+I stops");
                stop.entered.Clear();stop.m.Start(Skill.Plunge,dir,stop.f);stop.Run(dt);
                Ok(stop.entered.Contains(Stage.Leap) && stop.entered.Contains(Stage.Impact) &&
                    !stop.entered.Contains(Stage.Draw2),"ground S+I stops");
            }
            t.m.StartDrop(dir,t.f,true);t.Tick(dt);t.m.Stop();
            Ok(!t.m.Fourth,"cancelled fourth state");
            t.entered.Clear();t.m.StartDrop(dir,t.f);t.Run(dt);
            Ok(!t.entered.Contains(Stage.Draw2) && t.entered.Contains(Stage.Impact),"S+I after interrupt");
            endings++;
        }
        Console.WriteLine("Fourth49: "+endings+" finishes, fresh dives, range boundaries and resets passed.");
        Console.WriteLine("Third spacing: "+total+" paths, manual brake, loss, range and Plunge J lock passed.");
    }
    static void TestFourthLanding()
    {
        using(var asm=Mono.Cecil.AssemblyDefinition.ReadAssembly(Path.Combine(paths[0],"Assembly-CSharp.dll")))
            Ok(asm.MainModule.GetType("HealthManager").Fields.Any(x=>x.Name=="evasionByHitRemaining" &&
                x.FieldType.FullName=="System.Single"),"fourth evasion source");
        int cases=0;
        foreach(int dir in new[]{-1,1})
        {
            foreach(float scale in new[]{.85f,1f,1.4f})
            {
                bool Inside(float x,float y)=>HitShape.InFourthBlade(new UnityEngine.Vector2(dir*x*scale,y*scale),dir,scale);
                Ok(Inside(2,1) && Inside(3.8f,0) && !Inside(4.8f,2) && !Inside(-2,1) && !Inside(1,4),
                    "fourth projected blade extent");
            }
            foreach(float dt in new[]{.02f,1f/60f,.01f,1f/30f})
            // Remaining time for the seven short contacts (180, 140, 180,
            // 40, 160, 60, 160 ms after a 200 ms KIS hit), plus edge cases.
            foreach(int remaining in new[]{20,60,20,160,40,140,40,0,1,200})
            {
                var m=new SageMotor(1){Responsive=true};
                var f=new Sensors{grounded=true,enemy=true,dx=dir*2};
                m.StartDrop(dir,f,true);
                int ticks=0,landings=0,windows=0;
                float delay=0;
                while(m.Live && ticks<100)
                {
                    f.fourthEvasion=Math.Max(0,remaining*.001f-delay-.00001f);
                    m.Queue();
                    Ok(m.queued==0 && m.DropInputLock,"fourth landing input leak");
                    var pose=m.Step(f,dt);
                    if(!m.Live)break;
                    if(m.stage==Stage.Stab)continue;
                    ticks++;
                    if(pose.starts && m.PlungeLanded)landings++;
                    if(m.stage==Stage.FourthLand)
                    {
                        delay+=dt;
                        Ok(pose.clip==7 && pose.blade==Blade.Off && pose.vx==0 && !pose.useY,"settle pose");
                    }
                    else if(m.stage==Stage.Impact)
                    {
                        if(pose.starts)windows++;
                        Ok(pose.clip==18 && pose.blade==Blade.Two,"fourth effect and blade must coincide");
                        Near(m.FourthDelay,delay,.0001f,"fourth delay");
                        Ok(f.fourthEvasion==0 || delay+dt>SageMotor.MaxFourthDelay,"early fourth");
                    }
                    else Ok(pose.blade==Blade.Off,"unexpected follow-up blade");
                }
                Ok(!m.Live && windows==1 && landings==1 && delay<=.1801f,"fourth landing count");
                float saved=Math.Min(.06f,.10f-delay*.5f);
                Near(ticks*dt,Tuning.FirstB+.24f-saved,dt+.0001f,"fourth total lock");
                if(dt==.02f && delay<=.0801f)Ok(ticks==12,"three fewer recovery ticks");
                if(dt==.02f && delay>.1799f)Ok(ticks==15,"max wait preserves final step");
                if(remaining==0)Ok(delay==0,"ordinary landing delayed");
                cases++;
            }
        }
        foreach(bool linked in new[]{false,true})
        {
            var m=new SageMotor(2){Responsive=true};
            var f=new Sensors{grounded=true,fourthEvasion=.16f};
            m.StartDrop(1,f,linked);m.Step(f,.02f);m.Step(f,.02f);
            Ok(m.stage==(linked?Stage.FourthLand:Stage.Impact),"unrelated plunge delay");
            if(!linked)continue;
            f.fourthEvasion=0;m.Step(f,.02f);
            Ok(m.stage==Stage.Impact && !m.PlungeLanded && m.FourthDelay==.02f,"released target");
            m.Stop();Ok(m.FourthDelay==0 && !m.Fourth,"cancel clears landing delay");
        }
        Console.WriteLine("Fourth landing: "+cases+" cooldown timings, S2 bounds, one landing guard, one blade and 240 ms default lock without a wait passed.");
    }
    static void TestThirdFall()
    {
        foreach(float dt in new[]{.02f,1f/60,.01f})
        {
            foreach(bool low in new[]{false,true})
            {
                var t=new Trial{tx=6.9f,ty=0};
                t.f.enemy=low;t.m.Responsive=true;t.Begin(Skill.Third);
                float peak=0;int count=0;
                while(t.m.Live && count++<300)
                {
                    t.Tick(dt);
                    if(t.m.stage!=Stage.Drop)continue;
                    Ok(t.m.CanReattack && t.f.vy<=0 && -t.f.vy<=26.001f,"drop must stay steerable and capped");
                    peak=Math.Max(peak,-t.f.vy);
                }
                Ok(!t.m.Live && t.entered.Contains(Stage.Land),"stepped landing");
                Near(t.times[Stage.Rise],.6f,.001f,"unmodified third");
                Near(t.times[Stage.Land],.08f,dt+.001f,"unmodified recovery");
                if(low)Ok(t.times[Stage.Drop]>=.19f && t.times[Stage.Drop]<.29f,"low controlled fall");
                else
                {
                    Near(peak,26,.001f,"terminal speed");
                    Near(t.times[Stage.Drop],.51f,.04f,"full controlled fall");
                }
            }
            var baseline=Profile(false,Skill.Third,false,dt);
            var normal=Profile(true,Skill.Third,false,dt);
            Near(normal.top,baseline.top,.001f,"same takeoff");
            Ok(normal.times[Stage.Drop]>baseline.times[Stage.Drop]*1.35f,"slower than stock");
            Near(Profile(true,Skill.Whirl,false,dt).poses[Stage.Drop].gravity,3,.001f,"other recovery gravity");
            var plunge=new SageMotor{Responsive=true};
            var f=new Sensors{y=8f,vy=-26f};
            plunge.StartDrop(1,f);var p=plunge.Step(f,dt);
            Ok(plunge.stage==Stage.Stab && p.vy==-40 && p.gravity==3,"manual plunge stays fast");
        }
        Console.WriteLine("Fall43: 50/60/100 Hz, free and assisted, cap, steering, landing and manual plunge passed.");
    }
    static void TestEarlySpacing()
    {
        int trials=0;
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int side in new[]{-1,1})
        foreach(var kind in new[]{Skill.First,Skill.Second})
        {
            var active=kind==Skill.First?Stage.Cut1A:Stage.Step2;
            Trial Swing(float distance,float height=0,float reach=3.62f)
            {
                var t=new Trial{tx=distance*side,ty=height};
                t.f.enemy=true;t.f.reach=reach;t.m.Responsive=true;t.Begin(kind,side);
                return t;
            }
            var original=Profile(true,kind,false,dt);
            var close=Swing(1.5f);close.Run(dt);
            Near(close.f.x,0,.0001f,"no close overshoot");
            var normal=Swing(5);normal.Run(dt);
            Near(normal.f.x*side,5-normal.m.EarlyGoal,.035f,"leave blade margin");
            Near(normal.times[active],original.times[active],.001f,"unchanged first two windows");
            var longBlade=Swing(5,0,4.55f);longBlade.Run(dt);
            Ok(longBlade.f.x*side<normal.f.x*side,"longer nail needs less travel");
            var far=Swing(kind==Skill.First?7:9);far.Run(dt);
            Ok(far.f.x*side>original.f.x && far.f.x*side<=1.201f*original.f.x,"bounded catch up");
            foreach(var missed in new[]{Swing(18),Swing(1,8)})
            {
                missed.Run(dt);Near(missed.f.x*side,original.f.x,.001f,"out of reach");
            }
            var cancel=Swing(6.8f);
            while(cancel.m.stage!=active)cancel.Tick(dt);
            float prior=cancel.f.x;
            cancel.f.axisX=-side;cancel.Tick(dt);
            Near(cancel.f.x,prior,.0001f,"manual reverse brakes");
            cancel.f.axisX=0;cancel.f.enemy=false;cancel.Tick(dt);cancel.Tick(dt);
            Near(cancel.f.x,prior,.0001f,"target loss keeps brake");
            var cliff=Swing(6);cliff.f.edge=true;cliff.Run(dt);
            Near(cliff.f.x,0,.001f,"avoid assisted travel past ledge");
            var combo=Swing(1.5f);if(kind==Skill.First)combo.m.Queue();combo.Run(dt);
            Near(combo.f.x,0,.001f,"near pair stays on same side");
            trials++;
        }
        Console.WriteLine("Early spacing: "+trials+" profiles, both directions, size, travel, loss, reversal and ledge passed.");
    }
    static void MovingSaw()
    {
        int cases=0,all=0;
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int sign in new[]{-1,1})
        foreach(float speed in new[]{5f,6f,7f,10f,17f})
        {
            const float radius=5.068f;
            float rim=6.05f*sign;
            var m=new SageMotor(777){Responsive=true};
            var tracker=new RageTracker();
            var f=new Sensors{enemy=true,hasEdge=true,held=true,reach=radius,dx=rim+sign*.60f,rimX=rim};
            tracker.Measure(ref f,f.dx-speed*dt*sign,0,dt);
            tracker.Measure(ref f,f.dx,0,dt);
            m.Start(Skill.Rage,sign,f);
            int windows=0,inReach=0;float previous=-1;
            for(int i=0;i<85;i++)
            {
                f.rimX=rim-f.x;f.dx=f.rimX+sign*.60f;
                if(i>0)tracker.Measure(ref f,rim+sign*.60f,0,dt);
                var p=m.Step(f,dt);
                if(m.stage==Stage.Breathe)break;
                if(m.stage==Stage.Brake)
                {
                    Ok(Math.Abs(p.vx)<=35.001f && m.SawReserve>0,"retreating target brake");
                }
                else
                {
                    Ok(m.stage==Stage.Frenzy && Math.Abs(p.vx)<=4.001f,"slow moving saw");
                    Ok(f.Gap>=.68f*f.Edge-.001f,"minimum approach clearance");
                    if(p.beat>windows)
                    {
                        Ok(p.beat==windows+1 && p.elapsed-previous>.20f,"native hit spacing");
                        previous=p.elapsed;windows++;
                        if(f.Gap<=radius)inReach++;
                    }
                }
                f.x+=p.vx*dt;rim+=speed*sign*dt;
            }
            Ok(windows==3,"moving saw windows");
            if(speed<=7f)Ok(inReach==3,"moving saw rim at "+speed+" dt "+dt+" count "+inReach);
            if(speed>=17f)Ok(inReach<3,"fast escape remains possible");
            cases++;if(inReach==3)all++;
        }
        foreach(int mode in new[]{0,1,2,3,4})
        {
            var m=new SageMotor(778){Responsive=true};
            var f=new Sensors{enemy=true,hasEdge=true,held=true,reach=5.068f,dx=6.25f,rimX=5.65f,leadX=.75f};
            m.Start(Skill.Rage,1,f);
            if(mode==0)f.axisX=-1;
            if(mode==1)f.held=false;
            if(mode==2)f.hasEdge=false;
            if(mode==3)f.leadX=0;
            if(mode==4)f.right=true;
            var p=m.Step(f,.02f);
            if(mode==4)Ok(p.vx==0,"blocked intercept");
            else Ok(m.SawReserve==0,"manual retreat / release / no rim or motion");
            if(mode==0)Ok(p.vx<0,"immediate pull-away");
        }
        Console.WriteLine("Moving saw: "+cases+" paths, "+all+" inside all three openers, manual retreat, release, missing target data and blocked intercept passed.");
    }
    static void FinalSawContact()
    {
        // Measured F7 reach and gaps. A missing lead when borrowing the
        // same health pool is valid, a new enemy or a release is not.
        var contact=new Sensors{held=true,hasEdge=true,enemy=true,sawSecond=true,reach=5.068f,rimX=4.236f};
        Near(SageMotor.KeepSecondDepth(contact,0,0),.32f,.0001f,"99016 retain overlap");
        contact.rimX=3.519f;contact.sawReacquired=true;
        Near(SageMotor.KeepSecondDepth(contact,0,0),.32f,.0001f,"120069 same body");
        contact.rimX=4.599f;
        Near(SageMotor.KeepSecondDepth(contact,0,0),.069f,.0001f,"never add depth");
        contact.rimX=4.99f;
        Ok(SageMotor.KeepSecondDepth(contact,0,0)==0,"no extra chase");
        contact.rimX=4.236f;
        Ok(SageMotor.KeepSecondDepth(contact,-.1f,0)==0,"avoid approaching target");
        foreach(int why in new[]{0,1,2,3,4})
        {
            var off=contact;
            if(why==0)off.sawSecond=false;
            if(why==1)off.held=false;
            if(why==2)off.enemy=false;
            if(why==3)off.hasEdge=false;
            if(why==4)off.axisX=-1;
            Ok(SageMotor.KeepSecondDepth(off,0,-1)==0,"release second margin "+why);
        }
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int sign in new[]{-1,1})
        {
            // Change in surface right after the second hit, then an exit
            // near beat 3. Compare against the normal no-confirmation path.
            float RunSecond(bool confirmed)
            {
                var saw=new SageMotor(12){Responsive=true};
                var body=new Sensors{held=true,hasEdge=true,enemy=true,reach=5.068f};
                body.rimX=sign*body.Edge;body.dx=body.rimX+.4f*sign;
                saw.Start(Skill.Rage,sign,body);
                bool hit=false;
                for(int i=0;i<120;i++)
                {
                    if(hit)
                    {
                        body.sawSecond=confirmed;
                        body.rimX=sign*(saw.clock<.40f?4.236f:5.10f)-body.x;
                        body.dx=body.rimX+.4f*sign;
                    }
                    var sample=saw.Step(body,dt);
                    if(saw.stage!=Stage.Frenzy)continue;
                    Ok(Math.Abs(sample.vx)<=4.0001f,"retain without speeding up");
                    if(sample.beat==3)return body.Gap;
                    if(sample.beat==2)hit=true;
                    if(hit)body.x+=sample.vx*dt;
                }
                throw new Exception("third beat missing");
            }
            float normal=RunSecond(false),retained=RunSecond(true);
            Ok(retained<normal-.14f,"less early retreat at same speed "+dt);
        }
        // Bay_Island_Basement f172258: second damage at a 4.783 gap.
        // Replay a stationary rim, outward hold and late diagonal input.
        int cases=0;
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int sign in new[]{-1,1})
        foreach(float radius in new[]{3.62f,4.1992f,5.068f})
        foreach(int mode in new[]{0,1,2,3,4})
        {
            var m=new SageMotor(781){Responsive=true};
            var f=new Sensors{enemy=true,hasEdge=true,held=true,reach=radius,
                              dx=sign*(radius+.1f),rimX=sign*(radius-.4f)};
            m.Start(Skill.Rage,sign,f);
            int beats=0;float finalGap=0;bool slide=false;
            float edge=0;
            for(int step=0;step<120;step++)
            {
                if(beats==2)
                {
                    f.sawSecond=mode!=1;
                    f.held=mode!=2;
                    f.axisX=-sign;f.axisY=m.clock>=.36f?1:0;
                    f.enemy=f.hasEdge=mode!=3;
                    f.rimX=edge-f.x;f.dx=f.rimX+sign*.6f;
                    if(mode==4){f.left=sign<0;f.right=sign>0;}
                }
                var p=m.Step(f,dt);
                if(m.stage!=Stage.Frenzy)continue;
                Ok(p.vx*p.vx+p.vy*p.vy<16.001f,"final contact speed");
                if(beats==2)
                {
                    if(p.vy>1)slide=true;
                    Ok(p.vx*sign<=.001f,"never pull inward against manual retreat");
                    if(mode>=1 && mode<=3 && p.elapsed<.32f)
                        Ok(p.vx*sign< -3.99f,"no slowdown on release, lost target or unconfirmed second");
                }
                if(p.beat>beats)
                {
                    Ok(p.beat==beats+1,"pulse count");beats++;
                    if(beats==2)edge=f.x+sign*(radius-.285f);
                    if(beats==3){finalGap=f.Gap;break;}
                }
                f.x+=p.vx*dt;
            }
            Ok(beats==3 && slide,"tangential motion on third contact");
            Ok((finalGap<=radius)==(mode==0 || mode==4),"outward margin, release and control paths");
            cases++;
        }
        Console.WriteLine("F7 finish: "+cases+" second-hit scenarios, reach, pull-away, tangential input and 4 u/s cap passed.");
    }
    static void TestComboTiming()
    {
        foreach(float dt in new[]{.02f,1f/60,.01f})
        {
            var late=Profile(true,Skill.Third,false,dt);
            Near(At(late,Stage.Rise),.08f,dt+.0001f,"new attack after the combo window opens");
            Ok(late.poses[Stage.Draw3].blade==Blade.Off && late.poses[Stage.Draw3].clip==32 &&
               late.poses[Stage.Rise].beat==1,"third anticipation without early contact");
            var after=new Trial();after.m.Responsive=true;after.Begin(Skill.Second);
            for(int i=0;i<90 && after.m.stage!=Stage.Recover;i++)after.Tick(dt);
            Ok(after.m.stage==Stage.Recover,"second must reach independent recovery");
            after.m.Queue();float queued=after.elapsed;
            after.Tick(dt);
            Ok(after.m.stage==Stage.Draw3 && !after.m.InSpin && after.m.HoldForSpin,"late branch still prepares");
            var predicted=BladeTiming.Wait(after.m,dt);
            Ok(predicted.HasValue,"missing late third forecast");
            after.Run(dt);
            Near(At(after,Stage.Rise)-queued,(float)predicted.Value/1000,.0001f,"late queued timing");
            Near(At(after,Stage.Rise)-queued,.08f,dt+.0001f,"J from Recover");
            var dive=new Trial{tx=2};dive.f.enemy=true;dive.m.Responsive=true;dive.Begin(Skill.Plunge);dive.Run(dt);
            Ok(!dive.times.ContainsKey(Stage.Draw2) && !dive.times.ContainsKey(Stage.Follow2),"no automatic second cut");
            Near(dive.times[Stage.Follow1],Tuning.FirstEnd,dt+.0001f,"independent dive follow");
            if(dt==.02f){
                Near(At(late,Stage.Rise),.08f,.0001f,"four physics steps before late launch");
                Near(At(after,Stage.Rise)-queued,.08f,.0001f,"four physics steps from recovery");
            }
        }
        Console.WriteLine("Combo53: new press, recovery press, launch forecast and independent dive at three physics rates passed.");
    }
    static void TestHandling()
    {
        TestComboTiming();
        TestEarlySpacing();
        TestThirdFall();
        TestFourthLanding();
        TestSpacingAndDive();
        VerticalSurfaces();
        WallAndSaw();
        MovingSaw();
        FinalSawContact();
        foreach(float dt in new[]{.02f,.01f,1f/60})
        {
            var beats=new System.Collections.Generic.List<float>();int previous=0;
            for(int i=0;i*dt<.5f-.00001f;i++)
            {
                int beat=Saw.At(i*dt);
                if(beat!=previous && beat!=0)
                {
                    Ok(previous==0 && beat==beats.Count+1,"independent pulses");beats.Add(i*dt);
                }
                previous=beat;
            }
            Ok(beats.Count==3 && beats[0]==0 && beats[1]-beats[0]>.20f && beats[2]-beats[1]>.20f,"three physical contacts");
        }
        Ok(Saw.At(.18f)==0 && Saw.At(.40f)==0 && Saw.At(.50f)==0,"gates close");
        Console.WriteLine("F7 saw: three discrete contact windows at 50/60/100 Hz, flight 35.");
        TestCounterPress();
        var choice=new PressChoice();
        foreach(var item in new[]{(.075,"tap"),(.162,"tap"),(.200,"tap"),(.300,"short"),(.399,"short"),(.400,"release"),(.400001,"release"),(.409,"release"),(.410,"release"),(.416661,"release"),(.433329,"release"),(.445835,"release"),
                                  (.45,"release"),(.492,"release"),(.858,"release")})
        {
            choice.Begin(10,.45f,true);choice.Sample(10+item.Item1);
            Ok(choice.Decide(choice.Elapsed)==item.Item2,"press duration "+item.Item1);
            choice.Clear();Ok(!choice.Active,"reset charge");
        }
        choice.Begin(20,.81f,false);choice.Sample(20.81);
        Ok(choice.Decide(.759f)=="short" && choice.Decide(.76f)=="release" && choice.Decide(.81f)=="release","without charm");
        var feet=new Footsteps();
        Ok(Footsteps.Plain("Sprint") && Footsteps.Plain("Turn") && !Footsteps.Plain("NA Big Slash"),"plain clips only");
        Near(feet.Sample(5,true),0,.001f,"stride starts");
        for(int j=1;j<=6;j++)Near(feet.Sample(5+j*.625f,true),j%6/6f,.001f,"stride frame");
        Near(feet.Sample(8.125f,true),1/6f,.001f,"step back");
        Near(feet.Sample(8.125f,true),1/6f,.001f,"against wall");
        Near(feet.Sample(38,true),0,.001f,"teleport");
        Near(11.5f*Footsteps.Rate,13.8f,.001f,"speed");
        var m=new SageMotor{Responsive=true};
        Near(m.Span(Stage.CycLoad)+m.Span(Stage.CycReady),.18f,.0001f,"whirl preparation");
        foreach(float need in new[]{.45f,.81f})
        {
            float onset=need==.45f?.22f:.58f;
            Ok(!CycloneEase.NearRelease(onset-.001f,need,.18f) && CycloneEase.NearRelease(onset,need,.18f),"predict by release");
        }
        foreach(float dt in new[]{.01f,.02f,1f/60f})
        {
            var ease=new CycloneEase();
            var v=new UnityEngine.Vector2(-16f,-20f);
            for(float elapsed=0;elapsed<.18f-.00001f;elapsed+=dt)
            {
                float slice=Math.Min(dt,.18f-elapsed);
                v=ease.Ease(new UnityEngine.Vector2(-16f,v.y-1),6,.108f,slice);
            }
            float keep=(float)(Math.Pow(Tuning.CycWaitDrag,5.4f)*Math.Pow(Tuning.CycHoldDrag,3.6f));
            Near(v.x,-6-10*keep,.0001f,"horizontal ease");
            Near(v.y,-4-17*keep,.0001f,"vertical ease");
            v=ease.Ease(new UnityEngine.Vector2(3,21),6,.108f,dt);
            Ok(v.x==3 && v.y==21,"do not add speed or change jump");
            for(int i=0;i<150;i++)v=ease.Ease(new UnityEngine.Vector2(0,-15),6,.108f,dt);
            Near(v.y,-4,.0001f,"no infinite suspension");
            float prev=-4;
            for(int i=0;i<10;i++){float n=ease.Rise(prev,12,.072f,dt);Ok(n>=prev && n<=12,"monotone lift");prev=n;}
            Near(prev,12,.0001f,"lift complete");
            foreach(var axis in new[]{new UnityEngine.Vector2(1,0),new UnityEngine.Vector2(0,1),
                new UnityEngine.Vector2(1,1),new UnityEngine.Vector2(-1,1)})
            {
                var speed=new UnityEngine.Vector2();
                for(int i=0;i<60;i++)
                {
                    speed=CycloneEase.Drive(speed,axis,dt);
                    Near((float)Math.Sqrt(speed.x*speed.x+speed.y*speed.y),Math.Min(15,40*dt*(i+1)),.0002f,"spin speed");
                }
                var idle=CycloneEase.Drive(speed,new UnityEngine.Vector2(),dt);
                Ok(idle.x==0 && idle.y==0,"release spin");
            }
            var stab=new SageMotor{Responsive=true};
            var high=new Sensors{y=60f};stab.StartDrop(1,high);
            for(int t=0;t<1.3f/dt;t++)
            {
                var plunge=stab.Step(high,dt);
                Ok(stab.stage==Stage.Stab && plunge.vy==-40f && plunge.vx==0,"tall air drop");
                high.y-=dt*40;
            }
            high.grounded=true;stab.Step(high,dt);Ok(stab.stage==Stage.Impact,"tall arrival");
            high.grounded=false;stab.StartDrop(1,high);
            for(int t=0;t<1.1f/dt;t++)stab.Step(high,dt);
            Ok(!stab.Live,"stalled air plunge must release");
        }
        Console.WriteLine("Cyclone48: 12 acceleration, speed cap, diagonal and release profiles passed.");
        Console.WriteLine("Cyclone easing, 3 physics rates, two charge times, long drop and stall release passed.");
        int links=0;
        foreach(float dt in new[]{.02f,.01f,1f/60})
        foreach(int side in new[]{-1,1})
        foreach(var stage in new[]{Stage.Cut1A,Stage.Cut1B,Stage.Follow1,Stage.Recover,
            Stage.Cut2A,Stage.Cut2B,Stage.Follow2})
        {
            bool first=stage==Stage.Cut1A || stage==Stage.Cut1B || stage==Stage.Follow1 || stage==Stage.Recover;
            var t=new Trial();t.m.Responsive=true;t.Begin(first?Skill.First:Skill.Second,side);
            for(int n=0;n<100 && t.m.stage!=stage;n++)t.Tick(dt);
            Ok(t.m.stage==stage,"attack in progress");
            t.m.Queue();
            Ok(t.m.stage==stage && t.m.queued==1,"queue does not turn the current swing");
            var draw=first?Stage.Draw2:Stage.Draw3;
            var hit=first?Stage.Cut2A:Stage.Rise;
            for(int n=0;n<120 && t.m.Live && t.m.stage!=hit;n++)t.Tick(dt);
            Ok(t.m.stage==hit && t.entered.Contains(first?Stage.Follow1:Stage.Follow2),"normal follow and contact");
            Near(t.times[draw],first?SageMotor.SecondWindup:SageMotor.ThirdWindup,dt+.0001f,"full windup "+stage);
            t.Run(dt);
            Ok(t.m.queued==0 && !t.entered.Contains(first?Stage.Rise:Stage.Stab),"one edge");
            links++;
        }
        Console.WriteLine("Regular queues: {0} single-edge branches with full windup.",links);
        foreach(float held in new[]{.075f,.162f,.199f})
        {
            var t=new Trial();t.m.Responsive=true;t.Begin(Skill.First);
            t.m.CreditDraw(Math.Min(held,SageMotor.FirstWindup),.02f);t.Run(.02f);
            Near(At(t,Stage.Cut1A),held<.1f?.04f:0,.001f,"paid preview");
            Near(t.times[Stage.Cut1A],Profile(true,Skill.First).times[Stage.Cut1A],.001f,"whole first blade");
        }
        Console.WriteLine("Stride, KIS charge thresholds, press durations, preview credit and all art timings passed.");
        foreach(float dt in new[]{.02f,.01f,1f/60})
        {
            var a=Profile(false,Skill.First,true,dt);
            var b=Profile(true,Skill.First,true,dt);
            Ok(a.entered.SequenceEqual(b.entered.Where(s=>s!=Stage.Draw3)) && a.seen.SetEquals(b.seen),"same combo sequence and shapes");
            Near(At(b,Stage.Cut1A),.10f,dt+.0001f,"first blade");
            Near(At(b,Stage.Cut2A),.511667f,dt+.0001f,"second opening");
            Near(At(b,Stage.Rise),.902778f,dt+.001f,"prequeued launch");
            Near(b.times[Stage.Draw3],.08f,dt+.0001f,"third preparation");
            Near(b.times[Stage.Follow2],.20f,dt+.001f,"second follow");
            Near(b.times[Stage.Land],.08f,dt+.001f,"short landing");
            Near(b.top,a.top,.04f,"height unchanged");
            Near(b.times[Stage.Rise],.6f,dt+.0001f,"spin unchanged");
            Near(b.poses[Stage.Rise].vx,a.poses[Stage.Rise].vx,.001f,"same launch");
            if(dt==.02f)
            {
                Near(b.f.x,a.f.x,.01f,"neutral distance unchanged");
                foreach(var stage in new[]{Stage.Cut1A,Stage.Cut1B,Stage.Cut2A,Stage.Cut2B})
                    Near(b.times[stage],a.times[stage],.0001f,"active steps "+stage);
                Console.WriteLine("Default 50Hz: first {0:F2}, second {1:F2}, rise {2:F2}, height {3:F2}, end {4:F2}",At(b,Stage.Cut1A),At(b,Stage.Cut2A),At(b,Stage.Rise),b.top,b.elapsed);
            }
        }
        var single=Profile(true,Skill.First);
        var follow=Profile(true,Skill.Second);
        Near(At(follow,Stage.Cut2A),.22f,.001f,"second from rest");
        var phase=Profile(true,Skill.Rage);var vanilla=Profile(false,Skill.Rage);
        Ok(phase.entered.SequenceEqual(vanilla.entered.Where(x=>x!=Stage.Away)),"F7 releases without involuntary launch");
        foreach(Stage st in phase.entered)
        {
            float span=st==Stage.Brake?.12f:st==Stage.Breathe?.14f:vanilla.times[st];
            Near(phase.times[st],span,.0001f,"F7 timing "+st);
        }
        Near(vanilla.times[Stage.Brake],.34f,.001f,"classic phase II");
        Near(vanilla.times[Stage.Breathe],.34f,.001f,"classic recovery");
        TestGuidance();
        Console.WriteLine("Standing: First {0:F2}, Second {1:F2}, F7 spin {2:F2}",single.elapsed,follow.elapsed,phase.times[Stage.Frenzy]);
        foreach(var st in new[]{Skill.First,Skill.Second})
        {
            var t=new Trial();t.m.Responsive=true;t.Begin(st);
            t.Tick();t.f.axisX=-1;t.Tick();
            Ok(t.m.face==-1 && t.f.vx<0,"windup reverse");
            while(t.m.stage==Stage.Draw1 || t.m.stage==Stage.Draw2)t.Tick();
            Ok(t.f.vx<0,"committed swing");
            t.f.axisX=1;
            t.Tick();Ok(t.m.face==-1,"do not turn inside blade");
            while(t.m.Live && t.m.stage!=Stage.Recover)t.Tick();
            Ok(t.m.Live && t.m.face==1 && t.f.vx>8,"follow mobility");
            t.m.Queue();t.Run();
            Ok(t.entered.Contains(st==Skill.First?Stage.Draw2:Stage.Rise),"recovery branch");
        }
        var brake=new Trial();brake.m.Responsive=true;brake.Begin(Skill.Third);brake.f.axisX=-1;
        while(!brake.m.ThirdTakeoff)brake.Tick();
        brake.f.freeSpeed=13.8f;
        for(int i=0;i<5;i++){brake.Tick();Ok(brake.f.vx>0 && !brake.m.CanReattack,"launch preserved");}
        for(int i=0;i<9;i++)brake.Tick();
        Ok(brake.f.vx<0 && brake.f.vx>=-6f && brake.f.vy>0,"air brake");
        brake.m.Queue();Ok(brake.m.queued==0,"no stale attack after rise");
        while(brake.m.stage==Stage.Rise)brake.Tick();
        Ok(brake.m.CanReattack && brake.f.vx<0,"air reattack and steer");
        Near(brake.f.vx,-13.8f,.001f,"third drop at ground speed");
        brake.f.axisX=.5f;
        brake.Tick();Near(brake.f.vx,6.9f,.001f,"third drop half stick");
        brake.f.axisX=1;
        while(brake.m.stage==Stage.ThirdEnd || brake.m.stage==Stage.Drop)brake.Tick();
        Ok(brake.m.CanReattack && brake.f.vx>0,"landing cancel");
        Near(brake.f.vx,13.8f,.001f,"third land at ground speed");
        brake.Run();
        Near(brake.top,Profile(false,Skill.Third).top,.01f,"braking preserves height");
        foreach(var s in new[]{Skill.Whirl,Skill.Plunge})
        {
            var t=Profile(true,s);var u=Profile(false,s);
            var stage=s==Skill.Whirl?Stage.CycStart:Stage.Impact;
            Ok(t.entered.SequenceEqual(u.entered) && At(t,stage)<At(u,stage)-.2f,"aerial art");
            Near(t.top,u.top,.1f,"art jump");
            Console.WriteLine("Standing {0} blade {1:F2} -> {2:F2}",s,At(u,stage),At(t,stage));
        }
        Console.WriteLine("Responsive controls: retiming, turning, active ticks, steering, braking and recovery passed.");
    }
    // Optional comparative timing test. One line per uninterrupted three-press
    // sequence: row label, second and third press times, approach time (all ms).
    static void ReplayTriples(string file)
    {
        foreach(string line in File.ReadLines(file))
        {
            string[] fields=line.Split(new char[]{','});
            double Parse(int i)=>double.Parse(fields[i],CultureInfo.InvariantCulture);
            foreach(bool fast in new[]{false,true})
            {
                var motor=new SageMotor(93){Responsive=fast};
                double chase=Parse(3);int next=1;
                double[] at={0,Parse(1),Parse(2)};
                var f=new Sensors{grounded=true,enemy=chase>0,axisX=chase>0?1:0,dx=15};
                int window=-1;Skill continuation=Skill.None;
                int second=-1,third=-1;
                motor.Start(Skill.First,1,f);
                for(int tick=20;tick<=4200;tick+=20)
                {
                    while(next<3 && at[next]<=tick)
                    {
                        if(motor.Live)motor.Queue();
                        else
                        {
                            Ok(continuation!=Skill.None && at[next]<=window,"out of window "+fields[0]);
                            motor.Start(continuation,1,f);
                            continuation=Skill.None;
                        }
                        next++;
                    }
                    if(!motor.Live)continue;
                    if(tick>chase+10){f.enemy=false;f.axisX=0;}
                    var pose=motor.Step(f,.02f);
                    if(pose.starts && motor.stage==Stage.Recover)
                    {
                        window=tick+250;
                        continuation=motor.skill==Skill.First?Skill.Second:Skill.Third;
                    }
                    if(second<0 && pose.blade==Blade.Three)second=tick;
                    if(pose.blade==Blade.Spin){third=tick;break;}
                }
                Ok(second>0 && third>second && next==3,"three-press replay "+fields[0]);
                Console.WriteLine("TRIPLE,{0},{1},{2},{3}",fields[0],fast?1:0,second,third);
            }
        }
    }
}
