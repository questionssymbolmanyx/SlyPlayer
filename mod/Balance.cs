using HarmonyLib;
using UnityEngine;

namespace GodhomeSage
{
    // Only change a local hit entering enemy damage. Keep native hit detection,
    // defenses, target scaling, recoil and independent charm projectiles intact.
    internal static class Balance
    {
        internal const int Base=28,Charged=64,Riposte=92,Cyclone=Base*3/4,Plunge=Base*3/2,AirHit=Base/2,Shadow=Base*3/2;
        internal const float Fury=1.75f;

        // KIS toggles all five nail components together. Read the live flag for
        // every contact. DamageDealt and Multiplier can both contain charm math.
        internal static readonly AccessTools.FieldRef<Knight.NailSlash,bool> NativeFury=
            AccessTools.FieldRefAccess<Knight.NailSlash,bool>("fury");

        internal static bool OriginalStrike(HitInstance hit)=>
            hit.IsHeroDamage && hit.IsFirstHit && hit.DamageDealt>0 &&
            ((int)hit.SpecialType & KIS.KnightInSilksong.KnightDamage)!=0;
        internal static bool OriginalNail(HitInstance hit)=>
            hit.AttackType==AttackTypes.Nail && OriginalStrike(hit);

        internal static bool AirPlunge(Skill skill,Stage stage,Blade blade)=>
            skill==Skill.Plunge && ((stage==Stage.Leap && blade==Blade.Launch) ||
                                    (stage==Stage.Stab && blade==Blade.Dive));
        internal static bool Plunging(Skill skill,Stage stage,Blade blade)=>
            AirPlunge(skill,stage,blade) || (skill==Skill.Plunge && stage==Stage.Impact && blade==Blade.Two);

        internal static int BladeDamage(SageMotor motor,Blade blade)=>
            Plunging(motor.skill,motor.stage,blade)?(blade==Blade.Two?Plunge:AirHit):
            blade==Blade.Whirl?Cyclone:Base;

        // RewardHit runs after Apply, before enemy scaling or any charm split.
        // Keep the current Fury multiplier and leave follow-up debits alone.
        internal static bool ApplyRiposte(ref HitInstance hit)
        {
            if(!OriginalNail(hit))return false;
            hit.DamageDealt=Riposte;
            hit.SilkGeneration=HitSilkGeneration.None;
            return true;
        }

        // The same native slash is also used by the J combo and flight.
        // Change only this confirmed skill hit, never the shared source.
        internal static void SkillSoul(ref HitInstance hit,SageMotor motor,Blade blade)
        {
            if((motor.Stationary && blade==Blade.Spin) || Plunging(motor.skill,motor.stage,blade))
                hit.SilkGeneration=HitSilkGeneration.None;
        }

        internal static void Apply(ref HitInstance hit,int damage,bool fury)
        {
            hit.DamageDealt=damage;
            hit.Multiplier=fury?Fury:1f;
            hit.CriticalHit=false;
            hit.PoisonDamageTicks=hit.ZapDamageTicks=0;
        }
    }

    internal sealed partial class SlyView
    {
        // Resolve once per player. Never match a different character's Hit L/R by name.
        readonly Transform cycloneLeft,cycloneRight;
        internal bool CycloneSource(GameObject source)=>
            (cycloneLeft && source==cycloneLeft.gameObject) || (cycloneRight && source==cycloneRight.gameObject);
        internal bool ChargedSource(GameObject source)=>
            OwnGreat(source) || (dashBox && dashBox.gameObject==source);
    }

    internal sealed partial class Player
    {
        static bool FromSlash(GameObject source,Knight.NailSlash slash)=>slash && slash.gameObject==source;

        internal void BalanceHit(ref HitInstance hit)
        {
            if(!Balance.OriginalStrike(hit) || !hit.Source || !hero)return;
            var source=hit.Source;
            int damage;
            if(hit.AttackType==AttackTypes.SharpShadow && source==hero.sharpShadowPrefab)
                damage=Balance.Shadow;
            else if(hit.AttackType!=AttackTypes.Nail)return;
            else if(view.ChargedSource(source))damage=Balance.Charged;
            else if(view.CycloneSource(source))damage=Balance.Cyclone;
            else if(active!=null && FromSlash(source,active.owner))
            {
                damage=Balance.BladeDamage(motor,active.blade);
                Balance.SkillSoul(ref hit,motor,active.blade);
                // Keep the target in the path until the full landing sweep.
                if(Balance.AirPlunge(motor.skill,motor.stage,active.blade))hit.MagnitudeMultiplier=0f;
            }
            // Air, wall, vertical and swimming attacks use the native slashes
            // without creating an active combo shape.
            else if(FromSlash(source,hero.normalSlash) || FromSlash(source,hero.alternateSlash) ||
                FromSlash(source,hero.upSlash) || FromSlash(source,hero.downSlash) ||
                FromSlash(source,hero.wallSlash))damage=Balance.Base;
            else return;
            Balance.Apply(ref hit,damage,hero.normalSlash && Balance.NativeFury(hero.normalSlash));
        }
    }
}
