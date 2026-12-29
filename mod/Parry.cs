using System;
using GlobalEnums;
using HutongGames.PlayMaker.Actions;
using GlobalSettings;
using HarmonyLib;
using HutongGames.PlayMaker;
using KIS.Utils;
using UnityEngine;
using H=Knight.HeroController;
using State=Knight.HeroControllerStates;

namespace GodhomeSage
{
    internal enum GuardPose { None, Ready, Contact, Recover }

    public sealed partial class Plugin
    {
        void InstallParry()
        {
            // Capture the enemy hit before KIS maps environment and quick hazards.
            HarmonyMethod Early(string name)=>new HarmonyMethod(typeof(Plugin),name){priority=Priority.First+50};
            hooks.Patch(AccessTools.DeclaredMethod(typeof(H),"TakeDamage"),prefix:Early(nameof(GuardKnight)));
            hooks.Patch(AccessTools.DeclaredMethod(typeof(global::HeroController),"TakeDamage"),prefix:Early(nameof(GuardProxy)));
            hooks.Patch(AccessTools.DeclaredMethod(typeof(global::HeroController),"CheckParry",new[]{typeof(DamageHero)}),
                prefix:Early(nameof(GuardForced)));
            hooks.Patch(AccessTools.DeclaredMethod(typeof(GetHeroCState),"DoAction"),prefix:Early(nameof(BeforeWounderFlag)));
            hooks.Patch(AccessTools.DeclaredMethod(typeof(CanHeroTakeDamage),"OnEnter"),prefix:Early(nameof(BeforeWounder)));
            hooks.Patch(AccessTools.DeclaredMethod(typeof(H),"LookForInput"),prefix:Patch(nameof(GuardMovement)));
        }
        static bool GuardMovement(H __instance)=>Get(__instance)?.IsBraced!=true;
        static bool GuardKnight(H __instance,GameObject __0,int __2,int __3)
            =>__2<=0 || !Intercept(Get(__instance),__0,__3,"knight");
        static bool GuardProxy(global::HeroController __instance,GameObject __0,int __2,HazardType __3,DamagePropertyFlags __4)
            =>__2<=0 || (__4&DamagePropertyFlags.Self)!=0 ||
                __instance!=global::HeroController.UnsafeInstance || !Intercept(instance?.player,__0,(int)__3,"proxy");
        static bool GuardForced(global::HeroController __instance,DamageHero __0)
            =>!__0 || !__0.forceParry || !__0.isActiveAndEnabled ||
                __instance!=global::HeroController.UnsafeInstance || !Intercept(instance?.player,__0.gameObject,(int)__0.hazardType,"forced");
        static bool Intercept(Player p,GameObject source,int kind,string route)
        {
            if(p==null || !instance.selected || !p.hero || !p.hero.isActiveAndEnabled ||
               p.hero!=H.UnsafeInstance || !p.GuardPending)return false;
            try
            {
                if(!source)
                {
                    // KIS strips the sender of quick hits. Only recover it
                    // from the current enemy action, never from proximity.
                    if(kind!=4096 && kind!=(int)HazardType.ENEMY && kind!=(int)HazardType.EXPLOSION)return false;
                    var sender=FsmExecutionStack.ExecutingFsm?.GameObject;
                    if(kind==4096 && p.GuardDelayedHit(sender,kind))return true;
                    if(!sender || !(sender.GetComponentInParent<HealthManager>() ||
                       sender.GetComponentInParent<EnemyBullet>() || sender.GetComponentInParent<SimpleProjectile>() ||
                       sender.GetComponentInParent<PaintBullet>() || sender.GetComponentInParent<FireballProjectile>()))
                    {
                        if(p.GuardDelayedHit(sender,kind))return true;
                        p.UnattributedGuard(kind);
                        return false;
                    }
                    source=sender;route="sender";
                }
                return p.GuardHit(source,kind,route);
            }
            catch(Exception ex){instance.Logger.LogWarning("Parry contact: "+ex.Message);return false;}
        }
        internal void ParryWarning(Exception ex)=>Logger.LogWarning("Sly parry: "+ex.Message);
    }

