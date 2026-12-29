using System;
using UnityEngine;
using GlobalEnums;
using KIS.Utils;

namespace GodhomeSage
{
    internal enum GreatReturn { None, Requested, Swing, Recovery }

    // Only a new, still-held attack crossing a *completed* riposte can
    // reach PressChoice. Never store a released tap or inject a slash here.
    internal struct CounterPress
    {
        internal const double Lead=.110,Wait=.050;
        internal bool Active,Finished;
        internal int Frame,Id;
        internal double Start,End;
        internal static bool Plain(bool normal,bool grounded,bool conflict,bool drop,float axis,float native)
            =>normal && grounded && !conflict && !drop && Math.Abs(axis)<=.2f && Math.Abs(native)<=.2f;
        internal void Arm(double now,int frame,int id)
        {
            Active=true;Finished=false;Start=now;Frame=frame;Id=id;
        }
        internal bool Finish(double now,bool held)
        {
            if(!Active || Finished)return false;
            double age=now-Start;
            if(!held || age<=0 || age>Lead+1e-6){this=default;return false;}
            End=now;Finished=true;return true;
        }
        internal bool Take(double now,bool held,bool free)
        {
            if(!Active || !Finished)return false;
            if(!held || now<End || now-End>Wait+1e-6){this=default;return false;}
            if(!free)return false;
            this=default;return true;
        }
    }

    internal sealed partial class Player
    {
        GreatReturn riposte;
        CounterPress counterJ;
        bool counterChoice;
        internal void CancelCounterJ()
        {
            if(counterJ.Active)
                Trace?.CounterInput(counterJ.Id,guardId,"cancel",Time.timeAsDouble-counterJ.Start);
            counterJ=default;
            if(counterChoice)StopChoice("cancel");
        }
        void ObserveCounterJ(bool pressed,bool held,bool conflict,float vertical)
        {
            var s=hero.cState;
            if(!CounterPress.Plain(FastArts,s.onGround,conflict,waitForRelease || motor.DropInputLock ||
                   dropQueued,vertical,hero.vertical_input) ||
               Busy || IsBraced || bladeI.Pending || recoveryI.Pending || pending!=Skill.None ||
               s.wallSliding || s.wallJumping || hero.wallLocked || s.recoilingLeft || s.recoilingRight ||
               s.dashing || s.backDashing || s.superDashing || s.swimming || s.inAcid || hero.inAcid ||
               s.casting || s.focusing || s.attacking || hero.playerData==null || !hero.playerData.hasNailArt)
            {CancelCounterJ();return;}
            int frame=Time.frameCount;
            double now=Time.timeAsDouble;
            if(pressed && (!counterJ.Active || frame!=counterJ.Frame))
            {
                CancelCounterJ();
                if(!held || Choosing || s.nailCharging || bufferedAttack(hero) ||
                   hero.acceptingInput || !hero.controlReqlinquished ||
                   (riposte!=GreatReturn.Swing && riposte!=GreatReturn.Recovery))return;
                Trace?.Poll();
                counterJ.Arm(now,frame,Trace?.Route(CombatTrace.Attack,"parry_j")??0);
            }
            if(!counterJ.Active)return;
            if(!held || Choosing || bufferedAttack(hero))
            {CancelCounterJ();return;}
            if(!counterJ.Finished)return;
            var input=counterJ;
            bool free=!Returning && ArtState=="Inactive" && Time.timeScale>=.01f &&
                hero.acceptingInput && !hero.controlReqlinquished && canAttack(hero);
            if(!counterJ.Take(now,held,free))
            {
                if(!counterJ.Active)Trace?.CounterInput(input.Id,guardId,"timeout",now-input.End);
                return;
            }
            Trace?.CounterInput(input.Id,guardId,"resume",now-input.End);
            // The original edge sets the tap age. Only native gameplay
            // advances nailChargeTimer. No charge time for a locked frame.
            BeginChoice(input.Start,true,RequiredTime);
            choice.StartDraw(now);
            counterChoice=true;
        }
        // Keep the input bridge and pre-buffer independent of damage protection.
        internal const double GuardPreload=.100,ControlBridge=.100;
        internal const double GuardGrace=.180,RepeatDelay=.060;
        internal static bool RepeatWaiting(double age)=>age+.000001<RepeatDelay;
        internal static bool RepeatExpired(double age)=>age+.000001>=RepeatDelay+RepeatDuration;
        internal static bool GuardProtected(double age)=>age<GuardGrace;
        internal static bool ValidRepeatTap(double age)=>age>=0 && age<=GuardPreload+1e-6;
        bool guardHeld,watchGuard,tapArmed,shieldLogged;
        int bufferId;
        double pressedAt=-1;
        int finishedFrame=-1,chainNumber,guardAbsorbed;
        double finishedAt=-1;
        bool Returning=>riposte!=GreatReturn.None;
        bool ReturnSeam=>finishedFrame==Time.frameCount;
        bool GuardTail=>finishedAt>=0 && GuardProtected(Time.timeAsDouble-finishedAt);
        bool BetweenCounters=>finishedFrame>=0 && RepeatWaiting(Time.timeAsDouble-finishedAt);
        bool RewardActive=>guard==GuardPose.Contact || ReturnSeam || GuardTail ||
            (Returning && nailArts && nailArts.isActiveAndEnabled && InReturnState(nailArts.ActiveStateName));

