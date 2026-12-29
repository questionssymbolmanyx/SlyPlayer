using System;
using static GodhomeSage.Tuning;

namespace GodhomeSage
{
    // Phase II shares the original clips, hit volumes and physics clock.
    // The physical attack key sustains flight; no synthetic repeat presses.
    internal sealed partial class SageMotor
    {
        internal static float FlightSpeed=>FlightOptions.FlightSpeed.Value;
        internal static float SawSpeed=>FlightOptions.SawSpeed.Value;
        internal static float SawInset=>FlightOptions.SawInset.Value;
        internal static void LimitSaw(ref float x,ref float y)
        {
            float speed2=x*x+y*y;
            if(speed2<=SawSpeed*SawSpeed)return;
            float k=SawSpeed/(float)Math.Sqrt(speed2);
            x*=k;y*=k;
        }
        bool wallFlight,heldAtWall;
        bool Launch=>wallFlight && stage==Stage.Fly && Last==Stage.Bounce;
        internal bool WallLaunch=>Launch && Abs(wall)==1;
        internal int VerticalSide=>(stage==Stage.Bounce || Launch) && Abs(wall)==2?Math.Sign(wall):0;
        static bool VerticalInput(Sensors f)=>f.Steering && Abs(f.axisY)>Abs(f.axisX)+.08f;
        bool TryVerticalGrip(Sensors f)
        {
            // Permit up-diagonal entry at a roof. Preserve diagonal ground
            // traversal and horizontal skims. Slopes use their own normals.
            if(!f.held || (!f.verticalFace.Safe && f.grounded==f.roof) || f.verticalFace.Tilted || Ready(f))return false;
            int normal=f.VerticalDirection;
            if(wallFlight && wall==2*normal && clock<GripRepeatTime)return false;
            if(f.Steering)
            {
                bool reflected=Launch && pressingIn && f.axisX*headingX+f.axisY*headingY>.99f;
                if(normal>0?f.axisY<=.16f:(!reflected && !VerticalInput(f)) || f.axisY>=-.25f)return false;
            }
            else
            {
                // Steering can go neutral on the exact step a target or a
                // collision zeroes the vertical velocity. Keep approach intent.
                bool rising=normal>0 && (sy>1 || headingY>.10f ||
                    (f.enemy && f.dy>.5f && Abs(f.vy)<.1f && Abs(f.vx)<.1f));
                if(!rising && sy*normal<=1f)return false;
            }
            if(!f.VerticalGrip(normal))return false;
            heldAtWall=true;wallFlight=false;Touch(2*normal);return true;
        }
        bool CanGrip(Sensors f,int side)=>!f.sideFace.Tilted && Abs(side)==1 && f.Grip(side) &&
            !(wallFlight && wall==side && clock<GripRepeatTime) &&
            (f.Steering?f.axisX*side>.16f:f.axisX*side>=-.25f);
        internal int WallSide=>stage==Stage.Bounce && Abs(wall)==1?wall:0;
        bool ReleasedWall(Sensors f)=>stage==Stage.Bounce && !f.held && (heldAtWall || continuous);
        bool EndWallRun(Sensors f)=>stage==Stage.Fly && continuous && !f.held &&
            (bounces>0 || withdrawing || Contact(f)!=0);
        bool softStart;
        float headingX,headingY,landingX;
        internal bool CheckLanding(Sensors f)=>Guided && !f.held && !f.grounded &&
            (ReleasedWall(f) || EndWallRun(f) || (stage==Stage.Fly && continuous && (!f.enemy || clock>.60f) && !manual && !Ready(f)) ||
             (stage==Stage.Breathe && clock+Epsilon>=Span(stage)));
        void FinishFlight(Sensors f)
        {
            if(Abs(f.landingX)<.05f){Stop();return;}
            landingX=f.x+f.landingX;
            Enter(Stage.Away);
        }
        bool continuous,engaged;
        internal int Round {get;private set;}
        internal bool Sustained=>Guided && continuous;

