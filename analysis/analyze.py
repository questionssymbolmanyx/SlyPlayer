"""斯莱实战 CSV 离线分析。仅依赖 Python 3 标准库。"""
import argparse
import bisect
import csv
import math
import os
from pathlib import Path
import re
import sys
from collections import Counter, defaultdict
from html import escape
from statistics import median


NAME = re.compile(r"^(sly-(\d{8}-\d{6}-\d{3})-[^-]+)-(\d+)$", re.I)
RAGE_FIELDS = {
    "rage_course": ("axisX", "axisY", "lineX", "lineY", "count", "round", "gap", "reach", "budget"),
    "rage_aim": ("action", "enemy", "name", "dist"),
    "rage_brake": ("reason", "dist", "extended", "windupMs"),
    "rage_edge": ("round", "gap", "reach", "margin", "held"),
    "rage_pulse": ("round", "beat", "reach", "gap"),
    "rage_guard": ("kind", "action", "clearance"),
    "rage_wall": ("plane", "count", "held", "surface", "owner", "tag", "kind", "layer", "uid", "nx", "ny", "tilt"),
    "rage_wall_skip": ("side", "surface", "owner", "tag", "layer", "uid"),
    "rage_resume": ("held",),
    "rage_leave": ("count", "held", "input"),
    "rage_surface": ("surfaceY", "count", "held", "surface", "owner", "tag", "kind", "layer", "uid", "nx", "ny", "tilt"),
    "rage_surface_skip": ("side", "surface", "owner", "tag", "layer", "uid", "nx", "ny"),
    "rage_depart": ("surfaceY", "count", "held"),
}
CHARGE_FIELDS = ("heldMs", "needMs", "timerMs")
CHARGE_REASONS = {
    "press": "开始判定", "tap": "点按", "charging": "开始蓄力", "ready": "蓄满",
    "water_hold": "入水保留", "water_exit": "出水续蓄",
    "release": "松开", "grace": "松键容错", "fired": "原生确认触发", "short": "未蓄满", "cancel": "取消",
}
FOLLOWUP_EVENTS = {"quick_recovery", "fourth_aim", "plunge_aim", "parry_lock", "third_recheck", "saw_recheck"}
KEY_EVENTS = {
    "press", "release", "route", "accept", "begin", "end", "stage", "blade", "cancel",
    "queue", "lost", "state", "hurt", "mark", "frame_spike", "scene", "stop",
    "direction", "pause", "resume", "damage_in", "damage_out", "blade_check", "blade_forecast", "options",
    "charge", "display", "directional_i", "saw_buffer", "plunge_early", "air_plunge", "cyclone_motion", "cyclone_stage",
    "spin_link", "third_pulse", "third_space", "slash_space", "clash", "clash_link",
    "feel_gate", "feel_touch", "fourth_timing", *RAGE_FIELDS, *FOLLOWUP_EVENTS,
}
LABEL = dict(slash_space="前两刀控距", third_space="第三刀控距", rage_surface_skip="略过顶面或地面", rage_resume="狂暴续飞", rage_wall_skip="略过侧面", air_plunge="空中下刺", cyclone_motion="旋风斩缓动", cyclone_stage="旋风斩分段", spin_link="旧版收刀接坠地", third_pulse="第三刀分段", clash="拼刀", display="换房显示", press="按下", release="松开", route="处理", accept="动作回调", begin="起招",
             end="结束", stage="阶段", blade="刀窗", cancel="取消", queue="队列", directional_i="方向键＋I",
             saw_buffer="旧版电锯斩预输入", plunge_early="提前坠地", clash_link="拼刀后接招",
             lost="未消费", state="状态", hurt="受伤", mark="标记", frame_spike="长帧",
             scene="场景", stop="停止", direction="方向", pause="暂停", resume="恢复",
             damage_in="玩家血量", damage_out="敌方血量", blade_check="开刀校验",
             blade_forecast="开刀预测", options="采样设置", rage_course="冲刺方向", rage_aim="旋斩索敌", rage_brake="旋斩刹车",
             rage_surface="贴地或贴顶", rage_depart="离面", rage_wall="贴墙", rage_leave="蹬出", rage_edge="旋斩外缘", rage_guard="飞行避险", rage_pulse="电锯判定", charge="常态蓄力")
INPUTS = dict(attack="攻击", jump="跳跃", dash="冲刺", art="剑技", evade="闪避", phase="切换阶段")
LABEL.update(feel_gate="按键窗口", feel_touch="刀刃接触", fourth_timing="第四刀时机")
LABEL.update(plunge_aim="下坠落点", parry_lock="弹反索敌")
LABEL.update(quick_recovery="快速扣血后恢复", fourth_aim="第四刀落点", third_recheck="第三刀接触复查",
             saw_recheck="W＋I 主动电锯接触复查")
CLASH_MOVES = dict(First="第一刀", Second="第二刀", Third="第三刀", Plunge="坠地")
DIVE_STAGES = {"Leap": "launch", "Stab": "fall", "Impact": "land"}
DIVE_BLADES = {"Launch": "launch", "Dive": "fall", "Two": "land"}
DIVE_PARTS = {("launch", "1"): "起跳", ("fall", "1"): "下落第一击",
              ("fall", "2"): "下落第二击", ("land", "1"): "落地横扫"}
COUNTER_TARGETS = ("有目标", "无目标", "目标未知")
CHASE_REASONS = {
    "wall": "墙体遮挡", "ledge": "悬崖边缘", "spikes": "尖刺", "lava": "熔岩", "pit": "深坑",
    "acid": "酸液", "maggot": "蛆海", "water": "水面", "hazard": "场地危险", "target": "目标状态变化",
    "lost": "失去目标", "sight": "视线受阻", "stall": "移动受阻", "limit": "达到追击上限",
    "timeout": "追击超时", "cancel": "动作中断", "retreat": "目标远离", "coal": "炭火",
    "steam": "蒸汽", "zap": "电击", "trap": "陷阱",
}
REFERENCE = {("Draw1", "Cut1A"): 360, ("Draw2", "Step2"): 300,
             ("Rise", "Drop"): 600, ("Brake", "Frenzy"): 340, ("Frenzy", "Breathe"): 500,
             ("Breathe", "Away"): 340, ("Breathe", "Fly"): 140, ("Breathe", "Brake"): 140}


def clean(value):
    return " ".join(str(value).split()).replace("|", "／").replace("<", "＜").replace(">", "＞")


def num(value):
    try:
        result = float(value)
        return result if math.isfinite(result) else None
    except (TypeError, ValueError):
        return None


def elapsed(start, end):
    return end - start if start is not None and end is not None and end >= start else None


def stats(values, precision=1):
    """中位数、最接近秩的第 95 百分位、最大值、有效样本数。"""
    data = sorted(t for t in values if t is not None)
    if not data:
        return "—"
    return "{:.{p}f} / {:.{p}f} / {:.{p}f}（{}）".format(
        median(data), data[math.ceil(.95 * len(data)) - 1], data[-1], len(data), p=precision)


def counts(counter, limit=None):
    return "、".join("{} × {}".format(clean(k), n) for k, n in counter.most_common(limit)) or "无"


def sessions(path):
    if path.is_file():
        return [(path.stem, [path])]
    if not path.is_dir():
        raise ValueError("找不到日志目录或文件 {}".format(path))
    parts = defaultdict(list)
    order = {}
    for file in path.glob("*.csv"):
        if not file.is_file():
            continue
        match = NAME.match(file.stem)
        name = match[1] if match else file.stem
        parts[name].append((int(match[3]) if match else 0, file))
        order[name] = (match[2] if match else "", name)
    return [(name, [p for _, p in sorted(parts[name])]) for name in sorted(parts, key=order.get)]


def rows(files, errors):
    for file in files:
        with file.open("r", encoding="utf-8-sig", newline="") as stream:
            reader = csv.DictReader(stream)
            if not {"ms", "event", "action", "id"}.issubset(reader.fieldnames or ()):
                errors["表头不匹配的文件"] += 1
                continue
            for r in reader:
                if None in r or None in r.values() or not r["event"] or num(r["ms"]) is None:
                    errors["字段不完整或时间无效的行"] += 1
                    continue
                yield r


def extra(r):
    return dict(pair.split("=", 1) for pair in (r.get("extra") or "").split("|") if "=" in pair)


def combat_revision(version, fields):
    """Resolve gameplay features without changing the recorded version label."""
    match = re.match(r"^(\d+)\.(\d+)(?:\.(\d+))?", version or "")
    number = tuple(map(int, match.groups("0"))) if match else (0, 0, 0)
    # The first release restarted numbering at 1.0.0. Some test exports
    # predate the format marker but already have the current guard fields.
    modern = number[0] == 1 and any(key in fields for key in (
        "guardSwingLeadMs", "guardSettleMs", "guardRepeatDelayMs", "guardRepeatWindowMs"))
    if fields.get("format") == "1" or modern:
        return (2, 72, 3)
    return number


def valid(value):
    value = num(value)
    return value if value is not None and value >= 0 else None


def fmt(value):
    value = num(value)
    return "{:.2f}".format(value).rstrip("0").rstrip(".") if value is not None else "—"


def point(r, x="x", y="y"):
    if num(r.get(x)) is None or num(r.get(y)) is None:
        return "—"
    return "({}, {})".format(fmt(r[x]), fmt(r[y]))


def prior_move(values):
    return clean(" / ".join(values[k] for k in ("priorSkill", "priorStage")
                            if values.get(k) and values[k] != "None"))


def trace(r):
    kind, key = r["event"], r["id"]
    text = LABEL[kind]
    if key and key != "0":
        text += " #" + key
    text += " " + r["action"] if r["action"] else ""
    if r.get("reason"):
        text += " " + r["reason"]
    if kind == "blade":
        text += " " + r.get("blade", "")
    if kind == "charge":
        values = extra(r)
        text += " · " + " ".join("{}={}".format(k, fmt(valid(values.get(k)))) for k in CHARGE_FIELDS)
    if kind == "spin_link" and extra(r).get("afterMs"):
        text += " · 收刀后 {} 毫秒按下".format(fmt(extra(r)["afterMs"]))
    if kind == "cyclone_stage":
        v = extra(r)
        text += " · 第{}段，已转 {} / {} 毫秒".format(
            fmt(v.get("tier")), fmt(v.get("elapsedMs")), fmt(v.get("limitMs")))
    if kind in FOLLOWUP_EVENTS:
        values = extra(r)
        text += " · " + " ".join(k+"="+clean(values[k]) for k in
            ("windowMs", "amount", "source", "uid", "paired", "afterMs", "route", "target", "cycle", "beat",
             "from", "to", "dx", "dy", "leadX", "vx", "travel")
            if values.get(k))
    if kind in ("feel_gate", "feel_touch", "fourth_timing"):
        values = extra(r)
        fields = ("spanMs", "remainMs", "comboMs", "sawCooldownMs", "sawLinkMs", "chargeMs", "needMs",
                  "uid", "fourth", "beat", "round", "evadeMs", "waitMs", "loss")
        text += " · " + " ".join(k+"="+values[k] for k in fields if values.get(k))
    if kind == "clash_link":
        values = extra(r)
        text += " · 从{}接招，等待 {} ms，剩余无敌 {} ms".format(
            CLASH_MOVES.get(values.get("from"), "未知招式"),
            fmt(valid(values.get("waitMs"))), fmt(valid(values.get("guardMs"))))
    if kind in RAGE_FIELDS:
        values = extra(r)
        fields = RAGE_FIELDS[kind]
        text += " · " + " ".join("{}={}".format(k, values[k]) for k in fields if values.get(k))
    if kind == "display":
        values = extra(r)
        text += " · " + " ".join(k + "=" + values[k] for k in (
            "mesh", "body", "force", "alpha", "drawn", "hud", "health", "slide",
            "hudCam", "hpDrawn", "readyMs") if k in values)
    if kind == "frame_spike":
        text += " " + r.get("dt_ms", "") + " ms"
    if r.get("stage") and r["stage"] not in ("Idle", r["action"]):
        text += " · " + r["stage"]
    if kind in ("mark", "queue", "press", "state", "scene", "direction"):
        fields = ("axis_x", "axis_y", "face") if kind == "direction" else (
            "scene", "phase", "queued", "axis_x", "axis_y", "face", "held", "flags")
        if kind == "mark":
            fields += ("x", "y", "blade", "vx", "vy", "target_dx", "target_dy", "attack_cd", "dash_cd", "scale")
        text += " · " + " ".join("{}={}".format(k, r[k]) for k in fields if r.get(k))
    if kind in ("damage_in", "damage_out"):
        values = extra(r)
        part = DIVE_PARTS.get((values.get("diveHit"), values.get("diveBeat")))
        if kind == "damage_out" and part:
            text += " · 坠地攻击 · " + part
        if kind == "damage_out" and values.get("cycloneWindow"):
            text += " · 旋风斩第{}轮，第{}窗，起旋后 {} 毫秒".format(
                fmt(values.get("cycloneCycle")), fmt(values["cycloneWindow"]), fmt(values.get("cycloneMs")))
        if kind == "damage_out" and values.get("round") and values.get("beat"):
            text += " · round={} beat={}".format(values["round"], values["beat"])
        text += " · {} → {}，下降 {}，来源 {}，玩家 {}".format(
            fmt(values.get("before")), fmt(values.get("after")), fmt(valid(values.get("loss"))),
            values.get("source") or "未知", point(r))
        if point(values, "hx", "hy") != "—":
            text += "，关联对象位置 " + point(values, "hx", "hy")
        if prior_move(values):
            text += "，同帧先前动作 " + prior_move(values)
    if kind == "blade_forecast":
        text += " · 预计 {} ms 后开刀".format(fmt(extra(r).get("expected")))
    if kind == "blade_check":
        values = extra(r)
        text += " · 预计 {}，实测 {}，偏差 {} ms".format(
            fmt(values.get("expected")), fmt(values.get("actual")), fmt(values.get("error")))
    return clean(text)


class Encounter:
    """保留当前扫描和稀疏时间线。所有统计都来自观测行，缺测不会补零。"""
    def __init__(self):
        self.scan = []
        self.scan_id = self.scene = None
        self.terrain = None
        self.modes = {}
        self.faults = Counter()
        self.next_note = 0
        self.enemies = Counter()
        self.distances = defaultdict(list)
        self.gaps = defaultdict(list)
        self.states = defaultdict(Counter)
        self.eta = defaultdict(list)
        self.inside = Counter()
        self.ranges = set()
        self.state_checks = defaultdict(list)
        self.predictions = defaultdict(list)
        self.blades = defaultdict(list)
        self.damage = defaultdict(Counter)
        self.victims = Counter()
        self.positions = []
        self.impact_stages = Counter()
        self.recoils = []
        self.last_cancel = None

    @staticmethod
    def describe(sample, label):
        name, fields, distance, gap, role = sample
        uid = fields.get("uid")
        parts = [label + " " + name + (" #" + uid if uid else "")]
        if fields.get("state"):
            parts.append(fields["state"])
            if valid(fields.get("stateAge")) is not None:
                parts.append("已观测 {} ms".format(fmt(fields["stateAge"])))
            if valid(fields.get("stateEta")) is not None:
                parts.append("状态预计剩余 {} ms".format(fmt(fields["stateEta"])))
        if num(fields.get("hp")) is not None:
            parts.append("HP " + fmt(fields["hp"]))
        for x, y, caption in (("ex", "ey", "坐标"), ("dx", "dy", "相对"), ("vx", "vy", "速度")):
            pos = point(fields, x, y)
            if pos != "—":
                parts.append(caption + pos)
        if distance is not None:
            parts.append("中心距 " + fmt(distance))
        if gap is not None:
            parts.append("间隙 " + fmt(gap))
        if fields.get("los") in ("0", "1"):
            parts.append("视线畅通" if fields["los"] == "1" else "地形遮挡")
        if point(fields, "px", "py") != "—" and valid(fields.get("horizon")) is not None:
            parts.append("预计 {} ms 后 {}".format(fmt(fields["horizon"]), point(fields, "px", "py")))
        if valid(fields.get("closest")) is not None and valid(fields.get("miss")) is not None:
            parts.append("预计 {} ms 后最近，中心距 {}".format(fmt(fields["closest"]), fmt(fields["miss"])))
        for key, caption in (("eta", "预计进入距离门槛"), ("blade", "预计开刀")):
            if valid(fields.get(key)) is not None:
                parts.append("{} {} ms".format(caption, fmt(fields[key])))
        return clean("，".join(parts))

    def context(self, now, terrain=False):
        parts = []
        if self.scan and 0 <= now - self.scan_time <= 300:
            parts.append(self.nearest(now))
        if terrain and self.terrain and 0 <= now - self.terrain[0] <= 300:
            parts.append(self.terrain[1])
        return " · ".join(parts)

    def nearest(self, now):
        if not self.scan:
            return ""
        def rank(item):
            if item[2] is not None:
                return 0, item[2]
            if item[3] is not None:
                return 1, item[3]
            return 2, 0 if item[4] == "nearest" else 1
        closest = min(self.scan, key=rank)
        target = next((e for e in self.scan if e[4] == "target"), None)
        label = "最近" if rank(closest) < (2, 1) else "附近"
        text = self.describe(closest, label + ("且锁定" if target is closest else ""))
        if target and target is not closest:
            text += "。 " + self.describe(target, "锁定")
        return "前 {:.0f} ms 采样，{}".format(now - self.scan_time, text)

    def note(self, events):
        if self.scan and self.scan_time >= self.next_note:
            events.append((self.scan_time, "敌情 · " + self.context(self.scan_time)))
            self.next_note = self.scan_time + 500

    def sample(self, r, now, fields, events):
        name = clean(r["action"] or "未知敌人")
        self.enemies[name] += 1
        dx, dy = num(fields.get("dx")), num(fields.get("dy"))
        dist = valid(fields.get("dist"))
        if dist is None and dx is not None and dy is not None:
            dist = math.hypot(dx, dy)
        gap = valid(fields.get("gap"))
        if dist is not None:
            self.distances[name].append(dist)
        if gap is not None:
            self.gaps[name].append(gap)
        if fields.get("state"):
            self.states[name][fields["state"]] += 1
        eta = valid(fields.get("eta"))
        threshold = valid(fields.get("range"))
        if threshold is not None:
            self.ranges.add(threshold)
        if eta == 0:
            self.inside[name] += 1
        elif eta is not None:
            self.eta[name].append(eta)
        scan_id = fields.get("scan") or r.get("step") or r.get("fixed_ms") or r.get("play_ms") or now
        if self.scan_id != scan_id or (not fields.get("scan") and self.scan and now - self.scan_time > 15):
            self.note(events)
            self.scan.clear()
            self.scan_id, self.scan_time = scan_id, now
        if len(self.scan) < 8:
            self.scan.append((name, fields, dist, gap, r.get("reason")))

    def hit(self, r, now, ctx):
        stage = clean(r.get("stage") or "未知")
        prior = prior_move(extra(r))
        if prior:
            stage += "（同帧先前 " + clean(prior) + "）"
        elif self.last_cancel:
            when, previous = self.last_cancel
            if 0 <= now - when <= 50 and stage in ("Idle", "未知"):
                stage += "（此前取消 " + previous + "）"
        return [now, clean(r.get("scene") or "—"), point(r), stage, ctx or "—"]

    def observe(self, r, now, events):
        event = r["event"]
        if self.scene != r.get("scene") or event in ("scene", "stop", "pause", "resume", "session", "options", "scan_error"):
            self.note(events)
            self.scan.clear()
            self.scan_id = self.last_cancel = self.terrain = None
            self.scene = r.get("scene")
            self.next_note = 0
        if event == "scan_empty":
            self.note(events)
            self.scan.clear()
            self.scan_id = None
        if event == "options":
            self.modes[clean(r["action"] or "未知")] = extra(r)
        if event == "scan_error":
            self.faults[clean(r.get("reason") or "未知")] += 1
        if event == "terrain":
            v = extra(r)
            self.terrain = now, "地形间距 " + "，".join(
                label + fmt(valid(v.get(k))) for k, label in
                (("left", "左"), ("right", "右"), ("up", "上"), ("down", "下")))
        if event == "enemy":
            self.sample(r, now, extra(r), events)
            return
        if event == "cancel":
            self.last_cancel = now, clean(r.get("stage") or r.get("action") or "未知")
        if event == "forecast_check":
            fields = extra(r)
            horizon, err, span = (valid(fields.get(k)) for k in ("horizon", "error", "elapsed"))
            if err is not None:
                self.predictions[horizon].append((err, span))
        if event in ("blade_check", "state_check"):
            fields = extra(r)
            expected, actual = valid(fields.get("expected")), valid(fields.get("actual"))
            error = num(fields.get("error"))
            if error is None and expected is not None and actual is not None:
                error = actual - expected
            if error is not None:
                name = clean(r["action"] or "未知")
                if event == "state_check":
                    key = name + " · " + clean(fields.get("state") or "未知状态")
                    self.state_checks[key].append((expected, actual, error))
                else:
                    self.blades[name].append((expected, actual, error))
        if event not in KEY_EVENTS:
            return
        text = trace(r)
        if event in ("damage_in", "damage_out"):
            fields = extra(r)
            loss = valid(fields.get("loss"))
            totals = self.damage[event]
            if loss is None:
                totals["unknown"] += 1
            elif not loss:
                totals["zero"] += 1
            else:
                totals["hits"] += 1
                totals["loss"] += loss
                if event == "damage_in":
                    hit = self.hit(r, now, self.context(now, terrain=True))
                    self.impact_stages[hit[3]] += 1
                    self.positions.append(hit + [fmt(loss), clean(fields.get("source") or r["action"] or "—")])
                else:
                    self.victims[clean(r["action"] or "未知敌人")] += loss
        if event == "hurt":
            self.recoils.append(self.hit(r, now, self.context(now, terrain=True)) + ["—", "—"])
        if event in ("mark", "damage_in"):
            ctx = self.context(now, terrain=True)
            if ctx:
                text += " · " + ctx
        events.append((now, text))

    def report(self):
        out = []
        if self.modes:
            out += ["", "### 实战采样选项", ""]
            for mode, config in self.modes.items():
                items = [label for k, label in (("enemies", "敌人"), ("states", "状态"), ("los", "遮挡"),
                         ("terrain", "地形"), ("damage", "扣血"), ("motion", "位置预测"), ("blade", "开刀预测"),
                         ("verify", "预测校验")) if config.get(k, "").lower() == "true"]
                out.append("- {}　每 {} ms，半径 {}，上限 {} 个，预测跨度 {} ms。启用项有 {}。".format(
                    mode, fmt(config.get("interval")), fmt(config.get("radius")), fmt(config.get("limit")),
                    fmt(config.get("horizon")), "、".join(items) or "—"))
        if self.faults:
            out += ["", "**扫描异常，部分敌人和地形记录可能缺失。** " + counts(self.faults)]
        if self.enemies:
            out += ["", "### 敌人和距离", "",
                    "同名敌人合并。距离按游戏坐标计算，间隙取碰撞体包围盒之间的最小距离。"
                    "采样点可能来自同一次接近，不能当作攻击次数。", "",
                    "| 敌人 | 采样点 | 中心距中位数 | 最小间隙 | 已在门槛内的点 | 预计进入门槛的最短正时间 | 常见状态 |",
                    "|---|---:|---:|---:|---:|---:|---|"]
            for name, n in self.enemies.most_common():
                dist = self.distances[name]
                eta = min(self.eta[name], default=None)
                inside = self.inside[name] if self.inside[name] or eta is not None else "—"
                out.append("| {} | {} | {} | {} | {} | {} | {} |".format(
                    name, n, fmt(median(dist) if dist else None), fmt(min(self.gaps[name], default=None)),
                    inside, fmt(eta) + " ms" if eta is not None else "—", counts(self.states[name], 3)))
            if self.ranges:
                out += ["", "记录的中心距门槛为 {} 个游戏单位。".format("、".join(fmt(t) for t in sorted(self.ranges)))]
            out += ["", "时间预测按当前相对速度在指定时距内外推。进入距离门槛只表示接近，急转、位移、停顿和地形都会影响结果。"
                    "敌人状态名按游戏记录展示，无法单凭状态名或距离断定伤害。"]
        if self.predictions:
            out += ["", "### 敌人位置预测校验", "",
                    "| 预测跨度（ms） | 实测跨度（ms） | 位置误差（游戏坐标单位） |", "|---:|---|---|"]
            for horizon, pairs in sorted(self.predictions.items(), key=lambda i: (i[0] is None, i[0])):
                out.append("| {} | {} | {} |".format(fmt(horizon), stats(d for _, d in pairs),
                                                       stats((e for e, _ in pairs), 2)))
            out += ["", "仅统计连续观测到同一敌人的校验记录。预测时刻落在两次采样之间时，"
                    "用相邻位置插值估算该时刻的位置。"]
        for title, group, label in (("开刀时间校验", self.blades, "招式"),
                                    ("敌人状态时长校验", self.state_checks, "敌人及状态")):
            if not group:
                continue
            out += ["", "### " + title, "",
                    "| " + label + " | 预计（ms） | 实测（ms） | 绝对误差（ms） | 实测减预计的中位数（ms） |",
                    "|---|---|---|---|---:|"]
            for skill, pairs in group.items():
                expected, actual, errors = zip(*pairs)
                out.append("| {} | {} | {} | {} | {:+.1f} |".format(
                    skill, stats(expected), stats(actual), stats(map(abs, errors)), median(errors)))
            if group is self.blades:
                out += ["", "按游戏时钟核对可估算的开刀阶段。正偏差表示开刀较晚，负偏差表示较早。"]
            else:
                out += ["", "按同一敌人实例最近 3 至 5 次完整观测的同名状态时长中位数预测。"
                        "正偏差表示状态持续更久。状态结束和真正出手可能相隔一段时间。"]
        if self.damage:
            out += ["", "### 血量变化", ""]
            for event, label in (("damage_in", "玩家"), ("damage_out", "敌方")):
                if event not in self.damage:
                    continue
                c = self.damage[event]
                out.append("- {}血量下降 {} 次，共 {} 点。零下降 {} 条，变化未知 {} 条。".format(
                    label, c["hits"], fmt(c["loss"]), c["zero"], c["unknown"]))
            if self.victims:
                out += ["", "敌方血量下降按对象合计　" + "、".join(
                    "{} {} 点".format(name, fmt(total)) for name, total in self.victims.most_common(10)) + "。"]
            out += ["", "按回调前后的血量变化统计。其他伤害来源也可能引起下降。受伤状态和血量事件分开统计。"]
        hits = self.positions or (self.recoils if self.enemies else [])
        if hits:
            caption = "玩家掉血" if self.positions else "受伤状态"
            out += ["", "### {}位置".format(caption), ""]
            if self.impact_stages:
                out += ["各阶段记录　" + counts(self.impact_stages, 8) + "。", ""]
            out += ["最近 {} 条。敌情取同场景前 300 毫秒内最后一组扫描，最近敌人未必是伤害来源。"
                    "此前取消只回看 50 毫秒。".format(min(20, len(hits))), "",
                    "| 日志秒数 | 场景 | 玩家坐标 | 阶段 | 掉血 | 来源 | 采样敌情 |", "|---:|---|---|---|---:|---|---|"]
            for ms, room, xy, stage, ctx, loss, source in hits[-20:]:
                out.append("| {:.3f} | {} | {} | {} | {} | {} | {} |".format(
                    ms / 1000, room, xy, stage, loss, source, ctx))
        return out


