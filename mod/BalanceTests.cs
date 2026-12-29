using System;

namespace GodhomeSage
{
    internal static class BalanceTests
    {
        static void Check(bool condition,string name)
        {
            if(!condition)throw new Exception("Damage / plunge: "+name);
        }
        static HitInstance Nail(int damage,float multiplier=1f)=>new HitInstance{
            AttackType=AttackTypes.Nail,IsHeroDamage=true,IsFirstHit=true,
            DamageDealt=damage,Multiplier=multiplier,SpecialType=(SpecialTypes)KIS.KnightInSilksong.KnightDamage};
        // Simulate native damage that may already contain both Strength and Fury.
        // Test the actual private flag set by the installed Knight assembly.
        static int Applied(int amount,bool fury,int input=21,float factor=1f,bool counter=false)
        {
            var hit=Nail(input,factor);
            hit.SilkGeneration=HitSilkGeneration.Full;
            hit.CriticalHit=true;hit.PoisonDamageTicks=3;hit.ZapDamageTicks=2;
            hit.MagnitudeMultiplier=1.2f;
            Balance.Apply(ref hit,amount,fury);
            Check(hit.DamageDealt==amount && hit.Multiplier==(fury?1.75f:1f),"one damage modifier");
            Check(!hit.CriticalHit && hit.PoisonDamageTicks==0 && hit.ZapDamageTicks==0,"bonus damage");
            Check(hit.MagnitudeMultiplier==1.2f && !hit.IgnoreBlock && !hit.IgnoreInvulnerable,"defenses and recoil");
            if(counter)
            {
                Check(Balance.ApplyRiposte(ref hit),"counter applied");
                Check(hit.DamageDealt==92 && hit.Multiplier==(fury?1.75f:1f),"independent counter base");
            }
            Check(hit.SilkGeneration==(counter?HitSilkGeneration.None:HitSilkGeneration.Full),"only the automatic counter blocks soul");
            return (int)Math.Round(hit.DamageDealt*hit.Multiplier);
        }