        internal static bool Wants(Sensors f,float x,float y)
        {
            if(!f.held || !f.Steering)return true;
            // Don't brake for a target below an up-diagonal (or its mirror).
            if(Abs(f.axisX)>.32f && Abs(f.axisY)>.32f &&
               (x*f.axisX<-.10f || y*f.axisY<-.10f))return false;
            float dot=x*f.axisX+y*f.axisY;
            return dot>0 && dot*dot>=.25f*(x*x+y*y)*(f.axisX*f.axisX+f.axisY*f.axisY);
        }
        static bool Approaching(Sensors f)=>f.enemy && Wants(f,f.dx,f.dy);
        static bool Ready(Sensors f)
        {
            if(!Approaching(f))return false;
            float approach=(f.dx*f.leadX+f.dy*f.leadY)/Math.Max(.01f,f.Distance);
            return f.Gap<=f.Edge+FlightOptions.BrakeGap.Value+Clamp(-approach,-.55f,.9f);
        }

        void Course(Sensors f)
        {
            if(f.Steering)
                Aim(f.axisX,f.axisY,1f,face,out headingX,out headingY);
            else if(Abs(headingX)+Abs(headingY)<.01f)
                headingX=face;
        }

        // Hold a line between contacts. Only a fresh instruction may override
        // an input that originally pointed INTO a surface.
        static float GripRepeatTime=>FlightOptions.GripRepeatMs.Value/1000f;
        static float StraightTime=>FlightOptions.KickStraightMs.Value/1000f;
        static float BlendTime=>FlightOptions.KickBlendMs.Value/1000f;
        static float AwayTime=>FlightOptions.ExitMs.Value/1000f;
        float inputX,inputY,kickX,kickY;
        bool pressingIn,withdrawing,lineAimed,lateSight;
        float exitSpeed,rejoinAt=-1;
        internal float ExitBudget {get;private set;}
        // Budget the movement from the blade's rim, not the centre of a boss.
        // Account for the tracked separation when the target is leaving.
        static float ExitRoom(Sensors f)
        {
            float x=f.hasEdge?f.rimX:f.dx,y=f.hasEdge?f.rimY:f.dy;
            float drift=(x*f.leadX+y*f.leadY)/Math.Max(.01f,f.Gap);
            float cap=Math.Min(FlightOptions.ExitLimit.Value,FlightSpeed*AwayTime*.5f);
            return Clamp(f.Edge+2.45f-f.Gap-Math.Max(0,drift),0,cap);
        }
        internal string CourseChange {get;private set;}
        internal float LineX=>headingX;
        internal float LineY=>headingY;
        void Remember(Sensors f)
        {
            inputX=inputY=0;
            if(f.Steering)Aim(f.axisX,f.axisY,1,face,out inputX,out inputY);
        }
        bool Unchanged(Sensors f)
        {
            if(!f.Steering)return inputX==0 && inputY==0;
            float dot=f.axisX*inputX+f.axisY*inputY;
            // Ignore stick magnitude and about 4 degrees of angular noise.
            return dot>0 && dot*dot>=.995f*(f.axisX*f.axisX+f.axisY*f.axisY);
        }
        internal Sensors FlightIntent(Sensors f)
        {
            // Target selection, the close-range brake, and obstacle contacts
            // all need the outgoing line. Preserve raw input for the next kick.
            if(Launch && f.held && pressingIn && Unchanged(f))
            {
                f.axisX=headingX;f.axisY=headingY;
            }
            return f;
        }
        void BeginKick(Sensors f,bool strike)
        {
            Remember(f);
            kickX=headingX=sx/RageSpeed;kickY=headingY=sy/RageSpeed;
            wallFlight=true;softStart=withdrawing=lineAimed=false;
            lateSight=f.held && !f.Steering && !f.enemy;
            rejoinAt=-1;ExitBudget=0;
            var surface=Abs(wall)==1?f.sideFace:f.verticalFace;
            pressingIn=f.Steering && (surface.Tilted?Toward(surface,inputX,inputY):
                (Abs(wall)==1?inputX:inputY)*Math.Sign(wall)>.16f);
            CourseChange=strike?"intercept":pressingIn?"reflect":f.Steering?"kick":"sector";
        }
        void StartLeg(Sensors f,bool first)
        {
            wallFlight=heldAtWall=lineAimed=withdrawing=false;
            softStart=!first && !f.enemy;
            rejoinAt=-1;ExitBudget=exitSpeed=0;lateSight=false;
            manual=engaged=Extended=false;stuckFor=0;BrakeReason=null;
            Remember(f);
            Course(f);
            if(!first && f.held && !f.Steering && f.enemy)
            {
                // Launch Away is a short, cancellable straight exit. Keep the
                // same enemy until the exit is over and respect contact limits.
                float x=f.hasEdge?-f.rimX:-f.dx,y=f.hasEdge?-f.rimY:-f.dy;
                if(x*x+y*y<.01f){x=-f.dx;y=-f.dy;}
                if(f.Blocked(x))x=0;
                if((y<0 && f.grounded) || (y>0 && f.roof))y=0;
                ExitBudget=ExitRoom(f);
                if(ExitBudget>.10f && x*x+y*y>.01f)
                {
                    exitSpeed=2f*ExitBudget/AwayTime;
                    Aim(x,y,1,face,out headingX,out headingY);
                    withdrawing=true;CourseChange="away";
                    Enter(Stage.Fly);return;
                }
                ExitBudget=0;
                rejoinAt=0; // Already clear: skip the redundant outward dash.
            }
            if(Ready(f))
            {
                sx=sy=0;
                engaged=true;
                face=Direction(f.dx,face);
                Brake(first?"start":"repeat");
            }
            else
            {
                if(first && f.held && f.grounded && !f.roof && !f.enemy && !f.Steering)
                    Aim(face,1,1,face,out headingX,out headingY);
                Enter(Stage.Fly);
            }
        }
        void TargetLine(Sensors f)
        {
            float x=f.dx+f.leadX,y=f.dy+f.leadY;
            if((f.grounded && y<0)||(f.roof && y>0))y=0;
            Aim(x,y,1f,face,out headingX,out headingY);
            if(!lineAimed)CourseChange=rejoinAt<0?"aim":entry?"chase":"rejoin";
            lineAimed=true;
        }
        // A target first seen after a neutral kick gets at most one small
        // correction. Never turn back into the launch surface or home per tick.
        void LateLine(Sensors f)
        {
            if(!lateSight || !f.held || !f.enemy || clock+Epsilon<FlightOptions.KickSightMs.Value/1000f)return;
            lateSight=false;
            float x=f.dx+f.leadX,y=f.dy+f.leadY;
            float forward=headingX*x+headingY*y,offset=headingX*y-headingY*x;
            if(forward<=0 || Abs(offset)<=f.Edge+.75f || Abs(offset)>forward*1.73f)return;
            float angle=Clamp((float)Math.Atan2(offset,forward),-.27925268f,.27925268f);
            float c=(float)Math.Cos(angle),s=(float)Math.Sin(angle);
            float nx=headingX*c-headingY*s,ny=headingY*c+headingX*s;
            if(nx*kickX+ny*kickY<.90f || (Abs(wall)==1?nx:ny)*Math.Sign(wall)>-.14f ||
                f.Blocked(nx) || (ny<0 && f.grounded) || (ny>0 && f.roof))return;
            headingX=nx;headingY=ny;CourseChange="sight";
        }
        void FlightVelocity(Sensors f,float dt)
        {
            if(!Unchanged(f))
            {
                Remember(f);
                wallFlight=withdrawing=lineAimed=lateSight=false;
                rejoinAt=-1;
                CourseChange=f.Steering?"steer":"coast";
            }
            if(wallFlight)
            {
                if(!f.Steering)LateLine(f);
                // Parallel inputs retain an actual clearance step on all four
                // surfaces. Blend back to the requested axis at constant speed.
                if(f.Steering && !pressingIn)
                {
                    float t=Clamp((clock-StraightTime)/BlendTime,0,1);
                    Aim(kickX+(inputX-kickX)*t,kickY+(inputY-kickY)*t,1,face,out headingX,out headingY);
                    if(t>=1-Epsilon){wallFlight=false;CourseChange="steer";}
                }
            }
            else if(!withdrawing)
            {
                if(f.held && f.Steering)
                {
                    // The saw still brakes on the approaching rim. A distant
                    // target must never tilt a manually selected straight line.
                    headingX=inputX;headingY=inputY;
                    if(entry)CourseChange="steer";
                }
                else if(Approaching(f) && (!lineAimed || !f.held))
                {
                    // Preserve short tap homing. Sustained flight fires once.
                    TargetLine(f);
                }
                else if(!f.enemy)
                {
                    lineAimed=false;
                    if(entry)CourseChange="coast";
                }
            }
            float speed=softStart?14f+(FlightSpeed-14f)*Clamp(clock/(FlightOptions.FlightRampMs.Value/1000f),0,1):FlightSpeed;
            if(withdrawing)
            {
                // Integrate the linear falloff over this tick. The final tick
                // may straddle the end of the configured exit.
                float width=Clamp(AwayTime-clock,0,dt);
                speed=exitSpeed*(width/dt)*Clamp(1-(clock+.5f*width)/AwayTime,0,1);
                speed=Math.Min(speed,ExitRoom(f)/dt);
            }
            else if(rejoinAt>=0 && !f.Steering)
                speed=8f+(FlightSpeed-8f)*Clamp((clock-rejoinAt)/(FlightOptions.RejoinMs.Value/1000f),0,1);
            sx=headingX*speed;sy=headingY*speed;
            face=Direction(sx,face);
        }

