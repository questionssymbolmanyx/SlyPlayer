using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using H=Knight.HeroController;
using Slash=Knight.NailSlash;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    internal sealed partial class Player
    {
        // Only an actual edge spends a hand. Landing between short hops,
        // charging and cancelling the preparation do not change the order.
        bool airBackhand,sideBackhand,sideWall,sideShaped,airStroke;
        LateralBlade lateral;
        NativeShapes.WaterStroke waterStroke;
        float sideTip;
        Slash sideNail;
        int sideStep;
        float sideClosed,sideVy,sideBudget,sideEased;
        Vector2 sideStart;
        const float AirSettle=.100f;

        bool FreeSide(State s)=>!Busy && !Interrupted(s) && s.attacking && !s.isPaused &&
            !s.onGround && !s.wallJumping && !hero.wallLocked && !s.spellQuake &&
            !hero.inAcid && hero.acceptingInput && rb && rb.simulated;

        bool AirSteering(State s)=>move==Strike.Air && FreeSide(s) &&
            !s.wallSliding && !s.recoilingLeft && !s.recoilingRight;

        // BackOnGround cancels the downward nail but leaves the airborne
        // horizontal attack flag up until its regular timeout. After its
        // recovery, return the walking animation and speed together.
        bool AirLanding(State s)=>airStroke && sideClosed>=0 && s.attacking &&
            s.onGround && !sideNail && !masked && !Busy && Time.time-sideClosed>=.065f;

        void OpenSide(Slash slash,State s)
        {
            sideNail=slash;sideStep=-1;sideClosed=-1f;
            sideStart=rb.position;sideVy=rb.linearVelocity.y;
            sideWall=move==Strike.Wall;
            airStroke=!sideWall && !s.swimming && !hero.inAcid && !s.inAcid;
            bool wet=!airStroke && !sideWall;
            sideBackhand=wet?slash==hero.alternateSlash:airStroke && airBackhand;
            // The air alternator resets in water. Use the actual KIS nail
            // for the visible hand and for both colliders of a water cut.
            if(wet && InkEnabled)
            {
                swing=MotionTable.SlashFor(Strike.Air,sideBackhand);
                waterStroke=new NativeShapes.WaterStroke(((Component)hero).transform,
                    slash,sideBackhand,view.PivotY,reach);
            }
            sideBudget=airStroke?AirSettle:0f;sideEased=0f;
            lateral=airStroke || sideWall?
                new LateralBlade(slash,sideWall,view.PivotY,reach):null;
            sideShaped=lateral!=null && lateral.Ready;
            sideTip=sideShaped?lateral.tip:0f;
            if(sideWall && s.wallSliding && FreeSide(s) && !s.onConveyorV && sideVy<0f)
            {
                // Hornet's default crest brakes once. KIS still handles
                // wall contact, slide acceleration, jump and detachment.
                rb.linearVelocity=new Vector2(rb.linearVelocity.x,Mathf.Max(sideVy*.5f,-5f));
            }
            if(InkEnabled)
            {
                var audio=slash.GetComponent<AudioSource>();
                if(audio)audio.Stop();
                view.Sound(sideBackhand?1:0,settings.SoundVolume.Value,
                    sideBackhand?Tuning.BackslashPitch:Tuning.SlashPitch);
            }
            LogSide("start");
        }
        void LogSide(string why)
        {
            Trace?.Side(why,sideWall,sideBackhand,sideStep,sideStart,sideVy,sideEased,reach,
                waterStroke?.Tip??sideTip,waterStroke!=null);
        }
        void EndSideEdge()
        {
            if(sideClosed>=0f)return;
            LogSide("close");
            sideClosed=Time.time;sideBudget=0;
        }
        void CloseSide()
        {
            if(ReferenceEquals(sideNail,null))return;
            try{EndSideEdge();}
            finally
            {
                sideNail=null;
                var old=lateral;lateral=null;
                var wet=waterStroke;waterStroke=null;
                try{old?.Dispose();}finally{wet?.Dispose();}
            }
        }
        void CancelSide()
        {
            // ResetAttacksDash clears attacking before disabling the nail.
            // Retain the actual slash past step 5 until mesh retirement.
            // Its CancelAttack postfix calls Release, which also unmasks it.
            if(sideNail)sideNail.CancelAttack();
            CloseSide();
        }
        internal void SideStep(Slash slash,int step)
        {
            if(!ReferenceEquals(sideNail,slash) || sideClosed>=0f)return;
            sideStep=step;
            lateral?.Step(step);
            if(waterStroke!=null && step>=1 && step<=4)
            {
                var motion=sideBackhand?Motion.AirReturn:Motion.AirCut;
                waterStroke.Step(step,lib.motions[(int)motion].At(SideSample(step)));
            }
            if(step==1)
            {
                if(airStroke)airBackhand=!sideBackhand;
                LogSide("edge");
            }
            if(step==5)EndSideEdge();
        }
        void SidePhysics()
        {
            if(sideBudget<=0 || Time.timeScale<.01f)return;
            var s=hero.cState;
            if(s!=null && s.isPaused)return;
            if(!sideNail || !sideNail.isActiveAndEnabled || !AirSteering(s) ||
               s.bouncing || s.shroomBouncing || s.onConveyorV)
            {sideBudget=0;return;}
            float dt=Mathf.Min(sideBudget,Time.fixedDeltaTime);
            if(dt<=0)return;
            sideBudget-=dt;
            var v=rb.linearVelocity;
            if(s.jumping || s.doubleJumping || v.y>=0)return;
            // Stop only descent for the launch and four cutting steps.
            // Gravity stays enabled; never restore a stored fall on release.
            rb.linearVelocity=new Vector2(v.x,0f);
            sideEased+=dt;
        }
        bool PreviewSide(State s,Color tint)
        {
            if(!InkEnabled || choice.Ground || s.onGround || s.wallJumping || hero.wallLocked ||
               s.swimming || s.inAcid || hero.inAcid || s.superDashing || s.spellQuake)return false;
            if(s.wallSliding)view.DrawMotion(Motion.WallCut,0,tint,1f,null);
            else view.AirReady(airBackhand,choice.Elapsed,tint);
            current=-1;
            return true;
        }
        static float SideSample(int step)=>step==1?.025f:step==2?.055f:step==3?.085f:.125f;
        bool DrawSide(State s,float now,Color tint)
        {
            bool wall=swing==Motion.WallCut;
            bool live=sideClosed<0f && sideStep>=1 && sideStep<=4;
            float after=Mathf.Max(0,now-sideClosed);
            // WallCut already faces away from the wall. On the return, let
            // the normal slide loop take over from its third support pose.
            if(wall && (!s.wallSliding || (sideClosed>=0f && after>=.155f)))
            {
                CancelSide();
                swing=Motion.None;move=Strike.None;
                if(masked)Unmask();
                return false;
            }
            // First pose, then exactly one of the four weapon exposures per
            // live KIS step. On step 5 skip straight to the unlit recovery.
            float sample=sideClosed>=0f?.16f+Mathf.Max(0,after):
                !live?0f:SideSample(sideStep);
            bool red=live && bladeAnimator &&
                bladeAnimator.CurrentClip?.name?.EndsWith(" F",StringComparison.Ordinal)==true;
            if(airStroke && sideShaped)
            {
                // After a landing the recovery is free to yield to the stride.
                if(AirLanding(s))
                {
                    swing=Motion.None;move=Strike.None;
                    return false;
                }
                view.AirSwing(sideBackhand,sideStep,sideClosed>=0f?after:-1f,
                    reach,tint,maskedRenderer,red);
            }
            else
            {
                float length=wall && sideShaped?reach*LateralBlade.WallExtension:reach;
                view.DrawMotion(swing,sample,tint,GripScale(length,sample),maskedRenderer,red);
            }
            current=InkBase+(int)swing;
            return true;
        }

        // KIS can still report idle/running for a few steps after a bounce.
        // Confirm free space under the feet before correcting that single
        // direction decision. Do not modify hero_state or buffered inputs.
        internal bool ClearForDown()
        {
            var s=hero.cState;
            if(PhaseII || Busy || Choosing || Tapping || pending!=Skill.None ||
               hero.vertical_input>=-.45f || Interrupted(s) || s.onGround || s.isPaused ||
               s.wallSliding || s.wallJumping || hero.wallLocked || hero.inAcid || s.spellQuake ||
               !hero.acceptingInput || !rb || !rb.simulated || !box || !box.enabled)return false;
            var b=box.bounds;
            return World.BoxCast(b.center,new Vector2(b.size.x*.78f,.04f),0,Vector2.down,
                b.extents.y+.055f,chaseSolids,checks)==0;
        }
    }

    public sealed partial class Plugin
    {
        static ActorStates DirectionState(ActorStates state,H h)
        {
            if((state==ActorStates.idle || state==ActorStates.running) &&
               Get(h)?.ClearForDown()==true)return ActorStates.airborne;
            return state;
        }
        // KIS always picks the outward nail while sliding. Make its terrain
        // probe face the same way, even on diagonal wall inputs.
        static float WallDirection(float value,H h)
            =>value!=0f && h.cState?.wallSliding==true && Get(h)!=null?0f:value;

        // Keep KIS Attack and CheckForTerrainThunk in the same branch.
        static IEnumerable<CodeInstruction> DirectionReads(IEnumerable<CodeInstruction> code)
        {
            var field=AccessTools.Field(typeof(H),"hero_state");
            var axis=AccessTools.Field(typeof(H),"vertical_input");
            var read=AccessTools.Method(typeof(Plugin),nameof(DirectionState));
            var wall=AccessTools.Method(typeof(Plugin),nameof(WallDirection));
            foreach(var instruction in code)
            {
                yield return instruction;
                var adjust=instruction.LoadsField(field)?read:instruction.LoadsField(axis)?wall:null;
                if(adjust==null)continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call,adjust);
            }
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void Side(string why,bool wall,bool back,int tick,Vector2 start,float vyIn,float eased,
            float reach,float tip,bool wet)
        {
            if(!Live || p==null || !p.rb || native==null)return;
            var delta=p.rb.position-start;
            var velocity=p.rb.linearVelocity;
            Emit("side_cut",wall?"Wall":wet?"Water":"Air",current,why,
                "hand="+(wall?"wall":back?"backhand":"forehand")+"|tick="+tick+
                "|vx="+Num(velocity.x)+"|vy="+Num(velocity.y)+"|vyIn="+Num(vyIn)+
                "|dx="+Num(delta.x)+"|dy="+Num(delta.y)+"|easeMs="+Num(eased*1000f)+
                "|reach="+Num(reach)+"|tipX="+Num(tip)+"|shape="+(wet?"water":tip<=0?"native":wall?"wall":"air")+
                (!wall && !wet && tip>0?"|halfY="+Num(LateralBlade.AirLightHeight(reach)):""));
        }
    }
}
