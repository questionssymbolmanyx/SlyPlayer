using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace GodhomeSage
{
    // Bind once. Each physics step reads a typed ConfigEntry, never a
    // dictionary or a string. The replay harness can also run unbound.
    internal static class FlightOptions
    {
        static readonly List<Action<ConfigFile>> bindings=new List<Action<ConfigFile>>();
        internal sealed class Option<T> where T:struct,IComparable,IComparable<T>
        {
            readonly T fallback,low,high;
            ConfigEntry<T> entry;
            internal Option(string key,T initial,T min,T max,string description)
            {
                fallback=initial;low=min;high=max;
                bindings.Add(cfg=>entry=cfg?.Bind("Flight",key,initial,
                    new ConfigDescription(description,new AcceptableValueRange<T>(min,max))));
            }
            internal T Value
            {
                get
                {
                    if(entry==null)return fallback;
                    // CompareTo places NaN below every finite bound.
                    T value=entry.Value;
                    return value.CompareTo(low)<0 || value.CompareTo(high)>0?fallback:value;
                }
            }
        }
        internal static void Bind(ConfigFile config)
        {
            foreach(var bind in bindings)bind(config);
        }
        internal static readonly Option<float>
            FlightSpeed=new Option<float>("FlightSpeed",35f,26f,38f,"狂暴直线飞行速度，单位为游戏距离每秒。"),
            ExitLimit=new Option<float>("ExitLimit",1.6f,.6f,1.6f,"持续按住 J 且未指定方向时，收刀后自动弹开的最远距离。"),
            BrakeGap=new Option<float>("BrakeGap",2.12f,1.75f,2.35f,"刀尖距目标还有多少额外距离时开始减速。数值越大，开始刹车越早。"),
            SawSpeed=new Option<float>("SawSpeed",4f,2f,4f,"W＋I 电锯和狂暴电锯旋转时的移动速度上限，单位为游戏距离每秒。"),
            SawInset=new Option<float>("SawInset",.4f,.25f,.58f,"让狂暴电锯的刀刃进入目标边缘的距离。数值越大，站位越近。"),
            SawReserve=new Option<float>("SawReserve",1.44f,.4f,1.44f,"目标正在远离时的额外追赶距离上限，仍会根据当前刀长缩小。"),
            SawFinishMargin=new Option<float>("SawFinishMargin",.12f,.05f,.24f,"第二段命中后继续按住 J 时，为第三段预留的刀刃覆盖距离。");
        internal static readonly Option<int>
            FlightRampMs=new Option<int>("FlightRampMs",120,60,200,"空中没有目标时收刀后重新加速的时间，单位为毫秒。"),
            KickStraightMs=new Option<int>("KickStraightMs",60,40,100,"沿接触面蹬出后先保持原轨迹的毫秒数。主动换方向可立即转向。"),
            KickBlendMs=new Option<int>("KickBlendMs",80,40,160,"蹬出后逐渐转回原按键方向的时间，单位为毫秒。"),
            GripRepeatMs=new Option<int>("GripRepeatMs",120,100,200,"保留蹬出轨迹时防止立刻贴回同一面的时间，单位为毫秒。"),
            KickSightMs=new Option<int>("KickSightMs",80,40,140,"无方向键且蹬出时未锁敌，首次允许微调指向的时间，单位为毫秒。"),
            RejoinMs=new Option<int>("RejoinMs",80,40,160,"自动弹开后再次追敌时的加速时间，单位为毫秒。"),
            ExitMs=new Option<int>("ExitMs",100,100,180,"收刀后自动弹开的持续时间，单位为毫秒。方向输入可接管。"),
            AimLeadMs=new Option<int>("AimLeadMs",60,30,90,"飞行和前三刀控距的目标运动预判时间，单位为毫秒。位移预测仍限制在 1.2 以内。"),
            AimSmoothingPct=new Option<int>("AimSmoothingPct",45,20,75,"速度预测中每 20 毫秒保留的旧速度权重，单位为百分比。数值越高越平滑。"),
            AimBiasPct=new Option<int>("AimBiasPct",200,80,320,"多个目标可见时，方向键对远处目标的选择偏好，单位为百分比。"),
            FirstGapPct=new Option<int>("FirstGapPct",65,54,77,"第一刀控距时，期望间距占该高度有效刀长的百分比。"),
            SecondGapPct=new Option<int>("SecondGapPct",65,54,77,"第二刀控距时，期望间距占该高度有效刀长的百分比。"),
            EarlyStepPct=new Option<int>("EarlyStepPct",120,80,120,"前两刀锁敌步进的速度上限，占原招式速度的百分比。"),
            ThirdInsetPct=new Option<int>("ThirdInsetPct",18,12,25,"第三刀起跳后，目标边缘进入电锯半径的百分比。"),
            ThirdSteerMs=new Option<int>("ThirdSteerMs",100,60,160,"第三刀起跳后，允许反向按键接管水平移动的时间，单位为毫秒。起跳前摇不变。");
    }
}
