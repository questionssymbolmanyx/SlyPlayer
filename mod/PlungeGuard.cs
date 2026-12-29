using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using H=Knight.HeroController;

namespace GodhomeSage
{
    internal sealed partial class Player
    {
        // An airborne cancellation removes the guard immediately. Only the
        // actual first impact step may start a timed window beyond the move.
        double plungeUntil;
        internal void ResetPlungeGuard()=>plungeUntil=0;
        internal void LandPlunge()
        {
            if(motor.skill==Skill.Plunge && motor.PlungeLanded)
                plungeUntil=Time.timeAsDouble+.5;
        }
        internal bool PlungeActive(double now)
        {
            var s=hero.cState;
            if(s==null || s.dead || s.transitioning || s.hazardDeath || s.hazardRespawning)return false;
            if(now+.000001<plungeUntil)return true;
            if(motor.skill!=Skill.Plunge)return false;
            switch(motor.stage)
            {
                case Stage.Crouch:case Stage.Leap:case Stage.Apex:case Stage.Stab:return true;
                default:return false;
            }
        }
    }

    public sealed partial class Plugin
    {
        void InstallPlungeGuard()
        {
            hooks.Patch(AccessTools.Method(typeof(H),"CanTakeDamage"),postfix:Patch(nameof(PlungeCanTakeDamage)));
            hooks.Patch(AccessTools.Method(typeof(Knight.PlayerData),"GetBool",new[]{typeof(string)}),
                postfix:Patch(nameof(PlungeDataQuery)));
            hooks.Patch(AccessTools.Method(typeof(PatchCogMultiHitter),"OnTriggerEnter2DForKnight"),
                prefix:Patch(nameof(PlungeCogContact)));
            hooks.Patch(AccessTools.Method(typeof(H),"TakeDamage"),
                prefix:Patch(nameof(BeforeRageDamage)),postfix:Patch(nameof(AfterRageDamage)),
                transpiler:Patch(nameof(PlungeDamage)));
        }
        static bool GuardAtHit(H h)
        {
            var p=Get(h);
            return p!=null && instance.selected && h && p.PlungeActive(Time.timeAsDouble);
        }
        // Multi-hit FSMs (Tornado Damager, FadeSlash Hit) check invincibility
        // before taking control. Their delayed TakeDamage runs after the
        // interruption would have stopped the plunge and removed its guard.
        // Answer both KIS queries without writing either hero's saved flags.
        static void PlungeDataQuery(Knight.PlayerData __instance,string __0,ref bool __result)
        {
            if(__result || __0!="isInvincible")return;
            var p=instance?.player;
            if(p!=null && GuardAtHit(p.hero) && ReferenceEquals(p.hero.playerData,__instance))__result=true;
        }
        static void PlungeCanTakeDamage(H __instance,ref bool __result)
        {
            if(__result && !ReferenceEquals(recoveryQuery,__instance) && GuardAtHit(__instance))__result=false;
        }
        // KIS's cog trigger reads the field directly and starts a delayed
        // wound. Filter only contact from the protected hero's hitbox.
        static bool PlungeCogContact(Collider2D __1)
        {
            var p=instance?.player;
            return p==null || !__1 || __1.gameObject.layer!=20 || !GuardAtHit(p.hero) ||
                !ReferenceEquals(__1.GetComponentInParent<H>(true),p.hero);
        }
        // Preserve the game's own CanTakeDamage result for the one terrain
        // recovery test inside TakeDamage. Keep all other KIS checks intact.
        [ThreadStatic] static H recoveryQuery;
        static readonly System.Reflection.MethodInfo nativeDamageQuery=AccessTools.Method(typeof(H),"CanTakeDamage");
        internal static bool CheckLandingContact(H h,Func<H,bool> query)
        {
            var previous=recoveryQuery;
            recoveryQuery=h;
            try{return query(h);}
            finally{recoveryQuery=previous;}
        }
        static bool PlungeRecoveryQuery(H h)
        {
            var previous=recoveryQuery;
            recoveryQuery=h;
            try{return (bool)nativeDamageQuery.Invoke(h,null);}
            finally{recoveryQuery=previous;}
        }
        // The KIS prefix has already converted quick damage (4096) to 4,
        // and mapped environmental recovery hazards (including lava) to 2.
        static bool NeedsRecovery(int kind)=>kind==2 || kind==3 || kind==5;
        static void PlungeHealth(Knight.PlayerData data,int amount,bool guarded)
        {
            if(!guarded)data.TakeHealth(amount);
        }

        // The game's hazard path cancels the attack before debiting health.
        // Snapshot protection in this one call, including when the controller
        // was already invulnerable. No PlayerData property or global flag
        // is modified and no other health expense passes through this hook.
        static IEnumerable<CodeInstruction> PlungeDamage(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
        {
            var take=AccessTools.Method(typeof(Knight.PlayerData),"TakeHealth",new[]{typeof(int)});
            var debit=AccessTools.Method(typeof(Plugin),nameof(PlungeHealth));
            var canTake=AccessTools.Method(typeof(H),"CanTakeDamage");
            var guard=generator.DeclareLocal(typeof(bool));
            var enter=generator.DefineLabel();
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Plugin),nameof(GuardAtHit)));
            yield return new CodeInstruction(OpCodes.Stloc,guard);
            yield return new CodeInstruction(OpCodes.Ldloc,guard);
            yield return new CodeInstruction(OpCodes.Brfalse,enter);
            yield return new CodeInstruction(OpCodes.Ldarg_S,(byte)4);
            yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Plugin),nameof(NeedsRecovery)));
            yield return new CodeInstruction(OpCodes.Brtrue,enter);
            yield return new CodeInstruction(OpCodes.Ret);
            yield return new CodeInstruction(OpCodes.Nop).WithLabels(enter);
            int drains=0,checks=0;
            foreach(var ins in instructions)
            {
                if(ins.Calls(canTake))
                {
                    // Past the native early return on non-positive damage.
                    // Keep the recovery path but suppress damage callbacks.
                    var next=generator.DefineLabel();
                    var checkedDamage=generator.DefineLabel();
                    yield return new CodeInstruction(OpCodes.Ldloc,guard).MoveLabelsFrom(ins);
                    yield return new CodeInstruction(OpCodes.Brfalse,next);
                    yield return new CodeInstruction(OpCodes.Ldc_I4_0);
                    yield return new CodeInstruction(OpCodes.Starg_S,(byte)3);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Plugin),nameof(PlungeRecoveryQuery)));
                    yield return new CodeInstruction(OpCodes.Br,checkedDamage);
                    ins.labels.Add(next);
                    yield return ins;
                    yield return new CodeInstruction(OpCodes.Nop).WithLabels(checkedDamage);
                    checks++;
                    continue;
                }
                if(ins.Calls(take))
                {
                    yield return new CodeInstruction(OpCodes.Ldloc,guard).MoveLabelsFrom(ins);
                    ins.opcode=OpCodes.Call;ins.operand=debit;
                    drains++;
                }
                yield return ins;
            }
            if(drains!=4 || checks!=1)throw new MissingMethodException("Unexpected KIS damage routing");
        }
    }
}
