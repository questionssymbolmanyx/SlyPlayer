using System;
using UnityEngine;
using Slash=Knight.NailSlash;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    // The host owns the actions. A matching clip only changes what is drawn.
    internal static class MotionTable
    {
        internal static Motion SlashFor(Strike strike,bool alternate)
        {
            switch(strike)
            {
                case Strike.Air:return alternate?Motion.AirReturn:Motion.AirCut;
                case Strike.Down:return Motion.DownCut;
                case Strike.Up:return Motion.UpCut;
                case Strike.Wall:return Motion.WallCut; // authored away from the wall
                default:return Motion.None;
            }
        }
        internal static Motion Named(string clip)
        {
            switch(clip)
            {
                case "Scream 2 Get":return Motion.LearnScream;
                case "Collect Shadow":return Motion.LearnShadow;
                case "Respawn Wake":return Motion.WakeBench;
                case "Sitting Asleep":return Motion.SleepBench;
                case "Collect Heart Piece End":return Motion.PickHeartEnd;
                case "LookUpToIdle":return Motion.RaiseHead;
                case "LookDownToIdle":return Motion.LowerHead;
                case "Look At King":return Motion.WatchKing;
                case "Collect Magical 3b":return Motion.GiftRecover;
                case "Collect SD 1":return Motion.ReachCrystal;
                case "Collect SD 2":return Motion.DrawCrystal;
                case "Collect SD 3":return Motion.AirCrystal;
                case "Collect SD 4":return Motion.CrystalSettle;
                case "Collect SD 1 Back":return Motion.LeaveCrystal;
                case "DJ Get Land":return Motion.WingLand;
                case "Collect Acid":return Motion.LearnAcid;
                case "Quake Land 2":return Motion.QuakeLandDark;
                case "Scream End 2":return Motion.AbyssEnd;
                case "DN Start":return Motion.DreamStart;
                case "DG Warp Charge":return Motion.GateCharge;
                case "DG Warp Cancel":return Motion.GateCancel;
                case "DG Set End":return Motion.GateSetEnd;
                case "Dreamer Land":return Motion.DreamLand;
                case "Spike Death Antic":return Motion.SpikePrep;
                case "Map Turn":return Motion.MapTurn;
                case "Map Update":return Motion.MapUpdate;
                case "Sit Lean":return Motion.SitLean;
                case "Surface InToIdle":return Motion.WaterIdle;
                case "Surface InToSwim":return Motion.WaterSwim;
                case "Wake To Sit":return Motion.WakeSeated;
                case "Prostrate":return Motion.FullyProne;
                case "Wake Up Ground":return Motion.GroundWake;
                case "GetUpToIdle":return Motion.RegainFeet;
                case "TurnToBG":return Motion.TurnAway;
                case "TurnFromBG":return Motion.TurnBack;
                case "Exit Door To Idle":return Motion.ExitStand;
                case "Collect Normal 2":return Motion.TakeLight;
                case "Collect Normal 3":return Motion.TakeEnd;
                case "Collect Magical 1":return Motion.PrepareGift;
                case "Collect Magical 3":return Motion.GiftRoll;
                case "Collect Magical Fall":return Motion.GiftDrop;
                case "Collect Magical Land":return Motion.GiftLand;
                case "Challenge End":return Motion.ChallengeEnd;
                case "Collect StandToIdle":return Motion.TakeStand;
                case "Collect Heart Piece":return Motion.TakeHeart;
                case "Wall Slide":return Motion.WallSlide;
                case "Walljump":return Motion.WallKick;
                case "Double Jump":return Motion.DoubleJump;
                case "Dash Down":return Motion.DashDown;
                case "Dash Down Land":return Motion.DashLand;
                case "HardLand":return Motion.HeavyLand;
                case "Super Hard Land":return Motion.CrashLand;
                case "Shadow Dash":return Motion.ShadeDash;
                case "Shadow Dash Down":return Motion.ShadeDown;
                case "Shadow Dash Sharp":return Motion.ShadeSharp;
                case "Shadow Dash Down Sharp":return Motion.ShadeDrill;
                case "Dash To Idle":case "Backdash To Idle":case "Backdash Land":
                case "Backdash Land 2":return Motion.Skid;
                case "SD Dash":return Motion.Superdash;
                case "SD Air Brake":return Motion.AirBrake;
                case "SD Break":return Motion.CrystalBreak;
                case "SD Hit Wall":return Motion.WallBrake;
                case "SD Charge Ground":return Motion.CrystalLoad;
                case "SD Charge Ground End":return Motion.CrystalEnd;
                case "SD Wall Charge":return Motion.CrystalWall;
                case "Focus":return Motion.Focus;
                case "Focus Get":return Motion.Heal;
                case "Focus Get Once":return Motion.FocusPulse;
                case "Focus End":return Motion.FocusEnd;
                case "Fireball Antic":return Motion.CastPrep;
                case "Fireball":case "Fireball1 Cast":return Motion.Fireball;
                case "Fireball2 Cast":return Motion.ShadeSoul;
                case "Scream Start":return Motion.WailPrep;
                case "Scream":return Motion.Wail;
                case "Scream 2":return Motion.Abyss;
                case "Scream End":return Motion.WailEnd;
                case "Quake Antic":return Motion.QuakePrep;
                case "Quake Fall":return Motion.QuakeFall;
                case "Quake Fall 2":return Motion.QuakeDark;
                case "Quake Land":return Motion.QuakeLand;
                case "DN Charge":return Motion.DreamCharge;
                case "DN Slash Antic":return Motion.DreamReady;
                case "DN Slash":return Motion.DreamCut;
                case "DN Cancel":return Motion.DreamCancel;
                case "DG Set Charge":return Motion.DreamGate;
                case "DG Warp":return Motion.GateOut;
                case "DG Warp In":return Motion.GateIn;
                case "Dreamer Lift":return Motion.DreamLift;
                case "Walk":return Motion.Walk;
                case "Sprint":return Motion.Sprint;
                case "Run To Idle":return Motion.RunStop;
                case "LookUp":return Motion.LookUp;
                case "LookDown":return Motion.LookDown;
                case "LookUpEnd":return Motion.LookEndUp;
                case "LookDownEnd":return Motion.LookEndDown;
                case "Map Idle":return Motion.MapIdle;
                case "Map Walk":return Motion.MapWalk;
                case "Map Open":return Motion.MapOpen;
                case "Map Away":return Motion.MapAway;
                case "Sit Idle":return Motion.Sit;
                case "Sit":return Motion.SitDown;
                case "Get Off":return Motion.StandUp;
                case "Sit Fall Asleep":return Motion.Doze;
                case "Wake":return Motion.Rouse;
                case "Sit Map Open":return Motion.BenchOpen;
                case "Sit Map Close":return Motion.BenchAway;
                case "Swim":case "Surface Swim":return Motion.Swim;
                case "Surface Idle":return Motion.Float;
                case "Surface In":return Motion.Splash;
                case "Lantern Idle":return Motion.LanternIdle;
                case "Lantern Run":return Motion.LanternRun;
                case "Idle Wind":return Motion.Breeze;
                case "Idle Hurt":return Motion.HurtIdle;
                case "Roar Lock":return Motion.RoarLock;
                case "Hazard Respawn":return Motion.Recover;
                case "ToProne":return Motion.Prone;
                case "Prostrate Rise":return Motion.Rise;
                case "Enter":return Motion.Enter;
                case "Exit":return Motion.Exit;
                case "Collect Normal 1":return Motion.Inspect;
                case "Collect Magical 2":return Motion.Collect;
                case "Challenge Start":return Motion.Challenge;
                case "NA Cyclone Start":return Motion.SpinStart;
                case "NA Cyclone End":return Motion.SpinEnd;
                case "Thorn Attack":return Motion.Thorn;
                case "Slug Idle S":return Motion.CurlSpore;
                case "Slug Walk S":case "Slug Walk S Quick":return Motion.CrawlSpore;
                case "Slug Turn S":case "Slug Turn S Quick":return Motion.CurlTurnSpore;
                case "Slug Burst S":return Motion.CurlBurstSpore;
                case "Slug Idle B":return Motion.CurlShell;
                case "Slug Walk B":case "Slug Walk B Quick":return Motion.CrawlShell;
                case "Slug Turn B":case "Slug Turn B Quick":return Motion.CurlTurnShell;
                case "Slug Burst B":return Motion.CurlBurstShell;
                case "Slug Idle BS":return Motion.CurlBoth;
                case "Slug Walk BS":case "Slug Walk BS Quick":return Motion.CrawlBoth;
                case "Slug Turn BS":case "Slug Turn BS Quick":return Motion.CurlTurnBoth;
                case "Slug Burst BS":return Motion.CurlBurstBoth;
                case "Slug Down":return Motion.CurlStart;
                case "Slug Up":return Motion.CurlEnd;
                case "Spike Death":return Motion.HazardSpike;
                case "Acid Death":return Motion.HazardAcid;
                case "Death Dream":return Motion.DreamFade;
            }
            if(!string.IsNullOrEmpty(clip) && clip[0]=='S')
            {
                if(clip.StartsWith("Slug Walk",StringComparison.Ordinal))return Motion.Crawl;
                if(clip.StartsWith("Slug Turn",StringComparison.Ordinal))return Motion.CurlTurn;
                if(clip.StartsWith("Slug Idle",StringComparison.Ordinal))return Motion.Curl;
                if(clip.StartsWith("Slug Burst",StringComparison.Ordinal))return Motion.CurlBurst;
            }
            return Motion.None;
        }

        internal static bool Seated(Motion m)
        {
            switch(m)
            {
                case Motion.Sit:case Motion.SitLean:case Motion.SitDown:
                case Motion.Doze:case Motion.WakeSeated:case Motion.SleepBench:case Motion.WakeBench:
                case Motion.BenchOpen:case Motion.BenchMap:case Motion.BenchAway:case Motion.MapUpdate:return true;
                default:return false;
            }
        }
        internal static Motion Pick(State s,string clip,bool down,bool locked,bool charged,bool moving)
        {
            Motion named=Named(clip);
            if(named==Motion.SpikePrep || named==Motion.HazardSpike || named==Motion.HazardAcid || named==Motion.DreamFade ||
               named==Motion.Recover || named==Motion.Thorn)return named;
            if(s.dead || s.hazardDeath || s.recoiling || s.recoilFrozen || clip=="Recoil")return Motion.None;
            if(s.dashing || s.shadowDashing)
            {
                if(s.shadowDashing || named==Motion.ShadeDrill || named==Motion.ShadeSharp)
                    return down?(named==Motion.ShadeDrill?Motion.ShadeDrill:Motion.ShadeDown):
                                (named==Motion.ShadeSharp?Motion.ShadeSharp:Motion.ShadeDash);
                return down?Motion.DashDown:Motion.None;
            }
            if(s.backDashing)return Motion.None;
            if(clip=="NA Big Slash" || clip=="NA Dash Slash" || clip=="NA Cyclone")return Motion.None;
            if(s.spellQuake)
                return named==Motion.QuakePrep || named==Motion.QuakeLand || named==Motion.QuakeLandDark || named==Motion.QuakeDark?named:Motion.QuakeFall;
            if(s.superDashing)return named==Motion.WallBrake || named==Motion.AirBrake || named==Motion.CrystalBreak || named==Motion.CrystalEnd ||
                named==Motion.CrystalLoad || named==Motion.CrystalWall?named:Motion.Superdash;
            if(s.swimming)
                return named==Motion.WaterIdle || named==Motion.WaterSwim || named==Motion.Splash || named==Motion.Float || named==Motion.Swim ? named : moving?Motion.Swim:Motion.Float;
            if(s.wallSliding && named!=Motion.CrystalWall && !s.casting && !s.focusing)
                return charged?Motion.None:Motion.WallSlide;
            if(Seated(named) || named==Motion.Rouse || named==Motion.StandUp)return named;
            if(!s.onGround && !s.casting && !s.focusing && !s.attacking)
            {
                if(s.doubleJumping)return Motion.DoubleJump;
                if(s.wallJumping || locked)return Motion.WallKick;
            }
            if(named!=Motion.None)return named;
            if(s.casting)return Motion.Fireball;
            if(s.focusing)return Motion.Focus;
            if(s.onGround && !charged && !moving)
            {
                if(s.lookingDownAnim)return Motion.LookDown;
                if(s.lookingUpAnim)return Motion.LookUp;
            }
            return Motion.None;
        }
    }

    internal sealed partial class Player
    {
        const int InkBase=1000;
        Motion swing=Motion.None;
        float reach=1f,pogoTime=-100,downUntil=-100,lastAnimatorTime;
        bool wasBouncing,finishingPogo,benchOpen;
        Slash masked;
        Renderer maskedRenderer;
        tk2dSpriteAnimator bladeAnimator;
        string lastAnimatorName;
        bool InkEnabled=>settings.ExtraAnimations.Value && lib.motions!=null;
        void Unmask()
        {
            view.Uncover(maskedRenderer);
            masked=null;maskedRenderer=null;bladeAnimator=null;
        }
        void ResetInk()
        {
            // A dash can clear the controller flags before the nail closes.
            // Retire the live hit and clash together before restoring paths.
            if(verticalBlade!=null && verticalBlade.owner)verticalBlade.owner.CancelAttack();
            CloseVertical();CancelSide();airStroke=false;
            Unmask();swing=Motion.None;reach=1f;
            downUntil=pogoTime=-100;
            lastAnimatorName=null;benchOpen=wasBouncing=false;
        }
        void PrepareInk(Slash slash,State s)
        {
            float scale=slash.scale.x;
            reach=Mathf.Abs(scale)<.001f?1f:Mathf.Clamp(Mathf.Abs(slash.transform.localScale.x/scale),.7f,1.8f);
            // KIS can leave WallSlash at its prefab scale even with both
            // length charms. Use the same four multipliers as StartSlash.
            // The larger value wins, so a correctly scaled nail is not doubled.
            if(move==Strike.Wall && hero.playerData!=null)
            {
                bool mark=hero.playerData.equippedCharm_13, longnail=hero.playerData.equippedCharm_18;
                float equipped=mark?(longnail?1.4f:1.25f):longnail?1.15f:1f;
                reach=Mathf.Max(reach,equipped);
            }
            if(!InkEnabled && move!=Strike.Up && move!=Strike.Down)return;
            swing=MotionTable.SlashFor(move,move==Strike.Air && airBackhand);
            if(swing==Motion.None)return;
            masked=slash;
            maskedRenderer=slash.GetComponent<MeshRenderer>();
            bladeAnimator=slash.GetComponent<tk2dSpriteAnimator>();
            wasBouncing=s.bouncing || s.shroomBouncing;
            if(move==Strike.Down)downUntil=actionTime+.18f;
            if(move==Strike.Up || move==Strike.Down)OpenVertical(slash,s);
        }
        internal static float GripScale(float reach,float time)
        {
            if(time<.02f || time>=.27f)return 1f;
            if(time<=.16f)return reach;
            return 1f+(reach-1f)*((.27f-time)/.11f);
        }
        static int PogoCel(float rebound)=>rebound<.024f?28:rebound<.060f?21:rebound<.093f?26:rebound<.130f?18:29;
        bool DrawSwing(State s,float now,float t,Color tint)
        {
            bool vertical=swing==Motion.UpCut || swing==Motion.DownCut;
            bool interrupted=Lost(s) || hero.controlReqlinquished || s.dashing || s.backDashing ||
                s.casting || s.focusing || s.superDashing;
            if(sideNail && (interrupted || !s.attacking || (sideWall && !s.wallSliding)))CancelSide();
            if((!InkEnabled && !vertical && pogoTime<0) || interrupted)
            {
                if(InkEnabled || vertical)move=Strike.None;
                if(masked || swing!=Motion.None || pogoTime>=0)ResetInk();
                return false;
            }
            bool bounced=s.bouncing || s.shroomBouncing;
            if(s.onGround || s.wallSliding || (!bounced && (hero.wallLocked || s.doubleJumping)))
                downUntil=pogoTime=-100;
            if(now<=downUntil && bounced && !wasBouncing)
            {
                CutBounce();finishingPogo=false;pogoTime=now;downUntil=-100;
                swing=Motion.None;move=Strike.None;
            }
            wasBouncing=bounced;
            if(pogoTime>=0)
            {
                // KIS can bounce on the very first hit. Leave the live
                // blade in sync with the collider as the body rises.
                if(verticalBlade!=null && !verticalBlade.up && verticalBlade.LiveEdge)
                {
                    DrawCut(false,t,tint);
                    current=InkBase+(int)Motion.Pogo;
                    return true;
                }
                // The first visible frame after the edge closes is the start
                // of recovery, even if multiple simulation steps just ran.
                if(!finishingPogo){finishingPogo=true;pogoTime=now;}
                float rebound=now-pogoTime;
                if(rebound>=0 && rebound<.165f)
                {
                    // Show the whole follow-through even on a first-step bounce.
                    // This is visual only. The controller is already free to move.
                    int id=PogoCel(rebound);
                    float length=Mathf.Lerp(reach*VerticalBlade.UnderReach,1f,rebound/.024f);
                    view.DrawVertical(id,length,tint,maskedRenderer,false);
                    current=InkBase+(int)Motion.Pogo;
                    return true;
                }
                pogoTime=-100;
            }
            if(swing!=Motion.None && s.attacking && t>=0 && t<.40f)
            {
                if(vertical)
                {
                    DrawCut(swing==Motion.UpCut,t,tint);
                    current=InkBase+(int)swing;
                    return true;
                }
                return DrawSide(s,now,tint);
            }
            swing=Motion.None;
            if(masked)Unmask();
            return false;
        }
        bool DrawNamed(State s,string clip,bool charged,Vector2 velocity,float now,Color tint)
        {
            if(!InkEnabled)return false;
            var next=MotionTable.Pick(s,clip,hero.dashingDown,hero.wallLocked,charged,Mathf.Abs(velocity.x)>.5f);
            // KIS sets shadowDashing before switching the animator clip. Use
            // the real charm flag on that tick to avoid a reversed blade.
            if(s.shadowDashing && hero.playerData!=null && hero.playerData.equippedCharm_16 &&
               (next==Motion.ShadeDash || next==Motion.ShadeDown))
                next=hero.dashingDown?Motion.ShadeDrill:Motion.ShadeSharp;
            var prev=current>=InkBase?(Motion)(current-InkBase):Motion.None;
            // A jump flag may go low before the cloak has followed through. Only continue during free flight.
            if(next==Motion.None && (prev==Motion.DoubleJump || prev==Motion.WallKick) &&
               !Lost(s) && !s.attacking && !s.onGround && !s.dashing && !s.backDashing && !s.wallSliding &&
               !s.casting && !s.focusing && !s.bouncing && !s.shroomBouncing && !s.swimming &&
               !hero.controlReqlinquished && (clip=="Airborne" || clip=="Fall" || clip=="") &&
               now-clipTime<lib.motions[(int)prev].Duration)
                next=prev;
            // KIS may translate Sit Idle to Sit again. A seated map should
            // not run the mount sequence a second time on this alias.
            bool seated=GameManager.UnsafeInstance?.playerData?.atBench==true;
            if(seated && (next==Motion.SitDown || next==Motion.None && clip=="Idle") &&
                (prev==Motion.Sit || prev==Motion.BenchAway || prev==Motion.WakeSeated ||
                 prev==Motion.MapUpdate || prev==Motion.WakeBench || prev==Motion.SitLean))
                next=Motion.Sit;
            if(next==Motion.BenchOpen)
            {
                if(!benchOpen || lastAnimatorName!="Sit Map Open")benchOpen=true;
                else if(prev==Motion.BenchMap || (prev==Motion.BenchOpen && now-clipTime>=lib.motions[(int)Motion.BenchOpen].Duration))
                    next=Motion.BenchMap;
            }
            else if(benchOpen && (next==Motion.Sit || next==Motion.MapIdle ||
                seated && (next==Motion.SitDown || clip=="Idle")))next=Motion.BenchMap;
            else benchOpen=false;
            float timer=animator && animator.CurrentClip!=null?animator.ClipTimeSeconds:0;
            bool restart=next!=Motion.None && !(seated && next==Motion.SitDown) && next==prev && clip==lastAnimatorName &&
                lib.motions[(int)next].loop<0 && timer+.035f<lastAnimatorTime && animator && animator.Playing;
            lastAnimatorName=clip;lastAnimatorTime=timer;
            if(next==Motion.None)return false;
            if(prev!=next || restart)
            {
                if(next==Motion.Sit && clip=="Sit Idle" && prev!=Motion.BenchMap && prev!=Motion.BenchAway)
                    view.Say(19,settings.Volume.Value);
                current=InkBase+(int)next;
                clipTime=prev==Motion.WallCut && next==Motion.WallSlide?
                    now-2f/lib.motions[(int)next].rate:now;
            }
            // The void cels are already shaded, including their eye lights.
            // Preserve the native dash burst, trail, i-frames and hitbox.
            if(next==Motion.ShadeDash || next==Motion.ShadeDown || next==Motion.ShadeSharp || next==Motion.ShadeDrill)
                tint=Color.white;
            float elapsed=Mathf.Max(0,now-clipTime);
            // Quick mobile-focus clips reuse the walk and turn drawings at 30 rather than 12 FPS.
            if(clip!=null && clip.StartsWith("Slug ",StringComparison.Ordinal) &&
                clip.EndsWith(" Quick",StringComparison.Ordinal))elapsed*=2.5f;
            view.DrawMotion(next,elapsed,tint,1f,null);
            if((prev!=next || restart) && IsKnockdown(next))Trace?.ProneDraw(next);
            return true;
        }
    }
}
