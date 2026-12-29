using System;
using UnityEngine;

namespace GodhomeSage
{
    internal sealed partial class CombatTrace
    {
        GUIStyle sideStyle;
        string side="";
        double nextSide;
        static string Msec(double? n)=>n.HasValue?n.Value.ToString("0",Inv)+" ms":"--";
        static string Coord(float x)=>x.ToString("0.0",Inv);
        string PanelText()
        {
            Vector2 pos=p.rb.position;
            string stat=Opt.mode.Value+"  "+detailNames[detail]+"    "+Interval+" ms    "+found+"/"+Limit+" enemies";
            if(monitorFault)return stat+"\nScan unavailable. See BepInEx log.";
            string where="Self  "+Coord(pos.x)+", "+Coord(pos.y);
            if(hpChange!="" && simulation-hpAt<=1800)where+="     "+hpChange;
            string cast=blade=="Off"?"Blade in  "+Msec(WaitBlade):"Blade  "+blade;
            if(p.Busy)
            {
                double len=p.motor.Span(p.motor.stage);
                if(len>0)cast+="    Stage left  "+Msec(Math.Max(0,(len-p.motor.clock+Time.fixedDeltaTime)*1000));
            }
            string lines=stat+"\n"+where+"\n"+cast;
            if(riseId!=0)lines+="\nQueued rise ~ "+Msec(Math.Max(0,riseAt+riseWait-simulation));
            if(terrainText!="")lines+="\n"+terrainText;
            if(!Opt.enemies.Value)return lines+"\nEnemy tracking off";
            if(found==0)return lines+"\nNo enemy in scan";
            var primary=ordered[0];
            var enemy=primary.sample;
            lines+="\n"+(enemy.targeted?"Target  ":"Near  ")+focusName+"  HP "+enemy.hp;
            lines+="\nOffset  "+Coord(enemy.dx)+", "+Coord(enemy.dy)+"    Box gap  "+Coord(enemy.gap)+
                (Visibility?(enemy.visible?"    Clear":"    Wall"):"");
            if(focusState!="")lines+="\n"+focusState+"   Next ~ "+Msec(primary.stateEta);
            var f=primary.forecast;
            if(f.valid)
            {
                lines+="\n+"+Opt.horizon.Value+" ms  "+Coord((float)f.px)+", "+Coord((float)f.py)+
                    "   Near ~ "+Msec(f.eta);
                lines+="\nMin dist  "+Coord((float)f.miss)+"   in "+Msec(f.closest);
            }
            return lines;
        }
        static void Dot(float x,float y,float w,float h,Color tint)
        {
            GUI.color=tint;
            GUI.DrawTexture(new Rect(x-w*.5f,y-h*.5f,w,h),Texture2D.whiteTexture);
        }
        // Schematic world axes: no map data, automation or enemy controls.
        void DrawEncounter(int font)
        {
            if(!Live || !p.rb)return;
            double now=Time.realtimeSinceStartupAsDouble;
            if(now>=nextSide || side==""){side=PanelText();nextSide=now+.075;}
            if(sideStyle==null)sideStyle=new GUIStyle(GUI.skin.box){alignment=TextAnchor.UpperLeft,
                fontStyle=FontStyle.Normal,padding=new RectOffset(12,8,7,7),richText=false};
            sideStyle.fontSize=font;
            float width=Math.Min(Screen.width*.46f,font*25f),right=Screen.width-16;
            float height=sideStyle.CalcHeight(new GUIContent(side),width)+8;
            float top=Screen.height-20-height;
            GUI.Box(new Rect(right-width,top,width,height),side,sideStyle);
            if(!Opt.radar.Value || !Opt.enemies.Value || found==0 || monitorFault)return;
            float size=Math.Min(top-90,Math.Min(width,font*11f));
            if(size<82)return;
            float cx=right-size*.5f,cy=top-size*.5f-7;
            float scale=(size*.5f-7)/Opt.radius.Value;
            Color original=GUI.color;
            try
            {
                Dot(cx,cy,size,size,new Color(.025f,.05f,.075f,.82f));
                var line=new Color(.48f,.63f,.76f,.4f);
                Dot(cx,cy,size-6,1,line);Dot(cx,cy,1,size-6,line);
                Dot(cx,cy,7,7,new Color(.35f,1,.85f,1));
                for(int i=found-1;i>=0;i--)
                {
                    var a=ordered[i];var e=a.sample;
                    float x=cx+e.dx*scale,y=cy-e.dy*scale;
                    var color=e.targeted?new Color(1,.62f,.27f):new Color(1,.92f,.72f);
                    if(Visibility && !e.visible)color.a=.48f;
                    if(Math.Abs(x-cx)<=size*.5f-4 && Math.Abs(y-cy)<=size*.5f-4)
                        Dot(x,y,e.targeted?8:5,e.targeted?8:5,color);
                    if(!a.forecast.valid)continue;
                    x+=(float)(a.forecast.px-e.x)*scale;y-=(float)(a.forecast.py-e.y)*scale;
                    if(Math.Abs(x-cx)>size*.5f-5 || Math.Abs(y-cy)>size*.5f-5)continue;
                    var future=new Color(.43f,.79f,1,.90f);
                    Dot(x,y,9,1,future);Dot(x,y,1,9,future);
                }
            }
            finally{GUI.color=original;}
        }
    }
}