class HandlingMetrics:
    """Short-lived links use the actual action boundary, never the last global id."""
    names = {"First": "第一刀", "Second": "第二刀", "Third": "第三刀", "Fourth": "第四刀",
             "Air": "空中平砍", "Plunge": "其他下刺", "Rage": "狂暴电锯"}
    breaks = {"scene", "session", "stop", "overflow", "pause", "resume"}
    events = breaks | FOLLOWUP_EVENTS | {"press", "route", "accept", "release", "charge", "begin", "stage",
                       "end", "blade", "cancel", "damage_out", "damage_in", "direction", "clash_link",
                       "feel_config", "feel_gate", "feel_motion", "feel_touch", "fourth_timing", "options"}

    def __init__(self):
        self.scope = self.now = None
        self.config = {}
        self.gates = defaultdict(list)
        self.motion = defaultdict(lambda: defaultdict(list))
        self.buttons = defaultdict(Counter)
        self.actions = defaultdict(Counter)
        self.times = defaultdict(lambda: defaultdict(list))
        self.cancels, self.gaps = Counter(), defaultdict(list)
        self.fourth = defaultdict(Counter)
        self.dive_hits = defaultdict(Counter)
        self.dive_parts = defaultdict(Counter)
        self.multi_dive = False
        self.short, self.fourth_locks, self.fourth_examples = [], [], []
        self.touches = defaultdict(lambda: defaultdict(set))
        self.touch_delays = defaultdict(list)
        self.serial = 0
        self.gate_left = defaultdict(list)
        self.reversals, self.turned = Counter(), defaultdict(list)
        self.dashes, self.dash_speed = [], []
        self.dash_observed = self.dash_released = 0
        self.damage = None
        self.quick, self.aim = Counter(), defaultdict(Counter)
        self.track_pairs = False
        self.rapid_ms, self.reentry_ms = [], []
        self.reentry_sources, self.reentry_windows = Counter(), set()
        self.rechecks = defaultdict(Counter)
        self.saw_rechecks = defaultdict(Counter)
        self.aim_modes = Counter()
        self.reset()

    def reset(self):
        self.current = self.last = self.dash = self.turn = None
        self.presses = {}
        self.guard = self.loss_guard = None

    def recovery(self, r):
        # Recovery uses scaled game time, with a same-frame exception in the
        # controller. Several colliders in one window are one protected episode.
        e, why, v = r["event"], r.get("reason"), extra(r)
        frame, clock = valid(r.get("frame")), valid(r.get("play_ms"))
        active = self.guard
        if e == "quick_recovery":
            if why == "loss":
                self.quick["loss"] += 1
                # In 2.66 the quick loss callback precedes damage_in in the
                # same frame. Close ordinary protection now, but keep its
                # timing until the HP record identifies a second quick hit.
                self.loss_guard = (active, frame) if active else None
                self.guard = None
                return
            elif why == "ready":
                self.quick["ready"] += 1
                self.guard = (frame, clock, valid(v.get("windowMs")) or 120, set())
                self.loss_guard = None
                return
            elif why == "reentry_blocked":
                # The same-strike check has its own shorter timer. It never
                # opens, consumes or extends the ordinary contact window.
                self.quick["reentry_blocked"] += 1
                self.track_pairs = True
                wait, span = valid(v.get("afterMs")), valid(v.get("windowMs"))
                if wait is not None:
                    self.reentry_ms.append(wait)
                if span is not None:
                    self.reentry_windows.add(span)
                if v.get("source"):
                    self.reentry_sources[clean(v["source"])] += 1
            elif why == "blocked":
                self.quick["blocked"] += 1
                # The game omits paired on ordinary, unpaired contacts.
                if v.get("paired") in ("0", "1"):
                    self.track_pairs = True
                    self.quick["paired"] += int(v["paired"] == "1")
            else:
                return
        else:
            if not valid(v.get("loss")):
                return
            if why == "hazard_4096" and self.loss_guard:
                previous, loss_frame = self.loss_guard
                if loss_frame is None or frame is None or frame == loss_frame:
                    active = previous
            self.guard = self.loss_guard = None
            if why not in ("hazard_1", "hazard_4096"):
                return
        if active is None:
            return
        start_frame, start_time, span, seen = active
        delta = elapsed(start_time, clock)
        same = frame is not None and frame == start_frame
        if not same and (delta is None or delta + .001 >= span):
            if why != "reentry_blocked":
                self.guard = None
            return
        if why == "reentry_blocked":
            if why not in seen:
                self.quick["reentry_protected"] += 1
                seen.add(why)
        elif why == "blocked":
            if "blocked" not in seen:
                self.quick["protected"] += 1
                seen.add("blocked")
        elif why == "hazard_4096":
            self.quick["rapid_hit"] += 1
            self.quick["rapid_loss"] += valid(v["loss"])
            if delta is not None:
                self.rapid_ms.append(delta)
        else:
            self.quick["hit"] += 1
            self.quick["same_frame"] += int(same)

    def aim_finished(self, m):
        guide = m.get("aim")
        if not guide:
            return
        opened = ("impact" in m or "fall_open" in m) and "opened" in m
        for group in guide["groups"]:
            c = self.aim[group]
            c["n"] += 1
            if not opened:
                continue
            c["open"] += 1
            if m["damage"] is False:
                continue
            c["observed"] += 1
            c["loss"] += int("hit" in m)
            if len(guide["targets"]) == 1:
                c["known"] += 1
                c["same"] += int(bool(guide["targets"] & m["targets"]))

    def followup_notes(self):
        out = []
        if self.quick:
            c = self.quick
            out.append(f"快速扣血 {c['loss']} 次，恢复保护开启 {c['ready']} 次。"
                       f"共拦截 {c['blocked']} 次来袭，关联到 {c['protected']} 个保护窗口。"
                       f"窗口内普通接触实际扣血 {c['hit']} 次，其中恢复控制同帧 {c['same_frame']} 次。"
                       "多个碰撞体可能反复触发，拦截次数不能当作节省的血量。")
            if c["ready"]:
                repeat = (f"恢复窗口内再次快速扣血（hazard_4096）{c['rapid_hit']} 次，"
                          f"合计 {fmt(c['rapid_loss'])} 点。")
                if self.rapid_ms:
                    repeat += f"恢复至再次扣血的游戏时间为 {stats(self.rapid_ms)} 毫秒。"
                out.append(repeat)
            if self.track_pairs and c["blocked"]:
                out.append(f"普通接触拦截 {c['blocked']} 次，其中 {c['paired']} 次确认来自同一敌招。")
            if self.track_pairs:
                note = f"同一敌招重复发动被拦截 {c['reentry_blocked']} 次。"
                if self.reentry_windows:
                    note += "拦截窗口为 " + "、".join(map(fmt, sorted(self.reentry_windows))) + " 毫秒。"
                if self.reentry_ms:
                    note += f"从同源接触到再次发动的间隔为 {stats(self.reentry_ms)} 毫秒。"
                if self.reentry_sources:
                    note += "来源为" + counts(self.reentry_sources, 5) + "。"
                out.append(note)
        for name, checks in (("普通第三刀", self.rechecks), ("W＋I 主动电锯", self.saw_rechecks)):
            for beat, c in sorted(checks.items()):
                out.append(f"{name}第{beat}段复查 {sum(c.values())} 次，"
                           f"目标已离开 {c['outside']} 次。在刀内重新判定 {sum(c.values())-c['outside']} 次，"
                           f"实际掉血 {c['loss']} 次，未掉血 {c['no_loss']} 次，目标消失 {c['gone']} 次。"
                           "复查结果取自目标血量变化，不另加到伤害统计。")
        if self.aim:
            for name in ("全部", "横移辅助", "自动转向"):
                if name not in self.aim:
                    continue
                c = self.aim[name]
                out.append(f"第四刀落点 · {name} {c['n']} 刀，开判 {c['open']} 刀，"
                           f"实际掉血 {self.rate(c['loss'], c['observed'])}，"
                           f"同目标掉血 {self.rate(c['same'], c['known'])}。")
            out.append("按完整动作去重。横移辅助和自动转向可能发生在同一刀，实际掉血只看可追踪伤害的开判，"
                       "同目标统计另要求可确定唯一的原目标。")
        return out

    @staticmethod
    def direction_group(r):
        if r.get("stage") == "Idle":
            flags = (r.get("flags") or "").split("|")
            if not any(k in flags for k in ("locked", "no_input", "wall", "wall_locked",
                                             "dead", "recoil", "dashing", "attacking", "focusing")):
                return "地面自由移动" if "ground" in flags else "空中自由移动"

    def sample(self, r):
        if self.turn is None and self.dash is None:
            return
        stamp = valid(r.get("fixed_ms"))
        vx = num(r.get("vx"))
        if self.dash is not None:
            wait = elapsed(self.dash, stamp)
            if wait is None or wait > 150:
                self.dash = None
            elif "dashing" in r.get("flags", "").split("|"):
                self.dashes.append(wait)
                vy = num(r.get("vy"))
                if vx is not None and vy is not None:
                    self.dash_speed.append(math.hypot(vx, vy))
                self.dash = None
        if self.turn is None:
            return
        group, axis, start, prior = self.turn
        gap = elapsed(prior, stamp)
        wait = elapsed(start, stamp)
        x = num(r.get("axis_x"))
        if (gap is None or wait is None or gap > 65 or wait > 200 or x is None or
                axis*x < .35 or self.group(r) != group):
            self.turn = None
        elif vx is not None and vx*axis > .5:
            self.turned[group].append(wait)
            self.turn = None
        else:
            self.turn = (group, axis, start, stamp)

    def group(self, r):
        if (r.get("stage") == "Fly" and self.current and self.current["kind"] == "Rage"
                and self.current["origin"] == "phase2" and self.current["key"] == r["id"]
                and "attack" in (r.get("held") or "").split("|")):
            return "狂暴按住 J 飞行"
        return self.direction_group(r)

    def motion_sample(self, r):
        vals = extra(r)
        group = r.get("stage")
        if group == "Frenzy":
            if not self.current or self.current["key"] != r["id"]:
                return
            group = {"phase2": "狂暴电锯", "stationary": "W＋I 电锯"}.get(self.current["origin"])
        if not group:
            return
        d = self.motion[group]
        wx, wy, vx, vy, px, py, x, y = (num(vals.get(k)) for k in
                                       ("wantX", "wantY", "vx", "vy", "preX", "preY", "inX", "inY"))
        if vx is None or vy is None:
            return
        d["speed"].append(math.hypot(vx, vy))
        if wx is not None and wy is not None:
            d["error"].append(math.hypot(vx-wx, vy-wy))
        if px is not None and py is not None:
            d["delta"].append(math.hypot(vx-px, vy-py))
        if x is not None and y is not None and math.hypot(x, y) >= .35 and math.hypot(vx, vy) > .5:
            d["angle"].append(abs(math.degrees(math.atan2(x*vy-y*vx, x*vx+y*vy))))
        flag = vals.get("blockX")
        if flag in ("0", "1", "True", "False"):
            d["blocked"].append(flag in ("1", "True"))

    def observe(self, r, now):
        e, key, a, why = r["event"], r["id"], r["action"], r.get("reason")
        if e == "session":
            version = combat_revision(why, extra(r))
            self.multi_dive = version >= (2, 64)
            self.track_pairs = version >= (2, 67)
        if (r.get("scene") != self.scope or e in self.breaks or
                self.now is not None and now < self.now):
            self.scope = r.get("scene")
            self.reset()
        self.now = now
        if e == "sample":
            self.sample(r)
            return
        if e not in self.events:
            return
        if e == "quick_recovery" or (e == "damage_in" and (self.guard or self.loss_guard)):
            self.recovery(r)
            if e == "quick_recovery":
                return
        if e in ("third_recheck", "saw_recheck"):
            beat = extra(r).get("beat")
            checks, beats = ((self.saw_rechecks, ("1", "2", "3")) if e == "saw_recheck"
                             else (self.rechecks, ("2", "3")))
            if beat in beats and why in ("outside", "loss", "gone", "no_loss"):
                checks[beat][why] += 1
            return
        if e == "options":
            flag = extra(r).get("damage")
            if flag in ("False", "True", "0", "1"):
                self.damage = flag in ("True", "1")
                if self.current and not self.damage:
                    self.current["damage"] = False
            return
        if e == "feel_config":
            for k, v in extra(r).items():
                self.config[(a, k)] = v
            return
        if e == "feel_motion":
            self.motion_sample(r)
            return
        if e == "feel_gate":
            vals = extra(r)
            remain = valid(vals.get("remainMs"))
            if remain is not None and why in ("full", "busy", "plunge_lock", "queued", "blocked", "ignored"):
                self.gates[a, why, r.get("stage")].append(remain)
            if a in ("attack", "art"):
                for name in ("comboMs", "sawCooldownMs", "sawLinkMs", "heldMs"):
                    # A positive timer while pressing J or parrying does not mean W+I was rejected.
                    if name == "sawCooldownMs" and (a != "art" or why != "saw_cooldown"):
                        continue
                    value = valid(vals.get(name))
                    if value:
                        self.gate_left[name].append(value)
            return
        if e == "charge":
            if why == "short":
                v = extra(r)
                need, timer = valid(v.get("needMs")), valid(v.get("timerMs"))
                if None not in (need, timer) and need > timer:
                    self.short.append(need-timer)
            return
        t = valid(r.get("fixed_ms"))
        if e == "direction":
            group = self.group(r)
            x, vx = num(r.get("axis_x")), num(r.get("vx"))
            self.turn = None
            if group and None not in (t, x, vx) and abs(x) >= .35 and abs(vx) > .5 and x*vx < 0:
                self.turn = (group, 1 if x > 0 else -1, t, t)
                self.reversals[group] += 1
            return
        if e == "press" and key not in ("", "0", None):
            self.presses[key] = {"action": a, "time": t}
            return
        p = self.presses.get(key)
        if e == "release" and p and p["action"] == a:
            p["up"] = t
            return
        m = self.current
        if e == "route":
            flags = set((r.get("flags") or "").split("|"))
            state = self.buttons[a]
            if "locked" in flags or "no_input" in flags:
                state["locked"] += 1
            else:
                state[why] += 1
            if m and a == "attack" and why == "plunge_lock" and m["fourth"] and r.get("stage") in ("Follow1", "Recover"):
                m["locks"].append(t)
            return
        if e == "accept" and a == "dash" and p and p["action"] == a:
            self.dash_observed += 1
            self.dash_released += int("up" in p)
            self.dash = p["time"]
            return
        if e == "begin":
            # A missing end must not link a subsequent unrelated action back to a stale hit.
            if m:
                self.last = None
            self.serial += 1
            self.current = dict(kind=a, key=key, t=t, origin=why, damage=self.damage,
                                press=p if why not in ("auto", "resume") else None,
                                stage=r.get("stage"), fourth=False, locks=[], targets=set(), quick=False)
            if a == "Plunge":
                self.current.update(multi=self.multi_dive, windows=set(), parts=set(), receipts=set())
            return
        if e == "damage_in" and self.last and self.last.get("why") == "nail_release":
            if (self.last["end_frame"] and r.get("frame") == self.last["end_frame"] and
                    (valid(extra(r).get("loss")) or 0) > 0 and not self.last.get("hurt")):
                self.last["hurt"] = True
                self.cancels["收刀同帧实际受伤"] += 1
            return
        if not m or key != m["key"]:
            return
        if e == "fourth_aim" and m["kind"] == "Plunge":
            v = extra(r)
            guide = m.setdefault("aim", {"groups": {"全部"}, "targets": set()})
            m["fourth"] = True
            if num(v.get("uid")):
                guide["targets"].add(v["uid"])
            if why == "assist" or valid(v.get("travel")):
                guide["groups"].add("横移辅助")
            if (v.get("from"), v.get("to")) in (("1", "-1"), ("-1", "1")):
                guide["groups"].add("自动转向")
            self.aim_modes[why] += 1
            return
        if e == "feel_touch":
            vals = extra(r)
            if m["kind"] == "Plunge" and vals.get("fourth") in ("1", "True"):
                group, idx = "第四刀", self.serial
            elif m["kind"] == "Rage" and m["origin"] == "phase2" and vals.get("beat") == "3":
                turn = valid(vals.get("round"))
                if not turn or not turn.is_integer():
                    return
                group, idx = "狂暴第三段", (self.serial, int(turn))
            else:
                return
            self.touches[group][idx].add(why)
            if why == "evade":
                self.touch_delays[group].append(valid(vals.get("evadeMs")))
        elif e == "stage":
            if a == "Approach":
                m["stage"] = a
            if "fourth" in (r.get("extra") or "").split("|"):
                m["fourth"] = True
            if a in ("FourthLand", "Impact") and m["kind"] == "Plunge":
                m.setdefault("landed", t)
            if a == "Impact":
                m["impact"] = t
        elif e == "fourth_timing" and m["kind"] == "Plunge":
            m["fourth"] = True
        elif e == "clash_link" and why == "guard":
            m["quick"] = True
        elif e == "blade" and r.get("blade") not in ("Off", "", None):
            m.setdefault("opened", t)
            if m["kind"] == "Plunge" and r["blade"] in DIVE_BLADES:
                window = DIVE_BLADES[r["blade"]]
                m["windows"].add(window)
                if window == "launch":
                    m["multi"] = True
                elif window == "fall":
                    m["fall_open"] = True
        elif e == "damage_out" and m["kind"] in ("First", "Second", "Third", "Air", "Plunge"):
            f = extra(r)
            if ((valid(f.get("loss")) or 0) <= 0 or r.get("skill") != m["kind"] or
                    f.get("source") not in ("Slash", "AltSlash", None, "")):
                return
            if m["kind"] == "Plunge":
                phase = DIVE_STAGES.get(r.get("stage"))
                if not phase or f.get("diveHit", phase) != phase:
                    return
                # Beat markers also identify 2.64+ when a log segment lacks its header.
                if "diveBeat" in f:
                    m["multi"] = True
                if phase == "launch" and not m["multi"]:
                    return
                part = (phase, f.get("diveBeat", "1"))
                if part not in DIVE_PARTS:
                    return
                m["windows"].add(phase)
                m["parts"].add(part)
                m.setdefault("first_part", r["stage"])
                if f.get("fourth") == "1":
                    m["fourth"] = True
                uid = f.get("uid")
                if uid not in (None, "", "0"):
                    # Before 2.64 the entire move shared one allowance per HP pool.
                    receipt = (uid, part)
                    if receipt in m["receipts"]:
                        m["repeated_part"] = True
                    m["receipts"].add(receipt)
                    if uid in m["targets"]:
                        m["repeated_pool"] = True
            m.setdefault("hit", t)
            m["last_hit"] = (t, f.get("uid"), num(f.get("after")))
            if f.get("uid") not in (None, "", "0"):
                m["targets"].add(f["uid"])
        elif e in ("cancel", "end"):
            m.update(why=why, end_frame=r.get("frame"), end=t, cancel=e == "cancel")
            self.close(m)
            self.last, self.current = m, None

    def close(self, m):
        kind, why = m["kind"], m["why"]
        if kind not in self.names or m["origin"] == "resume":
            return
        label = self.names[kind]
        if kind == "First":
            label += " · 突进" if m["stage"] == "Approach" else " · 原位起手"
        if kind in ("Second", "Third"):
            label += " · " + ("拼刀" if m["quick"] else
                               {"auto": "回扫", "chain": "连按", "continue": "补按"}.get(m["origin"], "其他"))
        if kind == "Rage":
            label = {"phase2": "狂暴电锯", "stationary": "W＋I 电锯"}.get(m["origin"])
            if label is None:
                return
        if m["fourth"] and kind == "Plunge":
            label = "第四刀"
        if kind == "Plunge" and "opened" in m and m["damage"] is not False:
            c = self.dive_hits[label]
            c["observed"] += 1
            c[m.get("first_part", "miss")] += 1
            c["repeat"] += int(m.get("repeated_part" if m["multi"] else "repeated_pool", False))
            if m["multi"]:
                c["multi"] += 1
                route = "第四刀" if m["fourth"] else {
                    "special": "地面 ↓＋I", "plunge_second": "第二刀接 ↓＋I",
                    "air_plunge": "空中 ↓＋I", "spin_link": "旧版收刀接坠地"
                }.get(m["origin"], "其他下刺")
                parts = self.dive_parts[route]
                parts.update(m["windows"])
                parts.update(m["parts"])
        p = m["press"]
        c, d = self.actions[label], self.times[label]
        c["all"] += 1
        opened = m.get("opened")
        if m["cancel"]:
            c["cancel"] += 1
            if opened is None:
                c["early"] += 1
            self.cancels[why] += 1
        if p:
            d["start"].append(elapsed(p["time"], m["t"]))
            d["input"].append(elapsed(p["time"], opened))
            d["release"].append(elapsed(p.get("up"), opened))
        if opened is not None:
            c["opened"] += 1
            d["windup"].append(elapsed(m["t"], opened))
            d["strike"].append(elapsed(opened, m.get("hit")))
            if kind != "Rage" and m["damage"] is not False:
                c["watched"] += 1
                c["hits"] += int("hit" in m)
        if self.last and self.last["kind"] in ("First", "Second", "Third"):
            previous = self.last["kind"]
            if (kind in ("Second", "Third") and m["origin"] in ("chain", "continue")
                    and (previous, kind) in (("First", "Second"), ("Second", "Third"))):
                self.gaps[label].append(elapsed(self.last.get("opened"), opened))
        if kind != "Plunge" or not m["fourth"]:
            return
        self.aim_finished(m)
        if m["why"] == "complete" and "landed" in m:
            d["recovery"].append(elapsed(m["landed"], m["end"]))
            for lock in m["locks"]:
                wait = elapsed(lock, m["end"])
                if wait is not None:
                    self.fourth_locks.append(wait)
        if m.get("impact") is None or m["damage"] is False:
            return
        prev = self.last
        hit = prev.get("last_hit") if prev and prev["kind"] == "Third" and prev["damage"] is not False else None
        delta = elapsed(hit[0], m["impact"]) if hit else None
        group = "无可比记录"
        if delta is not None and hit[1] not in (None, "", "0") and hit[2] is not None and hit[2] > 0:
            # Clocks serialize as single-precision Unity values, e.g. 199.99992 for ten ticks.
            group = "不足 200" if round(delta, 2) < 200 else "至少 200"
            self.fourth[group]["same"] += int(hit[1] in m["targets"])
            if group == "不足 200" and "hit" not in m and len(self.fourth_examples) < 4:
                self.fourth_examples.append("#{}（{} 毫秒）".format(clean(m["key"]), fmt(delta)))
        self.fourth[group]["n"] += 1
        self.fourth[group]["any"] += int("hit" in m)

    @staticmethod
    def rate(n, total):
        return "{}/{}（{:.0%}）".format(n, total, n/total) if total else "—"

    def fourth_lock_bins(self):
        # Allow 0.01 ms of physics-clock serialization error at each upper edge.
        waits = [round(t, 6) for t in self.fourth_locks]
        a, b, c = (sum(t <= edge for t in waits) for edge in (40.01, 60.01, 80.01))
        return a, b-a, c-b

    def fourth_lock_note(self):
        a, b, c = self.fourth_lock_bins()
        return (f"第四刀后摇内 J 被锁 {len(self.fourth_locks)} 次，其中 {a+b+c} 次距收招不超过 80 毫秒。"
                f"40 毫秒内 {a} 次，超过 40 至 60 毫秒 {b} 次，超过 60 至 80 毫秒 {c} 次。"
                "这只估算按键时机。后摇不缓存 J，提前收招也不保证能接下一刀。")

    def report(self):
        rate = self.rate
        out = []
        followups = self.followup_notes()
        if followups:
            out += ["", "#### 恢复控制与连击判定", "", *["- " + line for line in followups]]
        if self.aim_modes:
            modes = "、".join(f"{clean(k)} × {n}" for k,n in self.aim_modes.most_common())
            out += ["", "第四刀落点采样含同一刀的多次判断。" + modes + "。"]
        if self.config:
            items = defaultdict(list)
            for (group, field), value in sorted(self.config.items()):
                items[clean(group)].append("{}={}".format(clean(field), clean(value)))
            out += ["", "#### 当前参数快照", "", "同一参数多次记录时显示最后一次读数。"]
            out += ["", *["- {}　{}".format(group, "　".join(vals)) for group, vals in items.items()]]
        if self.buttons:
            out += ["", "#### 按键受限情况", "",
                    "| 按键 | 带锁定或禁用输入 | 其余处理 | 忙碌 | 排队已满 | 下刺锁键 | 忽略 | 其他受限 |",
                    "|---|---:|---:|---:|---:|---:|---:|---:|"]
            for key, c in self.buttons.items():
                out.append("| {} | {} | {} | {} | {} | {} | {} | {} |".format(
                    clean(INPUTS.get(key, key)), c["locked"], sum(c.values())-c["locked"], c["busy"],
                    c["full"], c["plunge_lock"], c["ignored"], c["blocked"]))
            out += ["", "后五列只看未标记 locked 或 no_input 的处理记录。锁定、排队已满和下刺锁键均不能直接判为吞键。"]
        if self.gates:
            out += ["", "#### 按下时还剩多久", "",
                    "| 按键、处理、阶段 | 当前阶段剩余时间 | 剩余不超过 40 毫秒 |",
                    "|---|---:|---:|"]
            for (button, why, stage), values in sorted(self.gates.items(), key=lambda kv:-len(kv[1]))[:12]:
                out.append("| {} · {} · {} | {} | {} |".format(clean(INPUTS.get(button, button)), clean(why),
                           clean(stage), stats(values), rate(sum(v <= 40.01 for v in values), len(values))))
            out += ["", "阶段剩余时间只描述当前动作片段，后续动作、原生冷却和状态锁仍可能影响接招。"]
        if self.gate_left:
            fields = {"comboMs": "连段剩余", "sawCooldownMs": "W＋I 因冷却未起招时的剩余冷却",
                      "sawLinkMs": "旧版旋转收刀接下刺剩余", "heldMs": "读取按下到本次处理的实际耗时"}
            out += ["", "攻击或剑技处理时的计时读数如下，仅统计正值，单位为毫秒。", ""]
            out += ["- {}　{}".format(fields[k], stats(v)) for k, v in self.gate_left.items()]
        if self.actions:
            out += ["", "#### 起手、接招与实际掉血", "",
                    "| 动作 | 起招 | 开判前取消 | 总取消 | 按下到起招 | 起招到开判 | 松键到开判 | 开判到首次掉血 | 记录掉血 / 开判 |",
                    "|---|---:|---:|---:|---|---|---|---|---:|"]
            for label, c in self.actions.items():
                t = self.times[label]
                out.append("| {} | {} | {} | {} | {} | {} | {} | {} | {} |".format(
                    label, c["all"], c["early"], c["cancel"], stats(t["start"]), stats(t["windup"]),
                    stats(t["release"]), stats(t["strike"]), rate(c["hits"], c["watched"])))
            out += ["", "按物理时钟统计有起招及结束或取消记录的动作。松键晚于开判则不计松键时长。"
                    "按键关联不跨切场、暂停、录制中断。一次动作最多计一次掉血，含场外试刀和多目标攻击，"
                    "未记掉血可能因为没有敌人、免伤或记录不全。两种电锯按起招列出，逐轮命中见电锯分段统计。"]
            if self.gaps:
                out += ["", "相邻两刀首次开判之间的物理间隔如下。", "",
                        *["- {}　{}".format(k, stats(v)) for k, v in self.gaps.items() if any(t is not None for t in v)]]
            if self.cancels["nail_release"]:
                out += ["", "收刀取消 {} 次，其中 {} 次同帧记录到玩家实际掉血。".format(
                    self.cancels["nail_release"], self.cancels["收刀同帧实际受伤"])]
        if self.dive_hits:
            out += ["", "#### 坠地攻击的首次扣血" if self.dive_parts else "#### 下落和落地的首次扣血", ""]
            for label, d in self.dive_hits.items():
                opening = f"起跳时先命中 {d['Leap']} 次，" if d['Leap'] else ""
                duplicate = "同一血量池同一段重复扣血" if d["multi"] else "同一招同一血量池重复扣血"
                out.append(f"- {label}共开判 {d['observed']} 次，{opening}下落中先命中 {d['Stab']} 次，"
                           f"落地才命中 {d['Impact']} 次，未记到扣血 {d['miss']} 次，"
                           f"{duplicate} {d['repeat']} 次。")
            out += ["", "每招按第一次扣血归类。仅统计开启伤害记录的动作，多目标不会增加命中次数。"]
        if self.dive_parts:
            out += ["", "#### 坠地攻击分段命中", "",
                    "| 起手方式 | " + " | ".join(DIVE_PARTS.values()) + " |",
                    "|---|---:|---:|---:|---:|"]
            for route, c in self.dive_parts.items():
                out.append("| " + route + " | " + " | ".join(
                    rate(c[part], c[part[0]]) for part in DIVE_PARTS) + " |")
            out += ["", "每格为该段造成扣血的招数 / 对应阶段开判的招数。下落两击都以下落开判为分母，"
                    "第二击需要持续接触。横线表示未开判或缺少记录。同一目标在不同段扣血属于正常命中。"]
        if self.fourth:
            out += ["", "#### 第三刀后接第四刀", "",
                    "| 第三刀最后一次掉血至横扫开判（毫秒） | 横扫次数 | 任意目标掉血 | 同一目标掉血 |",
                    "|---|---:|---:|---:|"]
            for k in ("不足 200", "至少 200", "无可比记录"):
                if k in self.fourth:
                    d = self.fourth[k]
                    out.append("| {} | {} | {} | {} |".format(k, d["n"], rate(d["any"], d["n"]),
                               rate(d["same"], d["n"]) if k != "无可比记录" else "—"))
            out += ["", "以落地横扫开判时刻分组，掉血包含此前下落中的命中。200 毫秒是排查受击保护的参考线，实际保护时间因敌人和动作而异。"]
            if self.fourth_examples:
                out += ["", "短间隔且未记掉血的按键样本有 " + "、".join(self.fourth_examples) + "。"]
        recovery = self.times.get("第四刀", {}).get("recovery")
        if recovery:
            out += ["", "第四刀落地至完整恢复用时 {}。".format(stats(recovery))]
        if self.fourth_locks:
            out += ["", self.fourth_lock_note()]
        if self.touches:
            out += ["", "#### 触碰与伤害分开核对", "",
                    "| 动作 | 有接触的轮次 | 观测到掉血 | 有规避计时且本轮未记掉血 | 全部规避回调的剩余时间 |",
                    "|---|---:|---:|---:|---|"]
            for group, rounds in self.touches.items():
                hit = sum("loss" in v for v in rounds.values())
                missed = sum("evade" in v and "loss" not in v for v in rounds.values())
                out.append("| {} | {} | {} | {} | {} |".format(group, len(rounds), hit, missed,
                                                                 stats(self.touch_delays[group])))
            out += ["", "同一轮多次碰撞只算一轮。规避余量按所有带规避标记的回调统计，包含随后打中其他目标的轮次。"
                    "血量重置、无变化与对象消失均不能确认掉血。"]
        if self.dash_observed or self.reversals:
            out += ["", "#### 冲刺与转向"]
            if self.dash_observed:
                out += ["", "关联到按键的冲刺回调 {} 次，已先松键 {} 次。按下到首次观测冲刺 {}，该次采样速度 {}。".format(
                    self.dash_observed, self.dash_released, stats(self.dashes), stats(self.dash_speed, 2)),
                    "只查按下后 150 毫秒内带 dashing 的首个采样，采样间隔会计入等待时间。"]
            if self.reversals:
                out += ["", "| 反向输入时的状态 | 200 毫秒内转向 / 反向输入 | 速度转向用时 |",
                        "|---|---:|---|"]
                for k, n in self.reversals.items():
                    out.append("| {} | {} | {} |".format(k, rate(len(self.turned[k]), n), stats(self.turned[k])))
                out += ["", "要求输入方向和当前水平速度相反。以首次顺向速度超过 0.5 为转向。改键、状态变化或采样间隔超过 65 毫秒时停止追踪。"]
        if self.motion:
            out += ["", "#### 运动指令与执行", "",
                    "| 阶段 | 施加速度 | 与指令速度之差 | 步前至施加速度之差 | 输入与施加速度夹角（度） | 水平受限 |",
                    "|---|---|---|---|---|---:|"]
            for stage, data in self.motion.items():
                out.append("| {} | {} | {} | {} | {} | {} |".format(clean(stage), stats(data["speed"], 2),
                           stats(data["error"], 2), stats(data["delta"], 2), stats(data["angle"]),
                           rate(sum(data["blocked"]), len(data["blocked"]))))
            out += ["", "速度单位为世界单位每秒。统计施加给角色的速度，未测量碰撞后的实际位移。"
                    "速度差以向量差的长度计算，包含重力和主动制动，方向夹角也可能受索敌、避险和蹬墙影响。"]
        suggestions = []
        if self.short:
            suggestions.append("未蓄满松开 {} 次。按蓄力计时器距蓄满还差 {} 毫秒。假设提前容错为 30、40、50、60 毫秒，"
                               "这些未蓄满样本中分别有 {} 次达到对应释放门槛。其余原生条件仍须满足。".format(
                                   len(self.short), stats(self.short), "、".join(
                                       str(sum(v <= gate for v in self.short)) for gate in (30, 40, 50, 60))))
        near, far = self.fourth.get("不足 200", {}), self.fourth.get("至少 200", {})
        if min(near.get("n", 0), far.get("n", 0)) >= 5 and near["same"]/near["n"] + .15 < far["same"]/far["n"]:
            suggestions.append("短间隔的第四刀同目标掉血比例低至少 15 个百分点。优先检查横扫开判时是否仍有受击保护，再核对目标位置。")
        near_locks = sum(self.fourth_lock_bins())
        if near_locks >= 3:
            suggestions.append(f"{near_locks} 次 J 落在收招前 80 毫秒内。若仍感到卡手，优先比较第四刀收招时间，保持下冲和后摇不缓存攻击。")
        if suggestions:
            out += ["", "#### 下一轮可核对的参数", "", *["- " + s for s in suggestions],
                    "", "这些数值用于复盘，未改写游戏设置。少于 5 个样本只列现象，不能根据单局判断改动效果。"]
        return (["", "### 手感复盘", "", "本节时长均用游戏物理时钟，单位为毫秒，数值按中位数 / 第 95 百分位 / 最大值（样本数）列出。"] + out) if out else []



