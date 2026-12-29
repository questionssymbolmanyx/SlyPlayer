using System;
using HutongGames.PlayMaker.Actions;
using HarmonyLib;
using UnityEngine;
using H=Knight.HeroController;
using Direction=GlobalEnums.AttackDirection;

namespace GodhomeSage
{
    internal sealed partial class HitShape
    {
        // This shape belongs to one borrowed nail. Only a confirmed Rise
        // hit on that same nail can influence its linked fourth swing.
        static class RecentHit
        {
            internal static readonly System.Reflection.FieldInfo Evasion=AccessTools.Field(typeof(HealthManager),"evasionByHitRemaining");
        }
        HealthManager thirdReceiver,thirdPool;
        double thirdContactAt;
        int thirdHP;
        internal static float ObserveEvasion(HealthManager receiver)
        {
            try{return receiver && RecentHit.Evasion?.GetValue(receiver) is float remaining?System.Math.Max(0,remaining):-1;}
            catch(System.Exception){return -1;}
        }
        internal int ThirdUid=>thirdPool?thirdPool.GetInstanceID():0;
        internal void ThirdContact(HealthManager receiver,HealthManager pool)
        {
            thirdReceiver=receiver;thirdPool=pool;thirdHP=pool.hp;thirdContactAt=Time.fixedTimeAsDouble;
        }
        internal bool ThirdStillValid(out HealthManager receiver,double limit)
        {
            receiver=thirdReceiver;
            return receiver && thirdPool && receiver.isActiveAndEnabled && thirdPool.isActiveAndEnabled &&
                !receiver.isDead && !thirdPool.isDead && thirdPool.hp>0 && thirdPool.hp==thirdHP &&
                (receiver.SendDamageTo?receiver.SendDamageTo:receiver)==thirdPool &&
                Time.fixedTimeAsDouble-thirdContactAt<=limit;
        }
        internal float RecentEvasion(out HealthManager receiver)
        {
            if(!ThirdStillValid(out receiver,.24))return 0;
            // Hit checks this receiver, not necessarily the forwarded HP pool.
            // Read only. Blocks, invincibility, and damage remain native.
            return RecentHit.Evasion?.GetValue(receiver) is float seconds && seconds>0 && seconds<=.201f?seconds:0;
        }
        // S2 and the riposte both bend back in toward Sly. A convex
        // half-plane test drops legitimate hits at the tips of either arc.
        internal static bool ContainsEdge(Vector2[] points,float x,float y)
        {
            bool inside=false;
            for(int i=0,j=points.Length-1;i<points.Length;j=i++)
            {
                var a=points[j];var b=points[i];
                if((a.y>y)!=(b.y>y) && x<(b.x-a.x)*(y-a.y)/(b.y-a.y)+a.x)
                    inside=!inside;
            }
            return inside;
        }
        internal static bool InFourthBlade(Vector2 offset,int facing,float scale)
            =>ContainsEdge(Tuning.S2,-facing*offset.x/scale,offset.y/scale);
    }

