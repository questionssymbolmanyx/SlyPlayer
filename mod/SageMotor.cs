using System;
using UnityEngine;
using static GodhomeSage.Tuning;

namespace GodhomeSage
{
    internal enum Skill { None, First, Second, Third, Rage, Plunge, Whirl, Dodge }
    internal enum Stage
    {
        Idle, Approach, Draw1, Cut1A, Cut1B, Follow1, Draw2, Step2, Cut2A, Cut2B, Follow2,
        Rise, Drop, Land, Recover, Fly, Bounce, Brake, Frenzy, Breathe, Away,
        Crouch, Leap, Apex, Stab, Impact,
        CycLoad, CycReady, CycStart, CycTrack, CycSlow, DodgeStart, DodgeBack, DodgeEnd, Draw3, FourthLand, ThirdEnd
    }
    internal enum Blade { Off, One, Two, Three, Four, Spin, Whirl, Dive, Launch }
    internal struct Sensors
    {
        internal float x,y,vx,vy,axisX,axisY,freeSpeed;
        internal bool grounded,roof,left,right,enemy,held,edge;
        internal float dx,dy,leadX,leadY;
        internal bool hasEdge;
        internal bool sawSecond,sawReacquired;
        internal bool checkedWalls;
        internal float gapL,gapR,planeY;
        internal Collider2D wallObject;
        internal int sideTest;
        internal string wallKind,wallReject;
        internal FlightContact verticalFace,sideFace;
        internal bool safeVertical;
        internal int VerticalDirection=>verticalFace.Safe?(verticalFace.normal.y<0?1:-1):(roof?1:-1);
        internal bool VerticalGrip(int side)=>verticalFace.Safe?VerticalDirection*side>0:
            (side<0?grounded && !roof:roof && !grounded) && (!checkedWalls || safeVertical);
        internal bool Grip(int side)=>sideFace.Safe?sideTest==side:
            Blocked(side) && !(left && right) && (!checkedWalls || (side<0?gapL:gapR)>0);
        internal float WallPlane(int side)=>checkedWalls?(side<0?gapL:gapR):.27f;
        internal float rimX,rimY,reach,landingX,fourthEvasion;
        internal float Gap=>hasEdge?(float)Math.Sqrt(rimX*rimX+rimY*rimY):Distance;
        internal float Reach=>reach>0?reach:Radius;
        internal float Edge=>Math.Max(.5f,Reach-SageMotor.SawInset);
        internal bool Steering=>axisX*axisX+axisY*axisY>.35f*.35f;
        internal bool Blocked(float dir)=>dir>.01f?right:dir<-.01f && left;
        internal float Distance=>(float)Math.Sqrt(dx*dx+dy*dy);
    }
    internal struct Pose
    {
        internal int clip,fx,voice,sound,second,facing;
        internal float elapsed,fxTime,vx,vy,gravity,angle,pitch,secondPitch,voicePitch;
        internal bool useY, starts;
        internal Blade blade;
        internal int beat;
        internal float gripOffset,planeX,planeY;
        internal int surfaceY,slopeSide;
        internal Vector2 gripNormal,gripPoint;
    }

