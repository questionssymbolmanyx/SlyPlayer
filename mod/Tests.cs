using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using UnityEngine;
using GodhomeSage;
using Mono.Cecil;
using Knight;
using Pose=GodhomeSage.Pose;
using System.Reflection.Emit;
using HarmonyLib;

partial class Test
{
    static string[] paths;
    static void Main(string[] args)
    {
        var m=Path.Combine(args[0],"Hollow Knight Silksong_Data","Managed");
        var b=Path.Combine(args[0],"BepInEx");
        paths=new[]{m,Path.Combine(b,"core"),Path.Combine(b,"plugins","KnightInSilkSong"),AppDomain.CurrentDomain.BaseDirectory};
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            string file=new AssemblyName(e.Name).Name+".dll";
            foreach(var p in paths){string t=Path.Combine(p,file);if(File.Exists(t))return Assembly.LoadFrom(t);}
            return null;
        };
        if(args.Length>1 && args[1]=="--dive-il"){CheckDiveIL();return;}
        TraceStoreTests.Run();
        GodhomeSage.FlightOptionsTests.Run();
        GodhomeSage.FeelOptionsTests.Run();
        GodhomeSage.CycloneStagesTests.Run();
        GodhomeSage.QuickRecoveryTests.Run();
        GodhomeSage.FourthAimTests.Run();
        GodhomeSage.ThirdContactTests.Run();
        GodhomeSage.GuardTargetTests.Run();
        GodhomeSage.BalanceTests.Run();
        Inspect();
        try
        {
            Check();
            if(args.Length>1)ReplayTriples(args[1]);
        }
        catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.Message);Environment.ExitCode=1;}
    }
    static void Ok(bool c,string msg){if(!c)throw new Exception("FAIL "+msg);}
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Inspect()
    {
        var res=new DefaultAssemblyResolver();foreach(string p in paths)res.AddSearchDirectory(p);
        var rp=new ReaderParameters{AssemblyResolver=res};
        using(var a=AssemblyDefinition.ReadAssembly(Path.Combine(paths[3],"SlyPlayer.dll"),rp))
        {
            int n=0;
            foreach(var m in a.MainModule.GetMemberReferences())
            {
                if(m.DeclaringType.Scope.Name=="mscorlib" || m.DeclaringType.Scope.Name=="System" || m.DeclaringType.Scope.Name=="System.Core")continue;
                Ok(m.Resolve()!=null,m.FullName);n++;
            }
            var pl=a.MainModule.GetType("GodhomeSage.Plugin");
            Ok(pl.CustomAttributes.Any(q=>q.AttributeType.Name=="BepInPlugin"),"BepInPlugin");
            Ok(pl.CustomAttributes.Any(q=>q.AttributeType.Name=="BepInDependency" && q.ConstructorArguments[0].Value.ToString()=="io.github.shownyoung.knightinsilksong"),"KIS dependency");
            Console.WriteLine(n+" API references resolved against installed binaries; BepInEx plugin metadata OK.");
        }
        var ks=AssemblyDefinition.ReadAssembly(Path.Combine(paths[2],"KIS.dll"),rp);
        var body=ks.MainModule.GetType("KIS.KnightInSilksong").Methods.Single(x=>x.Name=="Update").Body.Instructions;
        Ok(body.Count(i=>i.Operand is MethodReference mr && mr.Name=="GetKeyDown" && mr.DeclaringType.FullName=="UnityEngine.Input")==1,"input gate");
        var sl=AssemblyDefinition.ReadAssembly(Path.Combine(paths[2],"Knight.dll"),rp).MainModule.GetType("Knight.NailSlash");
        Ok(sl.Methods.Count(m=>m.Name=="StartSlash"||m.Name=="CancelAttack")==2,"nail hooks");
        Console.WriteLine("KIS 0.6.7 key and attack hook sites verified.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void CheckDiveIL()
    {
        // HealthManager implements default interface methods requiring modern
        // .NET. Read the game's actual instruction stream without running Unity.
        using var game=AssemblyDefinition.ReadAssembly(Path.Combine(paths[0],"Assembly-CSharp.dll"));
        var hm=game.MainModule.GetType("HealthManager").Methods.Single(x=>x.Name=="Hit" && x.Parameters.Count==1 &&
            x.Parameters[0].ParameterType.FullName=="HitInstance");
        var hmType=game.MainModule.GetType("HealthManager");
        var damage=hmType.Methods.Single(m=>m.Name=="TakeDamage" && m.Parameters.Count==1 && m.Parameters[0].ParameterType.FullName=="HitInstance");
        var order=damage.Body.Instructions.Select(i=>i.Operand as MethodReference).Where(m=>m!=null).Select(m=>m.Name).ToList();
        Ok(order.IndexOf("IsImmuneTo")>=0 && order.IndexOf("ApplyDamageScaling")>order.IndexOf("IsImmuneTo") &&
           order.IndexOf("SilkGain")>order.IndexOf("ApplyDamageScaling") && order.Count(x=>x=="SilkGain")==1,
           "split after defenses and before native soul");
        Ok(hmType.Methods.Single(m=>m.Name=="ApplyDamageScaling" && m.Parameters.Count==1).ReturnType.FullName=="HitInstance",
           "art scaling result type");
        var hc=game.MainModule.GetType("HeroController");
        var silk=hc.Methods.Single(m=>m.Name=="SilkGain" && m.Parameters.Count==1 && m.Parameters[0].ParameterType.Name=="HitInstance");
        bool Calls(MethodDefinition method,string name,int arity)=>method.Body.Instructions.Any(i=>
            i.Operand is MethodReference call && call.Name==name && call.Parameters.Count==arity);
        var gainMode=silk.Body.Instructions.First(i=>i.OpCode.Code==Mono.Cecil.Cil.Code.Switch);
        var pathsByMode=(Mono.Cecil.Cil.Instruction[])gainMode.Operand;
        Ok(pathsByMode[(int)HitSilkGeneration.None].OpCode.Code==Mono.Cecil.Cil.Code.Ret,"no soul event on a paid skill");
        Ok(Calls(silk,"AddSilk",2) && Calls(hc.Methods.Single(m=>m.Name=="AddSilk" && m.Parameters.Count==2),"AddSilk",3)
           && Calls(hc.Methods.Single(m=>m.Name=="AddSilk" && m.Parameters.Count==3),"AddSilk",4),"native AddSilk route");
        using var kis=AssemblyDefinition.ReadAssembly(Path.Combine(paths[2],"KIS.dll"));
        var gain=kis.MainModule.Types.Single(t=>t.Name=="Patch_HeroController_AddSilk").Methods.Single(m=>m.Name=="Postfix");
        Ok(Calls(gain,"SoulGain",0),"native KIS AddSilk hook");
        Console.WriteLine("Native HealthManager damage order, SilkGain, AddSilk overloads and KIS SoulGain route verified.");
        var opcodes=typeof(OpCodes).GetFields(BindingFlags.Static|BindingFlags.Public)
            .Select(f=>(OpCode)f.GetValue(null)).ToDictionary(o=>o.Value);
        var nativeHit=new List<CodeInstruction>();
        foreach(var op in hm.Body.Instructions)
        {
            object operand=op.Operand;
            if(operand is MemberReference member && member.DeclaringType?.Name=="HealthManager")
                operand=typeof(HealthManager).Module.ResolveMember(member.MetadataToken.ToInt32());
            nativeHit.Add(new CodeInstruction(opcodes[op.OpCode.Value],operand));
        }
        var scoped=Plugin.DiveCooldownRead(nativeHit).ToList();
        int gate=scoped.FindIndex(x=>x.operand is MethodInfo info && info.Name=="ReadDiveDelay");
        Ok(gate>=5 && scoped.Count==nativeHit.Count+5 && scoped[gate-5].operand is FieldInfo ev && ev.Name=="evasionByHitRemaining" &&
            scoped[gate-3].opcode==OpCodes.Ldarga_S && scoped[gate-1].opcode==OpCodes.Ldflda &&
            scoped[gate-1].operand is FieldInfo last && last.Name=="lastHitInstance","only target hit cooldown read patched");
        Ok(scoped.Count(i=>i.opcode==OpCodes.Stfld)==nativeHit.Count(i=>i.opcode==OpCodes.Stfld) &&
            scoped.Any(i=>i.operand is MethodInfo m && m.Name=="IsBlockingByDirection") &&
            scoped.Any(i=>i.operand is MethodInfo m && m.Name=="TakeDamage"),"preserve shield check and native debit");
        var probe=new DynamicMethod("CheckDiveStack",typeof(float),new[]{typeof(HealthManager),typeof(HitInstance)},typeof(Plugin),true);
        var il=probe.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        for(int k=gate-5;k<=gate;k++)
        {
            var op=scoped[k];
            if(op.operand is FieldInfo field)il.Emit(op.opcode,field);
            else if(op.operand is byte index)il.Emit(op.opcode,index);
            else if(op.operand is MethodInfo method)il.Emit(op.opcode,method);
            else il.Emit(op.opcode);
        }
        il.Emit(OpCodes.Ret);
        var sample=(Func<HealthManager,HitInstance,float>)probe.CreateDelegate(typeof(Func<HealthManager,HitInstance,float>));
        var dummy=(HealthManager)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(HealthManager));
        ((FieldInfo)scoped[gate-5].operand).SetValue(dummy,.13f);
        Ok(sample(dummy,default)==.13f,"unrelated hit does not change evasion");
        Console.WriteLine("HealthManager.Hit: installed IL verified for read-only plunge cooldown check and original blocking path.");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Check()
    {
        var f=typeof(Plugin).GetMethod("AddSelection",BindingFlags.NonPublic|BindingFlags.Static);
        var i=new CodeInstruction(OpCodes.Call,typeof(Input).GetMethod("GetKeyDown",new[]{typeof(KeyCode)}));
        var code=((IEnumerable<CodeInstruction>)f.Invoke(null,new object[]{new[]{i}})).Single();
        Ok(((MethodInfo)code.operand).Name=="Key","transpiler");
        var real=PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(KIS.KnightInSilksong),"Update"));
        var actual=((IEnumerable<CodeInstruction>)f.Invoke(null,new object[]{real})).ToList();
        Ok(actual.Count(ii=>ii.operand is MethodInfo fn && fn.Name=="Key")==1,"KIS input");
        Ok(actual.Count(ii=>ii.operand is MethodInfo fn && fn.Name=="ToggleKnight")==1,"KIS original swap preserved");
        Console.WriteLine("Actual KIS.Update instructions validated by installed Harmony.");
        var ct=typeof(Plugin).GetMethod("ChargeReads",BindingFlags.NonPublic|BindingFlags.Static);
        foreach(var name in new[]{"Update","CanNailArt"})
        {
            var src=PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(Knight.HeroController),name));
            var method=name=="Update"?ct:typeof(Plugin).GetMethod("ReleaseReads",BindingFlags.NonPublic|BindingFlags.Static);
            var patched=((IEnumerable<CodeInstruction>)method.Invoke(null,new object[]{src})).ToList();
            Ok(patched.Count(ii=>ii.operand is MethodInfo fn && fn.Name==(name=="Update"?"ChargeTime":"ReleaseTime"))==
               (name=="Update"?4:1),"charge threshold reads "+name);
            Ok(patched.Count(ii=>ii.operand is MethodInfo fn && fn.Name=="ChargeCue")==
               (name=="Update"?1:0),"charge cue count "+name);
        }
        TestInk();TestMotor();TestHandling();TestForecast();
        var x=new Knight.HeroControllerStates{onGround=true};
        Ok(Player.Select(x,"Idle",false,false,0)==1,"idle");
        Ok(Player.Select(x,"Run",false,true,0)==16,"run");
        Ok(Player.Select(x,"Idle",true,false,0)==29,"charged");
        Ok(Player.Select(x,"NA Dash Slash",false,false,0)==36,"dash slash");
        Ok(Player.Select(x,"NA Big Slash",false,false,0)==30,"great slash");
        Ok(Player.Select(x,"NA Cyclone",false,false,0)==2,"cyclone");
        x.onGround=false;x.wallSliding=true;
        Ok(Player.Select(x,"Wall Slide",false,false,0)==33,"wall slide");
        x.wallSliding=false;x.falling=true;
        Ok(Player.Select(x,"Airborne",false,false,-7)==37,"fall");
        x.dashing=true;Ok(Player.Select(x,"Dash",false,false,0)==35,"dash");
        x.dashing=false;x.recoiling=true;Ok(Player.Select(x,"Recoil",false,false,0)==8,"recoil");
        Console.WriteLine("Key extension, combo windows, dash, all three nail arts and action priority checks passed.");
        foreach(var z in new[]{new[]{-.01f,-.41f,1.601078f,1.645244f},new[]{.08f,-.436f,1.25697f,1.422434f}})
        foreach(var k in new[]{1f,1.15f,1.25f,1.4f})
        {
            var pos=new Vector3(z[0],z[1],0);var sc=new Vector3(z[2]*k,z[3]*k,0);
            float scaled=HitShape.BakedScale(k);
            Ok(Math.Abs(scaled-(k==1?1f:k==1.15f?1.06f:k==1.25f?1.10f:1.16f))<1e-5,"baked charm increment");
            Ok(HitShape.ContainsEdge(Tuning.S1,3.8f,2.47f) && !HitShape.ContainsEdge(Tuning.S1,1.7f,4.1f),"opening tip and cap");
            Ok(!HitShape.ContainsEdge(Tuning.S3,0f,4.69f) && HitShape.ContainsEdge(Tuning.S4,1.6f,1.7f),"cross and return");
            foreach(int face in new[]{-1,1})
            {
                bool Inside(float xx,float yy)=>HitShape.InFourthBlade(new Vector2(-face*xx*scaled,yy*scaled),face,scaled);
                Ok(Inside(.7f,3.46f) && !Inside(.7f,2.62f) && !Inside(-4.50f,0f),"S2 tip, concavity and cutoff");
            }
            foreach(Blade b in Enum.GetValues(typeof(Blade)))
            {
                if(b==Blade.Off)continue;
                var raw=HitShape.Vertices(b);
                var offset=new Vector2(.1f,-.12f);
                float ground=HitShape.SweepScale(k);
                Ok(Math.Abs(ground-1.13f*(1f+(k-1f)/8f))<1e-5,"ground edge");
                float factor=HitShape.ScaleFor(b,ground,scaled);
                if(b==Blade.Two)Ok(factor==ground,"landing uses predicted sweep");
                if(b==Blade.Spin)Ok(factor==scaled,"spin uses tracked radius");
                if(b==Blade.Dive || b==Blade.Launch)Ok(factor==1,"plunge remains fixed");
                var points=HitShape.Project(raw,pos,sc,offset,-.421875f,factor);
                for(int n=0;n<points.Length;n++)
                {
                    var p=points[n];
                    double xx=(p.x+offset.x)*sc.x+pos.x,yy=(p.y+offset.y)*sc.y+pos.y+.421875f;
                    Ok(Math.Abs(xx-raw[n].x*factor)<.00002 && Math.Abs(yy-raw[n].y*factor)<.00002,"shape");
                    if(b==Blade.Spin)Ok(Math.Abs(Math.Sqrt(xx*xx+yy*yy)-3.62*factor)<.00002,"spin radius");
                }
            }
        }
        Console.WriteLine("All 8 attack shapes verified for both swings with all four reach modifiers.");
        var sprites=new HashSet<int>();
        using(var r=new BinaryReader(Assembly.LoadFrom(Path.Combine(paths[3],"SlyPlayer.dll")).GetManifestResourceStream("Sly.pack")))
        {
            Ok(r.ReadInt32()==0x534C5931,"header");int n=r.ReadInt32();
            for(int e=0;e<n;e++){sprites.Add(r.ReadInt32());r.ReadInt32();r.ReadInt32();var v=r.ReadBytes(r.ReadInt32());Ok(v.Length>100 && v[0]==137 && v[1]==80,"png");}
            int tracks=r.ReadInt32();
            var bank=new Dictionary<int,Library.Track>();
            for (int e=0;e<tracks;e++)
            {
                int id=r.ReadInt32();var a=new Library.Track{rate=r.ReadSingle(),loop=r.ReadInt32(),ids=new int[r.ReadInt32()]};bank[id]=a;
                for(int j=0;j<a.ids.Length;j++)a.ids[j]=r.ReadInt32();
                for(int j=0;j<301;j++){int cel=a.Sample(j/50f);Ok(sprites.Contains(cel)||(cel==-1 && id==30),"animation frame "+id);}
            }
            CheckTransitions(bank,sprites);
            void CheckPlungeFrame(float elapsed,int expected,float rotation)
            {
                int id=SlyView.PlungeFrame(elapsed,out float angle);
                Ok(id==expected && angle==rotation && sprites.Contains(id),"S+I plunge frame "+elapsed);
            }
            CheckPlungeFrame(0f,bank[5].ids[0],0f);
            CheckPlungeFrame(.039f,16,0f);
            CheckPlungeFrame(.04f,bank[5].ids[2],180f);
            CheckPlungeFrame(.079f,24,180f);
            CheckPlungeFrame(.08f,bank[6].ids[0],0f);
            CheckPlungeFrame(2*.019999992f,24,180f);
            CheckPlungeFrame(4*.019999992f,23,0f);
            CheckPlungeFrame(2f,23,0f);
            var m=new SageMotor(1){Responsive=true};
            var sense=new Sensors{dx=3,enemy=true};
            m.Start(Skill.Rage,1,sense);
            int[] antic={16,20,24,28,21,26};
            for(int tick=0;tick<6;tick++)
            {
                var pose=m.Step(sense,.02f);
                Ok(pose.clip==5 && bank[pose.clip].Sample(pose.elapsed)==antic[tick],"original anticipation "+tick);
            }
            for(int tick=0;tick<25;tick++)
            {
                var pose=m.Step(sense,.02f);
                Ok(pose.clip==25 && pose.blade==Blade.Spin && bank[25].loop==1,"original spin "+tick);
            }
            Ok(m.Step(sense,.02f).clip==5,"original recovery");
            int voices=r.ReadInt32();Ok(voices==38,"voices");
            for(int a=0;a<voices;a++){int ch=r.ReadInt32(),hz=r.ReadInt32();var bytes=r.ReadBytes(r.ReadInt32());Ok(bytes.Length>1000 && bytes.Length%(ch*2)==0 && hz>=22050,"pcm");}
            Ok(r.BaseStream.Position==r.BaseStream.Length,"trailing content");
            foreach(Strike strike in Enum.GetValues(typeof(Strike)))
                for(int j=0;j<40;j++){int id=Player.AttackFrame(strike,j*.01f);Ok(sprites.Contains(id),"attack cel "+id);}
            Console.WriteLine(n+" images / "+tracks+" tracks / "+voices+" sounds: resource coverage and sampling verified.");
        }
    }
    static void Near(float a,float b,float tolerance,string label)
        =>Ok(Math.Abs(a-b)<=tolerance,label+" "+a+" != "+b);
    sealed class Trial
    {
        public SageMotor m=new SageMotor(249);
        public Sensors f=new Sensors{grounded=true};
        public float elapsed,top=0,left=-100,right=100,ceil=100,tx,ty;
        public Dictionary<Stage,float> times=new Dictionary<Stage,float>();
        public Dictionary<Stage,Pose> poses=new Dictionary<Stage,Pose>();
        public List<Stage> entered=new List<Stage>();
        public HashSet<Blade> seen=new HashSet<Blade>();
        public void Tick(float dt=.02f)
        {
            if(f.enemy){f.dx=tx-f.x;f.dy=ty-f.y;}
            f.left=f.x<=left+.001f;f.right=f.x>=right-.001f;
            f.roof=f.y>=ceil-.001f;f.grounded=f.y<=.001f;
            var sensor=f;
            if(!m.UsesTarget){sensor.enemy=false;sensor.dx=0;sensor.dy=0;}
            var p=m.Step(sensor,dt);
            if(!m.Live)return;
            if(p.starts){entered.Add(m.stage);poses[m.stage]=p;}
            seen.Add(p.blade);
            if(!times.ContainsKey(m.stage))times.Add(m.stage,0);
            times[m.stage]+=dt;
            Ok(p.facing==1 || p.facing==-1,"facing");
            Ok(!float.IsNaN(p.vx) && !float.IsNaN(p.vy),"velocity");
            Ok(p.blade!=Blade.Spin || (p.useY && p.gravity==0 && m.InSpin && p.clip==25),"circle");
            f.vx=f.Blocked(p.vx)?0:p.vx;
            f.vy=p.useY?p.vy:f.vy;
            f.vy-=60f*(p.gravity<0?.79f:p.gravity)*dt;
            f.x+=dt*f.vx;f.y+=dt*f.vy;
            if(f.x>right){f.x=right;f.vx=0;}
            if(f.x<left){f.x=left;f.vx=0;}
            if(f.y>ceil){f.y=ceil;f.vy=0;}
            if(f.y<0){f.y=0;f.vy=0;}
            top=Math.Max(top,f.y);elapsed+=dt;
        }
        public void Begin(Skill skill,int dir=1)
        {
            if(f.enemy){f.dx=tx;f.dy=ty;}
            m.Start(skill,dir,f);
        }
        public void Run(float dt=.02f)
        {
            for(int i=0;i<1500 && m.Live;i++)Tick(dt);
            Ok(!m.Live && m.queued==0,"finish "+m.stage);
        }
    }
    static void TestMotor()
    {
        foreach(int dir in new[]{-1,1})
        foreach(float dt in new[]{.02f,.01f,1f/60f})
        {
            var t=new Trial();t.Begin(Skill.First,dir);
            t.m.Queue();t.m.Queue();t.m.Queue();t.Run(dt);
            Ok(t.entered.SequenceEqual(new[]{Stage.Draw1,Stage.Cut1A,Stage.Cut1B,Stage.Follow1,Stage.Draw2,
                Stage.Step2,Stage.Cut2A,Stage.Cut2B,Stage.Follow2,Stage.Rise,Stage.ThirdEnd,Stage.Drop,Stage.Land}),"combo stages");
            Near(t.poses[Stage.Cut1A].vx,25*dir,.001f,"first step");
            Near(t.poses[Stage.Cut2A].vx,40*dir,.001f,"second step");
            Near(t.poses[Stage.Rise].vx,50f*dir*(float)Math.Pow(.89,dt/.02),.0001f,"third x");
            Near(t.poses[Stage.Rise].vy,60f*(float)Math.Pow(.89,dt/.02),.0001f,"third y");
            Near(t.poses[Stage.Drop].gravity,3f,0,"fall gravity");
            Near(t.times[Stage.Rise],.6f,dt+.0001f,"third duration");
            Near(t.times[Stage.Land],.25f,dt+.0001f,"landing");
            Ok(t.top>9f && t.top<10.25f && t.f.x*dir>13f && t.f.y==0,"rise, forward movement, landing");
            Ok(t.seen.Count==6,"all combo shapes");
            Near(t.poses[Stage.Rise].pitch,.8f,.001f,"third sound");
            Console.WriteLine("Three swings dt={0:0.0000} face={1} x={2:0.00} height={3:0.00} time={4:0.00}",dt,dir,t.f.x,t.top,t.elapsed);
        }
        var chasing=new Trial{tx=14};chasing.f.enemy=true;chasing.f.axisX=1;
        chasing.Begin(Skill.First);chasing.Run();
        Near(chasing.poses[Stage.Approach].vx,20,.01f,"chase speed");
        Near(chasing.times[Stage.Approach],.4f,.021f,"chase to six units");
        var ledge=new Trial{tx=11};ledge.f.axisX=1;ledge.f.edge=ledge.f.enemy=true;ledge.Begin(Skill.First);ledge.Run();
        Near(ledge.poses[Stage.Approach].vx,0,0,"stop before ledge");
        var cross=new Trial{tx=1.5f};cross.f.enemy=true;cross.Begin(Skill.First);cross.m.Queue();cross.Run();
        Ok(cross.poses[Stage.Draw2].facing==-1,"turn after passing target");
        var single=new Trial();single.Begin(Skill.First);single.Run();
        Ok(single.times.ContainsKey(Stage.Recover) && !single.times.ContainsKey(Stage.Draw2),"one tap");
        var late=new Trial();late.Begin(Skill.First);
        for(int i=0;i<35;i++)late.Tick();
        Ok(late.m.stage==Stage.Recover,"recovery buffer");
        late.m.Queue();late.Run();Ok(late.entered.Contains(Stage.Cut2B) && !late.entered.Contains(Stage.Rise),"second only");
        var low=new Trial{ceil=1.8f,right=.7f};low.Begin(Skill.Third);low.Run();
        Ok(low.top==1.8f && low.f.x==.7f && low.f.y==0,"low ceiling");
        var r=new Trial{tx=17,ty=3};r.f.enemy=true;r.Begin(Skill.Rage);r.Run();
        Ok(r.entered.SequenceEqual(new[]{Stage.Fly,Stage.Brake,Stage.Frenzy,Stage.Breathe,Stage.Away}),"rage steps");
        var fly=r.poses[Stage.Fly];var hit=r.poses[Stage.Frenzy];
        Near((float)Math.Sqrt(fly.vx*fly.vx+fly.vy*fly.vy),55,.001f,"charge");
        Near((float)Math.Sqrt(hit.vx*hit.vx+hit.vy*hit.vy),35,.001f,"hit speed");
        Near(r.times[Stage.Brake],1f/3,.02f,"slowdown");
        Near(r.times[Stage.Frenzy],.5f,.0001f,"rage duration");
        Near(hit.pitch,1.25f,.0001f,"frenzy pitch");
        Ok(hit.voice==-1 && r.poses[Stage.Brake].voice>=5 && r.poses[Stage.Brake].voice<=17,"active rage bank");
        Near(r.times[Stage.Breathe],1f/3,.02f,"wind down");
        Near(r.poses[Stage.Brake].vx,fly.vx*.65f,.001f,"braking");
        Console.WriteLine("Rage dash {0:0.00}s antic {1:0.00}s spin {2:0.00}s settle {3:0.00}s",r.times[Stage.Fly],r.times[Stage.Brake],r.times[Stage.Frenzy],r.times[Stage.Breathe]);
        var near=new Trial{tx=6.2f};near.f.enemy=true;near.Begin(Skill.Rage);near.Run();
        Ok(!near.entered.Contains(Stage.Fly),"point blank");
        var chain=new Trial{tx=14,ty=1};chain.f.held=chain.f.enemy=true;chain.Begin(Skill.Rage);chain.Run();
        Ok(chain.entered.Count(s=>s==Stage.Frenzy)==3,"repeat rage");
        var free=new Trial();free.Begin(Skill.Rage);free.Run();
        Ok(free.times[Stage.Fly]<=.16f,"no target tap");
        var bounce=new Trial{left=-5,right=5,ceil=4};bounce.f.held=true;bounce.Begin(Skill.Rage);bounce.Run();
        Ok(bounce.entered.Count(s=>s==Stage.Bounce)==3 && bounce.seen.Contains(Blade.Spin),"bounded bounce");
        var manual=new Trial();manual.f.held=true;manual.Begin(Skill.Rage);manual.Tick();manual.m.Queue();manual.Tick();
        Ok(manual.m.stage==Stage.Brake,"manual early spin");
        foreach(Skill skill in new[]{Skill.Dodge,Skill.Whirl,Skill.Plunge})
        {
            var t=new Trial();t.Begin(skill);t.Run();
            Console.WriteLine(skill+" "+t.elapsed.ToString("0.00")+"s "+String.Join(", ",t.entered));
            Ok(t.elapsed<5.5f,"special completed");
            if(skill==Skill.Plunge)Ok(t.top>=10.71f && t.seen.Contains(Blade.Two),"stomp");
            if(skill==Skill.Dodge)Near(t.f.x,-6f,.05f,"backstep");
            if(skill==Skill.Whirl)Ok(!t.seen.Contains(Blade.Launch) && t.seen.Contains(Blade.Whirl) && t.entered.Contains(Stage.Land),"spinning art");
        }
        foreach(bool responsive in new[]{false,true})
        foreach(bool branch in new[]{false,true})
        foreach(float dt in new[]{1f/30f,1f/50f,1f/60f,1f/100f})
        {
            var ground=new Trial{tx=2};ground.m.Responsive=responsive;ground.f.enemy=true;
            ground.Begin(branch?Skill.Second:Skill.Plunge);
            if(branch)Ok(ground.m.QueueSecondPlunge(),"second into ground dive");
            ground.Run(dt);
            Ok(ground.poses[Stage.Leap].blade==Blade.Launch && ground.poses[Stage.Apex].blade==Blade.Off &&
                ground.poses[Stage.Stab].blade==Blade.Dive && ground.poses[Stage.Impact].blade==Blade.Two &&
                ground.entered.Count(x=>x==Stage.Impact)==1 && !ground.entered.Contains(Stage.Rise),"launch > fall > single impact");
            var air=new Trial();air.m.Responsive=responsive;air.f.y=7;air.f.grounded=false;
            air.m.StartDrop(1,air.f,branch);air.Run(dt);
            Ok(!air.seen.Contains(Blade.Launch) && air.seen.Contains(Blade.Dive) &&
                air.seen.Contains(Blade.Two),"air/fourth no launch");
        }
        Console.WriteLine("Dive routes: ground, second, air and fourth at four tick rates with both control modes passed.");
        var plunge=new Trial{tx=3};plunge.f.enemy=true;plunge.Begin(Skill.Plunge);plunge.Run();
        Ok(plunge.entered.Contains(Stage.Impact) && !plunge.entered.Contains(Stage.Draw2) &&
           !plunge.entered.Contains(Stage.Rise),"one landing even with close enemy");
        var random=new System.Random(12);
        int skillCount=Enum.GetValues(typeof(Skill)).Length-1;
        for(int i=0;i<2400;i++)
        {
            var t=new Trial{m=new SageMotor(i+1),right=random.Next(1,20),left=-random.Next(1,25),ceil=random.Next(1,22),tx=random.Next(-18,18),ty=random.Next(-4,12)};
            t.m.Responsive=i>=1200;
            t.f.held=i%3==0;t.f.enemy=i%4!=0;t.f.axisX=random.Next(-1,2);t.f.axisY=random.Next(-1,2);
            t.Begin((Skill)(1+i%skillCount),i%2==0?1:-1);
            if(i%2==0)t.m.Queue();
            if(i%5==0)t.m.Queue();
            int stop=random.Next(1,150);
            for(int j=0;j<700 && t.m.Live;j++)
            {
                t.Tick();
                if(t.m.Guided && j==650)t.f.held=false;
                if(i%3==1 && j==stop)t.m.Stop();
            }
            Ok(!t.m.Live && t.m.queued==0,"safety completion "+i);
        }
        Console.WriteLine("Combo, ledges, low ceilings, three chained spins, rebound, cancel and 2400 simulated courses passed.");
    }
}
