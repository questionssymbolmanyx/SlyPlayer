using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace GodhomeSage
{
    // One ledger per HP pool, local to this nail. Only real HP loss spends
    // a hit. A second fall hit needs uninterrupted physical contact.
    internal struct DiveLedger
    {
        internal const double Hold=.060;
        internal int Falls {get;private set;}
        internal bool Landed {get;private set;}
        internal bool Watching {get;private set;}
        bool launched;
        Blade last;
        int hp;
        double at;
        internal bool Allows(Blade part,bool held=false)
        {
            switch(part)
            {
                case Blade.Launch:return !launched && Falls==0 && !Landed;
                case Blade.Dive:return !Landed && (Falls==0 || (Falls==1 && held));
                case Blade.Two:return !Landed;
                default:return false;
            }
        }
        internal void Confirm(Blade part,int before,int after,double now)
        {
            if(before<=0 || after>=before || !Allows(part,true))return;
            if(part==Blade.Launch)launched=true;
            if(part==Blade.Dive)Falls++;
            if(part==Blade.Two)Landed=true;
            hp=after;last=part;at=now;
            Watching=after>0 && part==Blade.Dive && Falls==1;
        }
        internal void Blocked(){last=Blade.Off;Watching=false;}
        internal bool Sustain(double now,bool contact)
        {
            if(!Watching)return false;
            if(!contact || now<at){Watching=false;return false;}
            if(now-at+.000001<Hold)return false;
            Watching=false;
            return true;
        }
        internal static bool CanWait(float evasion)=>evasion>0 && evasion<=.201f;
        internal bool OwnDelay(Blade part,bool held,int actual,double now,float remaining)
        {
            // Only the brief cooldown from the immediately preceding contact
            // in this very plunge. An unrelated earlier cut must still expire.
            return CanWait(remaining) && actual>0 && actual==hp && now>=at && now-at<=.241 &&
                (last==Blade.Dive || last==Blade.Launch) && part!=Blade.Launch && Allows(part,held);
        }
    }

    internal sealed partial class HitShape
    {
        // Jump #18 followed by the horizontal trailing nail on #29/#19.
        // Both poses share a single takeoff allowance and stay at art scale.
        internal static readonly Vector2[] LaunchPath={
            new Vector2(-.85f,.16f),new Vector2(-.52f,.60f),new Vector2(.30f,.58f),
            new Vector2(3.31f,-1.96f),new Vector2(.50f,-.77f),new Vector2(-.36f,-.59f)
        };
        internal static readonly Vector2[] LiftPath={
            new Vector2(-.90f,.10f),new Vector2(-.54f,.52f),new Vector2(.34f,.55f),
            new Vector2(3.92f,-.18f),new Vector2(.21f,-.68f),new Vector2(-.46f,-.43f)
        };
        // Stomp #23, 64 px/unit. Sly leads with his head, the nail trails
        // above him. The two sides taper toward the actual tip at (119, 3).
        internal static readonly Vector2[] DivePath={
            new Vector2(-.90f,.48f), new Vector2(-.82f,-.70f),
            new Vector2(-.48f,-1.20f), new Vector2(.40f,-1.20f),
            new Vector2(.84f,-.68f), new Vector2(.90f,.85f),
            new Vector2(1.07f,3.54f), new Vector2(.88f,3.40f)
        };
        sealed class DiveTarget
        {
            internal int uid;
            internal HealthManager receiver,pool;
            internal DiveLedger ledger;
            internal HitInstance strike;
            internal bool triedFall,triedLanding;
        }
        List<DiveTarget> diveTargets;
        DiveTarget heldContact;
        DiveTarget FindDive(int uid)
        {
            if(diveTargets!=null)foreach(var t in diveTargets)if(t.uid==uid)return t;
            return null;
        }
        internal int FallHits(int uid)=>FindDive(uid)?.ledger.Falls??0;
        internal bool LandingSpent(int uid)=>FindDive(uid)?.ledger.Landed==true;
        internal bool DiveAllowed(int uid)
        {
            var t=FindDive(uid);
            if(t==null)return true;
            if(blade==Blade.Two)t.triedLanding=true;
            if(blade==Blade.Dive)t.triedFall=true;
            return t.ledger.Allows(blade,t==heldContact);
        }
        internal void DiveLoss(int uid,HealthManager receiver,HealthManager pool,HitInstance strike,int before)
        {
            var t=FindDive(uid);
            if(t==null)
            {
                if(diveTargets==null)diveTargets=new List<DiveTarget>(2);
                t=new DiveTarget{uid=uid,pool=pool};
                diveTargets.Add(t);
            }
            t.receiver=receiver;t.strike=strike;
            t.ledger.Confirm(blade,before,pool.hp,Time.fixedTimeAsDouble);
            // Our own chip damage must not invalidate the linked landing aim.
            if(pool==thirdPool && thirdHP==before)thirdHP=pool.hp;
        }
        internal void DiveBlocked(int uid)
        {
            var t=FindDive(uid);
            if(t!=null)t.ledger.Blocked();
        }
        internal bool OwnDiveDelay(HealthManager receiver,float remaining)
        {
            if(diveTargets==null || receiver.IsInvincible)return false;
            var pool=receiver.SendDamageTo?receiver.SendDamageTo:receiver;
            if(!pool || pool.IsInvincible || pool.isDead)return false;
            var t=FindDive(pool.GetInstanceID());
            return t!=null && t.pool==pool && t.receiver==receiver &&
                t.ledger.OwnDelay(blade,t==heldContact,pool.hp,Time.fixedTimeAsDouble,remaining);
        }
        struct DiveDelay
        {
            internal HealthManager receiver,pool;
            internal int hp,uid;
            internal double until;
            internal HitInstance hit;
        }
        List<DiveDelay> diveWait;
        bool recheckingDive;
        internal void WaitForDive(HealthManager receiver,HealthManager pool,HitInstance strike,float seconds)
        {
            if(recheckingDive || !DiveLedger.CanWait(seconds) || !Balance.OriginalNail(strike) ||
               strike.IgnoreBlock || !receiver || !pool || receiver.IsInvincible || pool.IsInvincible)return;
            int id=pool.GetInstanceID();
            if(diveWait==null)diveWait=new List<DiveDelay>(2);
            foreach(var delay in diveWait)if(delay.uid==id)return;
            diveWait.Add(new DiveDelay{receiver=receiver,pool=pool,hp=pool.hp,uid=id,
                until=Time.fixedTimeAsDouble+seconds+.041,hit=strike});
        }
        bool LiveDive(Player pl)=>pl.active==this && owner && hit && hit.enabled && hit.gameObject.activeInHierarchy &&
            Balance.Plunging(pl.motor.skill,pl.motor.stage,blade);
        static bool ValidDiveTarget(HealthManager c,HealthManager pool)=>
            c && pool && !c.isDead && !pool.isDead && pool.hp>0 && c.isActiveAndEnabled && pool.isActiveAndEnabled &&
            !c.IsInvincible && !pool.IsInvincible && (c.SendDamageTo?c.SendDamageTo:c)==pool;
        void Recheck(Player pl,DiveTarget t)
        {
            bool fall=blade==Blade.Dive;
            bool repeat=fall && t.ledger.Watching;
            if(fall && !repeat && (!earlyDive || t.triedFall || t.ledger.Falls!=0))return;
            if(!fall && (t.triedLanding || t.ledger.Landed || t.ledger.Falls==0))return;
            var c=t.receiver;
            bool overlap=ValidDiveTarget(c,t.pool) && t.strike.Source==owner.gameObject &&
                !t.strike.IgnoreBlock && !t.strike.IgnoreInvulnerable && pl.OverlapsReceiver(hit,c);
            if(repeat)
            {
                if(!t.ledger.Sustain(Time.fixedTimeAsDouble,overlap))return;
            }
            else
            {
                // The native trigger normally supplies this new contact. A
                // continuous overlap can suppress Enter on a polygon exchange.
                if(!overlap)return;
                if(fall)t.triedFall=true;else t.triedLanding=true;
            }
            var strike=t.strike;
            strike.Direction=pl.motor.face>0?0f:180f;
            recheckingDive=true;
            if(repeat)heldContact=t;
            try{c.Hit(strike);}
            finally{heldContact=null;recheckingDive=false;}
        }
        internal void RetryDive(Player pl)
        {
            if(recheckingDive)return;
            if(diveTargets!=null && (blade==Blade.Dive || blade==Blade.Two))
                for(int i=diveTargets.Count-1;i>=0;i--)
                {
                    if(!LiveDive(pl) || i>=diveTargets.Count)return;
                    Recheck(pl,diveTargets[i]);
                }
            // A previous unrelated cut may still protect the target. Recheck
            // once only after that delay has actually expired on a live overlap.
            if(diveWait==null)return;
            for(int i=diveWait.Count-1;i>=0;i--)
            {
                if(i>=diveWait.Count || !LiveDive(pl))return;
                var d=diveWait[i];var c=d.receiver;
                if(!ValidDiveTarget(c,d.pool) || d.pool.hp!=d.hp || d.hit.Source!=owner.gameObject ||
                   Time.fixedTimeAsDouble>d.until || !DiveAllowed(d.uid))
                {diveWait.RemoveAt(i);continue;}
                float remaining=ObserveEvasion(c);
                if(DiveLedger.CanWait(remaining))continue;
                diveWait.RemoveAt(i);
                if(remaining!=0 || !pl.OverlapsReceiver(hit,c))continue;
                recheckingDive=true;
                try{c.Hit(d.hit);}
                finally{recheckingDive=false;}
            }
        }
    }

    public sealed partial class Plugin
    {
        // Change only the value observed by this one Hit call. Never write
        // evasionByHitRemaining or skip the game's block and immunity checks.
        static float ReadDiveDelay(float remaining,HealthManager receiver,ref HitInstance strike,ref HitInstance last)
        {
            if(!DiveLedger.CanWait(remaining) || !Balance.OriginalNail(strike))return remaining;
            var pl=instance?.player;var s=pl?.active;
            if(pl!=null && instance.selected && pl.OwnArtDelay(receiver,strike,last,remaining))return 0f;
            if(s==null || !instance.selected || !s.owner || !Balance.Plunging(pl.motor.skill,pl.motor.stage,s.blade) ||
                strike.Source!=s.owner.gameObject || last.Source!=strike.Source || !Balance.OriginalNail(last) ||
                strike.IgnoreBlock || strike.IgnoreInvulnerable)return remaining;
            return s.OwnDiveDelay(receiver,remaining)?0f:remaining;
        }
        internal static IEnumerable<CodeInstruction> DiveCooldownRead(IEnumerable<CodeInstruction> instructions)
        {
            const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            var cooldown=typeof(HealthManager).GetField("evasionByHitRemaining",fields);
            var last=typeof(HealthManager).GetField("lastHitInstance",fields);
            var code=new List<CodeInstruction>(instructions);
            if(cooldown?.FieldType!=typeof(float) || last?.FieldType!=typeof(HitInstance))return code;
            bool ReadsCooldown(CodeInstruction i)=>i.opcode==OpCodes.Ldfld && Equals(i.operand,cooldown);
            int pos=code.FindIndex(ReadsCooldown);
            if(pos<0 || code.FindLastIndex(ReadsCooldown)!=pos)return code;
            code.InsertRange(pos+1,new[]{
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarga_S,(byte)1),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldflda,last),
                new CodeInstruction(OpCodes.Call,typeof(Plugin).GetMethod(nameof(ReadDiveDelay),BindingFlags.Static|BindingFlags.NonPublic))
            });
            return code;
        }
    }
}
