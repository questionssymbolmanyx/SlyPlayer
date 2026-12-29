using System;
using BepInEx.Bootstrap;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using KIS.Utils;
using UnityEngine;

namespace GodhomeSage
{
    // One scaled timeline from Activate Slash, including both KIS spin states.
    // Only the transition to Cyclone Extend acknowledges the first button.
    internal struct CycloneStages
    {
        // Total active time from the first spin, independent of the boss's move table.
        internal const float Short=.45f, Medium=.75f, Long=1.25f;
        internal int Tier {get;private set;}
        internal int HitWindow;
        internal float Limit=>Tier==3?Long:Tier==2?Medium:Tier==1?Short:0;
        double started;
        int firstFrame;
        internal float Age(double now)=>(float)Math.Max(0,now-started);
        internal void Start(double now)
        {
            started=now;Tier=1;firstFrame=-1;HitWindow=0;
        }
        internal bool Extend(int frame)
        {
            if(Tier!=1)return false;
            Tier=2;firstFrame=frame;return true;
        }
        internal bool Lengthen(int frame,double now)
        {
            // PlayMaker and HeroController can see the same press in either order.
            if(Tier!=2 || frame==firstFrame || Age(now)>=Medium)return false;
            Tier=3;return true;
        }
        internal void Clocks(double now,out float timer,out float cap)
        {
            float remaining=Limit-Age(now);
            timer=Short-remaining;
            cap=Math.Min(Limit,1.2f)-remaining;
        }
        internal int Beat(double now,int original)
        {
            // Keep the first eight windows. The last 500 ms repeat the same
            // cadence up to 1.20 s, giving five more distinct hit windows.
            float age=Age(now);
            if(Tier!=3 || age<Medium)return original;
            // Round to microseconds before splitting 112.5 and 75 ms windows.
            // Float subtraction at an exact boundary can otherwise lose a tick.
            const int cycleUs=(int)(Medium*1000000f), openingUs=(int)(Short*1000000f);
            const int endUs=(int)(Long*1000000f);
            int us=Math.Min(endUs-1,(int)(Math.Min(age,Long)*1000000d+.5d));
            int local=us-cycleUs;
            int beat=local<openingUs ? local/(openingUs/4) :
                4+Math.Min(3,(local-openingUs)/((cycleUs-openingUs)/4));
            return 8+beat;
        }
    }

    public sealed partial class Plugin
    {
        internal static Player CycloneOwner(Fsm machine)
        {
            var p=instance?.player;
            return p!=null && instance.selected && p.OwnsArts(machine)?p:null;
        }
        void InstallCycloneBeats()
        {
            if(!Chainloader.PluginInfos.TryGetValue("local.silksong.galewheel",out var wheel) || !wheel.Instance)return;
            try
            {
                var type=wheel.Instance.GetType().Assembly.GetType("GaleWheel.SpinHits",true);
                var method=AccessTools.DeclaredMethod(type,"Beat",Type.EmptyTypes);
                if(method==null || method.ReturnType!=typeof(int) ||
                   AccessTools.Field(type,"spin")?.FieldType!=typeof(FsmState))
                    throw new MissingMethodException("SpinHits.Beat");
                hooks.Patch(method,postfix:Patch(nameof(CycloneBeat)));
            }
            catch(Exception ex){Logger.LogWarning("Gale Wheel additional cyclone hits unavailable: "+ex.Message);}
        }
        static void CycloneBeat(FsmState ___spin,ref int __result)
        {
            var p=CycloneOwner(___spin.Fsm);
            if(p==null || p.cyclone.Tier==0)return;
            if(p.cyclone.Tier==3)__result=p.cyclone.Beat(Time.timeAsDouble,__result);
            p.cyclone.HitWindow=__result+1;
        }
    }

