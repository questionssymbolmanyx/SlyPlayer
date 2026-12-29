using System;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using KIS.Utils;
using UnityEngine;

namespace GodhomeSage
{
    // The native "Map Control" machine remains responsible for walking,
    // animation callbacks and stopping/returning control.
    internal struct MapSession
    {
        internal bool Active {get;private set;}
        internal bool Inventory {get;private set;}
        internal bool Released {get;private set;}
        double closeAt;
        internal void Open()
        {
            this=default;Active=true;
        }
        internal void Close(double now)
        {
            if(!Active || Released)return;
            Released=true;closeAt=now;
        }
        internal bool Timeout(string state,double now)=>Active && Released && !Inventory &&
            (state=="Close Map" || state=="Double Fail") && now-closeAt>=.36;
        internal bool QueueInventory()
        {
            if(!Active || !Released || Inventory)return false;
            Inventory=true;return true;
        }
        internal bool Complete()
        {
            bool send=Active && Inventory;
            this=default;return send;
        }
        internal static bool Route(string state,string name)=>
            (state=="Open Map" && (name=="MAP OPENED" || name=="OPEN QUICK MAP" || name=="STOP HERO EXIT")) ||
            (state=="Quick Cancel" && name=="CLOSE QUICK MAP");
        internal static bool Ready(bool hasMap,bool blocked,bool canRead)=>hasMap && !blocked && canRead;
    }

    public sealed partial class Plugin
    {
        internal static Player MapOwner(Fsm machine)
        {
            var p=instance?.player;
            return p!=null && instance.selected && p.mapControl && p.mapControl.Fsm==machine?p:null;
        }
        // Only the Knight's old open/fall messages need translating. Regular
        // Close Map and Cancel All already use SendEventToRegister.
        static bool MapRegister(SendEventByName __instance)
        {
            if(instance?.player?.quickMap.Active!=true)return true;
            var p=MapOwner(__instance.Fsm);
            if(p==null || !MapSession.Route(__instance.State.Name,__instance.sendEvent.Value))return true;
            EventRegister.SendEvent(__instance.sendEvent.Value);
            __instance.Finish();
            return false;
        }
    }

    internal sealed partial class Player
    {
        internal PlayMakerFSM mapControl;
        internal MapSession quickMap;
        const string ShowMap="SLY QUICK MAP";
        const string FinishMap="SLY FINISH MAP";

        internal void BindQuickMap()
        {
            var f=FSMUtility.LocateFSM(hero.gameObject,"Map Control");
            if(!f)return;
            var machine=f.Fsm;
            var down=machine.GetState("Button Down Check");
            var close=machine.GetState("Close Map");
            var extra=machine.GetState("Extra Check");
            var cancel=machine.GetState("Cancel All");
            var reset=machine.GetState("Reset Timer");
            if(down==null || close==null || extra==null || cancel==null || reset==null ||
               machine.GetState("Open Map")==null || machine.GetState("Regain Control")==null ||
               !Array.Exists(down.Transitions,t=>t.EventName=="CANCEL"))return;
            mapControl=f;
            if(Array.Exists(down.Transitions,t=>t.EventName==ShowMap))return;
            // The shared controller also runs while the ordinary Knight is
            // selected. Capture only its FSM, never a detached Sly instance.
            down.AddTransition(ShowMap,"Open Map");
            extra.AddTransition(FinishMap,"Regain Control");
            down.InsertCustomAction(()=>Plugin.MapOwner(machine)?.OpenLocalMap(),0);
            close.InsertCustomAction(()=>{
                var p=Plugin.MapOwner(machine);
                if(p==null || !p.quickMap.Active)return;
                p.quickMap.Close(Time.timeAsDouble);
                p.Trace?.MapEvent("close");
            },0);
            extra.InsertCustomAction(()=>{
                var p=Plugin.MapOwner(machine);
                if(p==null || !p.quickMap.QueueInventory())return;
                EventRegister.SendEvent("CLOSE QUICK MAP INSTANT");
                machine.Event(FinishMap);
            },0);
            reset.InsertCustomAction(()=>Plugin.MapOwner(machine)?.CompleteMap(),0);
            cancel.InsertCustomAction(()=>Plugin.MapOwner(machine)?.CancelMap(false),0);
        }

        void OpenLocalMap()
        {
            var g=GameManager.UnsafeInstance;
            var host=global::HeroController.UnsafeInstance;
            var pd=g?g.playerData:null;
            bool blocked=!hero || !hero.isActiveAndEnabled || !g || pd==null || !host || !g.gameMap ||
                g.isPaused || g.GameState!=GameState.PLAYING || !g.IsGameplayScene() || g.IsInSceneTransition ||
                g.IsLoadingSceneTransition || g.RespawningHero || !Application.isFocused ||
                pd.disablePause || pd.disableInventory || pd.isInventoryOpen || pd.atBench ||
                InGameCutsceneInfo.IsInCutscene || host.IsInputBlocked() || Busy || Returning || IsBraced ||
                Lost(hero.cState) || hero.hero_state==ActorStates.hard_landing ||
                (CollectableItemManager.IsInHiddenMode() && !g.gameMap.HasAnyMapForZone(MapZone.THE_SLAB));
            // KIS stores a separate hasMap flag, often false even when the
            // current Silksong save owns maps. Do not write either profile.
            bool hasMap=pd!=null && pd.HasAnyMap;
            if(!MapSession.Ready(hasMap,blocked,!blocked && hero.CanQuickMap()))
            {
                Trace?.MapEvent(!hasMap?"no_map":blocked?"blocked":"movement");
                mapControl.Fsm.Event("CANCEL");
                return;
            }
            var clock=mapControl.FsmVariables.FindFsmFloat("Open time");
            if(clock!=null)clock.Value=0;
            quickMap.Open();
            Trace?.MapEvent("open");
            mapControl.Fsm.Event(ShowMap);
        }
        void CompleteMap()
        {
            if(!quickMap.Complete())return;
            var g=GameManager.UnsafeInstance;
            if(!g || g.isPaused || g.IsInSceneTransition || !hero || Lost(hero.cState) || g.playerData==null ||
               g.playerData.isInventoryOpen || g.playerData.disableInventory || g.playerData.disablePause)return;
            Trace?.MapEvent("inventory");
            EventRegister.SendEvent("OPEN INVENTORY MAP");
        }
        void CancelMap(bool close)
        {
            if(!quickMap.Active)return;
            quickMap=default;
            if(close)EventRegister.SendEvent("CLOSE QUICK MAP INSTANT");
            Trace?.MapEvent("cancel");
        }
        internal void MapTick()
        {
            if(!quickMap.Active || !mapControl || !mapControl.isActiveAndEnabled || !hero || Lost(hero.cState))return;
            var g=GameManager.UnsafeInstance;
            if(!g || g.isPaused || g.IsInSceneTransition || g.IsLoadingSceneTransition ||
               g.playerData==null || g.playerData.isInventoryOpen || InGameCutsceneInfo.IsInCutscene)return;
            // A replaced animation may omit its completion event. Finish via
            // the normal state transition, never force-enable player input.
            if(quickMap.Timeout(mapControl.ActiveStateName,Time.timeAsDouble))
            {
                Trace?.MapEvent("animation_timeout");
                mapControl.SendEvent("ANIM END");
            }
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void MapEvent(string reason)
        {
            if(Live)Emit("quick_map","QuickMap",0,reason);
        }
    }
}