        void Pilot(Sensors f,float dt)
        {
            if(manual){Brake("manual");return;}
            if(EndWallRun(f)){FinishFlight(f);return;}
            if(withdrawing && (clock+Epsilon>=AwayTime || f.Steering || !f.enemy || ExitRoom(f)<.015f))
            {
                withdrawing=false;
                rejoinAt=f.Steering?-1:clock;
                CourseChange="coast";
            }
            f=FlightIntent(f);
            if(TryIncline(f) || TryVerticalGrip(f))return;
            int contact=Contact(f);
            int aimed=f.Steering && Abs(f.axisX)>.16f?Math.Sign(f.axisX):contact;
            if(CanGrip(f,aimed) && (f.held || !continuous))
            {
                if(!f.held && bounces>=RageBounces){Brake("bounce");return;}
                heldAtWall=f.held;wallFlight=false;Touch(aimed);return;
            }
            if(!withdrawing && Ready(f)){Brake("close");return;}
            // A long hold is also a traversal input. Release in open space
            // returns control immediately instead of forcing a stationary spin.
            if(continuous && !f.held && (!f.enemy || clock>.60f)){FinishFlight(f);return;}
            if(f.held)return;
            if(!f.enemy && clock>.13f){Brake("tap");return;}
            if(clock>.42f)
            {
                if(!f.enemy || clock+Epsilon>=.60f || Along(f.dx,f.dy)<.75f*f.Distance)
                {Brake("release");return;}
                Extended=true;
            }
            if(Abs(contact)==2 && f.VerticalGrip(contact) && clock>.001f)
            {
                if(bounces>=RageBounces)Brake("bounce");
                else{heldAtWall=false;wallFlight=false;Touch(contact);}
                return;
            }
            float dx=f.x-lastFlightX,dy=f.y-lastFlightY;
            stuckFor=dx*dx+dy*dy<dt*dt*4f?stuckFor+dt:0;
            if(stuckFor+Epsilon>=.06f)Brake("stalled");
        }