    internal sealed partial class Player
    {
        internal CycloneStages cyclone;
        internal bool OwnsArts(Fsm machine)=>hero && nailArts && nailArts.Fsm==machine;
        // Actions belong to the Knight's shared FSM. Retain no Player or hero
        // reference when switching to the Knight, or across Sly reattachment.
        sealed class StageClock:FsmStateAction
        {
            readonly FsmFloat timer,cap;
            internal StageClock(FsmFloat timer,FsmFloat cap){this.timer=timer;this.cap=cap;}
            public override void OnEnter()
            {
                var p=Plugin.CycloneOwner(Fsm);
                if(p==null || p.cyclone.Tier==0){Finish();return;}
                if(State.Name=="Cyclone Extend" && p.cyclone.Extend(Time.frameCount))
                    p.Trace?.CycloneStage("extend",p.cyclone);
                Sync(p);
            }
            public override void OnUpdate()
            {
                var p=Plugin.CycloneOwner(Fsm);
                if(p!=null && p.cyclone.Tier!=0)Sync(p);
            }
            void Sync(Player p)
            {
                p.cyclone.Clocks(Time.timeAsDouble,out float current,out float maximum);
                timer.Value=current;cap.Value=maximum;
            }
        }
        internal void BindCyclone()
        {
            var arts=Arts();
            if(!arts)return;
            var machine=arts.Fsm;
            var spin=arts.GetValidState("Cyclone Spin");
            if(Array.Exists(spin.Actions,a=>a is StageClock))return;
            var extend=arts.GetValidState("Cyclone Extend");
            var start=arts.GetValidState("Activate Slash");
            var end=arts.GetValidState("Cyclone End");
            var cancel=arts.GetValidState("Cancel All");
            var idle=arts.GetValidState("Inactive");
            var timer=arts.FsmVariables.FindFsmFloat("Timer");
            var cap=arts.FsmVariables.FindFsmFloat("Cyclone Timer");
            // Insert after FloatAdd and any Gale Wheel SyncSpinClock, before
            // either native comparison. Both END paths and all cleanup stay native.
            int FirstCheck(FsmState state)=>Array.FindIndex(state.Actions,a=>
                a is FloatCompare c && (c.float1?.Name=="Timer" || c.float1?.Name=="Cyclone Timer"));
            int i=FirstCheck(spin),j=FirstCheck(extend);
            if(timer==null || cap==null || i<0 || j<0)throw new InvalidOperationException("Missing KIS cyclone clock");
            spin.InsertAction(new StageClock(timer,cap),i);
            extend.InsertAction(new StageClock(timer,cap),j);
            start.InsertCustomAction(()=>Plugin.CycloneOwner(machine)?.BeginCyclone(),0);
            end.InsertCustomAction(()=>Plugin.CycloneOwner(machine)?.CloseCyclone("end"),0);
            cancel.InsertCustomAction(()=>Plugin.CycloneOwner(machine)?.CloseCyclone("cancel"),0);
            idle.InsertCustomAction(()=>Plugin.CycloneOwner(machine)?.CloseCyclone("cancel"),0);
        }
        void BeginCyclone()
        {
            linkUntil=-1;endForAirDrop=false;
            cyclone.Start(Time.timeAsDouble);
            Trace?.CycloneStage("start",cyclone);
        }
        void CloseCyclone(string why)
        {
            if(cyclone.Tier==0)return;
            Trace?.CycloneStage(why,cyclone);
            cyclone=default;
        }
        void ExtendCyclone(double now)
        {
            if(cyclone.Lengthen(Time.frameCount,now))
                Trace?.CycloneStage("godhome",cyclone);
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void CycloneStage(string why,CycloneStages stage)
        {
            if(!Live)return;
            try
            {
                Emit("cyclone_stage","Cyclone",attackId,why,
                    "tier="+stage.Tier+"|limitMs="+Num(stage.Limit*1000)+"|elapsedMs="+Num(stage.Age(Time.timeAsDouble)*1000));
            }
            catch(Exception ex){Fault(ex);}
        }
    }
}
