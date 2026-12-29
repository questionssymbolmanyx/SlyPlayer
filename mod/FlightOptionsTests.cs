using System;
using System.IO;
using BepInEx.Configuration;

namespace GodhomeSage
{
    internal static class FlightOptionsTests
    {
        static void Check(bool ok,string label)
        {
            if(!ok)throw new Exception("Flight tuning: "+label);
        }
        static void Near(float actual,float expected,string label)
        {
            Check(Math.Abs(actual-expected)<.001f,label+" "+actual+" expected "+expected);
        }
        internal static void Run()
        {
            string file=Path.Combine(Path.GetTempPath(),"sly-flight-"+Guid.NewGuid().ToString("N")+".cfg");
            try
            {
                var cfg=new ConfigFile(file,false){SaveOnConfigSet=false};
                FlightOptions.Bind(cfg);
                Check(cfg.Count==22,"config count");
                Near(SageMotor.FlightSpeed,35,"default cruise");
                Near(SageMotor.SawSpeed,4,"default spin");
                Near(SageMotor.SawInset,.4f,"default inset");
                Near(RageTracker.LeadSeconds,.06f,"default prediction");
                // Exercise the same BepInEx parser and clamping as the game.
                foreach(bool upper in new[]{false,true})
                {
                    foreach(var pair in cfg)
                    {
                        var entry=pair.Value;
                        Check(pair.Key.Section=="Flight","section");
                        entry.SetSerializedValue(upper?"9999":"-9999");
                        var bounds=entry.Description.AcceptableValues;
                        Check(bounds!=null && bounds.IsValid(entry.BoxedValue),pair.Key.Key+" range");
                    }
                    float speed=upper?38:26, saw=upper?4:2, inset=upper?.58f:.25f;
                    Near(SageMotor.FlightSpeed,speed,"cruise");
                    Near(SageMotor.SawSpeed,saw,"spin");
                    Near(SageMotor.SawInset,inset,"inset");
                    var target=new Sensors{enemy=true,dx=10,axisX=1};
                    var tracker=new RageTracker();
                    tracker.Measure(ref target,0,0,.02f);
                    tracker.Measure(ref target,.2f,0,.02f);
                    Near(target.leadX,upper?.9f:.3f,"lead");
                    tracker.Measure(ref target,.2f,0,.02f);
                    Near(target.leadX,upper?.675f:.06f,"smoothing");
                    Near(RageTracker.Score(target,0,10,1),upper?420:180,"direction bias");
                    tracker.Measure(ref target,22f,0,.02f);
                    Near(target.leadX,0,"teleport reset");
                    foreach(var dt in new[]{.01f,1f/60f,.02f})
                    foreach(int face in new[]{-1,1})
                    {
                        var m=new SageMotor(55){Responsive=true};
                        var f=new Sensors{axisX=face,held=true,reach=3.62f};
                        m.Start(Skill.Rage,face,f);
                        Near(m.Step(f,dt).vx,face*speed,"flight speed");
                        m.StartSaw(face,f);
                        int pulses=0;
                        for(int tick=0;tick<70 && m.stage==Stage.Frenzy;tick++)
                        {
                            var v=m.Step(f,dt);
                            Near(v.vx,face*saw,"manual horizontal");Near(v.vy,0,"no unwanted lift");
                            if(v.beat>pulses)Check(v.beat==++pulses,"manual order");
                        }
                        Check(pulses==3,"manual count");
                        var steer=new Sensors{axisY=1f,enemy=true,dx=-4*face};
                        m.StartSaw(face,steer);
                        Near(m.Step(steer,dt).vy,0,"activation tap stays level");
                        while(m.clock+.00001f<SageMotor.SawLiftDelay)
                            Near(m.Step(steer,dt).vy,0,"activation delay");
                        Near(m.Step(steer,dt).vy,saw,"held up");
                        steer.axisX=-face;
                        var diagonal=m.Step(steer,dt);
                        Check(diagonal.vx*face<0 && diagonal.vy>0,"manual diagonal");
                        Near(diagonal.vx*diagonal.vx+diagonal.vy*diagonal.vy,saw*saw,"speed cap");
                        steer.roof=true;
                        Near(m.Step(steer,dt).vy,0,"roof");
                        steer.roof=false;steer.axisX=0;steer.axisY=-1;
                        Near(m.Step(steer,dt).vy,-saw,"manual down");
                        steer.grounded=true;
                        Near(m.Step(steer,dt).vy,0,"floor");
                        steer.axisY=0;steer.held=true;
                        var still=m.Step(steer,dt);
                        Near(still.vx,0,"no auto pursuit");Near(still.vy,0,"release stops");
                        steer.axisX=face;steer.right=face>0;steer.left=face<0;
                        Near(m.Step(steer,dt).vx,0,"wall");
                        steer.left=steer.right=false;
                        for(int i=0;i<60 && m.stage==Stage.Frenzy;i++)m.Step(steer,dt);
                        Check(m.stage==Stage.Breathe,"manual recovery");
                        steer.axisX=-face;steer.axisY=1;
                        var turn=m.Step(steer,dt);
                        Near(turn.vx,-face*saw,"reverse in recovery");Near(turn.vy,0,"stop lift on recovery");
                        steer.axisX=0;
                        Near(m.Step(steer,dt).vx,0,"release in recovery");
                        f.enemy=f.hasEdge=true;f.rimX=4*face;f.dx=4.5f*face;
                        m.Start(Skill.Rage,face,f);
                        f.enemy=f.hasEdge=false;
                        for(int i=0;i<20 && m.stage==Stage.Brake;i++)m.Step(f,dt);
                        Check(m.stage==Stage.Frenzy,"F7 spin");
                        Near(m.Step(f,dt).vx,face*saw,"F7 spin speed");
                        f.enemy=true;f.dx=4*face;f.axisX=0;
                        foreach(var kind in new[]{Skill.First,Skill.Second})
                        {
                            m.Start(kind,face,f);
                            var draw=kind==Skill.First?Stage.Draw1:Stage.Draw2;
                            var step=kind==Skill.First?Tuning.StepOne:Tuning.StepTwo;
                            Near(m.EarlySpeed,step*(upper?1.2f:.8f),"early speed");
                            if(kind==Skill.Second)Near(m.Span(draw),.16f,"preserved second windup");
                            for(int tick=0;tick<40 && m.stage==draw;tick++)m.Step(f,dt);
                            Check(m.EarlyReach>1,"tracked enemy");
                            Near(m.EarlyGoal,m.EarlyReach*(upper?.77f:.54f),"early spacing");
                        }
                        m.Start(Skill.Third,face,f);
                        Near(m.Span(Stage.Draw3),.08f,"preserved third windup");
                        f.axisX=-face;
                        for(int tick=0;tick<40 && m.ThirdMode!="manual";tick++)m.Step(f,dt);
                        float onset=m.clock-dt;
                        float requested=upper?.16f:.06f;
                        Check(m.ThirdMode=="manual" && onset+.0001f>=requested && onset<requested+dt+.0001f,
                            "reverse input applies after takeoff");
                    }
                }
            }
            finally
            {
                FlightOptions.Bind(null);
                if(File.Exists(file))File.Delete(file);
            }
            Near(SageMotor.FlightSpeed,35,"unbound fallback");
            Console.WriteLine("Flight tuning: 22 ranges, 50/60/100 Hz, both directions, spacing, steering, manual saw, tracking and resets passed.");
        }
    }
}
