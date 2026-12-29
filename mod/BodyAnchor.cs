using UnityEngine;

namespace GodhomeSage
{
    // Named torso positions in the left-facing artwork. Do not derive them
    // from the bounds of a sprite: the same texture often includes the blade.
    internal enum BodyMark
    {
        Stand, Lift, Sweep, Turn, Over, Return, Settle, Saw, SawEnd, Cyclone,
        Jump, Tuck, Raised, Inverted, Extend, Drop, AirFore, AirFinish,
        AirReturn, AirRelease, Wall, Swim, SwimBack, Shade, Drill
    }

    internal static class BodyAnchor
    {
        // Convert a measured torso centre to a correction relative to the
        // usual KIS HeroBox. Later changes to its native offset are retained.
        static Vector2 At(float x,float y)=>new Vector2(x-.005573273f,y+.272392273f);
        internal static Vector2 Offset(BodyMark mark)
        {
            switch(mark)
            {
                case BodyMark.Lift:       return At(-.31f,-.30f);
                case BodyMark.Sweep:      return At( .13f,-.36f);
                case BodyMark.Turn:       return At(-.38f,-.34f);
                case BodyMark.Over:       return At(-.03f, .14f);
                case BodyMark.Return:     return At( .29f,-.34f);
                case BodyMark.Settle:     return At( .10f,-.26f);
                case BodyMark.Saw:        return At(-.10f, .00f);
                case BodyMark.SawEnd:     return At( .08f,-.02f);
                case BodyMark.Cyclone:    return At( .00f,-.09f);
                case BodyMark.Jump:       return At(-.13f,-.07f);
                case BodyMark.Tuck:       return At( .10f,-.24f);
                case BodyMark.Raised:     return At( .22f, .00f);
                case BodyMark.Inverted:   return At(-.22f, .00f);
                case BodyMark.Extend:     return At( .17f, .15f);
                case BodyMark.Drop:       return At( .12f,-.38f);
                case BodyMark.AirFore:    return At(-.30f,-.10f);
                case BodyMark.AirFinish:  return At(-.27f,-.03f);
                case BodyMark.AirReturn:  return At(-.32f, .30f);
                case BodyMark.AirRelease: return At(-.25f, .09f);
                case BodyMark.Wall:       return At( .22f,-.18f);
                case BodyMark.Swim:       return At(-.16f,-.17f);
                case BodyMark.SwimBack:   return At(-.18f,-.10f);
                case BodyMark.Shade:      return At(-.18f,-.05f);
                case BodyMark.Drill:      return At( .00f,-.20f);
                default:                  return new Vector2(-.20f,-.065f);
            }
        }

        // Only called for combat drawings. Some of these cels are also
        // used during ordinary traversal, which keeps the standing box.
        internal static BodyMark Cel(int cel)
        {
            switch(cel)
            {
                case 59:return BodyMark.Lift;
                case 49:case 51:case 54:case 55:return BodyMark.Sweep;
                case 37:return BodyMark.Turn;
                case 52:return BodyMark.Over;
                case 53:case 46:return BodyMark.Return;
                case 47:return BodyMark.Settle;
                case 40:case 41:case 44:case 45:return BodyMark.Saw;
                case 38:case 39:case 58:case 50:return BodyMark.SawEnd;
                case 9:case 10:case 11:case 12:return BodyMark.Cyclone;
                case 16:case 18:case 19:case 22:case 25:case 29:return BodyMark.Jump;
                case 20:return BodyMark.Tuck;
                case 24:return BodyMark.Raised;
                case 21:case 26:case 28:return BodyMark.Extend;
                case 23:return BodyMark.Drop;
                default:return BodyMark.Stand;
            }
        }
        internal static BodyMark Plunge(float elapsed,bool fourth)
        {
            if(fourth)return BodyMark.Drop;
            int cel=SlyView.PlungeFrame(elapsed,out float angle);
            return angle==180f?BodyMark.Inverted:Cel(cel);
        }
        internal static BodyMark Side(bool wall,bool water,bool back,int step)
        {
            if(step<0 || step>4)return BodyMark.Stand;
            if(wall)return BodyMark.Wall;
            if(water)return back && step<3?BodyMark.SwimBack:BodyMark.Swim;
            if(back)return step<3?BodyMark.AirReturn:BodyMark.AirRelease;
            return step<3?BodyMark.AirFore:BodyMark.AirFinish;
        }
        internal static int ArtCel(bool dash,float age)=>dash?
            (age<.065f?49:age<.13f?51:54):(age<.06f?52:age<.12f?53:46);
    }

