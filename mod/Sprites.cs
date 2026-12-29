using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using U=UnityEngine.Object;

namespace GodhomeSage
{
    internal sealed partial class Library : IDisposable
    {
        internal const float Pixels = 64f;
        internal sealed class Cel
        {
            public Sprite image,white;
            public Vector3 offset;
        }
        internal sealed class Track
        {
            public float rate;
            public int loop;
            public int[] ids;
            public int Sample(float elapsed)
            {
                int n = Math.Max(0, (int)(elapsed * rate));
                if (n >= ids.Length)
                    n = loop < 0 ? ids.Length - 1 : loop + (n - loop) % (ids.Length - loop);
                return ids[n];
            }
        }
        internal readonly Cel[] cels = new Cel[200];
        internal readonly Track[] clips = new Track[57];
        internal AudioClip[] voices;
        private readonly List<U> keep = new List<U>();
        T Retain<T>(T asset) where T : U
        {
            if (!asset) throw new InvalidDataException("Invalid Unity resource");
            asset.hideFlags = HideFlags.HideAndDontSave;
            keep.Add(asset);
            return asset;
        }
        public void Load()
        {
            using(var r = new BinaryReader(typeof(Library).Assembly.GetManifestResourceStream("Sly.pack")))
            {
                if (r.ReadInt32() != 0x534C5931) throw new InvalidDataException("Invalid Sly resources");
                int count = r.ReadInt32();
                for (int n=0;n<count;n++)
                {
                    int id=r.ReadInt32(), px=r.ReadInt32(), py=r.ReadInt32();
                    var tex = Retain(new Texture2D(2, 2, TextureFormat.RGBA32, false));
                    bool stance=id==64 || id==62 || id==43 || id==36 || id==37 || id==52 || id==53;
                    if (!ImageConversion.LoadImage(tex,r.ReadBytes(r.ReadInt32()),!stance))
                        throw new InvalidDataException("PNG " + id);
                    tex.name="GG_Sly_"+id;
                    tex.wrapMode=TextureWrapMode.Clamp;
                    tex.filterMode=FilterMode.Bilinear;
                    var img=Retain(Sprite.Create(tex,new Rect(0,0,tex.width,tex.height),
                        new Vector2(.5f,.5f),Pixels,0,SpriteMeshType.FullRect));
                    img.name=tex.name;
                    if(id==52)CacheUnderLight(tex,px,py);
                    cels[id]=new Cel {image=img,white=stance?WhiteCel(WhitePage(tex),img.rect):null,offset=new Vector3((tex.width*.5f-px)/Pixels,(py-tex.height*.5f)/Pixels,0)};
                }
                CacheAirPoses();
                int tracks=r.ReadInt32();
                for (int n=0;n<tracks;n++)
                {
                    int i=r.ReadInt32();
                    var clip=clips[i]=new Track {rate=r.ReadSingle(),loop=r.ReadInt32(),ids=new int[r.ReadInt32()]};
                    for(int j=0;j<clip.ids.Length;j++)
                    {
                        int f=clip.ids[j]=r.ReadInt32();
                        if (f>=0 && cels[f]==null) throw new InvalidDataException("Missing frame " + f);
                    }
                }
                voices=new AudioClip[r.ReadInt32()];
                for (int n=0;n<voices.Length;n++)
                {
                    int channels=r.ReadInt32(), hz=r.ReadInt32();
                    byte[] bytes=r.ReadBytes(r.ReadInt32());
                    try
                    {
                        if (AudioSettings.outputSampleRate <= 0) continue;
                        float[] pcm=new float[bytes.Length/2];
                        for(int i=0;i<pcm.Length;i++)
                            pcm[i]=(short)(bytes[2*i]|(bytes[2*i+1]<<8))*(1f/32768f);
                        var clip=AudioClip.Create("Sly_Voice_"+n,pcm.Length/channels,channels,hz,false);
                        if(clip && Retain(clip).SetData(pcm,0)) voices[n]=clip;
                    }
                    catch(Exception ex){Debug.LogWarning("[Sly Player] Voice "+n+" unavailable: "+ex.Message);}
                }
                if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Unexpected resource length");
            }
        }
        public void Dispose()
        {
            for(int i=keep.Count-1;i>=0;i--) if(keep[i])U.Destroy(keep[i]);
            keep.Clear();
        }
    }