class ArtQueues:
    """Join queued I inputs to their own terminal records, across file parts."""
    SWING = ("Cut1A", "Cut1B", "Cut2A", "Cut2B")
    OTHER = ("Rise", "Frenzy", "Impact", "DodgeBack")

    def __init__(self):
        self.pending = {}
        self.lead, self.frozen, self.preserved = Counter(), Counter(), Counter()
        self.lead_ms, self.frozen_ms, self.native_ms = [], [], []
        self.settle, self.settle_ms = Counter(), []
        self.lead_groups, self.lead_group_ms = defaultdict(Counter), defaultdict(list)
        self.current_blade = None
        self.native_open = 0

    def observe(self, r, event, action, key, why, separate_swings=False):
        if event == "parry_buffer" and action == "Parry" and why in ("press", "bridge", "defer"):
            # These events carry the returning strike's ID. The physical press
            # is extra.key, and is a repeat attempt, not a native art's tail.
            repeat = extra(r).get("key")
            if self.pending.get(repeat, (None,))[0] == "native":
                del self.pending[repeat]
            return
        if event == "press":
            self.pending.pop(key, None)
            return
        kind = None
        if event == "route" and action == "art":
            if why == "guard_lead":
                kind = "lead"
            elif why == "guard_settle":
                kind = "settle"
            elif why == "parry_buffer":
                kind = "native"
        elif event == "air_plunge" and action == "Third" and why == "preserved":
            kind = "preserved"
        elif event == "air_plunge" and action == "Third" and why == "queued":
            scale = valid(r.get("scale"))
            if scale is not None and scale < .01:
                kind = "frozen"
        if kind:
            # route to_plunge and air_plunge describe the same command.
            # Missing IDs can contribute a request, never a matched result.
            group = None
            if kind == "lead":
                stage = r.get("stage")
                group = ("前两刀" if stage in self.SWING else
                         "其余招式" if stage in self.OTHER else "阶段不明")
            if key not in ("", "0", None):
                if key in self.pending:
                    return
                self.pending[key] = (kind, num(r.get("play_ms")), num(r["ms"]), group)
            if kind == "lead":
                self.lead_groups[group]["queued"] += 1
            if kind in ("lead", "settle"):
                self.current_blade = key
            if kind != "native":
                getattr(self, kind)["queued"] += 1
            return
        if key not in self.pending:
            return
        kind, play, wall, group = self.pending[key]
        if kind in ("frozen", "preserved"):
            opened = ((event, action, why) == ("accept", "art", "AirPlunge") or
                      (event, action, why) == ("begin", "Plunge", "air_plunge"))
            cancelled = (event, action, why) == ("lost", "art", "drop_cancel")
        else:
            opened = ((event, action, why) == ("accept", "art", "Parry") or
                      ((event, action, why) == ("parry_i", "Parry", "open") and
                       extra(r).get("cycle", "1") == "1"))
            cancelled = (event, action, why) == ("lost", "art", "guard_cancel")
            # An I edge in early recovery replaces the blade-on request.
            # Its old ID can still get a late guard_cancel, never an open.
            if (opened and kind in ("lead", "settle") and (separate_swings or self.settle)
                    and key != self.current_blade):
                return
        if not (opened or cancelled):
            return
        del self.pending[key]  # accept and open/begin can both occur.
        if kind == "native":
            if opened:
                self.native_open += 1
                self.native_ms.append(elapsed(play, num(r.get("play_ms"))))
            return
        counts = getattr(self, kind)
        result = "opened" if opened else "lost"
        counts[result] += 1
        if kind == "lead":
            self.lead_groups[group][result] += 1
            if opened:
                wait = elapsed(play, num(r.get("play_ms")))
                self.lead_ms.append(wait)
                self.lead_group_ms[group].append(wait)
        elif opened and kind == "settle":
            self.settle_ms.append(elapsed(play, num(r.get("play_ms"))))
        elif opened and kind == "frozen":
            # play_ms stands still during hitstop. Include the actual wait.
            self.frozen_ms.append(elapsed(wall, num(r["ms"])))

    @staticmethod
    def summary(c, label, result):
        unknown = c["queued"] - c["opened"] - c["lost"]
        return (f"{label} {c['queued']} 次，{result} {c['opened']} 次，"
                f"明确未消费 {c['lost']} 次，结果未记录 {unknown} 次。")


