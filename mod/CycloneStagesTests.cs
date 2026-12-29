using System;

namespace GodhomeSage
{
    internal static class CycloneStagesTests
    {
        static void Check(bool ok,string name)
        {
            if(!ok)throw new Exception("Cyclone: "+name);
        }
        internal static void Run()
        {
            var c=new CycloneStages();
            Check(!c.Extend(1) && !c.Lengthen(2,0),"no pre-charge");
            foreach(int hz in new[]{30,50,60,120,144,240})
            for(int taps=0;taps<=2;taps++)
            {
                c.Start(42);
                Check(c.Tier==1 && c.Limit==.45f,"fresh spin");
                int last=-1;
                double end=new[]{.45,.75,1.25}[taps];
                for(int tick=0;tick<=3*hz;tick++)
                {
                    double dt=(double)tick/hz;
                    if(tick==3 && taps>0)
                    {
                        Check(!c.Lengthen(tick,42+dt),"pre FSM");
                        Check(c.Extend(tick) && !c.Extend(tick),"single first edge");
                        Check(!c.Lengthen(tick,42+dt) && c.Limit==.75f,"same input after FSM");
                    }
                    if(tick==5 && taps==2)
                        Check(c.Lengthen(tick,42+dt) && c.Limit==1.25f,"second edge");
                    if(tick>5 && taps==2)
                        Check(!c.Lengthen(tick,42+dt) && !c.Extend(tick),"no fourth stage");
                    c.Clocks(42+dt,out float timer,out float cap);
                    if(timer>=.45f || cap>=1.2f)
                    {
                        Check(dt>=end-1e-6 && dt<end+1d/hz,"end at "+hz+"Hz");
                        break;
                    }
                    Check(dt<end,"clock overrun");
                    int native=dt<.45?(int)(dt*4/.45):Math.Min(7,4+(int)((dt-.45)*4/.30));
                    int beat=c.Beat(42+dt,native);
                    Check(beat>=last && beat<=last+1 && (dt>=.75 || beat==native),"hit order");
                    last=beat;
                }
                Check(last==new[]{3,7,12}[taps],"window count");
            }
            c.Start(0);
            Check(c.Extend(1) && !c.Lengthen(2,.75) && c.Lengthen(3,.749),"late input boundary");
            Check(c.Beat(.749,7)==7 && c.Beat(.75,7)==8 && c.Beat(1.25,7)==12,"last windows");
            double[] opening={0,.1125,.225,.3375,.45,.525,.6,.675};
            double[] extension={.75,.8625,.975,1.0875,1.20};
            for(int i=0;i<extension.Length;i++)
            {
                double edge=extension[i];
                int expected=8+i;
                Check(c.Beat(edge-.000002,7)==expected-1,"early "+expected);
                Check(c.Beat(edge,7)==expected && c.Beat(edge+.000002,7)==expected,"edge "+expected);
            }
            for(int i=0;i<8;i++)Check(c.Beat(opening[i],i)==i,"leave first eight untouched");
            Check(c.Beat(1.249999,7)==12 && c.Beat(1.275,7)==12 && c.Beat(2.25,7)==12 && c.Beat(20,7)==12,"no extra window in recovery");
            // Reproduce the two observed 20 ms physics phases at the bell eater.
            foreach(double skew in new[]{.018,.019})
            {
                int previous=-1;
                for(int i=0;i*0.02+skew<1.25;i++)
                {
                    double at=i*.02+skew;
                    int reference=Array.FindLastIndex(opening,x=>x<=at%.75)+8*(int)(at/.75);
                    int actual=c.Beat(at,Math.Min(reference,7));
                    Check(actual==reference && actual>=previous && actual-previous<=1,"20ms cadence");
                    previous=actual;
                }
                Check(previous==12,"full contact");
            }
            c.HitWindow=13;
            c.Start(9);
            Check(c.HitWindow==0,"stale logged beat");
            Check(!c.Lengthen(40,9.01) && c.Beat(10,2)==2,"interruption then retry");
            Console.WriteLine("Cyclone: 450/750/1250 ms, 30 to 240 Hz, 4/8/13 windows, all boundaries, 20 ms physics, duplicate J and reset passed.");
        }
    }
}