    public sealed partial class Plugin
    {
        void InstallCycloneChoice()
        {
            hooks.Patch(AccessTools.DeclaredMethod(typeof(ListenForDown),"CheckForInput"),prefix:Patch(nameof(DownRelease)));
            hooks.Patch(AccessTools.Method(typeof(ListenForUp),"CheckForInput"),prefix:Patch(nameof(UpRelease)));
        }
        // Only the chosen Sly's Nail Arts decision belongs here. Leave
        // every other Down listener, spell cast and downward nail alone.
        static bool DownRelease(ListenForDown __instance)
        {
            var p=instance?.player;
            if(p==null || !instance.selected || __instance.isPressed?.Name!="CYCLONE" ||
                __instance.State?.Name!="Move Choice" || !p.IsOurChoice(__instance))return true;
            var g=GameManager.UnsafeInstance;
            var a=g && g.inputHandler?g.inputHandler.inputActions:null;
            bool down=a!=null?(a.Down.IsPressed || a.MoveVector.Vector.y<-.45f):p.hero.vertical_input<-.45f;
            if(down)
            {
                // An explicit Down overrides the 55 ms Up release grace.
                // Follow the existing great-slash unlock and recoil route.
                p.cycloneChoiceFrame=-1;
                __instance.Fsm.Event("GREAT SLASH");
            }
            return false;
        }
        // Handle direction and attack released in the same input sample.
        // Retain the original Has Cyclone? and all of the KIS art checks.
        static bool UpRelease(ListenForUp __instance)
        {
            var p=instance?.player;
            if(p==null || p.cycloneChoiceFrame!=Time.frameCount || !instance.selected ||
                __instance.isPressed?.Name!="CYCLONE" || __instance.State?.Name!="Move Choice" ||
                !p.IsOurChoice(__instance))return true;
            p.cycloneChoiceFrame=-1;
            __instance.Fsm.Event(__instance.isPressed);
            return false;
        }
    }

    internal sealed partial class Player
    {
        static readonly AccessTools.FieldRef<H,bool> nativeCyclone=AccessTools.FieldRefAccess<H,bool>("nailArt_cyclone");
        PlayMakerFSM nailArts;
        internal int cycloneChoiceFrame=-1;
        double upHeldAt=-1;
        internal bool IsOurChoice(HutongGames.PlayMaker.FsmStateAction input)
        {
            var f=Arts();
            return f && f.isActiveAndEnabled && input.Fsm==f.Fsm && input.Fsm.ActiveState==input.State;
        }
        bool pendingAirDrop;
        // A new J can use the normal air, ground or flight route after the last pulse.
        bool FreeSpinAttack()
        {
            if(dropQueued || !motor.CanReattack)return false;
            End(false,true,"free_attack",rb.linearVelocity.x);
            return true;
        }
        bool lifting,dropQueued,endForAirDrop;
        double linkUntil=-1;

        float FourthCooldown(Vector2 center)
        {
            if(active==null || active.FallHits(active.ThirdUid)>0)return 0;
            float remaining=active.RecentEvasion(out var receiver);
            if(remaining<=0)return 0;
            float scale=active.GroundScale;
            int n=World.OverlapCircle(center,5f*scale,enemies,nearby);
            bool overlap=false;
            for(int i=0;i<n;i++)
            {
                var c=nearby[i];nearby[i]=null;
                if(overlap || !c || c.GetComponentInParent<HealthManager>()!=receiver)continue;
                overlap=FourthInside(c,center,scale,motor.face);
            }
            return overlap?remaining:0;
        }