        internal float SawReserve {get;private set;}
        // Hold only depth that a confirmed second contact already earned.
        // Do not pull closer on this alone or spend it on a different body.
        internal static float KeepSecondDepth(Sensors f,float drift,float along)
        {
            if(!f.sawSecond || !f.held || !f.hasEdge || !f.enemy ||
               drift<-.03f || (f.Steering && along<-.30f))return 0;
            return Clamp(f.Edge-f.Gap,0,Math.Min(.32f,.10f*f.Edge));
        }
        float sawCoastUntil;
        // Spend part of the approach on a retreating surface before the
        // saw's speed limit takes over. Track only the current visible body.
        // The lead vector is filtered and cleared on target changes, LOS
        // loss and discontinuities. Never pull against a retreat command.
        static float FollowReserve(Sensors f,float nx,float ny,float drift)
        {
            if(!f.held || !f.hasEdge || drift<=0 ||
               (f.Steering && f.axisX*nx+f.axisY*ny<-.30f))return 0;
            // Third contact opens at 440 ms. Leave the final 60 ms to
            // the existing short-range edge correction.
            const float look=.44f-.06f;
            float ticks=look/RageTracker.LeadSeconds;
            float radial=drift*ticks, side=(f.leadY*nx-f.leadX*ny)*ticks;
            // Estimate how much distance the saw cannot cover between hits.
            // Only account for part of a crossing body's lateral movement.
            float d=Math.Max(f.Distance,f.Gap)+radial;
            float curve=(float)Math.Sqrt(d*d+side*side)-d;
            float budget=radial+.65f*curve-SawSpeed*look;
            // Even at full lead leave at least 68% of normal spacing.
            return Clamp(budget,0,Math.Min(FlightOptions.SawReserve.Value,.32f*f.Edge));
        }

