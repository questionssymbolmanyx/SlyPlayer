using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace GodhomeSage
{
    internal static class TraceStoreTests
    {
        const string Header = "ms,play_ms,fixed_ms,frame,step,event,action,id,reason,skill,stage,stage_ms,blade,queued,flags,held,axis_x,axis_y,face,x,y,vx,vy,target_dx,target_dy,attack_cd,dash_cd,attack_age,kis_queue,queue_steps,dt_ms,scale,scene,phase,extra\r\n";
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("TraceStore: " + label);
        }

        static void WaitFor(Func<bool> condition, string label)
        {
            var timer = Stopwatch.StartNew();
            while (!condition())
            {
                Check(timer.ElapsedMilliseconds < 2000, label);
                Thread.Sleep(5);
            }
        }

        static string Live(string folder)
        {
            string[] files = Directory.GetFiles(folder, "*.csv");
            if (files.Length == 0) return "";
            using (var f = new FileStream(files[0], FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new BinaryReader(f))
                return Encoding.UTF8.GetString(reader.ReadBytes((int)f.Length));
        }

        static void FormatAndFlush(string folder)
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NegativeSign = "~";
            Thread.CurrentThread.CurrentCulture = culture;
            try
            {
                using (var store = new TraceStore(folder))
                {
                    var row = new TraceRow {
                        ms = 1200.125, play_ms = 1101.0625, fixed_ms = 1100, frame = 88023, step = 401,
                        evt = "mark", action = "attack", id = 8, reason = "a,b", skill = "third",
                        stage = "rise", stage_ms = 30.5f, blade = "edge", queued = 1, flags = "air",
                        held = "right", axis_x = -.25f, axis_y = 0, face = -1, x = 3, y = -4.125f,
                        vx = 50, vy = 60, target_dx = null, target_dy = -2.5f, attack_cd = .25f,
                        dash_cd = .5f, attack_age = .75f, kis_queue = "K", queue_steps = "1|2",
                        dt_ms = 4.25f, scale = 1, scene = "测试", phase = 2, extra = "a\"b\r\nc"
                    };
                    string expected = Header + "1200.125,1101.0625,1100,88023,401,mark,attack,8,\"a,b\",third,rise,30.5,edge,1,air,right,-0.25,0,-1,3,-4.125,50,60,,-2.5,0.25,0.5,0.75,K,1|2,4.25,1,测试,2,\"a\"\"b\r\nc\"\r\n";
                    Check(store.Push(row), "marker accepted");
                    WaitFor(() => Live(folder) == expected, "live marker, invariant numbers, CSV quoting, UTF-8 without BOM");
                    foreach (string evt in new[] { "press", "accept", "cancel", "lost", "step", "stop" })
                    {
                        Check(store.Push(new TraceRow { evt = evt, extra = evt }), "enqueue " + evt);
                        WaitFor(() => Live(folder).EndsWith("," + evt + "\r\n", StringComparison.Ordinal), "live flush " + evt);
                    }
                    string name = Path.GetFileName(Directory.GetFiles(folder)[0]);
                    Check(Regex.IsMatch(name, @"^sly-\d{8}-\d{6}-\d{3}-[0-9a-f]{6}-00\.csv$"), "session name");
                    Check(store.Dropped == 0 && store.Error == null, "live status");
                }
            }
            finally { Thread.CurrentThread.CurrentCulture = previous; }
        }

        static void Burst(string folder)
        {
            var store = new TraceStore(folder);
            const int count = 8192;
            using (store)
            {
                for (int i = 0; i < count; i++)
                    Check(store.Push(new TraceRow { frame = i, evt = "sample" }), "burst enqueue");
            }
            store.Dispose();
            Check(store.Error == null && store.Dropped == 0, "graceful close");
            string[] lines = File.ReadAllLines(Directory.GetFiles(folder)[0]);
            Check(lines.Length == count + 1, "all accepted rows drained");
            for (int i = 0; i < count; i++)
                Check(lines[i + 1].StartsWith("0,0,0," + i + ",0,sample,", StringComparison.Ordinal), "burst ordering");
            Check(!store.Push(default(TraceRow)), "no enqueue after close");
        }

        static void Rotation(string folder)
        {
            string previous = Path.Combine(folder, "sly-20000101-000000-000-abcdef-00.csv");
            File.WriteAllText(previous, "keep");
            var store = new TraceStore(folder, 1152);
            using (store)
            {
                var row = new TraceRow { evt = "step", extra = new string('丝', 250) };
                for (int i = 0; i < 15; i++) { row.frame = i; store.Push(row); }
                WaitFor(() => store.Error != null, "stop at segment limit");
            }
            Check(store.Dropped == 3, "count all rows beyond limit");
            Check(File.ReadAllText(previous) == "keep", "existing session preserved");
            string[] paths = Directory.GetFiles(folder, "*.csv");
            Check(paths.Length == 13, "twelve new segments");
            string prefix = null;
            Array.Sort(paths, StringComparer.Ordinal);
            int index = 0;
            foreach (string path in paths)
            {
                if (path == previous) continue;
                if (prefix == null) prefix = path.Substring(0, path.Length - 6);
                Check(path == prefix + index.ToString("D2", CultureInfo.InvariantCulture) + ".csv", "segment suffix");
                Check(new FileInfo(path).Length <= 1152, "UTF-8 byte cap");
                Check(File.ReadAllText(path).StartsWith(Header + "0,0,0," + index + ",0,step,", StringComparison.Ordinal), "independent header");
                index++;
            }
        }

        static void Failure(string folder)
        {
            string file = Path.Combine(folder, "existing.csv");
            File.WriteAllText(file, "preserved");
            using (var store = new TraceStore(file))
            {
                store.Push(new TraceRow { evt = "mark" });
                WaitFor(() => store.Error != null, "I/O error reported");
                Check(!store.Push(default(TraceRow)), "reject after I/O failure");
            }
            Check(File.ReadAllText(file) == "preserved", "failure preserves source file");
        }

        static void Metadata()
        {
            var fields = new TraceFields();
            var before = fields.Reset("a=").Add(int.MinValue).Add("|b=").Add(int.MaxValue)
                .Add("|x=").Maybe(null).Add("|ok=").Add(true).Add("|off=").Add(false).ToString();
            string large = new string('丝', 1500);
            Check(fields.Reset("name=").Add(large).Add("|value=").Maybe(null,"-").ToString() ==
                "name=" + large + "|value=-", "large state and absent terrain");
            Check(before == "a=-2147483648|b=2147483647|x=|ok=1|off=0", "immutable fields");
            void Match(double value)
            {
                string expected = value.ToString("0.###",CultureInfo.InvariantCulture);
                Check(fields.Reset("").Number(value).ToString() == expected, "trace metadata rounding " + expected);
            }
            foreach(double value in new double[]{ -1,0,.001,.009,.099,.101,.501,.900,.0555, .9995, .9994999999,
                0.00049, -0.00001, .0005,-1.00050000001, 12345.6785,999999.9999,5e10,
                float.NaN,double.PositiveInfinity,double.NegativeInfinity })
                Match(value);
            var random = new Random(56);
            for(int i=0;i<12000;i++)
            {
                double t=(random.NextDouble()-.5)*10000;
                Match(t);
                Match((float)t);
                Match((i-6000)*.001+.0005);
            }
        }

        internal static void Run()
        {
            Metadata();
            foreach (var test in new Action<string>[] { FormatAndFlush, Burst, Rotation, Failure })
            {
                string folder = Path.Combine(Environment.CurrentDirectory, "trace-test-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                try { test(folder); }
                finally
                {
                    foreach (string file in Directory.GetFiles(folder, "*.csv")) File.Delete(file);
                    Directory.Delete(folder);
                }
            }
            Console.WriteLine("TraceStore: live CSV, burst order, shutdown, rotation and I/O failure passed.");
        }
    }
}
