using System;
using UnityEngine;
using H=Knight.HeroController;
using State=Knight.HeroControllerStates;
using Slash=Knight.NailSlash;

namespace GodhomeSage
{
    // Keep the KIS nail, direction, one-hit limiter and four live steps.
    // A continuous arc uses one path throughout, including on Clash Tink.
    internal sealed class VerticalBlade : IDisposable
    {
        internal const float OverheadReach=.80f,UnderReach=.80f;

        // The vertical light actually scales with its art. Do not use
        // the compact ground S3, even though the two share cel #52.
        static readonly Vector2[] overArc = new Vector2[] {
            new Vector2(0f, 4.99f),
            new Vector2(1.3f, 4.82f),
            new Vector2(2.46f, 4.45f),
            new Vector2(3.42f, 3.82f),
            new Vector2(4.26f, 2.94f),
            new Vector2(4.85f, 1.95f),
            new Vector2(5.07f, 1.28f),
            new Vector2(0.48f, -0.79f),
            new Vector2(-4.45f, -1.3f),
            new Vector2(-4.72f, -0.39f),
            new Vector2(-4.82f, 0.65f),
            new Vector2(-4.64f, 1.78f),
            new Vector2(-4.22f, 2.75f),
            new Vector2(-3.52f, 3.66f),
            new Vector2(-2.56f, 4.37f),
            new Vector2(-1.33f, 4.82f),
        };
        // Keep both ends below the pivot. The lower edge follows the
        // reflected light, without a bounce against targets above Sly.
        static readonly Vector2[] underArc = new Vector2[] {
            new Vector2(-4.81f, -0.21f),
            new Vector2(-4.76f, -1.13f),
            new Vector2(-4.56f, -2.01f),
            new Vector2(-4.06f, -3.0f),
            new Vector2(-3.31f, -3.85f),
            new Vector2(-2.27f, -4.54f),
            new Vector2(-1.13f, -4.91f),
            new Vector2(0f, -5.02f),
            new Vector2(1.32f, -4.86f),
            new Vector2(2.46f, -4.44f),
            new Vector2(3.38f, -3.84f),
            new Vector2(4.2f, -2.99f),
            new Vector2(4.8f, -2.05f),
            new Vector2(5.06f, -1.18f),
            new Vector2(0.72f, -0.21f),
        };
        internal readonly Slash owner;
        internal readonly bool up;
        internal readonly float extent;
        readonly PolygonCollider2D hit,clash;
        readonly Vector2[] original,originalClash,edge,clashEdge;
        internal int step=-1;
        internal bool LiveEdge=>step>=1 && step<=4 && hit && hit.enabled;

        internal VerticalBlade(Slash nail,bool rising,float pivot,float reach)
        {
            owner=nail;up=rising;
            extent=reach*(up?OverheadReach:UnderReach);
            hit=nail.GetComponent<PolygonCollider2D>();
            var child=nail.transform.Find("Clash Tink");
            clash=child?child.GetComponent<PolygonCollider2D>():null;
            if(!hit || !clash || hit.pathCount!=1 || clash.pathCount!=1)return;
            var pos=nail.transform.localPosition;
            var sc=nail.transform.localScale;
            var cp=pos+Vector3.Scale(child.localPosition,sc);
            var cs=Vector3.Scale(child.localScale,sc);
            if(Mathf.Min(Mathf.Abs(sc.x),Mathf.Abs(sc.y))<.001f ||
               Mathf.Min(Mathf.Abs(cs.x),Mathf.Abs(cs.y))<.001f)return;
            var arc=up?overArc:underArc;
            edge=HitShape.Project(arc,pos,sc,hit.offset,pivot,extent);
            clashEdge=HitShape.Project(arc,cp,cs,clash.offset,pivot,extent);
            original=hit.GetPath(0);originalClash=clash.GetPath(0);
        }
        internal void BeforeStep(int n)
        {
            step=n;
            if(n!=1 || original==null || !hit || !clash)return;
            hit.SetPath(0,edge);
            clash.SetPath(0,clashEdge);
        }
        public void Dispose()
        {
            if(original==null || step<1)return;
            if(hit && hit.pathCount==1)hit.SetPath(0,original);
            if(clash && clash.pathCount==1)clash.SetPath(0,originalClash);
        }
    }

    internal sealed partial class Player
    {
        const float SteadyTime=.060f;
        VerticalBlade verticalBlade;
        float cutStartY,cutStartVy,steadyRemaining;
        bool steadyLogged,cutBounced;

        internal void VerticalStep(Slash slash,int step)
        {
            if(verticalBlade==null || !ReferenceEquals(verticalBlade.owner,slash))return;
            verticalBlade.BeforeStep(step);
            if(step==1)LogCut("arc");
        }
        bool CanMoveCut(State s)=>!Busy && !Interrupted(s) && s.attacking && !s.isPaused &&
            hero.acceptingInput && !s.wallJumping && !s.wallSliding && !hero.wallLocked &&
            !hero.inAcid && !s.spellQuake && rb && rb.simulated && box && box.enabled;
        internal bool OverheadContact=>verticalBlade!=null && verticalBlade.up &&
            verticalBlade.LiveEdge && CanMoveCut(hero.cState);

