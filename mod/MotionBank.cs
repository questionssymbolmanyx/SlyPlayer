using System;
using System.IO;
using UnityEngine;

namespace GodhomeSage
{
    internal sealed partial class Library
    {
        internal sealed class Frame
        {
            public int body,steel,tool,ticks;
            public float hx,hy,angle;
        }
        internal sealed class Sequence
        {
            public float rate;
            public int loop;
            public Frame[] frames;
            public int[] timeline;
            public float Duration => timeline.Length/rate;
            public Frame At(float elapsed)
            {
                int n=Math.Max(0,(int)(elapsed*rate));
                if(n>=timeline.Length)
                    n=loop<0?timeline.Length-1:loop+(n-loop)%(timeline.Length-loop);
                return frames[timeline[n]];
            }
        }

        internal Cel[] ink;
        internal Sequence[] motions;
        internal void LoadMoves()
        {
            if(motions!=null)return;
            using(var r=new BinaryReader(typeof(Library).Assembly.GetManifestResourceStream("Sly.moves")))
            {
                if(r.ReadInt32()!=0x534D5632 || r.ReadInt32()!=(int)Pixels)throw new InvalidDataException("Ink version");
                var pages=new Texture2D[Count(r,32)];
                for(int n=0;n<pages.Length;n++)
                {
                    int w=Count(r,4096),h=Count(r,4096),bytes=Count(r,33554432);
                    var tex=pages[n]=Retain(new Texture2D(2,2,TextureFormat.RGBA32,false));
                    if(!ImageConversion.LoadImage(tex,r.ReadBytes(bytes),true) || tex.width!=w || tex.height!=h)
                        throw new InvalidDataException("Ink texture "+n);
                    tex.name="Sly_ink_"+n;
                    tex.wrapMode=TextureWrapMode.Clamp;
                    tex.filterMode=FilterMode.Bilinear;
                }
                var images=new Cel[Count(r,8192)];
                for(int n=0;n<images.Length;n++)
                {
                    var tex=pages[r.ReadInt32()];
                    int x=r.ReadInt32(),y=r.ReadInt32(),w=Count(r,4096),h=Count(r,4096);
                    int px=r.ReadInt32(),py=r.ReadInt32();
                    if(x<0 || y<0 || x+w>tex.width || y+h>tex.height)throw new InvalidDataException("Ink bounds "+n);
                    // The artist's origin is independent of the cropped texture's rectangle.
                    var bounds=new Rect(x,tex.height-y-h,w,h);
                    var img=Retain(Sprite.Create(tex,bounds,new Vector2(.5f,.5f),Pixels,0,SpriteMeshType.FullRect));
                    img.name="Sly_pose_"+n;
                    images[n]=new Cel{image=img,offset=new Vector3((w*.5f-px)/Pixels,(py-h*.5f)/Pixels,0)};
                }
                var sequences=ReadMotions(r,images.Length);
                ink=images;
                motions=sequences;
            }
        }
        static int Count(BinaryReader r,int max)
        {
            int n=r.ReadInt32();
            if(n<=0 || n>max)throw new InvalidDataException("Ink size "+n);
            return n;
        }
        internal static Sequence[] ReadMotions(BinaryReader r,int tileCount)
        {
            var seq=new Sequence[Count(r,512)];
            if(seq.Length!=Enum.GetNames(typeof(Motion)).Length-1)throw new InvalidDataException("Ink motion count");
            for(int n=0;n<seq.Length;n++)
            {
                string key=r.ReadString();
                if(key!=((Motion)n).ToString())throw new InvalidDataException("Ink ID "+key);
                var a=seq[n]=new Sequence{rate=r.ReadSingle(),loop=-1};
                int start=r.ReadInt32();
                a.frames=new Frame[Count(r,256)];
                if(!(a.rate>0 && a.rate<=240) || start < -1 || start>=a.frames.Length)
                    throw new InvalidDataException("Ink timing "+key);
                int ticks=0;
                for(int i=0;i<a.frames.Length;i++)
                {
                    if(i==start)a.loop=ticks;
                    var f=a.frames[i]=new Frame{body=r.ReadInt32(),steel=r.ReadInt32(),
                        tool=r.ReadInt32(),angle=r.ReadSingle(),hx=r.ReadSingle(),hy=r.ReadSingle(),ticks=Count(r,240)};
                    if(f.body<0 || f.body>=tileCount || f.steel < -1 || f.steel>=tileCount ||
                       f.tool < -1 || f.tool>=tileCount || (f.tool>=0 && f.steel>=0))
                        throw new InvalidDataException("Ink frame "+key);
                    ticks+=f.ticks;
                }
                a.timeline=new int[ticks];
                int t=0;
                for(int i=0;i<a.frames.Length;i++)
                    for(int k=0;k<a.frames[i].ticks;k++)a.timeline[t++]=i;
            }
            if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Ink length");
            return seq;
        }
    }
}
