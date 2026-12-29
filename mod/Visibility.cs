using System;
using System.Collections.Generic;
using UnityEngine;
using GlobalEnums;
using H=Knight.HeroController;

namespace GodhomeSage
{
    internal sealed partial class SlyView
    {
        bool allowMasked;
        internal bool HiddenSource=>source && (!source.enabled || (wasOff && !allowMasked));
        internal bool HiddenBody=>!holder.activeSelf || !group.enabled || !body.gameObject.activeSelf ||
            body.forceRenderingOff || !body.enabled || !body.sprite || body.color.a<.01f;
        internal bool LayerMismatch=>holder.layer!=source.gameObject.layer || body.gameObject.layer!=holder.layer;
        internal bool Visible=>body && body.isVisible;
        internal string DisplayState()=>
            "mesh="+(source.enabled?1:0)+"|masked="+(source.forceRenderingOff?1:0)+
            "|holder="+(holder.activeInHierarchy?1:0)+"|group="+(group.enabled?1:0)+
            "|body="+(body.enabled?1:0)+"|force="+(body.forceRenderingOff?1:0)+
            "|sprite="+(body.sprite?1:0)+"|alpha="+Mathf.RoundToInt(body.color.a*100)+
            "|drawn="+(Visible?1:0)+"|layer="+body.gameObject.layer+"|heroLayer="+source.gameObject.layer;

        void RestorePart(SpriteRenderer part,int layer)
        {
            if(!part.gameObject.activeSelf)part.gameObject.SetActive(true);
            if(part.forceRenderingOff)part.forceRenderingOff=false;
            if(part.gameObject.layer!=layer)part.gameObject.layer=layer;
        }
        internal void RestoreDisplay()
        {
            // Keep the underlying Knight masked, including on the frame we
            // restore its renderer. Never turn on a dormant blade or flash.
            source.forceRenderingOff=true;
            allowMasked=true;
            if(!source.enabled)source.enabled=true;
            if(!holder.activeSelf)holder.SetActive(true);
            if(!group.enabled)group.enabled=true;
            int layer=source.gameObject.layer;
            holder.layer=layer;
            RestorePart(body,layer);RestorePart(steel,layer);
            RestorePart(light,layer);RestorePart(flash,layer);
            if(!body.enabled || !body.sprite || body.color.a<.01f)
                Draw(7,1f,-1,0,Color.white);
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void Display(string reason,string state)
        {
            if(Live)Emit("display","Sly",0,reason,state);
        }
    }

