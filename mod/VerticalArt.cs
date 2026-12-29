using UnityEngine;

namespace GodhomeSage
{
    internal sealed partial class Library
    {
        internal Cel underLight;

        // The lit poses contain a baked swing which hides the far edge
        // of the nail. Preserve the shoulder, cloak and hand, then join the
        // matching solid nail on the shaft, before its black outline starts.
        internal sealed class AirPose
        {
            internal Cel actor,blade;
            internal float edge,rise;
            internal bool mirror;
        }
        internal readonly AirPose[] airPoses=new AirPose[64];
        internal AirPose foreRelease,backRelease;
        void CacheAirPoses()
        {
            // Actor id, head X, grip Y, cut X | steel id, cut X, grip Y | tip X/Y | crop above
            airPoses[49]=AirCel(49,322,315,287, 51,285,45,   2,89,251);
            airPoses[51]=AirCel(51,322, 45,285, 51,285,45,   2,89,  0);
            airPoses[53]=AirCel(53, 57,285, 95, 46,104,68, 382,52,210);
            airPoses[46]=AirCel(46, 58, 68,100, 46,104,68, 382,52,  0);
            // The first unlit drawing needs the whole eye and the black
            // outline at the grip. Keep these cuts local to the release.
            foreRelease=AirCel(51,322,45,289, 51,289,45,  2,89,0);
            backRelease=AirCel(46, 58,68,103, 46,103,68,382,52,0);
        }
        AirPose AirCel(int id,int head,int grip,int joint,int steelId,int cut,int steelGrip,
            int tipX,int tipY,int crop)
        {
            var src=cels[id].image.texture;
            var nail=cels[steelId].image.texture;
            bool mirror=tipX>cut;
            int inner=mirror?joint:src.width-joint,outer=mirror?nail.width-cut:cut;
            return new AirPose{
                mirror=mirror,edge=Mathf.Abs(tipX-cut),
                rise=steelGrip-tipY,
                actor=AirPart(src,mirror?0:joint,0,inner,src.height-crop,
                    mirror?joint:0,src.height-grip),
                blade=AirPart(nail,mirror?cut:0,0,outer,nail.height,
                    mirror?0:outer,nail.height-steelGrip)
            };
        }
        Cel AirPart(Texture2D src,int x,int bottom,int w,int h,int pinX,int pinY)
        {
            var image=Retain(Sprite.Create(src,new Rect(x,bottom,w,h),
                new Vector2(.5f,.5f),Pixels,0,SpriteMeshType.FullRect));
            return new Cel{image=image,offset=new Vector3(w*.5f-pinX,h*.5f-pinY,0)/Pixels};
        }

        // Capture just the falloff of the existing overhead sweep before
        // the parry cache calls Apply(false,true) on the source. Feather
        // towards the grip so there is no rectangular window or second body.
        internal void CacheUnderLight(Texture2D src,int px,int py)
        {
            int w=src.width,h=src.height;
            var pixels=src.GetPixels32();
            for(int row=0;row<h;row++)
            {
                float dy=row+.5f-(h-py);
                float edge=Mathf.SmoothStep(0f,1f,(dy-6f)/72f);
                for(int col=0;col<w;col++)
                {
                    int i=row*w+col;
                    if(pixels[i].a==0)continue;
                    float dx=col+.5f-px;
                    float radius2=dx*dx+dy*dy;
                    float inner=Mathf.SmoothStep(0f,1f,(radius2-104f*104f)/(184f*184f-104f*104f));
                    pixels[i].a=(byte)(pixels[i].a*inner*edge);
                }
            }
            underLight=CacheTrail(src,pixels,px,py,"Sly under light");
        }

        // Sample the entire lit nail on each cel. The edge and the light
        // share a single pair of anchors so the ink at the grip survives.
        internal enum AirLight { Fore, Return, Full }
        readonly Material[] sweepMaterials=new Material[3];
        readonly Mesh[] sweepMeshes=new Mesh[3];

