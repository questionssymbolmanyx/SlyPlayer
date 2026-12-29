using System;
using System.IO;
using BepInEx.Configuration;

namespace GodhomeSage
{
    internal static class FeelOptionsTests
    {
        static void Check(bool ok,string msg)
        {
            if(!ok)throw new Exception("Feel tuning: "+msg);
        }
        static void HitPauseTests()
        {
            const float dt=.019999992f;
            var m=new SageMotor(8){Responsive=true};
            var f=new Sensors{grounded=false};
            var press=new BladeGuardBuffer();
            bool Eligible(Stage s,float ms)
            {
                m.stage=s;m.clock=ms/1000f;
                return m.CanLeadGuard(dt);
            }
            // #957/1433 and #1156–7/1369–70/1443. An early plain I may
            // wait through A and B, but cannot fire on either live blade.
            foreach(bool second in new[]{false,true})
            {
                var a=second?Stage.Cut2A:Stage.Cut1A;
                var b=second?Stage.Cut2B:Stage.Cut1B;
                var tail=second?Stage.Follow2:Stage.Follow1;
                foreach(float observed in second?new[]{24.444408f,44.444401f,64.444389f}:new[]{39.999985f,59.999977f})
                    Check(Eligible(a,observed),"observed early I "+observed);
                Check(!Eligible(a,11) && Eligible(a,11.2f) && Eligible(b,1),"120 ms physics boundary");
                press.Arm(a,1156);
                Check(press.Waiting(a) && press.Waiting(b) && !press.Match(a) && !press.Match(b) &&
                      !press.Waiting(second?Stage.Cut1B:Stage.Cut2B) && !press.Match(second?Stage.Follow1:Stage.Follow2),
                      "keep early I in the same swing");
                press.Arm(a,1157);
                Check(press.Id==1157 && press.Match(tail) && !press.Waiting(tail),"last press wins");
                press=default;
                Check(!press.Waiting(b) && !press.Match(tail),"cancelled input");
            }
            Check(!Eligible(Stage.Step2,130) && !Eligible(Stage.Draw1,50) &&
                  !Eligible(Stage.Impact,1) && !m.CanLeadGuard(0),"preload excludes anticipation and early impact");
            Check(Math.Abs(Player.StanceDuration-5d/15-.040)<1e-8 && Player.RepeatDuration==5d/15 &&
                  Math.Abs(Player.StanceDuration+Player.MissDuration-7d/12)<1e-8,"guard total and repeat unchanged");
            Check(Player.GuardPoseAge(GuardPose.Recover,.19)>.217f &&
                  Player.GuardPoseAge(GuardPose.Contact,.10)==.1f,"last recovery cel and unchanged contact");
            // Compare the projected cutoff with the actual A -> B -> Off
            // transitions, including carry from the previous anticipation.
            foreach(float step in new[]{.01f,1f/60f,.02f,1f/30f})
            foreach(Skill attack in new[]{Skill.First,Skill.Second})
            {
                var live=new SageMotor(76){Responsive=true};
                var input=new Sensors{grounded=true};
                live.Start(attack,1,input);
                int firstEligible=-1,firstBlade=-1,close=-1;
                for(int t=0;t<120 && live.Live;t++)
                {
                    var pose=live.Step(input,step);
                    if(live.InRecovery)
                    {
                        Check(press.Match(live.stage) && pose.blade==Blade.Off && live.SettlingGuard,"blade-off starts settling");
                        close=t;break;
                    }
                    if(pose.blade!=Blade.Off && firstBlade<0)firstBlade=t;
                    if(live.CanLeadGuard(step) && !press.Pending)
                    {
                        firstEligible=t;press.Arm(live.stage,7);
                    }
                    if(press.Pending)
                        Check(press.Waiting(live.stage) && pose.blade!=Blade.Off && live.CanLeadGuard(step),"live blade never cut short");
                }
                Check(firstBlade>=0 && firstEligible>=firstBlade && close>firstEligible &&
                      (close-firstEligible)*step<=.12001f &&
                      (firstEligible==firstBlade || (close-firstEligible+1)*step>.12001f),"first eligible tick");
                press=default;
            }
            // #1281, #1471, #1487 and #1492. Clock is sampled after Step.
            Check(Eligible(Stage.Impact,19.999992f) && Eligible(Stage.Rise,593.332764f) &&
                  Eligible(Stage.Cut2B,72.777588f) && Eligible(Stage.Rise,579.999634f),"last live ticks");
            Check(!Eligible(Stage.Rise,379.999817f) && !Eligible(Stage.Rise,539.999f) &&
                  Eligible(Stage.Rise,559.999634f),"no premature guard");
            Check(!Eligible(Stage.Stab,560) && !Eligible(Stage.Draw3,80) &&
                  !Eligible(Stage.Follow2,100),"preload only on final active stage");
            foreach(Stage s in new[]{Stage.Cut1B,Stage.Cut2B,Stage.Rise,Stage.Frenzy,Stage.Impact,Stage.DodgeBack})
            {
                m.stage=s;m.clock=m.Span(s);
                Check(m.CanLeadGuard(dt),"final tick "+s);
                press.Arm(s,54);
                Check(press.Pending && press.Waiting(s) && !press.Match(s) && press.Id==54,"hit pause "+s);
                Stage next=s==Stage.Cut2B?Stage.Follow2:s==Stage.Rise?Stage.ThirdEnd:
                    s==Stage.Frenzy?Stage.Breathe:s==Stage.DodgeBack?Stage.DodgeEnd:Stage.Follow1;
                Check(press.Match(next) && !press.Match(Stage.Stab) && !press.Match(Stage.Recover),
                      "first matching tail only "+s);
            }
            m.Start(Skill.Second,1,f);
            Check(m.QueueSecondPlunge() && !Eligible(Stage.Cut2B,55),"reserved leap takes priority");
            // #1358: Cut2A stopped on a clash. S+I must keep both cuts
            // and the normal leap, even if the second swing leaves a ledge.
            foreach(bool grounded in new[]{true,false})
            {
                var state=new Sensors{grounded=grounded};
                m.Start(Skill.First,1,state);
                m.stage=Stage.Cut1B;
                Check(!m.CanFreezeDrop(-1,grounded),"no first swing plunge");
                m.Start(Skill.Third,1,state);
                Check(!m.CanFreezeDrop(-1,grounded),"no third windup plunge");
                m.Start(Skill.Second,1,state);
                foreach(Stage tail in new[]{Stage.Follow2,Stage.Recover})
                {
                    m.stage=tail;
                    Check(!m.CanFreezeDrop(-1,grounded),"no frozen link in "+tail);
                }
                m.stage=Stage.Cut2A;m.clock=.044444f;
                m.Queue();
                Check(!m.CanFreezeDrop(0,grounded) && !m.CanFreezeDrop(1,grounded) && m.queued==1,
                      "plain I and W+I leave the third swing queued");
                Check(m.CanFreezeDrop(-1,grounded) && m.QueueSecondPlunge() && m.queued==0,
                      "frozen S+I replaces the queued third swing");
                Check(!m.CanFreezeDrop(-1,grounded) && !m.QueueSecondPlunge(),"no duplicate leap");
                bool cut=false,follow=false;
                for(int i=0;i<20 && m.skill==Skill.Second;i++)
                {
                    m.Step(state,dt);
                    cut|=m.stage==Stage.Cut2B;
                    follow|=m.stage==Stage.Follow2;
                }
                Check(cut && follow && m.skill==Skill.Plunge && m.stage==Stage.Crouch && !m.Fourth,
                      "second swing finishes before full plunge");
                m.Start(Skill.Second,1,state);m.stage=Stage.Cut2B;
                Check(m.CanFreezeDrop(-1,grounded) && m.QueueSecondPlunge(),"Cut2B freeze");
                m.Stop();
                m.Start(Skill.Second,1,state);
                Check(m.CanFreezeDrop(-1,grounded),"interruption drops the old request");
            }
            foreach(float ms in new[]{239.999939f,479.999725f})
            {
                m.Start(Skill.Third,1,f);
                m.stage=Stage.Rise;m.clock=ms/1000f;
                Check(m.CanFreezeDrop(-1,false) && !m.CanFreezeDrop(1,false) &&
                      !m.CanFreezeDrop(0,false) && !m.CanFreezeDrop(-1,true),"frozen S+I only");
                m.stage=Stage.ThirdEnd;
                Check(!m.CanFreezeDrop(-1,false),"no recovery direction link");
            }
            m.StartSaw(1,f);
            Check(m.CanFreezeDrop(-1,false),"manual saw in air");
            m.stage=Stage.Breathe;
            Check(!m.CanFreezeDrop(-1,false),"no manual saw recovery plunge");
            Check(Player.GuardGrace==.180 && BladeGuardBuffer.Lead==.060 && BladeGuardBuffer.SwingLead==.120,"guard timing");
            Console.WriteLine("Hit pause: second leap, fourth, 120/60 ms I buffer, stance, direction lock and grace passed.");
        }
        static void GuardTimingTests()
        {
            Check(BladeGuardBuffer.Settle==.06f && BladeGuardBuffer.Settling(.0599) &&
                  BladeGuardBuffer.Settling(.040) && !BladeGuardBuffer.Settling(.060),
                  "60 ms boundary and no delay on a late press");
            var slot=new BladeGuardBuffer();
            slot.Arm(Stage.Cut2B,635);
            Check(!slot.BindRecovery(Stage.Follow1,true,false) &&
                  slot.BindRecovery(Stage.Follow2,true,false) && slot.Id==635 && !slot.FromTail,
                  "second cut bound to the correct close");
            slot.ArmTail(false,636);
            Check(!slot.Waiting(Stage.Follow2) && slot.FromTail && slot.Id==636 &&
                  slot.BindRecovery(Stage.Recover,true,false) && !slot.BindRecovery(Stage.Draw3,false,false),
                  "new edge replaces pending input without surviving next swing");
            slot.Arm(Stage.Rise,2);
            Check(slot.BindRecovery(Stage.Drop,true,false) && slot.BindRecovery(Stage.Land,true,false) &&
                  !slot.BindRecovery(Stage.Idle,false,false),"drop to land retains same edge");
            slot.ArmTail(true,3);
            Check(slot.Native && slot.Pending && slot.Id==3 && !slot.Waiting(Stage.Idle) &&
                  slot.BindRecovery(Stage.Idle,false,true) && !slot.BindRecovery(Stage.Follow1,true,false),
                  "native tail is isolated");
            slot=default;
            Check(!slot.Pending && !slot.BindRecovery(Stage.Idle,false,true) &&
                  !slot.BindRecovery(Stage.Follow2,true,false),"clear on cancel");
            // #635: the closing tick of #634 already had a 33 ms animation
            // clock. Do not count the carried fraction or the current tick.
            var motor=new SageMotor(634){Responsive=true};
            var f=new Sensors{grounded=true};
            motor.Start(Skill.Second,1,f);
            const float step=.019999992f;
            for(int n=0;n<60 && !motor.InRecovery;n++)motor.Step(f,step);
            Check(motor.stage==Stage.Follow2 && motor.clock>.03f && motor.SettlingGuard,"#635 initial tick");
            for(int n=0;n<10;n++)Check(motor.SettlingGuard,"reads during hitstop cannot age the gate");
            motor.Step(f,step);Check(motor.SettlingGuard,"#635 after 20 ms");
            motor.Step(f,step);Check(motor.SettlingGuard && motor.InRecovery,"#635 after 40 ms");
            motor.Step(f,step);Check(!motor.SettlingGuard && motor.InRecovery,"#635 after 60 ms");
            motor.Step(f,step);Check(!motor.SettlingGuard,"#367 direct late I");
            motor.Stop();Check(!motor.SettlingGuard,"no idle delay");
            Console.WriteLine("Guard timing: 60 ms from blade close, native, same-swing handoff, cancel and #635 passed.");
        }
        static void CounterTimingTests()
        {
            Check(Player.RepeatDelay==.060 && Player.GuardGrace==.180 &&
                  Player.ControlBridge==.100 && Player.GuardPreload==.100,"independent I timers");
            Check(!Player.ValidRepeatTap(-1) && Player.ValidRepeatTap(0) &&
                  Player.ValidRepeatTap(.100) && !Player.ValidRepeatTap(.1005),"last tap cutoff");
            // 2.67.0 registered these 11 immediate repeats. Before 60 ms,
            // protect against the contact without spending the held/tapped I.
            foreach(double ms in new[]{0,.594,4.163,3.813,4.163,8.340,3.098,4.163,11.194,3.582,19.039,6.846,59.99})
            {
                double t=ms/1000;
                Check(Player.RepeatWaiting(t) && !Player.RepeatExpired(t) && Player.GuardProtected(t),
                      "protect only "+ms);
            }
            // #561 (Last Judge), #646, and both sides of the new deadline.
            foreach(double t in new[]{.060,.103541,.10788,.17999})
                Check(!Player.RepeatWaiting(t) && !Player.RepeatExpired(t) && Player.GuardProtected(t),
                      "live-contact repeat during shield "+t);
            Check(!Player.GuardProtected(.180) && !Player.RepeatExpired(.180) &&
                  !Player.RepeatExpired(.3933) && Player.RepeatExpired(.39334) &&
                  Player.RepeatExpired(.060+5d/15),"full repeat span independent of grace");
            foreach(double step in new[]{.019999992,.01,1d/60,1d/30})
            {
                int n=0;
                while(n<20 && Player.RepeatWaiting(n*step))n++;
                Check(n*step>=.059999 && (n-1)*step<.060 &&
                      !Player.RepeatExpired(n*step) && Player.GuardProtected(n*step),"first repeat tick");
            }
            Console.WriteLine("Counter timing: 11 early contacts, #561/#646, 60 ms gate, 180 ms grace, full repeat and 100 ms input passed.");
        }
        static void RecoveryTests()
        {
            HitPauseTests();GuardTimingTests();CounterTimingTests();
            var cd=new ManualSawCooldown();
            Check(cd.Remaining(0)==0,"no initial cooldown");
            cd.Finish(4);
            Check(Math.Abs(cd.Remaining(4)-.1)<1e-6 && cd.Remaining(4.099)>0 &&
                  cd.Remaining(4.1)==0 && cd.Remaining(5)==0,"cooldown expiry, no refresh");
            foreach(string state in new[]{"G Slash End","D Slash End","Cyclone End","Cyc Send Msg","Regain Control"})
            {
                Check(ArtGuardBuffer.Tail(state),"end clip "+state);
                var guard=new ArtGuardBuffer();
                guard.Arm(1,17);
                Check(!guard.Ready(1.05,state,true) && guard.Pending,"wait for native close");
                Check(!guard.Ready(1.11,"Inactive",false) && guard.Ready(1.12,"Inactive",true) &&
                      guard.Id==17,"native input transfer");
                Check(!guard.Ready(1.36,"Inactive",true) && !guard.Pending,"expired");
            }
            foreach(string state in new[]{"G Slash","Stop Move","Dash Slash"})
            {
                int kind=state=="Dash Slash"?36:30;
                Check(ArtGuardBuffer.Tail(state,kind) && !ArtGuardBuffer.Tail(state,66-kind),"own collider only");
                var guard=new ArtGuardBuffer();guard.Arm(1,7);
                Check(!guard.Ready(1.02,state,true,kind) && guard.Pending &&
                      !guard.Ready(1.09,"Regain Control",true) && guard.Ready(1.11,"Inactive",true),
                      "preserve I after blade close");
            }
            foreach(string state in new[]{"Stop Move","G Slash","Dash Slash","Cyclone Spin","Cyclone Extend",
                                           "Cyclone Start","Hover Start","Cancel All",null})
            {
                var guard=new ArtGuardBuffer();
                guard.Arm(1,4);
                Check(!ArtGuardBuffer.Tail(state) && !guard.Ready(1.01,state,true) &&
                      !guard.Ready(1.02,"Inactive",true),"disarm "+state);
            }
            foreach(float dt in new[]{1f/30f,.02f,1f/60f,.01f})
            foreach(bool responsive in new[]{true,false})
            foreach(Skill skill in new[]{Skill.First,Skill.Second,Skill.Third,Skill.Rage,Skill.Plunge,Skill.Dodge})
            {
                var m=new SageMotor(3){Responsive=responsive};
                var f=new Sensors{grounded=true};
                if(skill==Skill.Rage)m.StartSaw(1,f);else m.Start(skill,1,f);
                bool tail=false;
                int recoveryTicks=0;
                for(int i=0;i<400 && m.Live;i++)
                {
                    var p=m.Step(f,dt);
                    if(!m.Live)break;
                    if(p.blade!=Blade.Off)Check(!m.InRecovery,"no live blade cancel "+m.stage);
                    if(m.stage==Stage.FourthLand || m.stage==Stage.Apex || m.stage==Stage.Stab ||
                       m.stage==Stage.Crouch || m.stage==Stage.Draw3)Check(!m.InRecovery,"no early I");
                    if(m.stage==Stage.Follow1 || m.stage==Stage.Follow2 || m.stage==Stage.Breathe ||
                       m.stage==Stage.ThirdEnd || m.stage==Stage.Drop || m.stage==Stage.Land ||
                       m.stage==Stage.DodgeEnd || m.stage==Stage.Recover)
                        Check(m.InRecovery,"I recovery "+m.stage);
                    if(m.InRecovery)
                    {
                        tail=true;
                        Check(m.SettlingGuard==(recoveryTicks*dt<.059999f),"settle timing "+skill+" "+m.stage+" "+dt);
                        recoveryTicks++;
                        Check(!m.QueueSecondPlunge(),"no S+I in "+m.stage);
                        if(skill==Skill.Rage || skill==Skill.Third)
                        {
                            m.Queue();
                            Check(m.queued==0 && !m.HoldForSpin,"no J plunge in "+m.stage);
                        }
                    }
                    if(m.stage==Stage.Leap){f.grounded=false;f.vy=-1;}
                    if(m.stage==Stage.Stab)f.grounded=true;
                }
                Check(tail && recoveryTicks*dt>=.06f && !m.Live && !m.InRecovery && !m.SettlingGuard,"complete recovery "+skill+" "+m.stage);
            }
            Console.WriteLine("Recovery I: active blades, 6 move routes, 4 tick rates, native return, timeout, no spin J and saw cooldown passed.");
        }
        internal static void Run()
        {
            string path=Path.Combine(Path.GetTempPath(),"sly-feel-"+Guid.NewGuid().ToString("N")+".cfg");
            var cfg=new ConfigFile(path,false){SaveOnConfigSet=false};
            try
            {
                FeelOptions.Bind(cfg);
                Check(cfg.Count==21 && FeelOptions.Trace && FeelOptions.PlungeTrim==.06f,"binding");
                Check(Footsteps.Rate==1.2f,"shared travel rate");
                Check(FeelOptions.SawLink==.10f && FeelOptions.SawCooldown==.10f,"spin timing");
                RecoveryTests();
                foreach(int legacy in new[]{80,90,100,200,220,300})
                {
                    cfg["InputFeel","SawLinkMs"].BoxedValue=legacy;
                    FeelOptions.Bind(cfg);
                    Check(FeelOptions.SawLink==Math.Min(100,legacy)/1000f,"settings cap");
                    var motor=new SageMotor(7){Responsive=true};
                    Check(motor.Span(Stage.ThirdEnd)==FeelOptions.SawLink,"third recovery duration");
                }
                Console.WriteLine("Third recovery 80/90/100 ms and legacy 200/220/300 ms cap passed.");
                Check(SageMotor.FourthFollow==.12f && SageMotor.FourthRecovery==.12f,"default fourth timing");
                // #217, #780 and #1310 pressed J in the final 60 ms.
                // Release control earlier. Never enqueue a fifth strike.
                foreach(bool responsive in new[]{false,true})
                {
                    var state=new Sensors{grounded=true};
                    var ordinary=new SageMotor(75){Responsive=responsive};
                    ordinary.StartDrop(1,state);
                    int frames=0,impacts=0;
                    while(ordinary.Live && frames<50)
                    {
                        ordinary.Queue();
                        Check(ordinary.DropInputLock && ordinary.queued==0,"J locked until free");
                        var pose=ordinary.Step(state,.02f);
                        if(ordinary.stage==Stage.Impact && pose.starts)impacts++;
                        if(ordinary.Live && ordinary.stage!=Stage.Stab)frames++;
                    }
                    Check(!ordinary.Live && !ordinary.DropInputLock && impacts==1 &&
                          frames==(responsive?21:24),"normal landing release");
                }
                // Exercise independent bounds with long, short and no enemy protection.
                foreach(int trim in new[]{0,60,80})
                foreach(int follow in new[]{110,120,180})
                foreach(int recovery in new[]{110,120,160,200})
                foreach(float shield in new[]{0f,.06f,.25f})
                foreach(float dt in new[]{.02f,1f/60f,.01f})
                {
                    cfg["InputFeel","PlungeTrimMs"].BoxedValue=trim;
                    cfg["InputFeel","FourthFollowMs"].BoxedValue=follow;
                    cfg["InputFeel","FourthRecoveryMs"].BoxedValue=recovery;
                    FeelOptions.Bind(cfg);
                    var m=new SageMotor(9){Responsive=true};
                    var input=new Sensors{grounded=true,enemy=true,dx=2};
                    m.StartDrop(1,input,true);
                    int ticks=0,wait=0,hit=0;
                    while(m.Live && ticks<100)
                    {
                        input.fourthEvasion=Math.Max(0f,shield-wait*dt-.00001f);
                        m.Queue();
                        Check(m.queued==0 && m.DropInputLock,"no early input");
                        var pose=m.Step(input,dt);
                        if(!m.Live || m.stage==Stage.Stab)continue;
                        ticks++;
                        if(m.stage==Stage.FourthLand)wait++;
                        if(m.stage==Stage.Impact && pose.starts)hit++;
                        if(m.stage==Stage.Recover || m.stage==Stage.Follow1)
                            Check(m.Span(m.stage)>.0199f,"short stage");
                    }
                    float expectedTrim=Math.Min(trim/1000f,Math.Max(0,recovery/1000f-.5f*wait*dt-.020f));
                    float expect=Tuning.FirstB+(follow+recovery)/1000f-expectedTrim;
                    Check(!m.Live && !m.DropInputLock && hit==1 && Math.Abs(ticks*dt-expect)<dt+.0001f,"fourth variable timing");
                }
                var choice=new PressChoice();
                choice.Begin(0,.45f,true);choice.Sample(.404172);
                Check(choice.Decide(.4f)=="release" && choice.Decide(.399f)=="short","recorded release boundary");
                foreach(bool high in new[]{true,false})
                {
                    foreach(var pair in cfg)
                    {
                        var e=pair.Value;
                        if(e.BoxedValue is bool)e.BoxedValue=high;
                        else
                        {
                            e.SetSerializedValue(high?"9000":"-9000");
                            Check(e.Description.AcceptableValues.IsValid(e.BoxedValue),pair.Key.Key);
                        }
                    }
                    FeelOptions.Bind(cfg);
                    Check(FeelOptions.SawCooldown==(high?.20f:.04f),"manual cooldown bounds");
                    Check(FeelOptions.PlungeTrim==(high?.08f:0),"plunge recovery bounds");
                    Check(FeelOptions.Trace==high && Footsteps.Rate==(high?1.65f:1f),"movement bound");
                    Check(PressChoice.TimeFor(1f)==(high?.85f:.55f),"charge duration");
                    Check(Player.IDirection(true,.5f)==(high?0:1),"directional art");
                    Check(PressChoice.TapLimit+PressChoice.Grace<PressChoice.TimeFor(.75f),"distinct tap");
                    Check(CycloneEase.FallLimit==(high?8f:2f),"preparation speed");
                    var motor=new SageMotor(11){Responsive=true};
                    var f=new Sensors{grounded=true,enemy=true,dx=2,fourthEvasion=.2f};
                    Check(motor.Span(Stage.Draw2)==.16f && motor.Span(Stage.Draw3)==.08f,"windup");
                    motor.StartDrop(1,f,true);
                    int settle=0,opens=0,lockSteps=0;
                    for(int tick=0;tick<40 && motor.Live;tick++)
                    {
                        var pose=motor.Step(f,.02f);
                        if(motor.stage==Stage.Stab || !motor.Live)continue;
                        lockSteps++;
                        if(motor.stage==Stage.FourthLand)settle++;
                        if(pose.starts && motor.stage==Stage.Impact)opens++;
                    }
                    Check(settle==(high?9:0) && opens==1 && lockSteps==(high?18:14),"fourth bounds");
                }
            }
            finally
            {
                foreach(var pair in cfg)pair.Value.BoxedValue=pair.Value.DefaultValue;
                FeelOptions.Bind(cfg);
                if(File.Exists(path))File.Delete(path);
            }
            Console.WriteLine("Input and movement: 21 entries, 400 ms boundary, fallback, min/max, fourth delay and fixed draw passed.");
        }
    }
}
