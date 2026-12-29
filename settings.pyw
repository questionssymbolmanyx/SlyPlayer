"""斯莱 1.0.0 手感与实战记录。单文件 Tk 工具，只有保存时才写游戏配置。"""
from pathlib import Path
from datetime import datetime
from decimal import Decimal
from typing import NamedTuple
import codecs
import os
import re
import subprocess
import sys
import tempfile
import tkinter as tk
from tkinter import filedialog, messagebox, ttk

GAME = Path(os.environ.get("SILKSONG_GAME") or r"D:\Program Files (x86)\Steam\steamapps\common\Hollow Knight Silksong")
CONFIG = GAME / "BepInEx/config/local.silksong.slyplayer.cfg"
LOGS = Path(os.environ.get("LOCALAPPDATA") or Path.home() / "AppData/Local") / "SilksongProfiles/SlyCombat"
TITLE = "斯莱 · 手感与实战记录"
VERSION = "1.0.0"
EDITS = "待保存改动"


class Param(NamedTuple):
    section: str
    group: str
    label: str
    default: object
    hint: str
    low: object = None
    high: object = None
    unit: str = ""
    step: object = None


PARAMS = {}


def field(section, group, key, label, hint, default, low=None, high=None, unit="", step=None):
    PARAMS[key] = Param(section, group, label, default, hint, low, high, unit, step)


