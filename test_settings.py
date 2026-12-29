"""Run python test_settings.py [--gui] from the source folder. Uses temporary configs only."""
import codecs
import re
import runpy
import sys
import tempfile
import tkinter as tk
import types
import unittest
from decimal import Decimal
from pathlib import Path
from unittest.mock import patch

HERE = Path(__file__).parent
m = types.SimpleNamespace(**runpy.run_path(str(HERE / 'settings.pyw')))
GUI = "--gui" in sys.argv
if GUI:
    sys.argv.remove("--gui")


def sample(keys=None):
    groups={}
    for key,p in m.PARAMS.items():
        if keys is None or key in keys:
            groups.setdefault(p.section,[]).append(f"  {key} = {str(p.default).lower()}  # 保留注释")
    text="## 保留顺序\r\n[SlyOther]\r\nTapMs = 666\r\nOther = 右键\r\n"
    for section,lines in groups.items():
        text+=f"\r\n[{section}]\r\n"+"\r\n".join(lines)+"\r\n"
    return text+"[Unrelated]\r\nKeep = true"


class Fixture(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.path=Path(temp.name)/"mock.cfg"
        self.path.write_bytes(sample().encode('utf8'))
        self.vars=m.Snapshot.save.__globals__

    def test_boundaries_presets_and_types(self):
        self.assertEqual(len(m.REQUIRED),15)
        self.assertEqual(len(m.PARAMS),61)
        self.assertEqual(m.DEFAULTS["PlungeTrimMs"],"60")
        self.assertEqual(m.PRESETS["第四刀从容收势"]["PlungeTrimMs"],"0")
        self.assertEqual(len(m.RECORDING),16)
        self.assertEqual(len(m.PRESETS),8)
        self.assertEqual(m.DEFAULTS["ReleaseGraceMs"],"50")
        for key,value in m.DEFAULTS.items():
            self.assertEqual(m.checked(key,value),value,key)
        for preset in m.PRESETS.values():
            for key,value in preset.items():self.assertEqual(m.checked(key,value),value,key)
        for key,(_,_,lo,hi,_) in m.NUMBERS.items():
            for v in [lo,hi]:self.assertEqual(m.checked(key,str(v)),str(v),key)
            for v in ["",int(lo)-1,int(hi)+1,"NaN","-0.1","1e2","9"*26]:
                with self.assertRaises(ValueError,msg=(key,v)):m.checked(key,v)
        for key in m.INTS:
            with self.assertRaises(ValueError):m.checked(key,str(m.DEFAULTS[key])+".0")
        self.assertEqual(m.checked("ChargeRatio",",60"),"0.6")
        self.assertEqual(m.checked("ChargeRatio","0。60"),"0.6")
        self.assertEqual(m.checked("BrakeGap","2.35"),"2.35")
        with self.assertRaises(ValueError):m.checked("TrackEnemies","1")

    def test_manual_saw_cooldown_is_independent_of_legacy_buffer(self):
        self.assertEqual(m.DEFAULTS["SawCooldownMs"], "100")
        self.assertEqual(m.DEFAULTS["SawLinkMs"], "100")
        self.assertEqual(m.DEFAULTS["SecondLinkMs"], "60")
        self.assertNotIn("RepeatSawMs", m.PARAMS)
        legacy = sample().replace("SawCooldownMs = 100", "RepeatSawMs = 190")
        self.path.write_bytes(legacy.encode('utf8'))
        self.assertNotIn("SawCooldownMs", m.Snapshot(self.path).values)
        both = legacy.replace("RepeatSawMs = 190", "RepeatSawMs = 190\r\nSawCooldownMs = 80")
        self.path.write_bytes(both.encode('utf8'))
        snap = m.Snapshot(self.path)
        self.assertEqual(snap.values["SawCooldownMs"], "80")
        expected = both.replace("SawCooldownMs = 80", "SawCooldownMs = 100")
        self.assertEqual(snap.render({"SawCooldownMs":"100"}), expected.encode("utf8"))

    def test_flight_and_feel_match_plugin(self):
        root=HERE/'mod' if (HERE/'mod').is_dir() else HERE
        flight=(root/'FlightOptions.cs').read_text(encoding='utf-8-sig')
        feel=(root/'FeelOptions.cs').read_text(encoding='utf-8-sig')
        matches=re.findall(r'new Option<(int|float)>\("(\w+)",([^,]+),([^,]+),([^,]+),',flight)
        matches+=re.findall(r'(Ms|Motion)\("(\w+)",([^,]+),([^,]+),([^,]+),',feel)
        matches+=re.findall(r'(Read)\("InputFeel","(\w+)",([^,]+),([^,]+),([^,]+),',feel)
        self.assertEqual({r[1] for r in matches},{k for k,p in m.PARAMS.items() if p.section in ("Flight","InputFeel","MotorFeel")})
        for kind,key,default,lo,hi in matches:
            p=m.PARAMS[key]
            self.assertEqual(kind in ("int","Ms"),key in m.INTS,key)
            self.assertEqual([Decimal(v.strip().rstrip("f")) for v in (default,lo,hi)],
                             [Decimal(str(v)) for v in (p.default,p.low,p.high)],key)

    def test_roundtrip_and_selective_write(self):
        for bom,codec in [(b'',"utf-8"),(codecs.BOM_UTF8,"utf-8"),(b'',"gb18030"),
                          (codecs.BOM_UTF16_LE,"utf-16-le"),(codecs.BOM_UTF16_BE,"utf-16-be")]:
            text=sample()
            initial=bom+text.encode(codec)
            self.path.write_bytes(initial)
            snap=m.Snapshot(self.path)
            self.assertEqual(snap.values,m.DEFAULTS)
            self.assertIsNone(snap.save(m.DEFAULTS))
            self.assertEqual(snap.render({"TapMs":"165"}),bom+text.replace("TapMs = 200","TapMs = 165").encode(codec))
            with patch.dict(self.vars,check_closed=lambda:None):
                bak=snap.save({"TapMs":"160","FeelTrace":False})
            self.assertEqual(bak.read_bytes(),initial)
            expected=text.replace("TapMs = 200","TapMs = 160").replace("FeelTrace = true","FeelTrace = false")
            self.assertEqual(self.path.read_bytes(),bom+expected.encode(codec))
            self.assertFalse(list(self.path.parent.glob("*.tmp")))

    def test_old_configuration_and_missing_data(self):
        self.path.write_bytes(sample(m.REQUIRED).encode('utf8'))
        snap=m.Snapshot(self.path)
        self.assertEqual(set(snap.values),m.REQUIRED)
        self.assertEqual(snap.render({"FlightSpeed":"38"}),snap.raw)
        self.path.write_bytes(sample(m.REQUIRED-{"RecordCombat"}).encode("utf8"))
        with self.assertRaises(ValueError):m.Snapshot(self.path)
        self.path.write_bytes((sample()+"\n[Flight]\nSawSpeed = 4").encode("utf8"))
        with self.assertRaises(ValueError):m.Snapshot(self.path)

    def test_running_game_and_external_edits(self):
        snap=m.Snapshot(self.path)
        def busy():raise ValueError("game active")
        with patch.dict(self.vars,check_closed=busy):
            with self.assertRaises(ValueError):snap.save({"ChargeRatio":"0.64"})
        self.assertEqual(self.path.read_bytes(),snap.raw)
        def race():self.path.write_bytes(b"other changes")
        with patch.dict(self.vars,check_closed=race):
            with self.assertRaises(ValueError):snap.save({"TapMs":"175"})
        self.assertEqual(self.path.read_bytes(),b"other changes")
        self.assertFalse(list(self.path.parent.glob("*.tmp")))
        with self.assertRaises(ValueError):snap.save({"TapMs":"180"})

    @unittest.skipUnless(GUI,"Pass --gui to test the Tk window")
    def test_gui(self):
        errors=[]
        root=tk.Tk()
        root.attributes("-alpha",0.0)
        root.report_callback_exception=lambda *args:errors.append(args)
        self.addCleanup(root.destroy)
        e=m.Editor(root,self.path)
        root.update()
        self.assertEqual(len(e.groups),10)
        before=self.path.read_bytes()
        e.vars['TapMs'].set("128")
        self.assertIn('TapMs',e.invalid)
        e.save()
        self.assertEqual(before,self.path.read_bytes())
        e.revert()
        e.vars['ComboWindow'].set("0.84")
        e.preset("飞行更平稳")
        self.assertEqual(e.vars["ComboWindow"].get(),"0.84")
        self.assertIn("FlightSpeed",e.pending)
        self.assertEqual(e.group,m.EDITS)
        self.assertEqual(set(e.visible),e.pending)
        e.search.set("贴墙")
        self.assertTrue(e.visible)
        e.search.set("SawFinishMargin")
        self.assertEqual(e.visible,["SawFinishMargin"])
        e.nudge("SawFinishMargin",1)
        self.assertEqual(e.vars["SawFinishMargin"].get(),"0.13")
        e.search.set("")
        with patch.dict(self.vars,check_closed=lambda:None):e.save()
        self.assertFalse(e.pending)
        backup=next(self.path.parent.glob("*.bak"))
        self.assertEqual(before,backup.read_bytes())
        with patch.object(m.filedialog,"askopenfilename",return_value=str(backup)):
            e.restore()
        self.assertEqual(e.vars["ComboWindow"].get(),"0.25")
        e.switch(m.PARAMS["ComboWindow"].group)
        e.reset_page()
        e.revert()
        self.assertEqual(e.vars["ComboWindow"].get(),"0.84")
        self.assertEqual(e.pending,set())
        for w,h in [(986,805),(777,635),(386,366)]:
            root.geometry(f"{w}x{h}+0+0")
            root.update()
            for group in m.GROUPS:
                e.switch(group)
                root.update()
                self.assertLessEqual(e.panel.winfo_reqwidth(),e.panel.winfo_width()+2,(w,group))
                self.assertGreater(e.canvas.winfo_height(),20)
                if not e.compact:
                    self.assertLessEqual(e.nav.winfo_reqheight(),e.nav.winfo_height())
                self.assertLessEqual(e.resetbtn.winfo_x()+e.resetbtn.winfo_reqwidth(),e.undo.winfo_x())
        self.path.write_bytes(sample(m.REQUIRED).encode("utf8"))
        e.load()
        self.assertEqual(set(e.available()),m.REQUIRED)
        e.preset("飞行更平稳")
        self.assertFalse(e.pending)
        self.assertFalse(errors,errors)


if __name__=="__main__":
    unittest.main()
