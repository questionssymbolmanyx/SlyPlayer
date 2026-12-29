using HarmonyLib;
using UnityEngine;
using H=Knight.HeroController;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    public sealed partial class Plugin
    {
        // Lives with the selected character, not a room's disposable hero.
        // Remember only why we stopped, never an attack, direction or target.
        internal string resumeReason;
        internal void SuspendFlight(string reason)
        {
            if(selected && Rage && Responsive.Value)resumeReason=reason;
        }
        // Observe real damage even with combat logging disabled. A blocked
        // hit, a nail clash or the player's own horizontal recoil is harmless.
        static void BeforeRageDamage(H __instance,out int __state)
        {
            var p=Get(__instance);
            var data=__instance.playerData;
            __state=p!=null && p.PilotInput && data!=null?data.health+data.healthBlue:-1;
        }
        static void AfterRageDamage(H __instance,int __state)
        {
            var data=__instance.playerData;
            if(__state>0 && data!=null && data.health+data.healthBlue<__state && Get(__instance)!=null)
                instance.SuspendFlight("damage");
        }
    }

    internal sealed partial class Player
    {
        PlayMakerFSM surfaceWater;
        bool InWater(State s)
        {
            return s.swimming || s.inAcid || hero.inAcid || SurfaceStroke(CurrentWaterState());
        }
        bool CheckFlightBreak(State s)
        {
            if(!PilotInput || s==null)return false;
            string reason=s.transitioning?"room":
                s.dead || s.hazardRespawning || s.hazardDeath?"hazard":
                s.recoiling || s.recoilFrozen?"damage":InWater(s)?"water":null;
            if(reason==null)return false;
            settings.SuspendFlight(reason);
            if(Busy)End(false,true,reason);
            ResetLink();ClearCombo();
            return true;
        }
        bool ResumeFlight(bool held,bool other)
        {
            var reason=settings.resumeReason;
            if(reason==null)return false;
            if(!PilotInput || Busy)
            {settings.resumeReason=null;return false;}
            var s=hero.cState;
            if(Lost(s) || !hero.acceptingInput || hero.controlReqlinquished || s.isPaused || InWater(s))return false;
            if(!held){settings.resumeReason=null;return false;}
            if(other || s.attacking || s.dashing || s.backDashing || s.superDashing || s.casting ||
                s.focusing || s.recoilingLeft || s.recoilingRight || s.spellQuake || !canAttack(hero))return false;
            if(s.wallSliding && !LeaveWall(s))return false;
            // Commit once; never keep retrying an attack after a voluntary stop.
            settings.resumeReason=null;
            ResetLink();ConsumeFollow();ClearAim();
            Trace?.Forward(false);
            doAttack(hero);
            if(motor.Guided)
            {
                motor.ContinueHold();
                Trace?.Resumed(reason);
            }
            return true;
        }
    }

    internal sealed partial class SageMotor
    {
        internal void ContinueHold(){if(Guided)continuous=true;}
    }
    internal sealed partial class CombatTrace
    {
        internal void Resumed(string reason)
        {
            if(Live)Emit("rage_resume","Rage",current,reason,"held=1");
        }
    }
}
