using System;
using UnityEngine;
using HutongGames.PlayMaker;
using Slash=Knight.NailSlash;

namespace GodhomeSage
{
    // Preserve the player's real nail, charm scaling, damage FSM, and Clash Tink.
    // Both paths are expressed in the original owner's space, never screen space.
    internal sealed partial class HitShape : IDisposable
    {
        readonly PolygonCollider2D hit,clash;
        readonly Vector2[] oldHit,oldClash;
        readonly MeshRenderer renderer;
        readonly FsmFloat direction;
        readonly FsmBool circular;
        readonly bool wasOff,wasCircle;
        readonly float oldDirection,rootY,factor;
        internal readonly Slash owner;
        internal static float BakedScale(float charm)=>charm<=1f?charm:1f+(charm-1f)*.40f;
        // 1.13 converts the normalized strokes to the unadorned bright
        // edge. A second length charm then reaches the soft outer halo.
        internal static float SweepScale(float charm)=>1.13f*(charm<=1f?charm:1f+(charm-1f)*.125f);
        internal float GroundScale {get;}
        internal float SpinRadius=>Tuning.Radius*factor;
        internal static float ScaleFor(Blade b,float sweep,float spin)
        {
            switch(b)
            {
                case Blade.One:case Blade.Two:case Blade.Three:case Blade.Four:return sweep;
                case Blade.Dive:case Blade.Launch:return 1f;
                default:return spin;
            }
        }
        internal Blade blade {get;private set;}
        internal static readonly Vector2[] Circle=MakeCircle(40,Tuning.Radius);
        internal static Vector2[] Vertices(Blade b)
        {
            switch(b)
            {
                case Blade.One:return Tuning.S1;
                case Blade.Two:return Tuning.S2;
                case Blade.Three:return Tuning.S3;
                case Blade.Four:return Tuning.S4;
                case Blade.Whirl:return Tuning.Cyclone;
                case Blade.Spin:return Circle;
                case Blade.Dive:return DivePath;
                case Blade.Launch:return LaunchPath;
                default:return null;
            }
        }
        static Vector2[] MakeCircle(int count,float radius)
        {
            var points=new Vector2[count];
            for(int i=0;i<count;i++)
            {
                double a=i*(2.0*Math.PI/count);
                points[i]=new Vector2((float)Math.Cos(a)*radius,(float)Math.Sin(a)*radius);
            }
            return points;
        }
        internal static Vector2[] Project(Vector2[] shape,Vector3 pos,Vector3 scale,Vector2 offset,float y,float reach)
        {
            // KIS sets scale.z to zero, so inverting the 3D matrix would lose X and Y.
            if(Math.Abs(scale.x)<.001f || Math.Abs(scale.y)<.001f)throw new ArgumentException("Degenerate nail scale");
            var pts=new Vector2[shape.Length];
            for(int i=0;i<pts.Length;i++)
                pts[i]=new Vector2((shape[i].x*reach-pos.x)/scale.x-offset.x,
                                   (shape[i].y*reach+y-pos.y)/scale.y-offset.y);
            return pts;
        }
        public HitShape(Slash slash,float bodyY,float reach)
        {
            owner=slash;limiter=slash.GetComponent<LimitSendEvents>();
            hit=slash.GetComponent<PolygonCollider2D>();
            var child=slash.transform.Find("Clash Tink");
            clash=child?child.GetComponent<PolygonCollider2D>():null;
            renderer=slash.GetComponent<MeshRenderer>();
            if(!hit || !clash || hit.pathCount!=1 || clash.pathCount!=1 || !renderer)
                throw new InvalidOperationException("Unexpected KIS nail layout");
            wasOff=renderer.forceRenderingOff;
            oldHit=hit.GetPath(0);oldClash=clash.GetPath(0);
            rootY=bodyY;
            float charm=Mathf.Clamp(Mathf.Abs(slash.transform.localScale.x/slash.scale.x),.7f,1.8f);
            // These four baked strokes and the saw do not grow with KIS's
            // nail renderer. Reduce only the extra charm reach, preserving
            // the user Reach slider and a shared scale for all aim probes.
            factor=BakedScale(charm)*reach;
            GroundScale=SweepScale(charm)*reach;
            foreach(var fsm in slash.GetComponents<PlayMakerFSM>())
            {
                if(fsm.FsmName!="damages_enemy")continue;
                direction=fsm.FsmVariables.FindFsmFloat("direction");
                circular=fsm.FsmVariables.FindFsmBool("circleDirection");
                if(direction!=null)oldDirection=direction.Value;
                if(circular!=null)wasCircle=circular.Value;
            }
            try
            {
                var original=owner.GetComponent<AudioSource>();
                if(original)original.Stop();
                hit.enabled=clash.enabled=false;SyncLimit();
                renderer.forceRenderingOff=true;
            }
            catch{Dispose();throw;}
        }
        bool flatLaunch,earlyDive;
        internal void Set(Blade b,int facing,float elapsed=0)
        {
            bool flat=b==Blade.Launch && elapsed>=1f/12f;
            if(b==blade && flat==flatLaunch)return;
            if(b!=blade)diveWait?.Clear();
            // Re-arm the native trigger across an early dive or landing, but
            // never give a second launch receipt when the jump pose changes.
            if((blade==Blade.Dive || blade==Blade.Launch) && b!=blade && b!=Blade.Off)
            {hit.enabled=false;SyncLimit();}
            earlyDive=blade==Blade.Launch && b==Blade.Dive;
            flatLaunch=flat;
            if(Beat!=0){Beat=0;contacted?.Clear();}
            if(b!=Blade.Off)
            {
                var points=flat?LiftPath:Vertices(b);var t=owner.transform;
                // The dive uses fixed-size Godhome art.
                float reach=ScaleFor(b,GroundScale,factor);
                var pos=t.localPosition;var scale=t.localScale;
                hit.SetPath(0,Project(points,pos,scale,hit.offset,rootY,reach));
                var parry=clash.transform;
                var p=pos+Vector3.Scale(parry.localPosition,scale);
                var sc=Vector3.Scale(parry.localScale,scale);
                clash.SetPath(0,Project(points,p,sc,clash.offset,rootY,reach));
                if(direction!=null)direction.Value=facing>0?0f:180f;
                if(circular!=null)circular.Value=b==Blade.Spin || b==Blade.Whirl;
            }
            hit.enabled=b!=Blade.Off;
            clash.enabled=hit.enabled && b!=Blade.Dive && b!=Blade.Launch;
            if(b==Blade.Dive || blade==Blade.Dive || b==Blade.Launch || blade==Blade.Launch)SyncLimit();
            blade=b;
            if(b==Blade.Off)SyncLimit();
        }
        public void Dispose()
        {
            if(hit){hit.enabled=false;if(hit.pathCount==1)hit.SetPath(0,oldHit);}
            if(clash){clash.enabled=false;if(clash.pathCount==1)clash.SetPath(0,oldClash);}
            if(renderer)renderer.forceRenderingOff=wasOff;
            if(direction!=null)direction.Value=oldDirection;
            if(circular!=null)circular.Value=wasCircle;
            diveTargets?.Clear();diveWait?.Clear();
            Beat=0;blade=Blade.Off;
        }
    }
}
