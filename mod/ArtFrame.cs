using System;
using UnityEngine;

namespace GodhomeSage
{
    // GG_Sly light transforms. Body Y is applied once by the
    // caller. Track #30's main sweep is cel #106, track #36's is cel #99.
    internal struct ArtFrame
    {
        internal float x,y,w,h;
        // Left-facing local space. Fix the rear edge, so the extra reach
        // goes forward on either facing. Apply this once to the collider
        // and identically to both the live light (#99) and its fade (#100).
        const float DashHeel=3.86f, DashWidth=1.18f;
        static float DashX(float x)=>DashHeel+(x-DashHeel)*DashWidth;
        static Vector2[] ExtendDash(Vector2[] points)
        {
            for(int i=0;i<points.Length;i++)points[i].x=DashX(points[i].x);
            return points;
        }
        internal static ArtFrame Original(bool dash)=>dash?
            new ArtFrame{x=DashX(-1.03f),y=.17379f,w=DashWidth,h=.9318752f}:
            new ArtFrame{x=.38f,y=.75f,w=1.340253f,h=1.475783f};
        // Clockwise, in the same left-facing pivot space as PaintEdge.
        // #106 reaches behind the head at the top, then #53 sweeps back
        // across waist height. Keep the notch between those two tips.
        internal static readonly Vector2[] Great={
            new Vector2(4.52f,-2.29f),new Vector2(.87f,-4.22f),
            new Vector2(-.93f,-4.92f),new Vector2(-2.46f,-5.32f),
            new Vector2(-3.58f,-5.47f),
            new Vector2(-5.28f,-5.47f),new Vector2(-7.08f,-5.29f),
            new Vector2(-7.62f,-4.87f),new Vector2(-8.48f,-3.14f),
            new Vector2(-8.51f,-2.10f),new Vector2(-8.24f,-.72f),
            new Vector2(-7.48f,.68f),new Vector2(-5.72f,2.60f),
            new Vector2(-4.13f,3.67f),new Vector2(-2.55f,4.56f),
            new Vector2(-.60f,5.31f),new Vector2(1.28f,5.81f),
            new Vector2(4.16f,5.79f),new Vector2(3.46f,5.22f),
            new Vector2(1.53f,4.07f),new Vector2(1.28f,3.58f),
            new Vector2(3.05f,3.55f),new Vector2(3.84f,3.23f),
            new Vector2(4.64f,2.05f),new Vector2(5.07f,1.02f),
            new Vector2(5.34f,.05f),new Vector2(5.34f,-.83f),
        };
        // Keep the traced curve and heel notch of #99.
        internal static readonly Vector2[] Dash=ExtendDash(new Vector2[]{
            new Vector2(3.57f,-.97f),new Vector2(-5.15f,-.97f),
            new Vector2(-6.87f,-.80f),new Vector2(-8.32f,-.50f),
            new Vector2(-9.15f,-.19f),new Vector2(-9.56f,.10f),
            new Vector2(-9.79f,.50f),new Vector2(-9.80f,.84f),
            new Vector2(-9.68f,1.26f),new Vector2(-9.41f,1.78f),
            new Vector2(-8.23f,2.54f),new Vector2(-6.39f,3.40f),
            new Vector2(-4.34f,3.94f),new Vector2(-2.40f,4.16f),
            new Vector2(-.75f,4.21f),new Vector2(3.39f,4.16f),
            new Vector2(3.86f,3.94f),new Vector2(1.17f,2.52f),
        });
    }
    internal sealed partial class SlyView
    {
        readonly PolygonCollider2D bigBox,dashBox;
        float opened,closed;
        bool shown,contact;
        int kind;
        PolygonCollider2D adjusted;
        Vector2[] priorPath,projected;
        Matrix4x4 previous;
        Vector2 previousOffset;
        void RestoreBlade()
        {
            if(adjusted && adjusted.pathCount==1 && priorPath!=null)adjusted.SetPath(0,priorPath);
            adjusted=null;priorPath=projected=null;
        }
        internal void ClearArt(){RestoreBlade();kind=0;shown=contact=false;}
        static bool Live(PolygonCollider2D p)=>p && p.gameObject.activeInHierarchy && p.enabled;
        // The blade can shut before the outer FSM enters its brief End
        // state. A disabled collider before the first live frame is wind-up.
        internal int ClosedArt=>shown && (kind==30 || kind==36) &&
            !Live(bigBox) && !Live(dashBox)?kind:0;
        internal int ArtCode(string clip)
        {
            if(Live(bigBox))return 30;
            if(Live(dashBox))return 36;
            return clip=="NA Big Slash"?30:clip=="NA Dash Slash"?36:0;
        }
        // KIS runs the native damage FSM and opens/closes the original collider.
        // Only its path is borrowed. Account for transform changes by other mods
        // without changing their transforms, hit timing or enabled flags.
        internal void SyncNative(bool allow)
        {
            if(allow && Live(bigBox))ProjectBlade(bigBox,false);
            else if(allow && Live(dashBox))ProjectBlade(dashBox,true);
            else if(priorPath!=null)RestoreBlade();
        }
        internal bool ProjectBlade(PolygonCollider2D polygon,bool dash)
        {
            if(adjusted!=polygon)RestoreBlade();
            if(!polygon || polygon.pathCount!=1)return false;
            // Invert XY only. Some KIS transforms have scale.z == 0.
            var local=Matrix4x4.identity;
            var child=polygon.transform;
            while(child && child!=source.transform)
            {
                local=Matrix4x4.TRS(child.localPosition,child.localRotation,child.localScale)*local;
                child=child.parent;
            }
            float det=local.m00*local.m11-local.m01*local.m10;
            if(!child || Math.Abs(det)<.00001f){RestoreBlade();return false;}
            var offset=polygon.offset;
            if(adjusted && previous==local && previousOffset==offset)return true;
            var shape=dash?ArtFrame.Dash:ArtFrame.Great;
            if(!adjusted)
            {
                priorPath=polygon.GetPath(0);
                projected=new Vector2[shape.Length];
                adjusted=polygon;
            }
            for(int i=0;i<shape.Length;i++)
            {
                float dx=shape[i].x-local.m03,dy=shape[i].y+y-local.m13;
                projected[i]=new Vector2((local.m11*dx-local.m01*dy)/det-offset.x,
                                         (local.m00*dy-local.m10*dx)/det-offset.y);
            }
            polygon.SetPath(0,projected);
            previous=local;previousOffset=offset;
            return true;
        }
        void PaintEdge(int id,bool dash,float opacity=1f)
        {
            var frame=ArtFrame.Original(dash);
            Paint(light,id,frame.w,frame.h,frame.x,y+frame.y,-.002f,new Color(1,1,1,opacity));
        }
        internal bool NativeArt(int code,float now,Color tint)
        {
            bool dash=code==36;
            var polygon=dash?dashBox:bigBox;
            if(!polygon)return false;
            if(kind!=code){kind=code;shown=contact=false;}
            bool live=Live(polygon);
            if(live){if(!ProjectBlade(polygon,dash))return false;}
            else RestoreBlade();
            PoseArt(code,live,now,tint);
            return true;
        }
        internal void PoseArt(int code,bool live,float now,Color tint)
        {
            bool dash=code==36;
            if(live && !contact){shown=true;opened=now;}
            if(!live && contact)closed=now;
            contact=live;
            float t=Math.Max(0,now-(live?opened:closed));
            int cel=dash?59:37;
            int arc=-1;
            if(live)
            {
                cel=BodyAnchor.ArtCel(dash,t);
                arc=dash?99:t<.04f?104:t<.08f?105:106;
            }
            else if(shown)
            {
                cel=dash?54:62;
                if(t<.09f)arc=dash?100:t<.03f?107:t<.06f?108:109;
            }
            Draw(cel,1,-1,code,tint);
            if(arc>=0)PaintEdge(arc,dash,live?1f:.36f*(1-t/.09f));
        }
    }

    internal sealed partial class Player
    {
        internal void SyncArtPhysics()
        {
            bool allow=hero && hero.isActiveAndEnabled && !Busy && !Lost(hero.cState);
            view.SyncNative(allow);
            StepArtHits(allow);
        }
    }

    public sealed partial class Plugin
    {
        // Run after KIS and PlayMaker's normal FixedUpdate order, just before
        // the physics solver. The opening tick needs the full sweep as well.
        void FixedUpdate()
        {
            if(!ready || !selected || player==null)return;
            try{player.SyncArtPhysics();player.SyncClashPhysics();player.CycloneStep();player.AlignAttackBody();}catch(Exception ex){Fail(ex);}
        }
    }
}