        void LogCut(string why)
        {
            var cut=verticalBlade;
            if(cut!=null)Trace?.Vertical(why,cut.up,cutStartY,cutStartVy,reach,cut.extent,cut.step);
        }
        void OpenVertical(Slash slash,State s)
        {
            bool up=move==Strike.Up;
            verticalBlade=new VerticalBlade(slash,up,view.PivotY,reach);
            cutStartY=rb.position.y;cutStartVy=rb.linearVelocity.y;
            steadyLogged=cutBounced=false;
            if(!up && !s.onGround && (hero.hero_state==GlobalEnums.ActorStates.idle ||
                hero.hero_state==GlobalEnums.ActorStates.running))LogCut("air_direction");
            steadyRemaining=!up && !s.onGround && CanMoveCut(s)?SteadyTime:0f;
            var original=slash.GetComponent<AudioSource>();
            if(original)original.Stop();
            // Both gestures are now sweeps. Reserve the stab cue for the plunge.
            view.Sound(up?1:0,settings.SoundVolume.Value,up?Tuning.BackslashPitch:Tuning.SlashPitch);
        }
        void CloseVertical()
        {
            var old=verticalBlade;
            if(old==null)return;
            try{LogCut("end");}
            finally{verticalBlade=null;steadyRemaining=0;old.Dispose();}
        }
        void CutBounce()
        {
            if(cutBounced)return;
            cutBounced=true;steadyRemaining=0;
            LogCut("bounce");
        }
        void VerticalPhysics()
        {
            var cut=verticalBlade;
            if(cut==null || cut.up || Time.timeScale<.01f)return;
            var s=hero.cState;
            if(s!=null && s.isPaused)return;
            if(!CanMoveCut(s) || !cut.owner || !cut.owner.isActiveAndEnabled || s.onGround)
            {steadyRemaining=0;return;}
            // The host owns normal, high and mushroom bounces. Record the
            // leading edge even when several fixed steps precede LateUpdate.
            if(s.bouncing || s.shroomBouncing)
            {
                if(!wasBouncing && cut.step>=1 && cut.step<=5)CutBounce();
                steadyRemaining=0;
                return;
            }
            if(steadyRemaining<=0 || cut.step>=5)return;
            float dt=Time.fixedDeltaTime;
            if(dt<=0 || dt>.1f)return;
            steadyRemaining=Mathf.Max(0,steadyRemaining-dt);
            // Arrest a fall and ease leftover upward momentum toward zero.
            // Never reverse the velocity, cancel a jump, or force a dive.
            if(s.jumping || s.doubleJumping)return;
            var velocity=rb.linearVelocity;
            float eased=velocity.y>0f?velocity.y*Mathf.Pow(.4f,dt/.02f):0f;
            if(velocity.y!=eased)rb.linearVelocity=new Vector2(velocity.x,eased);
            if(!steadyLogged){steadyLogged=true;LogCut("steady");}
        }

        internal static int VerticalFrame(bool up,int tick,float age)
        {
            if(tick<1)return up?37:20;
            if(tick<=4)return up?52:tick<=2?24:28;
            if(up)return age<.15f?53:age<.195f?46:age<.23f?47:age<.27f?48:age<.31f?50:62;
            return age<.135f?28:age<.18f?21:age<.215f?26:age<.255f?18:age<.30f?29:19;
        }
        void DrawCut(bool up,float age,Color tint)
        {
            int step=verticalBlade?.step??5;
            bool red=bladeAnimator && bladeAnimator.CurrentClip?.name?.EndsWith(" F",StringComparison.Ordinal)==true;
            float length=verticalBlade?.extent??reach*(up?VerticalBlade.OverheadReach:VerticalBlade.UnderReach);
            if(step>4)length=Mathf.Lerp(length,1f,Mathf.InverseLerp(.10f,up?.15f:.135f,age));
            int frame=VerticalFrame(up,step,age);
            // Let the steel follow the actual jump cut, including on an
            // immediate pogo. Only the outer light comes from the overhead.
            float arc=up || step<1 || step>4?0f:step==1?.62f:step==2?.85f:step==3?.68f:.38f;
            view.DrawVertical(frame,length,tint,maskedRenderer,red,arc);
        }
    }

    internal sealed partial class CombatTrace
    {
        internal void Vertical(string why,bool up,float from,float vyIn,float scale,float extent,int tick)
        {
            if(!Live || p==null || !p.rb || native==null)return;
            Emit("vertical_cut",up?"Up":"Down",current,why,
                "dy="+Num(p.rb.position.y-from)+"|vy="+Num(p.rb.linearVelocity.y)+
                "|reach="+Num(scale)+"|extent="+Num(extent)+"|vyIn="+Num(vyIn)+"|tick="+tick);
        }
    }

    public sealed partial class Plugin
    {
        // Suppress the native downward kick on enemy contact during the
        // actual overhead arc. Free jump release and gravity stay native.
        static bool AllowCutRecoil(H __instance)=>Get(__instance)?.OverheadContact!=true;
    }
}
