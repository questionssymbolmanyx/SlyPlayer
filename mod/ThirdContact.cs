using System.Collections.Generic;
using UnityEngine;

namespace GodhomeSage
{
    // Only actual HP loss earns a check on the next beat. A late first
    // contact may itself be on beat two. Never change the blade clock,
    // target health or the remaining native protection.
    internal struct ThirdWindow
    {
        int beat,hp;
        internal bool Pending {get; private set;}
        internal void Loss(int current,int after)
        {
            Pending=false;
            hp=after;
            beat=after>0 && (current==1 || current==2)?current+1:0;
        }
        internal void Close(int current)
        {
            if(beat==current)this=default;
        }
        // Only the manual opener can wait without a preceding loss.
        internal bool ArmOpener(int actual,float seconds)
        {
            if(beat!=0 || actual<=0 || !(seconds>0 && seconds<=.010f))return false;
            hp=actual;beat=1;
            return Pending=true;
        }
        internal bool Arm(int current,int actual,float seconds)
        {
            if(beat!=current || current<2)return false;
            if(actual!=hp || !(seconds>0 && seconds<=.201f))
            {
                this=default;
                return false;
            }
            if(Pending)return false;
            return Pending=true;
        }
        internal bool Take(int current,int actual,float seconds,bool spent,bool overlapping=true)
        {
            if(!Pending)return false;
            if(!overlapping || spent || beat!=current || actual!=hp || !(seconds>=0 && seconds<=.201f))
            {
                this=default;
                return false;
            }
            if(seconds>0)return false;
            // Spend the recheck before invoking the original handler, which
            // may itself send a hit, cancel the slash, or unload the target.
            this=default;
            return true;
        }
    }

    internal sealed partial class HitShape
    {
        sealed class ThirdTarget
        {
            internal HealthManager receiver,pool;
            internal ThirdWindow window;
            internal HitInstance strike;
            internal bool manualSaw;
            internal double openerUntil;
        }
        List<ThirdTarget> thirdWindows;
        ThirdTarget checkingThird;
        internal bool HasThirdTargets=>thirdWindows!=null && thirdWindows.Count>0;

        ThirdTarget FindThird(HealthManager pool)
        {
            if(thirdWindows!=null)
                foreach(var entry in thirdWindows)
                    if(entry.pool==pool)return entry;
            return null;
        }
        void CloseThirdWindow(int previous)
        {
            if(previous<1 || thirdWindows==null)return;
            foreach(var entry in thirdWindows)entry.window.Close(previous);
        }
        internal void SpinLoss(HealthManager receiver,HealthManager pool,bool manualSaw)
        {
            if(Beat<1 || Beat>2 || !receiver || pool.hp<=0)return;
            var entry=FindThird(pool);
            if(entry==null)
            {
                if(thirdWindows==null)thirdWindows=new List<ThirdTarget>(2);
                entry=new ThirdTarget{pool=pool};
                thirdWindows.Add(entry);
            }
            // A new, real loss supersedes any pending collision for this pool.
            entry.manualSaw=manualSaw;
            entry.receiver=receiver;
            entry.window.Loss(Beat,pool.hp);
        }
        internal void SpinMiss(HealthManager receiver,HealthManager pool,HitInstance strike,
            float evasion,bool manualSaw)
        {
            if(checkingThird!=null)return;
            var entry=FindThird(pool);
            if(!(evasion>0) || !receiver || receiver.IsInvincible || pool.IsInvincible ||
               !Balance.OriginalNail(strike) || strike.IgnoreBlock || strike.IgnoreInvulnerable ||
               (entry!=null && (entry.manualSaw!=manualSaw || entry.receiver!=receiver)))
            {
                if(entry!=null)entry.window.Close(Beat);
                return;
            }
            if(Beat==1)
            {
                // Keep the original 10 ms opener tolerance and 40 ms timeout.
                // Even a failed check leaves this entry in place until the gap.
                if(!manualSaw || entry!=null)return;
                ThirdWindow window=default;
                if(!window.ArmOpener(pool.hp,evasion))return;
                if(thirdWindows==null)thirdWindows=new List<ThirdTarget>(2);
                entry=new ThirdTarget{pool=pool,receiver=receiver,manualSaw=true,window=window,
                    openerUntil=Time.fixedTimeAsDouble+.040001};
                thirdWindows.Add(entry);
            }
            else if(entry==null || !entry.window.Arm(Beat,pool.hp,evasion))return;
            entry.strike=strike;
        }
        internal int ThirdPending()
        {
            int count=0;
            if(thirdWindows!=null)foreach(var entry in thirdWindows)if(entry.window.Pending)count++;
            return count;
        }
        internal bool ThirdOverlap(Player pl,HealthManager receiver)
            =>hit && hit.enabled && hit.gameObject.activeInHierarchy && pl.OverlapsReceiver(hit,receiver);