JOIN_GROUPS = {
    "起步与转身": {"IdleRun": "站立起跑", "ShortRun": "短起步", "TurnRun": "转身起跑"},
    "普通落地": {"LandIdle": "落地站稳", "LandRun": "落地续跑", "LandWalk": "落地慢走"},
    "空斩落地": {"AirCutIdle": "空斩落地站稳", "AirCutRun": "空斩落地续跑"},
    "收势续跑": {"DashRun": "冲刺续跑", "SlashRun": "挥刀续跑"},
}
JOIN_NAMES = {name for group in JOIN_GROUPS.values() for name in group}
COUNTER_J = {"route": "候选按键", "cross": "跨过收刀", "resume": "恢复控制后转交",
             "begin": "转交后同编号实际起招", "outside": "未跨过收刀窗口",
             "cancel": "取消", "timeout": "超时"}


def join_event(r):
    event, action, why = r["event"], r["action"], r.get("reason")
    if event == "motion_transition" and why == "start" and action in JOIN_NAMES:
        return "motion"
    if action == "attack" and r.get("id") not in (None, "", "0"):
        if event == "route" and why == "parry_j":
            return "route"
        if event == "parry_j" and why in ("cross", "resume", "outside", "timeout", "cancel"):
            return why


class Session:
    def __init__(self):
        self.encounter = Encounter()
        self.handling = HandlingMetrics()
        self.errors = Counter()
        self.inputs = {}
        self.routes = defaultdict(Counter)
        self.declined = Counter()
        self.cancel = Counter()
        self.lost = Counter()
        self.hurts = 0
        self.starts = Counter()
        self.linked_starts = Counter()
        self.wall = defaultdict(list)
        self.first = defaultdict(list)
        self.windows = defaultdict(list)
        self.after = defaultdict(list)
        self.move = None
        self.stage = None
        self.transitions = defaultdict(list)
        self.responsive = None
        self.charges = defaultdict(list)
        self.charge_ids = defaultdict(set)
        self.grace_fired = 0
        self.release_grace_ms = 40
        self.version = "未记录"
        self.header = {}
        self.air_inputs, self.air_starts, self.cyclone_motion = Counter(), 0, Counter()
        self.cyclone_stages, self.cyclone_damage, self.cyclone_cycles = Counter(), Counter(), Counter()
        self.cyclone_limit = 2250  # Legacy logs with no session header or limitMs.
        self.cyclone_full = defaultdict(list)
        self.air_keys, self.directional_i, self.stationary_starts = set(), Counter(), 0
        self.stationary_rounds, self.stationary_damage = set(), set()
        self.art_limits = Counter()
        self.art_queues = ArtQueues()
        self.guard_grace_ms, self.guard_lead_ms, self.guard_swing_lead_ms = 60, None, None
        self.saw_pending, self.saw_buffer = set(), Counter()
        self.dive_pending, self.dive_starts, self.dive_impacts = {}, Counter(), Counter()
        self.dive_waits, self.early_drops = defaultdict(list), 0
        self.direction_scene = self.direction_move = None
        self.third_open, self.third_hits = Counter(), Counter()
        self.third_targets = defaultdict(set)
        self.third_modes = Counter()
        self.step_modes = defaultdict(Counter)
        self.third_measured = Counter()
        self.third_inside = Counter()
        self.drop_lock = 0
        self.spin_requests, self.spin_started, self.clashes = Counter(), set(), Counter()
        self.clash_links, self.clash_wait, self.clash_guard = Counter(), [], []
        self.clash_windows, self.clash_normal = [], Counter()
        self.parry_i, self.parry_catch_ms = Counter(), []
        self.motion_starts, self.counter_j = Counter(), Counter()
        self.guard_routes, self.guard_skipped, self.guard_fx = Counter(), Counter(), Counter()
        self.guard_gaps = []
        self.guard_chains, self.guard_wait, self.guard_duration = Counter(), [], []
        self.guard_losses = Counter()
        self.guard_longest = 0
        self.guard_buffer, self.guard_armed_ms, self.guard_shield_ms = Counter(), [], []
        self.guard_defer_ms = []
        self.guard_chases, self.chase_stops, self.chase_skips = Counter(), Counter(), Counter()
        self.chase_ms, self.chase_x, self.chase_y = [], [], []
        self.counter_swings = defaultdict(dict)
        self.guard_locks = Counter()
        self.room_number = 0
        self.chase_enabled = False
        self.pulses = defaultdict(Counter)
        self.saw_speed = []
        self.courses, self.flight_angles = Counter(), Counter()
        self.exit_pair, self.exit_samples = None, Counter()
        self.exit_gaps, self.exit_lengths, self.exit_speeds = [], [], []
        self.kick_leg = False
        self.wall_events = Counter()
        self.grip_types, self.grip_skips, self.resumes = Counter(), Counter(), Counter()
        self.surface_events = Counter()
        self.sloped_grips, self.surface_skips = Counter(), Counter()
        self.rage_ms = self.first_ms = None
        self.rage = []
        self.guards = defaultdict(list)
        self.aim_changes, self.brakes = Counter(), Counter()
        self.extended = 0
        self.samples = self.reverse = self.resist = 0
        self.opposed = Counter()
        self.last_reverse = None
        self.longest = 0
        self.perf = Counter()
        self.spikes = 0
        self.dropped = 0
        self.marks, self.events = [], []
        self.displays, self.kicks = [], Counter()
        self.gestures, self.gesture_blocks, self.gesture_sources, self.prone = (Counter() for _ in range(4))
        self.survived, self.pulse_gap = {}, {}
        self.third_context, self.second_hit_time = {}, {}
        self.push_counts, self.push_end = Counter(), Counter()
        self.push_travel = defaultdict(list)
        self.push_modes, self.push_gains = set(), set()
        self.open_beats, self.beat_ids = defaultdict(set), defaultdict(lambda: defaultdict(set))
        self.hit_beats = set()
        self.flight_number, self.flight_id, self.flight_rounds = 0, None, set()
        self.fourth_waits = []
        self.second_ms = None

    def join_reports(self):
        if self.motion_starts:
            lines = []
            for group, names in JOIN_GROUPS.items():
                parts = [f"{label} {self.motion_starts[k]} 次" for k, label in names.items()
                         if self.motion_starts[k]]
                if parts:
                    lines.append(f"{group}共 {sum(self.motion_starts[k] for k in names)} 次，" + "、".join(parts) + "。")
            yield "动作过渡实际开始次数", lines
        if self.counter_j:
            yield "弹反反击收刀接 J", [
                "，".join(f"{label} {self.counter_j[k]} 次" for k, label in COUNTER_J.items()) + "。",
                "按同房间的 J 编号逐阶段去重。起招只计转交后记录到 begin 的按键，单独的 accept 不算。"]

    def read(self, files):
        pending_grace = set()
        counter_inputs = defaultdict(set)
        spin_limit = None
        guard_start = None
        guard_hit = False
        damage_enabled = True
        for r in rows(files, self.errors):
            event, action, key = r["event"], r["action"], r["id"]
            why = r.get("reason") or "未知"
            now = num(r["ms"])
            self.encounter.observe(r, now, self.events)
            self.handling.observe(r, now)
            if (event in ("scene", "session", "stop", "overflow") or
                    self.direction_scene != r.get("scene")):
                self.room_number += 1
                self.direction_scene = r.get("scene")
                self.direction_move = None
                self.flight_id = None
                self.saw_pending.clear()
                self.dive_pending.clear()
                self.art_queues.pending.clear()
                self.art_queues.current_blade = None
                counter_inputs.clear()
                spin_limit = None
                guard_start = None
            if event in ("motion_transition", "route", "parry_j", "begin"):
                step = join_event(r)
                if step == "motion":
                    self.motion_starts[action] += 1
                else:
                    seen = counter_inputs.get(key)
                    if event == "begin" and why != "resume" and action and seen and "resume" in seen:
                        step = "begin"
                    if step and (not seen or not seen.intersection(("begin", "outside", "timeout", "cancel"))):
                        seen = counter_inputs[key]
                        if step not in seen:
                            seen.add(step)
                            self.counter_j[step] += 1
            if event == "options":
                damage_enabled = extra(r).get("damage", "true").lower() not in ("false", "0")
                if not damage_enabled:
                    guard_start = None
            if event == "session":
                damage_enabled = True
                fields = extra(r)
                self.header, self.version = fields, r.get("reason") or "未记录"
                version = combat_revision(self.version, fields)
                self.cyclone_limit = 1250 if version >= (2, 38) else 2250
                self.chase_enabled = version >= (2, 42)
                self.guard_grace_ms = valid(fields.get("guardGraceMs"))
                if self.guard_grace_ms is None:
                    self.guard_grace_ms = 180 if version >= (2, 67, 2) else 100 if version >= (2, 66) else 60
                self.guard_lead_ms = valid(fields.get("guardLeadMs"))
                self.guard_swing_lead_ms = valid(fields.get("guardSwingLeadMs"))
                if self.guard_swing_lead_ms is None and version >= (2, 67):
                    self.guard_swing_lead_ms = 120
                if self.guard_lead_ms is None and (version >= (2, 66) or self.guard_swing_lead_ms is not None):
                    self.guard_lead_ms = 60
                grace = valid(fields.get("releaseGraceMs"))
                if grace is None:
                    grace = 50 if version >= (2, 33) else 40
                self.release_grace_ms = grace
                self.responsive = fields.get("responsive") == "True"
                self.rage_ms = valid(fields.get("rageMs"))
                self.first_ms = valid(fields.get("firstMs"))
                self.second_ms = valid(fields.get("secondMs"))
                if self.second_ms is None:
                    self.second_ms = {"2.31.0": 140, "2.31.1": 160, "2.32.0": 160}.get(why)
                directional = fields.get("directionalI", "True" if version >= (2, 72, 3) else "False")
                self.air_keys.add("I" if directional == "True" else "R")
                self.push_modes.add(fields.get("pushTravel"))
                gain = valid(fields.get("knockback"))
                if gain is not None:
                    self.push_gains.add(gain)
            if event in ("overflow", "stop") and (r.get("extra") or "").startswith("dropped="):
                self.dropped = max(self.dropped, int(num(r["extra"].split("=", 1)[1]) or 0))
            if event == "knockback":
                values = extra(r)
                self.push_counts[why] += 1
                if "locked" in r.get("flags", "").split("|") and why == "assist":
                    self.push_counts["art_lock"] += 1
                if values.get("beat") in ("1", "2") and (valid(values.get("defer")) or 0) > 0:
                    self.push_counts["deferred"] += 1
                if (valid(values.get("return")) or 0) > 0:
                    self.push_counts["transfer"] += 1
            if event == "knockback_end":
                values = extra(r)
                self.push_end[why] += 1
                distance = valid(values.get("moved"))
                if distance is not None:
                    self.push_travel[values.get("beat", "0")].append(distance)
            if event == "gesture":
                if action == "Challenge":
                    self.gestures[why] += 1
                    if why == "blocked":
                        self.gesture_blocks[extra(r).get("source", "unknown")] += 1
                    elif why == "request":
                        self.gesture_sources[extra(r).get("source", "unknown")] += 1
                elif why == "draw":
                    self.prone[action] += 1
            if event == "display":
                self.displays.append((r.get("scene", ""), r.get("frame", ""), why, extra(r)))
            if event == "rage_course" and action == "Rage":
                self.courses[why] += 1
                if why=="away":
                    self.exit_pair = {"id":key, "step":num(r.get("step"))}
                    gap = valid(extra(r).get("gap"))
                    if gap is not None:
                        self.exit_gaps.append(gap)
                elif self.exit_pair is not None:
                    if why in ("aim","rejoin"):
                        self.exit_pair["return"] = True
                    else:
                        self.exit_pair = None
            if event in ("scene", "session", "stop", "begin", "cancel", "end", "stage"):
                self.kick_leg = False
                if event != "stage" or r.get("stage") != "Fly":
                    self.exit_pair = None
            if event in ("rage_leave", "rage_depart") and action == "Rage":
                self.kick_leg = True
            if event == "rage_depart" and action == "Rage":
                axes = [num(r.get(k)) for k in ("axis_x", "axis_y", "target_dx", "vx")]
                if None not in axes:
                    x, y, target, vx = axes
                    if x*x+y*y <= .35**2 and target:
                        self.kicks["neutral"] += 1
                        self.kicks["opposite"] += int(vx*target < 0)
            if event == "mark":
                self.marks.append((now, key))
            if event in ("scene", "stop", "session"):
                pending_grace.clear()
            if action == "Rage" and event in ("rage_wall", "rage_leave"):
                self.wall_events[event, why] += 1
                if event == "rage_wall":
                    kind = extra(r).get("kind")
                    if kind:
                        self.grip_types[kind] += 1
            if action == "Rage" and event == "rage_wall_skip":
                self.grip_skips[why] += 1
            if action == "Rage" and event == "rage_resume":
                self.resumes[why] += 1
            if action == "Rage" and event in ("rage_surface", "rage_depart"):
                self.surface_events[event, why] += 1
            if action == "Rage" and event in ("rage_surface", "rage_wall") and extra(r).get("tilt") == "1":
                self.sloped_grips[why] += 1
            if action == "Rage" and event == "rage_surface_skip":
                self.surface_skips[why] += 1
            if event == "begin":
                self.flight_id = None
                if action == "Rage" and why == "phase2" and key not in ("", None):
                    # Holding J across an interruption can legitimately resume with id 0.
                    self.flight_number += 1
                    self.flight_id = key
            elif event in ("end", "cancel") and key == self.flight_id:
                self.flight_id = None
            if (event == "rage_pulse" and action == "Rage") or event == "damage_out":
                self.observe_pulse(r)
            if event == "fourth_timing" and why == "open":
                wait = num(extra(r).get("waitMs"))
                if wait is not None and wait >= 0:
                    self.fourth_waits.append(wait)
            if event == "route" and action == "art" and why in ("recovery", "saw_cooldown"):
                # Native recovery may set no_input even when the mod handles I itself.
                self.art_limits[why] += 1
            if event in ("press", "route", "air_plunge", "accept", "lost", "begin", "parry_i", "parry_buffer"):
                self.art_queues.observe(r, event, action, key, why, self.guard_swing_lead_ms is not None)
            if event in ("directional_i", "saw_buffer", "plunge_early", "lost", "begin", "stage", "end", "cancel"):
                self.observe_directional(r, event, action, key, why)
            if event == "air_plunge" and why == "queued":
                self.air_inputs[action] += 1
            if event == "begin" and action == "Plunge" and why == "air_plunge":
                self.air_starts += 1
            if event == "cyclone_stage" and action == "Cyclone":
                self.cyclone_stages[why] += 1
                v = extra(r)
                if why == "start":
                    spin_limit = None
                if v.get("tier") == "3":
                    # The second tap may select tier 3 before the first 750 ms.
                    # Its limit identifies the schedule, even for a cancelled spin.
                    limit = valid(v.get("limitMs"))
                    if limit in (1250, 2250):
                        spin_limit = limit
                    target = spin_limit or self.cyclone_limit
                    full = self.cyclone_full[target]
                    duration = valid(v.get("elapsedMs"))
                    if why == "end" and duration is not None and duration >= target:
                        full.append(duration)
                if why in ("end", "cancel"):
                    spin_limit = None
            if event == "damage_out":
                v = extra(r)
                loss = valid(v.get("loss"))
                if v.get("source") in ("Hit L", "Hit R") and loss:
                    self.cyclone_damage["hits"] += 1
                    self.cyclone_damage["loss"] += loss
                    if v.get("cycloneCycle") in ("1", "2", "3"):
                        self.cyclone_cycles[v["cycloneCycle"]] += 1
            if event == "cyclone_motion":
                self.cyclone_motion[why] += 1
            if action == "Parry" and event == "parry_buffer":
                self.guard_buffer[why] += 1
                if why in ("armed", "shield", "defer"):
                    ms = valid(extra(r).get("ms"))
                    if ms is not None:
                        series = {"armed": self.guard_armed_ms, "shield": self.guard_shield_ms,
                                  "defer": self.guard_defer_ms}
                        series[why].append(ms)
            if action == "Parry" and event == "parry_lock":
                reason = {"visible":"补锁可见敌人", "owner":"锁定攻击者", "melee":"近身可达",
                          "empty":"未发现目标", "hidden":"攻击者无可见受击框", "ambiguous":"多个候选",
                          "expired":"原目标失效"}.get(why, "其他")
                self.guard_locks[reason] += 1
            if action == "Parry" and (event == "parry_chase" or
                                      (event == "parry_i" and why in ("release", "hit"))):
                self.observe_counter(r, event, key, why)
            # The guard clock is scaled game time. Callback counts, shield
            # effects and recoil are not evidence that HP actually changed.
            if guard_start is not None and event == "damage_in":
                play = valid(r.get("play_ms"))
                loss = valid(extra(r).get("loss"))
                if play is not None:
                    if not guard_start <= play < guard_start + self.guard_grace_ms:
                        guard_start = None
                    elif loss:
                        self.guard_losses["affected"] += int(not guard_hit)
                        self.guard_losses["hits"] += 1
                        self.guard_losses["loss"] += loss
                        guard_hit = True
            if event == "parry_chain" and action == "Parry":
                fields = extra(r)
                self.guard_chains[why] += 1
                ms = valid(fields.get("ms"))
                if why == "abort":
                    guard_start = None
                if why == "finish":
                    # Older logs may not report the protection duration. Keep
                    # their estimated settings separate from measured windows.
                    guard_start = None
                    if damage_enabled and valid(self.header.get("guardGraceMs")):
                        guard_start = valid(r.get("play_ms"))
                        if guard_start is not None:
                            self.guard_losses["windows"] += 1
                            guard_hit = False
                    if ms is not None:
                        self.guard_duration.append(ms)
                    self.guard_chains["absorbed"] += int(valid(fields.get("callbacks")) or 0)
                    if fields.get("held") == "1":
                        self.guard_chains["held"] += 1
                elif why == "repeat" and ms is not None:
                    self.guard_wait.append(ms)
            if event == "parry_contact" and action == "Parry":
                fields = extra(r)
                if why == "catch":
                    route = fields.get("via", "")
                    label = {"probe": "放大框探测", "probe_multi": "多段招式探测", "legacy": "旧版伤害框",
                             "wounder": "连击接管前", "knight": "小骑士受击", "proxy": "大黄蜂受击",
                             "forced": "强制弹反", "sender": "招式发送者"}.get(route, "其他")
                    self.guard_routes[label] += 1
                    gap = num(fields.get("gap"))
                    if gap is not None:
                        self.guard_gaps.append(gap)
                else:
                    self.guard_skipped[{"grab": "投技", "terrain": "场地", "self": "自身",
                                        "unattributed": "来源不明"}.get(why, "其他")] += 1
            if event == "parry_fx" and action == "Parry":
                fields = extra(r)
                label = "起手" if why == "open" else "成功"
                self.guard_fx[label + "音效 " + fields.get("audio", "未知")] += 1
                layers = (("flash", "起手闪光"), ("thread", "丝线"), ("armoured", "白闪")) if why == "open" else (("clash", "碰撞闪光"),)
                for k, desc in layers:
                    if fields.get(k) == "0":
                        self.guard_fx[desc + "未加载"] += 1
            if event == "parry_i" and action == "Parry":
                self.parry_i[why] += 1
                if why == "catch":
                    fields = extra(r)
                    ms = valid(fields.get("ms"))
                    cycle = int(valid(fields.get("cycle")) or 1)
                    self.guard_longest = max(self.guard_longest, cycle)
                    if cycle == 1 and ms is not None:
                        self.parry_catch_ms.append(ms)
            if event == "clash":
                self.clashes[action] += 1
                window_ms = valid(extra(r).get("guardMs"))
                if window_ms is not None:
                    self.clash_windows.append(window_ms)
            if event == "clash_link" and why in ("normal_guard", "normal_expired"):
                self.clash_normal[why] += 1
            if event == "clash_link" and why == "guard" and action in ("Second", "Third", "Plunge"):
                fields = extra(r)
                source = CLASH_MOVES.get(fields.get("from"), "未知招式")
                self.clash_links[source + "接" + CLASH_MOVES[action]] += 1
                self.clash_wait.append(valid(fields.get("waitMs")))
                self.clash_guard.append(valid(fields.get("guardMs")))
            if event == "spin_link" and why == "queued":
                self.spin_requests[action] += 1
            if event == "begin" and action == "Plunge" and why == "spin_link":
                self.spin_started.add((r.get("scene", ""), key, now))
            if event == "route" and action == "attack" and why == "plunge_lock":
                self.drop_lock += 1
            if event == "slash_space" and action in ("First", "Second"):
                self.step_modes[action][why] += 1
            if event == "third_space":
                fields = extra(r)
                beat = fields.get("beat")
                if beat == "1":
                    self.third_modes[why] += 1
                gap, reach = (valid(fields.get(k)) for k in ("gap", "reach"))
                if beat in ("1", "2", "3") and gap is not None and reach is not None and reach > 0 and gap >= 0:
                    self.third_measured[beat] += 1
                    self.third_inside[beat] += int(gap <= reach)
            if event in ("third_pulse", "damage_out"):
                fields = extra(r)
                beat = fields.get("thirdBeat")
                if beat in ("1", "2", "3"):
                    if event == "third_pulse" and why == "open":
                        self.third_open[beat] += 1
                    elif event == "damage_out" and (valid(fields.get("loss")) or 0) > 0:
                        self.third_hits[beat] += 1
                        uid = fields.get("uid")
                        if key not in ("", "0", None) and uid not in (None, "", "0"):
                            self.third_targets[r.get("scene", ""), key, uid].add(beat)
            if event == "charge" and action == "attack":
                values = extra(r)
                self.charges[why].append(tuple(valid(values.get(k)) for k in CHARGE_FIELDS))
                if key not in ("", "0"):
                    self.charge_ids[key].add(why)
                    if why == "grace":
                        pending_grace.add(key)
                    elif why in ("fired", "cancel", "press", "short", "tap"):
                        if why == "fired" and key in pending_grace:
                            self.grace_fired += 1
                        pending_grace.discard(key)
            if event == "press":
                pending_grace.discard(key)
                if key in ("", "0") or key in self.inputs:
                    self.errors["无编号或重复编号的按键"] += 1
                else:
                    self.inputs[key] = dict(action=action, press=now)
            if event in ("route", "accept", "lost", "begin") and key in self.inputs:
                item = self.inputs[key]
                if event in ("begin", "lost") or action == item["action"]:
                    if event == "route" and event not in item:
                        item["why"] = why
                        self.routes[item["action"]][why] += 1
                        if why in ("full", "busy", "ignored", "blocked"):
                            self.declined["{} {} {}".format(INPUTS.get(action, action), why,
                                                             r.get("stage") or "未知阶段")] += 1
                    if event == "lost":
                        item.setdefault("lost_why", why)
                    if event != "begin" or why != "resume":
                        item.setdefault(event, now)
            if event == "cancel":
                self.cancel[why] += 1
            elif event == "lost":
                self.lost[why] += 1
            elif event == "hurt":
                self.hurts += 1
            elif event == "sample":
                self.sample(r)
            elif event in ("pause", "resume"):
                self.last_reverse = None
            elif event == "frame_spike":
                self.spikes += 1
            elif event == "perf":
                values = dict(s.split("=", 1) for s in r.get("extra", "").split("|") if "=" in s)
                v = {k: num(values.get(k)) for k in ("frames", "span", "max", "over33", "over50")}
                if any(t is None or t < 0 for t in v.values()) or not v["span"]:
                    self.errors["无效帧率区间"] += 1
                else:
                    for k, t in v.items():
                        self.perf[k] = max(t, self.perf[k]) if k == "max" else t + self.perf[k]
            if event != "begin" and self.move and self.move.get("origin") == "phase2" and self.move["skill"] == "Rage":
                self.observe_rage(r)
            if event == "rage_brake" and self.move and key == self.move["key"]:
                self.move["windup"] = valid(extra(r).get("windupMs"))
            if event in ("begin", "blade", "stage", "end", "cancel", "scene", "stop"):
                self.combat(r)
        self.encounter.note(self.events)

    def observe_counter(self, r, event, key, why):
        fields = extra(r)
        # Held I can reuse a press ID. When a press went unrecorded, separate
        # successive contacts instead of merging all unnumbered swings.
        if key in (None, "", "0"):
            key = ("contact", self.parry_i["catch"])
        swing = self.counter_swings[self.room_number, key, fields.get("cycle", "1")]
        target = fields.get("target")
        if event == "parry_i":
            if why == "release":
                swing["released"] = True
                # 出刀可补锁。release 记 GameObject，hit 和 chase 记 HealthManager，
                # 两种 ID 不能直接比较。Unity 的有效实例编号也可能是负数。
                if target == "0":
                    swing["lock"] = "无目标"
                elif target and re.fullmatch(r"-?[1-9][0-9]*", target):
                    swing["lock"] = "有目标"
                else:
                    swing["lock"] = "目标未知"
            else:
                swing.setdefault("hits", set()).add(target)
            return
        self.chase_enabled = True
        self.guard_chases[why] += 1
        end = fields.get("end") or "未知"
        if end == "range":
            end = "超出追击范围" if why == "skip" else "已进入攻击范围"
        else:
            end = CHASE_REASONS.get(end, end)
        if why == "skip":
            swing["route"] = "受限未追击"
            self.chase_skips[end] += 1
        elif why in ("start", "stop"):
            swing["route"] = "追击"
            if target not in (None, "", "0"):
                swing["target"] = target
            if why == "stop":
                self.chase_stops[end] += 1
                for name, series in (("ms", self.chase_ms), ("dx", self.chase_x), ("dy", self.chase_y)):
                    value = valid(fields.get(name)) if name == "ms" else num(fields.get(name))
                    if value is not None:
                        series.append(abs(value))

    def counter_groups(self):
        groups = defaultdict(Counter)
        for swing in self.counter_swings.values():
            if not swing.get("released"):
                continue
            for label in ("全部", swing.get("route", "原地"), swing["lock"]):
                bucket = groups[label]
                bucket["released"] += 1
                hits = swing.get("hits", ())
                bucket["hit"] += bool(hits)
                if "target" in swing:
                    bucket["known"] += 1
                    bucket["same"] += swing["target"] in hits
        return groups

    def repeat_note(self):
        delay = valid(self.header.get("guardRepeatDelayMs"))
        window = valid(self.header.get("guardRepeatWindowMs"))
        note = ""
        if delay is not None:
            note = f"反击收刀后最早 {fmt(delay)} 毫秒可续反。"
            if window is not None:
                note += f"续反检测持续 {fmt(window)} 毫秒，到收刀后约 {fmt(delay + window)} 毫秒结束。"
            note += f"收刀后的保护持续 {fmt(self.guard_grace_ms)} 毫秒。"
        elif window is not None:
            note = f"续反检测持续 {fmt(window)} 毫秒。"
        if delay is not None or self.guard_buffer["defer"]:
            note += f"续反等待期间新按 I 预存 {self.guard_buffer['defer']} 次。"
            if self.guard_defer_ms:
                note += f"新按 I 距反击收刀的中位数为 {fmt(median(self.guard_defer_ms))} 毫秒。"
        return note

    def counter_report(self):
        out = []
        if self.guard_locks:
            out.append("反击前索敌结果为" + counts(self.guard_locks) + "。")
        if self.guard_buffer or (self.chase_enabled and self.guard_chains["finish"]):
            b = self.guard_buffer
            out.append("反击期间重按 I {} 次。收刀前 100 毫秒内预存成功 {} 次，靠长按保留续反机会 {} 次，短按过早失效 {} 次。".format(
                b["press"], b["armed"], b["hold"], b["expired"]))
            if b["bridge"]:
                out.append(f"收刀后等待恢复控制时另接住 {b['bridge']} 次输入。")
            if self.guard_armed_ms:
                out.append("预存成功时，最后一次按下 I 距收刀的中位数为 {} 毫秒。".format(fmt(median(self.guard_armed_ms))))
            out.append("实际续反中，预存触发 {} 次，长按触发 {} 次。另有 {} 次等到窗口结束仍未接到攻击。".format(
                b["use_tap"], b["use_hold"], b["timeout"]))
            note = "收刀后 {} 毫秒保护生效 {} 次，同一刀只计首次拦截。".format(fmt(self.guard_grace_ms), b["shield"])
            if self.guard_shield_ms:
                note += "首次拦截距收刀的中位数为 {} 毫秒。".format(fmt(median(self.guard_shield_ms)))
            out.append(note)
        losses = self.guard_losses
        if losses["windows"]:
            out.append("按游戏时间统计，{} 次正常收刀中有 {} 次在 {} 毫秒保护期内记录到玩家实际扣血，共 {} 笔，损失 {} 点血量。".format(
                losses["windows"], losses["affected"], fmt(self.guard_grace_ms), losses["hits"], fmt(losses["loss"])))
        if self.guard_chases:
            out.append("开始追击 {} 次，记录到停止 {} 次，跳过追击 {} 次。".format(
                self.guard_chases["start"], self.guard_chases["stop"], self.guard_chases["skip"]))
            if self.chase_ms:
                out.append("追击用时中位数为 {} 毫秒，水平和竖直净位移的绝对值中位数分别为 {} 和 {} 个游戏单位。".format(
                    fmt(median(self.chase_ms)), fmt(median(self.chase_x)) if self.chase_x else "—",
                    fmt(median(self.chase_y)) if self.chase_y else "—"))
            if self.chase_stops:
                out.append("追击停止原因包括" + counts(self.chase_stops) + "。")
            if self.chase_skips:
                out.append("跳过追击的原因包括" + counts(self.chase_skips) + "。")
        groups = self.counter_groups()
        if groups:
            out += ["", "| 反击出刀时 | 出刀 | 命中任一目标 | 命中率 |",
                    "|---|---:|---:|---:|"]
            for label in COUNTER_TARGETS:
                c = groups.get(label, Counter())
                rate = "{:.1%}".format(c["hit"] / c["released"]) if c["released"] else "—"
                out.append("| {} | {} | {} | {} |".format(label, c["released"], c["hit"], rate))
            out += ["", "按出刀时记录的目标编号分组，仅明确为 0 时计为无目标，缺失或无效记为未知。"
                    "一刀发出至少一次大斩伤害请求即计命中，不能据此确认命中了锁定对象或实际扣血。"
                    "未挡到攻击的架势不计入反击出刀。"]
        if groups and self.chase_enabled:
            out += ["", "| 反击方式 | 出刀 | 命中任一目标 | 命中率 | 命中追击目标 / 目标已知 |",
                    "|---|---:|---:|---:|---:|"]
            for label in ("追击", "受限未追击", "原地", "全部"):
                c = groups.get(label)
                if c:
                    same = "{}/{}".format(c["same"], c["known"]) if c["known"] else "—"
                    out.append("| {} | {} | {} | {:.1f}% | {} |".format(
                        label, c["released"], c["hit"], 100 * c["hit"] / c["released"], same))
            out += ["", "同一次进房、格挡编号和连反段数按一刀计算。原地指没有追击记录的反击。"]
        return out

    def charge_report(self):
        if not self.charges:
            return []
        reasons = self.charge_ids.values()
        out = ["", "### 常态蓄力", "",
               "原生剑技确认触发 {} 次。只统计 fired 事件，即原生 CanNailArt 返回 true。"
               "蓄满和松开分别记录，触发也不能证明命中。".format(len(self.charges.get("fired", ()))),
               "", "| 阶段 | 记录条数 | 已按住（ms） | 所需时间（ms） | 蓄力计时（ms） |",
               "|---|---:|---|---|---|"]
        for why in dict.fromkeys([*CHARGE_REASONS, *self.charges]):
            group = self.charges.get(why)
            if group:
                title = CHARGE_REASONS.get(why, "其他")
                out.append("| {} {} | {} | {} |".format(
                    title, clean(why), len(group), " | ".join(stats(values) for values in zip(*group))))
        if "grace" in self.charges:
            out += ["", "{} 毫秒松键容错记录 {} 条，其中 {} 条随后有同编号的原生触发记录。"
                    "容错触发已包含在 fired 总数中。".format(fmt(self.release_grace_ms), len(self.charges["grace"]), self.grace_fired)]
        out += ["", "本表按游戏时间计。未经过按键判定的原生触发，按住时长可能取自蓄力计时。",
                "", "一次按键可产生多条记录。按有效编号统计，蓄满后未见触发 {} 组，"
                "松开后未见触发 {} 组，两者可能重叠。缺少后续记录时无法确定结果。".format(
                    sum("ready" in s and "fired" not in s for s in reasons),
                    sum("release" in s and "fired" not in s for s in reasons))]
        return out

    def observe_directional(self, r, event, action, key, why):
        # 按键可能在前一招尚未收刀时入队。收刀不清空排队，切场时清空。
        valid_id = key not in ("", "0", None)
        if event == "directional_i" and action == "art":
            self.air_keys.add("I")
            self.directional_i[why] += 1
            if valid_id and why in ("plunge_second", "plunge_sweep"):
                self.dive_pending[key] = (why, num(r.get("play_ms")))
        elif event == "saw_buffer" and action == "art" and why == "queued":
            self.saw_buffer["queued"] += 1
            if valid_id:
                self.saw_pending.add(key)
        elif event == "lost" and action == "art":
            self.dive_pending.pop(key, None)
            if key in self.saw_pending:
                self.saw_pending.remove(key)
                self.saw_buffer["lost"] += 1
        elif event == "plunge_early":
            self.early_drops += 1
        elif event == "begin":
            self.direction_move = None
            if action == "Rage" and why == "stationary":
                self.air_keys.add("I")
                self.stationary_starts += 1
                if key not in ("", None):
                    self.direction_move = (key, why)
                if key in self.saw_pending:
                    self.saw_pending.remove(key)
                    self.saw_buffer["begun"] += 1
            elif action == "Plunge" and why in ("plunge_second", "plunge_sweep"):
                self.dive_starts[why] += 1
                if valid_id:
                    self.direction_move = (key, why)
                intent, pressed = self.dive_pending.pop(key, (None, None))
                if intent == why:
                    self.dive_waits[why].append(elapsed(pressed, num(r.get("play_ms"))))
        elif self.direction_move and self.direction_move[0] == key:
            if event in ("end", "cancel"):
                self.direction_move = None
            elif event == "stage" and (action == "Impact" or r.get("stage") == "Impact"):
                self.dive_impacts[self.direction_move[1]] += 1
                self.direction_move = None

    def observe_pulse(self, r):
        # 分卷可能缺少起招或开判，只按日志显式标记的轮次和段号归类伤害。
        opening = r["event"] == "rage_pulse"
        if opening and r.get("reason") != "open":
            return
        values = extra(r)
        if not opening and "beat" not in values:
            return
        index = valid(values.get("round"))
        beat = valid(values.get("beat"))
        if not index or not index.is_integer() or beat not in (1, 2, 3):
            self.errors["电锯轮次或段号无效"] += 1
            return
        key = (r.get("scene", ""), r.get("id"), int(index))
        flying = self.flight_id is not None and key[1] == self.flight_id
        stationary = self.direction_move == (key[1], "stationary")
        if flying or stationary or key[1] not in ("", "0", None):
            if flying:
                key += ("phase2", self.flight_number)
                if opening:
                    self.flight_rounds.add(key)
            elif stationary:
                # 同一房间再次进入时编号可能复用，独立起招不能拼成一轮。
                key += (self.stationary_starts,)
                self.stationary_rounds.add(key)
                if not opening and (valid(values.get("loss")) or 0) > 0:
                    self.stationary_damage.add(key)
            if opening:
                self.open_beats[key].add(int(beat))
                gap, reach = valid(values.get("gap")), valid(values.get("reach"))
                if gap is not None and reach is not None:
                    self.pulse_gap[key, int(beat)] = gap - reach
                if flying and beat == 3:
                    rx, ry = (num(values.get(k)) for k in ("rimX", "rimY"))
                    x, y = (num(r.get(k)) for k in ("axis_x", "axis_y"))
                    pulling = None
                    if (None not in (rx, ry, x, y) and math.hypot(rx, ry) > .01 and
                            "attack" in r.get("held", "").split("|")):
                        pulling = (rx*x + ry*y) / math.hypot(rx, ry) < -.30
                    self.third_context[key] = (valid(r.get("fixed_ms")), pulling,
                                               values.get("secondAlive"), values.get("reacquired"))
            elif (valid(values.get("loss")) or 0) > 0:
                self.hit_beats.add((key, int(beat)))
                if values.get("uid") not in (None, "0", ""):
                    self.beat_ids[key][int(beat)].add(values["uid"])
                    if num(values.get("after")) is not None:
                        self.survived[key, int(beat), values["uid"]] = num(values["after"]) > 0
                    if flying and beat == 2:
                        self.second_hit_time[key, values["uid"]] = valid(r.get("fixed_ms"))
        counts = self.pulses[int(beat)]
        if opening:
            counts["open"] += 1
            return
        loss = valid(values.get("loss"))
        if loss is None:
            counts["unknown"] += 1
        elif loss == 0:
            counts["zero"] += 1
        else:
            counts["hits"] += 1
            counts["loss"] += loss

    def directional_report(self):
        out = []
        if self.art_limits["recovery"]:
            out += ["", "后摇期间按 W＋I 或 S＋I 未接招 {} 次。此时可单按 I 弹反。".format(self.art_limits["recovery"])]
        cooldown = self.art_limits["saw_cooldown"]
        if self.stationary_starts or self.saw_buffer or cooldown:
            full = [k for k in self.stationary_rounds if self.open_beats[k] == {1, 2, 3}]
            same = sum(bool(self.beat_ids[k][1] & self.beat_ids[k][2] & self.beat_ids[k][3]) for k in full)
            out += ["", "### W＋I 电锯斩", "",
                    "W＋I 起招 {} 次，三段均开判 {} 轮，至少一段造成伤害 {} 轮，同一目标三段全中 {} 轮。".format(
                        self.stationary_starts, len(full), len(self.stationary_damage), same)]
            for beat in (1, 2):
                targets = [(k, uid) for (k, b, uid), alive in self.survived.items()
                           if k in self.stationary_rounds and b == beat and alive
                           and {beat, beat + 1} <= self.open_beats[k]]
                if targets:
                    lost = sum(uid not in self.beat_ids[k][beat + 1] for k, uid in targets)
                    out.append("第 {} 段命中后目标存活且下一段已开判 {} 次，其中 {} 次未见同一目标再次扣血。".format(
                        beat, len(targets), lost))
            if cooldown:
                out.append(f"W＋I 因电锯冷却未起招 {cooldown} 次。")
            if self.saw_buffer:
                c = self.saw_buffer
                out.append("旧版 ↑＋I 预输入 {} 次，实际起招 {} 次，明确未消费 {} 次，结果未记录 {} 次。".format(
                    c["queued"], c["begun"], c["lost"], c["queued"] - c["begun"] - c["lost"]))
        if self.dive_starts or self.early_drops:
            out += ["", "### ↓＋I 衔接坠地", ""]
            for origin, label in (("plunge_second", "第二刀"), ("plunge_sweep", "回扫")):
                if self.dive_starts[origin]:
                    out.append("{}接坠地起招 {} 次，进入落地冲击 {} 次。输入到起招用时（游戏时间，毫秒）为 {}。".format(
                        label, self.dive_starts[origin], self.dive_impacts[origin], stats(self.dive_waits[origin])))
            if self.early_drops:
                out.append("提前坠地记录 {} 次。".format(self.early_drops))
        return out

    def saw_segments(self):
        # 只按明确起招归类。每段以实际开判为分母，取消的后续段不算空挥。
        for label, rounds in (("F7 狂暴", self.flight_rounds), ("W＋I 主动", self.stationary_rounds)):
            segments = []
            for beat in (1, 2, 3):
                opened = [k for k in rounds if beat in self.open_beats[k]]
                segments.append((sum((k, beat) in self.hit_beats for k in opened), len(opened)))
            if any(n for _, n in segments):
                yield label, segments

    def pulse_report(self):
        if not self.pulses:
            return []
        out = ["", "### 电锯分段判定", "", "以下按实际开判记录统计，包含换房前已开启的判定。", "",
               "每轮旋斩最多开启三段判定。段间空档不计入开判，分段也不增加开刀轮数。",
               "", "| 段号 | 开判次数 | 敌方掉血记录 | 合计掉血 | 零下降记录 | 变化未知记录 |",
               "|---|---:|---:|---:|---:|---:|"]
        for beat in (1, 2, 3):
            c = self.pulses[beat]
            out.append("| 第 {} 段 | {} | {} | {} | {} | {} |".format(
                beat, c["open"], c["hits"], fmt(c["loss"]), c["zero"], c["unknown"]))
        modes = dict(self.saw_segments())
        if modes:
            out += ["", "| 电锯来源 | 第一段 | 第二段 | 第三段 |", "|---|---:|---:|---:|"]
            for label, segments in modes.items():
                cells = ["{}/{}（{:.1%}）".format(h, n, h/n) if n else "—" for h, n in segments]
                out.append("| " + " | ".join([label, *cells]) + " |")
            out += ["", "按起招记录区分狂暴和主动电锯，来源不明的轮次只参加合计。"
                    "各段显示有敌人掉血的轮数 / 该段开判轮数。多目标只算一次，未开判的段不计入分母。"]
        if self.flight_rounds:
            rounds = self.flight_rounds
            hits = [h for h, _ in modes["F7 狂暴"]]
            triples = sum(bool(self.beat_ids[k][1] & self.beat_ids[k][2] & self.beat_ids[k][3]) for k in rounds)
            eligible = [(k, uid) for (k, b, uid), alive in self.survived.items()
                        if k in rounds and b == 2 and alive and {2, 3} <= self.open_beats[k]]
            continued = sum(uid in self.beat_ids[k][3] for k, uid in eligible)
            out += ["", "狂暴电锯单独统计 {} 轮，三段分别命中 {}、{}、{} 轮，同一目标三段全中 {} 轮。".format(
                len(rounds), *hits, triples)]
            if eligible:
                out.append("第二段后目标存活并已开第三段，同目标续中 {} / {}。".format(continued, len(eligible)))
                failed = [(k, uid) for k, uid in eligible if uid not in self.beat_ids[k][3]]
                for title, group in (("续中", [(k, uid) for k, uid in eligible if uid in self.beat_ids[k][3]]),
                                     ("未续中", failed)):
                    if not group:
                        continue
                    context = [self.third_context[k] for k, uid in group]
                    timing = [elapsed(self.second_hit_time.get((k, uid)), self.third_context[k][0]) for k, uid in group]
                    offsets = [self.pulse_gap[k, 3] for k, uid in group if (k, 3) in self.pulse_gap]
                    directions = [x[1] for x in context if x[1] is not None]
                    out += ["", "{} {} 组。第二段掉血到第三段开判 {} 毫秒。第三段开判时 {} 组有锁定间距，"
                            "{} 组超出刃缘，{} 组缺少间距。按住 J 且可判断方向时，向外拉动 {} / {} 组。".format(
                                title, len(group), stats(timing), len(offsets), sum(v > 0 for v in offsets),
                                len(group)-len(offsets), sum(directions), len(directions))]
                    observed = [x for x in context if x[2] in ("0", "1")]
                    if observed:
                        out.append("其中 {} 组记录过续中辅助状态，仍保有第二段目标 {} 组，借用同目标碰撞体 {} 组。".format(
                            len(observed), sum(x[2] == "1" for x in observed), sum(x[3] == "1" for x in observed)))
                out += ["", "按轮次和敌人编号分组。间距取开判时的锁定目标，换目标后可能与第二段受击对象不同。"
                        "无间距记录无法区分失锁与采样关闭。"]
        full = [k for k, beats in self.open_beats.items() if beats == {1, 2, 3}]
        if full:
            same = sum(bool(set.intersection(*(self.beat_ids[k][i] for i in (1, 2, 3)))) for k in full)
            out += ["", "三段均开启 {} 轮，确认同一目标三段全中 {} 轮（{:.1%}）。"
                    "按场景、按键编号和轮次关联，三段须有相同敌人编号且各自出现掉血记录。".format(
                        len(full), same, same / len(full))]
        for beat in (1, 2):
            eligible = [(key, uid) for (key, b, uid), alive in self.survived.items()
                        if b == beat and alive and {b, b+1} <= self.open_beats[key]]
            if not eligible:
                continue
            lost = [key for key, uid in eligible if uid not in self.beat_ids[key][beat+1]]
            gaps = [self.pulse_gap[key, beat+1] for key in lost if (key, beat+1) in self.pulse_gap]
            out += ["", "第 {} 段命中后目标仍存活且下一段已开判，同目标续中 {} / {}。".format(
                beat, len(eligible)-len(lost), len(eligible))]
            if gaps:
                out[-1] += "未续中时可查到 {} 条开判间距，其中 {} 条锁定目标在范围外。".format(
                    len(gaps), sum(g > 0 for g in gaps))
        out += ["", "只统计带轮次和段号的敌方血量变化。一次判定可能打到多个敌人，"
                "同段的掉血记录可能多于开判次数。缺少记录时无法确认是否命中。"]
        return out

    def combat(self, r):
        kind, key = r["event"], r["id"]
        game = num(r.get("play_ms"))
        if kind == "stage":
            stage, tick = r.get("stage"), num(r.get("fixed_ms"))
            if self.stage and (self.stage[0], stage) in REFERENCE:
                pair = (self.stage[0], stage)
                ref = REFERENCE[pair]
                if self.responsive is True:
                    ref = {"Draw1": 140, "Draw2": self.second_ms or 100}.get(pair[0], ref)
                    if pair[0] == "Draw2" and self.move and self.move.get("origin") == "auto":
                        ref = 100
                    if pair[0] in ("Brake", "Breathe") and self.move:
                        # 旧版响应模式只缩短快捷旋斩，2.5 起另记 F7 的前摇设置。
                        phase = ref
                        if self.rage_ms:
                            phase = self.rage_ms if pair[0] == "Brake" else 140
                        ref = {"phase2": phase, "shortcut": 140}.get(self.move.get("origin"), "方式未知")
                elif self.responsive is None and pair[0] in ("Draw1", "Draw2", "Brake", "Breathe"):
                    ref = "版本未知"
                if pair[0] == "Draw1" and self.first_ms is not None:
                    ref = fmt(self.first_ms)
                if pair[0] == "Brake" and self.move:
                    ref = self.move.pop("windup", None) or ref
                if pair[0] == "Brake" and isinstance(ref, (int, float)):
                    ref = math.ceil(ref / 20) * 20
                self.transitions[pair + (ref,)].append(elapsed(self.stage[1], tick))
            self.stage = (stage, tick)
        elif kind == "begin":
            skill = r["action"] or r.get("skill") or "未知"
            self.starts[skill] += 1
            self.move = dict(skill=skill, start=game, key=key, origin=r.get("reason"))
            if skill == "Rage" and r.get("reason") == "phase2":
                self.move.update(spins=0, edges={})
                self.rage.append(self.move)
                self.observe_rage(r)
            reason = r.get("reason") or "未知"
            if key in self.inputs and reason != "resume":
                self.move["group"] = (skill, reason)
                self.linked_starts[skill, reason] += 1
            self.last_reverse = self.stage = None
        elif kind == "blade":
            move = self.move
            if not move or move["key"] != key or not r.get("blade"):
                return
            skill = move["skill"]
            if r["blade"] != "Off":
                if "spins" in move and "opened" not in move and r["blade"] == "Spin":
                    move["spins"] += 1
                if "first" not in move:
                    move["first"] = game
                    self.first[skill].append(elapsed(move["start"], game))
                    if "group" in move:
                        latency = elapsed(self.inputs[key]["press"], num(r["ms"]))
                        if latency is not None:
                            move["latency"] = latency
                            self.wall[move["group"]].append(latency)
                move.setdefault("opened", game)  # One → Two 连续生效，只算一次。
            elif "opened" in move:
                self.windows[skill].append(elapsed(move.pop("opened"), game))
                move["off"] = game
        else:
            if kind == "end" and self.move and "off" in self.move and "opened" not in self.move:
                self.after[self.move["skill"]].append(elapsed(self.move["off"], game))
            self.move = self.stage = self.last_reverse = None

    def observe_rage(self, r):
        move, event = self.move, r["event"]
        if event in ("scene", "stop"):
            move["result"] = "切场" if event == "scene" or r.get("reason") in ("scene", "transition") else "停止"
            return
        if move["key"] != r["id"]:
            return
        if event in ("end", "cancel"):
            move["result"] = event
            if event == "cancel":
                move["interrupted"] = "{} / {}".format(r.get("stage") or "未知", r.get("reason") or "未知")
        fields = extra(r) if event in RAGE_FIELDS else {}
        action = fields.get("action") or "未知"
        if event == "rage_guard":
            self.guards[fields.get("kind") or "未知", action].append(num(fields.get("clearance")))
        if event == "rage_edge":
            # blade 负责计数，edge 补充每轮的几何信息，二者可能在同一步按任一顺序写入。
            index = valid(fields.get("round"))
            if not index or not index.is_integer() or index in move["edges"]:
                self.errors["旋斩轮次无效或重复"] += 1
                return
            gap = valid(fields.get("gap"))
            if index == 1 and gap is not None:
                move["target"] = True
            move["edges"][index] = (gap, valid(fields.get("reach")), num(fields.get("margin")),
                                    fields.get("held"))
        if event == "rage_aim":
            self.aim_changes[action] += 1
        if event == "rage_brake":
            self.brakes[fields.get("reason") or "未知"] += 1
            self.extended += fields.get("extended") == "1"
        if "first" in move:
            if event == "damage_out" and "opened" in move and (valid(extra(r).get("loss")) or 0) > 0:
                move["loss"] = True
            return
        dx, dy = num(r.get("target_dx")), num(r.get("target_dy"))
        dist = math.hypot(dx, dy) if dx is not None and dy is not None else None
        if event == "rage_brake" and dist is None:
            dist = valid(fields.get("dist"))
        if (dist is not None or (event == "enemy" and r.get("reason") == "target")
                or (event == "rage_aim" and action in ("lock", "switch"))):
            move["target"] = True
        if event == "rage_brake" or (event == "stage" and r.get("stage") == "Brake"):
            move.setdefault("brake", num(r.get("play_ms")))
            if dist is not None:
                move.setdefault("brake_dist", dist)
        if event == "blade" and r.get("blade") == "Spin":
            move["spin_dist"] = dist

    def rage_report(self):
        if not self.rage:
            return []
        known = [m for m in self.rage if m.get("result") in ("end", "cancel")]
        transitions = sum(m.get("result") == "切场" for m in self.rage)
        interrupted = Counter(m["interrupted"] for m in known if "interrupted" in m)
        out = ["", "### F7 二阶段狂暴旋斩", "",
               "起招 {} 次，有结束或取消记录 {} 次。切场 {} 次，其他停止或缺少结尾 {} 次，均从下表排除。".format(
                   len(self.rage), len(known), transitions, len(self.rage) - len(known) - transitions),
               "", "| 首次开刀前 | 起招 | 开刀 | 开刀前取消 | 起招到刹车（ms） | 刹车到开刀（ms） | 刹车时目标距离 | 开刀时目标距离 | 按下到首刀（真实 ms） |",
               "|---|---:|---:|---:|---|---|---|---|---|"]
        for target, label in ((True, "记录到锁定"), (False, "未记录锁定")):
            group = [m for m in known if bool(m.get("target")) == target]
            if group:
                out.append("| {} | {} | {} | {} | {} | {} | {} | {} | {} |".format(
                    label, len(group), sum("first" in m for m in group),
                    sum("interrupted" in m and "first" not in m for m in group),
                    stats(elapsed(m["start"], m.get("brake")) for m in group),
                    stats(elapsed(m.get("brake"), m.get("first")) for m in group),
                    stats((m.get("brake_dist") for m in group), 2), stats((m.get("spin_dist") for m in group), 2),
                    stats(m.get("latency") for m in group)))
        out += ["", "取消或中断 {}。按游戏时间统计首次刹车和开刀。目标距离按锁定偏移计算，未记录锁定不能证明漏刀。".format(
            counts(interrupted))]
        if self.encounter.damage.get("damage_out"):
            out += ["", "记录到锁定的起招中，有 {} 次在刀窗内记录到敌方掉血，可能包含其他伤害来源。".format(
                sum(bool(m.get("target") and m.get("loss")) for m in known))]
        if self.aim_changes or self.brakes:
            out += ["", "所有 F7 起招的索敌事件有 {}。刹车原因有 {}，其中延长追击 {} 次。".format(
                counts(self.aim_changes), counts(self.brakes), self.extended)]
        if known:
            distribution = Counter(m["spins"] for m in known)
            multi = [m for m in known if m["spins"] > 1]
            normal = sum(not m["spins"] and m["result"] == "end" for m in known)
            out += ["", "#### 持续飞行与连斩", "",
                    "仅统计有结束或取消记录的起招，每次起招算一组。共开刀 {} 轮，其中连续开刀的起招 {} 次。每组开刀轮数分布为 {}。".format(
                        sum(m["spins"] for m in known), len(multi),
                        "、".join("{} 轮 × {}".format(n, distribution[n]) for n in sorted(distribution))),
                    "未开刀正常结束 {} 次，开刀前取消 {} 次。{}".format(
                        normal, distribution[0] - normal, "长按攻击飞行后松键可能只完成移动。" if normal else ""),
                    "按下到首次开刀的真实时间为 {} ms。只取有关联按键且有结束或取消记录的起招，后续轮次不重复计时。".format(
                        stats(m.get("latency") for m in known))]
            if multi:
                out += ["", "连续开刀的按键编号与轮数（最多列出前 20 组）　" + "、".join(
                    "#{} 共 {} 轮".format(clean(m["key"]), m["spins"]) for m in multi[:20])]
            edges = [e for m in known for e in m["edges"].values()]
            if edges:
                gaps = [gap for gap, _, _, _ in edges if gap is not None]
                margins = [margin for gap, _, margin, _ in edges if gap is not None and margin is not None]
                out += ["", "#### 开刀时的锯片外缘", "",
                        "记录 {} 轮，开刀时仍按住攻击 {} 轮。有效目标间距 {} 轮，未记录间距 {} 轮。".format(
                            len(edges), sum(e[3] == "1" for e in edges), len(gaps), len(edges) - len(gaps)),
                        "轴心到目标碰撞体最近点的距离为 {}，锯片半径为 {}，外缘余量为 {}。".format(
                            stats(gaps, 2), stats((e[1] for e in edges), 2), stats(margins, 2)),
                        "余量为半径减去最近点距离，越接近零越贴近外缘。负值 {} 轮表示开刀瞬间尚未够到，仍可能在旋转中命中。".format(
                            sum(m < 0 for m in margins))]
        if self.guards:
            out += ["", "#### 飞行避险", "",
                    "统计所有 F7 起招中避险介入或处理方式变化的事件，包括切场前的记录。同一处危险可能记录多条。"
                    "brake 表示刹车，slide 表示沿边滑行，stop 表示停止。", "",
                    "| 危险类型 | 处理方式 | 事件数 | 可前进距离 |", "|---|---|---:|---|"]
            for (kind, action), samples in self.guards.items():
                out.append("| {} | {} | {} | {} |".format(clean(kind), clean(action), len(samples),
                                                            stats(samples, 2)))
        return out

    def sample(self, r):
        stage = r.get("stage")
        pair = self.exit_pair
        if pair is not None:
            step,x,y,u,v = (num(r.get(k)) for k in ("step","x","y","vx","vy"))
            if (stage!="Fly" or pair["id"]!=r.get("id") or None in (step,x,y,u,v) or pair["step"]!=step):
                self.exit_pair = None
            elif pair.get("return"):
                self.exit_pair = None
                if "prev" in pair:
                    a,b = pair["prev"]
                    self.exit_samples["turn"] += 1
                    self.exit_lengths.append(math.hypot(x-pair["x"],y-pair["y"]))
                    self.exit_speeds.append(math.hypot(a,b))
                    if min(math.hypot(a,b),math.hypot(u,v))>30 and a*u+b*v<0:
                        self.exit_samples["fast"] += 1
            else:
                pair.setdefault("x",x)
                pair.setdefault("y",y)
                pair["prev"] = (u,v)
                pair["step"] = step+1
        if (stage == "Fly" and self.move and self.move.get("origin") == "phase2" and not self.kick_leg
                and "attack" in (r.get("held") or "").split("|")):
            x,y,u,v,dx,dy = (num(r.get(k)) for k in ("axis_x","axis_y","vx","vy","target_dx","target_dy"))
            if (None not in (x,y,u,v,dx,dy) and math.hypot(dx,dy)>.01 and math.hypot(x,y)>.35
                    and 34.95 < math.hypot(u,v) < 35.05):
                self.flight_angles["total"] += 1
                if abs(math.degrees(math.atan2(x*v-y*u,x*u+y*v)))>30:
                    self.flight_angles["off"] += 1
        if (r.get("phase") == "2" and r.get("skill") == "Rage" and stage == "Frenzy"
                and not (self.move and self.move.get("origin") == "stationary")):
            vx, vy = num(r.get("vx")), num(r.get("vy"))
            if vx is not None and vy is not None:
                self.saw_speed.append(math.hypot(vx, vy))
        axis, face, tick = (num(r.get(k)) for k in ("axis_x", "face", "play_ms"))
        if stage in (None, "", "Idle") or axis is None or face not in (-1, 1):
            self.last_reverse = None
            return
        self.samples += 1
        if axis * face > -.35:
            self.last_reverse = None
            return
        self.reverse += 1
        self.opposed[stage] += 1
        if (num(r.get("vx")) or 0) * face > .1:
            self.resist += 1
        start = tick
        if self.last_reverse and self.last_reverse[2] == face:
            gap = elapsed(self.last_reverse[1], tick)
            if gap is not None and gap <= 150:
                start = self.last_reverse[0]
                self.longest = max(self.longest, tick - start)
        self.last_reverse = (start, tick, face)

    def report(self, window):
        out = ["### 按键处理", "",
               "| 按键 | 按下 | 记录到的首次处理 | 按下到处理 | 按下到动作回调 | 按下到起招 |",
               "|---|---:|---|---|---|---|"]
        actions = defaultdict(list)
        for item in self.inputs.values():
            actions[item["action"]].append(item)
        for action, group in actions.items():
            times = [stats(elapsed(i["press"], i.get(e)) for i in group) for e in ("route", "accept", "begin")]
            out.append("| {} | {} | {} | {} |".format(clean(INPUTS.get(action, action)),
                       len(group), counts(self.routes[action]), " | ".join(times)))
        queued = [i for i in self.inputs.values() if i.get("why") == "queued"]
        started = sum("begin" in i for i in queued)
        lost = sum("lost" in i for i in queued)
        pending = sum("begin" not in i and "lost" not in i for i in queued)
        out += ["", "排队 {} 次，关联起招 {} 次，明确未消费 {} 次，结果未记录 {} 次。".format(
            len(queued), started, lost, pending),
            "排队到起招用时 {}。缺少处理记录的按键 {} 次。".format(
                stats(elapsed(i["route"], i.get("begin")) for i in queued),
                sum("route" not in i and not (i["action"] == "attack" and key in self.charge_ids)
                    for key, i in self.inputs.items())),
            "", "未消费记录 {}。取消或中断 {}。受伤记录 {} 条。".format(
                counts(self.lost), counts(self.cancel), self.hurts)]
        if self.declined:
            out += ["", "未接收按键时的常见阶段有 {}。".format(counts(self.declined, 8))]
        if self.guard_swing_lead_ms is not None:
            out += ["", f"单按 I 预存窗口为前两刀收刀前 {fmt(self.guard_swing_lead_ms)} 毫秒"
                    f"（A、B 段共用），其余支持预存的招式为 {fmt(self.guard_lead_ms)} 毫秒。"]
        stance, trim = valid(self.header.get("stanceMs")), valid(self.header.get("plungeTrimMs"))
        settle = valid(self.header.get("guardSettleMs"))
        if settle is not None:
            out.append(f"从收刀接弹反最早在刀刃判定结束 {fmt(settle)} 毫秒后开架。"
                       "收刀前的预存和收刀后这段时间内新按的 I 共用一次机会，只保留最后一次。")
        repeat_note = self.repeat_note()
        if repeat_note:
            out.append(repeat_note)
        if stance is not None:
            out.append(f"主动弹反的判定时长为 {fmt(stance)} 毫秒。")
        if trim is not None:
            out.append(f"下坠落地收招最多缩短 {fmt(trim)} 毫秒。")
        for action in ("jump", "dash"):
            forwarded = [i for i in actions[action] if i.get("why") == "cancel_to_native"]
            if not forwarded and not self.cancel[action]:
                continue
            accepted = [i for i in forwarded if "accept" in i]
            lost_reasons = Counter(i["lost_why"] for i in forwarded if "lost" in i and "accept" not in i)
            dropped = sum(lost_reasons.values())
            out += ["", "{}取消记录 {} 次，取消后交给原生处理 {} 次，其中已接招 {} 次，"
                    "未消费 {} 次（{}），结果未记录 {} 次。".format(
                        INPUTS[action], self.cancel[action], len(forwarded), len(accepted),
                        dropped, counts(lost_reasons), len(forwarded) - len(accepted) - dropped)]
        out += self.handling.report()
        out += self.charge_report()
        if self.directional_i or self.stationary_starts:
            c = self.directional_i
            sweep = "、回扫接坠地 {} 次".format(c["plunge_sweep"]) if c["plunge_sweep"] else ""
            out += ["", "### 方向键＋I", "",
                    "↑＋I 输入 {} 次，其中地面 {} 次、空中 {} 次。W＋I 电锯斩实际起招 {} 次。".format(
                        c["saw_ground"] + c["saw_air"], c["saw_ground"], c["saw_air"], self.stationary_starts),
                    "↓＋I 输入 {} 次，其中地面 {} 次、空中 {} 次、第二刀接坠地 {} 次{}。".format(
                        c["plunge_ground"] + c["plunge_air"] + c["plunge_second"] + c["plunge_sweep"],
                        c["plunge_ground"], c["plunge_air"], c["plunge_second"], sweep)]
        out += self.directional_report()
        if self.fourth_waits:
            delayed = [t for t in self.fourth_waits if t > 0]
            out += ["", "第四刀落地横扫开判 {} 次，其中等待同一目标结束受击保护 {} 次，最长等待 {} 毫秒。".format(
                len(self.fourth_waits), len(delayed), fmt(max(delayed, default=0)))]
        queues = self.art_queues
        if self.air_inputs or self.air_starts or self.cyclone_motion or self.cyclone_stages or self.cyclone_damage:
            out += ["", "### 空中下刺与旋风斩", ""]
            if self.air_inputs or self.air_starts:
                label = "空中下刺指令" if len(self.air_keys) > 1 else "空中 ↓＋I" if "I" in self.air_keys else "空中 R＋↓"
                out += ["{} 接收 {} 次，进入下刺 {} 次。来源为 {}。".format(
                    label, sum(self.air_inputs.values()), self.air_starts, counts(self.air_inputs))]
            if queues.preserved:
                out.append(queues.summary(queues.preserved, "第三刀停帧前已排队并保留的 S＋I", "第四刀实际起招"))
            if queues.frozen:
                out.append(queues.summary(queues.frozen, "第三刀停帧时 S＋I 排队", "第四刀实际起招"))
                if queues.frozen_ms:
                    out.append(f"停帧排队至第四刀起招的实际等待时间为 {stats(queues.frozen_ms)} 毫秒，包含停帧。")
            limits = self.cyclone_full or {self.cyclone_limit: []}
            if self.cyclone_stages:
                c = self.cyclone_stages
                totals = "，".join(f"转满 {fmt(limit/1000)} 秒 {len(full)} 次" for limit, full in sorted(limits.items()))
                out += ["旋风斩起旋 {} 次，续至第二段 {} 次，续至第三段 {} 次，{}，中断 {} 次。".format(
                    c["start"], c["extend"], c["godhome"], totals, c["cancel"])]
                for limit, full in sorted(limits.items()):
                    if full:
                        out += [f"转满 {fmt(limit/1000)} 秒时，从起旋到收刀的时长中位数为 {fmt(median(full))} 毫秒。"]
            if self.cyclone_damage:
                out += ["旋风斩左右刀刃共扣血 {} 次，合计 {} 点。按 Hit L 和 Hit R 的有效扣血统计，多目标分别计数。".format(
                    self.cyclone_damage["hits"], fmt(self.cyclone_damage["loss"]))]
            if self.cyclone_cycles:
                if 2250 in limits or self.cyclone_cycles["3"]:
                    out += ["有判定编号的记录中，按每 0.75 秒分组，三轮分别扣血 {}、{}、{} 次。".format(
                        *(self.cyclone_cycles[k] for k in ("1", "2", "3")))]
                else:
                    out += ["有判定编号的记录中，前 0.75 秒和后 0.50 秒两轮分别扣血 {}、{} 次。".format(
                        self.cyclone_cycles["1"], self.cyclone_cycles["2"])]
            if self.cyclone_motion:
                out += ["旋风斩预判缓动 {} 次，升空请求 {} 次。松方向再按可重新触发，升空也可能受顶面阻挡。".format(
                    self.cyclone_motion["predict"], self.cyclone_motion["lift"])]
        if self.step_modes:
            out += ["", "### 第一刀和第二刀的前踏", "",
                    "| 起步时 | 贴身收步 | 按距离前踏 | 加速跟进 | 原步幅 | 反拉 | 障碍或危险 |",
                    "|---|---:|---:|---:|---:|---:|---:|"]
            for action, name in (("First", "第一刀"), ("Second", "第二刀")):
                c = self.step_modes[action]
                out.append("| {} | {} | {} | {} | {} | {} | {} |".format(
                    name, c["near"], c["space"], c["reach"], c["free"], c["brake"], c["blocked"]))
            out += ["", "按每刀前踏开始时的状态计数。落地自动回扫不计入第二刀，实际扣血另看伤害记录。"]
        if (self.parry_i or self.guard_buffer or self.guard_chases or self.guard_losses
                or queues.lead or queues.settle or queues.native_open):
            c = self.parry_i
            out += ["", "### I 键格挡反击", "",
                    "进入格挡 {} 次，成功挡下 {} 次，落空 {} 次，取消 {} 次，未能发动 {} 次。".format(
                        c["open"], c["catch"], c["miss"], c["cancel"], c["blocked"])]
            if queues.lead:
                label = "刀刃收招前单按 I 预存"
                if self.guard_swing_lead_ms is None and self.guard_lead_ms is not None:
                    label = f"收刀前 {fmt(self.guard_lead_ms)} 毫秒内单按 I 预存"
                out.append(queues.summary(queues.lead, label, "实际开架"))
                if queues.lead_ms:
                    out.append(f"刀刃末段预存至开架的游戏时间为 {stats(queues.lead_ms)} 毫秒。")
                if self.guard_swing_lead_ms is not None:
                    for group, group_counts in queues.lead_groups.items():
                        out.append(queues.summary(group_counts, group + "单按 I 预存", "实际开架"))
                        waits = queues.lead_group_ms.get(group)
                        if waits:
                            out.append(f"{group}预存至开架的游戏时间为 {stats(waits)} 毫秒。")
            if queues.settle:
                out.append(queues.summary(queues.settle, "收刀初段新按 I 预存", "实际开架"))
                if queues.settle_ms:
                    out.append(f"收刀初段新按 I 至开架的游戏时间为 {stats(queues.settle_ms)} 毫秒。")
            if queues.native_open:
                out.append(f"原生剑技收招预存后开架 {queues.native_open} 次。"
                           f"预存至开架的游戏时间为 {stats(queues.native_ms)} 毫秒。")
            if self.parry_catch_ms:
                out.append(f"从开架到成功格挡的用时中位数为 {fmt(median(self.parry_catch_ms))} 毫秒。")
            if self.guard_chains:
                g = self.guard_chains
                out.append("完整收刀 {} 次，其中 {} 次仍按住 I。自动续反 {} 次，最长连续弹反 {} 刀。".format(
                    g["finish"], g["held"], g["repeat"], self.guard_longest))
                if self.guard_duration:
                    out.append("从成功弹反到正常收刀的用时中位数为 {} 毫秒。期间拦截了 {} 次伤害或控制回调，同一攻击可能多次回调。".format(
                        fmt(median(self.guard_duration)), g["absorbed"]))
                if self.guard_wait:
                    out.append(f"收刀到下一次弹反的间隔中位数为 {fmt(median(self.guard_wait))} 毫秒。")
                if g["abort"] or g["proxy"]:
                    out.append("反击中断 {} 次，拦下重复盾挡硬直 {} 次。".format(g["abort"], g["proxy"]))
            out.append("反击出刀 {} 次，发出反击伤害请求 {} 次。一次反击可对多个目标发出请求，实际扣血请看敌方血量变化。".format(
                self.parry_i["release"], self.parry_i["hit"]))
            out.extend(self.counter_report())
            if self.guard_routes:
                out.append("成功弹反的触发方式为" + counts(self.guard_routes) + "。")
            if self.guard_gaps:
                outside = sum(g > 0 for g in self.guard_gaps)
                out.append(f"能测到距离的 {len(self.guard_gaps)} 次探测中，有 {outside} 次在原受击框接触前就挡住了攻击。")
            if self.guard_skipped:
                out.append("未触发弹反的来源有" + counts(self.guard_skipped) + "。同一架势按来源去重，接近判定框不代表实际受伤。")
            if self.guard_fx:
                out.append("音效调用和缺少的效果记录为" + counts(self.guard_fx) + "。")
        if (self.third_open or self.third_hits or self.clashes or self.clash_links or
                self.spin_requests or self.spin_started or self.third_modes or self.drop_lock):
            out += ["", "### 第三刀、拼刀与坠地", ""]
            if self.third_open or self.third_hits:
                out += ["| 第三刀 | 开判次数 | 确认扣血次数 |", "|---|---:|---:|"]
                for beat in ("1", "2", "3"):
                    out.append("| 第 {} 段 | {} | {} |".format(beat, self.third_open[beat], self.third_hits[beat]))
                full = sum(len(beats) == 3 for beats in self.third_targets.values())
                out += ["", "同一刀对同一目标三段全中 {} 次。多目标分别统计，缺失编号的命中只计入上表。".format(full)]
            if self.third_modes:
                out += ["", "第三刀起跳时，低位控距 {} 次，高位控距 {} 次，自由起跳 {} 次。".format(
                    self.third_modes["low"], self.third_modes["high"], self.third_modes["free"])]
                if self.third_measured:
                    out += ["仅看每段开判前已在刀刃范围内的目标，按一至三段依次为 {}。范围内不等于实际扣血。".format(
                        "、".join("{} / {}".format(self.third_inside[b], self.third_measured[b]) if self.third_measured[b] else "无记录" for b in "123"))]
            if self.drop_lock:
                out += ["", "下冲及落地收招期间忽略攻击键 {} 次，不计入连段排队。".format(self.drop_lock)]
            if self.clashes:
                out += ["", "拼刀回调 {} 次（{}）。".format(sum(self.clashes.values()), counts(self.clashes))]
            if self.header.get("clashLink") == "False" and self.clash_windows:
                out += ["拼刀保护时长为 {} 毫秒。后续攻击按普通连段时序出手。".format(stats(self.clash_windows))]
            if self.clash_normal:
                out += ["拼刀后正常接招 {} 次，其中下一刀开判时仍有无敌 {} 次，无敌已结束 {} 次。".format(
                    sum(self.clash_normal.values()), self.clash_normal["normal_guard"], self.clash_normal["normal_expired"])]
            if self.clash_links:
                out += ["", "拼刀无敌期间接招 {} 次（{}）。".format(
                    sum(self.clash_links.values()), counts(self.clash_links)),
                    "从拼刀到接招用时 {}，接招时剩余无敌 {}。两项均按游戏时间计算，单位为毫秒。".format(
                        stats(self.clash_wait), stats(self.clash_guard))]
            if self.spin_requests or self.spin_started:
                out += ["", "旧版旋转接坠地输入 {} 次，实际进入下刺 {} 次。输入来源为 {}。".format(
                    sum(self.spin_requests.values()), len(self.spin_started), counts(self.spin_requests))]
        if self.linked_starts:
            out += ["", "### 按下到首次开窗的实际耗时", "",
                    "| 招式 | 起招方式 | 关联按键的起招次数 | 按下到首次开窗 |",
                    "|---|---|---:|---|"]
            for (skill, reason), n in self.linked_starts.items():
                out.append("| {} | {} | {} | {} |".format(clean(skill), clean(reason), n,
                                                           stats(self.wall[skill, reason])))
            out += ["", "同场用编号关联按下、起招与第一次刀刃生效，排除无关联按键和 resume 恢复动作。"
                    "按真实时间计算，包含起手、追击、排队及期间的暂停。direct 为直接起招，chain 为连招。"
                    "后撤等无刀窗动作、开窗前被取消或日志中断的招式只计入起招次数。"]
        out += ["", "### 招式与刀窗", "",
            "| 招式 | 起招次数 | 起招到首次开窗 | 连续开窗时长 | 最后关窗到结束 |",
            "|---|---:|---|---|---|"]
        for skill, n in self.starts.items():
            out.append("| {} | {} | {} | {} | {} |".format(clean(skill), n, stats(self.first[skill]),
                       stats(self.windows[skill]), stats(self.after[skill])))
        out += ["", "按游戏时间计算。连续切换刀形合并为一次开窗，仅统计有对应 Off 的完整窗口。"
                "最后一列只取有 end 的招式，取消和下一招接管都可能提前结束动作。"]
        if self.transitions:
            out += ["", "| 相邻阶段 | 物理时间 | 50 Hz 参考值 |", "|---|---|---:|"]
            for (start, end, ref), data in self.transitions.items():
                out.append("| {} → {} | {} | {} |".format(start, end, stats(data), ref))
            out += ["", "参考值取自会话记录的操作模式。首次物理步和上一阶段余时可能造成约一帧的差异。"]
        out += self.rage_report()
        out += self.pulse_report()
        if self.push_counts:
            c = self.push_counts
            if self.push_modes == {"False"} and not c["assist"] and not self.push_end:
                gains = "、".join(fmt(g) + " 倍" for g in sorted(self.push_gains))
                out += ["", "### 原生击退", "",
                        "原生击退 {} 次，{}。模组已关闭补充位移，实际击退距离由游戏决定。".format(
                            c["native"], "倍率设置为 " + gains if gains else "未记录倍率设置"),
                        "电锯前两段保留部分击退 {} 次，第三段释放前段保留击退 {} 次。按每次命中的目标分别计数。".format(
                            c["deferred"], c["transfer"])]
            else:
                out += ["", "### 击退与实际位移", "",
                        "原生击退 {} 次，补充击退请求 {} 次，其中 {} 次处于输入锁定。"
                        "请求次数不等同于完成次数。".format(c["native"], c["assist"], c["art_lock"])]
                if c["transfer"] and not self.push_end and not self.push_modes:
                    out += ["", "第三段释放前段保留击退 {} 次。".format(c["transfer"])]
            if self.push_end:
                out += ["", "补充位移的结束原因包括 {}。第三段释放前段保留击退 {} 次。".format(
                    counts(self.push_end), c["transfer"])]
                for b, label in (("0", "其他攻击"), ("1", "电锯第一段"), ("2", "电锯第二段"), ("3", "电锯第三段")):
                    distances = self.push_travel[b]
                    if distances:
                        out.append("- {}共 {} 次，施加位移中位数 {:.3f} 个单位。".format(
                            label, len(distances), median(distances)))
                out += ["", "位移只统计模组实际写入刚体的部分，包含截停或中断，不含敌人自身移动与原生击退。"]
        if self.grip_types or self.resumes or self.grip_skips:
            out += ["", "### 狂暴续飞与侧面类型", ""]
            if self.resumes:
                c = self.resumes
                out.append("按住攻击恢复飞行 {} 次，其中换房 {} 次、受击 {} 次、出水 {} 次、危险回位 {} 次。".format(
                    sum(c.values()), c["room"], c["damage"], c["water"], c["hazard"]))
            if self.grip_types:
                c = self.grip_types
                out.append("普通地形 {} 次，原禁滑侧面 {} 次，额外实体 {} 次。".format(
                    c["terrain"], c["non_slider"], c["extra_solid"]))
            if self.grip_skips:
                labels = {"angle": "角度或接触点", "region": "区域限制", "danger": "危险物体", "hazard": "附近危险"}
                skips = Counter({labels.get(k, k): n for k, n in self.grip_skips.items()})
                out.append("略过侧面记录（连续相同原因已合并）为 {}。".format(counts(skips)))
        if self.courses or self.flight_angles:
            out += ["", "### 狂暴冲刺方向", ""]
            if self.courses:
                c = self.courses
                out.append("手动定向 {} 次，自动瞄准 {} 次，收刀后弹开 {} 次。".format(
                    c["steer"], c["aim"], c["away"]))
                out.append("沿用按向原表面的输入蹬出 {} 次，主动选角 {} 次，自动选角 {} 次，反弹后直取目标 {} 次。".format(
                    c["reflect"], c["kick"], c["sector"], c["intercept"]))
                if c["chase"] or c["rejoin"] or c["sight"]:
                    out.append("间距足够直接追击 {} 次，弹开后重新定向 {} 次，蹬出后补瞄 {} 次。".format(
                        c["chase"], c["rejoin"], c["sight"]))
                if self.exit_gaps:
                    out.append("起弹时到受击边缘的距离为 {}。".format(stats(self.exit_gaps,2)))
                if self.exit_lengths:
                    out.append("弹开后自动转回且采样连续 {} 次，其中高速折返 {} 次。折返前后速度均超过 30 且转角超过 90° 才计入。".format(
                        self.exit_samples["turn"], self.exit_samples["fast"]))
                    out.append("弹开位移为 {}，转回前一步速度为 {}。不计中途改向、贴附和缺帧。".format(
                        stats(self.exit_lengths,2),stats(self.exit_speeds,2)))
            if self.flight_angles:
                out.append("按住攻击键且有方向和目标的满速直飞采样中，偏离输入超过 30° 的有 {} / {} 个。"
                           "排除蹬出后的整段飞行。采样数按物理步计算，同一次冲刺可有多个采样。".format(
                    self.flight_angles["off"], self.flight_angles["total"]))
        if self.saw_speed or self.wall_events or self.surface_events or self.surface_skips:
            out += ["", "### 二阶段移动与贴墙", ""]
            if self.saw_speed:
                out.append("电锯旋转时的合速度（单位/秒，中位数 / P95 / 最大值（采样数））为 {}。"
                           "仅统计 Frenzy 物理采样，含外力影响。".format(stats(self.saw_speed, 2)))
            if self.wall_events:
                c = self.wall_events
                out.append("左墙贴附 {} 次，右墙贴附 {} 次，蹬出 {} 次。贴墙中松手或被打断时不会记录蹬出。".format(
                    c["rage_wall", "left"], c["rage_wall", "right"], c["rage_leave", "launch"]))
            if self.surface_events:
                c = self.surface_events
                out.append("贴地 {} 次，向上蹬出 {} 次。贴顶 {} 次，向下蹬出 {} 次。松键、打断和表面消失均不计蹬出。".format(
                    c["rage_surface", "floor"], c["rage_depart", "floor"],
                    c["rage_surface", "ceiling"], c["rage_depart", "ceiling"]))
            if self.sloped_grips:
                c = self.sloped_grips
                out.append("上述贴附中，斜顶 {} 次、斜地面 {} 次、陡斜侧面 {} 次。".format(
                    c["ceiling"], c["floor"], c["left"] + c["right"]))
            if self.surface_skips:
                reasons = {"region": "禁贴区域", "danger": "危险物体", "hazard": "附近危险"}
                out.append("略过顶面或地面记录为 {}。连续相同原因已合并。".format(
                    counts(Counter({reasons.get(k, k): v for k, v in self.surface_skips.items()}))))
        if self.kicks["neutral"]:
            out += ["", "松开方向且有横向目标的蹬出 {} 次，其中首步横向反向 {} 次。".format(
                self.kicks["neutral"], self.kicks["opposite"])]
        if self.gestures or self.prone:
            g = self.gestures
            reasons = {"move":"移动或离地", "lock":"交互接管", "hurt":"受击或转场",
                       "action":"进入战斗动作", "other":"其他姿势", "roar":"受吼", "reset":"重置"}
            blocked = {"disabled":"关闭补绘", "hurt":"受击或转场", "air":"空中", "busy":"动作中", "locked":"失去控制"}
            interrupted = Counter({s:g[k] for k,s in reasons.items() if g[k]})
            names = {"Prone":"倒地屈膝", "FullyProne":"静卧", "Rise":"伏地起身", "RegainFeet":"起身站稳",
                     "Recover":"受险后起身", "GroundWake":"倒地醒来"}
            out += ["", "### 挑战与倒地", "",
                    f"挑战键按下 {g['input']} 次，动作中重复按键 {g['repeat']} 次，受限 {g['blocked']} 次。"
                    f"受限原因有 {counts(Counter({blocked.get(k,k):v for k,v in self.gesture_blocks.items()}))}。",
                    f"有效请求 {g['request']} 次，绘制首帧 {g['draw']} 次，进入收刀 {g['recover']} 次，完整结束 {g['complete']} 次。",
                    f"触发来源为 {counts(self.gesture_sources)}。中断记录为 {counts(interrupted)}。",
                    "倒地相关动作的首次绘制为 "+counts(Counter({names.get(k,k):v for k,v in self.prone.items()}))+"。",
                    "场景也会发起挑战，同一轮中的场景请求与按键合并。绘制表示已向角色图层提交画面，遮挡、切场或暂停记录仍可能影响观察。"]
        if self.displays:
            actions = {"repair_body": "恢复角色", "repair_hud": "恢复血量栏", "repair_both": "同时恢复",
                       "verify": "复查", "marker": "标记"}
            repairs = sum(why.startswith("repair_") for _, _, why, _ in self.displays)
            out += ["", "### 换房与角色显示", "",
                    "共记录 {} 条显示状态，尝试恢复 {} 次。相机可见性是引擎采样值，不能证明最终画面可见。".format(
                        len(self.displays), repairs)]
            selected = [r for r in self.displays if r[2] in actions]
            if selected:
                out += ["", "最近 40 条恢复、复查或手动标记。1 表示开启或可见，0 表示关闭或不可见。",
                        "", "| 场景 | 帧 | 事件 | 源网格 | 角色图层 | 角色可见 | 血量节点 | 滑动状态 | HUD 相机 | 血量可见 | 淡入状态 | 可操作后毫秒 |",
                        "|---|---|---|---|---|---|---|---|---|---|---|---|"]
                for scene, frame, why, fields in selected[-40:]:
                    cells = [scene, frame, actions[why]] + [fields.get(k, "—") for k in (
                        "mesh", "body", "drawn", "health", "slide", "hudCam", "hpDrawn", "fade", "readyMs")]
                    out.append("| " + " | ".join(map(clean, cells)) + " |")
        out += ["", "### 方向与帧率", ""]
        if self.samples:
            out += ["招式中反向输入 {}/{} 个采样点（{:.1%}），其中仍朝角色面向移动 {} 个。"
                    "最长连续反向约 {:.0f} ms。常见阶段有 {}。".format(
                        self.reverse, self.samples, self.reverse / self.samples, self.resist,
                        self.longest, counts(self.opposed, 5))]
        else:
            out += ["没有可用的招式内方向采样。"]
        p = self.perf
        if p["span"]:
            out += ["", "有效帧率 {:.1f} FPS，共 {:.0f} 帧 / {:.2f} 秒。最长帧 {:.1f} ms，"
                    "达到 33 ms 共 {:.0f} 帧，其中达到 50 ms 共 {:.0f} 帧。".format(
                        p["frames"] * 1000 / p["span"], p["frames"], p["span"] / 1000,
                        p["max"], p["over33"], p["over50"])]
        else:
            out += ["", "无完整 perf 区间，无法估算有效帧率。"]
        out += ["单独记录的长帧事件 {} 次，与 perf 统计可能重叠。".format(self.spikes)]
        out += self.encounter.report()
        for title, lines in self.join_reports():
            out += ["", "### " + title, "", *("- " + line for line in lines)]
        out += ["", "### 实战标记", ""]
        if not self.marks:
            out += ["本场没有标记。"]
        else:
            ordered = sorted(self.events, key=lambda t: t[0])
            times = [t[0] for t in ordered]
            for ms, key in sorted(self.marks, key=lambda m: m[0]):
                out += ["#### 标记 #{} · 日志时间 {:.3f} 秒 · 前后各 {:g} 秒".format(
                    clean(key), ms / 1000, window), ""]
                left = bisect.bisect_left(times, ms - window * 1000)
                right = bisect.bisect_right(times, ms + window * 1000)
                out.extend("- {:+.3f} 秒　{}".format((t - ms) / 1000, s) for t, s in ordered[left:right])
                out.append("")
        if self.dropped:
            out += ["", "**记录队列溢出，有 {} 条记录未能保存。相关时间和未消费统计可能不完整。**".format(self.dropped)]
        if self.errors:
            out += ["", "跳过的异常数据有 {}。".format(counts(self.errors))]
        return "\n".join(out)


