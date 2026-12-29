using System;
using BepInEx.Configuration;

namespace GodhomeSage
{
    // Settings are read before the first controller attaches. The existing
    // settings tool saves while the game is closed. No file I/O on input.
    internal static class FeelOptions
    {
        internal static bool Trace=true;
        internal static float Tap=.20f, Charge=.60f, Grace=.05f, UpGrace=.055f, ArtAxis=.45f;
        internal static float Link=.06f, SawCooldown=.10f, Dive=.08f, SawLink=.10f, Fourth=.18f;
        internal static float FourthFollow=.12f, FourthRecovery=.12f, PlungeTrim=.06f;
        internal static float Run=1.20f, Stride=3.75f, ThirdGravity=90f, ThirdFall=26f;
        internal static float CycSpeed=15f, CycForce=40f, Hover=4f;

        internal static void Bind(ConfigFile cfg)
        {
            T Read<T>(string section,string key,T def,T lo,T hi,string text) where T:struct,IComparable,IComparable<T>
            {
                T val=cfg.Bind(section,key,def,new ConfigDescription(text,new AcceptableValueRange<T>(lo,hi))).Value;
                return val.CompareTo(lo)<0 || val.CompareTo(hi)>0?def:val;
            }
            float Ms(string key,int def,int min,int max,string text)
                =>Read("InputFeel",key,def,min,max,text+"（毫秒）")/1000f;
            float Motion(string key,float def,float min,float max,string text)
                =>Read("MotorFeel",key,def,min,max,text);
            Trace=cfg.Bind("Diagnostics","FeelTrace",true,
                "启用实时记录时，额外写入手感设置、按键窗口、移动响应及刀刃接触结果。").Value;
            Tap=Ms("TapMs",200,130,230,"轻按 J 仍可平砍的最长按住时间");
            Charge=Read("InputFeel","ChargeRatio",.60f,.55f,.85f,"蓄力时间相对原生时长的比例，保留护符效果。");
            Grace=Ms("ReleaseGraceMs",50,0,60,"距离满蓄还差多少时间松开 J 仍可发动剑技");
            UpGrace=Ms("UpGraceMs",55,0,100,"先放开上方向，随后松开蓄力 J 的旋风斩容错");
            ArtAxis=Read("InputFeel","ArtAxis",.45f,.30f,.70f,"上下方向配合 I 的摇杆阈值。");
            Link=Ms("SecondLinkMs",60,20,120,"第二刀出招时预存 S＋I 后，从收势到起跳的最短时间");
            SawCooldown=Ms("SawCooldownMs",100,40,200,"W＋I 手动电锯收刀后再次使用的额外冷却时间");
            Dive=Ms("EarlyDiveMs",80,40,140,"从起跳到允许提前下刺的最短时间");
            SawLink=Ms("SawLinkMs",100,80,100,"第三刀电锯结束后进入自然下落前的收刀停顿");
            Fourth=Ms("FourthWaitMs",180,0,180,"第四刀等待同目标受击保护结束的上限，零为立即横扫");
            FourthFollow=Ms("FourthFollowMs",120,110,180,"第四刀横扫后的收势时间，等待受击保护时会分摊一半等待时间");
            FourthRecovery=Ms("FourthRecoveryMs",120,110,200,"第四刀收势后的基础恢复时间，最后再扣除下坠收尾缩短量");
            PlungeTrim=Ms("PlungeTrimMs",60,0,80,"普通下坠和第四刀最多缩短多少落地后摇，保留至少 20 毫秒，设为 0 时保留完整后摇");
            Run=Motion("RunRate",1.20f,1f,1.65f,"地面、空中和水面游泳共用的横移倍率。");
            Stride=Motion("Stride",3.75f,2.5f,5.5f,"一个完整步行动画周期对应的游戏距离。");
            ThirdGravity=Motion("ThirdGravity",90f,65f,125f,"第三刀旋转结束后的下落加速度。");
            ThirdFall=Motion("ThirdFallSpeed",26f,18f,32f,"第三刀普通下落速度上限，不改变下刺速度。");
            CycSpeed=Motion("CycloneSpeed",15f,9f,18f,"旋风斩升空与横移合计的速度上限。");
            CycForce=Motion("CycloneForce",40f,24f,60f,"旋风斩转向加速度。");
            Hover=Motion("HoverFall",4f,2f,8f,"空中预判旋风斩时的目标缓降速度。");
        }
    }
}