        // The duration is controlled by the actual art and the end animation.
        // Moving into any unrelated art must never inherit its protection.
        static bool InReturnState(string state)
        {
            switch(state)
            {
                case "Take Control":case "Move Choice":case "Flash 2":case "Facing?":
                case "Left":case "Right":case "G Slash":case "Stop Move":
                case "G Slash End":case "Regain Control":return true;
                default:return false;
            }
        }
        // KIS routes PARRIED into Blocker Hit, starting a zero-damage
        // recoil. Intercept only the response to this hero's active parry.
        // The shared FSM retains only itself, never a detached Player.
        const string HandledParry="SLY PARRY HANDLED";
        void BindParryProxy()
        {
            var proxy=hero.proxyFSM;
            if(!proxy)proxy=FSMUtility.LocateFSM(hero.gameObject,"ProxyFSM");
            if(!proxy)return;
            var fsm=proxy.Fsm;
            var state=fsm.GetState("Parried");
            if(state==null || fsm.GetState("Idle")==null || state.Transitions==null ||
               Array.Exists(state.Transitions,t=>t.EventName==HandledParry))return;
            state.AddTransition(HandledParry,"Idle");
            state.InsertCustomAction(()=>{
                var p=Plugin.ActiveRecovery(Knight.HeroController.UnsafeInstance);
                if(p==null || !p.hero || !p.hero.proxyFSM || p.hero.proxyFSM.Fsm!=fsm ||
                   !p.RewardActive || !p.GuardScene() || Lost(p.hero.cState))return;
                p.Trace?.GuardCycle(p.guardId,"proxy",p.chainNumber,0,
                    (Time.timeAsDouble-p.guardPhaseAt)*1000,p.guardHeld);
                fsm.Event(HandledParry);
            },0);
        }
        void EndReturnSwing()
        {
            if(riposte==GreatReturn.Swing)riposte=GreatReturn.Recovery;
        }
        void AbortReturn()
        {
            recoveryI=default;
            if(Returning || watchGuard)ResetGuard();
        }
        // PlayMaker enters Inactive on both cancellation and completion.
        // Only the path through G Slash End can earn a repeat. Do not call
        // SetState or scan colliders from within a PlayMaker transition.
        void FinishReturn()
        {
            if(!Returning)return;
            if(riposte!=GreatReturn.Recovery || Lost(hero.cState) || !GuardScene())
            {ResetGuard();return;}
            ObserveGuardHold();
            finishedFrame=Time.frameCount;finishedAt=Time.timeAsDouble;
            if(counterJ.Active)
            {
                var input=counterJ;
                bool crossed=counterJ.Finish(finishedAt,
                    GameManager.UnsafeInstance.inputHandler?.inputActions?.Attack.IsPressed==true);
                Trace?.CounterInput(input.Id,guardId,crossed?"cross":"outside",finishedAt-input.Start);
            }
            shieldLogged=false;
            double age=pressedAt<0?-1:Math.Max(0,finishedAt-pressedAt);
            tapArmed=ValidRepeatTap(age);
            watchGuard=guardHeld || tapArmed;
            if(watchGuard || pressedAt>=0)
                NoteBuffer(tapArmed?"armed":guardHeld?"hold":"expired",age);
            sampledAt=-1;
            Trace?.GuardCycle(guardId,"finish",chainNumber,guardAbsorbed,
                (finishedAt-guardPhaseAt)*1000,guardHeld);
            riposte=GreatReturn.None;rival=null;
        }
        void NoteBuffer(string why,double age)
        {
            Trace?.GuardBuffer(guardId,why,chainNumber,bufferId,age*1000,guardHeld);
        }
        void ClearGuardTap()
        {
            watchGuard=tapArmed=false;pressedAt=-1;bufferId=0;
        }
        void StopGuardHold()
        {
            guardHeld=false;ClearGuardTap();
        }
        // Capture once even if native control is locked. Measure the last
        // edge against the real exit from recovery, never an estimated clip
        // duration (hitstop, frame rate and the travel time all vary).
        internal void ObserveGuardHold()
        {
            bool successful=Returning || guard==GuardPose.Contact;
            if(!successful && guard!=GuardPose.Ready && !guardHeld && !watchGuard && !GuardTail &&
               !counterJ.Active && !counterChoice)return;
            if(!Application.isFocused || Lost(hero.cState) || hero.cState.isPaused || !GuardScene())
            {CancelCounterJ();StopGuardHold();return;}
            var a=GameManager.UnsafeInstance.inputHandler?.inputActions;
            if(a==null){CancelCounterJ();StopGuardHold();return;}
            bool i=Input.GetKeyDown(KeyCode.I);
            bool down=guardFrame!=Time.frameCount && i;
            bool other=a.Jump.WasPressed || a.Dash.WasPressed ||
                Pressed(settings.PhaseKey.Value) || Pressed(settings.EvadeKey.Value);
            if((Returning && a.Attack.WasPressed) || counterJ.Active || counterChoice)
                ObserveCounterJ(a.Attack.WasPressed,a.Attack.IsPressed,
                    other || i || (JDown && !a.Attack.WasPressed),a.MoveVector.Vector.y);
            if(other || a.Attack.WasPressed || JDown || (down && IDirection(true,a.MoveVector.Vector.y)!=0))
            {StopGuardHold();return;}
            if(down)
            {
                if(guard==GuardPose.Ready)
                {
                    // A re-press while braced can become a hold, but never
                    // restarts the stance or grants a second contact.
                    guardFrame=Time.frameCount;guardHeld=Input.GetKey(KeyCode.I);
                    return;
                }
                var s=hero.cState;
                // A press just after the counter ends must not bypass the
                // repeat delay by starting a separate manual stance.
                bool idleTail=!successful && GuardTail && !IsBraced && !Busy && !Choosing && !s.nailCharging &&
                    !s.dashing && !s.backDashing && !s.attacking && !s.casting && !s.focusing &&
                    !s.swimming && !s.inAcid && !hero.inAcid;
                bool defer=idleTail && BetweenCounters;
                bool bridge=idleTail && !defer && Time.timeAsDouble-finishedAt<ControlBridge &&
                    (!hero.acceptingInput || hero.controlReqlinquished || !canAttack(hero));
                if(!successful && !bridge && !defer)return; // allow a new manual stance
                guardFrame=Time.frameCount;pressedAt=Time.timeAsDouble;
                Trace?.Poll();
                bufferId=Trace?.Route(CombatTrace.Art,"parry_buffer")??0;
                guardHeld=Input.GetKey(KeyCode.I);
                if(bridge || defer)
                {
                    watchGuard=tapArmed=true;
                    NoteBuffer(defer?"defer":"bridge",Time.timeAsDouble-finishedAt);
                }
                else NoteBuffer("press",0);
            }
            if(!Input.GetKey(KeyCode.I) || Input.GetKeyUp(KeyCode.I))
            {
                guardHeld=false;
                if(!tapArmed)watchGuard=false;
            }
        }
        bool CanRepeatGuard()
        {
            if(!watchGuard)return false;
            ObserveGuardHold();
            if(!watchGuard || ReturnSeam)return false;
            var s=hero.cState;
            double elapsed=Time.timeAsDouble-finishedAt;
            // During the protected interval do not consume a stored I or
            // remember a passing hit. Probe for a live attack after it opens.
            if(RepeatWaiting(elapsed))return false;
            if(RepeatExpired(elapsed))
            {NoteBuffer("timeout",elapsed);StopGuardHold();return false;}
            // Regain Control and Inactive can run in separate engine ticks.
            // Keep the input, but don't counter until normal control returns.
            if((!hero.acceptingInput || hero.controlReqlinquished) && elapsed<ControlBridge)return false;
            if(!MayGuard(s) || s.nailCharging || Choosing || s.wallJumping || hero.wallLocked ||
               s.recoilingLeft || s.recoilingRight)
            {StopGuardHold();return false;}
            return true;
        }
        void ProbeRepeat()
        {
            if(watchGuard && CanRepeatGuard())SampleGuard();
        }
        bool AbsorbGuardHit()
        {
            // Multiple enemy callbacks in one physics step never queue
            // extra attacks. Each new counter needs a fresh, live contact.
            if(guard==GuardPose.Contact || Returning)guardAbsorbed++;
            else if(GuardTail && !shieldLogged)
            {
                shieldLogged=true;
                NoteBuffer("shield",Time.timeAsDouble-finishedAt);
            }
            return true;
        }
        internal bool GuardDelayedHit(GameObject sender,int kind)
        {
            if(!RewardActive || !GuardScene() || Lost(hero.cState))return false;
            // 4096 is the KIS quick hit path. It can arrive without a GO
            // after the initial contact. Never start a parry from it.
            if(kind!=4096 && kind!=(int)HazardType.ENEMY && kind!=(int)HazardType.EXPLOSION)return false;
            if(sender && !sender.transform.IsChildOf(hero.transform) &&
               GuardExclusion(sender,kind==4096?(int)HazardType.ENEMY:kind,out _)!=null)return false;
            return AbsorbGuardHit();
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void CounterInput(int id,int guard,string why,double elapsed)
        {
            if(!Live || id==0)return;
            // Restore the original ID only for the same held button.
            if(why=="resume" && press[Attack]==id && attackId==id && waiting[Attack]==0)
            {waiting[Attack]=id;buffered[Attack]=false;}
            Emit("parry_j","attack",id,why,"guard="+guard+"|ms="+Num(elapsed*1000));
        }
        internal void GuardBuffer(int id,string why,int cycle,int input,double ms,bool held)
        {
            if(Live)Emit("parry_buffer","Parry",id,why,"cycle="+cycle+"|key="+input+
                "|held="+(held?1:0)+"|ms="+Num(Math.Max(0,ms)));
        }
        internal void GuardCycle(int id,string reason,int cycle,int blocked,double ms,bool held)
        {
            if(!Live)return;
            Emit("parry_chain","Parry",id,reason,"cycle="+cycle+"|held="+(held?1:0)+
                "|callbacks="+blocked+"|ms="+Num(Math.Max(0,ms)));
        }
    }
}
