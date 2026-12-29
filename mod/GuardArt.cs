using System;
using System.IO;
using GlobalSettings;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace GodhomeSage
{
    internal sealed partial class Library
    {
        internal Cel[] guardCels;
        // Sprites/Default has no _FlashAmount. Cache an exact silhouette from
        // the current atlas at load time, never read pixels during a parry.
        Texture2D WhitePage(Texture2D source)
        {
            var pixels=source.GetPixels32();
            source.Apply(false,true);
            for(int i=0;i<pixels.Length;i++)pixels[i]=new Color32(255,255,255,pixels[i].a);
            var mask=Retain(new Texture2D(source.width,source.height,TextureFormat.RGBA32,false));
            mask.name=source.name+" armoured";mask.wrapMode=source.wrapMode;mask.filterMode=source.filterMode;
            mask.SetPixels32(pixels);mask.Apply(false,true);
            return mask;
        }
        Sprite WhiteCel(Texture2D texture,Rect rect)
            =>Retain(Sprite.Create(texture,rect,new Vector2(.5f,.5f),Pixels,0,SpriteMeshType.FullRect));

        // Only the two shoulder frames need extra atlas room on the right.
        // Their in-game origin still matches Godhome's frame 43 exactly.
        internal static int GuardPivotX(int frame)=>frame==7 || frame==17?174:222;
        internal void LoadGuard()
        {
            if(guardCels!=null)return;
            using(var stream=typeof(Library).Assembly.GetManifestResourceStream("Sly.guard"))
            using(var file=new BinaryReader(stream))
            {
                const int w=400,h=368,py=284;
                var page=Retain(new Texture2D(2,2,TextureFormat.RGBA32,false));
                if(!ImageConversion.LoadImage(page,file.ReadBytes((int)stream.Length),false) ||
                    page.width!=w*5 || page.height!=h*4)throw new InvalidDataException("Guard poses");
                page.name="Sly Guard";page.wrapMode=TextureWrapMode.Clamp;page.filterMode=FilterMode.Bilinear;
                var white=WhitePage(page);
                var frames=new Cel[20];
                for(int i=0;i<frames.Length;i++)
                {
                    var rect=new Rect((i%5)*w,(3-i/5)*h,w,h);
                    var sprite=Retain(Sprite.Create(page,rect,new Vector2(.5f,.5f),Pixels,0,SpriteMeshType.FullRect));
                    frames[i]=new Cel{image=sprite,white=WhiteCel(white,rect),offset=new Vector3((w*.5f-GuardPivotX(i))/Pixels,(py-h*.5f)/Pixels,0)};
                }
                guardCels=frames;
            }
        }
    }

    internal sealed partial class SlyView
    {
        internal bool HasGreat=>bigBox;
        internal bool OwnGreat(GameObject hit)=>hit && bigBox && hit==bigBox.gameObject;

        // Sample just the native drawing, never the Hornet object, FSM,
        // hitbox or animation events. These layers belong to the Sly view.
        sealed class Spark
        {
            readonly tk2dSpriteAnimationClip clip;
            readonly tk2dSprite ink;
            readonly Vector3 scale,offset;
            readonly float rate;
            internal bool Available=>ink && clip!=null;
            readonly bool worldLock;
            int frame=-1;
            Vector3 origin;
            float sign;
            internal Spark(Transform original,tk2dSpriteAnimator bank,string name,Transform parent,Renderer body,bool clash,int order)
            {
                var animator=original?original.GetComponent<tk2dSpriteAnimator>():null;
                clip=animator?animator.DefaultClip:null;
                if((clip?.frames==null || clip.frames.Length==0) && bank)clip=bank.GetClipByName(name);
                if(clip?.frames==null || clip.frames.Length==0)return;
                worldLock=clash;
                rate=clip.fps>0?clip.fps:(clash?40:30);
                // Use one transform for all three effects so the thread
                // crosses the stance flash at the original angle.
                const float fit=.82f;
                bool thread=name=="Parry Thread";
                var local=original?original.localPosition:clash?new Vector3(-.84f,.90f,0):
                    thread?new Vector3(-.26f,.29f,0):new Vector3(-.18f,-.40f,0);
                offset=new Vector3(local.x*fit,local.y*fit,clash?-.004f:-.003f);
                var obj=new GameObject("Sly | "+name){layer=parent.gameObject.layer};
                obj.transform.SetParent(parent,false);
                obj.transform.localRotation=original?original.localRotation:clash?Quaternion.identity:Quaternion.Euler(0,0,41.871f);
                scale=(original?original.localScale:Vector3.one*(clash?1.9f:thread?1.4f:1.68268f))*fit;
                ink=obj.AddComponent<tk2dSprite>();
                var f=clip.frames[0];ink.SetSprite(f.spriteCollection,f.spriteId);
                var r=obj.GetComponent<MeshRenderer>();
                r.sortingLayerID=body.sortingLayerID;r.sortingOrder=order;
                obj.SetActive(false);
            }
            internal void Hide()
            {
                if(ink && ink.gameObject.activeSelf)ink.gameObject.SetActive(false);
                frame=-1;
            }
            internal bool Show(float time,Vector3 local)
            {
                if(!ink || clip==null)return false;
                int n=(int)(Mathf.Max(0,time)*rate);
                local+=offset;
                if(n>=clip.frames.Length){Hide();return true;}
                var t=ink.transform;
                if(frame<0)
                {
                    origin=t.parent.TransformPoint(local);
                    sign=Mathf.Sign(t.parent.lossyScale.x);
                    t.gameObject.layer=t.parent.gameObject.layer;
                    t.gameObject.SetActive(true);
                }
                if(worldLock)
                {
                    t.position=origin;
                    t.localScale=new Vector3(scale.x*sign*Mathf.Sign(t.parent.lossyScale.x),scale.y,scale.z);
                }
                else {t.localPosition=local;t.localScale=scale;}
                if(n!=frame)
                {
                    var f=clip.frames[n];ink.SetSprite(f.spriteCollection,f.spriteId);frame=n;
                }
                return true;
            }
        }

        Spark readySpark,threadSpark,contactSpark;
        AudioClip readyChime,contactChime;
        AudioSource readyPlayer,contactPlayer;
        SpriteRenderer white;
        Library.Cel lastBodyCel;
        double sparkAt=-1,clashAt=-1;
        float rebindAt;
        bool air;
        float guardAxis=-.90f;
        internal bool GreatEdgeVisible=>Live(bigBox);
        static AudioClip Chime(global::HeroController hero,string state,string name,out AudioSource player)
        {
            player=null;
            var actions=hero.silkSpecialFSM?.Fsm?.GetState(state)?.Actions;
            if(actions!=null)foreach(var a in actions)
                if(a is AudioPlayerOneShotSingle play && play.audioClip?.Value is AudioClip sound && sound.name==name)
                {
                    var prefab=play.audioPlayer?.Value;
                    if(prefab)player=prefab.GetComponent<AudioSource>();
                    return sound;
                }
            return null;
        }
        internal string GuardLayers=>"flash="+(readySpark?.Available==true?1:0)+
            "|thread="+(threadSpark?.Available==true?1:0)+"|clash="+(contactSpark?.Available==true?1:0)+
            "|armoured="+(white?1:0);
        internal void PrepareGuard(bool extra)
        {
            if(extra)art.LoadGuard();
            if(!white)white=NewLayer("Sly Armoured",1);
            var hornet=global::HeroController.UnsafeInstance;
            if(!hornet)return;
            tk2dSpriteAnimator[] animators=null;
            var bank=hornet.GetComponent<tk2dSpriteAnimator>();
            Spark Read(string name,bool contact,int order)
            {
                try{return ReadLayer(name,contact,order);}
                catch(Exception ex){Debug.LogWarning("[Sly] "+name+" "+ex.Message);return null;}
            }
            Spark ReadLayer(string name,bool contact,int order)
            {
                var t=hornet.transform.Find("Special Attacks/"+name);
                if(!t)
                {
                    if(animators==null)animators=hornet.GetComponentsInChildren<tk2dSpriteAnimator>(true);
                    foreach(var a in animators)if(a.name==name){t=a.transform;break;}
                }
                return new Spark(t,bank,name,holder.transform,body,contact,order);
            }
            if(readySpark?.Available!=true)readySpark=Read("Parry Stance Flash",false,4);
            if(threadSpark?.Available!=true)threadSpark=Read("Parry Thread",false,3);
            if(contactSpark?.Available!=true)contactSpark=Read("Parry Clash Effect",true,5);
            try{if(!readyChime)readyChime=Chime(hornet,"Parry Start","hornet_parry_prepare",out readyPlayer);}
            catch(Exception ex){Debug.LogWarning("[Sly] parry start sound "+ex.Message);}
            try{if(!contactChime)contactChime=Chime(hornet,"Parry Clash","hero_parry",out contactPlayer);}
            catch(Exception ex){Debug.LogWarning("[Sly] parry clash sound "+ex.Message);}
        }
        internal string GuardCue(float volume,bool clash)
        {
            if(!clash)
            {
                HideGuard();
                sparkAt=Time.timeAsDouble;
                if(Time.unscaledTime>=rebindAt && (!readyChime || !contactChime || readySpark?.Available!=true ||
                    threadSpark?.Available!=true || contactSpark?.Available!=true))
                {
                    rebindAt=Time.unscaledTime+3f;
                    PrepareGuard(false);
                }
            }
            else clashAt=Time.timeAsDouble;
            if(volume<=0)return "muted";
            var clip=clash?contactChime:readyChime;
            var player=clash?contactPlayer:readyPlayer;
            var point=source.transform.position;
            if(clip)
            {
                try
                {
                    var cue=AudioEvent.Default;
                    cue.Clip=clip;cue.Volume=volume;
                    if(cue.SpawnAndPlayOneShot(player?player:null,point,vibrate:false))return clip.name;
                }
                catch(Exception ex){Debug.LogWarning("[Sly] parry audio "+ex.Message);}
                var channel=sounds[cursor];cursor=(cursor+1)%sounds.Length;
                if(channel && channel.isActiveAndEnabled)
                {
                    channel.pitch=1;channel.volume=volume;channel.clip=clip;channel.Play();
                    return clip.name;
                }
            }
            if(clash)Effects.NailClashParrySound.SpawnAndPlayOneShot(point);
            else Sound(10,volume);
            return "fallback";
        }
        internal void EndGuardPose(){if(white)white.enabled=false;}
        internal void HideGuard()
        {
            EndGuardPose();sparkAt=clashAt=-1;
            readySpark?.Hide();threadSpark?.Hide();contactSpark?.Hide();
        }
        internal void TickGuardEffects()
        {
            if(sparkAt<0 && clashAt<0)return;
            if(!body.enabled || !holder.activeInHierarchy){HideGuard();return;}
            double now=Time.timeAsDouble;
            var grip=new Vector3(guardAxis,y+(air?.70f:.54f),0);
            var contact=new Vector3(-.90f,grip.y,0);
            // Early hits do not rewind or cut off the start effects.
            if(sparkAt>=0)
            {
                float t=(float)Math.Max(0,now-sparkAt);
                FlashGuard(lastBodyCel,t);
                threadSpark?.Show(t,grip);
                if(readySpark?.Show(t,grip)!=true && t<.13f && clashAt<0)
                    Paint(flash,art.clips[55].Sample(t),.92f,.92f,grip.x,grip.y,-.004f,new Color(1f,1f,1f,SharpAlpha(t)),42);
                if(t>=.27f){EndGuardPose();readySpark?.Hide();threadSpark?.Hide();sparkAt=-1;}
            }
            if(clashAt>=0)
            {
                float t=(float)Math.Max(0,now-clashAt);
                if(contactSpark?.Show(t,contact)!=true && t<.13f)
                    Paint(flash,art.clips[55].Sample(t),.92f,.92f,contact.x,contact.y,-.004f,new Color(1f,1f,1f,SharpAlpha(t)));
                if(t>=.15f){contactSpark?.Hide();clashAt=-1;}
            }
        }
        void FlashGuard(Library.Cel cel,float elapsed)
        {
            if(!white)return;
            // SpriteFlash.flashArmoured: rise 10 ms, hold 10 ms, fade 250 ms.
            float mix=.9f*Mathf.Clamp01(Mathf.Min(elapsed/.01f,(.27f-elapsed)/.25f));
            if(mix<=0 || cel==null || !cel.white){white.enabled=false;return;}
            white.sprite=cel.white;
            white.transform.localPosition=body.transform.localPosition+new Vector3(0,0,-.0001f);
            white.transform.localRotation=body.transform.localRotation;
            white.transform.localScale=body.transform.localScale;
            white.color=new Color(1f,1f,1f,body.color.a*mix);white.enabled=true;
        }
        // Pose age is in drawing time (the recovery is retimed to 210 ms).
        // Five anticipation drawings, three on contact, two on release.
        internal static int GuardIndex(GuardPose stage,float age,bool ground)
        {
            int row=ground?0:10;
            if(stage==GuardPose.Ready)return row+Math.Min(4,(int)(age*15));
            if(stage==GuardPose.Contact)return row+5+Math.Min(2,(int)(age*20));
            if(age<.055f)return row+3;
            if(age<.100f)return row+8;
            if(age<.160f || !ground)return row+9;
            return -1;
        }
        internal void GuardDraw(GuardPose stage,float age,bool ground,Color tint)
        {
            int index=GuardIndex(stage,age,ground);
            int original=stage==GuardPose.Recover && age>=.217f && ground?1:
                stage==GuardPose.Recover && age>=.100f || stage==GuardPose.Contact && age>=.100f?62:64;
            Draw(original,1,-1,0,tint);
            if(index>=0 && art.guardCels!=null)PaintCel(body,art.guardCels[index],1,1,0,y,-.001f,tint);
            if(stage==GuardPose.Recover || !body.enabled){HideGuard();return;}
            air=!ground;
            // Follow the lifted blade, never the post-impact coat recoil.
            int n=index%10;
            guardAxis=art.guardCels==null?-.90f:
                n==0?-.24f:n==1?-.72f:n<=4?(ground?-1.34f:-.96f):
                n==5?(ground?-1f:-.83f):n==6?.27f:1.04f;
        }
    }
    internal sealed partial class Player
    {
        double returnDrawAt;
        bool returnEdgeSeen;
        bool DrawCounterAntic(Color tint)
        {
            if(returnEdgeSeen || (riposte!=GreatReturn.Requested && riposte!=GreatReturn.Swing))return false;
            if(view.GreatEdgeVisible){returnEdgeSeen=true;return false;}
            // Cover only the gap between the guard and the first native cel.
            var age=Time.timeAsDouble-returnDrawAt;
            view.Draw(age<.036?43:age<.072?36:37,1f,-1,0,tint);
            current=-1;
            return true;
        }
    }
}