def analyze(path, all_sessions=False, window=3):
    files = sessions(path)
    if not files:
        raise ValueError("目录中没有 CSV 日志。")
    latest = path.is_dir() and not all_sessions
    if latest:
        for name, parts in reversed(files):
            if any(r["event"] in ("press", "parry_i", "air_plunge") or join_event(r) or
                   (r["event"] == "route" and r["action"] == "art" and r.get("reason") in ("guard_lead", "guard_settle")) or
                   (r["event"] == "parry_buffer" and r["action"] == "Parry" and r.get("reason") == "defer") or
                   r["event"] in FOLLOWUP_EVENTS or (r["event"], r["action"]) in
                   {("charge", "attack"), ("rage_pulse", "Rage"), ("directional_i", "art")}
                   for r in rows(parts, Counter())):
                files = [(name, parts)]
                break
        else:
            raise ValueError("还没有含按键记录的会话。可指定单个 CSV 或用 --all 查看其他会话。")
    result = ["# 斯莱实战分析", ""]
    if latest:
        result += ["汇总最近含按键记录的会话及其分卷。使用 --all 查看全部会话，或指定单个 CSV。", ""]
    elif path.is_file():
        result += ["只读取指定文件。跨分卷的按键和动作可能缺少起点或终点。", ""]
    result += ["时长表按 **中位数 / 第 95 百分位 / 最大值（样本数）** 显示，单位为毫秒。横线表示缺少数据。",
               "", "按键以游戏读到按下事件为起点，按同场编号关联。按键用时按真实时间计算，"
               "包含排队、冷却和游戏时间缩放的影响，不能直接当作设备输入延迟。"
               "动作回调以 accept 为准。缺少记录不能证明丢键。刀窗只表示刀刃状态，无法确定是否命中。",
               "", "native 表示交给原生处理，queued 表示排队，full 表示队列已满，busy 表示招式忙碌，"
               "blocked 表示条件受限，ignored 表示忽略，cancel_to_native 表示取消后交给原生处理。",
               "", "反向输入指招式阶段中水平轴与面向相反且幅度至少 0.35。"
               "采样间隔超过 150 ms 时分段，持续时间按游戏时间估算。反向操作可能是主动调整。"
               "帧率按有效区间总帧数除以总秒数计算，排除暂停和切场。"]
    for name, parts in files:
        session = Session()
        session.read(parts)
        result += ["", "## {}（{} 个文件）".format(clean(name), len(parts)), "", session.report(window)]
    return "\n".join(result).rstrip() + "\n"


