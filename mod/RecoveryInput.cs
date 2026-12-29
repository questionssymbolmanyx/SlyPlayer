using System;
using GlobalEnums;
using UnityEngine;
using Slash=Knight.NailSlash;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    internal sealed partial class SageMotor
    {
        float guardTailAge;
        internal bool SettlingGuard=>InRecovery && BladeGuardBuffer.Settling(guardTailAge);
        internal bool CanFreezeDrop(int dir,bool grounded)
        {
            if(dir>=0)return false;
            if(skill==Skill.Second)return !InRecovery && !secondPlunge;
            return !grounded && InSpin;
        }
        internal bool CanLeadGuard(float dt)
        {
            if(secondPlunge || dt<=0 || dt>.04f)return false;
            // Step() already advanced this tick. Forward carries its excess
            // into B, so round the sum only once and count the closing tick.
            double remaining=Span(stage)-clock,limit=BladeGuardBuffer.Lead;
            switch(stage)
            {
                case Stage.Cut1A:case Stage.Cut2A:
                    remaining+=Span(stage==Stage.Cut1A?Stage.Cut1B:Stage.Cut2B);
                    limit=BladeGuardBuffer.SwingLead;break;
                case Stage.Cut1B:case Stage.Cut2B:limit=BladeGuardBuffer.SwingLead;break;
                case Stage.Rise:case Stage.Frenzy:case Stage.Impact:case Stage.DodgeBack:break;
                default:return false;
            }
            double ticks=1+Math.Max(0,Math.Ceiling((remaining-Epsilon)/dt));
            return ticks*dt<=limit+Epsilon;
        }
        // These are the blade-off tails. Do not treat an empty wind-up,
        // an apex or the wait for a landing hit as a recovery.
        internal bool InRecovery
        {
            get
            {
                switch(stage)
                {
                    case Stage.Follow1:case Stage.Follow2:case Stage.Recover:
                    case Stage.ThirdEnd:case Stage.Drop:case Stage.Land:
                    case Stage.Breathe:case Stage.Away:case Stage.DodgeEnd:return true;
                    default:return false;
                }
            }
        }
    }

    // A hit pause stops the move clock. A and B form a single swing.
    // Wait for its own blade-off follow-through, never another move.
    internal struct BladeGuardBuffer
    {
        internal const double Lead=.060,SwingLead=.120;
        internal const float Settle=.060f;
        internal static bool Settling(double age)=>age+.000001<Settle;
        Stage source;
        bool bound;
        internal bool Native {get;private set;}
        internal bool FromTail {get;private set;}
        internal int Id {get;private set;}
        internal bool Pending=>source!=Stage.Idle || bound;
        internal void Arm(Stage origin,int id){this=default;source=origin;Id=id;}
        internal void ArmTail(bool native,int id)
        {
            this=default;bound=FromTail=true;Native=native;Id=id;
        }
        // Once the matching blade has closed, a contiguous change of
        // recovery pose (e.g. Drop -> Land) must not discard the press.
        internal bool BindRecovery(Stage current,bool motorTail,bool nativeTail)
        {
            if(Native)return nativeTail;
            if(!motorTail || (!bound && !Match(current)))return false;
            bound=true;
            return true;
        }
        internal bool Waiting(Stage current)=>Pending && !bound && (current==source ||
            (source==Stage.Cut1A && current==Stage.Cut1B) ||
            (source==Stage.Cut2A && current==Stage.Cut2B));
        internal bool Match(Stage current)
        {
            switch(source)
            {
                case Stage.Cut1A:case Stage.Cut1B:case Stage.Impact:return current==Stage.Follow1;
                case Stage.Cut2A:case Stage.Cut2B:return current==Stage.Follow2;
                case Stage.Rise:return current==Stage.ThirdEnd || current==Stage.Drop;
                case Stage.Frenzy:return current==Stage.Breathe;
                case Stage.DodgeBack:return current==Stage.DodgeEnd;
                default:return false;
            }
        }
    }

    // The native nail-art FSM owns control through its end clip. Keep
    // only a plain I edge in that clip, never a pending directional art.
    internal struct ArtGuardBuffer
    {
        internal bool Pending {get;private set;}
        internal int Id {get;private set;}
        double deadline;
        internal static bool Tail(string state,int closed=0)
        {
            switch(state)
            {
                case "G Slash":case "Stop Move":return closed==30;
                case "Dash Slash":return closed==36;
                case "G Slash End":case "D Slash End":case "Cyclone End":
                case "Cyc Send Msg":case "Regain Control":return true;
                default:return false;
            }
        }
        internal void Arm(double now,int id)
        {
            Pending=true;Id=id;deadline=now+.35;
        }
        internal bool Ready(double now,string state,bool control,int closed=0)
        {
            if(!Pending)return false;
            if(now>deadline || (state!="Inactive" && !Tail(state,closed))){this=default;return false;}
            return state=="Inactive" && control;
        }
    }

    internal sealed partial class Player
    {
        BladeGuardBuffer bladeI;
        void CancelGuardLead()
        {
            if(!bladeI.Pending)return;
            Trace?.LostGuard(bladeI.Id,bladeI.FromTail);
            bladeI=default;
        }
        ArtGuardBuffer recoveryI;
        Slash recoveryNail;
        bool edgeClosed;
        double edgeClosedAt;
        bool SettlingGuard=>Busy?motor.SettlingGuard:
            edgeClosed && BladeGuardBuffer.Settling(Time.fixedTimeAsDouble-edgeClosedAt);
        void ResetRecoveryInput()
        {
            CancelGuardLead();recoveryI=default;recoveryNail=null;edgeClosed=false;
        }
        internal void NativeSlashStep(Slash slash,int step)
        {
            // KIS enables the nail on step 1 and retires it on step 5.
            // The mesh may retire before the controller's attack timer.
            if(step==5 && !edgeClosed && ReferenceEquals(recoveryNail,slash))
            {edgeClosed=true;edgeClosedAt=Time.fixedTimeAsDouble;}
        }
        string ArtState=>nailArts && nailArts.isActiveAndEnabled?nailArts.ActiveStateName:null;
        bool InNativeRecovery()=>edgeClosed || ArtGuardBuffer.Tail(ArtState,view.ClosedArt) || recoveryI.Pending;
        internal void ObserveRecoveryInput()
        {
            var s=hero.cState;
            if(edgeClosed && (Lost(s) || Busy || s.dashing || s.backDashing || s.casting ||
               s.focusing || s.swimming || hero.controlReqlinquished || (!s.attacking && canAttack(hero) && !bladeI.Native)))
                edgeClosed=false;
            if(bladeI.Pending || recoveryI.Pending || (Input.GetKeyDown(KeyCode.I) && ArtGuardBuffer.Tail(ArtState,view.ClosedArt)))
                GuardKey();
        }
        bool GuardBody(State s)=>!Lost(s) && !s.isPaused && hero.acceptingInput && !hero.controlReqlinquished &&
             !s.casting && !s.focusing && !s.spellQuake && !s.swimming && !s.inAcid &&
             !hero.inAcid && !s.dashing && !s.backDashing && !s.superDashing && !s.shadowDashing &&
             rb && rb.simulated && ArtState=="Inactive";
        bool BeginRecoveryGuard(State s,bool fromArt)
        {
            if(!wired || SettlingGuard || !GuardBody(s) || s.nailCharging || Choosing || s.wallJumping || hero.wallLocked ||
               Returning || hero.hero_state==ActorStates.no_input || hero.hero_state==ActorStates.hard_landing ||
               hero.hero_state==ActorStates.dash_landing)return false;

            // Bypass only the outgoing swing's own attack timer. Never
            // shorten the global attack cooldown or grant a movement cancel.
            bool tail=Busy?motor.InRecovery && (active==null || active.blade==Blade.Off):edgeClosed;
            if(!tail && !fromArt && guard!=GuardPose.Recover)
                return MayGuard(s) && !s.recoilingLeft && !s.recoilingRight && canAttack(hero);
            if(!tail && (Busy || s.attacking))return false;
            if(s.wallSliding && (!tail || !LeaveWall(s)))return false;
            if(s.recoilingLeft || s.recoilingRight)clearPush(hero);
            if(Busy)
            {
                if(motor.DropInputLock)
                    waitForRelease=GameManager.UnsafeInstance.inputHandler.inputActions.Attack.IsPressed || JHeld;
                End(false,true,"to_parry",rb.linearVelocity.x);
            }
            else if(edgeClosed)
            {
                if(s.attacking)cancel(hero);
                ResetInk();
            }
            ResetRecoveryInput();
            if(fromArt)view.ClearArt();
            return MayGuard(s);
        }
    }
}