    internal sealed partial class Player
    {
        // Reallocate two 50 Hz ticks from an empty stance's recovery.
        // A held re-guard keeps its own original deadline.
        internal const double RepeatDuration=5d/15,StanceDuration=RepeatDuration+.040;
        internal const double MissDuration=3d/12-.040;
        const double ClashDuration=3d/20;
        internal static float GuardPoseAge(GuardPose phase,double age)
            =>(float)(phase==GuardPose.Recover?age*(3d/12)/MissDuration:age);
        const string ReturnEvent="SLY COUNTER GREAT";
        GuardPose guard;
        int guardFrame=-1,guardFace,guardId;
        double guardAt,guardPhaseAt;
        Vector2 guardVelocity;
        Transform rival;
        bool wired;
        internal bool IsBraced=>guard!=GuardPose.None;
        static readonly Func<H,bool> vulnerable=Bind<Func<H,bool>>("CanTakeDamage");

        // Reuse Take Control, Facing?, both native hand-specific states and
        // G Slash. The special choice is only reachable for this one parry.
        // No change to the hero's learned nail arts or to normal releases.
        internal void BindGuard()
        {
            var arts=Arts();
            if(!arts || !view.HasGreat)return;
            var machine=arts.Fsm;
            var choice=arts.GetValidState("Move Choice");
            var start=arts.GetValidState("G Slash");
            var end=arts.GetValidState("G Slash End");
            var cancelState=arts.GetValidState("Cancel All");
            var idle=arts.GetValidState("Inactive");
            if(choice==null || start==null || end==null || cancelState==null || idle==null ||
               arts.GetValidState("Flash 2")==null || arts.GetValidState("Take Control")==null)return;
            if(!Array.Exists(choice.Transitions,t=>t.EventName==ReturnEvent))
            {
                choice.AddTransition(ReturnEvent,"Flash 2");
                choice.InsertCustomAction(()=>{
                    var p=Plugin.CycloneOwner(machine);
                    if(p!=null && p.riposte==GreatReturn.Requested)machine.Event(ReturnEvent);
                },0);
                start.InsertCustomAction(()=>Plugin.CycloneOwner(machine)?.StartReturn(),0);
                end.InsertCustomAction(()=>Plugin.CycloneOwner(machine)?.EndReturnSwing(),0);
                cancelState.InsertCustomAction(()=>Plugin.CycloneOwner(machine)?.AbortReturn(),0);
                idle.InsertCustomAction(()=>Plugin.CycloneOwner(machine)?.FinishReturn(),0);
            }
            wired=true;
            BindParryProxy();
        }
        void StartReturn()
        {
            if(riposte!=GreatReturn.Requested)return;
            riposte=GreatReturn.Swing;
            MarkGuard("release");
        }
        void MarkGuard(string reason,int targetId=0)
        {
            Trace?.Parry(guardId,reason,Math.Max(0,(Time.timeAsDouble-guardAt)*1000),
                         guardFace,targetId!=0?targetId:rival?rival.gameObject.GetInstanceID():0,chainNumber);
        }
        internal void RewardHit(HealthManager target,ref HitInstance hit)
        {
            if(riposte!=GreatReturn.Swing || !target || target.isDead || !view.OwnGreat(hit.Source) ||
                !nailArts || !nailArts.isActiveAndEnabled ||
                (nailArts.ActiveStateName!="G Slash" && nailArts.ActiveStateName!="Stop Move"))return;
            if(Balance.ApplyRiposte(ref hit))MarkGuard("hit",target.GetInstanceID());
        }
        internal void ResetGuard()
        {
            CancelCounterJ();
            if(guard==GuardPose.Ready || guard==GuardPose.Contact || riposte==GreatReturn.Requested)MarkGuard("cancel");
            if(Returning || guard==GuardPose.Contact)
                Trace?.GuardCycle(guardId,"abort",chainNumber,guardAbsorbed,(Time.timeAsDouble-guardPhaseAt)*1000,false);
            EndChase("cancel");
            StopGuardHold();finishedFrame=-1;finishedAt=-1;riposte=GreatReturn.None;rival=null;
            view.HideGuard();guard=GuardPose.None;guardVelocity=Vector2.zero;
        }
        bool GuardScene()
        {
            var g=GameManager.UnsafeInstance;
            return g && !g.isPaused && g.IsGameplayScene() && g.HasFinishedEnteringScene &&
                !g.IsInSceneTransition && !g.IsLoadingSceneTransition && !g.RespawningHero &&
                g.GameState==GameState.PLAYING && g.playerData!=null && !g.playerData.isInventoryOpen &&
                !InGameCutsceneInfo.IsInCutscene;
        }
        bool MayGuard(State s)=>GuardBody(s) && !s.attacking && !s.wallSliding && !Busy;
        // Only an active stance or a live re-guard calls this, after the
        // action/scene checks. Flashing after recoil is independent of
        // being able to parry. Never clear invulnerability to test a hit.
        bool CanParryContact()
        {
            // Query the native rules for this contact only. The 500 ms
            // damage shield itself stays up for everything else.
            bool landing=Time.timeAsDouble<plungeUntil && motor.skill!=Skill.Plunge;
            if(landing?Plugin.CheckLandingContact(hero,vulnerable):vulnerable(hero))return true;
            var s=hero.cState;
            return !Lost(s) && s.invulnerable && !s.shadowDashing && !Knight.HeroBox.inactive &&
                hero.damageMode==DamageMode.FULL_DAMAGE && hero.parryInvulnTimer<=0 &&
                hero.transitionState==HeroTransitionState.WAITING_TO_TRANSITION &&
                hero.playerData!=null && !hero.playerData.isInvincible &&
                !BossSceneController.IsTransitioning && (landing || !PlungeActive(Time.timeAsDouble));
        }
        // FixedUpdate can deliver a buffered contact before the input loop.
        // Consume the same physical keyboard edge at most once across both.
        internal bool GuardKey()
        {
            if(IsBraced && guard!=GuardPose.Recover)return true;
            if(GuardTail && !Returning)ObserveGuardHold();
            if(Returning)
            {
                ObserveGuardHold();
                return guardFrame==Time.frameCount && pressedAt>=0;
            }
            // ObserveGuardHold records a fresh plain I during the gap.
            // Only the live-contact path may consume it once the gap closes.
            if(BetweenCounters && !Busy && !edgeClosed)return false;
            bool down=Input.GetKeyDown(KeyCode.I) && guardFrame!=Time.frameCount;
            if(!down && !recoveryI.Pending && !bladeI.Pending)return false;
            var s=hero.cState;
            if(!Application.isFocused || !GuardScene() || Lost(s) || s.isPaused)
            {CancelGuardLead();recoveryI=default;return false;}
            var a=GameManager.UnsafeInstance.inputHandler?.inputActions;
            if(a==null || IDirection(true,a.MoveVector.Vector.y)!=0 || a.Jump.WasPressed || a.Dash.WasPressed ||
               a.Attack.WasPressed || JDown || Pressed(settings.PhaseKey.Value) || Pressed(settings.EvadeKey.Value))
            {CancelGuardLead();recoveryI=default;return false;}
            bool frozen=Time.timeScale<.01f;
            string state=ArtState;
            bool settling=SettlingGuard;
            if(down && wired && !dropQueued && !IsBraced && !recoveryI.Pending &&
               (settling || (Busy && motor.CanLeadGuard(Time.fixedDeltaTime))) && GuardBody(s))
            {
                guardFrame=Time.frameCount;
                Trace?.Poll();
                CancelGuardLead();
                if(settling)bladeI.ArmTail(!Busy,Trace?.Route(CombatTrace.Art,"guard_settle")??0);
                else bladeI.Arm(motor.stage,Trace?.Route(CombatTrace.Art,"guard_lead")??0);
                return true;
            }
            if(frozen)return false;
            if(bladeI.Pending)
            {
                if(bladeI.Waiting(motor.stage))return false;
                if(dropQueued || !bladeI.BindRecovery(motor.stage,Busy && motor.InRecovery,!Busy && edgeClosed))
                    CancelGuardLead();
                else if(settling || (active!=null && active.blade!=Blade.Off))return false;
                if(!down && !bladeI.Pending)return false;
            }
            if(down)
            {
                guardFrame=Time.frameCount;
                Trace?.Poll();
                if(bladeI.Pending)CancelGuardLead();
                if(wired && !Busy && !IsBraced && ArtGuardBuffer.Tail(state,view.ClosedArt))
                {
                    recoveryI.Arm(Time.timeAsDouble,Trace?.Route(CombatTrace.Art,"parry_buffer")??0);
                    return true;
                }
            }
            bool fromArt=recoveryI.Pending;
            bool buffered=fromArt || bladeI.Pending;
            bool tailPress=bladeI.FromTail;
            int inputId=fromArt?recoveryI.Id:bladeI.Id;
            if(fromArt && !recoveryI.Ready(Time.timeAsDouble,state,hero.acceptingInput &&
                !hero.controlReqlinquished && hero.hero_state!=ActorStates.no_input && !s.attacking,view.ClosedArt))
                return recoveryI.Pending;
            recoveryI=default;bladeI=default;
            if(!CanUseI("Parry") || !BeginRecoveryGuard(s,fromArt) || !SpendI("Parry"))
            {
                if(buffered && !fromArt)Trace?.LostGuard(inputId,tailPress);
                int blocked=buffered?inputId:Trace?.Route(CombatTrace.Art,"blocked")??0;
                Trace?.Parry(blocked,"blocked",0,s.facingRight?1:-1,0);
                return false;
            }
            guardFrame=Time.frameCount;
            StopGuardHold();
            guardId=buffered?inputId:Trace?.Route(CombatTrace.Art,"special")??0;
            if(buffered)Trace?.AcceptGuardBuffer(guardId);
            else Trace?.Accept(CombatTrace.Art,"Parry");
            guardHeld=Input.GetKey(KeyCode.I);chainNumber=1;
            OpenGuard(s);
            return true;
        }
        void OpenGuard(State s)
        {
            guardAbsorbed=0;ClearGuardTap();finishedFrame=-1;
            guardFace=s.facingRight?1:-1;
            guardAt=guardPhaseAt=Time.timeAsDouble;guard=GuardPose.Ready;
            sampledAt=-1;guardDenied.Clear();
            guardVelocity=rb.linearVelocity*.775f;
            if(s.onGround)guardVelocity.y=0;
            ConsumeFollow();ResetLink();ClearAim();StopAscent();ClearCounter();
            move=Strike.None;current=-1;hero.move_input=0;hero.vertical_input=0;
            rb.linearVelocity=guardVelocity;hero.ResetHardLandingTimer();
            MarkGuard("open");
            GuardFeedback(false);
        }
        internal void GuardPhysics()
        {
            // Check the same blade-off interval as input and contact callbacks.
            // Consume on the first eligible physics step, even between Updates.
            if(bladeI.Pending && !bladeI.Waiting(motor.stage))GuardKey();
            ProbeRepeat();
            if(!IsBraced || Time.timeScale<.01f)return;
            var s=hero.cState;
            if(s!=null && s.isPaused)return;
            if(!MayGuard(s) || !GuardScene()){ResetGuard();return;}
            SampleGuard();
            guardVelocity*=Mathf.Pow(.775f,Time.fixedDeltaTime/.02f);
            if(s.onGround || (guardVelocity.y>0 && rb.linearVelocity.y<=0))guardVelocity.y=0;
            if((guardVelocity.x>0 && hero.touchingWallR) || (guardVelocity.x<0 && hero.touchingWallL))guardVelocity.x=0;
            rb.linearVelocity=chasing?ChaseStep():guard==GuardPose.Ready?guardVelocity:Vector2.zero;
            rb.AddForce(-Physics2D.gravity*(rb.gravityScale*rb.mass));
            hero.ResetHardLandingTimer();GuardFacing(false);
        }
        // Where the installed charm tracks a projectile's shooter, prefer it
        // to the bullet that has just flown past the player.
        static class Shooter
        {
            internal static readonly Func<GameObject,GameObject> Lookup=Find();
            static Func<GameObject,GameObject> Find()
            {
                try
                {
                    foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var type=assembly.GetType("Huskwing.ShotOrigin",false);
                        if(type==null)continue;
                        var method=AccessTools.DeclaredMethod(type,"FindOwner",new[]{typeof(GameObject)});
                        if(method!=null)return (Func<GameObject,GameObject>)Delegate.CreateDelegate(typeof(Func<GameObject,GameObject>),method);
                    }
                }
                catch(Exception){}
                return null;
            }
        }
        Transform FindRival(GameObject source)
        {
            var owner=Shooter.Lookup?.Invoke(source);
            // Destructible bullets can have their own HealthManager. An
            // unowned projectile is not a reliable reference to its shooter.
            if(!owner && (source.GetComponentInParent<EnemyBullet>() ||
                source.GetComponentInParent<SimpleProjectile>() || source.GetComponentInParent<PaintBullet>() ||
                source.GetComponentInParent<FireballProjectile>()))return null;
            var h=(owner?owner:source).GetComponentInParent<HealthManager>();
            if(h && !h.isDead && h.hp>0 && h.isActiveAndEnabled)return h.transform;
            return owner && owner.activeInHierarchy?owner.transform:null;
        }
        void GuardFacing(bool aim)
        {
            if(aim && rival && rival.gameObject.activeInHierarchy)
            {
                float dx=chasing && chaseBody?chaseBody.bounds.center.x-box.bounds.center.x:
                    rival.position.x-hero.transform.position.x;
                if(Math.Abs(dx)>.05f)guardFace=dx>0?1:-1;
            }
            if(guardFace>0 && !hero.cState.facingRight)hero.FaceRight();
            if(guardFace<0 && hero.cState.facingRight)hero.FaceLeft();
        }
        readonly System.Collections.Generic.HashSet<int> guardDenied=new System.Collections.Generic.HashSet<int>();
        internal void UnattributedGuard(int kind)
        {
            if(guard==GuardPose.Ready && guardDenied.Add(0))
                Trace?.GuardContact(guardId,"unknown",null,kind,"unattributed");
        }
        void SampleGuard()
        {
            try{ProbeGuard();}
            catch(Exception ex){settings.ParryWarning(ex);}
        }
        void GuardFeedback(bool clash)
        {
            try
            {
                string audio=view.GuardCue(settings.SoundVolume.Value,clash);
                Trace?.GuardFX(guardId,clash,audio,view.GuardLayers);
            }
            catch(Exception ex){settings.ParryWarning(ex);}
            if(!clash)return;
            try{GameCameras.SilentInstance?.cameraShakeFSM?.SendEvent("EnemyKillShake");}
            catch(Exception ex){settings.ParryWarning(ex);}
            try{GameManager.UnsafeInstance.FreezeMoment(FreezeMomentTypes.BossStun);}
            catch(Exception ex){settings.ParryWarning(ex);}
        }
        internal bool GuardHit(GameObject source,int kind,string route,Collider2D probe=null)
        {
            if(!GuardScene() || Lost(hero.cState))return false;
            bool reward=RewardActive;
            // During grace, a real contact may still consume a buffered
            // counter or a fresh stance. Never turn a delayed callback into one.
            bool repeat=CanRepeatGuard() && CanParryContact();
            bool ready=false;
            if(!repeat && !Returning && !ReturnSeam && !BetweenCounters && (guard==GuardPose.Ready || guard==GuardPose.Recover || !IsBraced))
            {
                if(guard!=GuardPose.Ready)GuardKey();
                ready=guard==GuardPose.Ready && MayGuard(hero.cState) &&
                    Time.timeAsDouble-guardAt<StanceDuration && CanParryContact();
            }
            if(!repeat && !ready && !reward)return false;
            string exclusion=GuardExclusion(source,kind,out var owner);
            if(exclusion!=null)
            {
                if(guard==GuardPose.Ready && guardDenied.Add(source.GetInstanceID()))
                    Trace?.GuardContact(guardId,route,source,kind,exclusion);
                return false;
            }
            // Only absorb eligible attacks. Knight.NailParry sets a global
            // timer checked even for stage hazards and grab conditions.
            if(!repeat && !ready)return AbsorbGuardHit();
            if(repeat)
            {
                // The last paid counter can still protect us, but can never
                // buy another swing when the soul meter is empty.
                if(!SpendI("Repeat"))
                {
                    StopGuardHold();
                    return reward && AbsorbGuardHit();
                }
                // Commit after filtering, so a nearby trap, expired attack
                // or empty room never locks movement or creates a swing.
                if(Input.GetKeyDown(KeyCode.I))
                {guardFrame=Time.frameCount;guardHeld=Input.GetKey(KeyCode.I);}
                NoteBuffer(tapArmed?"use_tap":"use_hold",Time.timeAsDouble-finishedAt);
                chainNumber++;
                Trace?.GuardCycle(guardId,"repeat",chainNumber,0,(Time.timeAsDouble-finishedAt)*1000,guardHeld);
                OpenGuard(hero.cState);
            }
            rival=owner;
            guard=GuardPose.Contact;guardPhaseAt=Time.timeAsDouble;
            guardVelocity=rb.linearVelocity=Vector2.zero;
            float dx=source.transform.position.x-hero.transform.position.x;
            if(Math.Abs(dx)>.05f)guardFace=dx>0?1:-1;
            GuardFacing(true);MarkGuard("catch");
            Trace?.GuardContact(guardId,route,source,kind,null,probe,guardBox,hero.cState.invulnerable,HurtScaleApplied);
            GuardFeedback(true);
            return true;
        }
        void ReleaseGreat()
        {
            // BeginChase / EndChase already resolved the actual hurtbox.
            // A second lookup here could select a bystander after a lost lock.
            GuardFacing(false);
            view.EndGuardPose();guard=GuardPose.None;
            returnDrawAt=Time.timeAsDouble;returnEdgeSeen=false;
            riposte=GreatReturn.Requested;
            ConsumeFollow();hero.move_input=0;hero.vertical_input=0;
            try{nailArts.SetState("Take Control");}
            catch(Exception ex){ResetGuard();settings.ParryWarning(ex);}
        }
        internal bool GuardTick(Color tint)
        {
            var s=hero.cState;
            double now=Time.timeAsDouble;
            if(Returning)
            {
                if(Lost(s) || !GuardScene() || !nailArts || !nailArts.isActiveAndEnabled)ResetGuard();
                else if(nailArts.ActiveStateName=="Inactive")FinishReturn();
                else if(!InReturnState(nailArts.ActiveStateName))ResetGuard();
                return false;
            }
            ProbeRepeat();
            if(!IsBraced)return false;
            if(!MayGuard(s) || !GuardScene()){ResetGuard();return false;}
            SampleGuard();
            double age=Math.Max(0,now-guardPhaseAt);
            if(guard==GuardPose.Ready && age>=StanceDuration)
            {
                StopGuardHold();guard=GuardPose.Recover;guardPhaseAt+=StanceDuration;age=now-guardPhaseAt;
                guardVelocity=rb.linearVelocity=Vector2.zero;MarkGuard("miss");
            }
            if(guard==GuardPose.Recover && age>=MissDuration)
            {guard=GuardPose.None;current=-1;return false;}
            if(guard==GuardPose.Contact && age>=ClashDuration && Time.timeScale>.001f)
            {
                if(TravelCounter(tint))return true;
                ReleaseGreat();return false;
            }
            GuardFacing(guard==GuardPose.Contact);
            view.GuardDraw(guard,GuardPoseAge(guard,age),s.onGround,tint);current=-1;
            return true;
        }
    }
    internal sealed partial class CombatTrace
    {
        internal void AcceptGuardBuffer(int id)
        {
            if(Live && id!=0)Emit("accept",names[Art],id,"Parry");
        }
        internal void GuardContact(int id,string route,GameObject source,int kind,string exclusion,
            Collider2D probe=null,Collider2D sensor=null,bool hurtIFrame=false,Vector2 hurtScale=default)
        {
            if(!Live)return;
            try
            {
                string gap="";
                if(probe && sensor)
                {
                    var d=sensor.Distance(probe);
                    if(d.isValid)gap="|gap="+Num(d.distance);
                }
                Emit("parry_contact","Parry",id,exclusion??"catch","via="+route+"|kind="+kind+
                     "|layer="+(source?source.layer:-1)+"|scale="+Num(GuardGeometry.GuardWidthScale)+
                     "|scaleY="+Num(GuardGeometry.GuardHeightScale)+gap+
                     (exclusion==null?"|hurtIFrame="+(hurtIFrame?1:0)+"|hurtScale="+Num(hurtScale.x)+
                       "|hurtScaleY="+Num(hurtScale.y):"")+
                     "|source="+(source?source.name.Replace('|','/'):""));
            }
            catch(Exception ex){Fault(ex);}
        }
        internal void GuardFX(int id,bool clash,string audio,string layers)
        {
            if(Live)Emit("parry_fx","Parry",id,clash?"catch":"open","audio="+audio+"|"+layers);
        }
        internal void Parry(int id,string why,double ms,int face,int target,int cycle=1)
        {
            if(!Live)return;
            Emit("parry_i","Parry",id,why,"ms="+Num(ms)+"|face="+face+"|target="+target+
                "|cycle="+cycle+"|bonus="+(why=="hit" || why=="release"?
                    ((double)Balance.Riposte/Balance.Charged).ToString("0.####",Inv)+"|baseDamage="+Balance.Riposte:"1"));
        }
    }
}