    internal sealed partial class SlyView
    {
        // On the opening FixedUpdate, LateUpdate may not have seen the
        // first live collider yet. Use age zero until it has been drawn.
        internal BodyMark ArtBody(int code,float now)
        {
            bool dash=code==36;
            if(!Live(dash?dashBox:bigBox))
                return dash && shown && kind==code?BodyMark.Sweep:BodyMark.Stand;
            float age=contact && kind==code?Mathf.Max(0,now-opened):0;
            return BodyAnchor.Cel(BodyAnchor.ArtCel(dash,age));
        }
    }

    internal sealed partial class Player
    {
        int MotorCel()=>InkEnabled?StrideFlow.CombatFrame(motor.stage,pose,motor.Guided,motor.Stationary,lib):
            lib.clips[pose.clip].Sample(pose.elapsed);

        BodyMark AttackBody()
        {
            var s=hero.cState;
            if(!hero.isActiveAndEnabled || Lost(s) || s.focusing || IsBraced)return BodyMark.Stand;
            if(Busy)
            {
                if(!hasPose || motor.skill==Skill.Dodge || motor.stage==Stage.Bounce ||
                   motor.stage==Stage.Fly || motor.stage==Stage.Away || motor.stage==Stage.Brake)
                    return BodyMark.Stand;
                if(motor.stage==Stage.Stab)return BodyAnchor.Plunge(pose.elapsed,motor.Fourth);
                return BodyAnchor.Cel(MotorCel());
            }
            string clip=animator?animator.CurrentClip?.name:null;
            int art=view.ArtCode(clip);
            if(art!=0)return view.ArtBody(art,Time.time);
            if(clip=="NA Cyclone")return BodyMark.Cyclone;
            if(s.shadowDashing && InkEnabled && hero.playerData!=null && hero.playerData.equippedCharm_16)
                return hero.dashingDown?BodyMark.Drill:BodyMark.Shade;
            if(hero.controlReqlinquished || s.dashing || s.backDashing || s.shadowDashing ||
                s.casting || s.superDashing)return BodyMark.Stand;

            float age=Time.time-actionTime;
            if(verticalBlade!=null && (verticalBlade.LiveEdge || s.attacking && age>=0 && age<.40f))
                return BodyAnchor.Cel(VerticalFrame(verticalBlade.up,verticalBlade.step,age));
            if(pogoTime>=0 && finishingPogo && Time.time-pogoTime<.165f)
                return BodyAnchor.Cel(PogoCel(Time.time-pogoTime));
            if(move==Strike.None || !s.attacking || age<0 || age>=.40f)return BodyMark.Stand;
            if(!InkEnabled)
            {
                var mark=BodyAnchor.Cel(AttackFrame(move,age));
                return move==Strike.Wall?BodyMark.Wall:mark;
            }
            if(move==Strike.Up || move==Strike.Down)
                return BodyAnchor.Cel(VerticalFrame(move==Strike.Up,5,age));
            if(sideWall && !s.wallSliding)return BodyMark.Stand;
            if(sideClosed>=0)
            {
                // The airborne follow-through holds its last shoulder briefly.
                // Never prolong the actual slash or its clash collider.
                if(airStroke && !AirLanding(s) && Time.time-sideClosed<.056f)
                    return BodyAnchor.Side(false,false,sideBackhand,4);
                return BodyMark.Stand;
            }
            if(!sideNail)return BodyMark.Stand;
            return BodyAnchor.Side(sideWall,waterStroke!=null,sideBackhand,sideStep);
        }

        // Plugin.FixedUpdate is ordered after the KIS nail and hero steps.
        // The child mirrors with the hero, so a second X flip would be wrong.
        internal void AlignAttackBody()
        {
            if(!hero || hero.cState?.isPaused==true)return;
            SyncHurtbox(AttackBody());
        }
    }
}
