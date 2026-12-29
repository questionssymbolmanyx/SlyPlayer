using System;
using System.Collections.Generic;
using UnityEngine;
using H=Knight.HeroController;
using Slash=Knight.NailSlash;

namespace GodhomeSage
{
    // Only borrow geometry. KIS still controls every trigger, damage FSM,
    // limiter, hit window and cancel. Coordinates below are in Sly pose space.
    internal sealed class NativeShapes : IDisposable
    {
        // The three cyclone cels extend farther to the left of the grip.
        // Keep separate sources for the two halves and the original centre seam.
        internal static readonly Vector2[] CycloneLeft={
            new Vector2(-.024f,1.31f),new Vector2(-2.16f,1.23f),
            new Vector2(-4.82f,.90f),new Vector2(-6.36f,.46f),
            new Vector2(-6.86f,.08f),new Vector2(-6.86f,-.39f),
            new Vector2(-6.41f,-.80f),new Vector2(-5.61f,-1.14f),
            new Vector2(-4.42f,-1.37f),new Vector2(-2.76f,-1.52f),
            new Vector2(-.024f,-1.53f)
        };
        internal static readonly Vector2[] CycloneRight={
            new Vector2(.024f,1.31f),new Vector2(1.65f,1.31f),
            new Vector2(3.63f,1.1f),new Vector2(5.26f,.69f),
            new Vector2(5.93f,.27f),new Vector2(6.12f,-.15f),
            new Vector2(5.98f,-.66f),new Vector2(5.14f,-1.04f),
            new Vector2(3.9f,-1.25f),new Vector2(.024f,-1.53f)
        };
        internal static readonly Vector2 ShadowAcross=new Vector2(3.84f,.64f);
        internal static readonly Vector2 ShadowDown=new Vector2(.64f,3.84f);
        internal static readonly Vector2 ShadowCenter=new Vector2(.08f,0f);
        internal static readonly Vector2 DrillCenter=new Vector2(0f,.32f);

        // AirCut and AirReturn steel layers, frames 1-4. The hand positions
        // and the nail-length multiplier are shared with SlyView.DrawMotion.
        internal static readonly Vector2[] WaterFore1={
            new Vector2(-.19f,-.18f),new Vector2(-.05f,.05f),
            new Vector2(-.26f,3.95f),new Vector2(-1.60f,2.99f),
            new Vector2(-2.35f,2.05f),new Vector2(-1f,.17f)
        };
        internal static readonly Vector2[] WaterFore2={
            new Vector2(.46f,2.06f),new Vector2(-.08f,2.26f),
            new Vector2(-1.05f,2.30f),new Vector2(-1.99f,1.98f),
            new Vector2(-2.47f,1.63f),new Vector2(-2.95f,1.09f),
            new Vector2(-3.36f,.10f),new Vector2(-1.12f,-.41f),
            new Vector2(-.27f,-.34f)
        };
        internal static readonly Vector2[] WaterFore3={
            new Vector2(-.12f,2.19f),new Vector2(-.54f,2.24f),
            new Vector2(-1.28f,2.10f),new Vector2(-1.90f,1.86f),
            new Vector2(-2.33f,1.56f),new Vector2(-2.74f,1.14f),
            new Vector2(-3.11f,.48f),new Vector2(-3.25f,.06f),
            new Vector2(-3.34f,-.92f),new Vector2(-.87f,-.75f),
            new Vector2(-.23f,-.45f)
        };
        internal static readonly Vector2[] WaterFore4={
            new Vector2(-.14f,-.43f),new Vector2(-.21f,-.19f),
            new Vector2(-2.57f,1.38f),new Vector2(-2.98f,1.13f),
            new Vector2(-3.30f,.01f),new Vector2(-3.30f,-.68f),
            new Vector2(-3.18f,-1.25f),new Vector2(-.80f,-.89f)
        };
        internal static readonly Vector2[] WaterBack1={
            new Vector2(-.18f,-.08f),new Vector2(-1.02f,-.31f),
            new Vector2(-2.56f,-1.83f),new Vector2(-1.87f,-2.96f),
            new Vector2(-.97f,-3.86f),new Vector2(-.07f,-.29f)
        };
        internal static readonly Vector2[] WaterBack2={
            new Vector2(.64f,-2.55f),new Vector2(-.22f,-.12f),
            new Vector2(-1f,-.04f),new Vector2(-3.36f,-.61f),
            new Vector2(-2.81f,-1.76f),new Vector2(-2.20f,-2.34f),
            new Vector2(-1.70f,-2.63f),new Vector2(-1.06f,-2.82f),
            new Vector2(-.38f,-2.83f),new Vector2(.28f,-2.73f)
        };
        internal static readonly Vector2[] WaterBack3={
            new Vector2(-.08f,-2.72f),new Vector2(-.22f,-.04f),
            new Vector2(-.89f,.27f),new Vector2(-3.33f,.50f),
            new Vector2(-3.27f,-.28f),new Vector2(-3.16f,-.83f),
            new Vector2(-2.77f,-1.59f),new Vector2(-2.32f,-2.08f),
            new Vector2(-1.89f,-2.37f),new Vector2(-1.24f,-2.63f),
            new Vector2(-.52f,-2.77f)
        };
        internal static readonly Vector2[] WaterBack4={
            new Vector2(-.14f,-.06f),new Vector2(-.75f,.42f),
            new Vector2(-3.07f,.94f),new Vector2(-3.25f,.22f),
            new Vector2(-3.27f,-.41f),new Vector2(-3.06f,-1.34f),
            new Vector2(-2.66f,-1.66f),new Vector2(-.20f,-.30f)
        };
        static readonly Vector2[][] WaterFore={WaterFore1,WaterFore2,WaterFore3,WaterFore4};
        static readonly Vector2[][] WaterBack={WaterBack1,WaterBack2,WaterBack3,WaterBack4};