        void ResetLink()
        {
            CancelGuardLead();
            if(dropQueued)Trace?.LostDrop();
            ResetSpinMotion();pendingAirDrop=false;dropQueued=endForAirDrop=false;
            cycloneChoiceFrame=-1;linkUntil=-1;
        }
        void ConsumeFollow()
        {
            bufferedAttack(hero)=false;
            chargeTimer(hero)=0;
            StopChoice("cancel");ClearCombo();
        }
        // S+I during an active spin may request a dive after the last hit.
        bool QueueDrop()
        {
            if(active==null || !motor.HoldForSpin)return false;
            if(!dropQueued)
            {
                CancelGuardLead();
                Trace?.Link(motor.skill==Skill.Third?"Third":"Rage");
                ConsumeFollow();dropQueued=true;
            }
            return true;
        }
        // The last pulse already closed. Identify the source before
        // StartDrop replaces it, even when Rise ended directly in Drop.
        internal bool PayChainDrop(out bool fourth)
        {
            fourth=motor.skill==Skill.Third;
            if(!fourth)return SpendI("ChainPlunge");
            Trace?.FreeFourth();
            return true;
        }
        bool ChainDrop(Sensors f)
        {
            if(!PayChainDrop(out bool fourth))
            {
                dropQueued=false;
                Trace?.LostDrop();
                return false;
            }
            if(motor.Stationary)FinishManualSaw();
            dropQueued=false;
            Trace?.Finish("end","to_plunge");
            active.Set(Blade.Off,motor.face);
            if(fourth && motor.Responsive)active.FourthGuide.Begin(motor.face,f.axisX);
            ClearAim();ClearCombo();
            // Keep the captured gravity and original slash owner until
            // the entire move finishes. Do not relaunch from crouch.
            StopAscent();motor.StartDrop(motor.face,f,fourth);
            Trace?.BeginLink(f);
            return true;
        }
        PlayMakerFSM Arts()
        {
            if(!nailArts)nailArts=FSMUtility.LocateFSM(hero.gameObject,"Nail Arts");
            return nailArts;
        }
        static bool Rotating(string name)=>name=="Cyclone Spin" || name=="Cyclone Extend";
        static bool RecoveringCyclone(string name)=>name=="Cyclone End" || name=="Cyc Send Msg";
        // Evaluate before the normal input lock. KIS owns the character
        // while its nail-art FSM is spinning and returning control.
        bool CycloneInput(bool pressed,bool cancelInput,bool art)
        {
            double now=Time.timeAsDouble;
            var s=hero.cState;
            if(cancelInput || s.swimming || s.inAcid || s.casting || s.focusing || s.dashing || s.backDashing || s.superDashing)
            {ResetLink();return false;}
            bool native=nativeCyclone(hero);
            if(!native && !pressed && now>linkUntil)return false;
            var fsm=Arts();
            string state=fsm && fsm.isActiveAndEnabled?fsm.ActiveStateName:null;
            bool spinning=Rotating(state) || state=="Cyclone Start" || state=="Hover Start";
            bool during=spinning || RecoveringCyclone(state);
            if(!during && state!="Inactive" && state!="Regain Control"){ResetLink();return false;}
            // First tap still goes to Nail Arts. Gale Wheel filters BUTTON DOWN
            // after that, so listen for the second edge during either spin state.
            if(pressed && !art && Rotating(state) && now>linkUntil)ExtendCyclone(now);
            if(pressed && art && Rotating(state) && now>linkUntil)
            {
                ConsumeFollow();
                Trace?.Link("Cyclone");
                linkUntil=now+.65;endForAirDrop=true;
            }
            if(now>linkUntil)return false;
            bufferedAttack(hero)=false;
            chargeTimer(hero)=0;
            if(during)
            {
                // Let the art disable both hitboxes, finish its end animation
                // and return input itself. Never force a PlayMaker state.
                if(endForAirDrop && Rotating(state)){endForAirDrop=false;fsm.SendEvent("END");}
                return true;
            }
            if(!hero.acceptingInput || hero.controlReqlinquished || !canAttack(hero))return true;
            if(!CanUseI("Plunge")){ResetLink();return false;}
            return PlungeAttack();
        }
        bool PlungeAttack()
        {
            ResetLink();
            pending=Skill.Plunge;pendingAirDrop=true;
            try{attack(hero,Direction.normal);}
            finally{pending=Skill.None;pendingAirDrop=false;}
            return true;
        }
        internal void CycloneStep()
        {
            if(!hero || !hero.isActiveAndEnabled || Busy || Lost(hero.cState) || !rb || !rb.simulated ||
                hero.cState.swimming || hero.cState.inAcid || hero.cState.dashing || hero.cState.backDashing)
            {ResetSpinMotion();return;}
            var s=hero.cState;
            bool started=nativeCyclone(hero);
            if(!driving && !started && !s.nailCharging){ease.Reset();return;}
            var g=GameManager.UnsafeInstance;
            if(!g || g.isPaused || s.isPaused || g.inputHandler==null || g.inputHandler.inputActions==null ||
               !Application.isFocused || !g.HasFinishedEnteringScene || g.IsInSceneTransition || g.IsLoadingSceneTransition ||
               g.RespawningHero || g.GameState!=GlobalEnums.GameState.PLAYING || g.playerData==null ||
               g.playerData.isInventoryOpen || InGameCutsceneInfo.IsInCutscene){ResetSpinMotion();return;}
            var a=g.inputHandler.inputActions;
            Vector2 axis=a.MoveVector.Vector;
            if(!started)
            {
                if(driving)FinishSpinMotion();
                PredictCyclone(a.Attack.IsPressed,axis.y,Time.fixedDeltaTime);
                return;
            }
            var fsm=Arts();
            string state=fsm && fsm.isActiveAndEnabled?fsm.ActiveStateName:"";
            if(state=="Cyclone Start" || state=="Hover Start"){StartHover();return;}
            if(!Rotating(state)){FinishSpinMotion();return;}
            DriveCyclone(axis,Time.fixedDeltaTime);
        }