def create_fields():
    group = "按键与蓄力"
    field("Handling", group, "ResponsiveControls", "操作优化", "开启快速起手、主动转向和狂暴飞行。关闭后使用神居战斗节奏，部分辅助参数不生效。", True)
    field("Sly", group, "ComboWindow", "续招窗口", "第一、第二刀开始收招后可续接平砍的时长。提前按 J 的排队时间独立。", .25, .20, 1.4, "秒", .01)

    def press(key, label, hint, default, low, high, unit="毫秒", step=10):
        field("InputFeel", group, key, label, hint, default, low, high, unit, step)
    press("TapMs","轻按判定上限","J 按住不超过这个时长算轻按。缩短会更早转入蓄力判断。",200,130,230)
    press("ChargeRatio","蓄力时间倍率","数值越小，蓄满越快。0.6 表示原本所需时间的 60%。",.6,.55,.85,"倍",.01)
    press("ReleaseGraceMs","蓄力提前松键","还差少量时间就蓄满时松开 J，允许触发蓄力斩。",50,0,60,"毫秒",5)
    press("UpGraceMs","旋风斩方向容错","蓄满后先松 ↑ 再松 J，仍可触发旋风斩的时间。",55,0,100,"毫秒",5)
    press("ArtAxis","剑技方向阈值","触发 ↑＋I 或 ↓＋I 需要的纵轴幅度。所有招式后摇都可单按 I 弹反，后摇不接 ↑＋I 或 ↓＋I。",.45,.3,.7,"轴幅",.05)
    group = "连段与下刺"
    press("SecondLinkMs","第二刀接下砸延时","挥出第二刀时按 S＋I，这项设置决定从开始收势到起跳下砸的间隔。",60,20,120)
    press("SawCooldownMs","W＋I 电锯冷却","主动电锯正常收刀后的额外冷却。冷却结束后需重新按 W＋I，提前按不会预存。狂暴电锯和弹反不受影响。",100,40,200)
    press("EarlyDiveMs","地面下砸追加时机","地面下砸起手后，最早可追加 ↓＋I 的时间。减小可更早跟进。",80,40,140)
    press("SawLinkMs","第三刀收刀停顿","只调整第三刀旋转结束到自然下落前的停顿。各类旋转收刀后按 J 不再接下坠。",100,80,100)
    press("FourthWaitMs","第四刀等待上限","第三刀命中的敌人仍在刀内且受击保护未结束时，在收招时间内等待。设 0 关闭等待。",180,0,180,"毫秒",20)

    press("FourthFollowMs","第四刀横扫收势","横扫结束后的收势时间。等待受击保护时会从收势和恢复中各借一半时间。",120,110,180)
    press("FourthRecoveryMs","第四刀基础恢复","第四刀收势后的基础时间。先减去等待受击保护所用时间的一半，再减去下坠收尾缩短量。",120,110,200)
    press("PlungeTrimMs","下坠收尾缩短量","普通下坠和第四刀只缩短最后的空手后摇，最少保留 20 毫秒。设 0 恢复原节奏。后摇期间仍不缓存 J。",60,0,80,"毫秒",10)

    group = "步法与旋风"
    def motion(key, label, hint, default, low, high, unit, step):
        field("MotorFeel", group, key, label, hint, default, low, high, unit, step)
    motion("RunRate","基础移动速度","地面、空中和水面游泳共用基础横移倍率。",1.20,1,1.65,"倍",.02)
    motion("Stride","步行动画周期","走完一轮动画对应的移动距离。增加可放慢腿部动作，不影响移速。",3.75,2.5,5.5,"单位",.05)
    motion("ThirdGravity","第三刀下落加速度","数值越小，第三刀旋转结束后下落越缓。",90,65,125,"单位/秒²",5)
    motion("ThirdFallSpeed","第三刀下落限速","减小可放慢第三刀下落后半程。",26,18,32,"单位/秒",1)
    motion("CycloneSpeed","旋风斩移动速度","↑＋J 蓄力释放后，影响横移与按住 ↑ 的上升速度。",15,9,18,"单位/秒",.5)
    motion("CycloneForce","旋风斩转向加速度","增大可更快改变旋风斩的移动方向。",40,24,60,"单位/秒²",2)
    motion("HoverFall","旋风斩预备缓降","预判即将释放旋风斩时的下落速度上限。越小越接近悬停。",4,2,8,"单位/秒",.5)

    def flight(key, label, hint, default, low, high, unit="毫秒", step=10):
        field("Flight", group, key, label, hint, default, low, high, unit, step)
    group = "平砍控距"
    for word,num in (("First","一"),("Second","二")):
        flight(word+"GapPct",f"第{num}刀目标距离","希望和敌人保留的距离，占刀长的比例。数值越小越靠近。",65,54,77,"%",1)
    flight("EarlyStepPct","前两刀辅助步进","自动调整前两刀间距时的步进速度。减小可降低贴近感。",120,80,120,"%",5)
    flight("ThirdInsetPct","第三刀压刃","第三刀预留的刀刃重叠比例。增大时锯刃更深入目标。",18,12,25,"%",1)
    flight("ThirdSteerMs","第三刀反向制动","起跳后等待多久才响应反向制动。减小可更快回拉。",100,60,160)

    group = "飞行与贴墙"
    flight("FlightSpeed","狂暴飞行速度","F7 狂暴状态下按住 J 持续飞行时的速度。",35,26,38,"单位/秒",1)
    flight("FlightRampMs","飞行续速时间","无目标时从收刀重新加速到持续飞行的时间。",120,60,200)
    flight("KickStraightMs","蹬出直行时间","离开贴附表面后，先沿蹬出方向直行多久。",60,40,100)
    flight("KickBlendMs","蹬出转向过渡","从蹬出方向逐渐转向当前输入方向。时间越短，转向越快。",80,40,160)
    flight("GripRepeatMs","同面重贴间隔","蹬出后防止立即贴回同一表面的时长。",120,100,200)
    flight("KickSightMs","蹬出补索敌","未锁敌且没有方向输入时，蹬出后多久允许微调指向。",80,40,140)
    flight("RejoinMs","重新追击加速","收刀后恢复追击时的加速时间。",80,40,160)

    group = "索敌与收刀"
    flight("AimLeadMs","目标位置预判","飞行和前三刀控距时向前预测的时长。与日志的位置预测独立。",60,30,90)
    flight("AimSmoothingPct","历史速度权重","预判时参考旧速度的比例。增大可平滑抖动，但跟随突然转向会稍慢。",45,20,75,"%",5)
    flight("AimBiasPct","方向优先权","增大后更倾向于选中方向键指向的敌人。",200,80,320,"%",10)
    flight("BrakeGap","刹车提前量","接近目标时预留的减速距离。越大越早刹车。",2.12,1.75,2.35,"单位",.05)
    flight("ExitLimit","收刀弹开上限","继续按住 J 且无方向输入时，电锯收刀后自动弹开的最大距离。",1.6,.6,1.6,"单位",.1)
    flight("ExitMs","收刀弹开时长","离开目标时的弹开时间。",100,100,180)

    group = "三段电锯"
    flight("SawSpeed","电锯移速","W＋I 与狂暴电锯共用的移动速度上限。斜向移动也受此限制。",4,2,4,"单位/秒",.2)
    flight("SawInset","锯刃压入距离","靠近敌人时预留的刃缘重叠。增加有助于保持接触。",.4,.25,.58,"单位",.02)
    flight("SawReserve","电锯追击预留","为快速移动的敌人预留的额外追击距离。",1.44,.4,1.44,"单位",.04)
    flight("SawFinishMargin","第三段控距余量","按住 J 且第二段造成伤害后，留给第三段的刃缘余量。增大可更早减缓外移。",.12,.05,.24,"单位",.01)
    field("Handling",group,"SawOpeningRecoil","前两段击退比例","前两段先释放的击退比例。其余在同一目标的第三段释放，W＋I 电锯另有限制。",.25,0,1,"比例",.05)

    group = "实战记录"
    field("Diagnostics",group,"RecordCombat","进入斯莱时自动记录","关闭后仍可用 F10 手动开启实时记录。",True)
    field("Diagnostics",group,"FeelTrace","扩展手感数据","记录手感参数、按键窗口、移动响应与刀刃接触。建议同时开启跟踪敌人和记录实际扣血。",True)
    def record(key,label,hint):
        field("Encounter",group,key,label,hint,True)
    record("TrackEnemies","跟踪敌人","记录位置、移动与血量。关闭后敌人状态、移动预测和位置图暂停。")
    record("ReadEnemyState","读取敌人状态","记录可读的敌方动作、动画名称，便于比较招式持续时间。")
    record("CheckVisibility","检查视线遮挡","检查斯莱与敌人之间的连线是否被地形遮挡。")
    record("RecordDamage","记录实际扣血","记录受伤、打中敌人以及伤害来源。分析命中率时建议保持开启。")
    record("RecordTerrain","记录周边地形","测量与地面、墙壁、天花板的相对距离。")
    record("ShowRadar","F9 位置图","在游戏内 F9 面板上显示双方的相对位置。")

    group = "采样与预测"
    record("PredictMotion","预测敌人移动","估算敌人接近、变招和到达指定距离的时间。")
    record("PredictBlade","预测出刀","估算斯莱可以确定的下一次开刀时间。")
    record("CheckForecasts","复核预测误差","将预测与后续位置、时间的实测结果对照。")
    field("Encounter",group,"MaxEnemies","跟踪敌人上限","普通采样模式优先跟踪当前目标。",3,1,8,"个",1)
    field("Encounter",group,"SampleMs","普通采样间隔","间隔越短，记录越密，日志文件越大。",100,40,250,"毫秒",10)
    field("Encounter",group,"ForecastMs","复盘预测时长","用于分析敌人未来位置，不影响实战索敌。",200,60,500,"毫秒",20)
    field("Encounter",group,"SearchRadius","扫描半径","日志记录敌人的搜索范围。",22,4,42,"单位",1)
    field("Encounter",group,"NearDistance","接近阈值","按双方中心距离估算接近时间，不影响刀刃判定。",3.62,1,12,"单位",.1)