        // Invert the XY submatrix only. KIS can set scale.z to zero. Keep
        // the hero transform out of the product so its flip applies once.
        static bool Relative(Transform root,Transform child,out Matrix4x4 m)
        {
            m=Matrix4x4.identity;
            while(child && child!=root)
            {
                m=Matrix4x4.TRS(child.localPosition,child.localRotation,child.localScale)*m;
                child=child.parent;
            }
            return child && Mathf.Abs(m.m00*m.m11-m.m01*m.m10)>.00001f;
        }
        static Vector2 InverseXY(Matrix4x4 m,Vector2 p)
        {
            float det=m.m00*m.m11-m.m01*m.m10;
            float x=p.x-m.m03,y=p.y-m.m13;
            return new Vector2((m.m11*x-m.m01*y)/det,(m.m00*y-m.m10*x)/det);
        }
        sealed class Outline
        {
            readonly PolygonCollider2D box;
            readonly List<Vector2> local=new List<Vector2>(12);
            Vector2[] saved,last;
            Matrix4x4 matrix;
            Vector2 offset;
            internal Outline(Transform child){box=child?child.GetComponent<PolygonCollider2D>():null;}
            internal bool Ready=>box && box.pathCount==1;
            internal bool Live=>Ready && box.enabled && box.gameObject.activeInHierarchy;
            internal void Apply(Transform root,Vector2[] points,Vector2 origin,float length)
            {
                if(!Ready || !Relative(root,box.transform,out var m)){Restore();return;}
                var off=box.offset;
                // A spin keeps this path through several KIS hit windows.
                if(last==points && m==matrix && off==offset)return;
                if(saved==null)saved=box.GetPath(0);
                local.Clear();
                foreach(var p in points)local.Add(InverseXY(m,origin+p*length)-off);
                box.SetPath(0,local);
                last=points;matrix=m;offset=off;
            }
            internal void Restore()
            {
                if(saved!=null && Ready)box.SetPath(0,saved);
                saved=last=null;
            }
        }

        internal sealed class WaterStroke : IDisposable
        {
            readonly Outline hit,clash;
            readonly Vector2[][] shapes;
            readonly Transform root;
            readonly float pivot,length;
            internal float Tip {get;private set;}
            internal WaterStroke(Transform hero,Slash slash,bool back,float y,float reach)
            {
                root=hero;pivot=y;length=reach;
                hit=new Outline(slash.transform);
                clash=new Outline(slash.transform.Find("Clash Tink"));
                shapes=back?WaterBack:WaterFore;
            }
            internal void Step(int step,Library.Frame frame)
            {
                if(step<1 || step>4 || !hit.Ready || !clash.Ready)return;
                float k=(1f-length)/Library.Pixels;
                var origin=new Vector2(k*frame.hx,pivot-k*frame.hy);
                var shape=shapes[step-1];
                hit.Apply(root,shape,origin,length);
                clash.Apply(root,shape,origin,length);
                Tip=0;
                foreach(var p in shape)Tip=Mathf.Max(Tip,-origin.x-p.x*length);
            }
            public void Dispose(){hit.Restore();clash.Restore();}
        }

        readonly Transform root;
        readonly Outline left,right;
        readonly BoxCollider2D shadow;
        readonly Vector2 pivot;
        bool resized;
        Vector2 oldSize,oldOffset;
        internal NativeShapes(H hero,float y)
        {
            root=((Component)hero).transform;
            pivot=new Vector2(0,y);
            left=new Outline(root.Find("Attacks/Cyclone Slash/Hits/Hit L"));
            right=new Outline(root.Find("Attacks/Cyclone Slash/Hits/Hit R"));
            shadow=hero.sharpShadowPrefab?hero.sharpShadowPrefab.GetComponent<BoxCollider2D>():null;
        }
        void RestoreShadow()
        {
            if(resized && shadow){shadow.size=oldSize;shadow.offset=oldOffset;}
            resized=false;
        }
        internal void Sync(bool allow,bool down)
        {
            if(allow && left.Live)left.Apply(root,CycloneLeft,pivot,1f);
            else left.Restore();
            if(allow && right.Live)right.Apply(root,CycloneRight,pivot,1f);
            else right.Restore();
            if(!allow || !shadow || !shadow.enabled || !shadow.gameObject.activeInHierarchy ||
               !Relative(root,shadow.transform,out var m)){RestoreShadow();return;}
            // Sharp Shadow is an axis-aligned child of Attacks. Only its
            // charm damage box changes. Never move or resize the hero.
            if(!resized){oldSize=shadow.size;oldOffset=shadow.offset;resized=true;}
            var size=down?ShadowDown:ShadowAcross;
            var offset=InverseXY(m,pivot+(down?DrillCenter:ShadowCenter));
            float area=Mathf.Abs(m.m00*m.m11-m.m01*m.m10);
            var scaled=new Vector2((Mathf.Abs(m.m11)*size.x+Mathf.Abs(m.m01)*size.y)/area,
                (Mathf.Abs(m.m00)*size.y+Mathf.Abs(m.m10)*size.x)/area);
            if(shadow.size!=scaled)shadow.size=scaled;
            if(shadow.offset!=offset)shadow.offset=offset;
        }
        public void Dispose(){left.Restore();right.Restore();RestoreShadow();}
    }
}