    // Advances on Unity's physics clock. One activation borrows one native player nail.
    // Only collision/target measurements enter the motor; it never writes world positions.
    internal sealed partial class SageMotor
    {
        internal Stage stage;
        internal Skill skill;
        internal bool Live=>stage!=Stage.Idle;
        internal int queued,bounces,face;
        readonly System.Random random;
        internal SageMotor(int seed=0){random=seed==0?new System.Random():new System.Random(seed);}
        float Vary(float a,float b)=>a+(float)random.NextDouble()*(b-a);
        void Shout(ref Pose p,bool flight)
        {
            p.voice=5+random.Next(13);
            p.voicePitch=Vary(RageVoiceLow,RageVoiceHigh);
            p.sound=flight?(random.Next(3)==0?15:random.Next(2)):6;
            p.pitch=flight?Vary(RageNoiseLow,RageNoiseHigh):RageLoadPitch;
        }
        internal float age,clock;
        internal bool UsesTarget=>ReadEarly || ReadThird || stage==Stage.Approach || stage==Stage.Follow1 || stage==Stage.Fly || stage==Stage.Bounce || stage==Stage.Brake ||
            stage==Stage.Frenzy || stage==Stage.Breathe || stage==Stage.Away || stage==Stage.Crouch ||
            stage==Stage.CycTrack || stage==Stage.Impact ||
            (stage==Stage.Recover && skill==Skill.First && queued>0);
        internal bool InSpin=>stage==Stage.Rise || stage==Stage.Frenzy;
        // Only an explicit directional dive may queue ahead of the last pulse.
        internal bool HoldForSpin=>stage==Stage.Draw3 || InSpin;
        internal bool AllowAirSpin=true;
        internal bool Responsive;
        internal const float FirstWindup=.10f;
        internal const float SecondWindup=.16f, ThirdWindup=.08f;
        // Even at the 180 ms wait cap each stage retains at least 20 ms.
        internal static float FourthFollow=>FeelOptions.FourthFollow;
        internal static float FourthRecovery=>FeelOptions.FourthRecovery;
        internal static float MaxFourthDelay=>FeelOptions.Fourth;
        internal float FourthDelay {get;private set;}
        internal bool PlungeLanded=>stage==Stage.FourthLand || (stage==Stage.Impact && FourthDelay==0);
        internal const float PhaseBrake=.12f;
        // Only the unpowered descent after the normal third slash.
        internal static float ThirdFallAcceleration=>FeelOptions.ThirdGravity;
        internal static float ThirdFallLimit=>FeelOptions.ThirdFall;
        internal bool Guided=>Responsive && skill==Skill.Rage && !Stationary;
        internal string BrakeReason {get;private set;}
        internal bool Extended {get;private set;}
        float lastFlightX,lastFlightY,stuckFor;
        // Use the actual trajectory, even after a wall rebound.
        internal float Along(float x,float y)=>(x*sx+y*sy)/(Guided?FlightSpeed:RageSpeed);
        // Only permit new presses after the blade closes. Never replay a tap
        // from the launch a full second later when the player has landed.
        internal bool SpinRecovery=>stage==Stage.ThirdEnd || stage==Stage.Breathe;
        internal bool CanReattack=>SpinRecovery ||
            (skill==Skill.Third && (stage==Stage.Drop || stage==Stage.Land)) ||
            (skill==Skill.Rage && stage==Stage.Away);
        internal bool Fourth {get;private set;}
        internal Stage Last {get;private set;}
        float sx,sy,startY,jumpX;
        float arcAge,cutAge,stabY,stalled;
        bool entry,manual;
        int wall,passes;
        const float Epsilon=.00001f;
        static float Abs(float a)=>Math.Abs(a);
        static float Clamp(float x,float lo,float hi)=>Math.Max(lo,Math.Min(hi,x));
        static int Direction(float v,int fallback)=>Abs(v)<.1f?fallback:(v>0?1:-1);
        static float Retain(float by,float dt)=>(float)Math.Pow(by,dt/.02f);
        static void Aim(float x,float y,float speed,int facing,out float ax,out float ay)
        {
            float mag=(float)Math.Sqrt(x*x+y*y);
            if(mag<.01f){ax=facing*speed;ay=0;return;}
            ax=x/mag*speed;ay=y/mag*speed;
        }
        internal void Stop(){Last=stage;stage=Stage.Idle;skill=Skill.None;queued=0;manual=Stationary=secondPlunge=Fourth=false;FourthDelay=0;}
        void Enter(Stage s,float remainder=0)
        {
            Last=stage;stage=s;clock=Math.Max(0,remainder);entry=true;
            if(s==Stage.Fly){stuckFor=0;Extended=false;}
        }
        internal void Start(Skill what,int facing,Sensors f)
            =>StartMove(what,facing,f,false);
        void StartMove(Skill what,int facing,Sensors f,bool stationary)
        {
            Stationary=stationary;secondPlunge=Fourth=false;FourthDelay=0;
            skill=what;face=facing>=0?1:-1;
            startY=f.y;age=clock=arcAge=cutAge=guardTailAge=0;
            queued=bounces=passes=wall=0;manual=false;

            BrakeReason=null;Extended=false;
            Round=0;CourseChange=null;continuous=engaged=wallFlight=heldAtWall=softStart=false;headingX=headingY=0;
            sx=sy=0;
            bool levelTarget=f.enemy && Abs(f.dy)<3.5f;
            bool wantsChase=f.grounded && levelTarget && Abs(f.dx)<=16f;
            if(what!=Skill.Rage && what!=Skill.Dodge && what!=Skill.Third)
            {
                if(Abs(f.axisX)>.25f)face=Direction(f.axisX,face);
                else if(f.enemy && (what==Skill.Plunge || what==Skill.Whirl || (levelTarget && Abs(f.dx)<=ComboRange)))
                    face=Direction(f.dx,face);
            }
            switch(what)
            {
                case Skill.First:
                    Enter(wantsChase && Abs(f.dx)>FirstStart && f.axisX*face>.25f && f.dx*face>0?Stage.Approach:Stage.Draw1);
                    break;
                case Skill.Second:Enter(Stage.Draw2);break;
                case Skill.Third:Enter(Responsive?Stage.Draw3:Stage.Rise);break;
                case Skill.Plunge:case Skill.Whirl:Enter(Stage.Crouch);break;
                case Skill.Dodge:Enter(Stage.DodgeStart);break;
                case Skill.Rage:
                    if(Stationary){Round=1;Enter(Stage.Frenzy);break;}
                    if(Guided){StartLeg(f,true);break;}
                    if(f.enemy){face=Direction(f.dx,face);Aim(f.dx,f.grounded?Math.Max(0,f.dy):f.dy,RageSpeed,face,out sx,out sy);}
                    else Aim(Abs(f.axisX)>.25f?f.axisX:face,f.axisY,RageSpeed,face,out sx,out sy);
                    face=Direction(sx,face);
                    if(f.enemy && f.Distance<=RageRange){sx=sy=0;Brake("start");}
                    else Enter(Stage.Fly);
                    break;
                default:Stop();break;
            }
        }
        internal void CreditDraw(float elapsed,float dt)
        {
            if(stage!=Stage.Draw1 || !entry || elapsed<=0)return;
            clock=Math.Min(Span(stage),(float)Math.Floor((elapsed+Epsilon)/dt)*dt);
            if(clock+Epsilon>=Span(stage))entry=false;
        }
        internal void Queue()
        {
            if(skill==Skill.First)queued=Math.Min(2,queued+1);
            else if(skill==Skill.Second && !secondPlunge)queued=1;
            else if(skill==Skill.Rage && (stage==Stage.Fly || stage==Stage.Bounce))manual=true;
        }
        internal static float Duration(Stage s)
        {
            switch(s)
            {
                case Stage.Draw1:return FirstDraw;
                case Stage.Cut1A:return FirstA;
                case Stage.Cut1B:return FirstB;
                case Stage.Follow1:return FirstEnd;
                case Stage.Draw2:return SecondDraw;
                case Stage.Step2:return SecondA;
                case Stage.Cut2A:return SecondB;
                case Stage.Cut2B:return SecondC;
                case Stage.Follow2:return SecondEnd;
                case Stage.Draw3:return LeapDraw;
                case Stage.Rise:return ThirdTime;
                case Stage.ThirdEnd:return FeelOptions.SawLink;
                case Stage.Land:case Stage.Recover:return GroundRecover;
                case Stage.Brake:case Stage.Breathe:return RageDelay;
                case Stage.Frenzy:return RageHitTime;
                case Stage.Crouch:return LeapDraw;
                case Stage.Apex:return RageDelay;
                case Stage.Impact:return FirstB;
                case Stage.CycLoad:return CycWait;
                case Stage.CycReady:return CycHold;
                case Stage.CycStart:return CycOpen;
                case Stage.CycTrack:return CycTime;
                case Stage.CycSlow:return CycEnd;
                case Stage.DodgeStart:case Stage.DodgeEnd:return EvadeRecover;
                case Stage.DodgeBack:return EvadeTime;
                default:return 0;
            }
        }
        // Retain the measured Godhome table. Only adjust anticipation and
        // recovery for player control. Active blade shapes stay on physics time.
        internal float Span(Stage s)
        {
            if(Responsive)
            {
                switch(s)
                {
                    case Stage.Draw1:return FirstWindup;
                    case Stage.Draw2:return SecondWindup;
                    case Stage.Draw3:return ThirdWindup;
                    // At 50 Hz this offset keeps all six steps of the backslash live.
                    case Stage.Follow1:
                        if(Fourth)return FourthFollow-FourthDelay*.5f;
                        if(skill==Skill.First)return .085f;
                        break;
                    case Stage.Follow2:return .20f;
                    case Stage.Recover:
                        if(skill==Skill.Plunge)
                        {
                            // Spend only the empty tail. Waiting for a target
                            // may already have used part of the fourth's recovery.
                            float tail=Fourth?FourthRecovery-FourthDelay*.5f:GroundRecover;
                            return Math.Max(.020f,tail-FeelOptions.PlungeTrim);
                        }
                        if(skill==Skill.First || skill==Skill.Second)return .10f;
                        break;
                    case Stage.Land:if(skill==Skill.Third)return .08f;break;
                    case Stage.Brake:return PhaseBrake;
                    case Stage.Breathe:return .14f;
                    case Stage.Crouch:if(skill==Skill.Whirl || skill==Skill.Plunge)return .12f;break;
                    case Stage.Apex:return .14f;
                    case Stage.CycLoad:return .18f*PressChoice.Ratio;
                    case Stage.CycReady:return .12f*PressChoice.Ratio;
                }
            }
            return Duration(s);
        }
        void PlayerPose(ref Pose p,Sensors f)
        {
            // Fit the original animation to the shorter lead-ins. Don't truncate the last cel.
            float source=Duration(stage),span=Span(stage);
            if(stage==Stage.CycLoad || stage==Stage.CycReady)
            {
                p.elapsed*=(CycWait+CycHold)/(Span(Stage.CycLoad)+Span(Stage.CycReady));
                p.fxTime*=source/span;
            }
            else if(span>0 && span!=source)
            {
                p.elapsed*=source/span;
                if(p.fx==53 || p.fx==54)p.fxTime*=source/span;
            }
            // Avoid sampling the previous frame at exact 18 fps boundaries.
            if(Guided && (stage==Stage.Brake || stage==Stage.Breathe))p.elapsed+=Epsilon;
            float speed;
            switch(stage)
            {
                case Stage.Draw1:case Stage.Draw2:speed=3f;break;
                case Stage.Follow1:case Stage.Follow2:if(skill==Skill.Plunge)return;speed=6f;break;
                case Stage.Recover:if(skill!=Skill.First && skill!=Skill.Second)return;speed=8.3f;break;
                case Stage.ThirdEnd:case Stage.Drop:case Stage.Land:
                    if(skill!=Skill.Third)return;
                    speed=f.freeSpeed>0?f.freeSpeed:8.3f;
                    break;
                default:return;
            }
            if(Abs(f.axisX)>.25f)
            {
                face=Direction(f.axisX,face);
                p.vx=Clamp(f.axisX,-1,1)*speed;
            }
        }
        void Forward(Stage next,float len){Enter(next,clock-len);}
        // A queued attack always goes through the regular end of Follow or
        // Recover. Weapon clashes never consume startup or branch here early.
        internal Func<bool> PaySecondDrop;
        void Branch(Sensors f,float residual)
        {
            if(Abs(f.axisX)>.25f)face=Direction(f.axisX,face);
            else if(skill==Skill.First && f.enemy && Abs(f.dx)<ComboRange && Abs(f.dy)<4f)
                face=Direction(f.dx,face);
            if(secondPlunge)
            {
                // Buffered S+I may be interrupted before the leap. Debit at
                // transfer, not when the input replaces a queued third swing.
                if(PaySecondDrop!=null && !PaySecondDrop())
                {
                    secondPlunge=false;
                    Enter(Stage.Recover);
                    return;
                }
                Start(Skill.Plunge,face,f);
                return;
            }
            if(skill==Skill.First)
            {
                skill=Skill.Second;queued--;Enter(Stage.Draw2,residual);
            }
            else if(skill==Skill.Second && (f.grounded || AllowAirSpin))
            {
                skill=Skill.Third;queued=0;Enter(Responsive?Stage.Draw3:Stage.Rise,residual);
            }
            else Stop();
        }
        internal void StartDrop(int facing,Sensors f,bool fourth=false)
        {
            Start(Skill.Plunge,facing,f);
            Fourth=fourth;
            Enter(Stage.Stab);
        }
        int Contact(Sensors f)=>f.Blocked(sx)?(sx>0?1:-1):
            f.roof && sy>1?2:f.grounded && sy< -1?-2:0;
        void Touch(int side)
        {
            wall=side;bounces++;sx=sy=0;
            rejoinAt=-1;
            if(Abs(side)==1)face=-side;
            Enter(Stage.Bounce);
        }
        void Rebound(Sensors f)
        {
            if(!Guided && f.enemy && bounces>=RageBounces)
                Aim(f.dx,f.dy-.5f,RageSpeed,face,out sx,out sy);
            else
            {
                // The four launch sectors come directly from Fire L / R / D / U.
                // Stick input selects an angle within a sector. Neutral vertical kicks can use a tracked enemy.
                bool lateral=Abs(wall)==1;
                float axis=lateral?f.axisY:f.axisX;
                float arc=lateral?RageWallArc:RageFloorArc;
                float angle;
                // Deliberately pushing off along the normal takes precedence over auto-aim.
                if(Guided && f.Steering && (lateral?f.axisX:f.axisY)*Math.Sign(wall)<-.25f && Abs(axis)<=.18f)
                    angle=0;
                else if(Guided && lateral && !f.Steering && f.enemy && f.dx*wall<-.1f)
                {
                    // One Fire L/R roll inside the original sector. Only
                    // keep the part of it that can pass the visible target.
                    float x=Math.Max(.05f,-wall*(f.dx+f.leadX)),y=f.dy+f.leadY;
                    if(y*f.dy<0)y=f.dy;
                    float bound=arc*(float)Math.PI/180f;
                    float target=Clamp((float)Math.Atan2(y,x),-bound,bound);
                    float spread=Math.Min(.13962634f,(f.Edge*.7f)/Math.Max(1f,f.Distance));
                    spread=Math.Min(spread,Abs(target));
                    angle=Vary(Math.Max(-bound,target-spread),Math.Min(bound,target+spread));
                }
                else if(Guided && !lateral && !f.Steering && f.enemy)
                {
                    // Keep the first step inside the room and on the target's side.
                    // Prediction must never flip the kick through the centre line.
                    float x=f.dx+f.leadX;
                    if(x*f.dx<=0)x=f.dx;
                    float normal=Math.Max(0f,-Math.Sign(wall)*(f.dy+f.leadY));
                    float bound=arc*(float)Math.PI/180f;
                    angle=Abs(x)<.04f?0:Clamp((float)Math.Atan2(x,normal),-bound,bound);
                }
                else
                {
                    // Keyboard diagonals may arrive normalized or unnormalized.
                    float alongKey=Guided && f.Steering?
                        axis/Math.Max(Abs(f.axisX),Abs(f.axisY)):axis;
                    angle=(Abs(axis)>.18f?Clamp(alongKey,-1,1)*arc:Vary(-arc,arc))*(float)Math.PI/180f;
                }
                float outwards=-Math.Sign(wall)*(float)Math.Cos(angle);
                float along=(float)Math.Sin(angle);
                if(lateral && f.grounded)along=Abs(along);
                if(Guided && lateral && f.grounded && f.roof){along=0;outwards=-wall;}
                if(lateral && f.roof)along=-Abs(along);
                if(Guided && !lateral && f.Blocked(along)){along=0;outwards=-Math.Sign(wall);}
                sx=RageSpeed*(lateral?outwards:along);
                sy=RageSpeed*(lateral?along:outwards);
            }
            if(Guided)
            {
                // Bounce D increments the same count, but Fire D skips At Hero?.
                // Only a side or roof departure can consume an aimed launch.
                bool inward=Abs(wall)==1?f.dx*wall<-.1f:wall==2 && f.dy<-.1f;
                bool strike=!f.Steering && f.enemy && bounces>=RageBounces && inward;
                if(strike)
                {
                    float y=f.dy-.5f;
                    if((y<0 && f.grounded) || (y>0 && f.roof))y=0;
                    Aim(f.dx,y,RageSpeed,face,out sx,out sy);
                }
                ClearIncline(f);
                BeginKick(f,strike);
            }
            face=Direction(sx,face);
            Enter(Stage.Fly);
        }
        void Brake(string reason)
        {
            BrakeReason=reason;
            Enter(Stage.Brake);
        }
        void CheckFlight(Sensors f,float dt)
        {
            if(Guided){Pilot(f,dt);return;}
            if(manual){Brake("manual");return;}
            if(f.enemy && f.Distance<=RageRange){Brake("close");return;}
            if(clock>=RageMaxDash){Brake("timeout");return;}
            if(!f.held && !f.enemy && clock>.13f){Brake("tap");return;}
            if(!f.held && clock>.42f){Brake("release");return;}
            if(bounces>=RageBounces && clock>.16f && !f.enemy){Brake("bounce");return;}
            int side=Contact(f);
            if(clock>.001f && side!=0)
            {
                if(bounces>=RageBounces)Brake("bounce");
                else Touch(side);
            }
        }
        void Advance(Sensors f,float dt)
        {
            float len=Span(stage);
            if(Responsive && (stage==Stage.Draw1 || stage==Stage.Draw2) && Abs(f.axisX)>.25f)
                face=Direction(f.axisX,face);

            // Preserve Cut2A/B and the ordinary interval to the third swing.
            // Only an explicit down+I can trade the tail of Follow2 for a leap.
            if(secondPlunge && SecondReady){Branch(f,0);return;}
            if(stage==Stage.Recover && queued>0){Branch(f,0);return;}
            if(len>0 && clock+Epsilon<len)return;
            switch(stage)
            {
                case Stage.Approach:
                    if(!f.enemy || !f.grounded || f.edge || f.Blocked(face) || clock>=.65f ||
                       f.dx*face<=FirstCatch || f.axisX*face<.25f)
                        Enter(Stage.Draw1);
                    break;
                case Stage.Draw1:Forward(Stage.Cut1A,len);break;
                case Stage.Cut1A:Forward(Stage.Cut1B,len);break;
                case Stage.Cut1B:Forward(Stage.Follow1,len);break;
                case Stage.Follow1:case Stage.Follow2:
                    if(skill==Skill.Plunge){Forward(Stage.Recover,len);break;}
                    if(queued>0 || secondPlunge)Branch(f,Math.Max(0,clock-len));else Forward(Stage.Recover,len);
                    break;
                case Stage.Draw2:Forward(Stage.Step2,len);break;
                case Stage.Step2:Forward(Stage.Cut2A,len);break;
                case Stage.Cut2A:Forward(Stage.Cut2B,len);break;
                case Stage.Cut2B:Forward(Stage.Follow2,len);break;
                case Stage.Draw3:Forward(Stage.Rise,len);break;
                case Stage.Rise:Forward(f.vy<-.01f && !f.grounded?Stage.Drop:Stage.ThirdEnd,len);break;
                case Stage.ThirdEnd:Forward(Stage.Drop,len);break;
                case Stage.Drop:
                    if(f.grounded && f.vy<=.5f && clock>.015f)Enter(Stage.Land);
                    else if(clock>1.1f)Stop();
                    break;
                case Stage.Recover:case Stage.Land:case Stage.DodgeEnd:Stop();break;
                case Stage.Fly:CheckFlight(f,dt);break;
                case Stage.Bounce:
                    if(manual){Brake("manual");break;}
                    if(Guided)
                    {
                        if(ReleasedWall(f)){FinishFlight(f);break;}
                        bool side=Abs(wall)==1;
                        if(!(side?f.Grip(wall):f.VerticalGrip(wall)))
                        {
                            wallFlight=withdrawing=lineAimed=false;
                            inputX=inputY=0;
                            headingX=side?-wall:0;headingY=side?0:-Math.Sign(wall);
                            if(f.held)Enter(Stage.Fly);else FinishFlight(f);
                            break;
                        }
                    }
                    if(clock+Epsilon>=(Abs(wall)==1?WallTime:GroundTime))Rebound(f);
                    break;
                case Stage.Brake:Forward(Stage.Frenzy,len);break;
                case Stage.Frenzy:Forward(Stage.Breathe,len);break;
                case Stage.Breathe:
                    manual=false;bounces=0;
                    if(Stationary)Stop();
                    else if(!Guided)Forward(Stage.Away,len);
                    else if(f.held)StartLeg(f,false);
                    else FinishFlight(f);
                    break;
                case Stage.Away:
                    if(Guided)
                    {
                        if(Abs(landingX-f.x)<.06f || clock+Epsilon>=.22f || f.Blocked(landingX-f.x))Stop();
                        break;
                    }
                    // On hold, launch away until a rebound. Limit travel in huge open rooms.
                    int outgoing=Contact(f);
                    if(!f.held || !f.enemy || passes>=2)
                    {
                        if(clock>=.14f || outgoing!=0)Stop();
                    }
                    else if(outgoing!=0)
                    {
                        passes++;Touch(outgoing);
                    }
                    else if(clock>=.32f)
                    {
                        passes++;
                        Aim(f.dx,f.dy,RageSpeed,face,out sx,out sy);
                        face=Direction(sx,face);
                        Enter(Stage.Fly);
                    }
                    break;
                case Stage.Crouch:
                    startY=f.y;
                    jumpX=skill==Skill.Whirl?
                      (f.enemy?Clamp(f.dx*DashJumpAim,-18,18):f.axisX*10f):
                      f.enemy?Clamp(f.dx*StompAim,-39,39):face*14f;
                    Forward(Stage.Leap,len);break;
                case Stage.Leap:
                    if(skill==Skill.Plunge)
                    {
                        if(f.y-startY>=StompHeight || (clock>.02f && (f.roof||f.vy<.1f)) || clock>.5f)Enter(Stage.Apex);
                    }
                    else if(f.roof || (clock>.045f && f.vy<=0 && f.y-startY<CycHeight) || clock>.65f)Enter(Stage.CycLoad);
                    break;
                case Stage.Apex:Forward(Stage.Stab,len);break;
                case Stage.Stab:
                    if(f.grounded && clock>.01f)
                    {
                        skill=Skill.Plunge;
                        Enter(Fourth && Responsive && f.fourthEvasion>0 && dt<=.04f && dt<=MaxFourthDelay+Epsilon?Stage.FourthLand:Stage.Impact);
                    }
                    // Airborne starts can be far above the old launch height.
                    // Keep falling while making progress, but release a stuck blade.
                    else if(f.y<stabY-.01f){stabY=f.y;stalled=0;}
                    else if((stalled+=dt)>.88f)Stop();
                    break;
                // Budget the brief landing pose from the existing follow-through
                // and recovery. Never extend the total lock or reopen a blade.
                case Stage.FourthLand:
                    if(f.grounded && f.fourthEvasion>0 && clock+dt<=MaxFourthDelay+Epsilon)break;
                    FourthDelay=Math.Min(clock,MaxFourthDelay);
                    Enter(Stage.Impact);break;
                case Stage.Impact:Forward(Stage.Follow1,len);break;
                case Stage.CycLoad:Forward(Stage.CycReady,len);break;
                case Stage.CycReady:Forward(Stage.CycStart,len);break;
                case Stage.CycStart:Forward(Stage.CycTrack,len);break;
                case Stage.CycTrack:Forward(Stage.CycSlow,len);break;
                case Stage.CycSlow:Forward(Stage.Drop,len);break;
                case Stage.DodgeStart:Forward(Stage.DodgeBack,len);break;
                case Stage.DodgeBack:Forward(Stage.DodgeEnd,len);break;
            }
        }
        static void XY(ref Pose p,float x,float y,float gravity=0)
        {p.vx=x;p.vy=y;p.useY=true;p.gravity=gravity;}
        internal Pose Step(Sensors f,float dt)
        {
            var p=new Pose{fx=-1,voice=-1,sound=-1,second=-1,clip=1,pitch=1,secondPitch=1,voicePitch=1,gravity=-1f,facing=face};
            if(!Live)return p;
            if((!Guided && age>(skill==Skill.Rage?12f:6f)) || dt<=0 || dt>.15f){Stop();return p;}
            if(Guided && f.held && age+Epsilon>=.16f)continuous=true;
            CourseChange=null;
            bool recovering=InRecovery;
            if(!entry)Advance(f,dt);
            else if(Guided && age==0 && stage==Stage.Fly && f.held)
            {
                // Allow an attack started on a wall to settle on the very first tick.
                int side=f.Steering?Math.Sign(f.axisX):face;
                if(!TryIncline(f) && !TryVerticalGrip(f) && side!=0 && CanGrip(f,side)){heldAtWall=true;Touch(side);}
            }
            if(!Live)return p;
            // The animation clock includes carry from the last blade.
            // The first actual recovery tick starts at zero for a guard.
            if(!InRecovery)guardTailAge=0;
            else if(recovering)guardTailAge+=dt;
            else guardTailAge=stage==Stage.Away?BladeGuardBuffer.Settle:0;
            p.starts=entry;p.elapsed=clock;
            if((Guided || Stationary) && (stage==Stage.Brake || stage==Stage.Frenzy || stage==Stage.Breathe))
            {
                if(stage==Stage.Brake && entry)Shout(ref p,false);
                if(stage==Stage.Frenzy)
                {
                    p.blade=Blade.Spin;
                    if(entry){p.sound=2;p.pitch=RagePitch;}
                }
                if(Stationary)SteerManualSaw(f);
                else EdgeVelocity(f,dt);
                XY(ref p,sx,sy);p.clip=stage==Stage.Frenzy?25:5;
            }
            else switch(stage)
            {
                case Stage.Approach:
                    p.clip=16;
                    if(!f.edge && f.grounded && !f.Blocked(face))
                        p.vx=face*ChaseSpeed;
                    break;
                case Stage.Draw1:p.clip=0;p.elapsed=clock;break;
                case Stage.Cut1A:
                    p.clip=17;p.blade=Blade.One;p.vx=StepOne*face;
                    if(entry){p.voice=0;p.sound=0;p.pitch=SlashPitch;}break;
                case Stage.Cut1B:p.clip=18;p.blade=Blade.Two;p.vx=StepOne*face;break;
                case Stage.Follow1:p.clip=19;break;
                case Stage.Draw2:p.clip=20;p.elapsed=clock;if(entry)p.voice=4;break;
                case Stage.Step2:p.clip=21;p.vx=StepTwo*face;break;
                case Stage.Cut2A:p.clip=22;p.blade=Blade.Three;p.vx=StepTwo*face;if(entry){p.sound=1;p.pitch=BackslashPitch;}break;
                case Stage.Cut2B:p.clip=23;p.blade=Blade.Four;break;
                case Stage.Follow2:p.clip=24;break;
                case Stage.Draw3:p.clip=32;break; // existing Jump Antic, no blade or launch yet
                case Stage.Rise:
                    if(entry){sx=face*ThirdX;sy=ThirdY;p.voice=2;p.sound=2;p.pitch=ThirdPitch;}
                    if(f.Blocked(sx))sx=0;
                    if(f.roof)sy=0;
                    sx*=Retain(ThirdDrag,dt);sy*=Retain(ThirdDrag,dt);
                    // Preserve launch and vertical arc. Pulling back after the chosen delay
                    // brakes the lunge and permits up to 6 units/s of reverse drift.
                    if(Responsive && clock+Epsilon>=FlightOptions.ThirdSteerMs.Value/1000f && f.axisX*face<-.35f)
                    {
                        float back=6f*Clamp(f.axisX,-1,1);
                        sx=back+(sx-back)*Retain(.66f,dt);
                        if(f.Blocked(sx))sx=0;
                    }
                    SpaceThird(f,dt);
                    XY(ref p,sx,sy,SpinGravity);p.clip=25;p.blade=Blade.Spin;p.beat=Saw.ThirdAt(clock);
                    break;
                // The normal third strike used to go straight from a live
                // blade into the fall. Give it one steerable blade-off recovery.
                case Stage.ThirdEnd:XY(ref p,0,0);p.clip=26;break;
                case Stage.Drop:
                    p.clip=skill==Skill.Third?26:37;
                    // Continue the existing recovery, keeping the single flash
                    // at its start. A direct descent still starts on cel 38.
                    if(skill==Skill.Third && Last==Stage.ThirdEnd)p.elapsed+=Span(Stage.ThirdEnd);
                    float descent=entry?0:Math.Min(0,f.vy);
                    // Integrate once on the physics clock so gravity cannot add
                    // another step beyond the cap. Stab has its own trajectory.
                    if(Responsive && skill==Skill.Third)
                        XY(ref p,0,Math.Max(-ThirdFallLimit,descent-ThirdFallAcceleration*dt));
                    else XY(ref p,0,descent,Gravity);
                    break;
                case Stage.Land:p.clip=42;if(entry){p.sound=3;p.pitch=LandingPitch;}break;
                case Stage.Recover:p.clip=7;break;
                case Stage.Fly:
                    lastFlightX=f.x;lastFlightY=f.y;
                    if(Guided)FlightVelocity(f,dt);
                    XY(ref p,sx,sy);p.clip=35;p.angle=Angle(sx,sy,face);
                    if(entry)Shout(ref p,true);break;
                case Stage.Bounce:
                    XY(ref p,0,0);p.clip=Abs(wall)==1?33:42;
                    var grip=Abs(wall)==1?f.sideFace:f.verticalFace;
                    if(Guided && grip.Tilted)
                    {
                        p.slopeSide=wall;p.gripPoint=grip.point;p.gripNormal=grip.normal;
                    }
                    if(Guided && Abs(wall)==2)
                    {
                        p.surfaceY=Math.Sign(wall);
                        p.clip=42;
                        p.planeY=f.planeY;
                    }
                    if(Guided && p.clip==33)
                    {
                        // Store the measured wall plane. The renderer chooses
                        // the exact contact edge after sampling the clip.
                        p.planeX=f.WallPlane(wall);
                        p.gripOffset=Clamp(p.planeX-36f/64f,-.45f,0f);
                    }
                    if(entry){p.sound=random.Next(2)==0?3:5;p.pitch=Vary(RageNoiseLow,RageNoiseHigh);}break;
                case Stage.Brake:
                    if(entry){Shout(ref p,false);face=Direction(f.enemy?f.dx:f.axisX,face);}
                    sx*=Retain(RageDelayDrag,dt);sy*=Retain(RageDelayDrag,dt);

                    XY(ref p,sx,sy);p.clip=5;break;
                case Stage.Frenzy:
                    if(entry)
                    {
                        bool track=f.enemy;
                        face=Direction(track?f.dx:f.axisX,face);
                        Aim(track?f.dx:face,track?f.dy:f.axisY,RageSpeedHit,face,out sx,out sy);
                        p.sound=2;p.pitch=RagePitch;
                    }
                    else{sx*=Retain(RageHitDrag,dt);sy*=Retain(RageHitDrag,dt);}
                    if(f.Blocked(sx))sx=0;
                    if(f.roof && sy>0 || f.grounded && sy<0)sy=0;
                    XY(ref p,sx,sy);p.clip=25;p.blade=Blade.Spin;break;
                case Stage.Breathe:
                    sx*=Retain(RageAfterDrag,dt);sy*=Retain(RageAfterDrag,dt);
                    XY(ref p,sx,sy);p.clip=5;break;
                case Stage.Away:
                    if(Guided)
                    {
                        face=Direction(landingX-f.x,face);
                        XY(ref p,Clamp((landingX-f.x)/dt,-24,24),0);p.clip=35;break;
                    }
                    if(entry)
                    {
                        Aim(f.enemy?f.dx:face,f.enemy?f.dy:0,-RageSpeed,face,out sx,out sy);
                        float angle=Vary(-RageSpread,RageSpread)*(float)Math.PI/180f;
                        float ox=sx;
                        sx=(float)(Math.Cos(angle)*sx-Math.Sin(angle)*sy);
                        sy=(float)(Math.Sin(angle)*ox+Math.Cos(angle)*sy);
                        if(f.grounded && sy<0)sy=-sy;
                        face=Direction(sx,-face);Shout(ref p,true);
                    }
                    XY(ref p,sx,sy);p.angle=Angle(sx,sy,face);p.clip=35;break;
                case Stage.Crouch:p.clip=32;break;
                case Stage.Leap:
                    if(entry){p.voice=1;p.sound=skill==Skill.Plunge?4:14;p.pitch=skill==Skill.Plunge?JumpPitch:1;}
                    if(f.Blocked(jumpX))jumpX=0;
                    if(skill==Skill.Plunge && (entry || f.vy>0))p.blade=Blade.Launch;
                    XY(ref p,jumpX,entry?(skill==Skill.Whirl?CycJumpY:StompJumpY):f.vy,Gravity);
                    p.clip=4;break;
                case Stage.Apex:XY(ref p,0,0);p.clip=5;if(entry)p.sound=7;break;
                case Stage.Stab:
                    XY(ref p,0,StompSpeed,Gravity);p.clip=6;
                    if(!f.grounded)p.blade=Blade.Dive;
                    if(entry){stabY=f.y;stalled=0;p.voice=2;p.sound=8;p.pitch=StabPitch;}
                    break;
                case Stage.FourthLand:p.clip=7;if(entry)p.sound=9;break;
                case Stage.Impact:p.clip=18;p.blade=Blade.Two;if(entry && PlungeLanded)p.sound=9;break;
                case Stage.CycLoad:
                    p.clip=29;
                    if(entry){p.sound=10;cutAge=0;sx=f.vx;sy=f.vy;}
                    p.elapsed=cutAge;cutAge+=dt;p.fx=53;p.fxTime=clock;
                    sx*=Retain(CycWaitDrag,dt);sy*=Retain(CycWaitDrag,dt);
                    XY(ref p,sx,sy);
                    break;
                case Stage.CycReady:
                    p.clip=29;p.elapsed=cutAge;cutAge+=dt;
                    if(entry)p.sound=11;
                    p.fx=54;p.fxTime=clock;
                    sx*=Retain(CycHoldDrag,dt);sy*=Retain(CycHoldDrag,dt);XY(ref p,sx,sy);
                    break;
                case Stage.CycStart:case Stage.CycTrack:case Stage.CycSlow:
                    if(stage==Stage.CycStart && entry){sx=sy=0;arcAge=0;p.voice=3;p.sound=13;p.second=12;}
                    if(stage==Stage.CycTrack)
                    {
                        if(entry || (clock>=CycRepeat && clock-dt<CycRepeat))p.sound=13;
                        float x=f.axisX,y=f.axisY;
                        if(Abs(x)+Abs(y)<.2f && f.enemy){x=f.dx;y=f.dy-.5f;}
                        float mag=Math.Max(1f,(float)Math.Sqrt(x*x+y*y));
                        sx+=x*CycForce*dt/mag;sy=f.vy+y*CycForce*dt/mag;
                        float clamp=Math.Max(1f,(float)Math.Sqrt(sx*sx+sy*sy)/CycSpeed);
                        sx/=clamp;sy/=clamp;
                        if(f.Blocked(sx))sx*=-.65f;
                        if(f.grounded && sy<0)sy=7f;
                        if(f.roof && sy>0)sy=-5f;
                    }
                    else if(stage==Stage.CycSlow)
                    {sx*=Retain(CycEndDrag,dt);sy=f.vy*Retain(CycEndDrag,dt);}
                    else if(!entry)sy=f.vy;
                    XY(ref p,sx,sy,CycGravity);p.clip=2;p.elapsed=arcAge;arcAge+=dt;p.blade=Blade.Whirl;break;
                case Stage.DodgeStart:case Stage.DodgeEnd:p.clip=28;
                    if(stage==Stage.DodgeEnd && entry){p.sound=5;p.pitch=LandingPitch;}break;
                case Stage.DodgeBack:p.clip=3;p.vx=-face*EvadeSpeed;if(entry)p.sound=14;break;
            }
            if(stage==Stage.Frenzy)
            {
                p.beat=Saw.At(clock);
                if(Responsive && !Stationary)
                {
                    LimitSaw(ref sx,ref sy);
                    p.vx=sx;p.vy=sy;
                }
            }
            if(Responsive)
            {
                PlayerPose(ref p,f);
                SpaceEarly(f,dt,ref p);
            }
            p.facing=face;entry=false;age+=dt;clock+=dt;
            return p;
        }
        static float Angle(float x,float y,int facing)
        {
            if(Abs(x)+Abs(y)<.01f)return 0;
            return -(float)Math.Atan2(y,x*facing)*57.29578f;
        }
    }
}