create_fields()
GROUPS = tuple(dict.fromkeys(p.group for p in PARAMS.values()))
SWITCHES = {k:p.label for k,p in PARAMS.items() if p.low is None}
NUMBERS = {k:(p.label,p.default,p.low,p.high,p.unit) for k,p in PARAMS.items() if p.low is not None}
INTS = {k for k,p in PARAMS.items() if k.endswith(("Ms", "Pct")) or k == "MaxEnemies"}
DEFAULTS = {k:p.default if k in SWITCHES else str(p.default) for k,p in PARAMS.items()}
RECORDING = {k for k,p in PARAMS.items() if p.section in ("Diagnostics","Encounter")}
REQUIRED = RECORDING.difference({"FeelTrace"})
PRESETS = {
    "蓄力更宽容": {"TapMs":"185","ChargeRatio":"0.58","ReleaseGraceMs":"60","UpGraceMs":"70"},
    "连段易衔接": {"ComboWindow":"0.78","SecondLinkMs":"50","SawCooldownMs":"80","SawLinkMs":"100"},
    "第四刀从容收势": {"FourthFollowMs":"120","FourthRecoveryMs":"160","FourthWaitMs":"180","PlungeTrimMs":"0"},
    "贴墙转向灵活": {"KickStraightMs":"50","KickBlendMs":"60","GripRepeatMs":"140","KickSightMs":"90"},
    "飞行更平稳": {"FlightSpeed":"33","KickBlendMs":"100","FlightRampMs":"140","ExitLimit":"1.45"},
    "电锯贴近目标": {"SawInset":"0.44","SawFinishMargin":"0.15","SawOpeningRecoil":"0.22"},
    "详细复盘": {**{k:DEFAULTS[k] for k in RECORDING},"MaxEnemies":"5","SampleMs":"60"},
    "精简记录": {"RecordCombat":True,"MaxEnemies":"2","SampleMs":"160","ReadEnemyState":False,"CheckForecasts":False},
}


def section(key):
    return PARAMS[key].section


def checked(key, value):
    if key in SWITCHES:
        text = str(value).strip().lower()
        if text not in ("true", "false"):
            raise ValueError(SWITCHES[key] + " 需要 true 或 false。")
        return text == "true"
    label, _, lo, hi, unit = NUMBERS[key]
    text = str(value).strip().replace("。", ".").replace(",", ".")
    pattern = r"[0-9]+" if key in INTS else r"(?:[0-9]+(?:\.[0-9]+)?|\.[0-9]+)"
    if len(text)>24 or not re.fullmatch(pattern,text) or not Decimal(str(lo)) <= Decimal(text) <= Decimal(str(hi)):
        raise ValueError(f"{label}需要在 {lo} 到 {hi} {unit}之间。" + ("请填写整数。" if key in INTS else "请使用小数点。"))
    return format(Decimal(text).normalize(), "f")


def decode(raw):
    for bom, encoding in [(codecs.BOM_UTF8, "utf-8"), (codecs.BOM_UTF16_LE,"utf-16-le"), (codecs.BOM_UTF16_BE,"utf-16-be")]:
        if raw.startswith(bom):
            return bom, encoding, raw[len(bom):].decode(encoding)
    for encoding in ("utf-8", "gb18030"):
        try:
            text = raw.decode(encoding)
            if text.encode(encoding) == raw and "\0" not in text:
                return b"", encoding, text
        except UnicodeError:
            pass
    raise ValueError("无法识别配置文件编码，未写入。")

