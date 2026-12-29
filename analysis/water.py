"""Read-only SlyCombat comparison. Python 3.9+, standard library only.

python water.py                       # latest run of each of three recent versions
python water.py path/to/logs --detail # list candidate surface intervals too
python water.py ...-01.csv --json     # reads sibling parts of the same run
Times on charge events are elapsed play_ms from water_hold, not wall-clock time.
"""
import argparse
import csv
import json
import os
import re
import sys
from collections import Counter, defaultdict, namedtuple
from pathlib import Path


PART = re.compile(r"^(sly-\d{8}-\d{6}-\d+-[a-zA-Z0-9]+)-(\d+)\.csv$", re.I)
Sample = namedtuple("Sample", "step fixed scene flags held x y vx vy")
STROKE_FLAGS = {"locked|no_input", "locked|no_input|charging"}


def sessions(paths):
    groups = defaultdict(dict)
    for path in paths:
        path = path.resolve()
        if path.is_dir():
            files = path.glob("sly-*.csv")
        elif path.is_file():
            m = PART.match(path.name)
            files = path.parent.glob(m[1] + "-*.csv") if m else [path]
        else:
            raise FileNotFoundError(path)
        for item in files:
            m = PART.match(item.name)
            prefix, index = (m[1], int(m[2])) if m else (item.stem, 0)
            groups[item.parent / prefix][index] = item
    for name in sorted(groups, key=lambda p: p.name, reverse=True):
        parts = groups[name]
        if sorted(parts) != list(range(len(parts))):
            raise ValueError(f"分卷缺失，无法完整读取 {name}")
        yield [parts[i] for i in range(len(parts))]


def version(files):
    with files[0].open(encoding="utf-8-sig", newline="") as stream:
        first = next(csv.DictReader(stream), None)
        if first and first["event"] == "session":
            return first["reason"]
    raise ValueError(f"首行缺少 session 版本信息 {files[0]}")


def extra(row):
    return dict(s.split("=", 1) for s in row.split("|") if "=" in s)