        internal void RetryThird(Player pl,bool manualSaw=false)
        {
            if(checkingThird!=null || !HasThirdTargets)return;
            for(int i=0;i<thirdWindows.Count;i++)
            {
                var entry=thirdWindows[i];
                if(entry.manualSaw!=manualSaw || !entry.window.Pending)continue;
                if(pl.active!=this || blade!=Blade.Spin || !owner || !hit || !hit.enabled)return;
                if(manualSaw)
                {
                    if(!pl.motor.Stationary || pl.motor.stage!=Stage.Frenzy || Beat<1)return;
                    if(Beat==1 && Time.fixedTimeAsDouble>entry.openerUntil){entry.window=default;continue;}
                }
                else if(pl.motor.stage!=Stage.Rise || Beat<2)return;
                var receiver=entry.receiver;var pool=entry.pool;
                if(!receiver || !pool || receiver.isDead || pool.isDead || receiver.IsInvincible ||
                    pool.IsInvincible || !receiver.isActiveAndEnabled || !pool.isActiveAndEnabled ||
                    (receiver.SendDamageTo?receiver.SendDamageTo:receiver)!=pool ||
                    entry.strike.Source!=owner.gameObject)
                {
                    entry.window=default;
                    continue;
                }
                // Leaving the live polygon during the wait also closes the
                // candidate. A later re-entry belongs to the native trigger.
                bool overlap=ThirdOverlap(pl,receiver);
                int before=pool.hp,uid=pool.GetInstanceID(),beat=Beat;
                if(!entry.window.Take(beat,before,ObserveEvasion(receiver),Spent(uid),overlap))
                {
                    if(!overlap)pl.Trace?.ThirdRecheck(beat,uid,"outside",manualSaw);
                    continue;
                }
                checkingThird=entry;
                try{receiver.Hit(entry.strike);}
                finally{checkingThird=null;}
                pl.Trace?.ThirdRecheck(beat,uid,!pool?"gone":pool.hp<before?"loss":"no_loss",manualSaw);
            }
        }
    }

    internal sealed partial class Player
    {
        internal bool OverlapsReceiver(Collider2D blade,HealthManager receiver)
        {
            Vector2 center=blade.bounds.center;
            int n=blade.Overlap(enemies,nearby);
            bool found=false;
            for(int i=0;i<n;i++)
            {
                var c=nearby[i];nearby[i]=null;
                if(found || !c || !c.enabled || Physics2D.GetIgnoreCollision(blade,c) ||
                    !HitTaker.TryGetHealthManager(c.gameObject,out var candidate) || candidate!=receiver)continue;
                if(!blade.IsTouching(c))continue;
                found=Sight(center,c.ClosestPoint(center));
            }
            return found;
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void ThirdRecheck(int beat,int uid,string reason,bool manualSaw=false)
        {
            if(!RecordTouches || feelFault)return;
            try{Emit(manualSaw?"saw_recheck":"third_recheck",skill,current,reason,"beat="+beat+"|uid="+uid);}
            catch(System.Exception e){FeelFault(e);}
        }
    }
}