    public sealed partial class Plugin
    {
        // Entry can return input several frames before the scene fade finishes.
        const float DisplayGrace=.60f;
        float readyFrom=-1f,nextCheck,bodyFrom=-1f,hudFrom=-1f,recheck=-1f,repairAfter;
        int lastDisplay=-1;
        string fadeState="-";
        internal void NewDisplayLog(){lastDisplay=-1;}
        H incoming;
        GameObject watchedHud;
        Transform masks;
        PlayMakerFSM slide;
        readonly List<Renderer> healthParts=new List<Renderer>();
        bool warnedDisplay;
        void ResetDisplay()
        {
            readyFrom=bodyFrom=hudFrom=recheck=-1f;lastDisplay=-1;
            fadeState="-";nextCheck=repairAfter=0;incoming=null;watchedHud=null;slide=null;masks=null;healthParts.Clear();
        }
        static bool Playable(H h)
        {
            var g=GameManager.UnsafeInstance;
            var cam=GameCameras.SilentInstance;
            var hornet=global::HeroController.UnsafeInstance;
            if(!h || h!=H.UnsafeInstance || !h.isActiveAndEnabled || h.controlReqlinquished ||
               !h.acceptingInput || h.cState==null || !g || g.GameState!=GameState.PLAYING ||
               !g.HasFinishedEnteringScene || g.IsInSceneTransition || g.IsLoadingSceneTransition ||
               g.isPaused || g.RespawningHero || g.playerData==null || g.playerData.isInventoryOpen ||
               GameManager.IsWaitingForSceneReady || GameManager.SuppressRegainControl ||
               Time.timeScale<.05f || InGameCutsceneInfo.IsInCutscene || !cam || cam.IsInCinematic ||
               GenericMessageCanvas.IsActive || HeroPerformanceRegion.IsPerforming ||
               InteractManager.BlockingInteractable!=null || !g.IsGameplayScene())return false;
            var s=h.cState;
            if(s.isPaused || s.transitioning || s.dead || s.hazardDeath || s.hazardRespawning ||
               s.recoiling || s.recoilFrozen)return false;
            // KIS deliberately disables the Hornet controller, but game locks
            // and cinematic state still live there.
            return hornet && hornet.cState!=null && !hornet.cState.transitioning &&
                !hornet.cState.isInCutsceneMovement && (int)hornet.HeroLockState==0 && !hornet.IsInputBlocked();
        }
        bool CanReattach(H h)
        {
            try
            {
                if(incoming!=h){ResetDisplay();incoming=h;}
                if(!Playable(h)){readyFrom=-1;return false;}
                if(readyFrom<0)readyFrom=Time.time;
                return Time.time-readyFrom>=DisplayGrace;
            }
            catch(Exception e){DisplayError(e);return false;}
        }
        void DisplayError(Exception e)
        {
            if(!warnedDisplay){Logger.LogWarning("Sly display check: "+e);warnedDisplay=true;}
            nextCheck=Time.time+2;
        }
        void WatchDisplay(H h)
        {
            try
            {
                float t=Time.time;
                bool mark=MarkKey!=null && Input.GetKeyDown(MarkKey.Value);
                if(!mark && t<nextCheck)return;
                nextCheck=t+.10f;
                if(!Playable(h))
                {
                    readyFrom=bodyFrom=hudFrom=-1;
                    lastDisplay=-1;
                    if(!mark)return;
                }
                else if(readyFrom<0)readyFrom=t;
                var manager=GameManager.UnsafeInstance;
                var fade=manager?manager.screenFader_fsm:null;
                fadeState=fade && fade.isActiveAndEnabled?fade.ActiveStateName:"-";
                if(readyFrom>=0 && t-readyFrom<DisplayGrace)nextCheck=t+.04f;
                var cameras=GameCameras.SilentInstance;
                var cam=cameras?cameras.hudCamera:null;
                CheckDisplay(t,player.view,mod.hud_instance,cam && cam.isActiveAndEnabled,mark);
            }
            catch(Exception e){DisplayError(e);}
        }
        void BindDisplay(GameObject hud)
        {
            watchedHud=hud;slide=null;masks=null;healthParts.Clear();
            if(!hud)return;
            foreach(var fsm in hud.GetComponents<PlayMakerFSM>())
                if(fsm.FsmName=="Slide Out"){slide=fsm;break;}
            masks=hud.transform.Find("Health");
            if(masks)masks.GetComponentsInChildren<Renderer>(true,healthParts);
        }
        static bool Persisted(bool hidden,float t,ref float since)
        {
            if(!hidden){since=-1;return false;}
            if(since<0)since=t;
            return t-since>=.16f;
        }
        void CheckDisplay(float t,SlyView view,GameObject hud,bool camera,bool mark)
        {
            if(hud!=watchedHud || (hud && (!masks || !slide)))
            {
                if(hud!=watchedHud)hudFrom=-1;
                BindDisplay(hud);
            }
            bool active=hud && hud.activeInHierarchy;
            bool hp=masks && masks.gameObject.activeInHierarchy;
            bool drawn=false;
            if(hp)foreach(var r in healthParts)if(r && r.isVisible){drawn=true;break;}
            string state=slide && slide.isActiveAndEnabled?slide.ActiveStateName:"-";
            // ToggleHUD intentionally disables the root. Respect that choice.
            bool outOfView=active && camera && state=="Out";
            bool hidden=view.HiddenSource || view.HiddenBody || view.LayerMismatch;
            bool bodyReady=Persisted(hidden,t,ref bodyFrom);
            bool hudReady=Persisted(outOfView,t,ref hudFrom);
            // These are the two independent switches observed stuck off after
            // the player regained control. Camera culling alone is not evidence.
            bool knownOff=view.HiddenSource && view.HiddenBody;
            bool incomingFade=fadeState=="Scene Fade In" || fadeState=="Scene_Fade_In";
            bool leaving=fadeState=="Scene Fade Out" || fadeState=="Scene Fade Out Instant" ||
                fadeState=="Scene_Fade_Out" || fadeState=="Scene_Fade_Out_Instant" ||
                fadeState=="Death Respawn" || fadeState=="Scene Fade To Menu";
            bool early=incomingFade && knownOff && bodyReady;
            bool eligible=!leaving && readyFrom>=0 && t-readyFrom>=(early?.20f:DisplayGrace) && t>=repairAfter;
            int bits=(hidden?1:0)|(view.Visible?2:0)|(active?4:0)|(hp?8:0)|
                     (outOfView?16:0)|(camera?32:0)|(drawn?64:0)|(readyFrom>=0 && t-readyFrom>=DisplayGrace?128:0);
            bool fix=eligible && (bodyReady || hudReady);
            bool follow=recheck>=0 && t>=recheck;
            if(mark || fix || follow || bits!=lastDisplay)
            {
                string reason=fix?(bodyReady?(hudReady?"repair_both":"repair_body"):"repair_hud"):
                    follow?"verify":mark?"marker":lastDisplay<0?"entry":"state";
                trace?.Display(reason,view.DisplayState()+"|hud="+(active?1:0)+"|health="+(hp?1:0)+
                    "|slide="+state+"|hudCam="+(camera?1:0)+"|hpDrawn="+(drawn?1:0)+
                    "|fade="+fadeState+"|early="+(early?1:0)+"|readyMs="+(readyFrom<0?-1:Mathf.RoundToInt(1000*(t-readyFrom))));
                lastDisplay=bits;
                if(follow)recheck=-1;
            }
            if(!fix)return;
            repairAfter=t+1;recheck=t+.45f;
            if(bodyReady)view.RestoreDisplay();
            if(hudReady)slide.SendEvent("IN");
        }
    }
}
