using H=Knight.HeroController;

namespace GodhomeSage
{
    internal sealed partial class SageMotor
    {
        // The lock ends with the plunge recovery, independently of its guard.
        internal bool DropInputLock=>skill==Skill.Plunge;
    }

    internal sealed partial class Player
    {
        internal bool waitForRelease;
        internal bool DropInput(bool held,bool pressed)
        {
            if(!motor.DropInputLock)
            {
                if(!held || pressed)waitForRelease=false;
                if(!waitForRelease)return false;
            }
            else
            {
                waitForRelease=held;
                if(pressed)Trace?.Route(CombatTrace.Attack,"plunge_lock");
            }
            bufferedAttack(hero)=false;
            chargeTimer(hero)=0;
            return true;
        }
    }

    public sealed partial class Plugin
    {
        // Native charge runs independently after the queue. The same
        // held input cannot start an art after the last recovery tick.
        static bool AllowPlungeAttack(H __instance)
        {
            var p=Get(__instance);
            return p==null || (!p.IsBraced && !p.waitForRelease && !p.motor.DropInputLock);
        }
        static bool AllowPlungeCharge(H __instance,ref bool __result)
        {
            var p=Get(__instance);
            if(p==null)return true;
            if(p.IsBraced || p.waitForRelease || p.motor.DropInputLock)
            {__result=false;return false;}
            // KIS calls this while Attack.IsPressed. Only the charge already
            // crossing a surface entry may tick during that control lock.
            if(p.WaterCharging && __instance.controlReqlinquished && p.ObservedCharge>0)
            {__result=true;return false;}
            return true;
        }
    }
}
