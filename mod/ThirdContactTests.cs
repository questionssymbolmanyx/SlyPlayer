using System;

namespace GodhomeSage
{
    internal static class ThirdContactTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok)throw new Exception("Third contact: "+message);
        }

        // Actual remaining protection at the next contact in the 2.65.0
        // session. Simulate the original pulse edges, with continuous overlap.
        static void Contact(int id,int hz,bool manual,int beat,float protectedMs,bool expect)
        {
            var w=new ThirdWindow();
            w.Loss(beat-1,100);
            w.Close(beat-1);
            int first=-1,hits=0;
            for(int i=0;i<=hz;i++)
            {
                float t=(float)i/hz;
                int open=manual?Saw.At(t):Saw.ThirdAt(t);
                if(open!=beat)
                {
                    if(first>=0){w.Close(beat);break;}
                    continue;
                }
                if(first<0)
                {
                    first=i;
                    Check(w.Arm(beat,100,protectedMs*.001f),"late contact "+id);
                    Check(!w.Arm(beat,100,protectedMs*.001f),"duplicate "+id);
                }
                float guard=Math.Max(0,protectedMs*.001f-(float)(i-first)/hz);
                if(!w.Take(beat,100,guard,false))continue;
                Check(guard==0,"protection must expire "+id);
                Check(!w.Arm(beat,100,.001f),"spent retry "+id);
                hits++;
            }
            Check(first>=0 && hits==(expect?1:0) && !w.Pending && !w.Take(beat,100,0,false),
                "original pulse "+id+" at "+hz+" Hz");
        }

        internal static void Run()
        {
            foreach(int hz in new[]{50,60,100})
            {
                Contact(733,hz,true,2,120.912f,true);
                // A 60 ms last beat cannot always fit the next physics step.
                Contact(1360,hz,true,3,41.761f,hz==100);
                Contact(656,hz,false,3,116.750f,true);
                Contact(858,hz,false,3,137.499f,hz!=60);
            }
            var opener=new ThirdWindow();
            Check(!opener.ArmOpener(90,.0101f) && !opener.ArmOpener(90,0),"short opener only");
            Check(opener.ArmOpener(90,.010f) && !opener.ArmOpener(90,.005f),"single manual opener");
            Check(!opener.Take(1,90,.001f,false) && opener.Take(1,90,0,false),"natural expiry");
            Check(!opener.Arm(2,90,.02f),"failed opener earns nothing");
            opener.Loss(1,70);
            Check(opener.Arm(2,70,.12f) && !opener.Take(2,70,.10f,false,false),"left while protected");
            Check(!opener.Take(2,70,0,false) && !opener.Arm(2,70,.005f),"no re-entry retry");
            Check(!opener.Arm(3,70,.02f),"no promotion after missed second");

            // Eleven distinct HP pools across ten attacks in the 22:29 session.
            // This measures timing eligibility only, assuming continuous overlap.
            var observed=new[]{79.167f,79.167f,41.670f,66.670f,62.5f,103.3f,
                45.833f,79.166f,37.5f,8.338f,145.837f};
            int tests=0;
            foreach(int hz in new[]{50,60,100})
            foreach(float remaining in observed)
            {
                var w=new ThirdWindow();
                float dt=1f/hz,second=0;
                int secondHits=0,lastHits=0;
                bool two=false,three=false;
                Check(!w.Arm(2,100,remaining*.001f),"no first loss");
                w.Loss(1,100);
                for(int i=0;i*dt<.60f;i++)
                {
                    float clock=i*dt;
                    int beat=Saw.ThirdAt(clock);
                    if(beat==2)
                    {
                        float guard=Math.Max(0,.22f+remaining*.001f-clock);
                        if(!two)
                        {
                            two=true;
                            if(guard==0)
                            {
                                second=clock;
                                secondHits++;
                                w.Loss(2,70);
                                continue;
                            }
                            Check(w.Arm(2,100,guard),"protected second");
                            Check(!w.Arm(2,100,guard),"duplicate receiver");
                        }
                        if(!w.Take(2,100,guard,false))continue;
                        Check(guard==0 && clock<.4f,"second inside original window");
                        second=clock;
                        secondHits++;
                        Check(!w.Take(2,100,0,false) && !w.Arm(2,100,.05f),"no second retry");
                        w.Loss(2,70);
                    }
                    if(beat==3)
                    {
                        float guard=Math.Max(0,second+.2f-clock-.00001f);
                        if(!three)
                        {
                            three=true;
                            if(guard==0){lastHits++;continue;}
                            Check(w.Arm(3,70,guard),"protected third after recovered second");
                        }
                        if(!w.Take(3,70,guard,false))continue;
                        Check(guard==0 && clock<.6f,"third inside original window");
                        lastHits++;
                    }
                }
                Check(secondHits==1 && lastHits==1,"one hit per eligible beat at "+hz+" Hz");
                tests++;
            }
            var a=new ThirdWindow();
            a.Loss(1,11);
            Check(!a.Arm(3,11,.06f),"no jump over second");
            Check(a.Arm(2,11,.09f),"arm");
            var b=a;
            a.Close(2);
            Check(!a.Take(2,11,0,false) && !a.Arm(2,11,.02f),"close ends eligibility");
            a=b;
            Check(!a.Take(2,12,0,false) && !a.Pending,"pool reset");
            a=b;
            Check(!a.Take(2,10,0,false) && !a.Pending,"external hit");
            a=b;
            Check(!a.Take(2,11,0,true) && !a.Pending,"spent");
            a=b;
            Check(!a.Take(3,11,0,false) && !a.Pending,"pulse change");
            a=b;
            Check(!a.Take(2,11,-1,false) && !a.Pending,"no evasion reading");
            a=b;
            a.Loss(2,7);
            Check(a.Arm(3,7,.04f) && a.Take(3,7,0,false),"ordinary second earns third");
            a.Loss(1,0);
            Check(!a.Arm(2,0,.1f),"dead");
            foreach(float value in new[]{float.NaN,-1f,0f,.3f})
            {
                a.Loss(1,7);
                Check(!a.Arm(2,7,value),"evasion guard");
            }
            Check(b.Take(2,11,0,false),"unrelated pool unaffected");
            Console.WriteLine("Third contact: "+tests+" timing cases, 12 late pulse cases, opener, overlap, guard, pool and beat isolation passed.");
        }
    }
}