def _compare_values(s):
    h = s.handling
    rows = {}

    def latency(label, times):
        data = sorted(t for t in times if t is not None and t >= 0)
        if data:
            rows[label] = median(data), len(data), "ms", data[math.ceil(.95*len(data))-1]

    def ratio(label, a, n):
        if n:
            rows[label] = 100*a/n, n, "%", a

    for label in ("第一刀 · 原位起手", "第一刀 · 突进", "第二刀 · 连按", "第二刀 · 补按", "第三刀 · 连按",
                  "第三刀 · 补按", "第四刀", "W＋I 电锯"):
        v = h.times.get(label, {})
        latency(label+" · 按下至开判", v.get("input", ()))
        latency(label+" · 起招至开判", v.get("windup", ()))
        if label.startswith("第一刀"):
            latency(label+" · 松键至开判", v.get("release", ()))
    latency("W＋I · 因冷却未起招时的剩余冷却", h.gate_left.get("sawCooldownMs", ()))
    latency("冲刺 · 按下至冲刺采样", h.dashes)
    for g in ("地面自由移动", "空中自由移动", "狂暴按住 J 飞行"):
        latency(g+" · 水平速度反向", h.turned.get(g, ()))
    for label, c in h.actions.items():
        if not label.startswith(("第一刀", "第二刀", "第三刀", "第四刀", "其他下刺")):
            continue
        ratio(label+" · 开判后有掉血", c["hits"], c["watched"])
        ratio(label+" · 开判前取消", c["early"], c["all"])
    for label, c in h.dive_hits.items():
        ratio(label+" · 下落时先命中", c["Stab"], c["observed"])
        ratio(label+" · 落地才命中", c["Impact"], c["observed"])
    for route, c in h.dive_parts.items():
        for part, name in DIVE_PARTS.items():
            ratio(route+" · "+name+"命中", c[part], c[part[0]])
    for k in ("不足 200", "至少 200"):
        c = h.fourth.get(k)
        if c:
            ratio("第四刀 · 相隔"+k+" 毫秒同目标掉血", c["same"], c["n"])
    latency("第四刀 · 落地至恢复操作", h.times.get("第四刀", {}).get("recovery", ()))
    latency("第四刀 · 落地等候时间", s.fourth_waits)
    latency("第四刀 · 后摇内按 J 距收招", h.fourth_locks)
    for interval, count in zip(("40 毫秒内", "超过 40 至 60 毫秒", "超过 60 至 80 毫秒"), h.fourth_lock_bins()):
        ratio("第四刀 · 锁定 J 距收招 " + interval, count, len(h.fourth_locks))
    for k, v in h.touches.items():
        ratio(k+" · 接触后仅见规避未见掉血", sum("evade" in c and "loss" not in c for c in v.values()), len(v))
    ratio("快速扣血 · 恢复后窗口内普通接触掉血", h.quick["hit"], h.quick["ready"])
    ratio("快速扣血 · 恢复窗口内再次快速扣血", h.quick["rapid_hit"], h.quick["ready"])
    latency("快速扣血 · 恢复至再次快速扣血", h.rapid_ms)
    if h.track_pairs:
        ratio("快速扣血 · 普通接触拦截确认同源", h.quick["paired"], h.quick["blocked"])
        ratio("快速扣血 · 拦截重复发动的恢复窗口", h.quick["reentry_protected"], h.quick["ready"])
    latency("快速扣血 · 同一敌招重复发动被拦截的间隔", h.reentry_ms)
    for name, checks in (("第三刀", h.rechecks), ("W＋I 主动电锯", h.saw_rechecks)):
        for beat, c in sorted(checks.items()):
            ratio(f"{name}第{beat}段 · 复查后掉血", c["loss"], sum(c.values()))
    for k, c in sorted(h.aim.items()):
        ratio("第四刀落点 · " + k + "同目标掉血", c["same"], c["known"])
    latency("点按 · 按住时长", [v[0] for v in s.charges.get("tap", ())])
    latency("蓄力 · 未蓄满松开距门槛", h.short)
    ratio("蓄力 · 容错后同编号确认触发", s.grace_fired, len(s.charges.get("grace", ())))
    ids = [v for v in s.charge_ids.values() if "release" in v]
    ratio("蓄力 · 判为可释放后确认触发", sum("fired" in v for v in ids), len(ids))
    ratio("弹反 · 开架后成功格挡", s.parry_i["catch"], s.parry_i["open"])
    ratio("弹反 · 各版保护期内记录到玩家扣血的收刀", s.guard_losses["affected"], s.guard_losses["windows"])
    for label, c in s.counter_groups().items():
        if label in COUNTER_TARGETS:
            ratio("弹反 · 出刀时" + label + "，命中任一目标", c["hit"], c["released"])
        elif label == "全部" or s.chase_enabled:
            ratio("弹反 · " + label + "出刀有伤害请求", c["hit"], c["released"])
        if label == "追击":
            ratio("弹反 · 追击出刀命中原目标", c["same"], c["known"])
    latency("弹反 · 追击用时", s.chase_ms)
    q = s.art_queues
    for c, label in ((q.lead, "弹反 · 刀刃末段预存"), (q.settle, "弹反 · 收刀初段新按 I 预存"),
                     (q.frozen, "第四刀 · 停帧排队"),
                     (q.preserved, "第四刀 · 停帧前已排队并保留")):
        ratio(label + "后有起招记录", c["opened"], c["queued"])
        ratio(label + "后明确未消费", c["lost"], c["queued"])
    latency("第四刀 · 停帧排队至起招的实际等待", q.frozen_ms)
    latency("弹反 · 刀刃末段预存至开架", q.lead_ms)
    latency("弹反 · 收刀初段新按 I 至开架", q.settle_ms)
    for group, c in q.lead_groups.items():
        if group == "阶段不明":
            continue
        ratio(f"弹反 · {group}预存后有起招记录", c["opened"], c["queued"])
        latency(f"弹反 · {group}预存至开架", q.lead_group_ms.get(group, ()))
    latency("弹反 · 原生剑技收招预存至开架", q.native_ms)
    latency("弹反 · 续反预存成功时按下至收刀", s.guard_armed_ms)
    latency("弹反 · 反击收刀至等待期间新按 I", s.guard_defer_ms)
    latency("弹反 · 收刀至下一次续反", s.guard_wait)
    latency("弹反 · 收刀后首次保护拦截", s.guard_shield_ms)
    for label, segments in s.saw_segments():
        for beat, (hits, opened) in enumerate(segments, 1):
            ratio(f"{label}电锯 · 第{beat}段开判后有掉血", hits, opened)
    active = s.flight_rounds
    ratio("狂暴 · 三段开齐", sum(s.open_beats[k] == {1, 2, 3} for k in active), len(active))
    ratio("狂暴 · 三段全中同一目标",
          sum(bool(s.beat_ids[k][1] & s.beat_ids[k][2] & s.beat_ids[k][3]) for k in active), len(active))
    for b in (1, 2):
        live = [(k, uid) for (k, beat, uid), alive in s.survived.items()
                if alive and beat == b and k in active and {b, b+1} <= s.open_beats[k]]
        ratio(("狂暴 · 一段接二段" if b == 1 else "狂暴 · 二段接三段")+"同目标续中",
              sum(uid in s.beat_ids[k][b+1] for k, uid in live), len(live))
    return rows


