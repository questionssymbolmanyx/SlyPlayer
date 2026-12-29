using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace GodhomeSage
{
    internal sealed partial class Player
    {
        internal float ComboRemaining => continueWith==Skill.None?0:Math.Max(0,until-Time.time);
        internal float ChargeHeld => Choosing?choice.Elapsed:0;
        internal float ChargeNeed => Choosing?choice.Required:0;
    }

    internal sealed partial class CombatTrace
    {
        double nextFeel;
        int lastBeat=-1;
        bool priorBlock,priorAssist;
        internal bool RecordTouches=>FeelOptions.Trace && CanDamage && Opt.enemies.Value;

        void SettingsSnapshot()
        {
            if(!FeelOptions.Trace)return;
            try
            {
                // Restrict snapshots to numeric handling fields, never other mods
                // or keybinds. No string work on the gameplay path when disabled.
                foreach(string group in new[]{"InputFeel","MotorFeel","Flight","Handling","Sly"})
                {
                    var text=new StringBuilder(440);
                    foreach(var item in plugin.Config.Keys)
                    {
                        if(item.Section!=group || (group=="Sly" && item.Key!="ComboWindow" && item.Key!="Reach"))continue;
                        object v=plugin.Config[item].BoxedValue;
                        if(!(v is int || v is float || v is bool))continue;
                        if(text.Length>0)text.Append('|');
                        text.Append(item.Key).Append('=').Append(Convert.ToString(v,CultureInfo.InvariantCulture));
                    }
                    if(text.Length>0)Emit("feel_config",group,0,Plugin.Version,text.ToString());
                }
            }
            catch(Exception e){FeelFault(e);}
        }

        bool feelFault;
        void FeelFault(Exception e)
        {
            if(!feelFault)Emit("feel_fault",skill,current,e.GetType().Name);
            feelFault=true;
        }

        void InputWindow(int i,int id,string why)
        {
            if(!FeelOptions.Trace || feelFault || !Live)return;
            try
            {
                var m=p.motor;
                float total=p.Busy?m.Span(m.stage):0;
                // Some stages end on collision, direction, or a cancellation.
                // A nominal stage remainder is not an input delay.
                float remaining=total>0?Math.Max(0,total-m.clock)*1000:-1;
                int owner=press[i];
                double heldTime=owner==id && owner>0?Math.Max(0,Time.realtimeSinceStartupAsDouble-downAt[id&63])*1000:-1;
                Emit("feel_gate",names[i],id,why,
                    fields.Reset("spanMs=").Number(total>0?total*1000:-1).Add("|remainMs=").Number(remaining)
                    .Add("|comboMs=").Number(p.ComboRemaining*1000).Add("|sawCooldownMs=").Number(p.SawCooldownRemaining*1000)
                    .Add("|heldMs=").Number(heldTime).Add("|queue=").Add(m.queued).Add("|fourth=").Add(m.Fourth)
                    .Add("|chargeMs=").Number(p.ObservedCharge*1000).Add("|needMs=").Number(p.ChargeNeed*1000)
                    .Add("|chargeHeldMs=").Number(p.ChargeHeld*1000).Add("|dropLock=").Add(m.DropInputLock)
                    .Add("|canSecond=").Add(m.SecondReady).Add("|recovery=").Add(m.InRecovery)
                    .Add("|frozen=").Add(Time.timeScale<.01f).Add("|acceptInput=").Add(h.acceptingInput)
                    .Add("|controlLock=").Add(h.controlReqlinquished).ToString());
            }
            catch(Exception e){FeelFault(e);}
        }

        // Compare the commanded motion with the post-safety velocity during
        // the same physics tick. Actual displacement comes from the next sample.
        internal void MotionWindow(Sensors f,Pose pose,float wantX,float wantY,bool block)
        {
            if(!FeelOptions.Trace || feelFault || !Live || p==null || !p.rb)return;
            try
            {
                double now=Time.fixedTimeAsDouble;
                bool target=Opt.enemies.Value && f.enemy;
                bool assist=target && f.sawSecond;
                bool change=pose.beat!=lastBeat || priorBlock!=block || priorAssist!=assist;
                if(!pose.starts && !change && (Lite || now+.000001<nextFeel))return;
                nextFeel=now+(Detailed?.02:.06);
                priorBlock=block;lastBeat=pose.beat;priorAssist=assist;
                Vector2 v=p.rb.linearVelocity;
                float speed=v.magnitude;
                var stick=new Vector2(f.axisX,f.axisY);
                bool valid=stick.sqrMagnitude>.01f && speed>.01f;
                var m=p.motor;
                var enemy=target?p.TraceVictim:null;
                if(target && f.sawReacquired)enemy=p.active?.SawSecond;
                fields.Reset("inX=").Number(f.axisX).Add("|inY=").Number(f.axisY)
                    .Add("|preX=").Number(f.vx).Add("|preY=").Number(f.vy)
                    .Add("|wantX=").Number(wantX).Add("|wantY=").Number(wantY)
                    .Add("|vx=").Number(v.x).Add("|vy=").Number(v.y)
                    .Add("|blockX=").Add(block).Add("|speed=").Number(speed).Add("|axisDot=");
                if(valid)fields.Number(Vector2.Dot(stick,v)/(stick.magnitude*speed));
                fields.Add("|ground=").Add(f.grounded).Add("|left=").Add(f.left).Add("|right=").Add(f.right)
                    .Add("|roof=").Add(f.roof).Add("|heldJ=").Add(f.held).Add("|beat=").Add(pose.beat)
                    .Add("|round=").Add(m.Round).Add("|fourth=").Add(m.Fourth).Add("|stationary=").Add(m.Stationary);
                if(target)
                    fields.Add("|enemy=").Add(enemy?enemy.GetInstanceID():0).Add("|gap=").Number(f.Gap)
                        .Add("|edgeKnown=").Add(f.hasEdge).Add("|reach=").Number(f.Reach)
                        .Add("|leadX=").Number(f.leadX).Add("|leadY=").Number(f.leadY)
                        .Add("|secondAlive=").Add(assist).Add("|reacquired=").Add(f.sawReacquired);
                Emit("feel_motion",skill,current,pose.starts?"start":change?"change":"sample",fields.ToString());
            }
            catch(Exception e){FeelFault(e);}
        }

        internal void Touch(int uid,int receiver,int before,int after,float evasion,int beat)
        {
            if(feelFault || !RecordTouches)return;
            try
            {
                var m=p.motor;
                int loss=after<0?0:Math.Max(0,before-after);
                string result=after<0?"gone":loss>0?"loss":after>before?"reset":evasion>0?"evade":"unchanged";
                Emit("feel_touch",skill,current,result,fields.Reset("uid=").Add(uid).Add("|receiver=").Add(receiver)
                    .Add("|before=").Add(before).Add("|after=").Add(after).Add("|loss=").Add(loss)
                    .Add("|evadeMs=").Number(evasion*1000).Add("|beat=").Add(beat).Add("|round=").Add(m.Round)
                    .Add("|fourth=").Add(m.Fourth).Add("|stationary=").Add(m.Stationary)
                    .Add("|waitMs=").Number(m.FourthDelay*1000).ToString());
            }
            catch(Exception e){FeelFault(e);}
        }
    }
}
