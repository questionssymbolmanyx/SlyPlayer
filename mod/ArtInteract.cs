using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace GodhomeSage
{
    public sealed partial class Plugin
    {
        // Promote only the local copy received by a breakable. KIS still deals nail
        // damage to enemies and dispatches the original hit to levers and switches.
        void InstallArtInteraction()
        {
            var signature=new[]{typeof(HitInstance)};
            hooks.Patch(AccessTools.Method(typeof(Breakable),"Hit",signature),prefix:Patch(nameof(ArtObject)));
            hooks.Patch(AccessTools.Method(typeof(BreakableHolder),"Hit",signature),prefix:Patch(nameof(ArtObject)));
            hooks.Patch(AccessTools.Method(typeof(ReceivedDamageBase),"Hit",signature),prefix:Patch(nameof(ArtWall)));
        }

        static bool ArtWeapon(GameObject source)
        {
            var p=instance;
            if(!p || !p.ready || !p.selected || p.player==null || !source)return false;
            return p.player.view.NativeInteractiveArt(source);
        }

        static bool IsArtContact(HitInstance hit)=>hit.AttackType==AttackTypes.Nail &&
            hit.IsHeroDamage && hit.IsFirstHit && hit.DamageDealt>0 && ArtWeapon(hit.Source);

        static void ArtObject(ref HitInstance __0)
        {
            if(!IsArtContact(__0))return;
            __0.IsNailTag=true;
            __0.AttackType=AttackTypes.Heavy;
        }

        // The shipped wall has two Can Break checks. Only use the local heavy
        // transition, which still tests the required side/trigger. Never use
        // QUICK BREAK or change persistent data.
        static bool CheckedWall(FsmStateAction action,FsmEvent heavy)
        {
            var fsm=action.Fsm;
            if(heavy?.Name!="WALL BREAKER" || fsm?.Name!="breakable_wall_v2" ||
               !action.Enabled || fsm.IsSwitchingState || action.State!=fsm.ActiveState)return false;
            foreach(var t in action.State.Transitions)
                if(t.FsmEvent==heavy)return t.ToFsmState?.Name=="Can Break? 2";
            return false;
        }

        static void ArtWall(ReceivedDamageBase __instance,ref HitInstance __0)
        {
            if(__instance.sendEvent?.Name!="NEEDLE" || !CheckedWall(__instance,__instance.sendEventHeavy) ||
               !IsArtContact(__0) || !__instance.CanRespondToHit(__0))return;
            __0.IsNailTag=true;
            __0.AttackType=AttackTypes.Heavy;
        }
    }

    internal sealed partial class SlyView
    {
        internal bool NativeInteractiveArt(GameObject source)=>
            (bigBox && bigBox.enabled && bigBox.gameObject==source) ||
            (dashBox && dashBox.enabled && dashBox.gameObject==source);
    }
}