def _compare_config(s):
    cfg = {k: v for (_, k), v in s.handling.config.items()}
    # Old headers have lower-camel names and ComboWindow was recorded in milliseconds.
    for key, dest in {"flightSpeed":"FlightSpeed", "sawInset":"SawInset", "sawSpeed":"SawSpeed",
                      "groundRate":"RunRate", "secondLinkMs":"SecondLinkMs", "reach":"Reach",
                      "thirdMs":"ThirdWindupMs", "firstMs":"FirstWindupMs", "secondMs":"SecondWindupMs",
                      "earlyDiveMs":"EarlyDiveMs", "repeatSawMs":"RepeatSawMs", "sawRecoil":"SawOpeningRecoil",
                      "sawCooldownMs":"SawCooldownMs",
                      "cycloneSpeed":"CycloneSpeed", "cycloneAccel":"CycloneForce", "rageMs":"BrakeMs",
                      "rejoinMs":"RejoinMs", "awayMs":"ExitMs", "exitLimit":"ExitLimit",
                      "kickBlendMs":"KickBlendMs", "responsive":"ResponsiveControls"}.items():
        if s.header.get(key):
            cfg.setdefault(dest, s.header[key])
    combo = valid(s.header.get("combo"))
    if combo is not None:
        cfg.setdefault("ComboWindow", fmt(combo/1000))
    if s.header or s.version != "未记录":
        cfg.setdefault("ReleaseGraceMs", fmt(s.release_grace_ms))
        if s.chase_enabled or "guardGraceMs" in s.header:
            cfg.setdefault("GuardGraceMs", fmt(s.guard_grace_ms))
        if s.guard_lead_ms is not None:
            cfg.setdefault("GuardLeadMs", fmt(s.guard_lead_ms))
        if s.guard_swing_lead_ms is not None:
            cfg.setdefault("GuardSwingLeadMs", fmt(s.guard_swing_lead_ms))
        for field, name in (("guardSettleMs", "GuardSettleMs"), ("stanceMs", "StanceMs"),
                            ("guardRepeatDelayMs", "GuardRepeatDelayMs"),
                            ("guardRepeatWindowMs", "GuardRepeatWindowMs"),
                            ("plungeTrimMs", "PlungeTrimMs")):
            value = valid(s.header.get(field))
            if value is not None:
                cfg.setdefault(name, fmt(value))
    return cfg


