using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using Direction=GlobalEnums.AttackDirection;

namespace GodhomeSage
{
    public sealed partial class Plugin
    {
        void InstallDirectionalArts()
        {
            hooks.Patch(AccessTools.DeclaredMethod(typeof(ListenForQuickCast),"OnUpdate"),
                prefix:Patch(nameof(QuickCastInput)));
        }
        // The spell listener and the knight may update in either order.
        // Only reserve keyboard I on this hero's quick-cast listener.
        static bool QuickCastInput(ListenForQuickCast __instance)
        {
            var mod=instance;
            var p=mod?.player;
            if(p==null || !mod.selected || !p.hero || !p.hero.isActiveAndEnabled ||
               !Application.isFocused || __instance.wasPressed?.Name!="QUICK CAST")return true;
            var g=GameManager.UnsafeInstance;
            if(!g || g.isPaused || g.inputHandler==null || g.inputHandler.inputActions==null)return true;
            var a=g.inputHandler.inputActions;
            if(!a.QuickCast.WasPressed)return true;
            if(!Input.GetKeyDown(KeyCode.I) && !Input.GetKey(KeyCode.I))return true;
            return !p.ReplacesSpell(__instance,Player.IDirection(true,a.MoveVector.Vector.y));
        }
    }

    internal sealed partial class Player
    {
        // Read the same live "MP Cost" that Spell Control compares with
        // MPCharge. Reserve only flows into the main orb through KIS.
        internal static int SpellPrice(int configured,bool twister)=>
            configured>0?configured:twister?24:33;
        internal static bool CanSpend(int main,int cost)=>cost>0 && main>=cost;
        bool CanUseI(string move)=>CheckSoul(move,false);
        bool SpendI(string move)=>CheckSoul(move,true);
        // Normal input and hitstop use the same price. Keep the actual
        // queue, recovery and direction windows in the input handlers.
        internal bool CanRequestI(int dir,bool grounded)
        {
            if(dir<0 && (motor.skill==Skill.Plunge ||
                (!grounded && motor.skill==Skill.Third && motor.HoldForSpin)))return true;
            return CanUseI(dir>0?"Saw":"Plunge");
        }
        bool CheckSoul(string move,bool commit)
        {
            var pd=hero.playerData;
            if(pd==null)return false;
            var spells=hero.spellControl;
            if(!spells)spells=FSMUtility.LocateFSM(hero.gameObject,"Spell Control");
            int cost=SpellPrice(spells?spells.FsmVariables.FindFsmInt("MP Cost")?.Value??0:0,
                pd.equippedCharm_33);
            int before=pd.MPCharge;
            if(!CanSpend(before,cost))
            {
                Trace?.ISoul(move,cost,before,before,false);
                return false;
            }
            if(commit)
            {
                hero.TakeMP(cost);
                Trace?.ISoul(move,cost,before,pd.MPCharge,true);
            }
            return true;
        }
        internal static int IDirection(bool key,float y)=>!key?0:y>FeelOptions.ArtAxis?1:y< -FeelOptions.ArtAxis?-1:0;
        internal bool ReplacesSpell(ListenForQuickCast action,int dir)
        {
            if((dir==0 && !wired) || action?.wasPressed?.Name!="QUICK CAST" || action.State?.Name!="Inactive")return false;
            var spells=hero.spellControl;
            if(!spells)spells=FSMUtility.LocateFSM(hero.gameObject,"Spell Control");
            return spells && spells.isActiveAndEnabled && spells.Fsm==action.Fsm && spells.Fsm.ActiveState==action.State;
        }
        internal bool NormalSecond=>motor.skill==Skill.Second;
        ManualSawCooldown manualSaw;
        internal double SawCooldownRemaining=>manualSaw.Remaining(Time.timeAsDouble);
        void FinishManualSaw()=>manualSaw.Finish(Time.timeAsDouble);
        bool DirectionalArt(int dir)
        {
            var s=hero.cState;
            if(dir==0 || Lost(s) || s.isPaused || !hero.acceptingInput || hero.controlReqlinquished ||
                s.dashing || s.backDashing || s.superDashing || s.swimming || hero.inAcid || s.inAcid ||
                s.casting || s.focusing || s.spellQuake)return false;
            if(dir<0)
            {
                // The full leap belongs to the second normal attack, even
                // if a step off a ledge changes onGround before it recovers.
                if(NormalSecond &&
                    active!=null && motor.QueueSecondPlunge())
                {
                    // An explicit S+I replaces an earlier plain I even if
                    // both edges occurred during the same hit pause.
                    CancelGuardLead();ConsumeFollow();Trace?.QueueSecondPlunge();
                    return true;
                }
                if(!s.onGround && active!=null && motor.skill==Skill.Plunge)
                {
                    if(motor.stage==Stage.Stab)
                    {Trace?.Route(CombatTrace.Art,"already_diving");return true;}
                    if(motor.EarlyStab())
                    {ConsumeFollow();Trace?.EarlyStab();return true;}
                }
                if(!s.onGround)return AirDrop();
            }
            if(Busy)
            {
                if(dir<0 || active==null || dropQueued)return false;
                bool flying=motor.Guided && (motor.stage==Stage.Fly || motor.stage==Stage.Brake ||
                    motor.stage==Stage.Bounce);
                if(!flying)return false;
                if(!SpendI("Saw"))return true;
                // Preserve the gravity saved at flight start and keep ownership
                // of the slash. No release, re-attack or extra movement tick.
                Trace?.Route(CombatTrace.Art,"special");
                Trace?.Finish("end","to_stationary");
                ConsumeFollow();StopAscent();ClearAim();ResetLink();
                active.Set(Blade.Off,motor.face);
                var f=Read(false,false,false);
                motor.StartSaw(motor.face,f);
                if(rb)rb.linearVelocity=Vector2.zero;
                Trace?.Begin(Skill.Rage,true,f);
                return true;
            }
            if(s.nailCharging || Choosing || s.recoilingLeft || s.recoilingRight || !canAttack(hero))return false;
            if(s.wallSliding && !LeaveWall(s))return false;
            Trace?.Route(CombatTrace.Art,"special");
            ResetLink();ConsumeFollow();
            if(dir>0)StopAscent();
            pending=dir>0?Skill.Rage:Skill.Plunge;
            try{attack(hero,Direction.normal);}
            finally{pending=Skill.None;}
            return true;
        }
    }

