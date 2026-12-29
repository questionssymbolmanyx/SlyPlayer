using UnityEngine;
using HarmonyLib;

namespace GodhomeSage
{
    internal sealed partial class Player
    {
        // Flight may use more surfaces than the native wall slide. Only
        // the immediate solid face counts. A trigger is never a foothold.
        readonly RaycastHit2D[] sideHits=new RaycastHit2D[12];
        static readonly ContactFilter2D sideFilter=SideFilter();
        static ContactFilter2D SideFilter()
        {
            var f=new ContactFilter2D{useTriggers=false};
            f.SetLayerMask(Physics2D.AllLayers);
            return f;
        }
        bool SupportsBody(Collider2D c)
        {
            if(!c || c.isTrigger || c==box || c.attachedRigidbody==rb || c.transform.IsChildOf(hero.transform))return false;
            if(Physics2D.GetIgnoreCollision(box,c))return false;
            // A stage's gameplay layer is not a surface classification. Accept
            // actual contact even if its collider overrides the layer matrix.
            int body=box.gameObject.layer,other=c.gameObject.layer;
            if(box.IsTouching(c))return true;
            if(((box.excludeLayers.value & (1<<other)) | (c.excludeLayers.value & (1<<body)))!=0)return false;
            return !Physics2D.GetIgnoreLayerCollision(body,other) ||
                (box.includeLayers.value & (1<<other))!=0 || (c.includeLayers.value & (1<<body))!=0;
        }
    }

    internal sealed partial class CombatTrace
    {
        int wallId,wallDir,verticalId;
        string verticalSkip;
        string wallReason;
        static string WallDetail(FlightContact face)
        {
            var c=face.collider;
            if(!c)return "";
            var parent=c.transform.parent;
            return "|surface="+Clean(c.name)+"|owner="+(parent?Clean(parent.name):"")+
                "|tag="+Clean(c.tag)+"|layer="+c.gameObject.layer+"|kind="+(face.kind??"")+"|uid="+c.GetInstanceID()+
                "|nx="+Num(face.normal.x)+"|ny="+Num(face.normal.y)+"|tilt="+(face.Tilted?1:0);
        }
        void WallDiagnostic(Sensors f)
        {
            var contact=f.verticalFace;
            if(contact.collider && contact.skip!=null)
            {
                int uid=contact.collider.GetInstanceID();
                if(Opt.terrain.Value && (uid!=verticalId || verticalSkip!=contact.skip))
                    Emit("rage_surface_skip","Rage",current,contact.skip,
                        "side="+(contact.normal.y<0?"ceiling":"floor")+WallDetail(contact));
                verticalId=uid;verticalSkip=contact.skip;
            }
            else verticalId=0;
            int id=f.wallObject?f.wallObject.GetInstanceID():0;
            if(id==wallId && f.sideTest==wallDir && f.wallReject==wallReason)return;
            wallId=id;wallDir=f.sideTest;wallReason=f.wallReject;
            if(f.wallReject!=null && Opt.terrain.Value)
                Emit("rage_wall_skip","Rage",current,f.wallReject,"side="+(f.sideTest<0?"left":"right")+WallDetail(f.sideFace));
        }
    }
}