        // Keep the original polygon cutting just inside the enemy's nearest
        // surface. Re-measure each physics step, even during spin and recovery.
        void EdgeVelocity(Sensors f,float dt)
        {
            bool brake=stage==Stage.Brake,spin=stage==Stage.Frenzy;
            SawReserve=0;
            // During Frenzy the aim lock cannot switch targets. Drop the
            // short coast as soon as we lose it or the player takes over.
            bool tracking=spin && !entry && f.held && !f.Steering && f.enemy &&
                f.hasEdge && !f.sawReacquired && clock+Epsilon>=.06f && clock+Epsilon<.44f;
            if(!tracking)sawCoastUntil=0;
            if(entry && brake){engaged=f.enemy;Round++;}
            if(f.held)Course(f);
            if(!f.enemy)
            {
                if(spin)
                {
                    if(f.Steering)Aim(f.axisX,f.axisY,SawSpeed,face,out sx,out sy);
                    else sx=sy=0;
                    return;
                }
                if(f.held && !brake)
                {
                    float speed=SawSpeed+6f*Clamp(clock/.12f,0,1);
                    sx=headingX*speed;sy=headingY*speed;
                }
                else if(engaged){sx=sy=0;}
                else if(brake){sx*=Retain(RageDelayDrag,dt);sy*=Retain(RageDelayDrag,dt);}
                else{float drag=Retain(RageAfterDrag,dt);sx*=drag;sy*=drag;}
                if(!brake && !f.held && f.Steering)
                    Aim(f.axisX,f.axisY,SawSpeed+(8.3f-SawSpeed)*Clamp(clock/.08f,0,1),face,out sx,out sy);
                return;
            }
            engaged=true;
            float x=f.hasEdge?f.rimX:f.dx,y=f.hasEdge?f.rimY:f.dy;
            if(x*x+y*y<.0001f){x=f.dx;y=f.dy;}
            Aim(x,y,1f,face,out float nx,out float ny);
            if(brake || (spin && entry))face=Direction(f.dx,face);
            // Pulse 3 opens at .44. Keep its rim in place for the next two
            // physics ticks too. Start backing off as the blade closes.
            float away=brake?0:Clamp(((spin?clock:clock+RageHitTime)-.48f)/.05f,0,1);
            // Keep the previous +.54 clearance after recovery even with a deeper cut.
            float error=f.Gap-(f.Edge+(SawInset+.54f)*away);
            float limit=brake?22f:spin?SawSpeed:18f;
            float left=brake?Math.Max(dt,Span(Stage.Brake)-clock):Math.Max(dt,spin?.04f:.036f);
            float drift=(f.leadX*nx+f.leadY*ny);
            if(brake || (spin && clock+Epsilon<.48f))
                SawReserve=FollowReserve(f,nx,ny,drift);
            if(tracking)
            {
                // A brief pause in an outward dash used to send us backwards
                // just as the second hit opened. Keep only the depth already
                // earned when lead disappears. Never advance on stale motion.
                // Fade the extra .12 after beat two so the final pulse
                // still uses the original .14 moving-target margin.
                float depth=f.Edge-f.Gap;
                float cap=Math.Min(.14f+.12f*Clamp((.32f-clock)/.08f,0,1),.08f*f.Edge);
                if(drift<0 || depth>.26f || f.Gap>f.Reach+.55f)sawCoastUntil=0;
                else if(drift>.03f)sawCoastUntil=clock+.08f;
                if(clock+Epsilon<sawCoastUntil)
                    SawReserve=Math.Max(SawReserve,Math.Min(cap,Math.Max(depth,1.5f*drift)));
            }
            // Two short retreats before frames 99016 and 120069 spent the
            // existing overlap during a brief change of direction or collider.
            // Stop yielding this margin as soon as the attacker comes closer.
            if(spin && clock+Epsilon>=.22f && clock+Epsilon<.48f)
                SawReserve=Math.Max(SawReserve,KeepSecondDepth(f,drift,f.axisX*nx+f.axisY*ny));
            if(SawReserve>0)
            {
                error+=SawReserve;
                // Decelerate later within the existing anticipation, never
                // faster than flight. The spinning blade keeps its original cap.
                if(brake)limit=Math.Min(FlightSpeed,limit+SawReserve/PhaseBrake);
            }
            // For a retreating target only, use a small amount of the cutting
            // margin between pulses. Never override a deliberate pull-away.
            if(spin && f.held && f.hasEdge && clock>=.06f && drift>0 &&
               (!f.Steering || f.axisX*nx+f.axisY*ny>=-.30f))
                error+=Math.Max(0,Math.Min(.14f,drift)*(1f-away)-SawReserve);
            // Reserve room for approaching bodies. The last step before
            // opening is based on measured distance, not a long extrapolation.
            float lead=brake?Clamp(drift*left/RageTracker.LeadSeconds,-.65f,Math.Min(1.2f,.28f+SawReserve)):Clamp(drift,-.45f,.14f);
            float radial=Clamp((error+lead)/left,-limit,limit);
            if(error>0)radial=Math.Min(radial,error/dt);
            if(!spin && !brake)radial=Math.Min(radial,0);
            // After confirmed second contact, spend the remaining cutting
            // margin gradually. A direction change can still move around
            // the rim. Release J for immediate unconstrained withdrawal.
            bool finish=spin && f.sawSecond && f.held && f.hasEdge &&
                clock+Epsilon<.48f && f.Gap>=f.Edge-.15f && f.Gap<=f.Reach+.55f;
            float slide=0;
            if(f.Steering && (f.held || !brake))
            {
                float along=f.axisX*nx+f.axisY*ny;
                float input=spin?SawSpeed:f.held?14f:8.3f;
                float automatic=radial;
                if(along<-.3f)radial=Math.Min(radial,along*input);
                // Let the player steer tangentially around the cutting rim.
                float side=f.axisY*nx-f.axisX*ny;
                if(!brake && Abs(side)>.32f)slide=Clamp(side,-1,1)*input;
                if(finish && along<-.30f)
                {
                    // Do not oppose a pull with inward motion. Use less
                    // outward speed as the remaining space disappears.
                    float space=f.Reach-f.Gap-FlightOptions.SawFinishMargin.Value-Math.Max(0,drift);
                    float outward=Clamp(space/Math.Max(dt,.48f-clock),0,SawSpeed);
                    // If the body is coming at us, retain its full automatic retreat.
                    radial=Math.Max(radial,Math.Min(automatic,-outward));
                }
                // A crossing input still steers. Keep more of the speed
                // budget for closure when the target outruns the saw.
                if(spin && SawReserve>0 && radial>0)
                    slide*=1f-.70f*Clamp(SawReserve/.55f,0,1);
            }
            sx=nx*radial-ny*slide;sy=ny*radial+nx*slide;
            // No jump to full retreat speed on the first tick after closing.
            float max=brake?Math.Max(23f,limit):spin?SawSpeed:SawSpeed+(18f-SawSpeed)*Clamp(clock/.08f,0,1);
            float magnitude=sx*sx+sy*sy;
            if(magnitude>max*max)
            {
                float scale=max/(float)Math.Sqrt(magnitude);sx*=scale;sy*=scale;
            }
            if((f.grounded && sy<0)||(f.roof && sy>0))sy=0;
            if(f.Blocked(sx))
            {
                sx=0;
                if(away>0 && radial<0 && !f.Steering && Abs(ny)>.18f &&
                   (ny>0?!f.grounded:!f.roof))
                    sy=-Math.Sign(ny)*Math.Min(max,Math.Min(10f,Abs(radial)));
            }
        }
    }
}
