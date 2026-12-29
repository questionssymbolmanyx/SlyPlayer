using System;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using GodhomeSage;
using Knight;

partial class Test
{
    static void CheckTransitions(Dictionary<int,Library.Track> tracks,HashSet<int> sprites)
    {
        var lib=new Library();
        foreach(var pair in tracks)lib.clips[pair.Key]=pair.Value;
        int cases=0;
        void Sequence(JoinPose join,int step,params int[] ids)
        {
            cases++;
            for(int i=0;i<ids.Length;i++)
            {
                int id=ids[i];
                Ok(sprites.Contains(id) && StrideFlow.Frame(join,step*i/1000.0)==id &&
                   StrideFlow.Frame(join,(step*(i+1)-.01)/1000)==id,"transition frame "+join+"/"+i);
                Ok(StrideFlow.Mirror(id)==(id==96 || id==97?-1:1),"previous face "+join);
            }
            Ok(StrideFlow.Frame(join,ids.Length*step/1000.0)==-1,"free stride "+join);
        }
        Sequence(JoinPose.IdleRun,40,1,103);
        Sequence(JoinPose.ShortRun,40,103);
        Sequence(JoinPose.TurnRun,32,96,97,1);
        Sequence(JoinPose.LandIdle,50,2,0,1);
        Sequence(JoinPose.LandRun,36,2,0,103);
        Sequence(JoinPose.LandWalk,40,2,0,1);
        Sequence(JoinPose.AirCutIdle,40,0,1,7);
        Sequence(JoinPose.AirCutRun,32,0,1,103);
        Sequence(JoinPose.DashRun,32,102,103);
        Sequence(JoinPose.SlashRun,32,1,103);
        Ok(cases+1==Enum.GetValues(typeof(JoinPose)).Length,"all locomotion joins");
        var flow=new StrideFlow();
        int Draw(double t,bool moving,bool right=true,bool walk=false)=>flow.Ground(t,moving,right,walk,out _);
        Ok(Draw(1,false)==-1 && Draw(1.02,true)==1 && Draw(1.06,true)==103 &&
            Draw(1.1,true)==-1,"first step then travel clock");
        Ok(Draw(1.12,false)==-1 && Draw(1.15,true)==103 && flow.Join==JoinPose.ShortRun,"restart");
        Ok(Draw(1.17,true,false)==96 && Draw(1.202,true,false)==97 && Draw(1.244,true,false)==1 &&
            Draw(1.27,true,false)==-1,"reverse in motion");
        Ok(Draw(1.29,false,true)==-1 && Draw(1.31,true,true)==96,"one stationary tick while reversing");
        flow.Clear();
        Ok(Draw(1.32,true)==-1,"hurt or attack cancels drawing immediately");
        flow.Note(LastPose.Air,2);
        Ok(Draw(2.01,false)==2 && Draw(2.06,true)==0 && Draw(2.09,true)==103 &&
            Draw(2.12,true)==-1,"change landing intent without replay");
        flow.Note(LastPose.Air,3);
        Ok(Draw(3.01,true,true,true)==2 && flow.Join==JoinPose.LandWalk,"walk on landing");
        flow.Note(LastPose.AirCut,4);flow.Note(LastPose.Air,4.04);
        Ok(Draw(4.08,false)==0 && Draw(4.15,true)==103 && flow.Join==JoinPose.AirCutRun,
            "short flight joins the cut");
        flow.Note(LastPose.AirCut,5);flow.Note(LastPose.Air,5.13);
        Ok(Draw(5.14,false)==2 && flow.Join==JoinPose.LandIdle,"no delayed cut");
        flow.Note(LastPose.Slash,6);
        Ok(Draw(6.01,true)==1 && flow.Join==JoinPose.SlashRun && Draw(6.02,false)==-1,"run after slash");
        flow.Note(LastPose.Dash,7);
        Ok(flow.Ground(7.01,true,true,false,out bool first)==102 && first &&
            flow.Ground(7.01,true,true,false,out first)==102 && !first,"one dash join during hitstop");
        flow.Note(LastPose.Air,8);
        Ok(Draw(8.3,true)==-1 && Draw(8.2,false)==-1,"scene gap or clock reset");
        foreach(bool side in new[]{false,true})
        {
            int[] expected=side?new[]{132,132,132,134,134,133,133,133,135,135,136,136,136}:
                new[]{2,2,2,0,0,0,1,1,1,0,0,4,4};
            for(int i=0;i<expected.Length;i++)
            {
                var p=new GodhomeSage.Pose{clip=side?33:42,elapsed=.02f*i};
                int cel=StrideFlow.CombatFrame(Stage.Bounce,p,true,false,lib);
                Ok(cel==expected[i] && sprites.Contains(cel),"wall/floor contact "+i);
                Ok(StrideFlow.CombatFrame(Stage.Bounce,p,false,false,lib)==tracks[p.clip].Sample(p.elapsed),
                    "classic pose unchanged");
            }
        }
        foreach(bool manual in new[]{true,false})
        {
            var motor=new SageMotor(1){Responsive=true};
            var target=new Sensors{dx=3,enemy=true};
            if(manual)motor.StartSaw(1,target);else motor.Start(Skill.Rage,1,target);
            int n=0;
            int[] ids={38,38,39,39,58,58,50};
            for(int i=0;i<60 && motor.Live;i++)
            {
                var pose=motor.Step(target,.02f);
                if(!motor.Live)break;
                int cel=StrideFlow.CombatFrame(motor.stage,pose,motor.Guided,motor.Stationary,lib);
                if(motor.stage==Stage.Breathe)
                    Ok(cel==ids[n++] && pose.blade==Blade.Off && sprites.Contains(cel),"unlit saw tail "+n);
                else Ok(cel==tracks[pose.clip].Sample(pose.elapsed),"preserve takeoff, edge and flight");
            }
            Ok(n==ids.Length,"one complete saw return");
        }
        Console.WriteLine("Motion joins: 10 grounded exits, 13 contact ticks per surface, both 7-tick saw tails verified.");
    }