    // Start only when a manual saw finishes or is interrupted. A rejected
    // press never moves the deadline and is never replayed on expiry.
    internal struct ManualSawCooldown
    {
        double until;
        internal void Finish(double now)=>until=now+FeelOptions.SawCooldown;
        internal double Remaining(double now)=>until-now>1e-6?until-now:0;
    }

    internal sealed partial class SageMotor
    {
        // Historical route ID used for the three contacts,
        // knockback and combat logs. It no longer means "lock the position".
        internal bool Stationary {get;private set;}
        internal const float SawLiftDelay=.08f;
        bool sawLiftReady;
        void SteerManualSaw(Sensors f)
        {
            // W selects the attack. Ignore only that initial upward input for
            // a brief tap. A new press, lateral movement and down act directly.
            if(f.axisY<=.25f || clock+Epsilon>=SawLiftDelay)sawLiftReady=true;
            float x=Abs(f.axisX)>.25f?Clamp(f.axisX,-1,1):0f;
            float y=Abs(f.axisY)>.25f?Clamp(f.axisY,-1,1):0f;
            if(stage!=Stage.Frenzy || (y>0 && (!sawLiftReady || f.roof)) ||
               (y<0 && f.grounded))y=0;
            if(f.Blocked(x))x=0;
            sx=x*SawSpeed;sy=y*SawSpeed;
            LimitSaw(ref sx,ref sy);
            // Keep the rotating sprite continuous. Turn at recovery instead.
            if(stage==Stage.Breathe && x!=0)face=Direction(x,face);
        }
        bool secondPlunge;
        internal bool SecondReady=>skill==Skill.Second && (stage==Stage.Recover ||
            (stage==Stage.Follow2 && clock+Epsilon>=FeelOptions.Link));
        internal bool EarlyStab()
        {
            if(skill!=Skill.Plunge || (stage!=Stage.Apex && !(stage==Stage.Leap && clock+Epsilon>=FeelOptions.Dive)))return false;
            Enter(Stage.Stab);
            return true;
        }
        internal bool QueueSecondPlunge()
        {
            if(skill!=Skill.Second || InRecovery || secondPlunge)return false;
            queued=0;secondPlunge=true;
            return true;
        }
        internal void StartSaw(int facing,Sensors f)
        {
            sawLiftReady=f.axisY<=.25f;
            StartMove(Skill.Rage,facing,f,true);
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void ISoul(string move,int cost,int before,int after,bool paid)
        {
            if(Live)Emit("i_soul",move,press[Art],paid?"spent":"insufficient",
                "cost="+cost+"|before="+before+"|after="+after);
        }
        internal void FreeFourth()
        {
            if(!Live || h.playerData==null)return;
            int main=h.playerData.MPCharge;
            Emit("i_soul","ChainPlunge",plungeId,"free","cost=0|before="+main+"|after="+main);
        }
        int secondPlungeId;
        internal void EarlyStab()
        {
            if(!Live)return;
            int id=Route(Art,"special");
            Accept(Art,"EarlyStab");
            Emit("plunge_early","art",id,"descend","move="+current+"|from="+stage);
        }
        internal void IPress(int dir)
        {
            if(!Live || dir==0)return;
            string key=dir>0?(h.cState.onGround?"saw_ground":"saw_air"):
                p.NormalSecond?"plunge_second":h.cState.onGround?"plunge_ground":"plunge_air";
            Emit("directional_i","art",press[Art],key);
        }
        internal void QueueSecondPlunge()
        {
            if(!Live)return;
            if(queued1!=0)Emit("lost","attack",queued1,"replaced","plunge_second");
            queued1=queued2=riseId=0;
            secondPlungeId=Route(Art,"queued");
        }
    }
}
