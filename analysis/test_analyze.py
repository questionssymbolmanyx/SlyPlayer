"""用临时合成 CSV 验证分析器，无需启动游戏或读取真实日志。"""
import csv
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

import analyze


COLUMNS = ("ms,play_ms,fixed_ms,frame,step,event,action,id,reason,skill,stage,stage_ms,"
           "blade,queued,flags,held,axis_x,axis_y,face,x,y,vx,vy,target_dx,target_dy,"
           "attack_cd,dash_cd,attack_age,kis_queue,queue_steps,dt_ms,scale,scene,phase,extra").split(",")


def row(ms, event, action="", key=0, why="", **kwargs):
    values = dict(ms=ms, play_ms=ms, fixed_ms=ms, event=event, action=action,
                  id=key, reason=why, stage="Idle", scene="练习,房", scale=1)
    values.update(kwargs)
    return values


class AnalysisTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.base = Path(tmp.name)
        self.folder = self.base / "SilksongProfiles" / "SlyCombat"
        self.folder.mkdir(parents=True)

    def log(self, *events, day=24, part=0):
        path = self.folder / "sly-202612{:02}-155530-002-ABC123-{:02}.csv".format(day, part)
        with path.open("w", encoding="utf-8", newline="") as f:
            writer = csv.DictWriter(f, fieldnames=COLUMNS)
            writer.writeheader()
            writer.writerows(events)
        return path

    def command(self, *args):
        return subprocess.run([sys.executable, "-B", str(Path(analyze.__file__).resolve()), *args],
                              env=dict(os.environ, LOCALAPPDATA=str(self.base)),
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, encoding="utf-8")

    def test_handling_controls_and_charge_use_native_timer(self):
        report = analyze.analyze(self.log(
            row(1, "feel_config", "InputFeel", extra="TapMs=200|ReleaseGraceMs=50"),
            row(2, "route", "attack", 1, "blocked", flags="locked|no_input"),
            row(3, "feel_gate", "attack", 1, "blocked", extra="remainMs=-1"),
            row(4, "feel_gate", "attack", 2, "full", stage="Follow2", extra="remainMs=40|comboMs=82"),
            row(5, "charge", "attack", 3, "short", extra="heldMs=415|timerMs=400.01|needMs=450"),
            row(6, "charge", "attack", 4, "short", extra="heldMs=430|needMs=450"),
            row(7, "mark", key=1)))
        self.assertIn("ReleaseGraceMs=50", report)
        self.assertIn("攻击 · full · Follow2 | 40.0 / 40.0 / 40.0（1） | 1/1", report)
        self.assertIn("连段剩余　82.0", report)
        self.assertIn("0、0、1、1 次达到对应释放门槛", report)
        self.assertIn("按键窗口 #2", report)

    def test_release_features_use_session_format_instead_of_version_order(self):
        for version, metadata in (("1.0.0", "format=1"), ("1.0.1", "guardRepeatWindowMs=60"),
                                  ("1.1.0", "guardSettleMs=60"), ("2.72.3", "directionalI=True")):
            with self.subTest(version=version, metadata=metadata):
                s = analyze.Session()
                s.read([self.log(row(1, "session", "SlyPlayer", why=version, extra=metadata))])
                self.assertEqual(s.version, version)
                self.assertTrue(s.handling.multi_dive and s.handling.track_pairs)
                self.assertTrue(s.chase_enabled)
                self.assertEqual(s.air_keys, {"I"})
                self.assertEqual((s.cyclone_limit, s.guard_grace_ms, s.guard_lead_ms,
                                  s.guard_swing_lead_ms, s.release_grace_ms), (1250, 180, 60, 120, 50))

    def test_release_does_not_override_live_parameters_or_old_logs(self):
        archived = analyze.Session()
        archived.read([self.log(row(1, "session", why="1.0.0", extra="fixed=20"),
                                row(2, "press", "attack", 1), day=22)])
        self.assertFalse(archived.handling.multi_dive or archived.handling.track_pairs or archived.chase_enabled)
        self.assertEqual((archived.cyclone_limit, archived.guard_grace_ms, archived.air_keys),
                         (2250, 60, {"R"}))
        current = analyze.Session()
        current.read([self.log(row(1, "session", why="1.0.0",
            extra="format=1|guardGraceMs=210|guardLeadMs=44|guardSwingLeadMs=100|releaseGraceMs=0"),
            row(2, "press", "attack", 1), day=23)])
        self.assertEqual((current.guard_grace_ms, current.guard_lead_ms,
                          current.guard_swing_lead_ms, current.release_grace_ms), (210, 44, 100, 0))
        page = analyze.compare_html(self.folder)
        self.assertIn("最近一局　1.0.0", page)
        self.assertIn("两局版本号相同，但记录格式和战斗规则不同", page)
        self.assertNotIn("2.72.3", page)

    def test_configurable_grace_zero_new_default_and_known_version(self):
        for version, metadata, expected in (
                ("2.33.0", "releaseGraceMs=0", 0), ("2.33.0", "releaseGraceMs=55", 55),
                ("2.33.0", "", 50), ("2.32.0", "", 40), ("2.31.1", "releaseGraceMs=40", 40)):
            report = analyze.analyze(self.log(
                row(1, "session", "SlyPlayer", why=version, extra=metadata),
                row(2, "charge", "attack", 7, "grace"),
                row(3, "charge", "attack", 7, "fired")))
            self.assertIn(f"{expected} 毫秒松键容错记录 1 条，其中 1 条随后有同编号", report)

    def test_compare_grace_uses_minimum_five_ms_step_with_full_gain(self):
        for current, timer, expected in ((40, 400.001, 50), (40, 400, 50), (50, 395.5, 55), (55, 390, 60)):
            with self.subTest(current=current, timer=timer):
                page = analyze.compare_html(self.log(
                    row(1, "session", why="2.33.0", extra=f"releaseGraceMs={current}"),
                    row(2, "charge", "attack", 1, "short", extra=f"needMs=450|timerMs={timer}|heldMs=440"),
                    row(3, "charge", "attack", 2, "short", extra=f"needMs=450|timerMs={449-current}"),
                    row(4, "charge", "attack", 3, "short", extra="needMs=450|timerMs=389")))
                self.assertIn(f"调至 {expected} 毫秒即可额外覆盖 2 次", page)
                self.assertEqual("再加到 60 毫秒，覆盖次数相同" in page, expected < 60)

    def test_compare_grace_no_recommendation_when_no_extra_gain(self):
        for current in (50, 60):
            page = analyze.compare_html(self.log(
                row(1, "session", why="2.33.0", extra=f"releaseGraceMs={current}"),
                row(2, "charge", "attack", 1, "short", extra="needMs=450|timerMs=400"),
                row(3, "charge", "attack", 2, "short", extra="needMs=450|timerMs=389.99")))
            self.assertIn("没有可额外覆盖的松键记录，建议保留当前设置", page)
            self.assertNotIn("调至", page)

    def test_compare_html_empty_single_escape_and_cli(self):
        with self.assertRaises(ValueError):
            analyze.compare_html(self.folder)
        self.log(row(1, "session", "SlyPlayer", why='2.33.0<script>x</script>'),
                 row(2, "feel_config", "Flight", extra="A<b>=q&<svg>"),
                 row(3, "press", "attack", 1), row(4, "begin", "First", 1),
                 row(14, "blade", "First", 1, blade="One"), row(15, "end", "First", 1))
        page = analyze.compare_html(self.folder)
        self.assertTrue(page.startswith("<!doctype html>"))
        self.assertIn("目前只有一局可用", page)
        self.assertIn("小样本", page)
        self.assertIn("A&lt;b&gt;", page)
        self.assertIn("q&amp;&lt;svg&gt;", page)
        self.assertNotIn("<script>", page)
        self.assertNotIn("http", page)
        dest = self.base / "报告" / "手感对照.html"
        cmd = self.command("--compare", "--output", str(dest))
        self.assertEqual(cmd.returncode, 0, cmd.stderr)
        self.assertEqual(dest.read_text("utf-8"), page)
        self.assertNotEqual(self.command("--compare", "--output", str(self.base / "bad.csv")).returncode, 0)
        self.assertNotEqual(self.command("--compare", "--all").returncode, 0)

    def test_compare_html_selects_whole_sessions_skips_empty_and_has_deltas(self):
        self.log(row(0, "press", "attack", 1), row(1, "session", why="skipme"), day=21)
        for day, version, delay in ((22, "2.32.0", 50), (23, "2.33.0", 70)):
            self.log(row(0, "session", "SlyPlayer", why=version, extra="sawSpeed=4"),
                     row(2, "feel_config", "Flight", extra=f"SawSpeed=4.0|FirstGapPct={delay}"),
                     row(3, "press", "attack", 1), day=day)
            events = []
            for i in range(1, 6):
                begin = i*200
                if i > 1:
                    events.append(row(begin-1, "press", "attack", i))
                events += [row(begin, "begin", "First", i, "direct"),
                           row(begin+delay, "blade", "First", i, blade="One"),
                           row(begin+delay+10, "end", "First", i, "complete")]
            fragment = self.log(*events, day=day, part=1)
        self.log(row(0, "session", why="empty"), day=24)
        page = analyze.compare_html(self.folder)
        self.assertNotIn("skipme", page)
        self.assertNotIn("empty", page)
        self.assertLess(page.index("2.33.0"), page.index("2.32.0"))
        self.assertEqual(page.count("2 卷"), 2)
        self.assertIn("FirstGapPct</td><td>70</td><td>50", page)
        self.assertIn("ReleaseGraceMs</td><td>50</td><td>40", page)
        self.assertIn("数值变化的参数共 2 项", page)
        self.assertIn("+20ms", page)
        single = analyze.compare_html(fragment)
        self.assertIn("目前只有一局可用", single)
        self.assertIn("5 次有效编号按键", single)
        self.assertIn("2 卷", single)

    def test_handling_no_cross_scene_or_pause_and_fixed_clock(self):
        report = analyze.analyze(self.log(
            row(1, "press", "attack", 1), row(100, "scene"),
            row(120, "begin", "Second", 1, "chain", fixed_ms=20),
            row(460, "blade", "Second", 1, blade="Three", fixed_ms=240),
            row(490, "cancel", "Second", 1, "dash", fixed_ms=260),
            row(500, "press", "attack", 2), row(600, "pause"), row(900, "resume"),
            row(1000, "begin", "First", 2, "direct", stage="Approach"),
            row(1001, "cancel", "First", 2, "jump")))
        self.assertIn("第二刀 · 连按 | 1 | 0 | 1 | — | 220.0", report)
        self.assertIn("第一刀 · 突进 | 1 | 1 | 1 | —", report)

    def test_recovery_counts_windows_not_repeated_colliders_or_unrelated_damage(self):
        self.log(
            row(0, "quick_recovery", why="loss", frame=1, extra="amount=1|windowMs=120"),
            row(300, "quick_recovery", why="ready", frame=20, extra="windowMs=120"),
            row(300, "quick_recovery", why="blocked", frame=20, extra="amount=1|source=BallSlash"),
            row(302, "quick_recovery", why="blocked", frame=21, extra="amount=1|source=BallSlash"),
            row(303, "damage_in", why="hazard_1", frame=21, extra="loss=0"),
            row(420, "damage_in", why="hazard_1", frame=28, extra="loss=1"),
            row(800, "quick_recovery", why="ready", frame=44, extra="windowMs=120"),
            row(801, "damage_in", why="hazard_1", frame=44, extra="loss=1"),
            row(850, "quick_recovery", why="ready", frame=48, extra="windowMs=120"),
            row(851, "pause"), row(855, "resume"),
            row(860, "damage_in", why="hazard_1", frame=49, extra="loss=1"),
            row(960, "quick_recovery", why="ready", frame=57, extra="windowMs=120"),
            row(980, "damage_in", why="hazard_4", frame=58, extra="loss=1"),
            row(990, "damage_in", why="hazard_1", frame=59, extra="loss=1"),
            row(995, "mark", key=1))
        report = analyze.analyze(self.folder)
        self.assertIn("快速扣血 1 次，恢复保护开启 4 次", report)
        self.assertIn("拦截 2 次来袭，关联到 1 个保护窗口", report)
        self.assertIn("实际扣血 1 次，其中恢复控制同帧 1 次", report)
        self.assertIn("source=BallSlash", report)
        compare = analyze.compare_html(self.folder)
        self.assertIn("快速扣血 · 恢复后窗口内普通接触掉血", compare)
        self.assertIn("1/4", compare)

    def test_recovery_quick_loss_precedes_hp_record_across_log_parts(self):
        self.log(row(0, "session", why="2.66.0"),
                 row(1, "quick_recovery", why="loss", frame=10),
                 row(1, "damage_in", why="hazard_4096", frame=10, extra="loss=1"),
                 row(203, "quick_recovery", why="ready", frame=40, extra="windowMs=120"),
                 row(203, "quick_recovery", why="blocked", frame=40, extra="source=Rising Slash"),
                 row(249, "quick_recovery", why="loss", frame=43, play_ms=220.915))
        self.log(row(249, "damage_in", why="hazard_4096", frame=43, play_ms=220.915, extra="loss=1"),
                 row(250, "damage_in", why="hazard_4096", frame=43, play_ms=220.915, extra="loss=1"),
                 row(452, "quick_recovery", why="ready", frame=65, extra="windowMs=120"), part=1)
        text = analyze.analyze(self.folder)
        self.assertIn("快速扣血 2 次，恢复保护开启 2 次", text)
        self.assertIn("窗口内普通接触实际扣血 0 次", text)
        self.assertIn("恢复窗口内再次快速扣血（hazard_4096）1 次，合计 1 点", text)
        self.assertIn("恢复至再次扣血的游戏时间为 17.9 / 17.9 / 17.9（1）", text)
        self.assertNotIn("次确认来自同一敌招", text)
        self.assertNotIn("同一敌招重复发动被拦截", text)
        page = analyze.compare_html(self.folder)
        self.assertIn("快速扣血 · 恢复窗口内再次快速扣血", page)
        self.assertIn("1/2", page)

    def test_recovery_reentry_does_not_consume_or_extend_contact_window(self):
        entry = "windowMs=40|source=Rising Slash|uid=456|afterMs=18|route=double_strike"
        self.log(row(0, "session", why="2.67.0"),
                 row(1, "quick_recovery", why="ready", frame=1, extra="windowMs=120"),
                 row(1, "quick_recovery", why="blocked", frame=1, extra="source=Rising Slash|paired=1"),
                 row(19, "quick_recovery", why="reentry_blocked", frame=2, extra=entry),
                 row(20, "damage_in", why="hazard_4096", frame=2, extra="loss=0"),
                 row(75, "quick_recovery", why="blocked", frame=5, extra="source=Other"),
                 row(99, "damage_in", why="hazard_1", frame=7, extra="loss=1"),
                 row(200, "quick_recovery", why="ready", frame=15),
                 row(308, "quick_recovery", why="reentry_blocked", frame=20, extra=entry),
                 row(320, "damage_in", why="hazard_4096", frame=22, extra="loss=1"),
                 row(321, "mark", key=1))
        text = analyze.analyze(self.folder)
        for phrase in ("共拦截 2 次来袭，关联到 1 个保护窗口", "普通接触实际扣血 1 次",
                       "恢复窗口内再次快速扣血（hazard_4096）0 次", "普通接触拦截 2 次，其中 1 次确认来自同一敌招",
                       "同一敌招重复发动被拦截 2 次。拦截窗口为 40 毫秒", "来源为Rising Slash × 2",
                       "uid=456", "paired=1", "afterMs=18", "route=double_strike"):
            self.assertIn(phrase, text)
        page = analyze.compare_html(self.folder)
        self.assertIn("快速扣血 · 普通接触拦截确认同源", page)
        self.assertIn("快速扣血 · 拦截重复发动的恢复窗口", page)
        self.assertIn("快速扣血 · 同一敌招重复发动被拦截的间隔", page)

    def test_recovery_requires_real_hp_loss_and_resets_on_break(self):
        self.log(row(0, "quick_recovery", why="ready", frame=1),
                 row(3, "quick_recovery", why="loss", frame=2, extra="amount=1"),
                 row(3, "damage_in", why="hazard_4096", frame=2, extra="loss=0"),
                 row(9, "damage_in", why="hazard_4096", frame=3, extra="loss=1"),
                 row(100, "quick_recovery", why="ready", frame=10),
                 row(101, "quick_recovery", why="loss", frame=11),
                 row(101, "pause"), row(101, "resume"),
                 row(101, "damage_in", why="hazard_4096", frame=11, extra="loss=1"),
                 row(200, "quick_recovery", why="ready", frame=20),
                 row(222, "damage_in", why="hazard_4096", frame=22, extra="loss=2"),
                 row(222, "quick_recovery", why="loss", frame=22))
        text = analyze.analyze(self.folder)
        self.assertIn("恢复窗口内再次快速扣血（hazard_4096）1 次，合计 2 点", text)
        self.assertIn("恢复至再次扣血的游戏时间为 22.0 / 22.0 / 22.0（1）", text)

    def test_third_rechecks_are_outcomes_not_additional_damage_records(self):
        self.log(*[row(i, "third_recheck", "Third", 7, why, extra=f"beat={beat}|uid=1")
                   for i, (beat, why) in enumerate([(2, "outside"), (2, "loss"), (2, "no_loss"),
                                                   (2, "gone"), (3, "loss"), (1, "loss"), (2, "pending")])])
        report = analyze.analyze(self.folder)
        self.assertIn("第2段复查 4 次，目标已离开 1 次。在刀内重新判定 3 次，实际掉血 1 次，未掉血 1 次，目标消失 1 次", report)
        self.assertIn("第3段复查 1 次", report)
        self.assertNotIn("第1段复查", report)
        self.assertNotIn("敌方血量下降 2 次", report)
        self.assertIn("第三刀第2段 · 复查后掉血", analyze.compare_html(self.folder))

    def test_fourth_aim_matches_once_per_move_and_tracks_original_target(self):
        records = []
        for i in range(4):
            s=i*500
            records.extend([row(s, "begin", "Plunge", 9, "spin_link"),
                            row(s+1, "fourth_aim", "Plunge", 9, "assist", extra="uid=10|from=1|to=1|travel=0.2"),
                            row(s+3, "fourth_aim", "Plunge", 9, "turn", extra="uid=10|from=1|to=-1|travel=0.3")])
            if i==3:
                records.append(row(s+5, "cancel", "Plunge", 9, "dash"))
                continue
            records.extend([row(s+10, "stage", "Impact", 9), row(s+10, "blade", "Plunge", 9, blade="Two"),
                            row(s+20, "damage_out", "Boss", 9, skill="Plunge", stage="Impact",
                                extra=f"uid={11 if i==1 else 10}|loss={0 if i==2 else 5}"),
                            row(s+320, "end", "Plunge", 9, "complete")])
        report = analyze.analyze(self.log(*records))
        for label in ("全部", "横移辅助", "自动转向"):
            self.assertIn(f"第四刀落点 · {label} 4 刀，开判 3 刀，实际掉血 2/3（67%），同目标掉血 1/3",report)
        self.assertIn("第四刀落点 · 自动转向同目标掉血", analyze.compare_html(self.folder))

    def test_plunge_early_damage_does_not_inflate_impact(self):
        records = [row(0,"parry_i","Parry",1,"catch"), row(2,"parry_lock","Parry",1,"visible")]
        for i, hit in enumerate(("Stab","Impact","miss","repeat")):
            s = 100+i*650
            records.extend([row(s,"begin","Plunge",2,"air_plunge"),
                row(s+5,"stage","Stab",2,extra="air|fourth"),
                row(s+5,"blade","Plunge",2,blade="Dive")])
            if hit in ("Stab","repeat"):
                records.append(row(s+20,"damage_out","Boss",2,skill="Plunge",stage="Stab",
                    extra="uid=91|source=Slash|loss=48|diveHit=fall|fourth=1"))
            records.extend([row(s+80,"stage","Impact",2),row(s+80,"blade","Plunge",2,blade="Two")])
            if hit!="miss":
                records.append(row(s+90,"damage_out","Boss",2,skill="Plunge",stage="Impact",
                    extra=f"uid={91 if hit=='repeat' else 92}|source=Slash|loss=48|diveHit=land|fourth=1"))
            records.append(row(s+400,"end","Plunge",2,"complete"))
        report = analyze.analyze(self.log(*records))
        self.assertIn("第四刀共开判 4 次，下落中先命中 2 次，落地才命中 1 次，未记到扣血 1 次，同一招同一血量池重复扣血 1 次", report)
        self.assertIn("补锁可见敌人",report)

    def test_dive_four_parts_count_one_hit_per_move_and_part(self):
        records = [row(0, "session", "SlyPlayer", why="2.64.0"), row(1, "press", "art", 1)]
        for i, origin in enumerate(("special", "special", "plunge_second", "air_plunge", "spin_link")):
            s = 1000*i + 10
            records.append(row(s, "begin", "Plunge", 1, origin))
            for clock, stage, blade, hit, beat in (
                    (40, "Leap", "Launch", "launch", 1), (300, "Stab", "Dive", "fall", 1),
                    (360, "Stab", "Dive", "fall", 2), (440, "Impact", "Two", "land", 1)):
                if i >= 3 and stage == "Leap":
                    continue
                if beat == 1:
                    records += [row(s+clock, "stage", stage, 1, extra="air|fourth" if i==4 else ""),
                                row(s+clock, "blade", "Plunge", 1, blade=blade)]
                if i == 1 or (i == 2 and hit != "launch") or (i == 3 and beat == 2):
                    continue
                for uid in (9, 10):
                    records.append(row(s+clock+1, "damage_out", "Boss", 1, skill="Plunge", stage=stage,
                        extra=f"uid={uid}|source=Slash|loss={42 if hit=='land' else 14}|diveHit={hit}"
                              f"|diveBeat={beat}|fourth={int(i==4)}"))
            records.append(row(s+450, "end", "Plunge", 1, "complete"))
        records.append(row(s+451, "mark", key=1))
        report = analyze.analyze(self.log(*records))
        self.assertIn("| 起手方式 | 起跳 | 下落第一击 | 下落第二击 | 落地横扫 |", report)
        self.assertIn("| 地面 ↓＋I | 1/2（50%） | 1/2（50%） | 1/2（50%） | 1/2（50%） |", report)
        self.assertIn("| 第二刀接 ↓＋I | 1/1（100%） | 0/1（0%） | 0/1（0%） | 0/1（0%） |", report)
        self.assertIn("| 空中 ↓＋I | — | 1/1（100%） | 0/1（0%） | 1/1（100%） |", report)
        self.assertIn("| 第四刀 | — | 1/1（100%） | 1/1（100%） | 1/1（100%） |", report)
        self.assertIn("起跳时先命中 2 次，下落中先命中 1 次，落地才命中 0 次，未记到扣血 1 次", report)
        self.assertIn("同一血量池同一段重复扣血 0 次", report)
        self.assertNotIn("重复扣血 1 次", report)
        self.assertIn("坠地攻击 · 下落第二击", report)
        page = analyze.compare_html(self.folder)
        self.assertIn("第四刀 · 下落第二击命中", page)
        self.assertIn("第二刀接 ↓＋I · 起跳命中", page)
        self.assertNotIn("空中 ↓＋I · 起跳命中", page)

    def test_dive_segment_without_header_distinguishes_duplicates_and_other_sources(self):
        records = [row(1, "begin", "Plunge", 3, "air_plunge"), row(2, "blade", "Plunge", 3, blade="Dive")]
        for i, (source, loss, hit, beat) in enumerate((("AltSlash",14,"fall",1), ("AltSlash",14,"fall",1),
                ("Sharp Shadow",42,"fall",2), ("Slash",0,"fall",2), ("Slash",42,"land",1),
                ("Slash",14,"fall",3))):
            records.append(row(10+i, "damage_out", "Boss", 3, skill="Plunge", stage="Stab",
                extra=f"uid=8|source={source}|loss={loss}|diveHit={hit}|diveBeat={beat}|fourth=0"))
        records.extend([row(100,"cancel","Plunge",3,"dash"),
                        row(120,"options",extra="damage=False"), row(130,"begin","Plunge",3,"air_plunge"),
                        row(140,"blade","Plunge",3,blade="Dive"), row(200,"end","Plunge",3)])
        report = analyze.analyze(self.log(*records))
        self.assertIn("同一血量池同一段重复扣血 1 次", report)
        self.assertIn("| 空中 ↓＋I | — | 1/1（100%） | 0/1（0%） | — |", report)

    def test_fourth_hit_gap_uses_uid_and_positive_loss(self):
        records = []
        for n in range(4):
            s = n*1200
            a = n*2+1
            dt = (160, 199.99992, 160, 260)[n]
            records.extend([row(s, "begin", "Third", a, "chain"),
                            row(s+10, "blade", "Third", a, blade="Spin"),
                            row(s+20, "damage_out", "Boss", a, skill="Third", stage="Rise",
                                extra="uid=7|loss=10|after="+("0" if n==2 else "25")),
                            row(s+40, "end", "Third", a, "to_plunge"),
                            row(s+40, "begin", "Plunge", a+1, "spin_link"),
                            row(s+40, "stage", "Stab", a+1, extra="air|fourth")])
            v = s+20+dt
            records.extend([row(v, "stage", "Impact", a+1),
                            row(v, "blade", "Plunge", a+1, blade="Two"),
                            row(v+1, "damage_out", "Boss", a+1, skill="Plunge", stage="Impact",
                                extra="uid={}|loss={}".format(8 if n==3 else 7, 0 if n==0 else 10)),
                            row(v+2, "feel_touch", "Plunge", a+1, "evade", extra="fourth=1|evadeMs=20"),
                            row(v+4, "feel_touch", "Plunge", a+1, "evade" if n==0 else "loss",
                                extra="fourth=1|evadeMs=18"),
                            row(v+280, "route", "attack", 90, "plunge_lock", stage="Recover"),
                            row(v+340, "end", "Plunge", a+1, "complete")])
        report = analyze.analyze(self.log(*records))
        self.assertIn("不足 200 | 1 | 0/1（0%） | 0/1", report)
        self.assertIn("至少 200 | 2 | 2/2（100%） | 1/2", report)
        self.assertIn("无可比记录 | 1 | 1/1", report)
        self.assertIn("第四刀 | 4 | 3 | 1 | 20.0", report)
        self.assertIn("被锁 4 次，其中 4 次距收招不超过 80", report)
        self.assertIn("4 次 J 落在收招前 80 毫秒内", report)

    def test_fourth_lock_intervals_disjoint_with_clock_tolerance(self):
        records = []
        for i, wait in enumerate([40, 40.01, 40.011, 50, 60, 60.01, 60.011, 80.01, 80.011] + [90]*10):
            s = i * 500
            records.extend([row(s, "begin", "Plunge", i+1, "spin_link"),
                            row(s+20, "stage", "Impact", i+1, extra="air|fourth"),
                            row(s+360-wait, "route", "attack", 100+i, "plunge_lock", stage="Recover"),
                            row(s+360, "end", "Plunge", i+1, "complete")])
        # Exclude an unrelated plunge and a fourth attack without a recorded end.
        records.extend([row(10000, "begin", "Plunge", 20, "press"),
                        row(10020, "stage", "Impact", 20),
                        row(10300, "route", "attack", 120, "plunge_lock", stage="Follow1"),
                        row(10360, "end", "Plunge", 20, "complete"),
                        row(10500, "begin", "Plunge", 21, "spin_link"),
                        row(10520, "stage", "Impact", 21, extra="air|fourth"),
                        row(10800, "route", "attack", 121, "plunge_lock", stage="Follow1")])
        path = self.log(*records)
        md, page = analyze.analyze(path), analyze.compare_html(path)
        for report in (md, page):
            self.assertIn("被锁 19 次，其中 8 次距收招不超过 80 毫秒", report)
            self.assertIn("40 毫秒内 2 次，超过 40 至 60 毫秒 4 次，超过 60 至 80 毫秒 2 次", report)
            self.assertIn("后摇不缓存 J，提前收招也不保证能接下一刀", report)
        self.assertIn("8 次 J 落在收招前 80 毫秒内", md)
        self.assertIn("第四刀 · 锁定 J 距收招 40 毫秒内", page)

    def test_dash_response_and_turn_observation(self):
        report = analyze.analyze(self.log(
            row(0, "press", "dash", 1), row(1, "accept", "dash", 1, "HeroDash"),
            row(20, "sample", flags="ground|dashing", vx=-28, vy=0),
            row(230, "direction", "move", flags="ground", axis_x=-1, vx=16),
            row(250, "sample", flags="ground", axis_x=-1, vx=-14),
            row(290, "direction", "move", flags="ground", axis_x=1, vx=-14),
            row(400, "sample", flags="ground", axis_x=1, vx=14),
            row(420, "direction", "move", flags="ground|locked", axis_x=-1, vx=14)))
        self.assertIn("首次观测冲刺 20.0", report)
        self.assertIn("地面自由移动 | 1/2（50%） | 20.0", report)

    def test_saw_third_diagnostics_and_motion_stay_in_origin(self):
        events = []
        for n, mode in enumerate(["phase2", "stationary", "phase2"]):
            t = n*600
            events.extend([row(t, "begin", "Rage", 0, mode),
                           row(t+200, "rage_pulse", "Rage", 0, "open", extra="round=1|beat=2"),
                           row(t+220, "damage_out", "Boss", 0, extra="round=1|beat=2|uid=3|after=100|loss=20"),
                           row(t+430, "feel_motion", "Rage", 0, stage="Frenzy",
                               extra="inX=1|inY=0|preX=1|preY=0|wantX=5|wantY=0|vx=4|vy=0|blockX=0"),
                           row(t+440, "rage_pulse", "Rage", 0, "open", held="attack", axis_x=-1, axis_y=0,
                               extra="round=1|beat=3|gap=5.4|reach=5.1|rimX=5|rimY=2|secondAlive=1|reacquired=1"),
                           row(t+450, "feel_touch", "Rage", 0, "evade", extra="beat=3|round=1|evadeMs=10"),
                           row(t+470, "feel_touch", "Rage", 0, "loss" if n==2 else "unchanged",
                               extra="beat=3|round=1|evadeMs=10")])
            if n==2:
                events.append(row(t+471, "damage_out", "Boss", 0, extra="round=1|beat=3|uid=3|after=90|loss=10"))
            events.append(row(t+500, "end", "Rage", 0, "complete"))
        report = analyze.analyze(self.log(*events))
        self.assertIn("狂暴第三段 | 2 | 1 | 1 | 10.0", report)
        self.assertIn("未续中 1 组。第二段掉血到第三段开判 220.0", report)
        self.assertIn("1 组超出刃缘", report)
        self.assertIn("向外拉动 1 / 1", report)
        self.assertIn("狂暴电锯 | 4.00 / 4.00 / 4.00（2）", report)
        self.assertIn("W＋I 电锯 | 4.00 / 4.00 / 4.00（1）", report)

    def test_sloped_grip_sources(self):
        p = self.log(row(1, "press", "attack", 1),
                     row(2, "rage_surface", "Rage", 1, "ceiling", extra="tilt=1|nx=0.5|ny=-0.866"),
                     row(3, "rage_depart", "Rage", 1, "ceiling", extra="tilt=1"),
                     row(4, "rage_surface", "Rage", 1, "floor", extra="tilt=0"),
                     row(5, "rage_wall", "Rage", 1, "left", extra="tilt=1"),
                     row(6, "rage_surface_skip", "Rage", 1, "hazard", extra="side=ceiling|surface=Spike"))
        text = analyze.analyze(p)
        self.assertIn("斜顶 1 次、斜地面 0 次、陡斜侧面 1 次", text)
        self.assertIn("略过顶面或地面记录为 附近危险 × 1", text)

    def test_resume_and_surfaces(self):
        p = self.log(row(1, "press", "attack", 1),
                     row(2, "rage_wall", "Rage", 1, "left", extra="kind=non_slider|surface=test"),
                     row(3, "rage_wall", "Rage", 1, "right", extra="kind=extra_solid|layer=25"),
                     row(4, "rage_wall_skip", "Rage", 1, "hazard", extra="side=left"),
                     row(5, "rage_resume", "Rage", 2, "water", extra="held=1"),
                     row(6, "rage_resume", "Rage", 3, "room", extra="held=1"),
                     row(7, "rage_wall", "Rage", 4, "right", extra="held=1"))
        text = analyze.analyze(p)
        self.assertIn("原禁滑侧面 1 次，额外实体 1 次", text)
        self.assertIn("附近危险 × 1", text)
        self.assertIn("按住攻击恢复飞行 2 次，其中换房 1 次、受击 0 次、出水 1 次", text)
        self.assertIn("左墙贴附 1 次，右墙贴附 2 次", text)

    def test_cyclone_cycles_distinguish_finish_interrupt_and_real_damage(self):
        text = analyze.analyze(self.log(
            row(1, "cyclone_stage", "Cyclone", 2, "start", extra="tier=1"),
            row(80, "cyclone_stage", "Cyclone", 3, "extend", extra="tier=2"),
            row(165, "cyclone_stage", "Cyclone", 4, "godhome", extra="tier=3"),
            row(250, "damage_out", "Dummy", extra="source=Hit L|loss=26|cycloneWindow=3|cycloneCycle=1|cycloneMs=249"),
            row(270, "damage_out", "Dummy", extra="source=Hit L|loss=0|cycloneWindow=3|cycloneCycle=1"),
            row(1601, "damage_out", "Dummy", extra="source=Hit R|loss=10|cycloneWindow=17|cycloneCycle=3|cycloneMs=1600"),
            row(1603, "mark", key=1),
            row(2254, "cyclone_stage", "Cyclone", 14, "end", extra="tier=3|elapsedMs=2253"),
            row(2400, "cyclone_stage", "Cyclone", 16, "start"),
            row(2600, "cyclone_stage", "Cyclone", 17, "cancel", extra="tier=1|elapsedMs=200")))
        self.assertIn("起旋 2 次，续至第二段 1 次，续至第三段 1 次，转满 2.25 秒 1 次，中断 1 次", text)
        self.assertIn("三轮分别扣血 1、0、1 次", text)
        self.assertIn("左右刀刃共扣血 2 次，合计 36 点", text)
        self.assertIn("旋风斩第3轮，第17窗", text)
        self.assertIn("2253 毫秒", text)

    def test_cyclone_shortened_third_tier_uses_actual_limit_and_two_cycles(self):
        text = analyze.analyze(self.log(
            row(0, "session", why="2.38.0"),
            row(1, "cyclone_stage", "Cyclone", 1, "start", extra="tier=1|limitMs=450"),
            row(80, "cyclone_stage", "Cyclone", 2, "extend", extra="tier=2|limitMs=750"),
            row(166, "cyclone_stage", "Cyclone", 3, "godhome", extra="tier=3|limitMs=1250|elapsedMs=165"),
            row(200, "damage_out", "Dummy", extra="source=Hit L|loss=26|cycloneWindow=2|cycloneCycle=1"),
            row(1201, "damage_out", "Dummy", extra="source=Hit R|loss=26|cycloneWindow=13|cycloneCycle=2|cycloneMs=1200"),
            row(1202, "mark", key=1),
            row(1251, "cyclone_stage", "Cyclone", 5, "end", extra="tier=3|limitMs=1250|elapsedMs=1250")))
        self.assertIn("续至第三段 1 次，转满 1.25 秒 1 次，中断 0 次", text)
        self.assertIn("两轮分别扣血 1、1 次", text)
        self.assertIn("旋风斩第2轮，第13窗", text)
        self.assertNotIn("转满 2.25 秒", text)
        self.assertNotIn("三轮分别扣血", text)

    def test_cyclone_early_selection_cancel_and_short_end_are_never_full(self):
        text = analyze.analyze(self.log(
            row(80, "cyclone_stage", "Cyclone", 1, "godhome", extra="tier=3|limitMs=1250|elapsedMs=80"),
            row(200, "cyclone_stage", "Cyclone", 2, "cancel", extra="tier=3|elapsedMs=200"),
            row(400, "cyclone_stage", "Cyclone", 3, "godhome", extra="tier=3|limitMs=1250|elapsedMs=100"),
            row(1549, "cyclone_stage", "Cyclone", 4, "end", extra="tier=3|elapsedMs=1249")))
        self.assertIn("续至第三段 2 次，转满 1.25 秒 0 次，中断 1 次", text)
        self.assertNotIn("转满 2.25 秒", text)

    def test_cyclone_limits_independent_of_header_and_incomplete_metadata(self):
        text = analyze.analyze(self.log(
            row(0, "session", why="2.38.0"),
            row(1256, "cyclone_stage", "Cyclone", 3, "end", extra="tier=3|elapsedMs=1256"),
            row(1500, "cyclone_stage", "Cyclone", 4, "godhome", extra="tier=3|limitMs=2250|elapsedMs=200"),
            row(3558, "cyclone_stage", "Cyclone", 5, "end", extra="tier=3|elapsedMs=2258"),
            row(5000, "cyclone_stage", "Cyclone", 6, "end", extra="tier=3|limitMs=2250|elapsedMs=1300")))
        self.assertIn("转满 1.25 秒 1 次，转满 2.25 秒 1 次", text)
        self.assertIn("中位数为 1256 毫秒", text)
        self.assertIn("中位数为 2258 毫秒", text)

    def test_cyclone_without_window_metadata_does_not_invent_tiers(self):
        text = analyze.analyze(self.log(
            row(1, "damage_out", "Dummy", extra="source=Hit L|loss=16"),
            row(3, "damage_out", "Dummy", extra="source=Slash|loss=30")))
        self.assertIn("左右刀刃共扣血 1 次，合计 16 点", text)
        self.assertNotIn("续至第三段", text)
        self.assertNotIn("三轮分别扣血", text)

    def test_guard_lead_native_and_counter_buffers_are_independent(self):
        self.log(row(0, "session", why="2.66.0", extra="guardGraceMs=105|guardLeadMs=58"),
                 row(1, "press", "art", 1), row(2, "route", "art", 1, "guard_lead", play_ms=100),
                 row(3, "route", "art", 2, "guard_lead"), row(4, "lost", "art", 2, "guard_cancel"),
                 row(5, "route", "art", 3, "guard_lead"), row(6, "lost", "art", 3, "drop_cancel"))
        self.log(row(80, "accept", "art", 1, "Parry", play_ms=125),
                 row(81, "parry_i", "Parry", 1, "open", extra="cycle=1"),
                 row(100, "route", "art", 4, "parry_buffer"),
                 row(101, "parry_buffer", "Parry", 1, "press", extra="key=4"),
                 row(180, "parry_buffer", "Parry", 1, "armed", extra="key=4|ms=80"),
                 row(181, "parry_chain", "Parry", 1, "finish", extra="ms=530"),
                 row(190, "parry_buffer", "Parry", 1, "shield", extra="ms=9"),
                 row(195, "parry_i", "Parry", 1, "open", extra="cycle=2"),
                 row(500, "route", "art", 5, "parry_buffer", flags="locked|no_input"),
                 row(510, "accept", "art", 5, "Parry"),
                 row(510, "parry_i", "Parry", 5, "open", extra="cycle=1"), part=1)
        text = analyze.analyze(self.folder)
        self.assertIn("收刀前 58 毫秒内单按 I 预存 3 次，实际开架 1 次，明确未消费 1 次，结果未记录 1 次", text)
        self.assertIn("刀刃末段预存至开架的游戏时间为 25.0 / 25.0 / 25.0（1）", text)
        self.assertIn("原生剑技收招预存后开架 1 次", text)
        self.assertIn("反击期间重按 I 1 次。收刀前 100 毫秒内预存成功 1 次", text)
        self.assertIn("收刀后 105 毫秒保护生效 1 次", text)
        page = analyze.compare_html(self.folder)
        for label in ("GuardLeadMs", "GuardGraceMs", "刀刃末段预存至开架", "原生剑技收招预存至开架",
                      "续反预存成功时按下至收刀"):
            self.assertIn(label, page)

    def test_guard_swing_replacement_across_parts_and_same_id_wait(self):
        self.log(row(0, "session", why="2.67.0",
                     extra="guardSwingLeadMs=120|guardLeadMs=60|stanceMs=373|plungeTrimMs=60"),
                 row(10, "route", "art", 1, "guard_lead", stage="Cut1A", play_ms=10),
                 row(80, "lost", "art", 1, "guard_cancel", play_ms=35),
                 row(80, "route", "art", 2, "guard_lead", stage="Cut1B", play_ms=35))
        self.log(row(81, "accept", "art", 1, "Parry", play_ms=36),
                 row(150, "accept", "art", 2, "Parry", play_ms=75),
                 row(151, "parry_i", "Parry", 2, "open", extra="cycle=1", play_ms=76),
                 row(152, "parry_i", "Parry", 2, "open", extra="cycle=2", play_ms=77),
                 row(200, "route", "art", 3, "guard_lead", stage="Cut2A", play_ms=110),
                 row(220, "route", "art", 4, "guard_lead", stage="Cut2B", play_ms=130),
                 row(230, "parry_i", "Parry", 3, "open", extra="cycle=1", play_ms=140),
                 row(231, "lost", "art", 3, "guard_cancel", play_ms=141),
                 row(250, "parry_i", "Parry", 4, "open", extra="cycle=1", play_ms=160),
                 row(280, "route", "art", 5, "guard_lead", stage="Impact", play_ms=190),
                 row(300, "accept", "art", 5, "Parry", play_ms=210), part=1)
        text = analyze.analyze(self.folder)
        self.assertIn("前两刀收刀前 120 毫秒（A、B 段共用），其余支持预存的招式为 60 毫秒", text)
        self.assertIn("主动弹反的判定时长为 373 毫秒", text)
        self.assertIn("下坠落地收招最多缩短 60 毫秒", text)
        self.assertIn("刀刃收招前单按 I 预存 5 次，实际开架 3 次，明确未消费 2 次", text)
        self.assertIn("前两刀单按 I 预存 4 次，实际开架 2 次，明确未消费 2 次", text)
        self.assertIn("前两刀预存至开架的游戏时间为 35.0 / 40.0 / 40.0（2）", text)
        self.assertIn("其余招式预存至开架的游戏时间为 20.0 / 20.0 / 20.0（1）", text)
        page = analyze.compare_html(self.folder)
        for label in ("GuardSwingLeadMs", "GuardLeadMs", "StanceMs", "PlungeTrimMs",
                      "弹反 · 前两刀预存至开架", "弹反 · 其余招式预存至开架"):
            self.assertIn(label, page)

    def test_guard_swing_timing_by_stage_defaults_and_overrides(self):
        for meta, swing, other in (("", 120, 60), ("guardSwingLeadMs=104|guardLeadMs=56", 104, 56)):
            events = [row(0, "session", why="2.67.0", extra=meta)]
            for k, stage in enumerate(("Cut1A", "Cut1B", "Cut2A", "Cut2B",
                                       "Rise", "Frenzy", "Impact", "DodgeBack", ""), 1):
                events.append(row(200*k, "route", "art", k, "guard_lead", stage=stage))
                events.append(row(200*k + (90 if k <= 4 else 40), "accept", "art", k, "Parry"))
            text = analyze.analyze(self.log(*events))
            self.assertIn(f"前两刀收刀前 {swing} 毫秒（A、B 段共用），其余支持预存的招式为 {other} 毫秒", text)
            self.assertIn("前两刀预存至开架的游戏时间为 90.0 / 90.0 / 90.0（4）", text)
            self.assertIn("其余招式预存至开架的游戏时间为 40.0 / 40.0 / 40.0（4）", text)
            self.assertIn("阶段不明单按 I 预存 1 次，实际开架 1 次", text)
            self.assertNotIn("主动弹反的判定时长", text)
        older = self.log(row(0, "session", why="2.66.0"),
                         row(1, "route", "art", 8, "guard_lead", stage="Cut1B"),
                         row(39, "accept", "art", 8, "Parry"))
        self.assertIn("收刀前 60 毫秒内单按 I 预存 1 次，实际开架 1 次", analyze.analyze(older))
        self.assertNotIn("GuardSwingLeadMs", analyze.compare_html(older))

    def test_guard_settle_replaces_lead_and_matches_own_clock_across_parts(self):
        self.log(row(0, "session", why="2.67.1", extra="guardSettleMs=40"),
                 row(5, "route", "art", 1, "guard_lead", stage="Cut2B", play_ms=5),
                 row(30, "route", "art", 2, "guard_settle", stage="Follow2", play_ms=27),
                 row(33, "accept", "art", 1, "Parry", play_ms=28),
                 row(35, "lost", "art", 1, "guard_cancel", play_ms=29))
        self.log(row(90, "parry_i", "Parry", 2, "open", extra="cycle=2", play_ms=35),
                 row(160, "accept", "art", 2, "Parry", play_ms=55),
                 row(161, "parry_i", "Parry", 2, "open", extra="cycle=1", play_ms=56),
                 row(200, "route", "art", 3, "guard_settle", stage="ThirdEnd", play_ms=95),
                 row(210, "route", "art", 4, "guard_settle", stage="Drop", play_ms=105),
                 row(212, "parry_i", "Parry", 3, "open", play_ms=107),
                 row(215, "lost", "art", 3, "guard_cancel", play_ms=110),
                 row(220, "parry_i", "Parry", 4, "open", play_ms=115),
                 row(300, "route", "art", 5, "guard_settle", stage="Follow1", play_ms=195),
                 row(500, "route", "art", 6, "guard_lead", stage="Cut1A", play_ms=395),
                 row(505, "accept", "art", 5, "Parry", play_ms=400),
                 row(570, "accept", "art", 6, "Parry", play_ms=465), part=1)
        text = analyze.analyze(self.folder)
        self.assertIn("最早在刀刃判定结束 40 毫秒后开架", text)
        self.assertIn("前两刀单按 I 预存 2 次，实际开架 1 次，明确未消费 1 次", text)
        self.assertIn("刀刃末段预存至开架的游戏时间为 70.0 / 70.0 / 70.0（1）", text)
        self.assertIn("收刀初段新按 I 预存 4 次，实际开架 2 次，明确未消费 1 次，结果未记录 1 次", text)
        self.assertIn("收刀初段新按 I 至开架的游戏时间为 19.0 / 28.0 / 28.0（2）", text)
        page = analyze.compare_html(self.folder)
        for label in ("GuardSettleMs", "弹反 · 收刀初段新按 I 预存后有起招记录",
                      "弹反 · 收刀初段新按 I 至开架", "弹反 · 刀刃末段预存至开架"):
            self.assertIn(label, page)

    def test_settle_only_session_unresolved_ids_and_version_compatibility(self):
        self.log(row(0, "session", why="2.67.1", extra="guardSettleMs=35"),
                 row(1, "route", "art", 0, "guard_settle"),
                 row(2, "accept", "art", 0, "Parry"),
                 row(3, "route", "art", 2, "guard_settle"),
                 row(4, "lost", "art", 2, "drop_cancel"),
                 row(5, "stop"), row(6, "accept", "art", 2, "Parry"))
        text = analyze.analyze(self.folder)
        self.assertIn("刀刃判定结束 35 毫秒后开架", text)
        self.assertIn("收刀初段新按 I 预存 2 次，实际开架 0 次，明确未消费 0 次，结果未记录 2 次", text)
        self.assertNotIn("刀刃收招前单按 I 预存", text)
        self.assertIn("GuardSettleMs", analyze.compare_html(self.folder))
        old = self.log(row(0, "session", why="2.67.0"),
                       row(1, "route", "art", 1, "guard_lead", stage="Cut1B"),
                       row(20, "accept", "art", 1, "Parry"))
        self.assertNotIn("刀刃判定结束", analyze.analyze(old))
        self.assertNotIn("GuardSettleMs", analyze.compare_html(old))

    def test_guard_lead_keeps_counter_totals_and_distinct_swing_ratio(self):
        p = self.log(row(0, "session", why="2.67.2", extra="guardSwingLeadMs=120"),
                     row(10, "route", "art", 1, "guard_lead", stage="Cut1B"),
                     row(100, "parry_i", "Parry", 1, "open"),
                     row(101, "parry_i", "Parry", 1, "catch"),
                     row(200, "parry_i", "Parry", 1, "release", extra="cycle=1"),
                     row(201, "parry_i", "Parry", 1, "hit", extra="cycle=1|target=31"),
                     row(202, "parry_i", "Parry", 1, "hit", extra="cycle=1|target=32"),
                     row(600, "parry_i", "Parry", 1, "open", extra="cycle=2"),
                     row(601, "parry_i", "Parry", 1, "catch", extra="cycle=2"),
                     row(700, "parry_i", "Parry", 1, "release", extra="cycle=2"),
                     row(990, "parry_i", "Parry", 2, "open"))
        self.assertIn("反击出刀 2 次，发出反击伤害请求 2 次", analyze.analyze(p))
        data = analyze.Session()
        data.read([p])
        values = analyze._compare_values(data)
        self.assertEqual(values["弹反 · 全部出刀有伤害请求"], (50, 2, "%", 1))
        self.assertEqual(values["弹反 · 开架后成功格挡"][1:], (3, "%", 2))

    def test_guard_damage_in_uses_play_time_and_distinguishes_hits_from_windows(self):
        self.log(row(0, "session", why="2.67.2", extra="guardGraceMs=145"),
                 row(20, "parry_i", "Parry", 1, "release"),
                 row(30, "damage_in", extra="loss=2"),
                 row(40, "parry_chain", "Parry", 1, "finish"),
                 row(41, "parry_buffer", "Parry", 1, "shield"),
                 row(42, "hurt"), row(50, "damage_out", extra="loss=64"),
                 row(51, "damage_in", extra="loss=0"),
                 row(52, "damage_in", extra="loss=nan"))
        self.log(row(400, "damage_in", play_ms=130, extra="loss=2"),
                 row(450, "damage_in", play_ms=184.999, extra="loss=1"),
                 row(451, "damage_in", play_ms=185, extra="loss=3"),
                 row(500, "parry_chain", "Parry", 2, "finish", play_ms=300),
                 row(501, "damage_in", play_ms=446, extra="loss=4"), part=1)
        text = analyze.analyze(self.folder)
        self.assertIn("2 次正常收刀中有 1 次在 145 毫秒保护期内记录到玩家实际扣血，共 2 笔，损失 3 点血量", text)
        page = analyze.compare_html(self.folder)
        self.assertIn("各版保护期内记录到玩家扣血的收刀</td><td>50%<small>1/2", page)

    def test_guard_damage_requires_valid_recording_and_continuous_scene(self):
        p = self.log(row(0, "session", why="2.67.2", extra="guardGraceMs=180"),
                     row(10, "parry_chain", "Parry", 1, "finish"),
                     row(11, "scene"), row(12, "damage_in", extra="loss=2"),
                     row(20, "parry_chain", "Parry", 2, "finish"),
                     row(21, "damage_in", scene="下一区", extra="loss=2"),
                     row(30, "parry_chain", "Parry", 3, "abort"),
                     row(31, "damage_in", extra="loss=2"),
                     row(40, "parry_chain", "Parry", 4, "finish", play_ms=""),
                     row(41, "damage_in", extra="loss=2"),
                     row(50, "options", extra="damage=False"),
                     row(60, "parry_chain", "Parry", 5, "finish"),
                     row(61, "damage_in", extra="loss=2"))
        self.assertIn("2 次正常收刀中有 0 次在 180 毫秒保护期内", analyze.analyze(p))
        for header in ("", "guardGraceMs=0", "guardGraceMs=bad"):
            p = self.log(row(0, "session", why="2.64.0", extra=header),
                         row(10, "parry_i", "Parry", 1, "release"),
                         row(20, "parry_chain", "Parry", 1, "finish"),
                         row(21, "damage_in", extra="loss=2"))
            self.assertNotIn("保护期内记录到玩家", analyze.analyze(p))
            self.assertNotIn("保护期内记录到玩家", analyze.compare_html(p))

    def test_counter_defer_does_not_open_native_or_charge_a_second_input(self):
        self.log(row(0, "session", why="2.67.2",
                     extra="guardSettleMs=60|guardGraceMs=180|guardRepeatDelayMs=60|guardRepeatWindowMs=333"),
                 row(1, "route", "art", 1, "guard_lead", stage="Cut2B"),
                 row(81, "accept", "art", 1, "Parry"),
                 row(90, "route", "art", 2, "guard_settle", stage="Follow1"),
                 row(120, "accept", "art", 2, "Parry"),
                 row(200, "parry_chain", "Parry", 2, "finish", extra="held=1|ms=430"),
                 row(201, "parry_buffer", "Parry", 2, "hold"),
                 row(210, "route", "art", 3, "parry_buffer"))
        self.log(row(211, "parry_buffer", "Parry", 2, "defer", extra="ms=10|key=3"),
                 row(212, "parry_buffer", "Parry", 2, "shield", extra="ms=12"),
                 row(220, "accept", "art", 3, "Parry"),
                 row(240, "route", "art", 4, "parry_buffer"),
                 row(240, "parry_buffer", "Parry", 2, "defer", extra="ms=40|key=4"),
                 row(266, "parry_buffer", "Parry", 2, "use_tap", extra="ms=66|key=4"),
                 row(266, "parry_chain", "Parry", 2, "repeat", extra="ms=66"),
                 row(266, "parry_i", "Parry", 2, "open", extra="cycle=2"),
                 row(701, "route", "art", 5, "parry_buffer"),
                 row(702, "parry_buffer", "Parry", 2, "bridge", extra="ms=2|key=5"),
                 row(810, "route", "art", 6, "parry_buffer"),
                 row(850, "accept", "art", 6, "Parry"), part=1)
        text = analyze.analyze(self.folder)
        for note in ("最早在刀刃判定结束 60 毫秒后开架", "反击收刀后最早 60 毫秒可续反",
                     "续反检测持续 333 毫秒，到收刀后约 393 毫秒结束", "续反等待期间新按 I 预存 2 次",
                     "新按 I 距反击收刀的中位数为 25 毫秒", "收刀后 180 毫秒保护生效 1 次",
                     "原生剑技收招预存后开架 1 次", "刀刃收招前单按 I 预存 1 次", "收刀初段新按 I 预存 1 次",
                     "反击期间重按 I 0 次", "收刀前 100 毫秒内预存成功 0 次，靠长按保留续反机会 1 次",
                     "收刀后等待恢复控制时另接住 1 次输入", "实际续反中，预存触发 1 次，长按触发 0 次",
                     "收刀到下一次弹反的间隔中位数为 66 毫秒"):
            self.assertIn(note, text)
        page = analyze.compare_html(self.folder)
        for label in ("GuardSettleMs", "GuardGraceMs", "GuardRepeatDelayMs", "GuardRepeatWindowMs",
                      "续反等待期间新按 I 预存 2 次", "弹反 · 反击收刀至等待期间新按 I"):
            self.assertIn(label, page)

    def test_defer_only_trace_and_legacy_repeat_config(self):
        self.log(row(0, "session", why="2.67.2",
                     extra="guardRepeatDelayMs=45|guardRepeatWindowMs=275|guardGraceMs=155"),
                 row(25, "parry_buffer", "Parry", 7, "defer", extra="key=8|ms=-1"))
        text = analyze.analyze(self.folder)
        self.assertIn("反击收刀后最早 45 毫秒可续反", text)
        self.assertIn("续反检测持续 275 毫秒，到收刀后约 320 毫秒结束", text)
        self.assertIn("续反等待期间新按 I 预存 1 次", text)
        self.assertNotIn("新按 I 距反击收刀的中位数", text)
        self.assertIn("GuardRepeatDelayMs", analyze.compare_html(self.folder))
        old = self.log(row(0, "session", why="2.67.1", extra="guardSettleMs=40|guardGraceMs=100"),
                       row(1, "parry_i", "Parry", 4, "open"),
                       row(40, "parry_buffer", "Parry", 4, "bridge", extra="key=7|ms=3"))
        self.assertIn("等待恢复控制时另接住 1 次输入", analyze.analyze(old))
        self.assertNotIn("续反等待期间", analyze.analyze(old))
        self.assertNotIn("GuardRepeat", analyze.compare_html(old))

    def test_guard_grace_defaults_and_missing_terminal_events(self):
        for version, header, grace in (("2.64.0", "", 60), ("2.65.0", "", 60),
                                       ("2.66.0", "", 100), ("2.66.0", "guardGraceMs=0", 0),
                                       ("2.67.1", "", 100), ("2.67.2", "", 180)):
            p = self.log(row(0, "session", why=version, extra=header),
                         row(1, "parry_buffer", "Parry", 1, "shield", extra="ms=8"))
            self.assertIn(f"收刀后 {grace} 毫秒保护生效 1 次", analyze.analyze(p))
        p = self.log(row(0, "route", "art", 0, "guard_lead"), row(1, "accept", "art", 0, "Parry"),
                     row(2, "route", "art", 2, "guard_lead"),
                     row(3, "parry_i", "Parry", 2, "open", extra="cycle=2"),
                     row(4, "route", "art", 3, "guard_lead"), row(5, "stop"),
                     row(6, "accept", "art", 3, "Parry"))
        self.assertIn("预存 3 次，实际开架 0 次，明确未消费 0 次，结果未记录 3 次", analyze.analyze(p))

    def test_fourth_already_queued_before_hitstop(self):
        p = self.log(row(0, "session", why="2.66.0", extra="directionalI=True"),
                     row(1, "air_plunge", "Third", 1777, "queued", scale=.332),
                     row(9, "air_plunge", "Third", 1777, "preserved", scale=0),
                     row(15, "air_plunge", "Third", 1777, "preserved", scale=0),
                     row(161, "accept", "art", 1777, "AirPlunge"),
                     row(162, "begin", "Plunge", 1777, "air_plunge"))
        report = analyze.analyze(p)
        self.assertIn("第三刀停帧前已排队并保留的 S＋I 1 次，第四刀实际起招 1 次", report)
        self.assertIn("空中 ↓＋I 接收 1 次，进入下刺 1 次", report)
        self.assertNotIn("第三刀停帧时 S＋I 排队", report)

    def test_frozen_fourth_matches_only_the_original_third_input(self):
        self.log(row(0, "session", why="2.66.0", extra="directionalI=True"),
                 row(1, "route", "art", 1, "to_plunge", scale=0),
                 row(2, "air_plunge", "Third", 1, "queued", scale=.009, play_ms=2),
                 row(3, "air_plunge", "Third", 2, "queued", scale=0),
                 row(4, "lost", "art", 2, "drop_cancel"),
                 row(5, "air_plunge", "Third", 3, "queued", scale=0),
                 row(6, "lost", "art", 3, "guard_cancel"),
                 row(7, "air_plunge", "Rage", 4, "queued", scale=0),
                 row(8, "air_plunge", "Third", 5, "queued", scale=.01),
                 row(9, "air_plunge", "Third", 6, "queued", scale=""),
                 row(10, "accept", "art", 3, "Parry"))
        self.log(row(82, "accept", "art", 1, "AirPlunge", play_ms=2),
                 row(83, "begin", "Plunge", 1, "air_plunge", play_ms=3),
                 row(84, "accept", "art", 4, "AirPlunge"),
                 row(85, "scene"), row(86, "accept", "art", 3, "AirPlunge"), part=1)
        text = analyze.analyze(self.folder)
        self.assertIn("第三刀停帧时 S＋I 排队 3 次，第四刀实际起招 1 次，明确未消费 1 次，结果未记录 1 次", text)
        self.assertIn("第四刀起招的实际等待时间为 80.0 / 80.0 / 80.0（1）", text)
        self.assertIn("空中 ↓＋I 接收 6 次，进入下刺 1 次", text)
        page = analyze.compare_html(self.folder)
        self.assertIn("第四刀 · 停帧排队后有起招记录", page)
        self.assertIn("第四刀 · 停帧排队后明确未消费", page)

    def test_air_button_and_steer(self):
        p = self.log(row(1, "press", "art", 1), row(2, "air_plunge", "Flight", 1, "queued"),
                     row(3, "begin", "Plunge", 1, "air_plunge"),
                     row(4, "cyclone_motion", "Cyclone", 2, "predict"))
        text = analyze.analyze(p)
        self.assertIn("空中 R＋↓ 接收 1 次，进入下刺 1 次", text)
        self.assertIn("旋风斩预判缓动 1 次，升空请求 0 次", text)
        self.assertNotIn("旋转接坠地输入", text)

    def test_air_key_from_session_and_mixed_sessions(self):
        old = row(0, "session", why="2.18.0", extra="responsive=True")
        new = row(3, "session", why="2.19.0", extra="directionalI=True|responsive=True")
        air = row(4, "air_plunge", "Flight", 2, "queued")
        start = row(5, "begin", "Plunge", 2, "air_plunge")
        self.assertIn("空中 R＋↓ 接收 1 次", analyze.analyze(self.log(old, air, start)))
        self.assertIn("空中 ↓＋I 接收 1 次，进入下刺 1 次", analyze.analyze(self.log(new, air, start)))
        report = analyze.analyze(self.log(old, row(1, "air_plunge", "Air", 1, "queued"), new, air, start))
        self.assertIn("空中下刺指令 接收 2 次，进入下刺 1 次", report)
        self.assertNotIn("空中 R＋↓", report)
        self.assertNotIn("空中 ↓＋I", report)

    def test_directional_i_intent_including_rejected_and_second(self):
        events = [row(i, "directional_i", "art", i, why) for i, why in enumerate(
            ("saw_ground", "saw_air", "saw_air", "plunge_ground", "plunge_air", "plunge_second"), 1)]
        events += [row(7, "begin", "Rage", 2, "stationary"), row(8, "air_plunge", "Air", 5, "queued")]
        self.log(*events)
        report = analyze.analyze(self.folder)
        self.assertIn("↑＋I 输入 3 次，其中地面 1 次、空中 2 次。W＋I 电锯斩实际起招 1 次。", report)
        self.assertIn("↓＋I 输入 3 次，其中地面 1 次、空中 1 次、第二刀接坠地 1 次。", report)
        self.assertIn("空中 ↓＋I 接收 1 次，进入下刺 0 次", report)

    def test_stationary_pulses_both_phases_and_flight_speed(self):
        events = []
        for phase in (1, 2):
            events.append(row(len(events), "begin", "Rage", phase, "stationary", phase=phase))
            events.append(row(len(events), "sample", skill="Rage", phase=phase, stage="Frenzy", vx=0, vy=0))
            for beat in (1, 2, 3):
                suffix = f"round=1|beat={beat}"
                events.append(row(len(events), "rage_pulse", "Rage", phase, "open", phase=phase, extra=suffix))
                events.append(row(len(events), "damage_out", "Boss", phase, phase=phase, extra=suffix+"|loss=1|uid=9"))
            events.append(row(len(events), "end", "Rage", phase, "complete"))
        events += [row(50, "begin", "Rage", 3, "shortcut"), row(60, "end", "Rage", 3, "complete"),
                   row(70, "begin", "Rage", 4, "phase2"),
                   row(80, "sample", skill="Rage", phase=2, stage="Frenzy", vx=4, vy=0),
                   row(90, "end", "Rage", 4, "complete")]
        report = analyze.analyze(self.log(*events))
        self.assertIn("W＋I 电锯斩实际起招 2 次", report)
        self.assertIn("起招 1 次，有结束或取消记录 1 次", report)
        self.assertIn("三段均开启 2 轮，确认同一目标三段全中 2 轮", report)
        self.assertIn("4.00 / 4.00 / 4.00（1）", report)
        self.assertIn("W＋I 起招 2 次，三段均开判 2 轮，至少一段造成伤害 2 轮，同一目标三段全中 2 轮", report)

    def test_fourth_timing_only_counts_actual_sweeps(self):
        report = analyze.analyze(self.log(
            row(0, "fourth_timing", "FourthLand", 1, "settle", extra="uid=1|evadeMs=51|waitMs=0"),
            row(60, "fourth_timing", "Impact", 1, "open", extra="uid=1|evadeMs=0|waitMs=60"),
            row(500, "fourth_timing", "Impact", 2, "open", extra="uid=0|evadeMs=0|waitMs=0")))
        self.assertIn("第四刀落地横扫开判 2 次，其中等待同一目标结束受击保护 1 次，最长等待 60 毫秒", report)

    def test_flight_zero_id_has_independent_frenzy_rounds(self):
        events = [row(0, "session", "SlyPlayer", 0, "2.31.1", extra="responsive=True"),
                  row(1, "stage", stage="Draw2"), row(161, "stage", stage="Step2")]
        for turn in range(2):
            events.append(row(180+turn*600, "begin", "Rage", 0, "phase2"))
            for beat in (1, 2, 3):
                a = f"round=1|beat={beat}"
                ms = 180+turn*600+beat*150
                events.append(row(ms, "rage_pulse", "Rage", 0, "open", extra=a))
                if beat < 3 or turn:
                    events.append(row(ms+1, "damage_out", "Boss", 0,
                                      extra=a+"|uid=17|after=12|loss=1"))
        report = analyze.analyze(self.log(*events))
        self.assertIn("狂暴电锯单独统计 2 轮，三段分别命中 2、2、1 轮，同一目标三段全中 1 轮", report)
        self.assertIn("第二段后目标存活并已开第三段，同目标续中 1 / 2", report)
        self.assertIn("Draw2 → Step2 | 160.0 / 160.0 / 160.0（1） | 160 |", report)

    def test_stationary_targets_and_segment_boundaries(self):
        events = []
        def hit(key, beat, target, after, loss=1):
            attrs = f"round=1|beat={beat}"
            events.append(row(len(events), "rage_pulse", "Rage", key, "open", extra=attrs))
            events.append(row(len(events), "damage_out", "Boss", key,
                              extra=attrs+f"|uid={target}|loss={loss}|after={after}"))
        events.append(row(0, "begin", "Rage", 1, "stationary"))
        hit(1, 1, 7, 2)
        hit(1, 2, 7, 1)
        hit(1, 3, 7, 1, 0)
        events.append(row(len(events), "scene", why="attached"))
        events.append(row(len(events), "begin", "Rage", 1, "stationary"))
        hit(1, 1, 8, 0)
        hit(1, 2, 9, 0)
        hit(1, 3, 7, 0)
        # Repeated IDs across scene boundaries may not combine their beats.
        early = analyze.analyze(self.log(*events))
        self.assertIn("W＋I 起招 2 次，三段均开判 2 轮，至少一段造成伤害 2 轮，同一目标三段全中 0 轮", early)
        self.assertIn("第 1 段命中后目标存活且下一段已开判 1 次，其中 0 次未见同一目标再次扣血", early)
        self.assertIn("第 2 段命中后目标存活且下一段已开判 1 次，其中 1 次未见同一目标再次扣血", early)
        # Explicit Rage starts have their own serial even with a zero press ID.
        events.append(row(len(events), "begin", "Rage", 0, "stationary"))
        for beat in (1, 2, 3):
            hit(0, beat, 5, 1)
        events.append(row(len(events), "begin", "Rage", 2, "shortcut"))
        for beat in (1, 2, 3):
            hit(2, beat, 6, 0)
        report = analyze.analyze(self.log(*events))
        self.assertIn("W＋I 起招 3 次，三段均开判 3 轮，至少一段造成伤害 3 轮，同一目标三段全中 1 轮", report)
        self.assertIn("第 1 段命中后目标存活且下一段已开判 2 次，其中 0 次未见同一目标再次扣血", report)
        self.assertIn("第 2 段命中后目标存活且下一段已开判 2 次，其中 1 次未见同一目标再次扣血", report)

    def test_manual_saw_cooldown_and_historical_repeat_are_separate(self):
        old = self.log(row(1, "session", why="2.64.0", extra="repeatSawMs=120"),
                       row(2, "press", "attack", 1),
                       row(3, "feel_gate", "attack", 1, "busy", extra="sawLinkMs=45"), day=23)
        self.assertIn("旧版旋转收刀接下刺剩余　45.0", analyze.analyze(old))
        path = self.log(row(1, "session", why="2.65.0", extra="sawCooldownMs=100"),
                        row(2, "press", "art", 1),
                        row(3, "directional_i", "art", 1, "saw_air"),
                        row(4, "route", "art", 1, "saw_cooldown"),
                        row(4, "feel_gate", "art", 1, "saw_cooldown", extra="sawCooldownMs=60"),
                        row(5, "feel_gate", "attack", 2, "busy", extra="sawCooldownMs=59"),
                        row(6, "feel_gate", "art", 3, "special", extra="sawCooldownMs=58"),
                        row(7, "directional_i", "art", 4, "plunge_air"),
                        row(7, "route", "art", 4, "recovery", flags="no_input"),
                        row(7, "feel_gate", "art", 4, "recovery", extra="sawCooldownMs=57"))
        report = analyze.analyze(path)
        self.assertIn("后摇期间按 W＋I 或 S＋I 未接招 1 次。此时可单按 I 弹反。", report)
        self.assertIn("W＋I 因电锯冷却未起招 1 次", report)
        self.assertIn("W＋I 因冷却未起招时的剩余冷却　60.0 / 60.0 / 60.0（1）", report)
        self.assertNotIn("预输入", report)
        self.assertNotIn("旋转收刀接下刺", report)
        page = analyze.compare_html(self.folder)
        self.assertIn("<td>SawCooldownMs</td><td>100</td><td>—</td>", page)
        self.assertIn("<td>RepeatSawMs</td><td>—</td><td>120</td>", page)
        self.assertIn("W＋I · 因冷却未起招时的剩余冷却", page)

    def test_saw_buffer_cross_file_and_lost(self):
        self.log(row(1, "press", "art", 1), row(2, "saw_buffer", "art", 1, "queued"),
                 row(3, "end", "Rage", 99, "to_stationary"))
        self.log(row(4, "begin", "Rage", 1, "stationary"),
                 row(5, "saw_buffer", "art", 2, "queued"),
                 row(6, "lost", "attack", 2, "replaced"),
                 row(7, "lost", "art", 2, "interrupted"),
                 row(8, "saw_buffer", "art", 3, "queued"),
                 row(9, "stop", why="transition"),
                 row(10, "begin", "Rage", 3, "stationary"),
                 row(11, "saw_buffer", "art", 0, "queued"),
                 row(12, "begin", "Rage", 0, "stationary"), part=1)
        report = analyze.analyze(self.folder)
        self.assertIn("↑＋I 预输入 4 次，实际起招 1 次，明确未消费 1 次，结果未记录 2 次", report)

    def test_second_sweep_and_early_drop(self):
        path = self.log(row(100, "directional_i", "art", 2, "plunge_second", play_ms=50),
                        row(120, "end", "Second", 1, "chain"),
                        row(420, "begin", "Plunge", 2, "plunge_second", play_ms=95),
                        row(500, "plunge_early", "art", 3, "descend"),
                        row(700, "stage", "Impact", 2), row(710, "stage", "Impact", 2),
                        row(800, "directional_i", "art", 4, "plunge_sweep"),
                        row(825, "begin", "Plunge", 4, "plunge_sweep"),
                        row(900, "cancel", "Plunge", 4, "damage"), row(920, "stage", "Impact", 4))
        report = analyze.analyze(path)
        self.assertIn("↓＋I 输入 2 次，其中地面 0 次、空中 0 次、第二刀接坠地 1 次、回扫接坠地 1 次", report)
        self.assertIn("第二刀接坠地起招 1 次，进入落地冲击 1 次。输入到起招用时（游戏时间，毫秒）为 45.0 / 45.0 / 45.0（1）", report)
        self.assertIn("回扫接坠地起招 1 次，进入落地冲击 0 次。输入到起招用时（游戏时间，毫秒）为 25.0 / 25.0 / 25.0（1）", report)
        self.assertIn("提前坠地记录 1 次", report)

    def test_plunge_missing_key_and_scenes(self):
        path = self.log(row(1, "directional_i", "art", 0, "plunge_second"),
                        row(2, "begin", "Plunge", 0, "plunge_second"), row(3, "stage", "Impact", 0),
                        row(4, "directional_i", "art", 2, "plunge_second"),
                        row(5, "begin", "Plunge", 2, "plunge_second", scene="A"),
                        row(6, "stage", "Impact", 2, scene="B"))
        report = analyze.analyze(path)
        self.assertIn("第二刀接坠地起招 2 次，进入落地冲击 0 次。输入到起招用时（游戏时间，毫秒）为 —", report)

    def test_early_spacing(self):
        result = analyze.analyze(self.log(
            row(0, "slash_space", "First", 1, "near"),
            row(1, "slash_space", "Second", 2, "space"),
            row(2, "slash_space", "Second", 3, "reach"),
            row(3, "slash_space", "First", 4, "blocked"),
            row(4, "begin", "Second", 0, "auto")))
        self.assertIn("| 第一刀 | 1 | 0 | 0 | 0 | 0 | 1 |", result)
        self.assertIn("| 第二刀 | 0 | 1 | 1 | 0 | 0 | 0 |", result)
        self.assertNotIn("第三刀起跳时", result)

    def test_third_spacing_is_not_damage(self):
        path = self.log(row(0, "third_space", "Third", 1, "low", extra="beat=1|gap=6|reach=3.62"),
                        row(1, "third_space", "Third", 1, "low", extra="beat=2|gap=3.1|reach=3.62"),
                        row(2, "third_space", "Third", 1, "lost", extra="beat=3|gap=|reach=3.62"),
                        row(3, "third_space", "Third", 2, "free", extra="beat=1|gap=|reach=3.62"),
                        row(4, "press", "attack", 3), row(5, "route", "attack", 3, "plunge_lock"))
        report = analyze.analyze(path)
        self.assertIn("低位控距 1 次，高位控距 0 次，自由起跳 1 次", report)
        self.assertIn("0 / 1、1 / 1、无记录", report)
        self.assertIn("忽略攻击键 1 次", report)
        self.assertNotIn("同一刀对同一目标三段全中", report)

    def test_third_beat_separate_from_rage(self):
        events = [row(0, "press", "attack", 3)]
        for i in (1, 2, 3):
            events.append(row(i*10, "third_pulse", "Third", 3, "open", extra="thirdBeat="+str(i)))
            events.append(row(i*10+1, "damage_out", "A", 3, extra="uid=17|loss=2|thirdBeat="+str(i)))
            events.append(row(i*10+2, "damage_out", "B", 3, extra="uid=18|loss=0|thirdBeat="+str(i)))
        events += [row(40, "clash", "Spin", 3, "parry"), row(41, "spin_link", "Third", 4, "queued"),
                   row(42, "begin", "Plunge", 4, "spin_link")]
        result = analyze.analyze(self.log(*events))
        self.assertIn("同一刀对同一目标三段全中 1 次", result)
        self.assertIn("| 第 3 段 | 1 | 1 |", result)
        self.assertIn("拼刀回调 1 次", result)
        self.assertIn("旋转接坠地输入 1 次，实际进入下刺 1 次", result)
        self.assertNotIn("电锯轮次或段号无效", result)
        self.assertNotIn("### 电锯分段判定", result)

    def test_knockback_transfer_and_surviving_target(self):
        path = self.log(row(0, "press", "attack", 2),
            row(1, "rage_pulse", "Rage", 2, "open", extra="round=1|beat=2"),
            row(2, "damage_out", "A", 2, extra="uid=11|loss=5|after=9|beat=2|round=1"),
            row(3, "damage_out", "B", 2, extra="uid=12|loss=5|after=0|beat=2|round=1"),
            row(4, "rage_pulse", "Rage", 2, "open", extra="round=1|beat=3|gap=5.3|reach=5.068"),
            row(5, "knockback", "A", 2, "assist", extra="push=1|beat=3|return=0.45"),
            row(6, "knockback_end", "assist", 2, "complete", extra="push=1|beat=3|moved=5.737"))
        result = analyze.analyze(path)
        self.assertIn("同目标续中 0 / 1", result)
        self.assertIn("1 条锁定目标在范围外", result)
        self.assertIn("第三段释放前段保留击退 1 次", result)
        self.assertIn("中位数 5.737", result)

    def test_native_recoil_uses_header_gain_and_counts_transfer_without_travel(self):
        self.log(row(0, "session", extra="knockback=1.2|sawTransfer=True|pushTravel=False"),
                 row(1, "press", "attack", 1),
                 row(2, "knockback", "A", 1, "native", extra="beat=1|defer=0.225|return=0|scale=0.3"))
        self.log(row(3, "knockback", "A", 1, "native", extra="beat=2|defer=0.225|return=0|scale=0.3"),
                 row(4, "knockback", "A", 1, "native", extra="beat=3|defer=0|return=0.45|scale=2.55"),
                 row(5, "knockback", "B", 1, "native", extra="beat=3|defer=0|return=0|scale=2.1"), part=1)
        result = analyze.analyze(self.folder)
        self.assertIn("原生击退 4 次，倍率设置为 1.2 倍", result)
        self.assertIn("电锯前两段保留部分击退 2 次，第三段释放前段保留击退 1 次", result)
        self.assertNotIn("补充击退请求", result)
        self.assertNotIn("施加位移中位数", result)

    def test_recoil_partial_and_mixed_sessions(self):
        native = row(2, "knockback", "A", 1, "native", extra="beat=3|return=0.45")
        partial = analyze.analyze(self.log(native))
        self.assertIn("第三段释放前段保留击退 1 次", partial)
        self.assertNotIn("已关闭补充位移", partial)
        mixed = analyze.analyze(self.log(
            row(0, "session", extra="pushTravel=True"), row(1, "knockback", "A", 1, "assist", flags="locked"),
            row(2, "knockback_end", "assist", 1, "complete", extra="moved=2.7|beat=0"),
            row(3, "session", extra="pushTravel=False|knockback=1.2"), native))
        self.assertIn("原生击退 1 次，补充击退请求 1 次，其中 1 次处于输入锁定", mixed)
        self.assertIn("施加位移中位数 2.700", mixed)
        self.assertNotIn("已关闭补充位移", mixed)

    def test_clash_links_count_only_guard_and_use_game_times(self):
        result = analyze.analyze(self.log(
            row(0, "clash", "One", 1, "parry"), row(1, "mark", key=2),
            row(100, "clash_link", "Second", 2, "guard", extra="from=First|waitMs=20|guardMs=180"),
            row(200, "clash_link", "Third", 3, "guard", extra="from=Second|waitMs=60|guardMs=140"),
            row(300, "clash_link", "Plunge", 4, "guard", extra="from=Third|waitMs=80|guardMs=120"),
            row(400, "clash_link", "Second", 5, "expired", extra="from=First|waitMs=230|guardMs=0")))
        self.assertIn("拼刀回调 1 次", result)
        self.assertIn("拼刀无敌期间接招 3 次（第一刀接第二刀 × 1、第二刀接第三刀 × 1、第三刀接坠地 × 1）", result)
        self.assertIn("从拼刀到接招用时 60.0 / 80.0 / 80.0（3），接招时剩余无敌 140.0 / 180.0 / 180.0（3）", result)
        self.assertIn("拼刀后接招 #2 Second guard · 从第一刀接招，等待 20 ms，剩余无敌 180 ms", result)

    def test_clash_link_without_original_part_or_valid_durations(self):
        result = analyze.analyze(self.log(
            row(100, "clash_link", "Third", 3, "guard", extra="from=Second|waitMs=-1|guardMs=nan")))
        self.assertIn("拼刀无敌期间接招 1 次", result)
        self.assertIn("从拼刀到接招用时 —，接招时剩余无敌 —", result)
        self.assertNotIn("拼刀回调", result)

    def test_first_draw_from_session(self):
        result = analyze.analyze(self.log(
            row(0, "session", extra="responsive=True|firstMs=80"),
            row(1, "stage", stage="Draw1"), row(81, "stage", stage="Cut1A"),
            row(100, "session", extra="responsive=True"),
            row(101, "stage", stage="Draw1"), row(241, "stage", stage="Cut1A")))
        self.assertIn("Draw1 → Cut1A | 80.0 / 80.0 / 80.0（1） | 80 |", result)
        self.assertIn("Draw1 → Cut1A | 140.0 / 140.0 / 140.0（1） | 140 |", result)

    def test_scene_display_and_three_hits(self):
        events = [row(0, "display", "Sly", why="repair_both", extra="slide=Out|body=0"),
                  row(1, "display", "Sly", why="verify", extra="slide=In|body=1"),
                  row(2, "rage_depart", "Rage", 7, "floor", axis_x=0, axis_y=0, target_dx=5, vx=-16)]
        for key in (1, 2):
            for n in range(1, 4):
                attrs = f"round=1|beat={n}"
                events.append(row(len(events), "rage_pulse", "Rage", key, "open", extra=attrs))
                uid = 18 if key == 1 or n == 1 else 19
                events.append(row(len(events), "damage_out", "Boss", key, extra=attrs+f"|loss=1|uid={uid}"))
        report = analyze.analyze(self.log(*events))
        self.assertIn("尝试恢复 1 次", report)
        self.assertIn("同时恢复", report)
        self.assertIn("复查", report)
        self.assertIn("首步横向反向 1 次", report)
        self.assertIn("三段均开启 2 轮，确认同一目标三段全中 1 轮", report)

    def test_rage_walls_and_speed(self):
        def speed(ms, phase, stage, x, y):
            return row(ms, "sample", skill="Rage", stage=stage, phase=phase, vx=x, vy=y)
        path = self.log(row(0, "press", "attack", 1),
                        row(100, "rage_wall", "Rage", 1, "left"),
                        row(360, "rage_leave", "Rage", 1, "launch"),
                        row(600, "rage_wall", "Rage", 1, "right"),
                        speed(620, 2, "Fly", 35, 0), speed(640, 1, "Frenzy", 15, 3),
                        speed(660, 2, "Frenzy", 2.4, -3.2), speed(680, 2, "Frenzy", "?", 4))
        report = analyze.analyze(path)
        self.assertIn("4.00 / 4.00 / 4.00（1）", report)
        self.assertIn("左墙贴附 1 次，右墙贴附 1 次，蹬出 1 次", report)

    def test_vertical_separate_from_walls(self):
        path = self.log(row(0, "press", "attack", 1),
                        row(40, "rage_surface", "Rage", 1, "floor"),
                        row(300, "rage_depart", "Rage", 1, "floor"),
                        row(600, "rage_surface", "Rage", 1, "ceiling"),
                        row(620, "release", "attack", 1))
        report = analyze.analyze(path)
        self.assertIn("贴地 1 次，向上蹬出 1 次。贴顶 1 次，向下蹬出 0 次", report)
        self.assertNotIn("左墙贴附", report)

    def test_grace_counts_only_matching_fired_across_parts(self):
        self.log(row(0, "press", "attack", 4),
                 row(423, "charge", "attack", 4, "grace", extra="heldMs=424|needMs=450|timerMs=423"))
        self.log(row(423, "charge", "attack", 4, "fired", extra="heldMs=424|needMs=450|timerMs=423"),
                 row(450, "mark", key=3),
                 row(1000, "charge", "attack", 5, "fired", extra="timerMs=535"), part=1)
        report = analyze.analyze(self.folder)
        for text in ("原生剑技确认触发 2 次", "40 毫秒松键容错记录 1 条，其中 1 条随后有同编号",
                     "| 松键容错 grace | 1 | 424.0 / 424.0 / 424.0（1） |", "缺少处理记录的按键 0 次",
                     "常态蓄力 #4 attack grace · heldMs=424 needMs=450 timerMs=423"):
            self.assertIn(text, report)

    def test_grace_alone_or_across_scenes_is_not_a_confirmed_pair(self):
        path = self.log(row(0, "charge", "attack", 6, "grace"), row(1, "stop", why="transition"),
                        row(100, "scene", scene="新房间"), row(120, "charge", "attack", 6, "fired"),
                        row(200, "charge", "attack", 0, "grace"), row(200, "charge", "attack", 0, "fired"),
                        row(300, "charge", "attack", 7, "grace"))
        report = analyze.analyze(path)
        self.assertIn("原生剑技确认触发 2 次", report)
        self.assertIn("40 毫秒松键容错记录 3 条，其中 0 条随后有同编号", report)

    def test_charge_stages_follow_original_attack_across_parts_and_mark(self):
        self.log(row(0, "press", "attack", 10),
                 row(0, "charge", "attack", 10, "press", extra="heldMs=0|needMs=550|timerMs=0"),
                 row(220, "charge", "attack", 10, "charging", extra="heldMs=220|needMs=550|timerMs=210"),
                 row(560, "charge", "attack", 10, "ready", extra="heldMs=560|needMs=550|timerMs=550"))
        self.log(row(610, "charge", "attack", 10, "release", extra="heldMs=610|needMs=550|timerMs=550"),
                 row(611, "charge", "attack", 10, "fired", extra="heldMs=610|needMs=550|timerMs=550"),
                 row(611, "accept", "attack", 10, "CanNailArt"),
                 row(620, "mark", key=8), part=1)
        report = analyze.analyze(self.folder)
        self.assertIn("缺少处理记录的按键 0 次", report)
        self.assertIn("### 常态蓄力", report)
        self.assertIn("原生剑技确认触发 1 次", report)
        self.assertIn("| 原生确认触发 fired | 1 | 610.0 / 610.0 / 610.0（1） |", report)
        self.assertIn("蓄满后未见触发 0 组，松开后未见触发 0 组", report)
        marker = report.split("#### 标记 #8")[1]
        for stage in ("press", "charging", "ready", "release", "fired"):
            self.assertIn("常态蓄力 #10 attack " + stage, marker)
        self.assertIn("heldMs=610 needMs=550 timerMs=550", marker)

    def test_charge_ready_release_short_and_cancel_are_not_fired_or_lost(self):
        path = self.log(row(0, "press", "attack", 1), row(1, "route", "attack", 1, "native"),
                        row(570, "charge", "attack", 1, "ready"),
                        row(590, "charge", "attack", 1, "release"),
                        row(600, "press", "attack", 2), row(820, "charge", "attack", 2, "short"),
                        row(850, "press", "attack", 3), row(900, "charge", "attack", 3, "cancel"),
                        row(950, "press", "attack", 4), row(990, "charge", "attack", 4, "tap"),
                        row(999, "press", "jump", 5))
        report = analyze.analyze(path)
        for label in ("蓄满 ready", "松开 release", "未蓄满 short", "取消 cancel", "点按 tap"):
            self.assertIn("| " + label + " | 1 |", report)
        self.assertIn("原生剑技确认触发 0 次", report)
        self.assertIn("蓄满后未见触发 1 组，松开后未见触发 1 组", report)
        self.assertIn("缺少处理记录的按键 1 次", report)
        self.assertIn("未消费记录 无。取消或中断 无", report)

    def test_charge_fired_without_press_or_valid_durations(self):
        self.log(row(0, "press", "attack", 1), day=23)
        self.log(row(10, "charge", "attack", 0, "fired", extra="heldMs=NaN|needMs=-20|timerMs=inf"),
                 row(90, "charge", "attack", 9, "fired", extra="heldMs=480|timerMs=470"),
                 row(100, "charge", "jump", 5, "fired"))
        report = analyze.analyze(self.folder)
        self.assertIn("原生剑技确认触发 2 次", report)
        self.assertIn("| 原生确认触发 fired | 2 | 480.0 / 480.0 / 480.0（1） | — | 470.0 / 470.0 / 470.0（1） |", report)
        self.assertNotIn("20261223", report)

    def test_old_attack_events_do_not_imply_a_charge(self):
        path = self.log(row(1, "press", "attack", 1), row(20, "release", "attack", 1),
                        row(25, "accept", "attack", 1, "CanNailArt"))
        report = analyze.analyze(path)
        self.assertNotIn("常态蓄力", report)
        self.assertIn("缺少处理记录的按键 1 次", report)

    def test_enemy_position_and_damage_context(self):
        path = self.log(
            row(1, "press", "attack", key=1),
            row(100, "enemy", "远敌", why="target", step=5, extra="uid=33|hp=99|dx=3|dy=4|gap=2|los=0"),
            row(101, "enemy", "近敌", why="nearby", step=5,
                extra="uid=44|hp=32|dx=-2|dy=0|ex=8|ey=5|gap=0|los=1|state=Dash|stateAge=200|stateEta=90"
                      "|range=3.62|vx=2.2|vy=-0.5|horizon=200|px=8.44|py=4.9|closest=120|miss=0.2|eta=0|blade=20"),
            row(105, "cancel", "Third", key=1, stage="Rise", why="nail_release"),
            row(106, "damage_in", "近敌", why="contact", x=10, y=5,
                extra="uid=44|source=近敌碰撞体|before=5|after=4|loss=1"),
            row(107, "hurt", why="recoil", x=10, y=5),
            row(108, "mark", key=2, x=10, y=5, axis_x=-1, axis_y=0),
            row(109, "damage_out", "远敌", why="nail", extra="uid=33|source=Slash|before=99|after=91|loss=8"),
            row(110, "damage_out", "远敌", extra="loss=0"), row(111, "damage_out", "远敌", extra="loss="))
        report = analyze.analyze(path)
        for text in ("远敌 | 1 | 5 | 2", "近敌 | 1 | 2 | 0 | 1", "门槛为 3.62",
                     "玩家血量下降 1 次，共 1 点", "敌方血量下降 1 次，共 8 点。零下降 1 条，变化未知 1 条",
                     "近敌碰撞体", "0.106 | 练习,房 | (10, 5) | Idle（此前取消 Rise）", "前 6 ms 采样"):
            self.assertIn(text, report)
        marker = report.split("#### 标记 #2")[1]
        for text in ("最近 近敌 #44", "锁定 远敌 #33", "预计 200 ms 后 (8.44, 4.9)", "预计 120 ms 后最近",
                     "预计开刀 20 ms", "状态预计剩余 90 ms", "地形遮挡", "相对(-2, 0)", "axis_x=-1",
                     "x=10 y=5", "玩家血量 近敌", "敌方血量 远敌"):
            self.assertIn(text, marker)

    def test_checks_are_actual_minus_predicted_and_separate_horizons(self):
        path = self.log(
            row(1, "forecast_check", "敌", extra="uid=33|horizon=200|elapsed=200|error=0.01"),
            row(2, "forecast_check", "敌", extra="uid=33|horizon=200|elapsed=220|error=0.33"),
            row(3, "forecast_check", "敌", extra="uid=34|horizon=500|elapsed=510|error=10"),
            row(4, "forecast_check", "敌", extra="uid=34|horizon=500|error=NaN"),
            row(5, "blade_check", "First", extra="expected=140|actual=160|error=20"),
            row(6, "blade_check", "First", extra="expected=140|actual=130"),
            row(7, "state_check", "敌", extra="state=Antic|expected=400|actual=340|error=-60"),
            row(8, "state_check", "敌", extra="state=Antic|expected=|actual=NaN|error="))
        report = analyze.analyze(path)
        self.assertIn("| 200 | 210.0 / 220.0 / 220.0（2） | 0.17 / 0.33 / 0.33（2）", report)
        self.assertIn("10.00 / 10.00 / 10.00（1）", report)
        self.assertIn("15.0 / 20.0 / 20.0（2） | +5.0", report)
        self.assertIn("敌 · Antic", report)
        self.assertIn("60.0 / 60.0 / 60.0（1） | -60.0", report)
        self.assertIn("本场没有标记", report)

    def test_nearest_is_not_carried_across_breaks(self):
        for event in ("scene", "stop", "pause", "resume", "scan_empty", "switch", "elapsed"):
            with self.subTest(event=event):
                room = "其他" if event == "switch" else "练习,房"
                path = self.log(row(100, "enemy", "旧敌", extra="uid=7|dist=1|eta=89"),
                                row(101, event, scene=room),
                                row(500 if event == "elapsed" else 102, "mark", key=1, scene=room),
                                row(505, "damage_in", "未知", scene=room, extra="loss=1"))
                report = analyze.analyze(path, window=0)
                self.assertNotIn("旧敌", report.split("### 玩家掉血位置")[1])
                self.assertIn("| 89 ms |", report)

    def test_sparse_enemy_timeline_and_hit_without_hp_watch(self):
        path = self.log(*(row(i * 40, "enemy", "移动", step=i, extra="uid=7|dx=3|dy=0|state=Walk")
                          for i in range(150)),
                        row(6000, "hurt", stage="Rise", x=1.25, y=2.5), row(6001, "mark", key=2))
        report = analyze.analyze(path, window=8)
        self.assertIn("### 受伤状态位置", report)
        self.assertIn("| (1.25, 2.5) | Rise |", report)
        time = report.split("#### 标记")[1]
        self.assertLessEqual(time.count("敌情 ·"), 12)
        self.assertGreater(time.count("敌情 ·"), 5)

    def test_terrain_settings_and_prior_move(self):
        path = self.log(
            row(2, "options", "NORMAL", extra="interval=100|radius=22|limit=3|horizon=200|range=3.62"
                "|terrain=True|damage=True|verify=False|enemies=True"),
            row(3, "terrain", extra="left=1|right=|up=2|down=0|cx=1|cy=5"),
            row(4, "enemy", "消失", extra="scan=1|dist=10"),
            row(5, "scan_empty"),
            row(6, "mark", key=1),
            row(7, "blade_forecast", "First", extra="expected=100"),
            row(8, "damage_in", "接触物", extra="loss=1|priorSkill=Third|priorStage=Rise|hx=-1|hy=10"),
            row(9, "scan_error", why="TestException"))
        report = analyze.analyze(path)
        for text in ("NORMAL　每 100 ms", "上限 3 个", "敌人、地形、扣血", "TestException", "同帧先前 Third / Rise",
                     "预计 100 ms 后开刀", "关联对象位置 (-1, 10)", "地形间距 左1，右—，上2，下0"):
            self.assertIn(text, report)
        self.assertNotIn("消失", report.split("### 玩家掉血位置")[1].split("### 实战标记")[0])

    def test_player_timing(self):
        f = self.log(row(0, "session", extra="combo=720|responsive=True"),
                     row(1, "begin", "First"), row(1, "stage", stage="Draw1"),
                     row(141, "stage", stage="Cut1A"), row(400, "begin", "Rage", why="shortcut"),
                     row(400, "stage", stage="Brake"), row(540, "stage", stage="Frenzy"),
                     row(2000, "begin", "Rage", why="phase2"), row(2000, "stage", stage="Brake"),
                     row(2340, "stage", stage="Frenzy"))
        report = analyze.analyze(f)
        lines = [s for s in report.splitlines() if "Brake → Frenzy" in s or "Draw1 → Cut1A" in s]
        self.assertEqual([s.split("|")[-2].strip() for s in lines], ["140", "140", "340"])

    def test_rage_references_by_session_and_origin(self):
        for config, origin, brake, breathe in (
                ("responsive=True", "phase2", 340, 340),
                ("responsive=True|rageMs=120", "phase2", 120, 140),
                ("responsive=True|rageMs=120", "shortcut", 140, 140),
                ("responsive=False|rageMs=333", "phase2", 340, 340),
                ("responsive=False|rageMs=333", "shortcut", 340, 340)):
            with self.subTest(config=config, origin=origin):
                path = self.log(row(0, "session", extra=config),
                                row(1, "begin", "Rage", 1, origin),
                                row(1, "stage", key=1, stage="Brake"),
                                row(1 + brake, "stage", key=1, stage="Frenzy"),
                                row(501 + brake, "stage", key=1, stage="Breathe"),
                                row(501 + brake + breathe, "stage", key=1, stage="Away"),
                                row(1100, "end", "Rage", 1))
                report = analyze.analyze(path)
                refs = [int(s.split("|")[-2]) for s in report.splitlines() if " → " in s]
                self.assertEqual(refs, [brake, 500, breathe])
                self.assertEqual("### F7" in report, origin == "phase2")

    def test_rage_target_lock_brake_and_damage(self):
        path = self.log(
            row(0, "begin", "Rage", 1, "phase2"),
            row(1, "rage_aim", key=1, extra="action=lock|enemy=15|name=敌一|dist=7"),
            row(2, "rage_aim", key=1, extra="action=switch|enemy=18|name=敌二|dist=6"),
            row(100, "stage", key=1, stage="Brake"),
            row(100, "rage_brake", key=1, extra="reason=close|dist=5|extended=1|windupMs=120"),
            row(220, "stage", key=1, stage="Frenzy"),
            row(220, "blade", key=1, blade="Spin", target_dx=-3, target_dy=0),
            row(220, "damage_out", key=1, extra="loss=8"),
            row(225, "rage_aim", key=1, extra="action=lost|enemy=18|name=敌二|dist="),
            row(225, "mark", key=9), row(720, "blade", key=1, blade="Off"),
            row(950, "end", "Rage", 1))
        report = analyze.analyze(path)
        for text in ("| Brake → Frenzy | 120.0 / 120.0 / 120.0（1） | 120 |",
                     "记录到锁定 | 1 | 1 | 0 | 100.0", "5.00 / 5.00 / 5.00（1） | 3.00",
                     "1 次在刀窗内记录到敌方掉血", "lock × 1、switch × 1、lost × 1",
                     "close × 1，其中延长追击 1 次", "action=switch enemy=18 name=敌二 dist=6",
                     "reason=close dist=5 extended=1 windupMs=120"):
            self.assertIn(text, report)

    def test_rage_old_target_data_and_incomplete_records(self):
        path = self.log(
            row(1, "begin", "Rage", 1, "phase2"),
            row(2, "enemy", "路过", 1, "nearest", extra="dist=4"),
            row(3, "blade", key=1, blade="Spin"),
            row(4, "enemy", "后续目标", 1, "target", extra="dist=3"),
            row(6, "end", "Rage", 1),
            row(7, "begin", "Rage", 2, "phase2", target_dx=0, target_dy=0),
            row(8, "cancel", "Rage", 2, "nail_release", stage="Brake"),
            row(9, "begin", "Rage", 3, "phase2"),
            row(10, "enemy", "目标", 3, "target", extra="dist=3"),
            row(11, "blade", key=3, blade="Spin"),
            row(12, "end", "Rage", 3),
            row(13, "begin", "Rage", 4, "phase2", target_dx=1, target_dy=1),
            row(14, "stop", why="transition"), row(15, "scene"),
            row(16, "begin", "Rage", 5, "phase2"))
        report = analyze.analyze(path)
        for text in ("起招 5 次，有结束或取消记录 3 次。切场 1 次，其他停止或缺少结尾 1 次",
                     "记录到锁定 | 2 | 1 | 1", "未记录锁定 | 1 | 1 | 0", "Brake / nail_release × 1"):
            self.assertIn(text, report)

    def test_rage_held_rounds_and_first_blade_clock(self):
        path = self.log(
            row(0, "session", why="2.6.0", extra="responsive=True|rageMs=120"),
            row(5, "press", "attack", 4), row(10, "begin", "Rage", 4, "phase2"),
            row(40, "stage", key=4, stage="Brake"),
            row(160, "stage", key=4, stage="Frenzy"),
            row(160, "rage_edge", key=4, extra="round=1|gap=3.4|reach=3.62|margin=0.22|held=1"),
            row(160, "blade", key=4, blade="Spin"),
            row(180, "blade", key=4, blade="Spin"),  # A duplicate shape notification isn't a new window.
            row(660, "stage", key=4, stage="Breathe"), row(660, "blade", key=4, blade="Off"),
            row(800, "stage", key=4, stage="Fly"),
            row(830, "stage", key=4, stage="Brake"),
            row(950, "stage", key=4, stage="Frenzy"),
            row(950, "blade", key=4, blade="Spin"),
            row(950, "rage_edge", key=4, extra="round=2|gap=3.8|reach=3.62|margin=-0.18|held=1"),
            row(1450, "stage", key=4, stage="Breathe"), row(1450, "blade", key=4, blade="Off"),
            row(1590, "stage", key=4, stage="Brake"),
            row(1690, "release", "attack", 4),
            row(1710, "stage", key=4, stage="Frenzy"),
            row(1710, "blade", key=4, blade="Spin"),
            row(1710, "rage_edge", key=4, extra="round=3|gap=|reach=3.62|margin=|held=0"),
            row(1750, "mark", key=1), row(2210, "blade", key=4, blade="Off"),
            row(2350, "end", "Rage", 4, "complete"))
        report = analyze.analyze(path)
        for text in ("| Rage | phase2 | 1 | 155.0 / 155.0 / 155.0（1） |",
                     "Breathe → Fly | 140.0 / 140.0 / 140.0（1） | 140 |",
                     "Breathe → Brake | 140.0 / 140.0 / 140.0（1） | 140 |",
                     "记录到锁定 | 1 | 1 | 0", "共开刀 3 轮", "#4 共 3 轮",
                     "记录 3 轮，开刀时仍按住攻击 2 轮。有效目标间距 2 轮，未记录间距 1 轮",
                     "最近点的距离为 3.60 / 3.80 / 3.80（2）", "外缘余量为 0.02 / 0.22 / 0.22（2）",
                     "负值 1 轮", "旋斩外缘 #4", "round=2 gap=3.8 reach=3.62 margin=-0.18 held=1"):
            self.assertIn(text, report)

        self.assertNotIn("电锯分段判定", report)

    def test_saw_pulses_are_subdivisions_with_explicit_damage_only(self):
        self.log(row(0, "press", "attack", 4), row(1, "begin", "Rage", 4, "phase2"),
                 row(100, "rage_edge", "Rage", 4, "spin", extra="round=1|gap=4.848|reach=5.068"),
                 row(100, "blade", key=4, blade="Spin"),
                 row(100, "rage_pulse", "Rage", 4, "open", extra="round=1|beat=1|reach=5.068|gap=4.848"),
                 row(101, "damage_out", "敌甲", 4, "Nail", extra="loss=20|round=1|beat=1"),
                 row(102, "damage_out", "敌乙", 4, "Nail", extra="loss=9|round=1|beat=1"),
                 row(240, "rage_pulse", "Rage", 4, "gap", extra="round=1|beat=0"),
                 row(250, "damage_out", "敌甲", 4, "Generic", extra="loss=90"),
                 row(280, "rage_pulse", "Rage", 4, "open", extra="round=1|beat=2"))
        self.log(row(281, "damage_out", "敌甲", 4, "Nail", extra="loss=15|round=1|beat=2"),
                 row(282, "damage_out", "敌乙", 4, "Nail", extra="loss=0|round=1|beat=2"),
                 row(410, "rage_pulse", "Rage", 4, "gap", extra="round=1|beat=0"),
                 row(440, "rage_pulse", "Rage", 4, "open", extra="round=1|beat=3"),
                 row(442, "damage_out", "敌甲", 4, "Nail", extra="loss=10|round=1|beat=3"),
                 row(443, "damage_out", "敌乙", 4, "Nail", extra="loss=|round=1|beat=3"),
                 row(445, "mark", key=7), row(600, "blade", key=4, blade="Off"),
                 row(760, "blade", key=4, blade="Spin"),
                 row(760, "rage_pulse", "Rage", 4, "open", extra="round=2|beat=1"),
                 row(780, "blade", key=4, blade="Off"), row(780, "cancel", "Rage", 4, "jump"), part=1)
        report = analyze.analyze(self.folder)
        for text in ("共开刀 2 轮", "#4 共 2 轮", "### 电锯分段判定",
                     "| 第 1 段 | 2 | 2 | 29 | 0 | 0 |", "| 第 2 段 | 1 | 1 | 15 | 1 | 0 |",
                     "| 第 3 段 | 1 | 1 | 10 | 0 | 1 |"):
            self.assertIn(text, report)
        marker = report.split("#### 标记 #7")[1]
        self.assertIn("电锯判定 #4 Rage open · round=1 beat=1 reach=5.068 gap=4.848", marker)
        self.assertIn("电锯判定 #4 Rage gap · round=1 beat=0", marker)
        self.assertIn("敌方血量 #4 敌甲 Nail · round=1 beat=3", marker)

    def test_saw_fragment_and_invalid_tags_do_not_invent_rounds(self):
        self.log(row(1, "rage_pulse", "Rage", 0, "open", extra="round=7|beat=2"),
                 row(2, "damage_out", "敌甲", 0, "Nail", extra="round=7|beat=2|loss=13"),
                 row(3, "damage_out", "敌甲", 0, "Nail", extra="round=7|beat=1|loss=4"),
                 row(4, "rage_pulse", "Rage", 0, "open", extra="round=7|beat=4"),
                 row(5, "damage_out", "敌甲", 0, extra="round=0|beat=1|loss=99"),
                 row(6, "damage_out", "敌甲", 0, extra="round=nan|beat=3|loss=80"),
                 row(7, "damage_in", "敌乙", 0, extra="round=7|beat=2|loss=5"))
        report = analyze.analyze(self.folder)
        self.assertIn("| 第 1 段 | 0 | 1 | 4 | 0 | 0 |", report)
        self.assertIn("| 第 2 段 | 1 | 1 | 13 | 0 | 0 |", report)
        self.assertIn("| 第 3 段 | 0 | 0 | 0 | 0 | 0 |", report)
        self.assertIn("电锯轮次或段号无效 × 3", report)
        self.assertNotIn("共开刀", report)

    def test_rage_travel_guard_and_interruptions(self):
        path = self.log(
            row(1, "begin", "Rage", 1, "phase2"),
            row(10, "rage_guard", key=1, extra="kind=spike|action=brake|clearance=1.1"),
            row(30, "rage_guard", key=1, extra="kind=spike|action=slide|clearance=0"),
            row(35, "mark", key=1), row(230, "end", "Rage", 1, "release"),
            row(300, "begin", "Rage", 2, "phase2"),
            row(310, "rage_guard", key=2, extra="kind=spike|action=brake|clearance=2.1"),
            row(315, "cancel", "Rage", 2, "dash", stage="Fly"),
            row(330, "begin", "Rage", 3, "phase2"),
            row(340, "rage_guard", key=3, extra="kind=water|action=stop|clearance="),
            row(360, "stop", why="transition"),
            row(370, "begin", "Rage", 4, "shortcut"),
            row(380, "rage_guard", key=4, extra="kind=other|action=brake|clearance=20"),
            row(400, "end", "Rage", 4))
        report = analyze.analyze(path)
        for text in ("起招 3 次，有结束或取消记录 2 次。切场 1 次", "0 轮 × 2",
                     "未开刀正常结束 1 次，开刀前取消 1 次。长按攻击飞行后松键可能只完成移动",
                     "| spike | brake | 2 | 1.60 / 2.10 / 2.10（2） |",
                     "| spike | slide | 1 | 0.00 / 0.00 / 0.00（1） |", "| water | stop | 1 | — |",
                     "飞行避险 #1", "kind=spike action=brake clearance=1.1"):
            self.assertIn(text, report)
        self.assertNotIn("| other | brake", report)

    def test_rage_edge_zero_and_stale_samples(self):
        path = self.log(
            row(1, "begin", "Rage", 1, "phase2"),
            row(120, "blade", key=1, blade="Spin"),
            row(120, "rage_edge", key=1, extra="round=1|gap=0|reach=3.62|margin=3.62|held=1"),
            row(120, "rage_edge", key=1, extra="round=1|gap=3|reach=3.62|margin=0.62|held=1"),
            row(120, "rage_edge", key=0, extra="round=1|gap=30|reach=3.62|margin=-26.38|held=1"),
            row(120, "rage_guard", key=0, extra="kind=stale|action=stop|clearance=1.1"),
            row(121, "cancel", "Rage", 1, "damage", stage="Frenzy"),
            row(150, "begin", "Rage", 2, "phase2"),
            row(270, "rage_edge", key=2, extra="round=1|gap=3|reach=3.62|margin=0.62|held=0"),
            row(270, "blade", key=2, blade="Spin"), row(271, "stop", why="transition"))
        report = analyze.analyze(path)
        for text in ("共开刀 1 轮", "记录到锁定 | 1 | 1 | 0", "未开刀正常结束 0 次，开刀前取消 0 次",
                     "最近点的距离为 0.00 / 0.00 / 0.00（1）", "旋斩轮次无效或重复 × 1"):
            self.assertIn(text, report)
        self.assertNotIn("#### 飞行避险", report)

    def test_recent_session_parts_and_single_file(self):
        self.log(row(1, "press", "dash", 1), day=23)
        self.log(row(0, "session"), row(5, "press", "attack", 1), row(10, "route", "attack", 1, "queued"))
        latter = self.log(row(305, "begin", "Second", 1, "chain"), part=1)
        self.log(row(0, "session"), row(8, "mark", key=1), day=25)
        report = analyze.analyze(self.folder)
        self.assertIn("2 个文件", report)
        self.assertNotIn("20261223", report)
        self.assertNotIn("20261225", report)
        self.assertIn("排队到起招用时 295.0", report)
        self.assertIn("300.0 / 300.0 / 300.0（1）", report)
        report = analyze.analyze(latter)
        self.assertIn("只读取指定文件", report)
        self.assertIn("排队 0 次", report)
        self.assertIn("| Second | 1 |", report)

    def test_all_are_chronological_and_never_share_ids(self):
        self.log(row(0, "press", "attack", 1), row(10, "route", "attack", 1, "queued"), day=25)
        self.log(row(0, "press", "jump", 1), row(1, "route", "jump", 1, "native"),
                 row(2, "accept", "jump", 1, "HeroJump"), row(3, "accept", "jump", 1, "DoDoubleJump"))
        report = analyze.analyze(self.folder, all_sessions=True)
        self.assertLess(report.index("20261224"), report.index("20261225"))
        self.assertIn("| 跳跃 | 1 | native × 1 | 1.0 / 1.0 / 1.0（1） | 2.0 / 2.0 / 2.0（1） | — |", report)
        self.assertIn("结果未记录 1 次", report)

    def test_route_outcomes_cancel_and_auto(self):
        path = self.log(row(0, "press", "attack", 1), row(2, "route", "attack", 1, "queued"),
                        row(10, "press", "attack", 2), row(11, "route", "attack", 2, "full"),
                        row(20, "press", "jump", 3), row(20, "route", "jump", 3, "cancel_to_native"),
                        row(21, "cancel", "First", 0, "jump"), row(21, "lost", "attack", 1, "interrupted"),
                        row(23, "accept", "jump", 3, "HeroJump"), row(50, "hurt"),
                        row(51, "begin", "Second", 0, "auto"), row(55, "press", "dash", 4))
        report = analyze.analyze(path)
        for text in ("明确未消费 1 次", "缺少处理记录的按键 1 次", "full × 1", "interrupted × 1",
                     "jump × 1", "受伤记录 1 条", "关联起招 0 次", "| Second | 1 |"):
            self.assertIn(text, report)

    def test_blade_shape_switch_and_multiple_windows(self):
        path = self.log(row(0, "begin", "First", 1),
                        row(50, "stage", stage="Draw1", fixed_ms=20),
                        row(600, "stage", stage="Cut1A", fixed_ms=380),
                        row(600, "blade", key=1, blade="One", play_ms=360),
                        row(680, "blade", key=1, blade="Two", play_ms=420),
                        row(740, "blade", key=1, blade="Off", play_ms=480),
                        row(1250, "end", "First", 1, play_ms=880),
                        row(1300, "begin", "Rage", 0),
                        row(1400, "blade", blade="Spin"), row(1900, "blade", blade="Off"),
                        row(2000, "blade", blade="Spin"), row(2500, "blade", blade="Off"),
                        row(2600, "cancel", "Rage", why="damage"))
        report = analyze.analyze(path)
        self.assertIn("| First | 1 | 360.0 / 360.0 / 360.0（1） | 120.0 / 120.0 / 120.0（1） "
                      "| 400.0 / 400.0 / 400.0（1） |", report)
        self.assertIn("Draw1 → Cut1A | 360.0", report)
        self.assertIn("500.0 / 500.0 / 500.0（2） | — |", report)

    def test_native_incomplete_and_stale_blade_ids(self):
        path = self.log(row(0, "begin", "Up", 3), row(10, "blade", key=3, blade="Native"),
                        row(12, "blade", key=2, blade="Off"), row(400, "end", "Up", 3))
        self.assertIn("| Up | 1 | 10.0 / 10.0 / 10.0（1） | — | — |", analyze.analyze(path))

    def test_wall_time_from_press_to_first_blade_by_origin(self):
        path = self.log(row(5, "press", "attack", 1),
                        row(15, "begin", "Second", 1, "direct", play_ms=10),
                        row(105, "press", "attack", 2), row(110, "route", "attack", 2, "queued"),
                        row(112, "blade", key=2, blade="One"),
                        row(120, "blade", key=1, blade="Off"),
                        row(565, "blade", key=1, blade="Three", play_ms=370),
                        row(625, "blade", key=1, blade="Four", play_ms=430),
                        row(800, "begin", "Second", 2, "chain", play_ms=500),
                        row(1345, "blade", key=2, blade="Three", play_ms=860),
                        row(1400, "begin", "Second", 0, "auto"), row(1760, "blade", blade="Three"),
                        row(1800, "begin", "Second", 2, "resume"),
                        row(1900, "blade", key=2, blade="Three"),
                        row(2000, "press", "attack", 3), row(2010, "begin", "First", 3, "direct"),
                        row(2015, "cancel", "First", 3, "jump"))
        report = analyze.analyze(path)
        self.assertIn("| Second | direct | 1 | 560.0 / 560.0 / 560.0（1） |", report)
        self.assertIn("| Second | chain | 1 | 1240.0 / 1240.0 / 1240.0（1） |", report)
        self.assertIn("| First | direct | 1 | — |", report)
        self.assertNotIn("| Second | auto |", report)
        self.assertNotIn("| Second | resume |", report)

    def test_cancel_handoff_accept_lost_and_unresolved(self):
        path = self.log(row(0, "press", "jump", 1), row(1, "cancel", "First", 7, "jump"),
                        row(1, "route", "jump", 1, "cancel_to_native"),
                        row(2, "accept", "jump", 1, "HeroJump"),
                        row(20, "press", "dash", 2), row(21, "cancel", "Rage", 3, "dash"),
                        row(21, "route", "dash", 2, "cancel_to_native"),
                        row(25, "lost", "dash", 2, "expired"),
                        row(30, "press", "dash", 3), row(35, "route", "dash", 3, "native"),
                        row(38, "accept", "dash", 3, "HeroDash"),
                        row(40, "press", "dash", 4), row(41, "cancel", "First", 8, "dash"),
                        row(41, "route", "dash", 4, "cancel_to_native"),
                        row(42, "accept", "dash", 0, "HeroDash"))
        report = analyze.analyze(path)
        self.assertIn("跳跃取消记录 1 次，取消后交给原生处理 1 次，其中已接招 1 次", report)
        self.assertIn("冲刺取消记录 2 次，取消后交给原生处理 2 次，其中已接招 0 次，"
                      "未消费 1 次（expired × 1），结果未记录 1 次", report)

    def test_reverse_uses_only_busy_samples_and_handles_gaps(self):
        path = self.log(*(row(ms, "sample", axis_x=x, face=1, vx=v, stage=stage)
                          for ms, x, v, stage in [(0, -1, 0, "Idle"), (50, -.25, 0, "Draw1"),
                                                 (100, -.8, 0, "Draw1"), (150, -1, 10, "Cut1A"),
                                                 (200, -1, 5, "Cut1B"), (450, -1, 0, "Follow1")]))
        report = analyze.analyze(path)
        self.assertIn("4/5 个采样点（80.0%）", report)
        self.assertIn("朝角色面向移动 2 个", report)
        self.assertIn("最长连续反向约 100 ms", report)

    def test_perf_weighted_spikes_not_double_counted(self):
        path = self.log(row(1000, "perf", extra="frames=80|span=1000|max=26.4|over33=0|over50=0"),
                        row(2000, "frame_spike", dt_ms=69.7),
                        row(12000, "perf", extra="frames=10|span=500.0|max=69.7|over33=4|over50=1"),
                        row(13000, "perf", extra="frames=3|span=nan"))
        report = analyze.analyze(path)
        for text in ("60.0 FPS", "90 帧 / 1.50 秒", "最长帧 69.7 ms", "达到 50 ms 共 1 帧",
                     "长帧事件 1 次", "无效帧率区间 × 1"):
            self.assertIn(text, report)

    def test_mark_window_and_numbering(self):
        path = self.log(row(0, "press", "attack", 1), row(500, "press", "jump", 2),
                        row(600, "direction", "move", axis_x=-1, axis_y=.75),
                        row(690, "pause"), row(760, "resume"),
                        row(1000, "mark", key=1), row(1500, "begin", "Second", 1, "chain"),
                        row(1501, "hurt"))
        report = analyze.analyze(path, window=.5)
        timeline = report.split("#### 标记 #1")[1]
        self.assertNotIn("按下 #1", timeline)
        self.assertNotIn("受伤", timeline)
        self.assertIn("-0.500 秒　按下 #2", timeline)
        self.assertIn("+0.500 秒　起招 #1", timeline)
        self.assertIn("练习,房", timeline)
        self.assertIn("方向 move · axis_x=-1 axis_y=0.75", timeline)
        self.assertIn("-0.310 秒　暂停", timeline)
        self.assertIn("-0.240 秒　恢复", timeline)
        self.assertIn("1500.0 / 1500.0 / 1500.0（1）", report)

    def test_utf8_default_folder_cli_and_output(self):
        path = self.log(row(1, "press", "attack", 1))
        with path.open("a", encoding="utf-8") as f:
            f.write("2,3,4,5,6,partial")
        cmd = self.command()
        self.assertEqual(cmd.returncode, 0, cmd.stderr)
        self.assertIn("字段不完整或时间无效的行", cmd.stdout)
        output = self.base / "分析" / "实战.md"
        cmd2 = self.command("--output", str(output))
        self.assertEqual(cmd2.returncode, 0, cmd2.stderr)
        self.assertEqual(cmd.stdout, output.read_text(encoding="utf-8"))
        self.assertNotEqual(self.command("--output", str(path)).returncode, 0)

    def test_motion_transitions_count_only_recognized_starts_across_parts(self):
        self.log(*(row(i, "motion_transition", name, 0, "start") for i, name in enumerate((
            "IdleRun", "ShortRun", "TurnRun", "LandIdle", "LandRun", "LandWalk",
            "AirCutIdle", "AirCutRun", "DashRun", "SlashRun"))))
        self.log(row(11, "motion_transition", "TurnRun", 0, "start"),
                 row(12, "motion_transition", "TurnRun", 0, "finish"),
                 row(13, "motion_transition", "None", 0, "start"), part=1)
        report = analyze.analyze(self.folder)
        self.assertIn("起步与转身共 4 次，站立起跑 1 次、短起步 1 次、转身起跑 2 次", report)
        self.assertIn("普通落地共 3 次，落地站稳 1 次、落地续跑 1 次、落地慢走 1 次", report)
        self.assertIn("空斩落地共 2 次，空斩落地站稳 1 次、空斩落地续跑 1 次", report)
        self.assertIn("收势续跑共 2 次，冲刺续跑 1 次、挥刀续跑 1 次", report)
        self.assertNotIn("弹反反击收刀接 J", report)
        self.assertIn("动作过渡实际开始次数", analyze.compare_html(self.folder))

    def test_counter_j_requires_real_begin_after_resume_in_same_room(self):
        self.log(row(1, "route", "attack", 9, "parry_j"),
                 row(2, "parry_j", "attack", 9, "cross"),
                 row(3, "parry_j", "attack", 9, "resume"),
                 row(4, "parry_j", "attack", 9, "resume"),
                 row(5, "accept", "attack", 9, "StartSlash"))
        self.log(row(6, "begin", "First", 9, "direct"),
                 row(7, "begin", "First", 9, "direct"),
                 row(8, "parry_j", "attack", 10, "resume"),
                 row(9, "accept", "attack", 10, "StartSlash"),
                 row(10, "begin", "First", 11, "direct"),
                 row(11, "begin", "First", 10, "resume"),
                 row(12, "scene", "room"),
                 row(13, "begin", "First", 10, "direct"),
                 row(14, "parry_j", "attack", 12, "outside"),
                 row(15, "parry_j", "attack", 13, "cross"),
                 row(16, "parry_j", "attack", 13, "timeout"),
                 row(17, "parry_j", "attack", 14, "cancel"),
                 row(18, "parry_j", "attack", 14, "cancel"),
                 row(19, "parry_j", "attack", 0, "cancel"),
                 row(20, "route", "attack", 15, "parry_j"),
                 row(21, "begin", "First", 15, "direct"), part=1)
        report = analyze.analyze(self.folder)
        self.assertIn("候选按键 2 次，跨过收刀 2 次，恢复控制后转交 2 次，转交后同编号实际起招 1 次", report)
        self.assertIn("未跨过收刀窗口 1 次，取消 1 次，超时 1 次", report)
        self.assertNotIn("动作过渡实际开始次数", report)
        self.assertIn("弹反反击收刀接 J", analyze.compare_html(self.folder))

    def test_legacy_logs_do_not_add_empty_transition_sections(self):
        self.log(row(0, "session", why="2.67.2"), row(1, "press", "attack", 1),
                 row(2, "route", "attack", 1, "native"), row(3, "begin", "First", 1, "direct"))
        for report in (analyze.analyze(self.folder), analyze.compare_html(self.folder)):
            self.assertNotIn("动作过渡实际开始次数", report)
            self.assertNotIn("弹反反击收刀接 J", report)

    def test_no_press_or_no_logs(self):
        with self.assertRaisesRegex(ValueError, "没有 CSV"):
            analyze.analyze(self.folder)
        self.log(row(0, "session"), row(1, "stop"))
        with self.assertRaisesRegex(ValueError, "含按键"):
            analyze.analyze(self.folder)
        self.assertIn("无完整 perf", analyze.analyze(self.folder, all_sessions=True))


if __name__ == "__main__":
    unittest.main()