def analyze(files, ver):
    # A candidate is a maximal, stationary-height lock followed by the
    # characteristic +1 Y jump-out and a jumping flag on the following tick.
    # Never bridge a missing physics step, a detach, or a change of room.
    report = dict(version=ver, files=[f.name for f in files], samples=0,
                  water_flags=0, dropped=0, malformed=0, entries=0)
    before = prev = jump = None
    stroke, intervals = [], []
    ground, movement, steps = Counter(), Counter(), Counter()
    rooms = defaultdict(Counter)
    hurt, hazard = Counter(), Counter()
    carries = []
    active = fired = None
    first_ms = None

    def record_exit(after):
        if (before is None or not stroke or abs(jump.y - stroke[-1].y - 1) > .01
                or min(abs(jump.vy - 10), abs(jump.vy - 16.65)) > .01
                or "jumping" not in after.flags
                or any(abs(t.y - stroke[0].y) > 1e-5 for t in stroke)):
            return
        window = stroke + [jump, after]
        started = "charging" in before.flags
        held = "attack" in before.held and all("attack" in t.held for t in window)
        kept = started and all("charging" in t.flags for t in window)
        intervals.append(dict(scene=jump.scene, first=stroke[0].step, last=stroke[-1].step,
                              y=stroke[0].y, samples=len(stroke), charging_before=started,
                              held=held, retained=kept))
        for t in stroke:
            movement[round(t.vx, 4)] += 1
        # Exclude the jump-out boundary. Verify actual displacement separately.
        for t, u in zip(stroke, stroke[1:]):
            if t.vx:
                steps[round(abs(u.x - t.x), 4), round(u.fixed - t.fixed, 2)] += 1

    for file in files:
        with file.open(encoding="utf-8-sig", newline="") as stream:
            rows = csv.reader(stream)
            header = next(rows)
            (event, reason, action, ident, info, scene, ms, play, fixed, step, flags,
             held, axis, x, y, vx, vy) = map(header.index, (
                "event", "reason", "action", "id", "extra", "scene", "ms", "play_ms",
                "fixed_ms", "step", "flags", "held", "axis_x", "x", "y", "vx", "vy"))
            for r in rows:
                if len(r) != len(header):
                    report["malformed"] += 1
                    before = prev = jump = None
                    stroke = []
                    continue
                last_ms = r[ms]
                e = r[event]
                if e == "sample":
                    report["samples"] += 1
                    t = Sample(int(r[step]), float(r[fixed]), r[scene], r[flags], r[held],
                               float(r[x]), float(r[y]), float(r[vx]), float(r[vy]))
                    if "water" in t.flags.split("|"):
                        report["water_flags"] += 1
                    if t.flags in ("ground", "ground|charging") and abs(float(r[axis])) == 1:
                        speed = round(abs(t.vx), 4)
                        ground[speed] += 1
                        rooms[t.scene][speed] += 1
                    if prev and (prev.scene != t.scene or t.step != prev.step + 1):
                        before = prev = jump = None
                        stroke = []
                    if jump:
                        record_exit(t)
                        jump, stroke = None, []
                    if t.flags in STROKE_FLAGS and t.vy == 0:
                        if not stroke:
                            before = prev
                        stroke.append(t)
                    elif stroke:
                        jump = t
                    prev = t
                elif e == "session":
                    first_ms = float(r[ms])
                    report["ground_rate"] = extra(r[info]).get("groundRate")
                elif e in ("scene", "stop"):
                    prev = before = jump = active = fired = None
                    stroke = []
                    if e == "scene":
                        report["entries"] += 1
                    else:
                        report["dropped"] += int(extra(r[info]).get("dropped", 0))
                elif e == "hurt":
                    hurt[r[reason]] += 1
                elif e == "damage_in" and "dead" in r[flags]:
                    data = extra(r[info])
                    hazard[f"{data.get('source')} → HP {data.get('after')}"] += 1
                elif e == "charge":
                    if r[reason] == "water_hold":
                        active = dict(id=r[ident], scene=r[scene], step=int(r[step]),
                                      play_ms=float(r[play]), events=[])
                        carries.append(active)
                    if active and active["id"] == r[ident]:
                        data = extra(r[info])
                        active["events"].append(dict(reason=r[reason],
                            dt_ms=round(float(r[play]) - active["play_ms"], 3),
                            timer_ms=data.get("timerMs"), required_ms=data.get("needMs")))
                        if r[reason] == "fired":
                            fired = active, float(r[play])
                        if r[reason] in ("cancel", "short", "fired", "tap"):
                            active = None
                elif e == "lost" and active and r[action] == "jump":
                    active.setdefault("jump_lost", []).append([r[ident], r[reason]])
                elif e == "press" and r[action] == "attack":
                    fired = None
                elif e == "damage_out" and fired:
                    # Temporal association only. Damage rows lack an attack ID.
                    carry, at = fired
                    delay = float(r[play]) - at
                    if 0 <= delay <= 250 and carry["scene"] == r[scene]:
                        data = extra(r[info])
                        carry["next_damage"] = dict(delay_ms=round(delay, 3),
                            source=data.get("source"), target=r[action], loss=data.get("loss"))
                    fired = None
    charged = [i for i in intervals if i["charging_before"]]
    held = [i for i in charged if i["held"]]
    report.update(seconds=round((float(last_ms)-first_ms)/1000, 3),
                  ground_mode=ground.most_common(1), surface_strokes=len(intervals),
                  surface_rooms=Counter(i["scene"] for i in intervals),
                  ground_by_surface_room={i["scene"]:rooms[i["scene"]] for i in intervals},
                  vx=movement, dx_per_step=[[d, dt, n] for (d, dt), n in steps.most_common()],
                  charging_in=len(charged), held=len(held),
                  retained=sum(i["retained"] for i in held), water_hold=carries,
                  intervals=intervals, hurt=hurt, damage_with_dead_flag=hazard)
    return report


def counts(values):
    return "、".join(f"{k} × {n}" for k, n in values.items()) or "无"


