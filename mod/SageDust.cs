using System;
using UnityEngine;
using PS=UnityEngine.ParticleSystem;
using H=Knight.HeroController;

namespace GodhomeSage
{

    internal sealed partial class Library
    {
        Material smoke;
        internal Material SmokeFallback(Material sprite)
        {
            if(smoke)return smoke;
            // The KIS bundle can expose Hidden/InternalErrorShader during scene
            // loading. Use the GG_Sly PNG and original tint on a private material.
            using(var stream=typeof(Library).Assembly.GetManifestResourceStream("Sly.smoke"))
            using(var reader=new System.IO.BinaryReader(stream))
            {
                var tex=Retain(new Texture2D(2,2,TextureFormat.RGBA32,false));
                if(!ImageConversion.LoadImage(tex,reader.ReadBytes((int)stream.Length),true))
                    throw new System.IO.InvalidDataException("Invalid GG_Sly smoke");
                tex.name="hot_spring_smoke";
                tex.wrapMode=TextureWrapMode.Clamp;
                tex.filterMode=FilterMode.Bilinear;
                var material=Retain(new Material(sprite));
                material.name="Sly Particle_Lift_Dust";
                material.mainTexture=tex;
                material.color=new Color(.6842561f,.7277383f,.8308824f,1);
                smoke=material;
                return smoke;
            }
        }
    }

    // GG_Sly / Control. Each state owns at most one continuous emitter.
    // Bursts run to completion independently of that state.
    internal enum SageFx { None, Run, Dash, Jump, Land, Spinslash, Cyclone, Rage }

    internal sealed partial class SlyView
    {
        readonly PS[] dust=new PS[8];
        SageFx emitting;
        float takeoffY;
        bool hasDust,dirtyDust;

        static Material Smoke(ParticleSystemRenderer r)
        {
            var m=r?r.sharedMaterial:null;
            if(!m || m.name!="Particle_Lift_Dust" || !m.shader || !m.shader.isSupported ||
                m.shader.name=="Hidden/InternalErrorShader" || !m.HasProperty("_MainTex"))return null;
            var tex=m.mainTexture;
            return tex && tex.name=="hot_spring_smoke"?m:null;
        }

        void InitDust(H hero)
        {
            try
            {
                // Borrow only the identical smoke material. No live KIS objects
                // or particle modules are modified, disabled or reparented.
                var wall=hero.wallslideDustPrefab;
                var dash=hero.dashParticlesPrefab;
                var m=wall?Smoke(wall.GetComponent<ParticleSystemRenderer>()):null;
                if(!m && dash)m=Smoke(dash.GetComponent<ParticleSystemRenderer>());
                if(!m)m=art.SmokeFallback(body.sharedMaterial);

                // Origin, rate, lifetime range, speed, size, radius, drift and damping.
                MakeDust(m,SageFx.Run,       .04f,-.77f,180,.60f,.75f, 5,.75f,1f,   .4127426f,0,.10f);
                MakeDust(m,SageFx.Dash,      .04f,-.77f,280,.75f,1f,  15,.75f,2f,  1.3300476f,0,.10f);
                MakeDust(m,SageFx.Jump,      .14f,-.19f,500,.40f,.40f, 0,.75f,.85f, .4203682f,1,.08f);
                MakeDust(m,SageFx.Land,        0f,-.79f,200,.60f,.70f, 4,.75f,1.25f,.9973221f,0,.08f);
                MakeDust(m,SageFx.Spinslash, .22f,-.82f,350,.60f,.75f,12,  1f,1.5f,3.6312561f,6,.15f);
                MakeDust(m,SageFx.Cyclone,   .22f,-2.91f,300,.60f,.75f,12, 1f,1.5f,4.3394737f,8,.10f);
                MakeDust(m,SageFx.Rage,      .25f,-.21f,500,.40f,.40f, 0,.75f,.85f, .4203682f,1,.08f);
                hasDust=true;
            }
            catch(Exception e){Debug.LogWarning("[SlyPlayer] Combat dust disabled. "+e);}
        }