        // Pairs in source pixels from the top left. For the two horizontal
        // cels these are row / cut at the handle. For #52 they are column /
        // bottom cut, skirting the original face in the transparent gap.
        static readonly float[][] airCuts={
            new float[]{.6f,467, 179,467, 253,289, 369,289},
            new float[]{.6f,104, 262,104, 271,103, 276,94, 326,94},
            new float[]{.6f,408, 110,408, 213,324, 255,248, 300,242, 321,251,
                335,261, 344,286, 348,305, 349,345, 363,365, 400,371, 436,363,
                470,340, 503,319, 535,292, 565,270, 595,260, 618.5f,242, 622,241}
        };
        static Vector3 AirContactPoint(AirLight style,float s,float q)
        {
            // Normalized displacement from the grip, along the two axes of
            // the existing attack. Vertical reflection of #52 happens later.
            float edge,h;
            if(style==AirLight.Fore)
            {
                // #49: grip (287,315), tip (1.5,357).
                edge=(287f-s)/285.5f;
                h=(q-315f-42f*edge)/301f;
            }
            else if(style==AirLight.Return)
            {
                // #53: grip (95,285), tip (375,294).
                h=(285f-q+(s-95f)*9f/280f)/282f;
                edge=(s-95f)/280f-h*.31f;
            }
            else
            {
                // #52: grip (349,315), tip (618.5,229). Give the leading
                // shoulder room without curving the ruler-straight blade.
                float z=(s-349f)/(s>349f?269.5f:348f);
                float v=Mathf.Max(0f,z);
                edge=(315f-q-86f*v)*(1f+.32f*v*(1f-v))/313f;
                h=z+.12f*edge;
            }
            return new Vector3(-edge,-h,0);
        }
        internal Mesh AirContact(AirLight style,Texture texture)
        {
            int index=(int)style;
            if(sweepMeshes[index])return sweepMeshes[index];
            var cuts=airCuts[index];
            var points=new Vector3[cuts.Length];
            var uv=new Vector2[points.Length];
            var ink=new Color32[points.Length];
            var triangles=new int[3*(points.Length-2)];
            for(int i=0;i<points.Length;i++)
            {
                int k=i&~1;
                float row=cuts[k],cut=cuts[k+1],s,q;
                if(style==AirLight.Full){s=row;q=i==k?.6f:cut;}
                else
                {
                    q=row;
                    s=style==AirLight.Fore?(i==k?.6f:cut):(i==k?cut:376.4f);
                }
                points[i]=AirContactPoint(style,s,q);
                uv[i]=new Vector2(s/texture.width,1f-q/texture.height);
                ink[i]=Color.white;
                if(i<2)continue;
                int t=3*(i-2);
                triangles[t]=i==k?i-2:i-1;
                triangles[t+1]=i==k?i-1:i-2;
                triangles[t+2]=i;
            }
            var mesh=Retain(new Mesh{name="Sly | Lit nail "+style});
            mesh.vertices=points;
            mesh.uv=uv;
            mesh.colors32=ink;
            mesh.triangles=triangles;
            mesh.RecalculateBounds();
            return sweepMeshes[index]=mesh;
        }


        internal Material AirMaterial(Material sprite,AirLight style)
        {
            int i=(int)style;
            if(sweepMaterials[i])return sweepMaterials[i];
            var material=Retain(new Material(sprite));
            material.name="Sly | Air cut "+style;
            int id=style==AirLight.Full?52:style==AirLight.Fore?49:53;
            material.mainTexture=cels[id].image.texture;
            material.color=Color.white;
            if(material.HasProperty("_RendererColor"))material.SetColor("_RendererColor",Color.white);
            if(material.HasProperty("_Flip"))material.SetVector("_Flip",new Vector4(1,1,1,1));
            return sweepMaterials[i]=material;
        }

        Texture2D TrailPage(Texture2D src,Color32[] pixels,string name)
        {
            var page=Retain(new Texture2D(src.width,src.height,TextureFormat.RGBA32,false));
            page.name=name;page.wrapMode=src.wrapMode;page.filterMode=src.filterMode;
            page.SetPixels32(pixels);page.Apply(false,true);
            return page;
        }
        Cel CacheTrail(Texture2D src,Color32[] pixels,int px,int py,string name)
        {
            int w=src.width,h=src.height;
            var page=TrailPage(src,pixels,name);
            return new Cel{image=Retain(Sprite.Create(page,new Rect(0,0,w,h),
                new Vector2(.5f,.5f),Pixels,0,SpriteMeshType.FullRect)),
                offset=new Vector3((w*.5f-px)/Pixels,(py-h*.5f)/Pixels,0)};
        }