class Snapshot:
    def __init__(self, path):
        self.path = Path(path)
        self.raw = self.path.read_bytes()
        self.bom, self.encoding, text = decode(self.raw)
        self.text, self.values, self.spans = text, {}, {}
        group, start = "", 0
        for line in text.splitlines(keepends=True):
            header = re.match(r"^\s*\[([^]]+)\]", line)
            if header:
                group = header[1].strip()
            pair = re.match(r"^[ \t]*(\w+)[ \t]*=[ \t]*([^\s#;]+)", line)
            if pair and pair[1] in DEFAULTS and group == section(pair[1]):
                key = pair[1]
                if key in self.spans:
                    raise ValueError("配置包含重复项 " + key + "，未写入。")
                self.spans[key] = (start+pair.start(2), start+pair.end(2))
                self.values[key] = checked(key, pair[2])
            start += len(line)
        missing = REQUIRED.difference(self.values)
        if missing:
            raise ValueError("缺少设置项，请先启动带斯莱插件的游戏并正常退出，再重新载入。\n" + "、".join(sorted(missing)))

    def render(self, values):
        text = self.text
        for key,(a,b) in sorted(self.spans.items(),key=lambda pair:pair[1],reverse=True):
            value = checked(key, values.get(key, self.values[key]))
            if value != self.values[key]:
                text = text[:a] + str(value).lower() + text[b:]
        return self.bom + text.encode(self.encoding)

    def unchanged(self):
        if self.path.read_bytes() != self.raw:
            raise ValueError("配置已被其他程序更新。请重新载入后再修改。")

    def save(self, values):
        result = self.render(values)
        self.unchanged()
        if result == self.raw:
            return None
        check_closed()
        path = self.path
        backup = path.with_name(path.name+"."+datetime.now().strftime("%Y%m%d-%H%M%S-%f")+".bak")
        fd, name = tempfile.mkstemp(prefix=".sly-",suffix=".tmp",dir=path.parent)
        try:
            with os.fdopen(fd,"wb") as f:
                f.write(result)
                f.flush()
                os.fsync(f.fileno())
            self.unchanged()
            with backup.open("xb") as dest:
                dest.write(self.raw)
                dest.flush()
                os.fsync(dest.fileno())
            check_closed()
            self.unchanged()
            os.replace(name, path)
        finally:
            Path(name).unlink(missing_ok=True)
        return backup

def check_closed():
    exe = "Hollow Knight Silksong.exe"
    tool = Path(os.environ.get("SystemRoot",r"C:\Windows"))/"System32"/"tasklist.exe"
    result = subprocess.run([str(tool),"/FI","IMAGENAME eq "+exe,"/FO","CSV","/NH"],
                            capture_output=True, creationflags=subprocess.CREATE_NO_WINDOW, timeout=8)
    if result.returncode or result.stderr.strip() or not result.stdout.strip():
        raise ValueError("无法确认游戏是否关闭，未修改配置。")
    if exe.lower().encode("ascii") in result.stdout.lower():
        raise ValueError("请先退出《丝之歌》，再点击保存。当前选择会保留。")

BG, PANEL, FIELD = "#0e1c2a", "#192d3e", "#102233"
TEXT, MUTE, MINT, GOLD, RED = "#f1f6f8", "#b4c6d7", "#89e4d4", "#f4c68d", "#ffaba6"
BUTTON, EDGE = "#29445c", "#415d72"


def shown(value):
    if isinstance(value, bool):
        return "开" if value else "关"
    return str(value)