def show(r, detail):
    print(f"\n{r['version']}  {' + '.join(r['files'])}")
    print(f"  {r['seconds']} 秒，{r['samples']} 采样，{r['entries']} 次进入场景，"
          f"丢行 {r['dropped']}，格式异常 {r['malformed']}")
    print(f"  地速倍率 {r['ground_rate']}，普通地面定向速度众数 {counts(dict(r['ground_mode']))}")
    print(f"  water 标志 {r['water_flags']} 帧，明确 water_hold {len(r['water_hold'])} 次")
    for c in r["water_hold"]:
        events = " → ".join(f"{e['reason']} (+{e['dt_ms']} ms, 计时 {e['timer_ms']} ms)"
                            for e in c["events"])
        print(f"    #{c['id']} {c['scene']} step {c['step']}  {events}")
        if c.get("jump_lost"):
            print("      同期跳跃排队失效", c["jump_lost"])
        hit = c.get("next_damage")
        if hit:
            print(f"      出招后 {hit['delay_ms']} ms 首次伤害 {hit['source']} → "
                  f"{hit['target']}，损血 {hit['loss']}（仅按时间关联）")
    print(f"  推断跳出水面 {r['surface_strokes']} 段，{counts(r['surface_rooms'])}")
    if r["surface_strokes"]:
        for room, ground in r["ground_by_surface_room"].items():
            print(f"    {room} 同房普通地面速度 {counts(ground)}")
        print(f"    水面共 {sum(r['vx'].values())} 采样，vx {counts(r['vx'])}")
        print("    非零横移步长", "、".join(
            f"{dx}/{dt} ms × {n}" for dx, dt, n in r["dx_per_step"]))
        print(f"    入水前蓄力 {r['charging_in']} 段，持续按攻击 {r['held']} 段，"
              f"保持蓄力至跳出第二步 {r['retained']} 段")
    if detail:
        for i in r["intervals"]:
            print(f"    {i['scene']} {i['first']}–{i['last']}  y={i['y']}  "
                  f"蓄力={i['charging_before']}  持续按键={i['held']}  连续蓄力={i['retained']}")
    print(f"  hurt {counts(r['hurt'])}，带 dead 标记的受伤 {counts(r['damage_with_dead_flag'])}")


def main():
    if hasattr(sys.stdout, "reconfigure") and not sys.stdout.isatty():
        sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="只读比较 SlyCombat 日志的水面速度与跨水蓄力")
    parser.add_argument("paths", nargs="*", type=Path, help="日志目录或 CSV 分卷")
    parser.add_argument("--count", type=int, default=3, help="最近不同版本数，默认 3")
    parser.add_argument("--all", action="store_true", help="包含重复版本的所有会话")
    parser.add_argument("--detail", action="store_true", help="列出推断水面区间")
    parser.add_argument("--json", action="store_true", help="将完整统计输出为 JSON")
    args = parser.parse_args()
    if args.count <= 0:
        parser.error("--count 需要正整数")
    if not args.paths:
        if "LOCALAPPDATA" not in os.environ:
            parser.error("请指定 CSV 路径或日志目录")
        args.paths = [Path(os.environ["LOCALAPPDATA"]) / "SilksongProfiles" / "SlyCombat"]
    explicit = all(p.is_file() for p in args.paths)
    results, versions = [], set()
    try:
        for files in sessions(args.paths):
            ver = version(files)
            if not (args.all or explicit) and ver in versions:
                continue
            results.append(analyze(files, ver))
            versions.add(ver)
            if not (args.all or explicit) and len(versions) >= args.count:
                break
    except (OSError, ValueError, csv.Error, KeyError) as exc:
        parser.error(str(exc))
    if not results:
        parser.error("没有可读取的 SlyCombat 日志")
    if args.json:
        print(json.dumps(results, ensure_ascii=False, indent=2))
    else:
        for result in results:
            show(result, args.detail)
        print("\n推断水面段取连续锁控、定高、竖速为零，随后升高 1 单位且竖速为 10 或 16.65，"
              "第二步为 jumping。此法不覆盖未跳出水面的情形。")
        print("charging 只表示状态连续。计时器数值见 water_hold 事件链。"
              "伤害标记不能单独确认阵亡、挑战或倒地动画。")


if __name__ == "__main__":
    main()
