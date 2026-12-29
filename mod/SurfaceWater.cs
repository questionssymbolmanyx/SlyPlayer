using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;
using H=Knight.HeroController;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    public sealed partial class Plugin
    {
        void InstallSurfaceWater()
        {
            // Surface Water sends RelinquishControl in Take Control. Both
            // controller variants reset attacks before IsSwimming is sent.
            foreach(string name in new[]{"RelinquishControl","RelinquishControlNotVelocity"})
                hooks.Patch(AccessTools.Method(typeof(H),name),
                    prefix:Patch(nameof(BeforeWaterLock)),postfix:Patch(nameof(AfterWaterLock)));
            hooks.Patch(AccessTools.Method(typeof(H),"RegainControl"),postfix:Patch(nameof(AfterWaterExit)));
        }
        static void BeforeWaterLock(H __instance,out float __state)
            =>__state=Get(__instance)?.BeginWaterLock()??0f;
        static void AfterWaterLock(H __instance,float __state)
        {
            if(__state>0)Get(__instance)?.ContinueWaterCharge(__state);
        }
        static void AfterWaterExit(H __instance)=>Get(__instance)?.ReturnFromWater();
    }

    internal sealed partial class Player
    {
        FsmFloat swimLeft,swimRight;
        float savedLeft,savedRight;
        internal bool WaterCharging {get;private set;}

        string CurrentWaterState()
        {
            if(!surfaceWater)
            {
                RestoreSwimSpeed();
                surfaceWater=FSMUtility.LocateFSM(hero.gameObject,"Surface Water");
            }
            return surfaceWater && surfaceWater.isActiveAndEnabled?surfaceWater.ActiveStateName:null;
        }
        static bool SurfaceStroke(string state)
        {
            switch(state)
            {
                case "Take Control":case "Enter":case "Start Swimming?":
                case "Idle":case "Swim Left":case "Swim Right":return true;
                default:return false;
            }
        }
        static bool SurfaceExit(string state)=>state=="Jump Out" || state=="Translate?" ||
            state=="Frame" || state=="Regain Control";

        // SetVelocity2d reads separate signed FSM variables every physics tick.
        // Neither the buoyancy nor Jump Out's vertical impulse belongs here.
        void MatchSwimSpeed(State s)
        {
            if(swimRight==null)
            {
                var vars=surfaceWater.FsmVariables;
                var right=vars.FindFsmFloat("Swim Speed");
                var left=vars.FindFsmFloat("Swim Speed neg");
                if(right==null || left==null)return;
                swimRight=right;swimLeft=left;
                savedRight=right.Value;savedLeft=left.Value;
            }
            float speed=ExitSpeed(s);
            if(swimRight.Value!=speed)swimRight.Value=speed;
            if(swimLeft.Value!=-speed)swimLeft.Value=-speed;
        }
        void RestoreSwimSpeed()
        {
            if(swimRight==null)return;
            swimRight.Value=savedRight;swimLeft.Value=savedLeft;
            swimRight=swimLeft=null;
        }
        bool CanCarryWaterCharge(State s)
        {
            if(PhaseII || Busy || Lost(s) || s.isPaused || s.attacking || s.casting || s.focusing ||
               s.recoilingLeft || s.recoilingRight || s.inAcid || hero.inAcid || s.superDashing ||
               IsBraced || waitForRelease || !Application.isFocused || hero.playerData==null ||
               !hero.playerData.hasNailArt)return false;
            var g=GameManager.UnsafeInstance;
            return g && !g.isPaused && !g.IsInSceneTransition && !g.IsLoadingSceneTransition &&
                !g.RespawningHero && !InGameCutsceneInfo.IsInCutscene &&
                g.inputHandler?.inputActions?.Attack.IsPressed==true;
        }
        internal float BeginWaterLock()
        {
            var s=hero.cState;
            if(s==null || hero.controlReqlinquished || CurrentWaterState()!="Take Control")return 0;
            MatchSwimSpeed(s);
            return s.nailCharging && CanCarryWaterCharge(s)?chargeTimer(hero):0;
        }
        internal void ContinueWaterCharge(float previous)
        {
            var s=hero.cState;
            if(!hero.controlReqlinquished || !SurfaceStroke(CurrentWaterState()) || !CanCarryWaterCharge(s))return;
            // Restore once across the exact native reset. Leave the real timer
            // in charge from now on. Damage can still zero it at any time.
            chargeTimer(hero)=previous;s.nailCharging=true;
            bufferedAttack(hero)=false;WaterCharging=true;
            if(Choosing){choice.Sample(Time.timeAsDouble);ChargeEvent("water_hold");}
        }
        internal void CancelWaterCharge()
        {
            if(!WaterCharging)return;
            WaterCharging=false;
            if(!hero){choice.Clear();return;}
            StopChoice("cancel");
            chargeTimer(hero)=0;
            if(hero.cState!=null)hero.cState.nailCharging=false;
        }
        internal void ReturnFromWater()
        {
            if(!hero.controlReqlinquished)RestoreSwimSpeed();
            if(!WaterCharging || hero.controlReqlinquished)return;
            if(!SurfaceExit(CurrentWaterState()) || !CanCarryWaterCharge(hero.cState) || chargeTimer(hero)<=0)
            {CancelWaterCharge();return;}
            WaterCharging=false;
            if(Choosing){choice.Sample(Time.timeAsDouble);ChargeEvent("water_exit");}
        }
        internal void PollWater()
        {
            var s=hero.cState;
            if(swimRight==null && !WaterCharging && !hero.controlReqlinquished && (s==null || !s.swimming))return;
            string state=CurrentWaterState();
            bool stroke=SurfaceStroke(state);
            if(stroke && !Lost(s))MatchSwimSpeed(s);
            else RestoreSwimSpeed();
            if(WaterCharging && ((!stroke && !SurfaceExit(state)) || !hero.controlReqlinquished ||
               !CanCarryWaterCharge(s) || chargeTimer(hero)<=0))
                CancelWaterCharge();
        }
        void ResetWater()
        {
            RestoreSwimSpeed();CancelWaterCharge();surfaceWater=null;
        }
    }
}