        // Use adjacent rects of the same Godhome texture. The central rect
        // keeps the face, cloak and grip fixed. Only the outlying steel and
        // trail move with the charm. No pixel reads during combat.
        internal struct CutPiece
        {
            internal Cel cel;
            internal Vector2 join,stretch;
        }
        readonly CutPiece[][] verticalParts=new CutPiece[4][];
        internal CutPiece[] VerticalParts(int id)
        {
            // Protected left, right and top edges measured from the upper
            // left of the cropped originals. Open only the sides swept.
            int index,left,right,top,bottom;
            switch(id)
            {
                case 52:index=0;left=218;right=370;top=228;bottom=409;break;
                case 53:index=1;left=0;right=106;top=194;bottom=327;break;
                case 24:index=2;left=0;right=128;top=0;bottom=105;break;
                case 28:index=3;left=0;right=330;top=0;bottom=271;break;
                default:return null;
            }
            if(verticalParts[index]!=null)return verticalParts[index];
            var original=cels[id];
            var rect=original.image.rect;
            float w=rect.width,h=rect.height;
            if(right>w || bottom>h)return null;
            float ox=original.offset.x*Pixels-w*.5f,oy=original.offset.y*Pixels-h*.5f;
            var xs=new float[]{0,left,right,w};
            var ys=new float[]{0,h-bottom,h-top,h};
            int columns=1+(left>0?1:0)+(right<w?1:0);
            int rows=1+(bottom<h?1:0)+(top>0?1:0);
            var parts=new CutPiece[columns*rows];
            int next=1;
            for(int r=0;r<3;r++)
            for(int c=0;c<3;c++)
            {
                float width=xs[c+1]-xs[c],height=ys[r+1]-ys[r];
                if(width<=0 || height<=0)continue;
                var bounds=new Rect(rect.x+xs[c],rect.y+ys[r],width,height);
                var sprite=Retain(Sprite.Create(original.image.texture,bounds,new Vector2(.5f,.5f),
                    Pixels,0,SpriteMeshType.FullRect));
                var offset=new Vector3(ox+xs[c]+width*.5f,oy+ys[r]+height*.5f,0)/Pixels;
                // Pin the inside edge of each strip. Extend its far edge
                // about the original animation pivot, as the collider does.
                float x=c==0?ox+xs[1]:ox+xs[2],y=r==0?oy+ys[1]:oy+ys[2];
                float sx=c==1?0:Mathf.Abs(c==0?ox:ox+w)/width;
                float sy=r==1?0:Mathf.Abs(r==0?oy:oy+h)/height;
                parts[c==1 && r==1?0:next++]=new CutPiece{
                    cel=new Cel{image=sprite,offset=offset},
                    join=new Vector2(x,y)/Pixels,stretch=new Vector2(sx,sy)
                };
            }
            return verticalParts[index]=parts;
        }
    }

    internal sealed partial class SlyView
    {
        readonly SpriteRenderer[] verticalTrail=new SpriteRenderer[5];
        int verticalCount;

        void HideVerticalTrail()
        {
            while(verticalCount>0)verticalTrail[--verticalCount].enabled=false;
        }