        void MakeDust(Material mat,SageFx fx,float x,float offset,float rate,float lifeMin,float lifeMax,
                      float speed,float small,float big,float radius,float drift,float dampen)
        {
            bool circle=fx==SageFx.Jump || fx==SageFx.Rage;
            bool wide=fx==SageFx.Spinslash || fx==SageFx.Cyclone;
            bool dense=circle || fx==SageFx.Land;
            var obj=new GameObject("Pt "+fx);
            obj.SetActive(false);
            obj.layer=holder.layer;
            obj.transform.SetParent(holder.transform,false);
            obj.transform.localPosition=new Vector3(x,y+offset,wide?.007f:.001f);
            var ps=dust[(int)fx]=obj.AddComponent<PS>();
            var main=ps.main;
            main.playOnAwake=false;
            main.loop=fx!=SageFx.Land && fx!=SageFx.Jump && fx!=SageFx.Spinslash;
            main.duration=circle?.12f:fx==SageFx.Cyclone?1f:.10f;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.scalingMode=ParticleSystemScalingMode.Shape;
            main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles=512; // Peak continuous population is 280 (Dash).
            main.startLifetime=new PS.MinMaxCurve(lifeMin,lifeMax);
            main.startSpeed=new PS.MinMaxCurve(0,speed);
            main.startSize=new PS.MinMaxCurve(small,big);
            main.startRotation=new PS.MinMaxCurve(0,2*Mathf.PI);
            main.startColor=new PS.MinMaxGradient(new Color(1,1,1,dense?.478f:.334f),new Color(1,1,1,dense?.897f:.509f));
            var emission=ps.emission;
            emission.enabled=true;emission.rateOverTime=rate;emission.rateOverDistance=0;
            var shape=ps.shape;
            shape.enabled=true;
            shape.shapeType=circle?ParticleSystemShapeType.Circle:ParticleSystemShapeType.SingleSidedEdge;
            shape.radius=radius;shape.radiusThickness=1;
            var color=ps.colorOverLifetime;
            var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(.7058824f,0),new GradientAlphaKey(.7058824f,47802f/65535f),new GradientAlphaKey(0,1)});
            color.enabled=true;color.color=gradient;
            var size=ps.sizeOverLifetime;
            size.enabled=true;
            size.size=new PS.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.98648655f,0,0),
                new Keyframe(.9905438f,.5000001f,-1.6730384f,-1.6730384f)));
            var rotation=ps.rotationOverLifetime;
            rotation.enabled=true;rotation.z=new PS.MinMaxCurve(-1.3962634f,1.3962634f);
            var zero=new PS.MinMaxCurve(0f,0f);
            if(drift>0)
            {
                var v=ps.velocityOverLifetime;
                v.enabled=true;v.space=ParticleSystemSimulationSpace.World;
                v.x=new PS.MinMaxCurve(-drift,drift);v.y=zero;v.z=zero;
            }
            if(fx!=SageFx.Land)
            {
                var f=ps.forceOverLifetime;
                f.enabled=true;f.space=ParticleSystemSimulationSpace.World;
                f.x=new PS.MinMaxCurve(-2f,2f);f.y=zero;f.z=zero;
            }
            var limit=ps.limitVelocityOverLifetime;
            limit.enabled=true;limit.limit=0;limit.dampen=dampen;
            var r=ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial=mat;r.renderMode=ParticleSystemRenderMode.Billboard;
            r.sortingLayerID=source.sortingLayerID;r.sortingOrder=-2;
            r.maxParticleSize=.5f;
            obj.SetActive(true);
        }

        static void SetHeight(PS ps,float ground)
        {
            var t=ps.transform;
            var pos=t.position;pos.y=ground;t.position=pos;
        }
        void PlayDust(PS ps)
        {
            if(ps.gameObject.layer!=holder.layer)ps.gameObject.layer=holder.layer;
            ps.Play(false);dirtyDust=true;
        }
        internal void Trail(SageFx next,float ground=0)
        {
            if(!hasDust)return;
            if(next==SageFx.Cyclone)SetHeight(dust[(int)next],ground);
            if(next==emitting)return;
            if(emitting!=SageFx.None)dust[(int)emitting].Stop(false,ParticleSystemStopBehavior.StopEmitting);
            emitting=next;
            if(next!=SageFx.None)PlayDust(dust[(int)next]);
        }
        internal void Burst(SageFx kind)
        {
            if(!hasDust)return;
            var ps=dust[(int)kind];
            if(kind==SageFx.Spinslash)
            {
                takeoffY=holder.transform.TransformPoint(new Vector3(0,y-.82f,0)).y;
                SetHeight(ps,takeoffY);
            }
            if(ps.isEmitting)ps.Stop(false,ParticleSystemStopBehavior.StopEmitting);
            PlayDust(ps);
        }
        internal void PinTakeoff()
        {
            var ps=dust[(int)SageFx.Spinslash];
            if(ps && ps.isEmitting)SetHeight(ps,takeoffY);
        }
        internal void ClearDust()
        {
            if(!dirtyDust)return;
            foreach(var ps in dust)if(ps)ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            emitting=SageFx.None;dirtyDust=false;
        }
    }

    internal sealed partial class Player
    {
        readonly RaycastHit2D[] dustFloor=new RaycastHit2D[4];

        void CycloneDust()
        {
            // GG_Sly pins the emitter to Y=4.10 and hides it above Y=9.01.
            // Use the current room's floor instead of the arena coordinate.
            if(box && box.enabled && rb && rb.simulated)
            {
                var center=(Vector2)box.bounds.center;
                float pivot=rb.position.y+view.PivotY;
                var end=new Vector2(center.x,pivot-4.91f-.15f);
                int count=World.Linecast(center,end,terrain,dustFloor);
                for(int i=0;i<count;i++)
                {
                    var hit=dustFloor[i];
                    if(hit.fraction<=0 || hit.normal.y<=0)continue;
                    float ground=hit.point.y+.15f;
                    if(pivot-ground<4.91f){view.Trail(SageFx.Cyclone,ground);return;}
                    break;
                }
            }
            view.Trail(SageFx.None);
        }

        void MotionDust(Stage stage,bool start,bool grounded,bool moving)
        {
            if(stage==Stage.CycStart || stage==Stage.CycTrack || stage==Stage.CycSlow)
            {CycloneDust();return;}
            SageFx trail=SageFx.None;
            if(stage==Stage.Fly || (stage==Stage.Away && !motor.Guided))trail=SageFx.Rage;
            else if(stage==Stage.Approach && grounded && moving)trail=SageFx.Run;
            view.Trail(trail);
            if(!start)return;
            if(stage==Stage.Leap)view.Burst(SageFx.Jump);
            // The player can also chain into Rise in mid-air, with no floor to kick up.
            else if(stage==Stage.Rise && grounded)view.Burst(SageFx.Spinslash);
            else if(stage==Stage.Land || stage==Stage.FourthLand || (stage==Stage.Impact && motor.FourthDelay==0))view.Burst(SageFx.Land);
        }

        void NativeDust(Knight.HeroControllerStates s,string anim)
        {
            if(Lost(s) || s.swimming || s.inAcid){view.ClearDust();return;}
            if(nativeCyclone(hero))
            {
                var fsm=Arts();
                if(fsm && fsm.isActiveAndEnabled)
                {
                    var state=fsm.ActiveStateName;
                    if(Rotating(state)){CycloneDust();return;}
                    if(RecoveringCyclone(state)){view.Trail(SageFx.None);return;}
                }
            }
            if(anim=="NA Cyclone" && !s.dashing)CycloneDust();
            else view.Trail(SageFx.None);
        }
    }
}
