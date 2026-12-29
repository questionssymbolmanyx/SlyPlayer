using System;
using UnityEngine;
using H=Knight.HeroController;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    // Applied after KIS has run Move (which resets x on every physics
    // tick). Only attenuate excess speed. Never create motion or lift.
    internal sealed class CycloneEase
    {
        internal static float FallLimit=>FeelOptions.Hover;
        internal bool Active=>elapsed>0;
        float elapsed,retained=1,fallExcess,liftTime,liftFrom;
        internal void Reset(){elapsed=fallExcess=liftTime=0;retained=1;}
        internal static bool NearRelease(float timer,float required,float preparation)
            =>timer>PressChoice.TapLimit && timer+.00001f>=PressChoice.ReleaseAt(required)-preparation;
        internal Vector2 Ease(Vector2 v,float steer,float first,float dt)
        {
            float wait=Math.Min(dt,Math.Max(0,first-elapsed));
            float ratio=(float)(Math.Pow(Tuning.CycWaitDrag,wait/.02f)*
                                Math.Pow(Tuning.CycHoldDrag,(dt-wait)/.02f));
            if(!Active)fallExcess=Math.Max(0,-v.y-FallLimit);
            fallExcess=Math.Min(fallExcess,Math.Max(0,-v.y-FallLimit))*ratio;
            retained*=ratio;elapsed+=dt;
            v.y=Math.Max(v.y,-FallLimit-fallExcess);
            if(steer>0 && Math.Abs(v.x)>steer)
                v.x=Math.Sign(v.x)*(steer+(Math.Abs(v.x)-steer)*retained);
            return v;
        }
        // The stick supplies the direction in place of the boss's target.
        // Releasing an axis gives it back immediately to the native controls.
        internal static Vector2 Drive(Vector2 velocity,Vector2 axis,float dt)
        {
            float x=Math.Abs(axis.x)>.2f?axis.x:0f;
            float y=axis.y>.45f?axis.y:0f;
            if(x==0)velocity.x=0;
            if(y==0)velocity.y=0;
            float len=(float)Math.Sqrt(x*x+y*y);
            if(len==0)return Vector2.zero;
            float target=FeelOptions.CycSpeed/Math.Max(1,len);
            float dx=x*target-velocity.x,dy=y*target-velocity.y;
            float distance=(float)Math.Sqrt(dx*dx+dy*dy);
            float step=Math.Min(1,FeelOptions.CycForce*dt/Math.Max(.00001f,distance));
            return new Vector2(velocity.x+dx*step,velocity.y+dy*step);
        }
        internal float Rise(float from,float speed,float duration,float dt)
        {
            if(!Active)return speed;
            if(liftTime==0)liftFrom=from;
            liftTime+=dt;
            float t=Math.Min(1,liftTime/duration);
            if(t>=1){Reset();return speed;}
            return liftFrom+(speed-liftFrom)*t*t*(3-2*t);
        }
    }

    internal sealed partial class Player
    {
        readonly CycloneEase ease=new CycloneEase();
        static readonly Action<H> stopJump=Bind<Action<H>>("CancelJump");
        static readonly Action<H> stopDouble=Bind<Action<H>>("CancelDoubleJump");
        static readonly Action<H> stopBounce=Bind<Action<H>>("CancelBounce");

        void StopAscent()
        {
            var s=hero.cState;
            if(s.jumping)stopJump(hero);
            if(s.doubleJumping)
            {
                stopDouble(hero);
                if(hero.dJumpWingsPrefab)hero.dJumpWingsPrefab.SetActive(false);
            }
            if(s.bouncing || s.shroomBouncing)stopBounce(hero);
            if(s.wallJumping || hero.wallLocked){s.wallJumping=false;hero.wallLocked=false;}
            // Do not reset doubleJumped or airDashed before actual landing.
            ease.Reset();
        }
        bool AirDrop()
        {
            var s=hero.cState;
            if(s.onGround || Lost(s) || s.isPaused || !hero.acceptingInput || hero.controlReqlinquished ||
               s.dashing || s.backDashing || s.superDashing || s.swimming || hero.inAcid || s.inAcid ||
               s.casting || s.focusing || s.recoilingLeft || s.recoilingRight)return false;
            if(Busy)
            {
                if(active==null || dropQueued || (motor.skill!=Skill.Third && motor.skill!=Skill.Rage))return false;
                if(motor.HoldForSpin)return QueueDrop();
                if(motor.skill!=Skill.Rage || (motor.stage!=Stage.Fly && motor.stage!=Stage.Brake &&
                   motor.stage!=Stage.Bounce))return false;
                Trace?.Link("Flight");
                ConsumeFollow();dropQueued=true;
                return true;
            }
            if(s.nailCharging || Choosing || !canAttack(hero))return false;
            if(s.wallSliding && !LeaveWall(s))return false;
            ConsumeFollow();Trace?.Link("Air");
            return PlungeAttack();
        }
        bool LeaveWall(State s)
        {
            if(!hero.wallslideDustPrefab || hero.wallSlideVibrationPlayer==null)return false;
            bool left=hero.touchingWallL,right=hero.touchingWallR;
            cancelSlide(hero);
            hero.touchingWallL=left;hero.touchingWallR=right;
            return !s.wallSliding;
        }

        // Use the actual charm-adjusted KIS timer and current direction.
        // The player may begin the charge horizontally and add Up later.
        internal bool PredictCyclone(bool held,float axis,float dt)
        {
            var s=hero.cState;
            if(!FastArts || !held || axis<=.45f || !FreeMove(s) || s.onGround || !s.nailCharging ||
               s.bouncing || s.shroomBouncing || s.spellQuake || hero.playerData==null ||
               !hero.playerData.hasNailArt || !hero.playerData.hasCyclone || dt<=0 || dt>.15f)
            {ease.Reset();return false;}
            float wait=motor.Span(Stage.CycLoad),ready=motor.Span(Stage.CycReady);
            float timer=chargeTimer(hero);
            if(!CycloneEase.NearRelease(timer,RequiredTime,wait+ready)){ease.Reset();return false;}
            bool first=!ease.Active;
            Vector2 before=rb.linearVelocity;
            var next=ease.Ease(before,hero.CYCLONE_HORIZONTAL_SPEED,wait,dt);
            rb.linearVelocity=next;
            if(first)Trace?.CycloneMotion("predict",timer,before,next);
            return true;
        }
        void StartHover()
        {
            // RelinquishControlNotVelocity leaves gravity enabled during the
            // 100 ms start animation. Respect the original Hover Start floor.
            if(!ease.Active || hero.cState.onGround)return;
            Vector2 v=rb.linearVelocity;
            if(v.y< -CycloneEase.FallLimit)
                rb.linearVelocity=new Vector2(v.x,-CycloneEase.FallLimit);
        }
    }
}