        void AirRest(int id,Color tint,Renderer slash)
        {
            float x=0,dy=0;
            switch(id)
            {
                case 21:x=-14;dy=-9;break;
                case 26:x=-18;dy=-8;break;
                case 29:x=7;dy=1;break;
                case 151:case 157:case 154:x=-11;dy=5;break;
            }
            DrawNativeCut(id,1f,tint,slash,false,0,0,x/Library.Pixels,dy/Library.Pixels);
        }
        internal void AirReady(bool back,float held,Color tint)
        {
            int id=back?(held<.04f?29:26):(held<.033f?154:held<.068f?157:151);
            AirRest(id,tint,null);
        }
        internal void AirSwing(bool back,int step,float after,float reach,
            Color tint,Renderer slash,bool red)
        {
            if(after>=.078f)
            {
                AirRest(after<.127f?29:after<.184f?19:22,tint,slash);
                return;
            }
            if(after>=(back?Tuning.SecondC:Tuning.FirstB))
            {
                // Last recovery hold. Use an intact shoulder, grip and nail.
                // A longer swing ends higher or lower. Set a single angle
                // for the entire hold, then let the existing #29 take over.
                float extra=6f*Mathf.Clamp01((reach-1f)/.4f);
                float tilt=back?3f+extra:-20f-extra;
                DrawNativeCut(back?157:29,1f,tint,slash,false,0,tilt,
                    (back?-12f:-8f)/Library.Pixels,(back?5f:-8f)/Library.Pixels);
                return;
            }
            if(after<0f && step<0)
            {
                AirRest(back?21:151,tint,slash);
                return;
            }
            // Two contact drawings, each exposed for two KIS steps.
            // Keep step zero unlit and cut straight to steel on closure.
            bool live=after<0f && step>=1 && step<=4;
            bool finish=after>=0f || step>=3;
            float bend=finish?-Quarter:step==0?Quarter:0f;
            var frame=AirFrameAt(bend,back,reach,after>=0f);
            var style=finish?Library.AirLight.Full:
                back?Library.AirLight.Return:Library.AirLight.Fore;
            AirStrike(frame,style,back,reach,live,tint,slash,red);
        }

        struct AirFrame
        {
            internal Library.AirPose pose;
            internal Vector3 joint,bladeRoot;
            internal float angle,torso,scale;
        }

        const float GripAt=58f,Quarter=Mathf.PI*.5f;

        static Vector3 AirTipAt(float bend,bool back,float reach)
        {
            float span=LateralBlade.AirTip(reach)*Library.Pixels-GripAt;
            float depth=(back?1f:-1f)*LateralBlade.AirLightHeight(reach)*Library.Pixels;
            float x=GripAt+span*Mathf.Cos(bend),down=depth*Mathf.Sin(bend);
            return new Vector3(-x,-down,0)/Library.Pixels;
        }

        AirFrame AirFrameAt(float bend,bool back,float reach,bool release)
        {
            bool finish=bend<0f;
            var pose=release?(back?art.backRelease:art.foreRelease):
                art.airPoses[back?(finish?46:53):(finish?51:49)];
            const float recover=.22f;
            if(release)bend=-Quarter*(1f+recover);
            float wrist=release?52f:GripAt;
            float down=release?(back?-11f:11f):0f;
            var joint=new Vector3(-wrist,-down,0)/Library.Pixels;
            var tip=AirTipAt(bend,back,reach);
            if(release)
            {
                // First unlit drawing, before the whole carry sprite.
                tip.x=-(wrist+(wrist+273.5f)*Mathf.Cos(bend))/Library.Pixels;
                tip.y-=13.5f*recover/Library.Pixels;
            }
            float torso=(back?.065f:-.080f)+(back?1f:-1f)*Mathf.Sin(bend)*.24f;
            var mount=joint;
            float lap=back?2f:5f;
            if(release)
            {
                // The palm moves along the shoulder axis. Bury the end
                // of the shaft under it while the blade follows through.
                torso=back?-.44f:.44f;
                mount-=new Vector3(Mathf.Cos(torso),Mathf.Sin(torso),0)*((back?-6f:5f)/Library.Pixels);
                lap=back?7f:5f;
            }
            var delta=(mount-tip)*Library.Pixels;
            float axis=Mathf.Sqrt(Mathf.Max(1f,delta.sqrMagnitude-pose.rise*pose.rise));
            float angle=Mathf.Atan2(pose.rise,axis)+Mathf.Atan2(delta.y,delta.x);
            return new AirFrame{
                pose=pose,joint=joint,torso=torso*Mathf.Rad2Deg,
                angle=angle*Mathf.Rad2Deg,scale=(axis+lap)/pose.edge,
                bladeRoot=mount+new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*(lap/Library.Pixels)
            };
        }

        MeshRenderer airTrail;
        MeshFilter airContact;
        MaterialPropertyBlock airColor;
        int airStyle=-1;

