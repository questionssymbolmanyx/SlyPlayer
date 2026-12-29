using System;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    public sealed partial class Plugin
    {
        // Read the requested name before KIS maps Challenge Strong to Roar Lock
        // or finishes a missing clip. Do not replace the FSM or its callbacks.
        void InstallChallenge()
        {
            foreach(var t in new[]{typeof(Tk2dPlayAnimation),typeof(Tk2dPlayAnimationV2),
                    typeof(Tk2dPlayAnimationWithEvents),typeof(Tk2dPlayAnimationWithEventsV2),
                    typeof(Tk2dPlayAnimationWithEventsV3),typeof(Tk2dPlayAnimationWait),typeof(Tk2dPlayAnimationWaitV2)})
            {
                try
                {
                    bool wait=t==typeof(Tk2dPlayAnimationWait) || t==typeof(Tk2dPlayAnimationWaitV2);
                    hooks.Patch(AccessTools.DeclaredMethod(t,"OnEnter"),
                        prefix:Patch(wait?nameof(ObserveChallengeWait):nameof(ObserveChallenge)));
                }
                catch(Exception e){Logger.LogWarning("Challenge observer "+t.Name+": "+e.Message);}
            }
        }
        static void ObserveChallenge(FsmStateAction __instance,FsmOwnerDefault ___gameObject,FsmString ___clipName)
            =>RequestedPose(__instance,___gameObject,___clipName);
        static void ObserveChallengeWait(FsmStateAction __instance,FsmOwnerDefault ___Target,FsmString ___ClipName)
            =>RequestedPose(__instance,___Target,___ClipName);
        static void RequestedPose(FsmStateAction action,FsmOwnerDefault target,FsmString name)
        {
            var p=instance?.player;
            if(p==null || !instance.selected || name==null || target==null || !p.hero)return;
            string clip=name.Value;
            if(!Player.ChallengeStart(clip) && !Player.ChallengeEnd(clip) && clip!="Roar Lock")return;
            var actor=action.Fsm?.GetOwnerDefaultTarget(target);
            if(!actor)return;
            if(actor!=p.hero.gameObject)
            {
                var h=global::HeroController.UnsafeInstance;
                if(!h || h.gameObject!=actor)return;
            }
            p.SceneChallenge(clip);
        }
    }

    internal sealed partial class Player
    {
        // These timers are visual only. No hitbox, invulnerability, movement,
        // facing, control flag or event is borrowed from the combat motor.
        int gestureSerial;
        bool challenging,drawn,closing,strongAlias,challengeClip,waitingForStop;
        float gestureAt,returnAt;
        bool hostDone,hostHolding;
        Motion gesturePose,gestureReturn;
        void SelectGesture(string origin)
        {
            source=origin;
            strongAlias=origin=="Challenge Strong" || origin=="TurnToChallengeStrong";
            switch(origin)
            {
                case "Taunt Back":gesturePose=Motion.TauntBack;break;
                case "Taunt Straight Back":gesturePose=Motion.TauntStraight;break;
                case "Taunt Straight Back Q":gesturePose=Motion.TauntQuiet;break;
                case "Taunt Back Up":gesturePose=Motion.TauntUp;break;
                case "Challenge Strong":case "TurnToChallengeStrong":
                    gesturePose=Motion.ChallengeStrong;gestureReturn=Motion.StrongReturn;return;
                case "Challenge Start":
                    gesturePose=Motion.Challenge;gestureReturn=Motion.ChallengeEnd;return;
                default:
                    gesturePose=Motion.Taunt;gestureReturn=Motion.TauntReturn;return;
            }
            gestureReturn=Motion.BackReturn;
        }
        string source;
        internal static bool ChallengeStart(string name)
        {
            switch(name)
            {
                case "Taunt":case "Taunt Rings":case "Taunt Back":case "Taunt Back Up":
                case "Taunt Straight Back":case "Taunt Straight Back Q":
                case "Challenge Start":case "Challenge Strong":case "TurnToChallengeStrong":return true;
                default:return false;
            }
        }
        internal static bool ChallengeEnd(string name)=>name=="Challenge End" || name=="ChallengeStrongToIdle" ||
            name=="Taunt Back End" || name=="Taunt End to Idle";
        internal void PollChallenge()
        {
            var g=GameManager.UnsafeInstance;
            if(!g || !Application.isFocused || g.inputHandler?.inputActions?.Taunt?.WasPressed!=true)return;
            var s=hero.cState;
            if(s==null || s.isPaused || g.isPaused || !GuardScene())return;
            Trace?.Gesture(0,"input","key");
            string why=!InkEnabled?"disabled":Lost(s)?"hurt":!s.onGround?"air":
                Busy || IsBraced || Returning || Choosing || s.attacking || s.casting || s.focusing ||
                s.dashing || s.backDashing || s.superDashing || s.swimming || s.inAcid || s.nailCharging?"busy":
                hero.controlReqlinquished || !hero.acceptingInput || !hero.CanCast() ||
                hero.hero_state==GlobalEnums.ActorStates.hard_landing?"locked":null;
            if(why!=null){Trace?.Gesture(0,"blocked",why);return;}
            BeginGesture("key");
        }
        internal void SceneChallenge(string clip)
        {
            if(!InkEnabled)return;
            if(clip=="Roar Lock"){strongAlias=false;EndGesture("roar");return;}
            if(ChallengeEnd(clip))
            {
                // The host can signal completion in the very same frame when
                // the clip is absent. The visual recovery follows our own clock.
                if(challenging){hostDone=true;Trace?.Gesture(gestureSerial,"host_end",clip);}
                return;
            }
            BeginGesture(clip);
        }
        void BeginGesture(string origin)
        {
            if(challenging)
            {
                if(origin=="key"){Trace?.Gesture(gestureSerial,"repeat",origin);return;}
                // The animator may report only KIS's generic alias. The raw
                // PlayMaker cue (or the player's own key) is more specific.
                if(origin==source || origin=="Challenge Start")return;
                if(source=="key" || source=="Challenge Start")
                {
                    SelectGesture(origin);
                    Trace?.Gesture(gestureSerial,"scene",origin);
                    return;
                }
                // A later scene cue, e.g. Straight Back -> Q, owns its
                // own timeline even if both map to the same Knight clip.
                EndGesture("next_scene");
            }
            SelectGesture(origin);
            challenging=true;hostDone=hostHolding=false;
            drawn=closing=false;gestureAt=Time.time;
            Trace?.Gesture(++gestureSerial,"request",origin);
        }
        void EndGesture(string why)
        {
            if(!challenging)return;
            Trace?.Gesture(gestureSerial,why,source);
            challenging=drawn=closing=waitingForStop=false;
        }
        void CheckGesture(State s,string anim)
        {
            // Suppress only the stale KIS alias, never a real new roar.
            if(anim!="Roar Lock" && !challenging)strongAlias=false;
            waitingForStop=false;
            bool start=ChallengeStart(anim);
            if(InkEnabled && start && !challengeClip)BeginGesture(anim);
            challengeClip=start;
            hostHolding=hero.controlReqlinquished && !hostDone &&
                (anim==source || (start && anim=="Challenge Start") || (strongAlias && anim=="Roar Lock"));
            if(!challenging)return;
            if(!InkEnabled || Lost(s))EndGesture("hurt");
            else if(Busy || IsBraced || Returning || Choosing || s.attacking || s.casting || s.focusing ||
                    s.dashing || s.backDashing || s.shadowDashing || s.superDashing || s.spellQuake || s.nailCharging)
                EndGesture("action");
            else if(source=="key" && (hero.controlReqlinquished || !hero.acceptingInput ||
                    GameManager.UnsafeInstance?.playerData?.isInventoryOpen!=false || InGameCutsceneInfo.IsInCutscene))
                EndGesture("lock");
            else if(s.jumping || s.doubleJumping || s.wallJumping || s.wallSliding || s.swimming || s.inAcid ||
                    (!hero.controlReqlinquished && !s.onGround))
                EndGesture("move");
            else if(anim=="Roar Lock" && !strongAlias)EndGesture("roar");
            else if(IsKnockdown(MotionTable.Named(anim)) || anim=="Recoil" || anim=="Sit" || anim=="Sit Idle")
                EndGesture("other");
            else if(!hero.controlReqlinquished && Mathf.Abs(hero.move_input)>.2f)
            {
                // A direction can be released slightly after Taunt. Keep
                // walking during this grace period, without stopping the actor.
                if(source=="key" && !drawn && Time.time-gestureAt<.09f)waitingForStop=true;
                else EndGesture("move");
            }
        }
        bool DrawChallenge(float now,Color tint)
        {
            if(!challenging || waitingForStop)return false;
            if(!drawn)gestureAt=now;
            float elapsed=Mathf.Max(0,now-gestureAt);
            var seq=lib.motions[(int)gesturePose];
            // Hold only a scene's settling frames while the host actually
            // plays the associated clip. Never replay the cut during a lock.
            if(!closing && elapsed>=seq.Duration && !(seq.loop>=0 && hostHolding))
            {
                closing=true;returnAt=now;
                Trace?.Gesture(gestureSerial,"recover",source,gestureReturn);
            }
            if(closing)
            {
                elapsed=Mathf.Max(0,now-returnAt);
                if(elapsed>=lib.motions[(int)gestureReturn].Duration)
                {EndGesture("complete");return false;}
            }
            Motion which=closing?gestureReturn:gesturePose;
            feet.Reset();current=InkBase+(int)which;
            view.DrawMotion(which,elapsed,tint,1f,null);
            if(!drawn){drawn=true;Trace?.Gesture(gestureSerial,"draw",source,gesturePose);}
            return true;
        }
        static bool IsKnockdown(Motion m)=>m==Motion.Prone || m==Motion.FullyProne || m==Motion.Rise ||
            m==Motion.Recover || m==Motion.GroundWake || m==Motion.RegainFeet;
    }
    internal sealed partial class CombatTrace
    {
        internal void Gesture(int serial,string why,string origin,Motion track=Motion.None)
        {
            if(Live)Emit("gesture","Challenge",serial,why,"source="+origin+(track==Motion.None?"":"|track="+track));
        }
        internal void ProneDraw(Motion m)
        {
            if(Live)Emit("gesture",m.ToString(),0,"draw");
        }
    }
}
