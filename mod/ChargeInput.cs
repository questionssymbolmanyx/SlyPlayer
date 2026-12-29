using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using H=Knight.HeroController;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    // A press is a single decision. Never release a normal slash on the
    // same button-up that PlayMaker uses to fire a charged nail art.
    internal sealed class PressChoice
    {
        internal static float TapLimit=>FeelOptions.Tap;
        internal static float Ratio=>FeelOptions.Charge;
        internal static float Grace=>FeelOptions.Grace;
        internal static float ReleaseAt(float need)=>(float)Math.Round(need-Grace,4);
        internal static float TimeFor(float value)=>(float)Math.Round(value*Ratio,4);
        internal bool Active {get;private set;}
        internal bool Charging,Ready,Released;
        internal bool Ground;
        internal float Elapsed {get;private set;}
        internal float Required;
        double start,drawAt;
        // Locked time counts for tap classification, never as a windup
        // that was invisible under the previous counter's recovery.
        internal void StartDraw(double now){drawAt=Math.Max(0,now-start);}
        internal float DrawAge=>(float)Math.Max(0,Elapsed-drawAt);
        internal void Begin(double now,float duration,bool grounded)
        {
            start=now;drawAt=0;Active=true;Charging=Ready=Released=false;
            Elapsed=0;Required=duration;Ground=grounded;
        }
        internal void Sample(double now)
        {
            if(Active && !Released)Elapsed=(float)Math.Max(0,now-start);
        }
        internal string Decide(float timer)
        {
            if(Ready || timer>=ReleaseAt(Required))return "release";
            return Elapsed<=TapLimit+.00001f?"tap":"short";
        }
        internal void Clear(){Active=Charging=Ready=Released=false;}
    }

    internal sealed partial class Player
    {
        readonly PressChoice choice=new PressChoice();
        static readonly AccessTools.FieldRef<H,float> chargeTimer=AccessTools.FieldRefAccess<H,float>("nailChargeTimer");
        static readonly AccessTools.FieldRef<H,float> fullCharge=AccessTools.FieldRefAccess<H,float>("nailChargeTime");
        static readonly AccessTools.FieldRef<H,bool> bufferedAttack=AccessTools.FieldRefAccess<H,bool>("attackQueuing");
        int releaseFrame;
        float tapCredit;
        bool upPress;
        internal bool FastArts=>motor.Responsive && !PhaseII;
        internal bool Choosing=>choice.Active;
        internal bool Tapping=>tapCredit>0;
        internal float RequiredTime=>FastArts?PressChoice.TimeFor(fullCharge(hero)):fullCharge(hero);
        void ChargeEvent(string what)
        {
            Trace?.Charge(what,choice.Elapsed,choice.Required,chargeTimer(hero));
        }
        void StopChoice(string why)
        {
            if(!Choosing)return;
            ChargeEvent(why);
            choice.Clear();counterChoice=false;
        }
        void ClearIntent()
        {
            StopChoice("cancel");tapCredit=0;feet.Reset();stride.Clear();
        }
        internal void ArtResult(bool allowed,float before)
        {
            if(!FastArts || !allowed)return;
            choice.Sample(Time.timeAsDouble);
            if(before<RequiredTime)Trace?.Charge("grace",Choosing?choice.Elapsed:before,RequiredTime,before);
            Trace?.Charge("fired",Choosing?choice.Elapsed:before,RequiredTime,before);
            if(Choosing && upPress && Time.timeAsDouble-upHeldAt<=FeelOptions.UpGrace && hero.playerData.hasCyclone)
                cycloneChoiceFrame=Time.frameCount;
            choice.Clear();counterChoice=false;ClearCombo();
        }
        internal float ObservedCharge=>chargeTimer(hero);
        internal void BeginChoice(double now,bool grounded,float need)
        {
            choice.Begin(now,need,grounded);upPress=counterChoice=false;
            bufferedAttack(hero)=false;
            ChargeEvent("press");
        }
        // Attack.IsPressed still reaches the controller's unmodified charging
        // code. Its own cooldown, unlocks, charms and release FSM remain in use.
        bool ChoosePress(State s,bool pressed,bool down,bool jump,bool dash,Vector2 axis)
        {
            if(!FastArts || Busy || s.wallSliding || s.swimming || s.inAcid || s.casting || s.focusing ||
               s.superDashing || s.backDashing || s.dashing || hero.playerData==null || !hero.playerData.hasNailArt)
                return false;
            bool up=axis.y>.45f && hero.playerData.hasCyclone;
            if(!pressed || !down || jump || dash || s.nailCharging || !canAttack(hero) ||
               s.recoilingLeft || s.recoilingRight || (!up && (Mathf.Abs(axis.y)>.2f ||
               Mathf.Abs(hero.vertical_input)>.2f)) || pending!=Skill.None)return false;
            // An explicit second/third press belongs to the existing combo.
            if(!up && Time.time<=until && continueWith!=Skill.None && s.onGround)return false;
            Trace?.Forward(false);
            BeginChoice(Time.timeAsDouble,s.onGround,RequiredTime);upPress=up;upHeldAt=Time.timeAsDouble;
            return true;
        }
        internal void UpdateChoice(bool held,bool valid,double now)
        {
            if(!Choosing)return;
            choice.Sample(now);
            if(choice.Released)
            {
                if(Time.frameCount>releaseFrame+1)StopChoice("cancel");
                return;
            }
            if(!valid || !FastArts || Busy){StopChoice("cancel");return;}
            if(!choice.Charging && choice.Elapsed>PressChoice.TapLimit)
            {choice.Charging=true;ChargeEvent("charging");}
            float timer=chargeTimer(hero);
            if(!choice.Ready && timer+.00001f>=choice.Required)
            {choice.Ready=true;ChargeEvent("ready");}
            if(held)return;
            string action=choice.Decide(timer);
            if(action=="release")
            {
                choice.Released=true;releaseFrame=Time.frameCount;
                ChargeEvent(action);return;
            }
            if(action!="tap"){StopChoice("short");return;}
            var s=hero.cState;
            bool wallTap=s.wallSliding && !choice.Ground && !upPress && !s.onGround &&
                !s.wallJumping && !hero.wallLocked && !s.touchingNonSlider;
            if(!canAttack(hero) || s.dashing || s.backDashing || (s.wallSliding && !wallTap) || s.casting ||
               s.focusing || s.swimming || s.inAcid || s.superDashing)
            {StopChoice("cancel");return;}
            float credit=choice.Ground && s.onGround?Math.Min(choice.DrawAge,SageMotor.FirstWindup):0;
            StopChoice("tap");
            // Replay the button through DoAttack once. Credit anticipation
            // already shown, without skipping a single active physics tick.
            tapCredit=upPress?0:Math.Max(.00001f,credit);
            // Preserve the initial direction for the native terrain check as
            // well as the blade when up/down changes during a tap.
            float previous=hero.vertical_input;
            try{hero.vertical_input=upPress?1:0;doAttack(hero);}
            finally{hero.vertical_input=previous;tapCredit=0;}
        }
        bool Preview(State s,Color tint)
        {
            if(!Choosing || choice.Released || Lost(s) || hero.controlReqlinquished ||
               s.dashing || s.backDashing || s.attacking || s.casting || s.focusing ||
               choice.Elapsed>PressChoice.TapLimit)return false;
            // Telegraph the overhead immediately. Only button-up commits
            // the slash. A held press still belongs to native Cyclone.
            if(upPress)
            {
                if(s.wallSliding || s.swimming || s.inAcid || s.superDashing)return false;
                view.Draw(choice.Elapsed<.045f?43:36,1f,-1,0,tint);
                current=-1;
                return true;
            }
            if(!choice.Ground)return PreviewSide(s,tint);
            if(!s.onGround || s.jumping)return false;
            int frame=lib.clips[0].Sample(Math.Min(choice.DrawAge,SageMotor.FirstWindup)*Tuning.FirstDraw/SageMotor.FirstWindup);
            view.Draw(frame,1f,-1,0,tint);current=-1;
            return true;
        }
    }

    public sealed partial class Plugin
    {
        // Patch only the reads of these two fields. There is no persistent
        // change to the KIS prefab, equipped charm, player data or other heroes.
        static float ChargeTime(float value,H h)=>Get(h)?.FastArts==true?PressChoice.TimeFor(value):value;
        static float ChargeCue(float value,H h)=>Get(h)?.FastArts==true?PressChoice.TapLimit:value;
        static IEnumerable<CodeInstruction> ChargeReads(IEnumerable<CodeInstruction> code)
        {
            var time=AccessTools.Field(typeof(H),"nailChargeTime");
            var timer=AccessTools.Field(typeof(H),"nailChargeTimer");
            bool lastTimer=false;
            foreach(var ins in code)
            {
                bool cue=lastTimer && ins.opcode==OpCodes.Ldc_R4 && (float)ins.operand==.5f;
                yield return ins;
                if(ins.LoadsField(time) || cue)
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Plugin),cue?nameof(ChargeCue):nameof(ChargeTime)));
                }
                lastTimer=ins.LoadsField(timer);
            }
        }
        // A slightly early button-up can qualify. The charged visual,
        // controller timer, ability checks and game-owned reset are untouched.
        static float ReleaseTime(float value,H h)=>Get(h)?.FastArts==true?
            PressChoice.ReleaseAt(PressChoice.TimeFor(value)):value;
        static IEnumerable<CodeInstruction> ReleaseReads(IEnumerable<CodeInstruction> code)
        {
            var duration=AccessTools.Method(typeof(Plugin),nameof(ChargeTime));
            var release=AccessTools.Method(typeof(Plugin),nameof(ReleaseTime));
            foreach(var ins in ChargeReads(code))
            {
                if(ins.Calls(duration))ins.operand=release;
                yield return ins;
            }
        }
        static void BeforeArt(H __instance,out float __state)
        {
            var p=Get(__instance);
            // Button-up can arrive before the controller Update on the same frame.
            if(p!=null && p.WaterCharging && __instance.controlReqlinquished)p.CancelWaterCharge();
            __state=p?.ObservedCharge??0;
        }
        static void AfterArt(H __instance,bool __result,float __state)
        {
            Get(__instance)?.ArtResult(__result,__state);
        }
        static void WalkInput(H __instance,ref float __0)
        {
            var p=Get(__instance);
            if(p!=null)__0*=p.MoveScale(__instance.cState);
        }
    }
}