        void PrepareAirTrail()
        {
            if(airTrail)return;
            var go=new GameObject("Sly | Nail path");
            go.transform.SetParent(holder.transform,false);
            go.transform.localPosition=new Vector3(-GripAt/Library.Pixels,y,0);
            go.layer=holder.layer;
            airContact=go.AddComponent<MeshFilter>();
            airColor=new MaterialPropertyBlock();
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.enabled=false;
            renderer.sortingLayerID=body.sortingLayerID;
            renderer.sortingOrder=-1;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            airTrail=renderer;
            airStyle=-1;
        }

        void TraceAirBlade(Library.AirLight style,bool back,float reach,Color tint)
        {
            PrepareAirTrail();
            if(airTrail.gameObject.layer!=holder.layer)airTrail.gameObject.layer=holder.layer;
            if((int)style!=airStyle)
            {
                var material=art.AirMaterial(body.sharedMaterial,style);
                airContact.sharedMesh=art.AirContact(style,material.mainTexture);
                airTrail.sharedMaterial=material;
                airStyle=(int)style;
            }
            float span=LateralBlade.AirTip(reach)-GripAt/Library.Pixels;
            float height=LateralBlade.AirLightHeight(reach);
            if(back && style==Library.AirLight.Full)height=-height;
            airTrail.transform.localScale=new Vector3(span,height,1);
            airColor.SetColor("_Color",tint);
            airTrail.SetPropertyBlock(airColor);
            airTrail.enabled=true;
        }

        void AirStrike(AirFrame frame,Library.AirLight style,bool back,float reach,bool active,
            Color tint,Renderer slash,bool red)
        {
            Cover(slash);
            source.forceRenderingOff=true;
            steel.enabled=light.enabled=flash.enabled=false;
            var pose=frame.pose;
            float sign=pose.mirror?-1f:1f;
            var joint=frame.joint;
            var blade=red?new Color(tint.r,tint.g*.37f,tint.b*.36f,tint.a):tint;
            PaintCel(body,pose.actor,sign,1,joint.x,y+joint.y,-.001f,tint,frame.torso);
            if(!body.enabled)return;
            if(active)TraceAirBlade(style,back,reach,blade);
            else PaintCel(steel,pose.blade,sign*frame.scale,1,frame.bladeRoot.x,y+frame.bladeRoot.y,0,blade,frame.angle);
        }

        internal void DrawVertical(int id,float reach,Color tint,Renderer slash,bool red,float underLight=0f)
            =>DrawNativeCut(id,reach,tint,slash,red,underLight,0f,0f,0f);

        void DrawNativeCut(int id,float reach,Color tint,Renderer slash,bool red,float underLight,
            float angle,float dx,float dy)
        {
            Cover(slash);
            source.forceRenderingOff=true;
            steel.enabled=light.enabled=flash.enabled=false;
            var parts=red || !Mathf.Approximately(reach,1f)?art.VerticalParts(id):null;
            var core=parts==null?art.cels[id]:parts[0].cel;
            PaintCel(body,core,1,1,dx,y+dy,-.001f,tint,angle);
            if(!body.enabled)return;
            var blade=red?new Color(tint.r,tint.g*.37f,tint.b*.36f,tint.a):tint;
            // Mirror only the sweep behind the upright jump attack.
            if(underLight>0f && art.underLight!=null)
            {
                var trail=blade;
                trail.a*=underLight;
                PaintCel(TrailLayer(-2),art.underLight,reach,-reach,0,y,-.001f,trail);
            }
            if(parts==null)return;
            var rotation=angle==0?Quaternion.identity:Quaternion.Euler(0,0,angle);
            for(int i=1;i<parts.Length;i++)
            {
                var piece=parts[i];
                var delta=piece.stretch*(reach-1f);
                var pin=rotation*new Vector3(-piece.join.x*delta.x,-piece.join.y*delta.y,0);
                PaintCel(TrailLayer(-1),piece.cel,1+delta.x,1+delta.y,dx+pin.x,
                    y+dy+pin.y,-.001f,blade,angle);
            }
        }

        SpriteRenderer TrailLayer(int order)
        {
            var sr=verticalTrail[verticalCount];
            if(!sr)sr=verticalTrail[verticalCount]=NewLayer("Sly vertical trail",order);
            verticalCount++;
            if(sr.sortingOrder!=order)sr.sortingOrder=order;
            if(sr.gameObject.layer!=holder.layer)sr.gameObject.layer=holder.layer;
            return sr;
        }
    }
}