def compare_html(path: Path) -> str:
    """Select the last two usable sessions, reading each matching set of parts once."""
    path = Path(path)
    available = sessions(path)
    if path.is_file() and NAME.match(path.stem):
        name = NAME.match(path.stem)[1]
        available = [(n, ps) for n, ps in sessions(path.parent) if n == name]
    selected = []
    for name, parts in reversed(available):
        s = Session()
        try:
            s.read(parts)
        except (UnicodeError, csv.Error):
            continue
        if not (s.inputs or s.charges or s.pulses or s.directional_i or s.handling.actions
                or s.handling.quick or s.handling.rechecks or s.handling.saw_rechecks or s.handling.aim or s.parry_i
                or s.motion_starts or s.counter_j
                or s.guard_losses or s.guard_buffer["defer"] or s.art_queues.lead or s.art_queues.settle
                or s.art_queues.frozen or s.art_queues.preserved or s.art_queues.native_open):
            continue
        selected.append((name, parts, s, _compare_values(s), _compare_config(s)))
        if len(selected) == 2:
            break
    if not selected:
        raise ValueError("还没有含按键或战斗记录的会话。")
    two = len(selected) == 2
    latest = selected[0][2]
    h = latest.handling
    rows = selected[0][3]
    cfg = selected[0][4]
    before = selected[1][3] if two else {}
    oldcfg = selected[1][4] if two else {}
    compared = two and latest.version != selected[1][2].version
    different_rules = two and combat_revision(latest.version, latest.header) != combat_revision(
        selected[1][2].version, selected[1][2].header)
    title = "斯莱 · 实战手感对照"
    out = ['''<!doctype html><html lang="zh-CN"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>斯莱 · 实战手感对照</title><style>
*{box-sizing:border-box}body{margin:0;background:#f3f3ed;color:#203738;font:16px/1.65 "Microsoft YaHei",sans-serif;font-variant-numeric:tabular-nums}
header{background:#15383a;color:#fff8ef;padding:28px 0;border-bottom:4px solid #e6b66b}
main,header>div{width:min(100% - 26px,1050px);margin:auto}h1,h2,p{margin:0 0 10px}h1{font-size:28px}h2{font-size:20px}
section{margin:16px 0;background:#fffefa;border:1px solid #dce0d8;border-radius:12px;padding:20px}
.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,280px),1fr));gap:12px}
.card{background:#235152;border-radius:8px;padding:13px 16px;overflow-wrap:anywhere}header small{color:#cfdfd7}
strong{display:block;color:#ffe4b5;font-size:19px}p,small{color:#4f6665}small{display:block;font-size:13px}
li{margin:9px 0}ul{padding-left:1.3em;margin:0}table{width:100%;border-collapse:collapse;font-size:15px}
th,td{padding:9px;text-align:right;border-bottom:1px solid #dedfd7;overflow-wrap:anywhere}
th{background:#e8f0ea;color:#17463f}td:first-child,th:first-child{text-align:left;width:36%}
td:nth-child(2){font-weight:650;color:#13584c}em{font-style:normal;font-size:12px;color:#974017}
summary{cursor:pointer;color:#195c52;padding:10px 0}footer{color:#57706a;padding:10px 2px 30px}
@media(max-width:630px){section{padding:10px}th,td{font-size:13px;padding:7px 3px}td:first-child,th:first-child{width:30%}small{font-size:11px}h1{font-size:22px}}</style>
<header><div><h1>'''+title+'</h1><div class="grid">']
    for i, (name, files, s, values, settings) in enumerate(selected):
        stamp = NAME.match(files[0].stem)
        label = stamp[2] if stamp else name
        if stamp:
            label = "{}-{}-{} {}:{}:{}".format(label[:4],label[4:6],label[6:8],label[9:11],label[11:13],label[13:15])
        note = " · 记录可能不完整" if s.dropped or s.errors else ""
        out.append('<div class="card"><strong>{}　{}</strong>{}<small>{} 卷　·　{} 次有效编号按键　·　{} 次起招{}</small></div>'.format(
            ("最近一局", "前一局")[i], escape(s.version), escape(label), len(files), len(s.inputs), sum(s.starts.values()), note))
    out += ['</div></div></header><main><section><h2>先看这几项</h2>']
    if not two:
        out.append("<p>目前只有一局可用。先看本局分布，下一局有记录后再比较。</p>")
    elif not compared and different_rules:
        out.append("<p>两局版本号相同，但记录格式和战斗规则不同，请分别核对招式和参数。</p>")
    elif not compared:
        out.append("<p>两局版本标记相同，只能观察场次差异。</p>")
    if not latest.handling.config:
        out.append("<p>本局未记录详细参数快照，不能据此验证新设置的效果。</p>")
    tips = h.followup_notes()
    repeat_note = latest.repeat_note()
    if repeat_note:
        tips.append(repeat_note)
    if h.short:
        current = latest.release_grace_ms
        gained = [d for d in h.short if current < d <= 60]
        tip = f"蓄力容错 {fmt(current)} 毫秒。本局有 {len(h.short)} 次未蓄满松开。"
        if gained:
            largest = max(gained)
            minimum = next(ms for ms in range(5, 61, 5) if ms >= largest)
            tip += f"按原生蓄力计时，以 5 毫秒为步长试算，调至 {minimum} 毫秒即可额外覆盖 {len(gained)} 次。"
            if minimum < 60:
                tip += "再加到 60 毫秒，覆盖次数相同。"
            tip += "这只估算松键时机，原生冷却等条件仍可能阻止出招。"
        else:
            tip += "在可调范围内没有可额外覆盖的松键记录，建议保留当前设置。"
        tips.append(tip)
    if h.fourth_locks:
        tips.append(h.fourth_lock_note())
    if h.fourth:
        short = h.fourth.get("不足 200")
        long = h.fourth.get("至少 200")
        if short and long:
            tips.append("第三刀命中到第四刀横扫间隔不足 200 毫秒时，同一目标掉血 {}/{}，间隔更长时 {}/{}。"
                        "先查是否仍在受击保护内及目标是否离开刀刃，再评估第四刀等待上限。".format(
                            short["same"], short["n"], long["same"], long["n"]))
    if latest.flight_rounds:
        miss = [k for (k,b,u), ok in latest.survived.items() if ok and b == 2 and k in latest.flight_rounds
                and {2,3} <= latest.open_beats[k] and u not in latest.beat_ids[k][3]]
        if miss:
            known = [latest.pulse_gap[k, 3] for k in miss if (k, 3) in latest.pulse_gap]
            tips.append("狂暴第二段接第三段未续中 {} 组，{} 组有间距，其中 {} 组开判时锁定点已在刃外。"
                        "可先对照刃缘余量和外拉输入。切换目标时锁定点可能变化。".format(len(miss),len(known),sum(g>0 for g in known)))
    if not tips:
        tips.append("本局缺少足够的连续攻击、蓄力或目标记录，建议保留当前设置并采集相同敌人的实战数据。")
    out += ["<ul>", *["<li>"+escape(t)+"</li>" for t in tips], "</ul></section>"]
    out += ['<section><h2>实战读数</h2><p>时长显示中位数和第 95 百分位（P95）。比例显示分子和分母。'
            '少于 5 个样本只看个例，不计算差值。横线表示未观测到可比数据。</p>']
    heading = "<table><thead><tr><th>指标</th><th>最近一局</th>" + (
        "<th>前一局</th><th>本局减前局</th>" if two else "") + "</tr></thead><tbody>"

    def cell(item):
        if not item:
            return "<td>—</td>"
        val, n, unit, sub = item
        desc = ("P95 {} · {} 次".format(fmt(sub), n) if unit == "ms" else "{}/{}".format(sub,n))
        return "<td>{}{}<small>{}</small>{}</td>".format(fmt(val),unit,desc,"<em>小样本</em>" if n<5 else "")

    if rows or before:
        out.append(heading)
        for label in dict.fromkeys([*rows, *before]):
            item, prior = rows.get(label), before.get(label)
            delta = "—"
            if item and prior and min(item[1],prior[1])>=5:
                diff = round(item[0]-prior[0],2)
                delta = ("+" if diff>0 else "")+fmt(diff)+("ms" if item[2]=="ms" else " 个百分点")
            out.append("<tr><td>"+escape(label)+"</td>"+cell(item)+(cell(prior)+"<td>"+delta+"</td>" if two else "")+"</tr>")
        out.append("</tbody></table>")
    else:
        out.append("<p>还没有完整的可统计动作。</p>")
    for index, (_, _, session, _, _) in enumerate(selected):
        for title, lines in session.join_reports():
            out.append("<h3>" + ("最近一局", "前一局")[index] + " · " + title + "</h3>")
            out.extend("<p>" + escape(line) + "</p>" for line in lines)
    out.append("</section><section><h2>参数对照</h2>")
    def same(x,y):
        return x==y or (num(x) is not None and num(x)==num(y))
    def param_table(keys):
        out.append("<table><thead><tr><th>参数</th><th>最近一局</th>"+("<th>前一局</th>" if two else "")+"</tr></thead><tbody>")
        for k in keys:
            out.append("<tr><td>"+escape(k)+"</td><td>"+escape(cfg.get(k,"—"))+"</td>"+
                       ("<td>"+escape(oldcfg.get(k,"—"))+"</td>" if two else "")+"</tr>")
        out.append("</tbody></table>")
    keys = sorted(cfg.keys() | oldcfg.keys())
    changed = [k for k in keys if k in cfg and k in oldcfg and not same(cfg[k],oldcfg[k])]
    if changed:
        out.append("<p>两局都有记录且数值变化的参数共 {} 项。</p>".format(len(changed)))
        param_table(changed)
    elif two:
        out.append("<p>两局共同记录的参数中未见数值变化。缺失项不能视为保持原值。</p>")
    if keys:
        out.append("<details><summary>全部已知参数（{} 项）</summary>".format(len(keys)))
        param_table(keys)
        out.append("</details>")
    else:
        out.append("<p>日志未提供参数快照。</p>")
    out += ["<p>参数取自日志，毫秒项以 Ms 结尾。松键容错字段缺失时，2.33 及以后按 50 毫秒，旧版按 40 毫秒估计。</p></section>",
            "<footer>物理时钟下的按下到开判包含排队和招式移动。第四刀间隔按上一刀实际掉血时间计算。"
            "弹反按出刀时的目标编号分组，只有明确记录为 0 才算无目标。命中指发出大斩伤害请求。"
            "电锯分段按明确的起招来源归类，分母为各段实际开判轮数。"
            "狂暴续中只看上一段目标仍存活且下一段已开判的轮次，排除W＋I 电锯。"
            "试刀、敌人、场景和操作习惯均会影响读数。两局差值不能证明参数改动导致了变化。</footer></main></html>"]
    return "\n".join(out)



def default_path():
    return Path(os.environ.get("LOCALAPPDATA") or Path.home() / "AppData" / "Local") / "SilksongProfiles" / "SlyCombat"


def main():
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("path", type=Path, nargs="?", default=default_path(), help="日志目录或单个 CSV")
    parser.add_argument("--all", action="store_true", help="按时间顺序分析目录中所有会话")
    parser.add_argument("--window", type=float, default=3, help="标记前后各展示几秒，默认 3 秒")
    parser.add_argument("--compare", action="store_true", help="比较最近两局的手感数据，生成独立 HTML")
    parser.add_argument("--output", type=Path, help="写入 UTF-8 Markdown 或手感对照 HTML，默认输出到终端")
    args = parser.parse_args()
    if not math.isfinite(args.window) or args.window < 0:
        parser.error("--window 必须是非负有限秒数。")
    try:
        if args.compare and args.all:
            parser.error("--compare 仅比较最近两局，不能与 --all 同时指定。")
        if args.compare and args.output and args.output.suffix.lower() not in (".htm", ".html"):
            parser.error("--compare 请使用 .html 文件名。")
        report = compare_html(args.path) if args.compare else analyze(args.path, args.all, args.window)
        if args.output:
            if args.output.suffix.lower() == ".csv":
                parser.error("为避免覆盖原始日志，请使用 .md 等文件名。")
            args.output.parent.mkdir(parents=True, exist_ok=True)
            args.output.write_text(report, encoding="utf-8")
        else:
            print(report, end="")
    except (OSError, ValueError, csv.Error) as exc:
        parser.error(str(exc))


if __name__ == "__main__":
    main()