        static void CheckFury()
        {
            var slash=(Knight.NailSlash)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Knight.NailSlash));
            int mixed=0;
            foreach(bool on in new[]{false,true,false})
            {
                slash.SetFury(on);
                bool fury=Balance.NativeFury(slash);
                Check(fury==on,"native Fury toggle");
                mixed+=Applied(Balance.Base,fury);
                foreach(int input in new[]{5,9,13,17,21,26,32,52,91})
                foreach(float factor in new[]{1f,1.5f,1.75f,2f,2.5f,2.625f})
                {
                    int basic=Applied(Balance.Base,fury,input,factor);
                    int plunge=Applied(Balance.Plunge,fury,input,factor);
                    int cyclone=Applied(Balance.Cyclone,fury,input,factor);
                    Check(basic==(on?49:28) && plunge==(on?74:42),"nail and descent");
                    Check(Applied(Balance.Shadow,fury,input,factor)==(on?74:42),"sharp shadow");
                    Check(Applied(Balance.Charged,fury,input,factor)==(on?112:64),"charged and dash");
                    Check(Applied(Balance.Charged,fury,input,factor,true)==(on?161:92),"counter");
                    Check(5*basic+plunge==(on?319:182),"four cuts");
                    Check(cyclone==(on?37:21) && cyclone*4==(on?148:84) &&
                        cyclone*8==(on?296:168) && cyclone*13==(on?481:273),"cyclone totals");
                }
            }
            Check(mixed==105,"Fury entered and cleared between contacts");
            Console.WriteLine("Fixed 28: native SetFury off/on/off, 9 input damage values x 6 multipliers, plunge and sharp shadow 42/74, charged 64/112, counter 92/161, cyclone 21/37 passed.");
        }
        static void CheckArtPairs()
        {
            // Include odd scaled results from ordinary enemies in 2.69.1.
            foreach(int scaled in new[]{2,3,51,64,74,99,113,200})
            foreach(bool fury in new[]{false,true})
            foreach(var gain in new[]{HitSilkGeneration.Full,HitSilkGeneration.FirstHit,HitSilkGeneration.None})
            {
                var raw=Nail(scaled,fury?Balance.Fury:1f);
                raw.SilkGeneration=gain;raw.MagnitudeMultiplier=1.8f;raw.StunDamage=1f;
                var first=raw;
                int total=(int)Math.Round(raw.DamageDealt*raw.Multiplier);
                Check(ArtPair.Split(ref first,false,out int rest),"scaled art split");
                Check(first.DamageDealt==total/2 && first.Multiplier==1f && rest==total-total/2,"round once");
                if(scaled==64)Check(first.DamageDealt==(fury?56:32) && first.DamageDealt==rest,"standard art halves");
                var state=new ArtPair();
                state.Record(500,500-first.DamageDealt,rest,1.0);
                int left=500-first.DamageDealt;
                Check(state.Waiting && state.Spent && !state.Take(1.039,true),"cannot spend early or reopen");
                Check(!state.OwnDelay(left,state.First,1.04,.16f),"no bypass before second");
                state.Record(500,1,999,1.03);
                Check(state.Take(1.04,true) && !state.Take(1.06,true),"only one repeat on live contact");
                Check(state.OwnDelay(left,first.DamageDealt,1.04,.16f),"first strike cooldown");
                Check(!state.OwnDelay(left-1,state.First,1.04,.16f) &&
                      !state.OwnDelay(left,state.First+1,1.04,.16f) &&
                      !state.OwnDelay(left,state.First,1.04,.3f) &&
                      !state.OwnDelay(left,state.First,1.21,.16f),"no foreign or stale cooldown");
                var next=raw;
                state.Finish(ref next);
                Check(first.DamageDealt+next.DamageDealt==total && next.Multiplier==1f,"full target budget");
                Check(first.MagnitudeMultiplier==0 && next.MagnitudeMultiplier==1.8f &&
                      first.StunDamage==1f && next.StunDamage==0,"one recoil and stun");
                foreach(var h in new[]{first,next})
                    Check(h.IsHeroDamage && h.IsFirstHit && h.SilkGeneration==gain &&
                          !h.IgnoreBlock && !h.IgnoreInvulnerable,"independent original soul and defense checks");
            }
            var pair=new ArtPair();
            pair.Record(100,100,32,0);
            Check(!pair.Waiting && !pair.Spent,"blocked does not arm repeat");
            pair.Record(100,68,32,.02);
            var leftRange=pair;
            Check(!leftRange.Take(.06,false) && !leftRange.Take(.08,true),"no delayed hit outside");
            Check(!pair.Take(.18,true),"no stale hit after stall");
            var fatal=new ArtPair();
            fatal.Record(15,0,32,.02);
            Check(!fatal.Waiting && fatal.Spent,"dead targets receive no second hit");
            var single=Nail(64);
            Check(!ArtPair.Split(ref single,true,out _) && single.DamageDealt==64,"force-one targets");
            single=Nail(1);
            Check(!ArtPair.Split(ref single,false,out _),"indivisible hit");
            single=Nail(64);single.IsFirstHit=false;
            Check(!ArtPair.Split(ref single,false,out _),"charm debit does not split");
            Console.WriteLine("Great/Dash: 48 scaled budgets and soul modes, 32+32, 56+56, 25+26, 40 ms, no repeat after death/exit/block passed.");
        }
        static void CheckGain(SageMotor m,Blade b,bool paid)
        {
            foreach(var gain in new[]{HitSilkGeneration.Full,HitSilkGeneration.FirstHit,HitSilkGeneration.None})
            {
                var hit=Nail(28);hit.SilkGeneration=gain;
                Balance.SkillSoul(ref hit,m,b);
                Check(hit.SilkGeneration==(paid?HitSilkGeneration.None:gain),"soul routing "+m.skill+" "+b);
            }
        }
        static void CheckFreeFourth()
        {
            // No soul provider. Paid paths must fail while both halves of
            // the third-to-fourth transfer must run without consulting it.
            var player=(Player)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Player));
            var hero=(Knight.HeroController)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Knight.HeroController));
            var m=new SageMotor(2);
            const System.Reflection.BindingFlags fields=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            typeof(Player).GetField("motor",fields).SetValue(player,m);
            typeof(Player).GetField("hero",fields).SetValue(player,hero);
            foreach(bool responsive in new[]{true,false})
            foreach(float vy in new[]{-1f,1f})
            {
                m.Responsive=responsive;
                var f=new Sensors{grounded=false,vy=vy};
                m.Start(Skill.Third,1,f);
                for(int i=0;i<100 && m.stage==Stage.Draw3;i++)m.Step(f,.02f);
                Check(m.stage==Stage.Rise && m.CanFreezeDrop(-1,false),"frozen third input");
                Check(player.CanRequestI(-1,false) && !player.CanRequestI(1,false) &&
                      !player.CanRequestI(-1,true),"free third only in air with S+I");
                for(int i=0;i<100 && m.HoldForSpin;i++)m.Step(f,.02f);
                Check(m.stage==(vy<0?Stage.Drop:Stage.ThirdEnd) && !player.CanRequestI(-1,false),
                      "no late free request");
                Check(player.PayChainDrop(out bool fourth) && fourth,"free fourth after final pulse");
                m.StartDrop(1,f,fourth);
                Check(m.Fourth && m.skill==Skill.Plunge,"fourth route");
                m.Stop();
                Check(!player.CanRequestI(-1,false) && !player.CanRequestI(-1,true),"standalone costs soul");
                m.Start(Skill.Second,1,f);
                Check(!player.CanRequestI(-1,false) && !player.CanRequestI(-1,true),"second costs soul");
                m.StartSaw(1,f);
                Check(!player.CanRequestI(-1,false) && !player.PayChainDrop(out fourth) && !fourth,"manual saw costs soul");
                m.Start(Skill.Rage,1,f);
                m.stage=Stage.Frenzy;
                Check(!player.CanRequestI(-1,false) && !player.PayChainDrop(out fourth) && !fourth,"rage costs soul");
            }
            Console.WriteLine("Free fourth: normal / hitstop, both Rise exits, no late requests, other dives still require soul.");
        }
        static void CheckISkills()
        {
            CheckFreeFourth();
            foreach(bool twister in new[]{false,true})
            {
                int cost=twister?24:33;
                Check(Player.SpellPrice(0,twister)==cost && Player.SpellPrice(27,twister)==27,"live spell price");
                Check(Player.CanSpend(cost,cost) && !Player.CanSpend(cost-1,cost),"main orb threshold");
                // The live TakeMP method also drives the HUD. Exercise its
                // exact player-data debit without touching a running save.
                var pd=(Knight.PlayerData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Knight.PlayerData));
                pd.MPReserve=99;pd.MPCharge=99;
                int count=0;
                while(Player.CanSpend(pd.MPCharge,cost)){pd.TakeMP(cost);if(++count>4)throw new Exception("soul debit");}
                Check(count==(twister?4:3) && pd.MPCharge==(twister?3:0) && pd.MPReserve==99,"KIS MP debit and repeat cap");
            }
            foreach(bool ground in new[]{false,true})
            {
                int first=ground?0:10;
                for(int i=0;i<10;i++)Check(Library.GuardPivotX(first+i)==(i==7?174:222),"shoulder uses the dedicated atlas pivot");
                for(int i=0;i<5;i++)Check(SlyView.GuardIndex(GuardPose.Ready,(i+.1f)/15,ground)==first+i,"guard stance");
                for(int i=0;i<3;i++)Check(SlyView.GuardIndex(GuardPose.Contact,(i+.1f)/20,ground)==first+5+i,"guard contact");
                Check(SlyView.GuardIndex(GuardPose.Ready,.373f,ground)==first+4,"extended guard");
                Check(SlyView.GuardIndex(GuardPose.Recover,.07f,ground)==first+8 &&
                      SlyView.GuardIndex(GuardPose.Recover,.15f,ground)==first+9,"guard release");
            }
            foreach(bool afford in new[]{true,false})
            foreach(bool cancel in new[]{true,false})
            {
                var m=new SageMotor(2){Responsive=true};
                int charges=0;
                m.PaySecondDrop=()=>{charges++;return afford;};
                var f=new Sensors{grounded=true};
                m.Start(Skill.Second,1,f);
                Check(m.QueueSecondPlunge() && charges==0,"no up-front queue cost");
                if(cancel)m.Stop();
                bool launched=false;
                for(int i=0;i<110 && m.Live;i++)
                {
                    var pose=m.Step(f,.02f);
                    if(pose.blade==Blade.Launch)
                    {
                        CheckGain(m,pose.blade,true);
                        launched=true;
                    }
                }
                Check(charges==(cancel?0:1) && launched==(afford && !cancel),"exactly one paid transfer");
            }
            Console.WriteLine("I arts: live spell price, reserve exclusion, interrupted and paid transfers, guard frame schedule passed.");
        }
        static void CheckSawDamage()
        {
            foreach(bool responsive in new[]{false,true})
            foreach(bool manual in new[]{false,true})
            foreach(float dt in new[]{.02f,1f/60f,.01f})
            {
                var f=new Sensors{enemy=true,dx=3,held=true};
                var m=new SageMotor(3){Responsive=responsive};
                if(manual)m.StartSaw(1,f);else m.Start(Skill.Rage,1,f);
                int beats=0,total=0,boosted=0;
                for(int i=0;i<200 && m.Live;i++)
                {
                    var p=m.Step(f,dt);
                    if(m.stage==Stage.Breathe)break;
                    if(p.beat==0 || p.beat==beats)continue;
                    Check(p.beat==++beats && p.blade==Blade.Spin,"saw pulse order");
                    int damage=Balance.BladeDamage(m,p.blade);
                    CheckGain(m,p.blade,manual);
                    total+=Applied(damage,false,32,1.5f);
                    boosted+=Applied(damage,true,32,1.75f);
                }
                Check(beats==3 && total==84 && boosted==147,"full saw");
            }
            Console.WriteLine("Flight and manual saw: 28 x 3 / 49 x 3, both control modes, 50/60/100 Hz passed.");
        }
        static void CheckMotion(Skill skill)
        {
            var f=new Sensors{grounded=true,enemy=true,dx=2,freeSpeed=8};
            var m=new SageMotor(3){Responsive=true};
            m.Start(skill,1,f);
            int frames=0,beats=0;
            for(int i=0;i<160 && m.Live;i++)
            {
                var p=m.Step(f,.02f);
                if(p.blade==Blade.Off)continue;
                frames++;
                if(p.beat>beats)beats++;
                int damage=Balance.BladeDamage(m,p.blade);
                CheckGain(m,p.blade,false);
                Check(Applied(damage,false)==28 && Applied(damage,true)==49,"fixed "+skill);
            }
            Check(frames>0 && (skill!=Skill.Third || beats==3),"active beats "+skill);
        }
        static void DiveContacts()
        {
            var d=new DiveLedger();
            Check(!DiveLedger.CanWait(0) && DiveLedger.CanWait(.2f) && !DiveLedger.CanWait(.5f),"evasion bounds");
            d.Confirm(Blade.Dive,120,120,0);
            Check(d.Allows(Blade.Dive) && d.Allows(Blade.Two) && !d.Watching,"blocked fall spends nothing");
            d.Confirm(Blade.Dive,120,106,.02);
            Check(!d.Allows(Blade.Dive) && !d.Sustain(.04,true),"immediate callbacks share HP pool");
            Check(!d.Sustain(.06,false) && !d.Sustain(.12,true),"lost contact disarms repeat");
            Check(d.OwnDelay(Blade.Two,false,106,.06,.16f),"landing during own cooldown");
            Check(!d.OwnDelay(Blade.Dive,false,106,.06,.16f) &&
                  !d.OwnDelay(Blade.Two,false,101,.06,.16f) &&
                  !d.OwnDelay(Blade.Two,false,106,.35,.16f) &&
                  !d.OwnDelay(Blade.Two,false,106,.06,.5f),"no extra or stale cooldown passes");
            var blocked=d;
            blocked.Blocked();
            Check(!blocked.OwnDelay(Blade.Two,false,106,.08,.15f),"shield contact owns its cooldown");
            d.Confirm(Blade.Two,106,64,.1);
            Check(d.Landed && !d.Allows(Blade.Two) && !d.Allows(Blade.Dive,true),"land paid once after short fall");
            var other=new DiveLedger();
            Check(other.Allows(Blade.Launch) && other.Allows(Blade.Dive) && other.Allows(Blade.Two),"fresh HP pool");
            other.Confirm(Blade.Dive,5,0,0);
            Check(!other.Watching && !other.OwnDelay(Blade.Two,false,0,.01,.19f),"no follow on death");
            foreach(double dt in new[]{.01,1.0/60,.02,1.0/30})
            foreach(bool ground in new[]{true,false})
            foreach(int falls in new[]{0,1,2})
            {
                var w=new DiveLedger();
                int hp=200;
                if(ground)
                {
                    w.Confirm(Blade.Launch,hp,hp-14,0);hp-=14;
                    Check(!w.Allows(Blade.Launch) && w.Allows(Blade.Dive) && w.OwnDelay(Blade.Dive,false,hp,.10,.10f),
                        "launch spent, early dive independent");
                }
                if(falls>0)
                {
                    w.Confirm(Blade.Dive,hp,hp-14,.10);hp-=14;
                    bool twice=false;
                    for(int i=1;i<=15;i++)
                    {
                        double now=.10+i*dt;
                        if(!w.Sustain(now,falls==2))continue;
                        Check(!twice && i*dt+.000001>=.060 && i*dt<.06+dt,"repeat at 60 ms");
                        Check(w.Allows(Blade.Dive,true) && w.OwnDelay(Blade.Dive,true,hp,now,.14f),"authorized second");
                        w.Confirm(Blade.Dive,hp,hp-14,now);hp-=14;twice=true;
                    }
                    Check(w.Falls==falls && twice==(falls==2),"continuous contact and cap");
                    if(twice)Check(!w.Allows(Blade.Dive,true),"only two fall contacts");
                }
                Check(w.Allows(Blade.Two),"impact is independent");
                w.Confirm(Blade.Two,hp,hp-42,.21);hp-=42;
                Check(!w.Allows(Blade.Two) && 200-hp==(ground?56:42)+14*falls,"42/56/70/84 totals");
            }
            Console.WriteLine("Dive contact: launch, short/held/broken contact, independent landing, pool/death/cooldown checks and 24 totals passed.");
        }
        internal static void Run()
        {
            var hit=Nail(52);
            Check(Balance.OriginalNail(hit),"own first hit");
            var debit=Nail(57);
            debit.IsFirstHit=false;
            Check(!Balance.ApplyRiposte(ref debit) && debit.DamageDealt==57,"no repeat on split counter damage");
            var beam=Nail(17);
            beam.AttackType=AttackTypes.NailBeam;
            Check(!Balance.ApplyRiposte(ref beam) && beam.DamageDealt==17,"no counter on independent beam");
            hit.IsFirstHit=false;Check(!Balance.OriginalNail(hit),"charm split");
            hit.IsFirstHit=true;hit.AttackType=AttackTypes.NailBeam;Check(!Balance.OriginalNail(hit),"beam");
            hit.AttackType=AttackTypes.Nail;hit.IsHeroDamage=false;Check(!Balance.OriginalNail(hit),"enemy");
            hit.IsHeroDamage=true;hit.SpecialType=0;Check(!Balance.OriginalNail(hit),"unowned");
            hit=Nail(21);hit.AttackType=AttackTypes.SharpShadow;
            Check(Balance.OriginalStrike(hit) && !Balance.OriginalNail(hit),"shadow is separate from blade contact");
            hit.DamageDealt=0;Check(!Balance.OriginalStrike(hit),"zero damage");
            CheckMotion(Skill.First);CheckMotion(Skill.Second);CheckMotion(Skill.Third);
            CheckISkills();CheckFury();CheckArtPairs();CheckSawDamage();
            Check(!Enum.IsDefined(typeof(Skill),"Great") && !Enum.IsDefined(typeof(Skill),"Rush"),"removed shortcut skills");
            Check(HarmonyLib.AccessTools.Field(typeof(Plugin),"SkillKey")==null,"no shortcut binding");
            DiveContacts();
            foreach(bool fourth in new[]{true,false})
            foreach(float dt in new[]{.01f,1f/60f,.02f,.03333f})
            {
                var m=new SageMotor(2){Responsive=true};
                var f=new Sensors{y=7,vy=-40};
                m.StartDrop(-1,f,fourth);
                int diveFrames=0,impacts=0;
                for(int tick=0;tick<100 && m.Live;tick++)
                {
                    f.grounded=tick>=5;
                    f.fourthEvasion=fourth && tick<8?.08f:0;
                    var p=m.Step(f,dt);
                    if(!m.Live)break;
                    Check(m.DropInputLock && m.queued==0,"no attack buffer");
                    if(m.stage==Stage.Stab){Check(p.blade==Blade.Dive && p.vy==-40,"live descent");diveFrames++;}
                    else if(m.stage==Stage.Impact){Check(p.blade==Blade.Two,"landing sweep");if(p.starts)impacts++;}
                    else Check(p.blade==Blade.Off,"recovery is not a hit");
                    if(p.blade!=Blade.Off)
                    {
                        int damage=Balance.BladeDamage(m,p.blade);
                        CheckGain(m,p.blade,true);
                        bool fall=p.blade==Blade.Dive;
                        Check(Applied(damage,false)==(fall?14:42) && Applied(damage,true)==(fall?24:74),"fall vs impact");
                    }
                }
                Check(!m.Live && diveFrames==5 && impacts==1,"one descent and one landing");
            }
            Console.WriteLine("Sly balance, charm split, three stages of third cut, retired shortcuts, three cyclone tiers, dive ledger and 8 fall/landing sequences passed.");
        }
    }
}
