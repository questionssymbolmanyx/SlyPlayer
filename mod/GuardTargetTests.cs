using System;
using UnityEngine;

namespace GodhomeSage
{
    internal static class GuardTargetTests
    {
        static void Check(bool ok,string what)
        {
            if(!ok)throw new Exception("Guard target: "+what);
        }
        static bool DashContains(float x,float y)
        {
            var path=ArtFrame.Dash;
            int winding=0;
            var a=path[path.Length-1];
            foreach(var b in path)
            {
                float side=(b.x-a.x)*(y-a.y)-(b.y-a.y)*(x-a.x);
                if(a.y<=y && b.y>y && side>0)winding++;
                if(a.y>y && b.y<=y && side<0)winding--;
                a=b;
            }
            return winding!=0;
        }
        internal static void Run()
        {
            Check(DashContains(-7.7748f,3.39f) && DashContains(-10.2528f,-.42f),
                "dash slash follows the extended upper bow and lower lip");
            Check(!DashContains(-7.7748f,3.75f) && !DashContains(-10.2528f,-.75f) &&
                !DashContains(2.8452f,2.6f),"dash slash keeps the outer limits and heel notch");
            Check(DashContains(-12.24f,.84f) && !DashContains(-12.27f,.84f) &&
                DashContains(-11f,1f) && !DashContains(3.87f,3.94f),"dash tip and fixed heel");
            float left=0,right=0,bottom=0,top=0;
            foreach(var vertex in ArtFrame.Dash)
            {
                left=Math.Min(left,vertex.x);right=Math.Max(right,vertex.x);
                bottom=Math.Min(bottom,vertex.y);top=Math.Max(top,vertex.y);
            }
            Check(Math.Abs(left+12.2588f)<.0001f && Math.Abs(right-3.86f)<.0001f &&
                bottom==-.97f && top==4.21f,"dash changes only forward extent");
            var light=ArtFrame.Original(true);
            Check(Math.Abs(light.x-8.77f*light.w-left)<.0001f &&
                Math.Abs(light.x+4.89f*light.w-right)<.0001f &&
                light.h==.9318752f && light.y==.17379f,"dash light and collider stay aligned");
            Console.WriteLine("Dash reach: 12.2588 forward, 3.86 rear, width 16.1188, height 5.18 verified.");
            var pick=new GuardTarget();
            Check(pick.Consider(301,10,30),"first body");
            Check(pick.Consider(301,14,12) && !pick.Multiple,"nearer sibling");
            Check(pick.Consider(301,-8,12) && !pick.Multiple,"stable tie");
            Check(!pick.Consider(302,17,38) && pick.Multiple,"unattributed shot with a second enemy");
            Check(GuardTarget.Melee(new Vector2(3,1)),"close counter retains original timing");
            Check(GuardTarget.Melee(new Vector2(7.8f,.4f)),"low sweep");
            Check(!GuardTarget.Melee(new Vector2(2f,8f)),"high dive");
            Check(!GuardTarget.Melee(new Vector2(7f,3f)),"diagonal outside melee");
            Check(GuardTarget.Offset(new Vector2(1,1)).sqrMagnitude==0,"no pushback");
            Check(GuardTarget.Offset(new Vector2(20,1)).sqrMagnitude>GuardTarget.Budget*GuardTarget.Budget,
                "unreachable shooter");
            foreach(var face in new[]{1,-1})
            {
                Check(GuardTarget.InGreatArc(new Vector2(-face*3.55f,5.57f),face) &&
                    GuardTarget.InGreatArc(new Vector2(-face*5.1f,-.55f),face),
                    "upper streak and rear blade on both facings");
                Check(!GuardTarget.InGreatArc(new Vector2(-face*3.55f,4.3f),face) &&
                    !GuardTarget.InGreatArc(new Vector2(-face*5.7f,-.55f),face),
                    "empty notch and space beyond the rear blade");
                // Release-frame enemy centre offsets from 2.60.3. These are
                // conservative point targets; a real rim can be nearer.
                foreach(var p in new[]{new Vector2(11.2f,1.1f),new Vector2(10.4f,10.5f),
                    new Vector2(7f,8f),new Vector2(4.5f,10.5f),new Vector2(12.4f,1.8f),
                    new Vector2(9.6f,6.7f),new Vector2(0,9f),new Vector2(0,-9f)})
                {
                    var edge=new Vector2(face*p.x,p.y);
                    Check(edge.sqrMagnitude<GuardTarget.Search*GuardTarget.Search,"visible shooter within search");
                    Check(!GuardTarget.InGreatArc(edge,face),"initial miss");
                    var move=GuardTarget.Offset(edge);
                    Check(move.sqrMagnitude<=GuardTarget.Budget*GuardTarget.Budget,"bounded pursuit");
                    Check(GuardTarget.InGreatArc(edge-move,face),"within native great slash after travel");
                    if(p.x==0)Check(move.x==0,"vertical pursuit stays vertical");
                }
            }
            Console.WriteLine("Guard target selection, mirrored pursuit and native counter arc verified.");
        }
    }
}