        bool driving;
        Vector2 spinSpeed;
        void ResetSpinMotion()
        {
            driving=lifting=false;spinSpeed=Vector2.zero;ease.Reset();
        }
        void FinishSpinMotion()
        {
            if(lifting)
            {
                var v=rb.linearVelocity;
                if(v.y>0 && v.y<=FeelOptions.CycSpeed+.1f && !hero.cState.jumping && !hero.cState.doubleJumping)
                    rb.linearVelocity=new Vector2(v.x,0);
            }
            ResetSpinMotion();
        }

        // KIS rewrites x to +/-6 before each FixedUpdate. Keep our own
        // commanded velocity through Spin <-> Extend. Acceleration and the
        // vector limit come from GG_Sly / Cycloning / ChaseObjectV2.
        internal void DriveCyclone(Vector2 axis,float dt)
        {
            if(dt<=0 || dt>.15f)return;
            Vector2 before=rb.linearVelocity;
            bool up=axis.y>.45f;
            bool liftPressed=up && !lifting;
            if(!driving)spinSpeed=new Vector2(before.x,0);
            float gravityStep=Physics2D.gravity.y*rb.gravityScale*dt;
            spinSpeed=CycloneEase.Drive(spinSpeed,axis,dt);
            var v=spinSpeed;
            var b=box.bounds;
            if(up)
            {
                if(ease.Active)v.y=ease.Rise(Mathf.Clamp(before.y,-CycloneEase.FallLimit,0),
                    v.y,motor.Span(Stage.CycReady),dt);
                bool roof=Surface(b.center,new Vector2(b.size.x*.8f,.04f),Vector2.up,
                    b.extents.y+.06f+FeelOptions.CycSpeed*dt);
                if(roof){v.y=spinSpeed.y=0;ease.Reset();}
                hero.ResetHardLandingTimer();
            }
            else
            {
                ease.Reset();
                // Release the lift immediately. Keep the native falling
                // behaviour while respecting the diagonal speed limit.
                float fall=before.y+gravityStep;
                if(lifting && before.y>0)fall=gravityStep;
                v.y=Mathf.Clamp(fall,-FeelOptions.CycSpeed,0);
            }
            if(Mathf.Abs(v.x)>.01f && Surface(b.center,new Vector2(.04f,b.size.y*.72f),
                v.x>0?Vector2.right:Vector2.left,b.extents.x+.04f+Mathf.Abs(v.x)*dt))
                v.x=spinSpeed.x=0;
            v=Vector2.ClampMagnitude(v,FeelOptions.CycSpeed);
            // Unity applies gravity after this callback. Compensate only
            // this step, without changing the player's gravityScale.
            rb.linearVelocity=new Vector2(v.x,v.y-gravityStep);
            if(liftPressed)Trace?.CycloneMotion("lift",0,before,v);
            driving=true;lifting=up;
        }
    }
}