class Editor:
    def __init__(self,root,path=CONFIG):
        self.root,self.path,self.snap=root,Path(path),None
        root.title(TITLE+"   "+VERSION)
        root.configure(bg=BG)
        scale=max(1,min(root.winfo_fpixels("1i")/96,2.5))
        px=self.px=lambda n: round(n*scale)
        self.font=lambda n=14,b=False:("Microsoft YaHei UI",-px(n),"bold" if b else "normal")
        sw,sh=root.winfo_screenwidth(),root.winfo_screenheight()
        w,h=min(px(978),sw-32),min(px(808),sh-px(85))
        root.geometry(f"{w}x{h}+{(sw-w)//2}+{max(0,(sh-h)//2-px(16))}")
        root.minsize(min(w,px(386)),min(h,px(366)))
        style=ttk.Style(root)
        style.theme_use("clam")
        style.configure("Vertical.TScrollbar",background="#385369",troughcolor=BG,arrowcolor=TEXT,borderwidth=0,arrowsize=px(12))
        self.vars={k:(tk.BooleanVar if k in SWITCHES else tk.StringVar)(root,value=v) for k,v in DEFAULTS.items()}
        self.status=tk.StringVar(root)
        self.search=tk.StringVar(root)
        self.group=GROUPS[0]
        self.visible=[]
        self.rows={}
        self.pending=set()
        self.invalid=set()
        self.busy=False
        self.compact=self.small=self.narrow=None
        self.width=w
        self.groups=list(GROUPS)+[EDITS]
        self.header=bar=tk.Frame(root,bg=BG)
        bar.pack(fill="x",padx=px(15),pady=(px(10),px(8)))
        self.head=self.label(bar,TITLE,20,TEXT,True)
        self.head.pack(side="left")
        self.files=self.menu(bar,"文件 ▾")
        self.files.pack(side="right")
        self.review_job=None
        self.files.items.add_command(label="最近两局手感对比…",command=self.compare)
        self.files.items.add_command(label="最近一局完整复盘…",command=lambda:self.compare(False))
        self.files.items.add_separator()
        self.files.items.add_command(label="日志文件夹",command=self.logs)
        self.files.items.add_command(label="打开配置目录",command=lambda:self.open_dir(self.path.parent))
        self.files.items.add_separator()
        self.files.items.add_command(label="重新载入",command=self.load)
        self.files.items.add_command(label="从备份载入…",command=self.restore)
        self.plans=self.menu(bar,"预设 ▾")
        self.plans.pack(side="right",padx=px(6))
        for name in PRESETS:
            self.plans.items.add_command(label=name,command=lambda n=name:self.preset(n))
        self.plans.items.add_separator()
        self.plans.items.add_command(label="手感全部恢复默认",command=lambda:self.defaults(False))
        self.plans.items.add_command(label="记录全部恢复默认",command=lambda:self.defaults(True))
        self.plans.items.add_command(label="所有参数恢复默认",command=self.reset)

        foot=tk.Frame(root,bg=BG)
        foot.pack(side="bottom",fill="x",padx=px(14),pady=(px(4),px(10)))
        self.savebtn=self.btn(foot,"保存设置",self.save,True)
        self.savebtn.pack(side="right")
        self.undo=self.btn(foot,"撤销全部",self.revert)
        self.undo.pack(side="right",padx=px(6))
        self.diff=self.btn(foot,"查看改动",lambda:self.switch(EDITS))
        self.diff.pack(side="left")
        self.resetbtn=self.btn(foot,"本页默认",self.reset_page)
        self.resetbtn.pack(side="left",padx=px(6))
        self.msg=self.label(root,"",12,MINT)
        self.msg.configure(textvariable=self.status)
        self.msg.pack(side="bottom",fill="x",padx=px(15),pady=px(3))
        tool=tk.Frame(root,bg=PANEL,padx=px(10),pady=px(7))
        tool.pack(fill="x",padx=px(12),pady=(0,px(8)))
        self.select=self.menu(tool,"按键与蓄力 ▾")
        self.subtitle=self.label(tool,"",15,MINT,True)
        self.query=self.entry(tool,self.search,width=18)
        self.clear=self.btn(tool,"清空",lambda:self.search.set(""))
        self.clear.pack(side="right")
        self.find=self.label(tool,"搜索",13,MUTE)
        self.query.pack(side="right",padx=px(5),ipady=px(5))
        self.main=body=tk.Frame(root,bg=BG)
        body.pack(fill="both",expand=True,padx=px(12))
        self.nav=tk.Frame(body,bg=PANEL,padx=px(6),pady=px(6))
        self.navbuttons={}
        self.navhead=self.label(self.nav,"分区",12,MUTE)
        self.navhead.pack(fill="x",padx=px(8),pady=px(5))
        self.canvas=cv=tk.Canvas(body,bg=BG,highlightthickness=0,yscrollincrement=px(24))
        scroll=ttk.Scrollbar(body,command=cv.yview)
        scroll.pack(side="right",fill="y")
        cv.pack(side="left",fill="both",expand=True)
        cv.configure(yscrollcommand=scroll.set)
        self.panel=tk.Frame(cv,bg=BG)
        self.area=cv.create_window(0,0,window=self.panel,anchor="nw")
        cv.bind("<Configure>",self.canvas_resize)
        self.panel.bind("<Configure>",self.region)
        root.bind("<Configure>",self.resize)
        root.bind("<MouseWheel>",lambda e:cv.yview_scroll(-2 if e.delta>0 else 2,"units"))
        root.bind("<Control-s>",lambda e:self.save())
        root.bind("<Control-f>",lambda e:self.query.focus_set())
        root.bind("<Escape>",lambda e:self.search.set("") if self.search.get() else None)
        root.protocol("WM_DELETE_WINDOW",self.close)
        self.search.trace_add("write",lambda *_:self.draw() if not self.busy else None)
        for k,var in self.vars.items():
            var.trace_add("write",lambda *_,key=k:self.changed(key))
        self.resize()
        self.load(initial=True)

    def label(self,parent,text,size=14,color=TEXT,bold=False):
        return tk.Label(parent,text=text,bg=parent["bg"],fg=color,padx=0,pady=0,
                        anchor="w",justify="left",font=self.font(size,bold))

    def btn(self,parent,text,fn,accent=False,compact=False):
        return tk.Button(parent,text=text,command=fn,bg=MINT if accent else BUTTON,fg=BG if accent else TEXT,
                         font=self.font(13,not compact),disabledforeground="#839eaf",relief="flat",bd=0,
                         padx=self.px(7 if compact else 10),pady=self.px(5 if compact else 7),
                         cursor="hand2",activebackground="#b5fff0",activeforeground=BG)

    def menu(self,parent,text):
        b=tk.Menubutton(parent,text=text,relief="flat",indicatoron=False,bg=BUTTON,fg=TEXT,
                        activebackground=MINT,activeforeground=BG,bd=0,font=self.font(13,True),
                        padx=self.px(10),pady=self.px(7),cursor="hand2",takefocus=1)
        b.items=tk.Menu(b,tearoff=0,bg=PANEL,fg=TEXT,activebackground=MINT,
                        activeforeground=BG,font=self.font(14))
        b["menu"]=b.items
        return b

    def entry(self,parent,var,width=7):
        return tk.Entry(parent,width=width,textvariable=var,font=self.font(15),fg=MINT,
                        bg=FIELD,insertbackground=MINT,bd=0,highlightthickness=1,
                        highlightbackground=EDGE,highlightcolor=MINT)

    def resize(self,event=None):
        if event is not None and event.widget is not self.root:
            return
        w,h=(event.width,event.height) if event else (self.width,0)
        compact=w<self.px(780) or h<self.px(732)
        small=w<self.px(540)
        self.msg.configure(wraplength=max(130,w-self.px(38)))
        if compact!=self.compact or small!=self.small:
            self.compact,self.small=compact,small
            self.find.pack_forget()
            self.select.pack_forget()
            self.subtitle.pack_forget()
            self.nav.pack_forget()
            self.head.configure(text="斯莱  /  手感设置" if small else TITLE+"    "+VERSION,
                                font=self.font(16 if small else 20,True))
            self.query.configure(width=10 if small else 18)
            if compact:
                self.select.pack(side="left")
            else:
                self.nav.pack(side="left",before=self.canvas,fill="y",padx=(0,self.px(8)))
                self.subtitle.pack(side="left")
            if not small:
                self.find.pack(side="right")
            self.update_actions()

    def region(self,event=None):
        self.canvas.configure(scrollregion=(0,0,self.canvas.winfo_width(),
                         max(self.panel.winfo_reqheight(),self.canvas.winfo_height())))

    def canvas_resize(self,event):
        w=event.width
        was_narrow=self.narrow
        self.width=w
        self.narrow=w<self.px(584)
        self.canvas.itemconfigure(self.area,width=w)
        if was_narrow!=self.narrow:
            self.draw()
        else:
            self.fit_rows()
        self.region()

    def fit_rows(self):
        if not self.rows and hasattr(self,"empty") and self.empty.winfo_exists():
            self.empty.configure(wraplength=max(120,self.width-self.px(38)))
        for row in self.rows.values():
            for desc in row["wrap"]:
                desc.configure(wraplength=max(120,self.width-self.px(34)))

    def reveal(self,event):
        cv=self.canvas
        row=event.widget.master.master
        y=row.winfo_rooty()-self.panel.winfo_rooty()
        top=cv.canvasy(0)
        if y<top or y+row.winfo_height()>top+cv.winfo_height():
            cv.yview_moveto(max(0,y-self.px(12))/max(1,self.panel.winfo_height()))

    def set_nav(self):
        for b in self.navbuttons.values():b.destroy()
        self.navbuttons={}
        self.select.items.delete(0,"end")
        enabled=self.available()
        self.groups=[g for g in GROUPS if any(PARAMS[k].group==g for k in enabled)]+[EDITS]
        if self.group not in self.groups:self.group=self.groups[0]
        for group in self.groups:
            callback=lambda g=group:self.switch(g)
            self.select.items.add_command(label=group,command=callback)
            b=self.btn(self.nav,group,callback)
            b.configure(anchor="w",width=13)
            b.pack(fill="x",pady=self.px(2))
            self.navbuttons[group]=b

    def switch(self,group):
        self.group=group
        self.busy=True
        self.search.set("")
        self.busy=False
        self.draw()

    def available(self):
        return self.snap.values if self.snap else {}

    def draw(self):
        for c in self.panel.winfo_children():c.destroy()
        self.rows={}
        query=self.search.get().strip().casefold()
        def include(k,p):
            if k not in self.available():return False
            if query:return query in " ".join([k,p.group,p.label,p.hint,p.section]).casefold()
            return k in self.pending if self.group==EDITS else p.group==self.group
        self.visible=[k for k,p in PARAMS.items() if include(k,p)]
        text="搜索结果" if query else self.group
        self.select.configure(text=text+" ▾")
        self.subtitle.configure(text=f"{text}   /   {len(self.visible)} 项")
        self.navhead.configure(text=f"已载入 {len(self.available())} 项")
        for group,b in self.navbuttons.items():
            on=not query and group==self.group
            b.configure(bg=MINT if on else PANEL,fg=BG if on else TEXT)
        self.resetbtn.configure(state="disabled" if query or self.group==EDITS or not self.visible else "normal")
        if not self.visible:
            text=("未载入配置。请启动带斯莱插件的游戏并正常退出，再从「文件」选择「重新载入」。"
                  if not self.snap else "没有匹配的参数。可以尝试「贴墙」「蓄力」或参数名。" if query
                  else "当前没有待保存的改动。选择其他分区调整参数，或从上方选择预设。")
            self.empty=self.label(self.panel,text,14,MUTE)
            self.empty.configure(wraplength=max(120,self.width-self.px(38)))
            self.empty.pack(fill="x",padx=self.px(12),pady=self.px(18))
        group=None
        for k in self.visible:
            p=PARAMS[k]
            if (query or self.group==EDITS) and group!=p.group:
                group=p.group
                self.label(self.panel,group,13,MINT,True).pack(fill="x",pady=self.px(5),padx=self.px(8))
            self.make_row(k,p)
        self.fit_rows()
        self.canvas.yview_moveto(0)
        self.update_actions()

    def make_row(self,k,p):
        px=self.px
        row=tk.Frame(self.panel,bg=PANEL,padx=px(12),pady=px(9))
        row.pack(fill="x",pady=(0,px(6)))
        row.columnconfigure(0,weight=1)
        col=0 if self.narrow else 1
        title=self.label(row,p.label,15,TEXT,True)
        title.grid(row=0,column=0,sticky="w")
        actions=tk.Frame(row,bg=PANEL)
        actions.grid(row=1 if self.narrow else 0,column=col,sticky="w" if self.narrow else "e",pady=px(2))
        if k in SWITCHES:
            inp=tk.Checkbutton(actions,variable=self.vars[k],fg=MINT,bg=PANEL,selectcolor=FIELD,
                         activebackground=PANEL,activeforeground=MINT,cursor="hand2",font=self.font(14),
                         anchor="w",highlightthickness=0,bd=0,padx=px(4),pady=px(2),takefocus=1)
            inp.pack(side="left",padx=(0,px(4)))
            meta=""
        else:
            self.btn(actions,"−",lambda:self.nudge(k,-1),compact=True).pack(side="left")
            inp=self.entry(actions,self.vars[k])
            inp.configure(justify="center")
            inp.pack(side="left",ipady=px(4),padx=px(3))
            self.btn(actions,"＋",lambda:self.nudge(k,1),compact=True).pack(side="left")
            for symbol,d in (("Up",1),("Down",-1)):
                inp.bind("<"+symbol+">",lambda e,delta=d:self.nudge(k,delta))
            self.label(actions,p.unit,12,MUTE).pack(side="left",padx=px(6))
            meta=f"范围 {p.low}–{p.high} {p.unit}    ·    "
        inp.bind("<FocusIn>",self.reveal)
        self.btn(actions,"默认 "+shown(p.default),lambda:self.vars[k].set(DEFAULTS[k]),compact=True).pack(side="left")
        offset=1 if self.narrow else 0
        hint=self.label(row,p.hint,13,MUTE)
        hint.grid(row=1+offset,column=0,columnspan=col+1,sticky="ew",pady=(px(2),px(3)))
        saved=self.label(row,meta+"已保存 "+shown(self.snap.values[k])+"    ·    "+k,12,MUTE)
        saved.grid(row=2+offset,column=0,columnspan=col+1,sticky="ew")
        self.rows[k]={"title":title,"input":inp,"saved":saved,"wrap":(hint,saved)}
        self.paint(k)

    def paint(self,k):
        if k not in self.rows:return
        r=self.rows[k]
        color=RED if k in self.invalid else GOLD if k in self.pending else TEXT
        r["title"].configure(fg=color)
        if k in SWITCHES:
            r["input"].configure(text="已开启" if self.vars[k].get() else "已关闭")
        else:
            r["input"].configure(highlightbackground=RED if k in self.invalid else EDGE,
                                 fg=RED if k in self.invalid else MINT)

    def nudge(self,k,direction):
        p=PARAMS[k]
        try:v=Decimal(checked(k,self.vars[k].get()))
        except ValueError:v=Decimal(str(self.snap.values[k]))
        v=min(Decimal(str(p.high)),max(Decimal(str(p.low)),v+direction*Decimal(str(p.step))))
        self.vars[k].set(format(v.normalize(),"f"))
        return "break"

    def update_actions(self):
        count=len(self.pending)
        self.savebtn.configure(state="normal" if self.snap and count else "disabled")
        self.undo.configure(state="normal" if count else "disabled")
        self.diff.configure(text=("改动 " if self.small else "查看改动  ")+str(count),
                            fg=GOLD if count else TEXT)

    def changed(self,k):
        if self.busy or k not in self.available():return
        self.invalid.discard(k)
        try:valid=checked(k,self.vars[k].get())==self.snap.values[k]
        except ValueError:
            valid=False
            self.invalid.add(k)
        if valid:self.pending.discard(k)
        else:self.pending.add(k)
        self.paint(k)
        self.update_actions()
        self.message()

    def message(self,note=""):
        self.msg.configure(fg=MINT)
        if self.invalid:
            self.msg.configure(fg=RED)
            note="有 "+str(len(self.invalid))+" 项超出范围或格式错误，保存前请更正。"
        if not note:
            if not self.snap:note="未载入配置，请从「文件」重新载入。"
            elif not self.vars["RecordCombat"].get():note="自动记录关闭。游戏内可按 F10 手动开始。"
            elif not self.vars["TrackEnemies"].get():note="敌人跟踪关闭。状态、位置图和移动预测将暂停。"
            elif not self.vars["ResponsiveControls"].get():note="操作优化已关闭。部分手感参数将不生效。"
            elif self.pending:note="橙色为待保存改动。退出游戏后保存，下次启动生效。"
            else:note="F4 切换采样    F8 标记手感    F9 面板    F10 记录开关"
        self.status.set(note)

    def values(self):
        return {k:self.vars[k].get() for k in self.available()}

    def discard(self):
        if not self.pending:return True
        return messagebox.askyesno(TITLE,"要放弃尚未保存的修改吗？",parent=self.root)

    def close(self):
        if self.discard():self.root.destroy()

    def fill(self,values):
        for k,v in values.items():
            if k in self.available():self.vars[k].set(v)

    def load(self,initial=False):
        if not initial and not self.discard():return
        try:
            snap=Snapshot(self.path)
        except (ValueError,OSError) as err:
            self.savebtn.configure(state="disabled")
            self.message("未载入配置。请检查插件版本或安装路径，按「文件」重新载入。")
            if not initial:messagebox.showerror(TITLE,str(err),parent=self.root)
            return
        self.snap=snap
        self.busy=True
        self.pending.clear()
        self.invalid.clear()
        self.fill(snap.values)
        self.search.set("")
        self.busy=False
        self.set_nav()
        self.draw()
        if len(snap.values)<len(PARAMS):
            self.message(f"仅加载配置中已有的 {len(snap.values)} 项。启动 {VERSION} 并正常退出后再重新载入。")
        else:self.message()

    def revert(self):
        if self.snap:
            self.fill(self.snap.values)
            if self.group==EDITS:self.draw()
            self.message("已撤销尚未保存的全部改动。")

    def apply(self,values,name):
        if not self.snap:return
        keys=set(values).intersection(self.available())
        if not keys:
            self.message("当前配置还没有这些参数，请先启动新版插件并正常退出。")
            return
        self.fill(values)
        self.switch(EDITS)
        self.message(f"已载入「{name}」，涉及 {len(keys)} 项。核对改动后点击保存才会生效。")

    def preset(self,name):
        self.apply(PRESETS[name],name)

    def reset_page(self):
        if self.search.get().strip() or self.group==EDITS:return
        self.fill({k:DEFAULTS[k] for k in self.visible})
        self.message("本页已填入默认值，其他分区不变。点击保存后生效。")

    def defaults(self,record):
        self.apply({k:v for k,v in DEFAULTS.items() if (k in RECORDING)==record},
                   "实战记录默认值" if record else "手感默认值")

    def reset(self):
        self.apply(DEFAULTS,"全部默认值")

    def restore(self):
        if not self.snap:return
        path=filedialog.askopenfilename(parent=self.root,title="从备份载入可编辑项",
                initialdir=str(self.path.parent),
                filetypes=[("斯莱配置备份",self.path.name+".*.bak"),("配置备份","*.bak")])
        if not path:return
        try:previous=Snapshot(path)
        except (OSError,ValueError) as err:
            messagebox.showerror("无法读取备份",str(err),parent=self.root)
            return
        self.apply(previous.values,"备份中的可编辑项")

    def save(self):
        if not self.snap:return
        if self.invalid:
            key=next(k for k in PARAMS if k in self.invalid)
            self.switch(PARAMS[key].group)
            self.rows[key]["input"].focus_set()
            self.message()
            return
        try:
            backup=self.snap.save(self.values())
            if backup:
                if self.group==EDITS:self.group=self.groups[0]
                self.load(initial=True)
                if self.snap:self.message("已保存，下次启动游戏生效。可在「文件」中从备份载入。")
            else:self.message("设置与文件相同，无需保存。")
        except (ValueError,OSError,subprocess.SubprocessError) as err:
            messagebox.showerror("无法保存",str(err),parent=self.root)

    def open_dir(self,path):
        try:os.startfile(str(path))
        except OSError as err:messagebox.showerror(TITLE,str(err),parent=self.root)

    def compare(self,pair=True):
        if self.review_job is not None:
            self.message("正在读取实战记录，请稍候。")
            return
        base=Path(__file__).resolve().parent
        tool=next((f for f in (base/"分析斯莱实战.py",base/"analysis"/"analyze.py") if f.is_file()),None)
        if tool is None:
            messagebox.showwarning(TITLE,"请把同版本的「分析斯莱实战.py」放在设置工具旁边。",parent=self.root)
            return
        if not LOGS.is_dir() or not any(LOGS.glob("sly-*.csv")):
            messagebox.showinfo(TITLE,"还没有实战记录。进入游戏切换到斯莱后再试。",parent=self.root)
            return
        stamp=datetime.now().strftime("%Y%m%d-%H%M%S-%f")
        target=LOGS/"手感复盘"/(("手感对比-"+stamp+".html") if pair else ("完整复盘-"+stamp+".md"))
        try:
            target.parent.mkdir(exist_ok=True)
            args=[sys.executable,"-X","utf8",str(tool),str(LOGS),"--output",str(target)]
            if pair:args.append("--compare")
            self.review_job=subprocess.Popen(args,creationflags=subprocess.CREATE_NO_WINDOW,
                stdout=subprocess.DEVNULL,stderr=subprocess.PIPE,stdin=subprocess.DEVNULL)
            self.message("正在分析本机日志，设置可以继续编辑。")
        except OSError as exc:
            messagebox.showerror(TITLE,str(exc),parent=self.root)
            return
        def poll():
            if self.review_job.poll() is None:
                self.root.after(240,poll)
                return
            job,self.review_job=self.review_job,None
            err=job.communicate()[1].decode("utf-8","replace").strip()
            if job.returncode or not target.is_file():
                self.message("生成复盘失败，未改动原始日志。")
                messagebox.showerror(TITLE,err[-480:] or "无法生成复盘，检查日志文件是否完整。",parent=self.root)
                return
            self.message("复盘已保存至日志文件夹下的「手感复盘」。")
            try:os.startfile(str(target))
            except OSError:self.open_dir(target.parent)
        self.root.after(240,poll)

    def logs(self):
        if not LOGS.is_dir():
            messagebox.showinfo(TITLE,"首次使用斯莱并开启记录后会自动创建日志目录。",parent=self.root)
            return
        self.open_dir(LOGS)


if __name__=="__main__":
    try:
        import ctypes
        ctypes.windll.shcore.SetProcessDpiAwareness(1)
    except (AttributeError,OSError):
        pass
    app=tk.Tk()
    Editor(app)
    app.mainloop()
