using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using H=Knight.HeroController;
using Slash=Knight.NailSlash;
using State=Knight.HeroControllerStates;
using Direction=GlobalEnums.AttackDirection;

namespace GodhomeSage
{
    internal enum Strike { None, Air, Up, Down, Wall }

    internal sealed partial class Player : IDisposable
    {
        internal readonly H hero;
        internal readonly SageMotor motor=new SageMotor();
        internal HitShape active;
        internal readonly SlyView view;
        readonly Library lib;
        readonly tk2dSpriteAnimator animator;
        internal readonly Rigidbody2D rb;
        internal CombatTrace Trace;
        readonly BoxCollider2D box;
        readonly Plugin settings;
        readonly Collider2D[] nearby=new Collider2D[48];
        readonly RaycastHit2D[] checks=new RaycastHit2D[4];
        readonly ContactFilter2D terrain,enemies;
        PhysicsScene2D World=>rb.gameObject.scene.GetPhysicsScene2D();
        readonly Func<H,bool> canAttack;
        readonly Action<H,Direction> attack;
        readonly Action<H> cancel,reset,clearPush;
        Collider2D target;
        HealthManager victim;
        float retarget=-100;
        readonly RageTracker tracker=new RageTracker();
        readonly RageSafety safety=new RageSafety();
        readonly Action<H> doAttack=Bind<Action<H>>("DoAttack");
        static readonly Action<H> cancelSlide=Bind<Action<H>>("CancelWallsliding");
        internal void StartOffWall(State s)
        {
            if(!PilotInput || !s.wallSliding || s.touchingNonSlider || s.jumping || s.dashing || s.swimming ||
               s.inAcid || Lost(s) || hero.controlReqlinquished || !hero.acceptingInput || s.attacking ||
               !hero.wallslideDustPrefab || hero.wallSlideVibrationPlayer==null)return;
            LeaveWall(s);
        }
        internal bool PilotInput=>PhaseII && motor.Responsive;
        internal bool JDown=>PilotInput && Application.isFocused && Input.GetKeyDown(KeyCode.J);
        internal bool JHeld=>PilotInput && Application.isFocused && Input.GetKey(KeyCode.J);
        int current=-1;
        float actionTime,clipTime,phaseTime=-100,until=-100;
        float gravity,preY,steering;
        bool hurt,saved,fixedRun,hasPose,spent;
        Pose pose;
        Strike move;
        Skill pending,continueWith;
        internal bool PhaseII=>settings.Rage;
        internal bool Busy=>motor.Live;
        internal bool Owns(Slash slash)=>active!=null && active.owner==slash;
        static T Bind<T>(string name) where T:Delegate
            =>(T)Delegate.CreateDelegate(typeof(T),AccessTools.Method(typeof(H),name));
        public Player(H owner,Library library,Plugin options)
        {
            hero=owner;lib=library;settings=options;
            knockback=new Knockback(owner);
            motor.Responsive=options.Responsive.Value;
            motor.PaySecondDrop=()=>SpendI("SecondPlunge");
            animator=hero.GetComponent<tk2dSpriteAnimator>();
            rb=hero.GetComponent<Rigidbody2D>();
            box=hero.GetComponent<BoxCollider2D>();
            if(!rb || !box)throw new InvalidOperationException("Missing knight body");
            terrain=Layers(8,false);enemies=Layers(11,true);
            canAttack=Bind<Func<H,bool>>("CanAttack");
            attack=Bind<Action<H,Direction>>("Attack");
            cancel=Bind<Action<H>>("CancelAttack");
            reset=Bind<Action<H>>("ResetAttacks");
            clearPush=Bind<Action<H>>("CancelRecoilHorizontal");
            view=new SlyView(owner,lib);
        }
        static ContactFilter2D Layers(int layer,bool triggers)
        {
            var f=new ContactFilter2D{useTriggers=triggers};
            f.SetLayerMask(1<<layer);
            return f;
        }
        static bool Lost(State s)=>s==null || s.transitioning || s.recoiling || s.recoilFrozen ||
            s.dead || s.hazardDeath || s.hazardRespawning;
        bool Interrupted(State s)=>Lost(s) || hero.controlReqlinquished || s.dashing || s.backDashing ||
            s.casting || s.focusing || s.swimming || s.inAcid || s.superDashing ||
            (active!=null && (!active.owner || !s.attacking)) || (motor.skill==Skill.Dodge && s.attacking);
        internal void ClearCombo()
        {
            continueWith=Skill.None;until=-100;
        }
        void ClearAim()
        {
            target=null;victim=null;retarget=-100;
            tracker.Reset();safety.Reset();
        }
        bool Sight(Vector2 start,Vector2 dest)
        {
            return World.Linecast(start,dest,terrain,checks)==0;
        }
        bool VisibleBody(Vector2 from,Vector2 to,Collider2D body,bool guided)
        {
            if(Sight(from,to))return true;
            if(!guided || !body)return false;
            // A large body may wrap around the terrain. Only accept an
            // exposed point on its real hit shape, not a bounds intersection.
            Vector2 edge=body.ClosestPoint(from);
            return (to-edge).sqrMagnitude>.01f && Sight(from,edge);
        }
        static bool Alive(HealthManager h,Collider2D c)
            =>h && h.isActiveAndEnabled && h.hp>0 && !h.isDead && c && c.enabled && c.gameObject.activeInHierarchy;
        void Aim(ref Sensors f,Vector2 center,int facing,bool guided,bool physics)
        {
            float now=Time.fixedTime;
            bool approach=guided && (!physics || motor.stage==Stage.Fly || motor.stage==Stage.Bounce || motor.stage==Stage.Brake);
            bool flight=approach && physics && motor.stage==Stage.Fly;
            var intent=flight?motor.FlightIntent(f):f;
            bool locked=Alive(victim,target);
            if(locked)
            {
                var d=(Vector2)target.bounds.center-center;
                if((approach && motor.stage!=Stage.Brake && !SageMotor.Wants(intent,d.x,d.y)) ||
                   d.sqrMagnitude>30*30 || ((approach || now>=retarget) && !VisibleBody(center,center+d,target,guided)))locked=false;
                else if(now>=retarget)retarget=now+.08f;
            }
            if(!locked)
            {
                bool lost=!ReferenceEquals(target,null);
                tracker.Reset();
                target=null;victim=null;
                // Once the blade has opened, never choose an unrelated
                // replacement enemy as the reference for the retreat.
                if(guided && !approach)return;
                if(!lost && now<retarget && !(approach && motor.stage==Stage.Brake))return;
                retarget=now+(approach?.04f:.06f);
                int n=World.OverlapCircle(center,24f,enemies,nearby);
                float best=float.MaxValue;
                for(int i=0;i<n;i++)
                {
                    var c=nearby[i];nearby[i]=null;
                    if(!c || c.transform.IsChildOf(hero.transform))continue;
                    var h=c.GetComponentInParent<HealthManager>();
                    if(!Alive(h,c))continue;
                    // A non-damageable pierce sensor must not win over the actual boss.
                    if(guided && h.hp>=9999999 && h.name=="Pierce Dmg Receiver")continue;
                    var end=(Vector2)c.bounds.center;
                    var d=end-center;
                    float score=d.sqrMagnitude;
                    if(score>24*24)continue;
                    if(approach)
                    {
                        // Once braking, allow a replacement only within one
                        // spin's travel plus reach. Ignore distant bystanders.
                        if(physics && motor.stage==Stage.Brake && score>8.3f*8.3f &&
                           (c.ClosestPoint(center)-center).sqrMagnitude>8.3f*8.3f)continue;
                        if(!SageMotor.Wants(intent,d.x,d.y))continue;
                        if(flight && !(f.held && f.Steering) && score>Tuning.RageRange*Tuning.RageRange &&
                           motor.Along(d.x,d.y)<.4f*d.magnitude)continue;
                        score=RageTracker.Score(intent,d.x,d.y,facing);
                    }
                    else if(d.x*facing<-.5f)score*=2.25f;
                    if(score>=best || !VisibleBody(center,end,c,guided))continue;
                    best=score;target=c;victim=h;
                }
            }
            if(target)
            {
                var d=(Vector2)target.bounds.center-center;
                f.dx=d.x;f.dy=d.y;f.enemy=true;
                if(guided)
                {
                    Vector2 rim=target.ClosestPoint(center)-center;
                    f.hasEdge=true;f.rimX=rim.x;f.rimY=rim.y;
                }
                if(guided && physics)
                {
                    tracker.Measure(ref f,center.x+d.x,center.y+d.y,Time.fixedDeltaTime);
                    if((f.leadX!=0 || f.leadY!=0) && !Sight(center,center+d+new Vector2(f.leadX,f.leadY)))
                        f.leadX=f.leadY=0;
                }
            }
        }
        static HealthManager PoolOf(HealthManager h)=>h && h.SendDamageTo?h.SendDamageTo:h;
        // A real second hit can outlive the aim collider (boss switches
        // poses). Borrow a visible collider of that exact pool for a tick.
        // Never rewrite the flight/exit lock or retarget to another enemy.
        void SawContinuity(ref Sensors f,Vector2 center)
        {
            var pool=active?.SawSecond;
            if(!pool || pool.hp<=0 || pool.isDead || !pool.isActiveAndEnabled)return;
            if(f.enemy)
            {
                f.sawSecond=f.hasEdge && PoolOf(victim)==pool;
                return;
            }
            float reach=f.Reach+.55f,best=reach*reach;
            int count=World.OverlapCircle(center,reach,enemies,nearby);
            for(int i=0;i<count;i++)
            {
                var c=nearby[i];nearby[i]=null;
                if(!c || c.transform.IsChildOf(hero.transform))continue;
                var h=c.GetComponentInParent<HealthManager>();
                if(!Alive(h,c) || PoolOf(h)!=pool || (h.hp>=9999999 && h.name=="Pierce Dmg Receiver"))continue;
                var rim=c.ClosestPoint(center)-center;
                if(rim.sqrMagnitude>=best || !Sight(center,center+rim))continue;
                best=rim.sqrMagnitude;
                var d=(Vector2)c.bounds.center-center;
                f.enemy=f.hasEdge=f.sawSecond=f.sawReacquired=true;
                f.dx=d.x;f.dy=d.y;f.rimX=rim.x;f.rimY=rim.y;
            }
        }
        bool Surface(Vector2 c,Vector2 size,Vector2 dir,float distance)
            =>World.BoxCast(c,size,0,dir,distance,terrain,checks)>0;
        Sensors Read(bool aim,bool physics,bool guided)
        {
            var s=hero.cState;
            Vector2 v=rb.linearVelocity, p=rb.position;
            var f=new Sensors{x=p.x,y=p.y,vx=v.x,vy=physics?preY:v.y,
                              axisX=physics?steering:hero.move_input,axisY=hero.vertical_input,grounded=s.onGround};
            var g=GameManager.UnsafeInstance;
            if(g && g.inputHandler!=null && g.inputHandler.inputActions!=null)
            {
                var a=g.inputHandler.inputActions;
                Vector2 axis=a.MoveVector.Vector;
                f.axisX=axis.x;f.axisY=axis.y;f.held=a.Attack.IsPressed;
            }
            if(guided)
            {
                f.held=f.held || JHeld;
                f.reach=active?.SpinRadius??Tuning.Radius;
                if(!f.Steering && Application.isFocused)
                {
                    f.axisX=(Input.GetKey(KeyCode.RightArrow)?1:0)-(Input.GetKey(KeyCode.LeftArrow)?1:0);
                    f.axisY=(Input.GetKey(KeyCode.UpArrow)?1:0)-(Input.GetKey(KeyCode.DownArrow)?1:0);
                }
            }
            if(physics)
            {
                var b=box.bounds;
                Vector2 mid=b.center;
                var horizontal=new Vector2(.04f,b.size.y*.74f);
                var vertical=new Vector2(b.size.x*.78f,.04f);
                f.right=Surface(mid,horizontal,Vector2.right,b.extents.x+.055f);
                f.left=Surface(mid,horizontal,Vector2.left,b.extents.x+.055f);
                f.grounded=Surface(mid,vertical,Vector2.down,b.extents.y+.05f) ||
                    (motor.stage==Stage.Stab && s.onGround && Mathf.Abs(f.vy)<.1f && !s.jumping && !s.doubleJumping);
                f.roof=Surface(mid,vertical,Vector2.up,b.extents.y+.05f);
                if(guided && (motor.stage==Stage.Fly || motor.stage==Stage.Bounce))
                {
                    FlightContacts(b,ref f);
                }
                if(motor.stage==Stage.Approach)
                    f.edge=!Surface(mid+Vector2.right*motor.face*(b.extents.x+.6f),vertical,Vector2.down,b.extents.y+.45f);
            }
            if(physics && motor.ReadThird)ThirdTarget(ref f,p+new Vector2(0,view.PivotY));
            else if(physics && motor.ReadEarly)EarlyTarget(ref f,p+new Vector2(0,view.PivotY));
            else if(aim)
            {
                var center=p+new Vector2(0,view.PivotY);
                Aim(ref f,center,Busy?motor.face:(s.facingRight?1:-1),guided,physics);
                if(physics && guided && f.held && motor.stage==Stage.Frenzy && motor.clock<.48f)
                    SawContinuity(ref f,center);
            }
            return f;
        }
        internal void Release(Slash slash)
        {
            if(verticalBlade!=null && ReferenceEquals(verticalBlade.owner,slash))CloseVertical();
            if(ReferenceEquals(sideNail,slash))CloseSide();
            if(ReferenceEquals(slash,recoveryNail))recoveryNail=null;
            Trace?.NativeEnd(slash);
            if(masked==slash)Unmask();
            if(Owns(slash))End(false,false);
        }
        void End(bool finished,bool resetNail=true,string reason=null,float returnX=0f)
        {
            if(motor.Stationary)FinishManualSaw();
            var h=active;
            bool live=Busy || h!=null || saved;
            if(live && Trace!=null)
            {
                var state=hero?hero.cState:null;
                string why=reason??(finished?"complete":state==null?"detached":state.dead || state.hazardDeath?"death":
                    state.recoiling || state.recoilFrozen?"damage":state.transitioning?"transition":hero.controlReqlinquished?"locked":
                    state.dashing || state.backDashing?"dash":state.casting?"casting":state.focusing?"focus":
                    !resetNail?"nail_release":"interrupted");
                Trace.Finish(finished?"end":"cancel",why);
            }
            CancelGuardLead();
            if(dropQueued)Trace?.LostDrop();
            active=null;dropQueued=false;ClearCounter();
            motor.Stop();ClearAim();hasPose=false;fixedRun=false;
            if(!finished){ClearCombo();stride.Clear();}
            if(!live)return;
            current=-1;
            if(!finished)view.StopEffects();
            else view.Trail(SageFx.None);
            try
            {
                if(saved && rb)
                {
                    var s=hero?hero.cState:null;
                    rb.gravityScale=gravity;
                    if(!Lost(s) && !s.casting && !s.dashing && !s.backDashing && !hero.controlReqlinquished)
                    {
                        var v=rb.linearVelocity;
                        rb.linearVelocity=new Vector2(returnX,pose.useY?Mathf.Clamp(v.y,-20f,0):v.y);
                    }
                }
            }
            finally
            {
                saved=false;
                if(h!=null)
                {
                    try
                    {
                        if(resetNail && hero && hero.cState!=null && hero.cState.attacking)
                        {
                            if(h.owner)cancel(hero);
                            else reset(hero);
                        }
                        else if(resetNail && h.owner)h.owner.CancelAttack();
                    }
                    finally{h.Dispose();}
                }
            }
        }
        void Start(Skill skill,int face)
        {
            ClearCounter();ResetInk();ClearAim();feet.Reset();stride.Clear();view.ClearArt();
            bool stationary=pending==Skill.Rage;
            var f=Read(!stationary && skill!=Skill.Third && skill!=Skill.Dodge,false,
                !stationary && motor.Responsive && skill==Skill.Rage);
            motor.AllowAirSpin=!spent;
            if(stationary){motor.StartSaw(face,f);rb.linearVelocity=Vector2.zero;}
            else if(pendingAirDrop)
            {
                StopAscent();motor.StartDrop(face,f);
            }
            else motor.Start(skill,face,f);
            if(Tapping)motor.CreditDraw(tapCredit,Time.fixedDeltaTime);
            if(pendingAirDrop)Trace?.BeginLink(f);
            else Trace?.Begin(skill,pending!=Skill.None,f);
            gravity=rb.gravityScale;
            saved=true;hasPose=false;pose=default;
            move=Strike.None;current=-1;phaseTime=-100;ClearCombo();
        }
        public void Begin(Slash slash)
        {
            if(!hero || !slash)return;
            bool horizontal=slash==hero.normalSlash || slash==hero.alternateSlash;
            if(!horizontal && slash!=hero.upSlash && slash!=hero.downSlash && slash!=hero.wallSlash)return;
            var s=hero.cState;
            if(Lost(s) || hero.controlReqlinquished || !hero.acceptingInput || s.casting || s.focusing)return;
            if(Busy)End(false,false);
            ResetRecoveryInput();
            float now=Time.time;
            // A dash clears the combo. The next attack follows the normal
            // ground/air rules unless F7 or an explicit art selected the move.
            if(horizontal && !s.swimming && !s.inAcid && (s.onGround || PhaseII || pending!=Skill.None))
            {
                Skill skill=pending;
                // Only a confirmed I launch carries a pending skill. F7+J
                // uses the same Rage motor without paying for a manual saw.
                if(skill!=Skill.None && !SpendI(skill==Skill.Rage?"Saw":"Plunge"))
                {
                    cancel(hero);
                    return;
                }
                if(skill==Skill.None)
                {
                    if(PhaseII)skill=Skill.Rage;
                    else if(now<=until && continueWith!=Skill.None)skill=continueWith;
                    else skill=Skill.First;
                }
                active=new HitShape(slash,view.PivotY,settings.Reach.Value/1.2f);
                Start(skill,s.facingRight?1:-1);
                return;
            }
            ResetInk();
            move=horizontal?Strike.Air:slash==hero.upSlash?Strike.Up:slash==hero.downSlash?Strike.Down:Strike.Wall;
            recoveryNail=slash;
            Trace?.BeginNative(move,slash);
            phaseTime=-100;actionTime=now;ClearCombo();
            PrepareInk(slash,s);
            if(move==Strike.Air || move==Strike.Wall)OpenSide(slash,s);
            view.Say(move==Strike.Down?2:1,settings.Volume.Value);
        }
        public void Reset()
        {
            CancelMap(true);
            ClearArtHits();
            if(hurtTrigger)SyncHurtbox(BodyMark.Stand);
            ResetRecoveryInput();ResetGuard();CloseCyclone("cancel");recovery=default;ResetClashes();ResetPlungeGuard();ResetLink();waitForRelease=false;
            EndGesture("reset");challengeClip=strongAlias=false;
            ResetWater();ClearIntent();Trace?.Finish("cancel","reset");
            airBackhand=false;ResetInk();End(false);pending=Skill.None;move=Strike.None;current=-1;phaseTime=-100;spent=false;
            view.StopEffects();
        }
        public void Dispose()
        {
            try{Reset();}
            finally
            {
                try{ReleaseHurtbox();}
                finally{view.Dispose();}
            }
        }
        static bool Pressed(KeyCode key)=>key!=KeyCode.None && Input.GetKeyDown(key);
        internal void PollChoice()
        {
            var s=hero.cState;var g=GameManager.UnsafeInstance;
            if(!g || s==null || g.isPaused || s.isPaused || Time.timeScale<.01f ||
               g.inputHandler==null || g.inputHandler.inputActions==null || !Application.isFocused)
            {StopChoice("cancel");return;}
            bool valid=!Lost(s) && hero.acceptingInput && !hero.controlReqlinquished &&
                g.IsGameplayScene() && g.GameState==GlobalEnums.GameState.PLAYING &&
                !g.IsInSceneTransition && !g.IsLoadingSceneTransition && !g.RespawningHero &&
                g.playerData!=null && !g.playerData.isInventoryOpen && !InGameCutsceneInfo.IsInCutscene;
            var a=g.inputHandler.inputActions;
            if(valid && upPress && a.MoveVector.Vector.y>.45f)upHeldAt=Time.timeAsDouble;
            UpdateChoice(a.Attack.IsPressed,valid || WaterCharging,Time.timeAsDouble);
        }
        internal bool Controls()
        {
            var s=hero.cState;var g=GameManager.UnsafeInstance;
            if(!g || g.isPaused || s==null || s.isPaused){ResetLink();return true;}
            bool stopped=CheckFlightBreak(s);
            if(Busy && Interrupted(s))End(false);
            if(Lost(s) || !g.IsGameplayScene() ||
                g.GameState!=GlobalEnums.GameState.PLAYING || !g.HasFinishedEnteringScene ||
                g.IsInSceneTransition || g.IsLoadingSceneTransition || g.RespawningHero ||
                g.playerData==null || g.playerData.isInventoryOpen || InGameCutsceneInfo.IsInCutscene ||
                g.inputHandler==null || g.inputHandler.inputActions==null){ResetLink();return true;}
            var a=g.inputHandler.inputActions;
            if(stopped)return true;
            ProbeRepeat();
            if(IsBraced){if(guard==GuardPose.Recover)GuardKey();return false;}
            bool movement=a.Jump.WasPressed || a.Dash.WasPressed;
            if(Time.timeScale<.01f)
            {
                // Hitstop is not a pause. The checks above already exclude
                // paused gameplay, transitions, menus and lost control.
                bool j=a.Attack.WasPressed || JDown;
                if(Application.isFocused && hero.acceptingInput && !hero.controlReqlinquished && Busy)
                {
                    if(!j && !movement && Input.GetKeyDown(KeyCode.I) &&
                       !Pressed(settings.EvadeKey.Value) && !Pressed(settings.PhaseKey.Value))
                    {
                        int dir=IDirection(true,a.MoveVector.Vector.y);
                        if(dir==0 && GuardKey())return false;
                        // A horizontal nail recoil lasts into hitstop. Actual
                        // player damage has already been excluded by Lost().
                        if(motor.CanFreezeDrop(dir,s.onGround) && active!=null && !dropQueued)
                        {
                            if(!CanRequestI(dir,s.onGround))return false;
                            // Keep the second swing's normal leap queue. Only
                            // an airborne spin can go directly to the descent.
                            if(NormalSecond)
                            {
                                if(!Returning && !InNativeRecovery() && DirectionalArt(dir))return false;
                            }
                            else if(QueueDrop())return false;
                        }
                    }
                    if(!movement && (dropQueued || bladeI.Pending))
                    {
                        if(dropQueued && motor.stage==Stage.Rise)Trace?.HoldFourth();
                        return false;
                    }
                }
                if(FrozenClash(j,movement))return false;
                ResetLink();return true;
            }
            if(GuardKey())return false;
            bool ignoreJ=DropInput(a.Attack.IsPressed || JHeld,a.Attack.WasPressed || JDown);
            bool attackPressed=!ignoreJ && a.Attack.WasPressed;
            bool pilotJ=!ignoreJ && JDown;
            bool conflict=movement || attackPressed || pilotJ ||
                Pressed(settings.EvadeKey.Value) || Pressed(settings.PhaseKey.Value);
            int dirI=IDirection(!conflict && Application.isFocused && Input.GetKeyDown(KeyCode.I),a.MoveVector.Vector.y);
            if(dirI!=0 && (Returning || motor.InRecovery || InNativeRecovery()))
            {Trace?.Route(CombatTrace.Art,"recovery");return false;}
            if(dirI>0 && SawCooldownRemaining>0)
            {Trace?.Route(CombatTrace.Art,"saw_cooldown");return false;}
            // Check the price before interrupting an art or replacing a queue.
            if(dirI!=0 && !CanRequestI(dirI,s.onGround))return false;
            bool airDrop=dirI<0 && !s.onGround && !NormalSecond;
            if(!Busy && CycloneInput(attackPressed || pilotJ || airDrop,movement,airDrop))return false;
            if(!hero.acceptingInput || hero.controlReqlinquished)return true;
            if(Pressed(settings.PhaseKey.Value) && !s.dashing && !s.casting && !s.focusing && !s.wallSliding && !s.nailCharging)
            {
                ResetLink();Trace?.Route(CombatTrace.Phase,"phase");
                if(Busy)End(false,true,"phase");
                ClearCombo();
                settings.Phase(!PhaseII);
                Trace?.Accept(CombatTrace.Phase,"Phase");
                phaseTime=Time.time;
                if(PhaseII)view.Say(21,settings.Volume.Value,true);
                return false;
            }
            if(settings.resumeReason!=null && Application.isFocused &&
               ResumeFlight(!ignoreJ && (a.Attack.IsPressed || JHeld),movement || dirI!=0 ||
                   Pressed(settings.EvadeKey.Value)))return false;
            if(dirI!=0)
            {
                if(!DirectionalArt(dirI))Trace?.Route(CombatTrace.Art,"blocked");
                return false;
            }
            // When J already drives the game's Attack action the game owns
            // the press and queue. A separately bound J is an F7-only shortcut.
            bool directJ=pilotJ && !a.Attack.IsPressed && !a.Attack.WasPressed &&
                !a.Jump.WasPressed && !a.Dash.WasPressed && !s.nailCharging &&
                !s.swimming && !s.inAcid && !s.casting && !s.focusing && !s.superDashing;
            if(Busy)
            {
                if(a.Jump.WasPressed || a.Dash.WasPressed)
                {
                    Trace?.Forward(true);
                    End(false,true,a.Jump.WasPressed?"jump":"dash");
                    return true;
                }
                if(!attackPressed && !directJ)return false;
                if(!FreeSpinAttack()){QueueJ();return false;}
            }
            if(directJ && canAttack(hero))
            {
                Trace?.Forward(false);doAttack(hero);return false;
            }
            if(ChoosePress(s,attackPressed,a.Attack.IsPressed,a.Jump.WasPressed,a.Dash.WasPressed,a.MoveVector.Vector))return false;
            Trace?.Forward(false);
            if(a.Jump.WasPressed || a.Dash.WasPressed || a.Attack.WasPressed || !s.onGround || s.wallSliding ||
               s.nailCharging || s.swimming || s.inAcid || s.casting || s.focusing || s.superDashing)return true;
            if(!Pressed(settings.EvadeKey.Value))return true;
            if(!canAttack(hero))
            {
                Trace?.Route(CombatTrace.Evade,"blocked");
                return true;
            }
            Trace?.Route(CombatTrace.Evade,"special");
            Start(Skill.Dodge,s.facingRight?1:-1);
            return false;
        }
        internal void BeforeFixed()
        {
            fixedRun=false;
            if(!Busy)return;
            var s=hero.cState;
            if(s!=null && (s.isPaused || Time.timeScale<.01f))return;
            if(CheckFlightBreak(s))return;
            if(Interrupted(s)){End(false);return;}
            preY=rb.linearVelocity.y;steering=hero.move_input;hero.move_input=0;
            fixedRun=true;
        }
        internal void Physics()
        {
            VerticalPhysics();
            SidePhysics();
            if(!fixedRun)return;
            fixedRun=false;
            hero.move_input=steering;
            if(!Busy)return;
            var s=hero.cState;
            if(Interrupted(s)){End(false);return;}
            ApplyStep(Read(motor.UsesTarget,true,motor.Guided));
        }
        void ApplyStep(Sensors f)
        {
            var s=hero.cState;
            bool pilot=motor.Guided;
            bool sawExit=motor.Stationary && motor.stage==Stage.Breathe;
            if(motor.Responsive && motor.skill==Skill.Third)f.freeSpeed=ExitSpeed(s);
            if(motor.CheckLanding(f))f.landingX=safety.Landing(World,box,f);
            bool movingExit=motor.Responsive &&
                ((motor.stage==Stage.Recover && (motor.skill==Skill.First || motor.skill==Skill.Second)) ||
                 (motor.stage==Stage.Land && motor.skill==Skill.Third));
            if(dropQueued && !motor.HoldForSpin)ChainDrop(f);
            var p=StepWithFourth(ref f,Time.fixedDeltaTime);
            // Keep the first step if the queued dive can no longer be paid.
            if(dropQueued && Busy && !motor.HoldForSpin && ChainDrop(f))
                p=StepWithFourth(ref f,Time.fixedDeltaTime);
            if(!Busy)
            {
                // The controller's normal movement was suppressed for this tick only.
                // Return control without inserting a zero-velocity frame between steps.
                float carry=movingExit && f.grounded && Mathf.Abs(f.axisX)>.25f && !f.Blocked(f.axisX)?
                    Mathf.Clamp(f.axisX,-1,1)*ExitSpeed(s):0f;
                // Keep only the previous safe speed if the same direction is
                // still held. Stop() clears the manual route on the exit tick.
                if(sawExit && hasPose && Mathf.Abs(f.axisX)>.25f && pose.vx*f.axisX>0 && !f.Blocked(f.axisX))
                    carry=pose.vx;
                if(sawExit)FinishManualSaw();
                End(true,true,null,carry);
                if(pilot && rb)rb.linearVelocity=Vector2.zero;
                return;
            }
            var motion=f;
            float requestedX=p.vx,requestedY=p.useY?p.vy:rb.linearVelocity.y;
            if(motor.Guided || motor.Stationary)
            {
                if(motor.Guided)motor.DepartBank(ref motion,p);
                else motion.held=false; // only brake toward hazards, never lift on held J
                safety.Apply(World,box,motor.stage,motion,ref p,Time.fixedDeltaTime);
            }
            if(motor.stage==Stage.Rise && motor.ThirdAdjusted)
                safety.LimitThird(World,box,ref p,Time.fixedDeltaTime);
            if(p.starts)
            {
                if(motor.stage==Stage.Rise)spent=true;
                if(motor.stage==Stage.Land)spent=false;
                if(motor.stage==Stage.Draw2 || motor.stage==Stage.Draw3 || motor.stage==Stage.Rise || motor.stage==Stage.Crouch)ClearCombo();
                if(motor.stage==Stage.Recover && (motor.skill==Skill.First || motor.skill==Skill.Second))
                {
                    until=Time.time+settings.Window.Value;
                    continueWith=motor.skill==Skill.First?Skill.Second:Skill.Third;
                }
                if(motor.PlungeLanded){LandPlunge();view.Flash(56);}
                if(motor.stage==Stage.CycStart)view.Flash(55);
            }
            if(p.facing>0 && !s.facingRight)hero.FaceRight();
            if(p.facing<0 && s.facingRight)hero.FaceLeft();
            if(s.recoilingLeft || s.recoilingRight)clearPush(hero);
            if(p.useY)hero.ResetHardLandingTimer();
            rb.gravityScale=p.gravity>=0?p.gravity:gravity;
            rb.linearVelocity=new Vector2(motion.Blocked(p.vx)?0:p.vx,p.useY?p.vy:rb.linearVelocity.y);
            MotionDust(motor.stage,p.starts,f.grounded,Mathf.Abs(rb.linearVelocity.x)>.01f);
            if(p.voice>=0)view.Say(p.voice,settings.Volume.Value,true,p.voicePitch);
            if(p.sound>=0)view.Sound(p.sound,settings.SoundVolume.Value,p.pitch);
            if(p.second>=0)view.Sound(p.second,settings.SoundVolume.Value,p.secondPitch);
            pose=p;hasPose=true;
            active?.Set(p.blade,p.facing,p.elapsed);
            bool changed=(motor.stage==Stage.Rise || ((PhaseII || motor.Stationary) && motor.stage==Stage.Frenzy)) && active!=null && active.SetBeat(p.beat);
            // The targeting pass can skip a free spin. Record the radius
            // of the live shape even without a lock, after movement is final.
            if(motor.InSpin && active!=null)f.reach=active.SpinRadius;
            Trace?.Motor(f,p.blade);
            Trace?.MotionWindow(f,p,requestedX,requestedY,motion.Blocked(p.vx));
            if(changed && motor.stage==Stage.Rise)Trace?.ThirdBeat(p.beat,f,p);
            else if(changed)Trace?.SawBeat(p.beat,motor.Round,f);
            if(motor.Guided || motor.Stationary)Trace?.Guard(safety);
            if(motor.stage==Stage.Rise && p.beat>=2)active?.RetryThird(this);
            else if(motor.Stationary && motor.stage==Stage.Frenzy && p.beat>0)
                active?.RetryThird(this,true);
            else if(Balance.Plunging(motor.skill,motor.stage,p.blade))
                active?.RetryDive(this);
        }
        internal static int AttackFrame(Strike s,float t)
        {
            switch(s)
            {
                case Strike.Air:
                case Strike.Wall:return t<.024f?59:t<.101f?49:t<.16f?51:t<.212f?54:t<.26f?63:t<.31f?64:62;
                case Strike.Up:case Strike.Down:return VerticalFrame(s==Strike.Up,(int)(t/.02f),t);
                default:return 7;
            }
        }
        internal static int Select(State s,string anim,bool charged,bool running,float fall)
        {
            if(s.dead || s.hazardDeath || anim=="Death" || anim=="Stun")return 9;
            if(s.recoiling || s.recoilFrozen || anim=="Recoil")return 8;
            if(s.spellQuake)return 6;
            if(s.dashing || s.shadowDashing || s.superDashing || anim=="SD Dash")return 35;
            if(s.backDashing)return 3;
            switch(anim)
            {
                case "NA Cyclone Start":return 27;
                case "NA Cyclone":return 2;
                case "NA Cyclone End":return 26;
                case "NA Big Slash":return 30;
                case "NA Dash Slash":return 36;
                case "Sit":case "Sit Idle":case "Sit Lean":case "Sleep":case "Get Down":
                case "Sit Fall Asleep":case "Sitting Asleep":case "Wake To Sit":case "Respawn Wake":
                case "Sit Map Open":case "Sit Map Close":case "Map Update":return 45;
                case "GetUpToIdle":case "Wake Up Ground":return 46;
                case "SD Charge Ground":case "DN Slash Antic":return 29;
                case "SD Wall Charge":return 34;
                case "DN Slash":return 18;
                case "Focus":case "Focus Get":case "Focus Get Once":return 10;
                case "Focus End":return 46;
                case "HardLand":case "Land":case "Dash Down Land":case "Super Hard Land":return 42;
                case "Turn":case "TurnToIdle":return 15;
                case "Map Idle":return 10;
                case "Fireball1 Cast":case "Fireball2 Cast":case "Fireball":case "Scream":return 48;
            }
            if (s.casting)return 48;
            if (s.focusing)return 10;
            if (s.wallSliding)return charged?34:33;
            if (s.doubleJumping || s.jumping || s.wallJumping)return 4;
            if (s.falling || !s.onGround)return fall<-.15f?37:4;
            if (running || anim=="Run" || anim=="Sprint" || anim=="Walk" || anim=="Map Walk")return 16;
            if (charged)return 29;
            if (s.lookingDownAnim)return 45;
            if (s.lookingUpAnim)return 48;
            return 1;
        }
        public void Tick()
        {
            if(!guardBox)SyncHurtbox();
            var s=hero.cState;
            if(s==null || s.isPaused){feet.Reset();stride.Clear();return;}
            float now=Time.time;
            CheckFlightBreak(s);
            if(Busy && Interrupted(s))End(false);
            if(s.dashing && !hero.dashingDown)ClearCombo();
            if(Lost(s))
            {
                if(!hurt && (s.recoiling || s.dead))view.Say(s.dead?20:18,settings.Volume.Value,true);
                hurt=true;ClearCombo();move=Strike.None;phaseTime=-100;
            }
            else hurt=false;
            if(Lost(s) || s.swimming || s.inAcid)airBackhand=false;
            if(s.onGround && !Busy)spent=false;
            Color tint=s.shadowDashing?new Color(.6f,.47f,.83f,.82f):
                s.invulnerable && (int)(now*18)%2==0?new Color(1f,1f,1f,.52f):Color.white;
            string anim=animator && animator.CurrentClip!=null?animator.CurrentClip.name:"";
            CheckGesture(s,anim);
            if(GuardTick(tint)){stride.Clear();return;}
            if(Busy)
            {
                if(hasPose && motor.stage==Stage.Recover &&
                   (motor.skill==Skill.First || motor.skill==Skill.Second))
                    stride.Note(LastPose.Slash,Time.timeAsDouble);
                else stride.Clear();
                if(hasPose)
                {
                    if(motor.stage==Stage.Rise)view.PinTakeoff();
                    int frame=MotorCel();
                    int light=pose.fx>=0?lib.clips[pose.fx].Sample(pose.fxTime):-1;
                    if(pose.slopeSide!=0)view.SlopePose(frame,pose.slopeSide,pose.gripNormal,pose.gripPoint-rb.position,tint);
                    else if(pose.surfaceY!=0)view.SurfacePose(frame,pose.surfaceY,pose.planeY-rb.position.y,tint);
                    else if(pose.clip==33 && motor.Guided)view.WallPose(frame,pose.planeX,tint);
                    else if(motor.stage==Stage.Stab && pose.clip==6 && !motor.Fourth)view.PlungePose(pose.elapsed,tint);
                    else view.Draw(frame,1f,light,pose.fx,tint,pose.angle);
                }
                return;
            }
            NativeDust(s,anim);
            int artCode=Lost(s)?0:view.ArtCode(anim);
            if(Returning && artCode!=0)returnEdgeSeen=true;
            if(artCode!=0 && view.NativeArt(artCode,now,tint))
            {
                stride.Clear();
                if(current!=artCode){ClearCombo();view.Say(3,settings.Volume.Value);current=artCode;clipTime=now;}
                return;
            }
            view.ClearArt();
            if(!Lost(s) && DrawCounterAntic(tint)){stride.Clear();return;}
            if(Preview(s,tint)){stride.Clear();return;}
            float t=now-actionTime;
            if(DrawSwing(s,now,t,tint))
            {
                if(move==Strike.Air && airStroke)stride.Note(LastPose.AirCut,Time.timeAsDouble);
                else stride.Clear();
                return;
            }
            if(move!=Strike.None && s.attacking && t>=0 && t<.40f)
            {
                stride.Clear();
                view.Draw(AttackFrame(move,t),move==Strike.Wall?-1f:1f,-1,0,tint);
                current=-1;return;
            }
            move=Strike.None;
            float roar=now-phaseTime;
            if(roar>=0 && roar<(PhaseII?.69f:.25f) && s.onGround && !s.attacking && !s.casting && !s.focusing && !s.dashing && Mathf.Abs(hero.move_input)<.2f)
            {
                stride.Clear();
                int roarClip=PhaseII?(roar<Tuning.RageRoarFirst?47:48):43;
                view.Draw(lib.clips[roarClip].Sample(roarClip==48?roar-Tuning.RageRoarFirst:roar),1,-1,0,tint);
                current=-1;return;
            }
            phaseTime=-100;
            bool charged=s.nailCharging && ((hero.artChargeEffect && hero.artChargeEffect.activeSelf) ||
                                             (hero.artChargedEffect && hero.artChargedEffect.activeSelf));
            Vector2 velocity=rb?rb.linearVelocity:Vector2.zero;
            if(DrawChallenge(now,tint)){stride.Clear();return;}
            if(challengeClip || ChallengeEnd(anim) || (strongAlias && anim=="Roar Lock"))anim="Idle";
            if(DrawStride(s,anim,velocity,charged,tint))return;
            if(DrawNamed(s,anim,charged,velocity,now,tint))return;
            int code=Select(s,anim,charged,Mathf.Abs(velocity.x)>.5f,velocity.y);
            // Free flight switches between two clips with the same
            // three-cel loop. Zero vertical speed isn't a new takeoff.
            if(code==4 && !s.jumping && !s.doubleJumping && !s.wallJumping &&
               (current==37 || (current!=4 && velocity.y<=.15f)))code=37;
            if(code!=current)
            {
                if(code==30 || code==36 || code==2)
                {
                    // KIS already plays SD Sharp Flash on native art release.
                    ClearCombo();view.Say(3,settings.Volume.Value);
                }
                if(code==45 && anim=="Sit Idle")view.Say(19,settings.Volume.Value);
                if(code==37 && current==4)
                {
                    // Jump = 18,29,(19,22,25). Fall = (19,22,25).
                    clipTime=Mathf.Min(now,clipTime+2f/lib.clips[4].rate);
                }
                else
                {
                    clipTime=now;
                    if(code==4 && box && box.enabled)
                    {
                        // Frame 18's nail extends 70 pixels below the feet.
                        // Skip it at takeoff if terrain would hide the tip.
                        var b=box.bounds;
                        if(Surface(b.center,new Vector2(b.size.x*.72f,.05f),Vector2.down,b.extents.y+1.12f))
                            clipTime-=1.001f/lib.clips[4].rate;
                    }
                }
                current=code;
            }
            float elapsed=Mathf.Max(0,now-clipTime);
            int id=lib.clips[code].Sample(elapsed);
            int effect=-1;
            if(code==30)
            {
                effect=id;
                id=elapsed<.045f?37:elapsed<.102f?52:elapsed<.17f?53:elapsed<.27f?46:62;
            }
            if(code==36)
            {
                effect=id;
                id=elapsed<.038f?59:elapsed<.1f?49:elapsed<.165f?51:54;
            }
            if(code==35 && hero.dashingDown)id=23;
            view.Draw(id,1f,effect,code,tint);
            if(code==8 || code==10 || code==45 || code==46)
                view.CompletePose(code,id,code==45 && MotionTable.Seated(MotionTable.Named(anim)),tint);
        }
    }
}