    static void CheckQuickMap()
    {
        for(int i=0;i<8;i++)
            Ok(MapSession.Ready((i&1)!=0,(i&2)!=0,(i&4)!=0)==(i==5),"map acquisition and input gates");
        var m=new MapSession();
        Ok(!m.QueueInventory() && !m.Complete(),"foreign double tap ignored");
        m.Open();
        Ok(!m.Timeout("Map Idle",2) && !m.QueueInventory(),"held map not interrupted");
        m.Close(10);
        Ok(!m.Timeout("Close Map",10.35) && m.Timeout("Close Map",10.37) &&
           m.Timeout("Double Fail",10.37) && !m.Timeout("Map Idle",11),"animation safety");
        Ok(!m.Complete() && !m.Active,"release without inventory");
        m.Open();m.Close(12);
        Ok(m.QueueInventory() && !m.QueueInventory() && !m.Timeout("Close Map",14),"single inventory route");
        Ok(m.Complete() && !m.Complete() && !m.Active,"single dispatch after regain");
        Ok(MapSession.Route("Open Map","OPEN QUICK MAP") && MapSession.Route("Quick Cancel","CLOSE QUICK MAP") &&
            !MapSession.Route("Close Map","CLOSE QUICK MAP") && !MapSession.Route("Map Idle","MAPWALK END") &&
            !MapSession.Route("Open Map","HERO DAMAGED"),"event register scoped to map");
        int blades=0;
        foreach(int style in new[]{0,8,9,10,45,46,30,36})
        for(int id=0;id<159;id++)
        {
            if(!SlyView.MissingNail(style,id,out float x,out float y,out float angle))continue;
            Ok((style==8 || style==10 || style==45 || style==46) && x>=0 && x<16 && y<=21 &&
               angle>=19 && angle<=30,"only unarmed originals receive the held nail");
            blades++;
        }
        Ok(blades==14 && !MotionTable.Seated(Motion.MapIdle) && MotionTable.Seated(Motion.BenchMap),"armed originals not doubled");
        Console.WriteLine("Map acquisition, hold, release, double tap, safety and 14 unarmed native poses passed.");
    }
    static void TestInk()
    {
        CheckQuickMap();
        var used=new HashSet<Motion>();
        int nNamed=0;
        string[] names=File.ReadAllLines(Path.Combine(paths[3],"..","KnightClips.txt"));
        foreach(string name in names)
        {
            var next=MotionTable.Named(name);
            if(next!=Motion.None){nNamed++;used.Add(next);}
        }
        foreach(Strike attack in Enum.GetValues(typeof(Strike)))
            foreach(bool alt in new[]{true,false})used.Add(MotionTable.SlashFor(attack,alt));
        used.Add(Motion.BenchMap);used.Add(Motion.Pogo);
        // Host gestures enter via Challenge.cs, outside the KIS clip list.
        var hero=(Player)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Player));
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        foreach(string clip in new[]{"Taunt","Taunt Back","Taunt Straight Back","Taunt Straight Back Q",
                                     "Taunt Back Up","Challenge Start","Challenge Strong"})
        {
            Ok(Player.ChallengeStart(clip),"challenge source "+clip);
            typeof(Player).GetMethod("SelectGesture",flags).Invoke(hero,new object[]{clip});
            foreach(string field in new[]{"gesturePose","gestureReturn"})
                used.Add((Motion)typeof(Player).GetField(field,flags).GetValue(hero));
        }
        foreach(Motion m in Enum.GetValues(typeof(Motion)))Ok(used.Contains(m),"Missing KIS route: "+m);
        Console.WriteLine(names.Length+" KIS clips checked, "+nNamed+" direct clip routes. All "+(used.Count-1)+" custom motions reachable.");
        var state=new Knight.HeroControllerStates();
        Motion Pick(string clip,bool down=false,bool locked=false,bool charged=false,bool moving=false)
            =>MotionTable.Pick(state,clip,down,locked,charged,moving);
        Ok(Pick("Idle")==Motion.None && Pick("Run")==Motion.None && Pick("Airborne")==Motion.None,"Godhome base");
        foreach(var n in new[]{"NA Big Slash","NA Dash Slash","NA Cyclone"})Ok(Pick(n)==Motion.None,"native art "+n);
        state.dashing=true;
        Ok(Pick("Idle")==Motion.None && Pick("Idle",true)==Motion.DashDown,"dash directions");
        state.shadowDashing=true;
        Ok(Pick("Shadow Dash Sharp")==Motion.ShadeSharp && Pick("Shadow Dash Down Sharp",true)==Motion.ShadeDrill,"sharp shadow");
        state.recoiling=true;
        Ok(Pick("Shadow Dash")==Motion.None,"recoil priority");
        state=new Knight.HeroControllerStates{wallSliding=true};
        Ok(Pick("Idle")==Motion.WallSlide && Pick("Idle",false,false,true)==Motion.None,"wall vs charge");
        state.wallSliding=false;
        Ok(Pick("Airborne",false,true)==Motion.WallKick,"wall jump");
        state.doubleJumping=true;
        Ok(Pick("Airborne")==Motion.DoubleJump,"double jump");
        state=new Knight.HeroControllerStates{spellQuake=true,casting=true};
        Ok(Pick("Quake Fall 2")==Motion.QuakeDark && Pick("Quake Land")==Motion.QuakeLand && Pick("Fireball")==Motion.QuakeFall,"dive");
        state=new Knight.HeroControllerStates{swimming=true};
        Ok(Pick("Airborne")==Motion.Float && Pick("Airborne",moving:true)==Motion.Swim,"swim");
        state=new Knight.HeroControllerStates{focusing=true};
        Ok(Pick("Idle")==Motion.Focus && Pick("Focus Get Once")==Motion.FocusPulse && Pick("Slug Walk BS Quick")==Motion.CrawlBoth,"focus");
        state=new Knight.HeroControllerStates{onGround=true};
        Ok(Pick("Sit Map Open")==Motion.BenchOpen && Pick("Map Walk")==Motion.MapWalk,"maps");
        Ok(Pick("DN Slash Antic")==Motion.DreamReady && Pick("DG Warp In")==Motion.GateIn,"dream");
        Ok(MotionTable.SlashFor(Strike.Wall,false)==Motion.WallCut && MotionTable.SlashFor(Strike.Air,true)==Motion.AirReturn,"cut routing");
        foreach(var k in new[]{1f,1.15f,1.25f,1.4f})
        {
            Near(Player.GripScale(k,.01f),1,1e-5f,"windup");
            Near(Player.GripScale(k,.08f),k,1e-5f,"reach");
            Near(Player.GripScale(k,.215f),.5f*(1+k),1e-5f,"return");
            Near(Player.GripScale(k,.3f),1,1e-5f,"end");
        }
        using(var reader=new BinaryReader(Assembly.LoadFrom(Path.Combine(paths[3],"SlyPlayer.dll")).GetManifestResourceStream("Sly.moves")))
        {
            Ok(reader.ReadInt32()==0x534D5632 && reader.ReadInt32()==64,"header");
            int pages=reader.ReadInt32();
            int[] w=new int[pages],h=new int[pages];
            for(int p=0;p<pages;p++)
            {
                w[p]=reader.ReadInt32();h[p]=reader.ReadInt32();
                byte[] data=reader.ReadBytes(reader.ReadInt32());
                Ok(data[0]==137 && data[1]==80 && data[2]==78 && data[3]==71 &&
                   data[18]*256+data[19]==w[p] && data[22]*256+data[23]==h[p],"atlas "+p);
            }
            int tiles=reader.ReadInt32();
            var rects=new List<int[]>();
            int[] bladeLength=new int[tiles],feet=new int[tiles];
            for(int i=0;i<tiles;i++)
            {
                int p=reader.ReadInt32(),x=reader.ReadInt32(),y=reader.ReadInt32();
                int right=x+reader.ReadInt32(),bottom=y+reader.ReadInt32(),px=reader.ReadInt32(),py=reader.ReadInt32();
                Ok(p>=0 && p<pages && x>=0 && y>=0 && right>x && bottom>y && right<=w[p] && bottom<=h[p] &&
                    Math.Abs(px)<450 && Math.Abs(py)<450,"art rect");
                foreach(var b in rects)
                    Ok(p!=b[0] || x>=b[3] || y>=b[4] || right<=b[1] || bottom<=b[2],"overlap");
                bladeLength[i]=right-x-px-4;feet[i]=bottom-y-py-4;
                rects.Add(new[]{p,x,y,right,bottom});
            }
            var bank=Library.ReadMotions(reader,tiles);
            var usedTiles=new HashSet<int>();
            int poses=0;
            for(int x=0;x<bank.Length;x++)
            {
                var m=(Motion)x;
                bool split=m==Motion.UpCut||m==Motion.DownCut||m==Motion.AirCut||m==Motion.AirReturn||m==Motion.WallCut;
                var a=bank[x];
                int tick=0;
                foreach(var f in a.frames)
                {
                    poses++;
                    if(MotionTable.Seated(m) || m==Motion.StandUp || m==Motion.Rouse)
                    {
                        bool armed=(m==Motion.StandUp || m==Motion.Rouse) && f==a.frames[a.frames.Length-1];
                        Ok(armed?f.tool<0:f.tool>=0,"no hidden or duplicate bench blade "+m);
                        if(m==Motion.Sit || m==Motion.BenchMap || m==Motion.MapUpdate || m==Motion.Doze ||
                            m==Motion.SleepBench || m==Motion.WakeBench || m==Motion.WakeSeated)
                            Ok(feet[f.body]==46 && f.hy==5,"bench seat and nail height "+m);
                    }
                    Ok(f==a.At((tick+f.ticks*.5f)/a.rate),"sample "+m);
                    Ok((f.steel>=0)==split,"layer "+m);
                    usedTiles.Add(f.body);if(split)usedTiles.Add(f.steel);
                    if(f.tool>=0)
                    {
                        Ok(!split && Math.Abs(f.angle)<361 && Math.Abs(f.hx)<100 && Math.Abs(f.hy)<100,"tool pivot");
                        Ok(bladeLength[f.tool]>=270 && bladeLength[f.tool]<=292,"stable grip to point "+m);
                        usedTiles.Add(f.tool);
                    }
                    tick+=f.ticks;
                }
                Ok(a.timeline.Length==tick && a.At(-1f)==a.frames[0],"start "+m);
                if(split)
                {
                    Near(a.Duration,.35f,.0001f,"attack length");
                    Ok(a.At(.01f)==a.frames[0] && a.At(.021f)==a.frames[1] && a.At(.085f)==a.frames[3],"active time");
                }
                for(int i=0;i<tick*30;i++)
                {
                    int j=i<tick?i:a.loop<0?tick-1:a.loop+(i-a.loop)%(tick-a.loop);
                    Ok(a.At((i+.25f)/a.rate)==a.frames[a.timeline[j]],"wrap "+m);
                }
            }
            Ok(usedTiles.Count==tiles,"orphan tiles");
            Console.WriteLine(pages+" atlases / "+tiles+" unique tiles / "+poses+" poses. Bounds, layers, timing and loops OK.");
        }
    }
}
