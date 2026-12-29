using System;
using UnityEngine;
using Slash=Knight.NailSlash;

namespace GodhomeSage
{
    // KIS owns the four active steps, the event limiter and recoil. Project
    // one sweep on the same collider, never re-arm it between poses.
    internal sealed class LateralBlade : IDisposable
    {
        internal const float WallExtension=1.36f;
        const float AirBase=4.65f,AirHeight=2.85f;
        internal static float AirTip(float charm)=>AirBase*charm;
        internal static float AirLightHeight(float charm)=>AirHeight*charm;
        const float GripX=37f/64f,GripY=-10f/64f;
        // WallCut #122 lifts above the head. #124–128 fan out toward
        // the free side. The first grip is higher than the outward grip.
        static readonly Vector2[] wallLift={
            new Vector2(-.25f,3.96f),new Vector2(.37f,3.91f),
            new Vector2(1.39f,2.97f),new Vector2(2.21f,1.92f),
            new Vector2(2.17f,1.56f),new Vector2(.75f,-.10f),
            new Vector2(-.25f,-.39f)
        };
        const float WallTip=2.82f;
        static readonly Vector2[] wallArc={
            new Vector2(-.57f,2.58f),new Vector2(.24f,2.53f),
            new Vector2(1.05f,2.33f),new Vector2(1.72f,2.01f),
            new Vector2(2.22f,1.54f),new Vector2(2.61f,.95f),
            new Vector2(WallTip,.28f),new Vector2(2.80f,-.47f),
            new Vector2(2.64f,-.72f),new Vector2(2.29f,-.87f),
            new Vector2(-.30f,-1.13f)
        };
        // Forward fan shared by both hands, damage and clash. Keep the
        // two inner points at their old positions so the edge still covers
        // close contact. Never project behind the player or add a second hit.
        static readonly Vector2[] airArc={
            new Vector2(-.0975f,.9225f),new Vector2(-.38f,2.58f),
            new Vector2(-1.26f,AirHeight),new Vector2(-2.33f,2.52f),
            new Vector2(-3.27f,1.99f),new Vector2(-3.99f,1.37f),
            new Vector2(-4.40f,.74f),new Vector2(-AirBase,0f),
            new Vector2(-4.40f,-.74f),new Vector2(-3.99f,-1.37f),
            new Vector2(-3.27f,-1.99f),new Vector2(-2.33f,-2.52f),
            new Vector2(-1.26f,-AirHeight),new Vector2(-.38f,-2.58f),
            new Vector2(-.0975f,-.8625f)
        };

        readonly PolygonCollider2D hit,clash;
        readonly Vector2[] original,originalClash,edge,clashEdge,lift,clashLift;
        bool applied;
        internal readonly float tip;
        internal bool Ready=>original!=null && hit && clash;
        internal LateralBlade(Slash nail,bool wall,float pivot,float charm)
        {
            hit=nail.GetComponent<PolygonCollider2D>();
            var child=nail.transform.Find("Clash Tink");
            clash=child?child.GetComponent<PolygonCollider2D>():null;
            if(!hit || !clash || hit.pathCount!=1 || clash.pathCount!=1)return;
            var pos=nail.transform.localPosition;
            var sc=nail.transform.localScale;
            var cp=pos+Vector3.Scale(child.localPosition,sc);
            var cs=Vector3.Scale(child.localScale,sc);
            if(Mathf.Abs(sc.x)<.001f || Mathf.Abs(sc.y)<.001f ||
               Mathf.Abs(cs.x)<.001f || Mathf.Abs(cs.y)<.001f)return;

            var path=wall?wallArc:airArc;
            float length=wall?WallExtension*charm:charm;
            if(wall)
            {
                var hand=new Vector3(31f/64f,0,0);
                lift=HitShape.Project(wallLift,pos-hand,sc,hit.offset,pivot+4f/64f,length);
                clashLift=HitShape.Project(wallLift,cp-hand,cs,clash.offset,pivot+4f/64f,length);
                pos.x-=GripX;cp.x-=GripX;pivot+=GripY;
            }
            edge=HitShape.Project(path,pos,sc,hit.offset,pivot,length);
            clashEdge=HitShape.Project(path,cp,cs,clash.offset,pivot,length);
            original=hit.GetPath(0);originalClash=clash.GetPath(0);
            tip=wall?GripX+WallTip*length:AirTip(charm);
        }
        internal void Step(int step)
        {
            if(!Ready || (step!=1 && (step!=2 || lift==null)))return;
            bool high=step==1 && lift!=null;
            applied=true;
            hit.SetPath(0,high?lift:edge);
            clash.SetPath(0,high?clashLift:clashEdge);
        }
        public void Dispose()
        {
            if(!applied)return;
            applied=false;
            if(hit && hit.pathCount==1)hit.SetPath(0,original);
            if(clash && clash.pathCount==1)clash.SetPath(0,originalClash);
        }
    }
}
