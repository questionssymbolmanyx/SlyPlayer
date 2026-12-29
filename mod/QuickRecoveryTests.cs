using System;
using UnityEngine;

namespace GodhomeSage
{
    internal static class QuickRecoveryTests
    {
        static void Assert(bool ok,string example)
        {
            if(!ok)throw new Exception("Quick recovery "+example);
        }
        static QuickRecovery Released(int id=-37)
        {
            var r=new QuickRecovery();
            r.Arm(1,100,id);r.Lock(1,100);
            Assert(r.Recover(1.202086,124),"release after Double Strike 1");
            return r;
        }
        static void ReentryTests()
        {
            const double at=1.202086;
            const int source=-37;
            const float attackStart=12.5f;
            var r=Released();
            Assert(!r.ConsumeReentry(at,source,attackStart,out _),"no sourced contact yet");
            Assert(!r.PairContact(at,124,1,1,0,attackStart) &&
                   !r.PairContact(at,124,1,1,source+1,attackStart) &&
                   !r.PairContact(at,124,1,0,source,attackStart),"unrelated or no damage");
            foreach(int k in new[]{0,2,3,4,5,8,4096})
                Assert(!r.PairContact(at,124,k,1,source,attackStart),"cannot prime from hazard "+k);
            Assert(r.PairContact(at,124,1,1,source,attackStart),"matching contact");
            Assert(!r.ConsumeReentry(at-.001,source,attackStart,out _) &&
                   !r.ConsumeReentry(at+.010,source+1,attackStart,out _) &&
                   !r.ConsumeReentry(at+.012,source,attackStart+.01f,out _),"rollback, other source, new attack");
            Assert(r.ConsumeReentry(1.220001,source,attackStart,out double age) &&
                   Math.Abs(age-17.915)<.001,"Hang_17b Rising Slash");
            Assert(!r.ConsumeReentry(at+.020,source,attackStart,out _) &&
                   !r.PairContact(at+.022,128,1,1,source,attackStart),"one reentry only");
            Assert(r.Covers(at+.119,130,1,1,true),"reentry preserves ordinary recovery");
            r=Released(0);
            Assert(!r.PairContact(at,124,1,1,source,attackStart),"missing initial wounder");
            r=Released();
            Assert(r.PairContact(at,124,1,1,source,attackStart) &&
                   !r.PairContact(at+.035,128,1,1,source,attackStart),"contact cannot extend window");
            Assert(r.CheckReentry(at+.03999) && !r.CheckReentry(at+.040),"40ms exclusive cutoff");
            r=Released();
            Assert(r.PairContact(at+.100,130,1,1,source,attackStart) &&
                   r.CheckReentry(at+.119) && !r.CheckReentry(at+.120),"120ms outer cutoff");
            r=Released();
            Assert(r.PairContact(at,124,1,1,source,attackStart),"paired before reset");
            var reset=r;
            reset=default;
            Assert(!reset.CheckReentry(at+.018),"detached");
            r.Arm(at+.003,125,source);r.Lock(at+.004,125);
            Assert(r.Recover(at+.012,126) && !r.CheckReentry(at+.018),"new hit requires new contact");
        }
        static void ContactTests()
        {
            var profile=new GuardGeometry();
            var size=new Vector2(.455413818f,1.16978645f);
            var center=new Vector2(.005573273f,-.694267273f);
            Assert(profile.Update(size,center),"bind HeroBox");
            Assert(profile.HurtSize==new Vector2(.66035004f,1.12884393f) &&
                profile.HurtOffset==new Vector2(-.19442673f,-.75926727f),"body rectangle");
            Assert(profile.GuardSize==new Vector2(1.39812042f,1.67279463f) &&
                profile.GuardOffset==new Vector2(.03057327f,-.68426727f),"independent guard rectangle");
            var standing=profile;
            for(int i=0;i<16;i++)
            {
                Assert(!profile.Update(profile.HurtSize,profile.HurtOffset),"steady trigger");
                var slugSize=new Vector2(profile.HurtSize.x,.61247247f);
                var slugCenter=new Vector2(profile.HurtOffset.x,-.99063867f);
                profile.Update(slugSize,slugCenter);
                Assert(profile.HurtSize.x==standing.HurtSize.x && profile.HurtOffset.x==standing.HurtOffset.x &&
                    Math.Abs(profile.HurtOffset.y+1.05563867f)<.00001f,"slug only rewrites Y");
                profile.Update(new Vector2(size.x,1.1875f),new Vector2(center.x,-.703125f));
                Assert(Math.Abs(profile.GuardSize.y-1.698125f)<.00001f &&
                    profile.GuardOffset.x==standing.GuardOffset.x,"restore focus");
            }
            profile.Update(profile.HurtSize,new Vector2(.04f,profile.HurtOffset.y));
            Assert(profile.HurtOffset==new Vector2(-.16f,-.768125f),"new native X only");
            var finalSize=profile.HurtSize;
            var finalCenter=new Vector2(profile.HurtOffset.x,-.81f);
            profile.Native(ref finalSize,ref finalCenter);
            Assert(finalSize==new Vector2(size.x,1.1875f) && finalCenter==new Vector2(.04f,-.81f),
                "unload preserves last native edit");
        }
        static void AttackBoxes()
        {
            var raw=new Vector2(.455413818f,1.16978645f);
            var original=new Vector2(.005573273f,-.694267273f);
            var profile=new GuardGeometry();
            profile.Update(raw,original);
            var initial=profile;
            int samples=0;
            for(int cycle=0;cycle<24;cycle++)
            foreach(BodyMark mark in Enum.GetValues(typeof(BodyMark)))
            {
                profile.Update(profile.HurtSize,profile.HurtOffset,mark);
                var expected=original+BodyAnchor.Offset(mark);
                Assert(profile.Mark==mark && profile.HurtOffset==expected,"pose drift "+mark);
                Assert(profile.HurtSize==initial.HurtSize && profile.GuardSize==initial.GuardSize &&
                    profile.GuardOffset==initial.GuardOffset,"guard and body sizes "+mark);
                Assert(!profile.Update(profile.HurtSize,profile.HurtOffset,profile.Mark),"probe preserves "+mark);
                var rawSize=profile.HurtSize;var rawOffset=profile.HurtOffset;
                profile.Native(ref rawSize,ref rawOffset);
                Assert(rawSize==raw && rawOffset==original,"detach during "+mark);
                Assert(expected.y-.5f*profile.HurtSize.y>=-1.390625f,"below floor "+mark);
                samples++;
            }
            profile.Update(profile.HurtSize,profile.HurtOffset,BodyMark.Return);
            profile.Update(profile.HurtSize,profile.HurtOffset);
            Assert(profile.HurtOffset==initial.HurtOffset,"recoil or scene reset");
            profile.Update(profile.HurtSize,profile.HurtOffset,BodyMark.Over);
            profile.Update(new Vector2(profile.HurtSize.x,.61247247f),
                new Vector2(profile.HurtOffset.x,-.99063867f),BodyMark.Over);
            Assert(profile.Mark==BodyMark.Stand && profile.HurtOffset.x==initial.HurtOffset.x,"slug during attack");
            profile.Update(new Vector2(profile.HurtSize.x,1.1875f),
                new Vector2(profile.HurtOffset.x,-.703125f),BodyMark.Drop);
            Assert(profile.HurtOffset.y-profile.HurtSize.y*.5f>=-1.390625f &&
                Math.Abs(profile.GuardOffset.y+.693125f)<.00001f,"focus return and stomp");
            profile.Update(profile.HurtSize,new Vector2(.04f,profile.HurtOffset.y),BodyMark.Sweep);
            Assert(Math.Abs(profile.GuardOffset.x-.065f)<.00001f,"native X on pose change");
            var size=profile.HurtSize;var offset=profile.HurtOffset;
            profile.Native(ref size,ref offset);
            Assert(size==new Vector2(raw.x,1.1875f) && offset==new Vector2(.04f,-.703125f),"unload after native writes");
            Assert(BodyAnchor.Cel(52)==BodyMark.Over && BodyAnchor.Cel(53)==BodyMark.Return &&
                BodyAnchor.Cel(49)==BodyMark.Sweep && BodyAnchor.Cel(7)==BodyMark.Stand,"ground cells");
            Assert(BodyAnchor.Side(false,false,true,0)==BodyMark.AirReturn &&
                BodyAnchor.Side(false,false,true,3)==BodyMark.AirRelease &&
                BodyAnchor.Side(false,false,true,5)==BodyMark.Stand,"air recovery");
            Assert(BodyAnchor.Side(true,false,false,2)==BodyMark.Wall &&
                BodyAnchor.Side(false,true,true,1)==BodyMark.SwimBack,"wall and water");
            Assert(BodyAnchor.Plunge(.039f,false)==BodyMark.Jump &&
                BodyAnchor.Plunge(.04f,false)==BodyMark.Inverted &&
                BodyAnchor.Plunge(.08f,false)==BodyMark.Drop &&
                BodyAnchor.Plunge(0,true)==BodyMark.Drop,"flip and fourth");
            foreach(int id in new[]{40,41,44,45})Assert(BodyAnchor.Cel(id)==BodyMark.Saw,"stable saw");
            foreach(int id in new[]{9,10,11,12})Assert(BodyAnchor.Cel(id)==BodyMark.Cyclone,"stable cyclone");
            Assert(BodyAnchor.ArtCel(false,0)==52 && BodyAnchor.ArtCel(false,.06f)==53 &&
                BodyAnchor.ArtCel(false,.12f)==46 && BodyAnchor.ArtCel(true,.13f)==54,"art phases");
            Console.WriteLine("Hurtbox: "+samples+" pose updates, shoulder changes, independent guard, rollback and partial native edits passed.");
        }
        internal static void Run()
        {
            ContactTests();AttackBoxes();
            foreach(int ms in new[]{351,354,352,198,203,353,344,357,351})
            {
                var r=new QuickRecovery();
                r.Arm(1,10);r.Lock(1,10);
                double at=1+ms/1000d;
                Assert(!r.Covers(at,49,1,1,true),"while locked");
                Assert(r.Recover(at,50) && r.Covers(at,50,1,1,true),"release frame");
                Assert(!r.Recover(at+.06,57),"no restart");
                foreach(int k in new[]{0,2,3,4,5,8,4096})Assert(!r.Covers(at+.06,57,k,1,true),"wrong kind");
                Assert(!r.Covers(at+.10,58,1,1,false) && !r.Covers(at+.10,58,1,0,true),"zero/source");
                Assert(r.Covers(at+.119,64,1,2,true) && !r.Covers(at+.120,65,1,1,true),"119/120ms");
            }
            QuickRecovery g=default;
            Assert(!g.Recover(0,0),"no quick hit");
            g.Arm(0,1);Assert(!g.Recover(.32,5),"no lock");
            g.Arm(0,1);g.Lock(.04,4);Assert(!g.Recover(.3,33),"foreign lock");
            g.Arm(0,1);g.Lock(0,1);Assert(!g.Recover(.61,31),"expired");
            g.Arm(0,1);g.Lock(0,1);g=default;Assert(!g.Recover(.3,31),"detach");
            ReentryTests();
            Console.WriteLine("QuickRecovery: nine locks, single Double Strike reentry, identity and 40/120ms boundaries passed.");
        }
    }
}
