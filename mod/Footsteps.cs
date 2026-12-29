using System;
using UnityEngine;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    // GG_Sly clip 16: six authored cels. Advance on real steps, not on
    // animation name changes. This keeps both feet still at a blocked wall.
    internal sealed class Footsteps
    {
        internal static float Rate=>FeelOptions.Run;
        internal static float Stride=>FeelOptions.Stride;
        float lastX,travel;
        bool tracking;
        internal void Reset(){tracking=false;travel=0;}
        internal static bool Plain(string clip)
        {
            switch(clip)
            {
                case "Run":case "Walk":case "Sprint":case "Run To Idle":
                case "Turn":case "TurnToIdle":case "Idle":case "Airborne":
                case "Fall":case "":return true;
                default:return false;
            }
        }
        internal float Sample(float position,bool moving)
        {
            float step=tracking?Math.Abs(position-lastX):0;
            lastX=position;tracking=true;
            if(step>1.5f)travel=0;
            else if(moving && step>.0001f)travel=(travel+step)%Stride;
            return travel/Stride;
        }
    }

    // The game has already accepted the change of speed and facing. These
    // joins only select a drawing. They never own a movement or input timer.
    internal enum JoinPose { None, IdleRun, ShortRun, TurnRun, LandIdle, LandRun,
        LandWalk, AirCutIdle, AirCutRun, DashRun, SlashRun }
    internal enum LastPose { None, Still, Moving, Air, AirCut, Dash, Slash }

    internal struct StrideFlow
    {
        LastPose last;
        bool right;
        double at,stop,mark,lastDraw;
        internal JoinPose Join {get;private set;}
        internal void Clear(){this=default;}
        internal void Note(LastPose pose,double now)
        {
            // Allow the last unlit frames of an aerial cut to meet the
            // ground. A long free fall always goes back to a normal landing.
            if(pose==LastPose.Air && last==LastPose.AirCut && now>=mark && now-mark<=.120)
            {lastDraw=now;return;}
            this=default;
            last=pose;mark=lastDraw=now;
        }
        internal static int Frame(JoinPose join,double seconds)
        {
            if(seconds<0)return -1;
            double t=seconds*1000+.0001;
            switch(join)
            {
                case JoinPose.IdleRun:return t<40?1:t<80?103:-1;
                case JoinPose.ShortRun:return t<40?103:-1;
                case JoinPose.TurnRun:return t<32?96:t<64?97:t<96?1:-1;
                case JoinPose.LandIdle:return t<50?2:t<100?0:t<150?1:-1;
                case JoinPose.LandRun:return t<36?2:t<72?0:t<108?103:-1;
                case JoinPose.LandWalk:return t<40?2:t<80?0:t<120?1:-1;
                case JoinPose.AirCutIdle:return t<40?0:t<80?1:t<120?7:-1;
                case JoinPose.AirCutRun:return t<32?0:t<64?1:t<96?103:-1;
                case JoinPose.DashRun:return t<32?102:t<64?103:-1;
                case JoinPose.SlashRun:return t<32?1:t<64?103:-1;
                default:return -1;
            }
        }
        internal static float Mirror(int id)=>id==96 || id==97?-1f:1f;
        internal int Ground(double now,bool moving,bool face,bool walk,out bool started)
        {
            if(now<lastDraw || now-lastDraw>.2)Clear();
            lastDraw=now;
            var prev=Join;
            bool cut=last==LastPose.AirCut && now-mark<=.120;
            bool landed=last==LastPose.Air || last==LastPose.AirCut;
            bool turn=moving && (last==LastPose.Still || last==LastPose.Moving) && right!=face;
            if(landed)
            {
                at=now;
                Join=cut?(moving?JoinPose.AirCutRun:JoinPose.AirCutIdle):
                    !moving?JoinPose.LandIdle:walk?JoinPose.LandWalk:JoinPose.LandRun;
            }
            else if(turn){at=now;Join=JoinPose.TurnRun;}
            else if(Join==JoinPose.LandIdle || Join==JoinPose.LandRun || Join==JoinPose.LandWalk)
            {
                // Switching from standing to running on contact must not
                // replay the squash from its first frame.
                Join=!moving?JoinPose.LandIdle:walk?JoinPose.LandWalk:JoinPose.LandRun;
            }
            else if(Join==JoinPose.AirCutIdle || Join==JoinPose.AirCutRun)
                Join=moving?JoinPose.AirCutRun:JoinPose.AirCutIdle;
            else if(!moving)Join=JoinPose.None;
            else if(last==LastPose.Dash || last==LastPose.Slash || last==LastPose.Still)
            {
                at=now;
                Join=last==LastPose.Dash?JoinPose.DashRun:last==LastPose.Slash?JoinPose.SlashRun:
                    walk?JoinPose.None:stop>0 && now-stop<.120?JoinPose.ShortRun:JoinPose.IdleRun;
            }
            if(!moving && last==LastPose.Moving)stop=now;
            if(moving || (last!=LastPose.Moving && last!=LastPose.Still) || now-stop>.050)right=face;
            last=moving?LastPose.Moving:LastPose.Still;
            int id=Frame(Join,now-at);
            if(id<0)Join=JoinPose.None;
            started=id>=0 && (prev!=Join || turn);
            return id;
        }

        // The motor already stretches the 1/3 s source to its own recovery.
        // Bounce has no retiming and uses the live contact clock directly.
        internal static int CombatFrame(Stage stage,Pose p,bool guided,bool manual,Library bank)
        {
            if(stage==Stage.Breathe && (guided || manual))
                return bank.clips[26].Sample(p.elapsed);
            if(stage==Stage.Bounce && guided)
            {
                float t=p.elapsed+.00001f;
                if(p.clip==33)return t<.06f?132:t<.10f?134:t<.16f?133:t<.20f?135:136;
                if(p.clip==42)return t<.06f?2:t<.12f?0:t<.18f?1:t<.22f?0:4;
            }
            return bank.clips[p.clip].Sample(p.elapsed);
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void Transition(JoinPose join)
        {
            if(Live && FeelOptions.Trace)Emit("motion_transition",join.ToString(),0,"start");
        }
    }

    internal sealed partial class Player
    {
        readonly Footsteps feet=new Footsteps();
        StrideFlow stride;
        // Bridge the very last recovery tick into the next KIS Move.
        // No extra acceleration while a blade is live.
        internal float ExitSpeed(State s)
        {
            var data=hero.playerData;
            float speed=s.inWalkZone?hero.WALK_SPEED:
                data!=null && data.equippedCharm_37?(data.equippedCharm_31?hero.RUN_SPEED_CH_COMBO:hero.RUN_SPEED_CH):
                hero.RUN_SPEED;
            return speed*Footsteps.Rate;
        }
        bool FreeMove(State s,bool swim=false)
        {
            return !Busy && !Lost(s) && hero.acceptingInput && !hero.controlReqlinquished &&
                !s.isPaused && (!s.attacking || AirLanding(s)) && !s.wallJumping && !s.wallSliding && !hero.wallLocked &&
                !s.dashing && !s.backDashing && !s.superDashing && (swim || (!s.swimming && !s.inAcid && !hero.inAcid)) &&
                !s.casting && !s.focusing && !s.recoilingLeft && !s.recoilingRight;
        }
        internal bool Walking(State s)=>FreeMove(s) && s.onGround && !s.jumping && !s.doubleJumping;
        internal float MoveScale(State s)
        {
            // The separate legacy underwater Move path uses UNDERWATER_SPEED.
            // Surface Water owns control and therefore never takes this path.
            // A free aerial swing retains exactly the same directional
            // response as the jump, including equipped speed charms.
            if(s==null || (!FreeMove(s,s.swimming) && !AirSteering(s)))return 1f;
            if(s.swimming && hero.inAcid && !s.inWalkZone)
                return hero.UNDERWATER_SPEED>.001f?ExitSpeed(s)/hero.UNDERWATER_SPEED:1f;
            // KIS keeps onGround set for the launch tick and only applies
            // dashmaster/sprintmaster on the ground. Match their actual
            // ground speed once airborne. Move still owns input and vertical speed.
            if(s.onGround || s.inWalkZone)return Footsteps.Rate;
            return hero.RUN_SPEED>.001f?ExitSpeed(s)/hero.RUN_SPEED:1f;
        }
        internal bool DrawStride(State s,string anim,Vector2 v,bool charged,Color tint)
        {
            bool moving=Math.Abs(v.x)>.15f && Math.Abs(hero.move_input)>.05f;
            bool walk=anim=="Walk" || s.inWalkZone;
            bool extra=InkEnabled && !charged && !s.nailCharging && !s.shadowDashing &&
                !s.lookingUpAnim && !s.lookingDownAnim;
            double now=Time.timeAsDouble;
            bool plain=Footsteps.Plain(anim) || ((anim=="Slash" || anim=="SlashAlt") && AirLanding(s));
            if(!Walking(s) || (!plain && !(extra && (anim=="Land" || (moving && anim=="Dash To Idle")))))
            {
                feet.Reset();
                if(!InkEnabled || Lost(s) || s.casting || s.focusing || s.swimming || hero.inAcid ||
                   s.inAcid || s.wallSliding || hero.controlReqlinquished)stride.Clear();
                else if(s.dashing && !hero.dashingDown)stride.Note(LastPose.Dash,now);
                else if(extra && !s.onGround && FreeMove(s) && plain)
                    stride.Note(LastPose.Air,now);
                else stride.Clear();
                return false;
            }
            float phase=feet.Sample(rb.position.x,moving);
            if(!extra)stride.Clear();
            else
            {
                int cel=stride.Ground(now,moving,s.facingRight,walk,out bool started);
                if(cel>=0)
                {
                    if(started)Trace?.Transition(stride.Join);
                    current=-1;
                    view.Draw(cel,StrideFlow.Mirror(cel),-1,0,tint);
                    return true;
                }
            }
            if(!moving && (charged || s.lookingUpAnim || s.lookingDownAnim))return false;
            // Preserve travel-based foot contact. A slow walking zone uses
            // the seven-step walk, while the full run uses Sly's exact cels.
            if(InkEnabled && moving && walk)
            {
                current=InkBase+(int)Motion.Walk;
                view.DrawMotion(Motion.Walk,phase*lib.motions[(int)Motion.Walk].Duration,tint,1f,null);
                return true;
            }
            if(!moving && InkEnabled && anim=="Run To Idle")return false;
            if(!moving && (anim=="Turn" || anim=="TurnToIdle"))return false;
            int code=moving?16:1;
            if(current!=code){current=code;clipTime=Time.time;}
            var a=lib.clips[code];
            float elapsed=moving?phase*a.ids.Length/a.rate:Math.Max(0,Time.time-clipTime);
            view.Draw(a.Sample(elapsed),1f,-1,0,tint);
            return true;
        }
    }
}