    internal sealed partial class SlyView : IDisposable
    {
        readonly MeshRenderer source;
        readonly SpriteRenderer body, steel, light, flash;
        readonly Library art;
        readonly GameObject holder;
        readonly UnityEngine.Rendering.SortingGroup group;
        readonly AudioSource voice;
        readonly AudioSource[] sounds=new AudioSource[6];
        int cursor;
        readonly float y;
        internal float PivotY=>y;
        float flashTime=-10f;
        int flashClip;
        readonly bool wasOff;
        readonly Renderer great, thrust, cyclone;
        Renderer hidden;
        bool restore;
        float voiceTime=-10f;
        public SlyView(Knight.HeroController hero, Library lib)
        {
            source=hero.GetComponent<MeshRenderer>();
            if(!source)throw new InvalidOperationException("Missing Knight body renderer");
            wasOff=source.forceRenderingOff;
            var box=hero.GetComponent<BoxCollider2D>();
            y=(box?box.offset.y-box.size.y*.5f:-1.390625f)+62f/Library.Pixels;
            art=lib;
            holder=new GameObject("Sly | Godhome");
            try
            {
                holder.transform.SetParent(hero.transform,false);
                holder.layer=hero.gameObject.layer;
                // Keep the rear layer inside the player's sorting group. A negative
                // order on its own can otherwise put the blade behind the room.
                group=holder.AddComponent<UnityEngine.Rendering.SortingGroup>();
                group.sortingLayerID=source.sortingLayerID;
                group.sortingOrder=source.sortingOrder;
                steel=NewLayer("Sly Nail",-1);
                body=NewLayer("Sly",0);
                light=NewLayer("Blade",1);
                flash=NewLayer("Flash",2);
                InitDust(hero);
                voice=holder.AddComponent<AudioSource>();
                voice.playOnAwake=false;
                voice.spatialBlend=0;
                var src=hero.GetComponent<AudioSource>();
                if(src)voice.outputAudioMixerGroup=src.outputAudioMixerGroup;
                for(int i=0;i<sounds.Length;i++)
                {
                    var ch=sounds[i]=holder.AddComponent<AudioSource>();
                    ch.playOnAwake=false;ch.spatialBlend=0;
                    if(src)ch.outputAudioMixerGroup=src.outputAudioMixerGroup;
                }
                great=Find(hero,"Great Slash");
                thrust=Find(hero,"Dash Slash");
                cyclone=Find(hero,"Cyclone Slash");
                cycloneLeft=hero.transform.Find("Attacks/Cyclone Slash/Hits/Hit L");
                cycloneRight=hero.transform.Find("Attacks/Cyclone Slash/Hits/Hit R");
                bigBox=great?great.GetComponent<PolygonCollider2D>():null;
                dashBox=thrust?thrust.GetComponent<PolygonCollider2D>():null;
                Draw(7,1f,-1,0,Color.white);
            }
            catch { Dispose(); throw; }
        }
        static Renderer Find(Knight.HeroController h,string name)
        {
            var t=h.transform.Find("Attacks/"+name);
            return t?t.GetComponent<MeshRenderer>():null;
        }
        SpriteRenderer NewLayer(string name,int order)
        {
            var go=new GameObject(name);
            go.layer=holder.layer;
            go.transform.SetParent(holder.transform,false);
            var layer=go.AddComponent<SpriteRenderer>();
            layer.sortingLayerID=source.sortingLayerID;
            layer.sortingOrder=order;
            layer.enabled=false;
            return layer;
        }
        public void Say(int id,float volume,bool force=false,float pitch=1f)
        {
            if(!voice || !voice.isActiveAndEnabled || volume<=0 || id<0 || !art.voices[id] || (!force && Time.time-voiceTime<.22f))return;
            voiceTime=Time.time;
            voice.Stop();
            voice.clip=art.voices[id];
            voice.volume=volume;voice.pitch=pitch;
            voice.Play();
        }
        public void Sound(int id,float volume,float pitch=1f)
        {
            if(id<0 || volume<=0 || !art.voices[22+id])return;
            var src=sounds[cursor];cursor=(cursor+1)%sounds.Length;
            if(!src || !src.isActiveAndEnabled)return;
            src.clip=art.voices[22+id];src.volume=volume;src.pitch=pitch;src.Play();
        }
        internal void StopEffects()
        {
            foreach(var src in sounds)if(src)src.Stop();
            if(voice)voice.Stop();
            flashTime=-10f;ClearArt();ClearDust();
        }
        internal void Flash(int clip)
        {
            flashClip=clip;flashTime=Time.time;
        }
        void Cover(Renderer next)
        {
            if(verticalCount!=0)HideVerticalTrail();
            if(airTrail && airTrail.enabled)airTrail.enabled=false;
            if(group && source)
            {
                if(group.sortingLayerID!=source.sortingLayerID)group.sortingLayerID=source.sortingLayerID;
                if(group.sortingOrder!=source.sortingOrder)group.sortingOrder=source.sortingOrder;
            }
            if(!next && hidden && (hidden==great || hidden==thrust) && hidden.gameObject.activeInHierarchy)return;
            if(next==hidden)return;
            if(hidden)hidden.forceRenderingOff=restore;
            hidden=next;
            if(hidden){restore=hidden.forceRenderingOff;hidden.forceRenderingOff=true;}
        }
        void Paint(SpriteRenderer sr,int id,float sx,float sy,float dx,float dy,float z,Color color,float angle=0)
        {
            if(id<0 || !source.enabled || (wasOff && !allowMasked)){sr.enabled=false;return;}
            PaintCel(sr,art.cels[id],sx,sy,dx,dy,z,color,angle);
        }
        void PaintCel(SpriteRenderer sr,Library.Cel c,float sx,float sy,float dx,float dy,float z,Color color,float angle=0)
        {
            if(!source.enabled || (wasOff && !allowMasked)){sr.enabled=false;return;}
            if(sr==body)lastBodyCel=c;
            sr.sprite=c.image;
            var rot=angle==0f?Quaternion.identity:Quaternion.Euler(0,0,angle);
            sr.transform.localRotation=rot;
            sr.transform.localPosition=new Vector3(dx,dy,z)+rot*new Vector3(c.offset.x*sx,c.offset.y*sy,0);
            sr.transform.localScale=new Vector3(sx,sy,1f);
            sr.color=color;
            sr.enabled=true;
        }
        internal void Uncover(Renderer r)
        {
            if(r && hidden==r)Cover(null);
        }
        internal void DrawMotion(Motion motion,float elapsed,Color tint,float reach,Renderer slash,bool redTrail=false)
        {
            var frame=art.motions[(int)motion].At(elapsed);
            PaintCel(body,art.ink[frame.body],1,1,0,y,-.001f,tint);
            if(frame.steel>=0)
            {
                // Scale around the hand. The body, its pivot and the actual KIS colliders never move.
                float k=(1f-reach)/Library.Pixels;
                var bladeTint=redTrail?new Color(tint.r,tint.g*.37f,tint.b*.36f,tint.a):tint;
                PaintCel(steel,art.ink[frame.steel],reach,reach,k*frame.hx,y-k*frame.hy,0,bladeTint);
            }
            else if(frame.tool>=0)
            {
                // Carry poses use the same full-resolution nail at different angles.
                PaintCel(steel,art.ink[frame.tool],1,1,frame.hx/Library.Pixels,y-frame.hy/Library.Pixels,0,tint,-frame.angle);
            }
            else steel.enabled=false;
            light.enabled=flash.enabled=false;
            Cover(slash);
            source.forceRenderingOff=true;
        }
        // The original Stun Air, Docile, Rest and Wake cels contain no
        // weapon. Never paint a second blade over an existing attack smear.
        internal static bool MissingNail(int style,int id,out float x,out float down,out float angle)
        {
            x=10;down=21;angle=23;
            if(style==8)
            {
                switch(id)
                {
                    case 70:x=1;down=12;angle=19;return true;
                    case 75:x=7;down=9;angle=25;return true;
                    case 76:x=12;down=6;angle=30;return true;
                }
            }
            return (style==10 && id>=79 && id<=84) || (style==45 && id==149) ||
                   (style==46 && (id==146 || id==147 || id==148 || id==150));
        }
        internal void CompletePose(int style,int id,bool seated,Color tint)
        {
            if(!MissingNail(style,id,out float x,out float down,out float angle))return;
            // #149 ends two pixels below the nominal 62-pixel floor.
            float lift=seated && id==149?18f/Library.Pixels:0f;
            if(lift!=0)body.transform.localPosition+=new Vector3(0,lift,0);
            float dx=x/Library.Pixels,dy=y+lift-down/Library.Pixels;
            if(art.motions!=null)
            {
                int index=art.motions[(int)Motion.Sit].frames[0].tool;
                if(index>=0){PaintCel(steel,art.ink[index],1,1,dx,dy,0,tint,angle);return;}
            }
            // With extra artwork off, use the standalone Godhome #122
            // around its (47,47) grip rather than loading the ink sheets.
            const float size=.95f;
            float tilt=angle+96;
            var grip=Quaternion.Euler(0,0,tilt)*new Vector3(33,206,0)*(size/Library.Pixels);
            Paint(steel,122,size,size,dx-grip.x,dy-grip.y,0,tint,tilt);
        }
        internal void SurfacePose(int id,int normal,float plane,Color tint)
        {
            // Bounce U and D use Land into Jump Antic. Invert
            // vertically on the roof, keeping each foot pivot on the plane.
            float edge=LandEdge(id);
            DrawBody(id,1f,-1,0,tint,0,normal>0?-1f:1f);
            body.transform.localPosition+=new Vector3(0,plane-normal*edge/Library.Pixels-y,0);
        }
        // Contact edges for Wall Land and Wall Charge in atlas pixels.
        static float WallEdge(int id)=>(id==132?39f:id==134 || id==135?37f:36f)/Library.Pixels;
        internal void WallPose(int id,float gap,Color tint)
        {
            Draw(id,1f,-1,0,tint);
            float shift=Mathf.Clamp(gap-WallEdge(id),-.45f,0f);
            body.transform.localPosition+=new Vector3(shift,0,0);
        }
        // S+I: turn through two Stomp Antic cels, then hold Godhome's Stomp.
        // Invert #24 about its original pivot so the nail stays on the same side.
        internal static int PlungeFrame(float elapsed,out float angle)
        {
            angle=0f;
            // Unity's 20 ms step is a few nanoseconds short on this build.
            elapsed+=.00001f;
            if(elapsed<.04f)return 16;
            if(elapsed<.08f){angle=180f;return 24;}
            return 23;
        }
        internal void PlungePose(float elapsed,Color tint)
        {
            int id=PlungeFrame(elapsed,out float angle);
            Draw(id,1f,-1,0,tint,angle);
        }
        static float LandEdge(int id)=>id==2?64:id==0 || id==4?63:62;
        public void Draw(int id,float mirror,int effect,int style,Color color,float angle=0)
            =>DrawBody(id,mirror,effect,style,color,angle,1f);
        // Sharp Flash was authored for a luminous material. Suppress the
        // dark tail on Sprites/Default without muting the first two cels.
        float SharpAlpha(float age)
        {
            int n=(int)(age*art.clips[55].rate);
            return n<2?.8f:n==2?.20f:.04f;
        }
        void DrawBody(int id,float mirror,int effect,int style,Color color,float angle,float sy)
        {
            steel.enabled=false;
            Paint(body,id,mirror,sy,0,y,-.001f,color,angle);
            if(style==30 || style==36)
                PaintEdge(effect,style==36);
            else if(style==53)
                Paint(light,effect,2.58748f,2.58748f,0,y+1.68f,-.002f,Color.white);
            else if(style==54)
                Paint(light,effect,1.5f,1.5f,0,y,-.002f,Color.white);
            else light.enabled=false;
            float t=Time.time-flashTime;
            if(flashClip>0 && t>=0 && t<art.clips[flashClip].ids.Length/art.clips[flashClip].rate)
            {
                int f=art.clips[flashClip].Sample(t);
                // The root of the opening Slam cel is at +86px down, the
                // standing baseline is +62px. Keep the native art intact.
                if(flashClip==56)Paint(flash,f,1,1,0,y+24f/Library.Pixels,-.003f,Color.white);
                else
                {
                    float alpha=SharpAlpha(t);
                    Paint(flash,f,1.9f,1.9f,0,y+.212f,-.003f,new Color(1f,1f,1f,alpha));
                }
            }
            else flash.enabled=false;
            Cover(style==30?great:style==36?thrust:style==2?cyclone:null);
            source.forceRenderingOff=true;
        }
        public void Dispose()
        {
            ClearArt();
            if(hidden)hidden.forceRenderingOff=restore;hidden=null;
            if(source)source.forceRenderingOff=wasOff;
            if(holder){holder.SetActive(false);U.Destroy(holder);}
        }
    }
}
