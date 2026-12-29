using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace GodhomeSage
{
    // One scratch buffer per recorder. Only the completed, immutable string is
    // handed to the writer. Avoid decimal strings, boxing and concatenation
    // arrays for the densely sampled enemy, terrain and control fields.
    internal sealed class TraceFields
    {
        char[] buffer = new char[512];
        int length;

        void Ensure(int n)
        {
            if (length + n > buffer.Length)
                Array.Resize(ref buffer, Math.Max(buffer.Length * 2, length + n));
        }
        internal TraceFields Reset(string first)
        {
            length = 0;
            return Add(first);
        }
        internal TraceFields Add(string s)
        {
            if (!string.IsNullOrEmpty(s))
            {
                Ensure(s.Length);
                s.CopyTo(0, buffer, length, s.Length);
                length += s.Length;
            }
            return this;
        }
        internal TraceFields Add(bool value)
        {
            Ensure(1);
            buffer[length++] = value ? '1' : '0';
            return this;
        }
        void Whole(uint value)
        {
            int start = length;
            do { buffer[length++] = (char)('0' + value % 10); value /= 10; } while (value != 0);
            for (int i = start, j = length - 1; i < j; i++, j--)
            {
                char c = buffer[i]; buffer[i] = buffer[j]; buffer[j] = c;
            }
        }
        internal TraceFields Add(int value)
        {
            Ensure(11);
            if (value < 0) buffer[length++] = '-';
            Whole(value < 0 ? (uint)-(long)value : (uint)value);
            return this;
        }
        internal TraceFields Maybe(double? value, string empty = "")
            => value.HasValue ? Number(value.Value) : Add(empty);
        internal TraceFields Number(double value)
        {
            // Match the existing invariant "0.###". Let the runtime decide ties
            // at its precision boundary, including non-finite or large values.
            double raw = Math.Abs(value) * 1000;
            if (!(raw < 1e9) || Math.Abs(raw - (uint)raw - .5) < 1e-5)
                return Add(value.ToString("0.###", CultureInfo.InvariantCulture));
            uint rounded = (uint)(raw + .5);
            Ensure(11);
            if (value < 0 && rounded != 0) buffer[length++] = '-';
            Whole(rounded / 1000);
            uint fraction = rounded % 1000;
            if (fraction != 0)
            {
                buffer[length++] = '.';
                buffer[length++] = (char)('0' + fraction / 100);
                if (fraction % 100 != 0) buffer[length++] = (char)('0' + fraction / 10 % 10);
                if (fraction % 10 != 0) buffer[length++] = (char)('0' + fraction % 10);
            }
            return this;
        }
        public override string ToString() => new string(buffer, 0, length);
    }

    // Snapshot on the game thread. The writer never dereferences game objects.
    internal struct TraceRow
    {
        internal double ms, play_ms, fixed_ms;
        internal int frame, step, id, queued, face, phase;
        internal float stage_ms, axis_x, axis_y, x, y, vx, vy, attack_cd, dash_cd, attack_age, dt_ms, scale;
        internal float? target_dx, target_dy;
        internal string evt, action, reason, skill, stage, blade, flags, held, kis_queue, queue_steps, scene, extra;
    }

    internal sealed class TraceStore : IDisposable
    {
        const string Header = "ms,play_ms,fixed_ms,frame,step,event,action,id,reason,skill,stage,stage_ms,blade,queued,flags,held,axis_x,axis_y,face,x,y,vx,vy,target_dx,target_dy,attack_cd,dash_cd,attack_age,kis_queue,queue_steps,dt_ms,scale,scene,phase,extra";
        const int Capacity = 8192, FlushMs = 90, InputBatchMs = 20;
        const int MaxSegments = 12, MaxBytes = 16 * 1024 * 1024;
        static readonly Encoding Utf8 = new UTF8Encoding(false);
        static readonly byte[] Heading = Utf8.GetBytes(Header + "\r\n");
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        readonly TraceRow[] rows = new TraceRow[Capacity];
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread worker;
        readonly string folder;
        readonly int segmentBytes;
        volatile int read, write;
        volatile bool stopping;
        volatile string error;
        int dropped;

        internal string Error { get { return error; } }
        internal int Dropped { get { return Volatile.Read(ref dropped); } }
        internal TraceStore(string folder) : this(folder, MaxBytes) { }

        // Tests can exercise rotation and exhaustion with tiny segments.
        internal TraceStore(string folder, int segmentBytes)
        {
            this.folder = folder;
            this.segmentBytes = Math.Min(segmentBytes, MaxBytes);
            worker = new Thread(WriteLoop) { IsBackground = true, Name = "Sly combat trace" };
            worker.Start();
        }

        static bool Urgent(string evt)
        {
            return string.Equals(evt, "mark", StringComparison.OrdinalIgnoreCase)
                || string.Equals(evt, "stop", StringComparison.OrdinalIgnoreCase);
        }

        static bool Input(string evt)
        {
            return string.Equals(evt, "press", StringComparison.OrdinalIgnoreCase)
                || string.Equals(evt, "accept", StringComparison.OrdinalIgnoreCase)
                || string.Equals(evt, "cancel", StringComparison.OrdinalIgnoreCase)
                || string.Equals(evt, "lost", StringComparison.OrdinalIgnoreCase);
        }

        bool Drop() { Interlocked.Increment(ref dropped); return false; }

        // The consumer never holds gate during formatting, waits, or disk access.
        // Publish a complete struct before advancing write. Ring counters may wrap.
        internal bool Push(TraceRow row)
        {
            if (!Monitor.TryEnter(gate)) return Drop();
            try
            {
                int end = write, used = unchecked(end - read);
                if (stopping || used >= Capacity) return Drop();
                rows[end & (Capacity - 1)] = row;
                write = unchecked(end + 1);
                if (used == Capacity / 2 || Urgent(row.evt) || Input(row.evt)) wake.Set();
                return true;
            }
            finally { Monitor.Exit(gate); }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (!stopping) { stopping = true; wake.Set(); }
            }
            // If the filesystem hangs, leave the background writer to finish.
            if (!worker.Join(1500) && error == null) error = "Trace flush timed out";
        }

        void WriteLoop()
        {
            try { Drain(); }
            catch (Exception e)
            {
                lock (gate)
                {
                    stopping = true;
                    error = e.GetType().Name + ": " + e.Message;
                    Interlocked.Add(ref dropped, unchecked(write - read));
                }
            }
            finally { wake.Dispose(); }
        }

        void Drain()
        {
            Directory.CreateDirectory(folder);
            string prefix = "sly-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", Invariant)
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + "-";
            var csv = new CsvLine();
            var clock = Stopwatch.StartNew();
            long flushAt = FlushMs;
            FileStream file = null;
            int segment = 0, bytes = 0;
            try
            {
                while (true)
                {
                    bool closing = stopping;
                    int end = write;
                    while (read != end)
                    {
                        int slot = read & (Capacity - 1);
                        TraceRow row = rows[slot];
                        int length = csv.Encode(ref row);
                        if (length + Heading.Length > segmentBytes)
                            throw new IOException("Trace row exceeds segment size");
                        if (file == null || bytes + length > segmentBytes)
                        {
                            if (segment >= MaxSegments) throw new IOException("Trace session size limit reached");
                            if (file != null) file.Dispose();
                            string name = prefix + segment.ToString("D2", Invariant) + ".csv";
                            file = new FileStream(Path.Combine(folder, name), FileMode.CreateNew,
                                FileAccess.Write, FileShare.ReadWrite, 32768);
                            file.Write(Heading, 0, Heading.Length);
                            bytes = Heading.Length;
                            segment++;
                        }
                        file.Write(csv.Bytes, 0, length);
                        bytes += length;
                        rows[slot] = default(TraceRow);
                        read = unchecked(read + 1);
                        if (Urgent(row.evt))
                        {
                            file.Flush();
                            flushAt = clock.ElapsedMilliseconds + FlushMs;
                        }
                        else if (Input(row.evt))
                            flushAt = Math.Min(flushAt, clock.ElapsedMilliseconds + InputBatchMs);
                    }
                    if (closing) break;
                    long delay = flushAt - clock.ElapsedMilliseconds;
                    if (delay <= 0)
                    {
                        if (file != null) file.Flush();
                        flushAt = clock.ElapsedMilliseconds + FlushMs;
                    }
                    else if (read == write) wake.WaitOne((int)delay);
                }
            }
            finally { if (file != null) file.Dispose(); }
        }

        // Reuse both buffers on Mono and .NET Framework. The normal path needs
        // no boxing, per-number strings, or per-row arrays, even on the writer.
        sealed class CsvLine
        {
            static readonly char[] Special = { ',', '"', '\r', '\n' };
            char[] chars = new char[512];
            internal byte[] Bytes = new byte[1024];
            int n;

            void Reserve(int count)
            {
                if (count > MaxBytes - n) throw new IOException("Trace row too long");
                if (n + count > chars.Length) Array.Resize(ref chars, Math.Max(chars.Length * 2, n + count));
            }

            void Text(string s)
            {
                if (string.IsNullOrEmpty(s)) { Reserve(1); chars[n++] = ','; return; }
                bool quote = s.IndexOfAny(Special) >= 0;
                Reserve(checked((quote ? s.Length * 2 + 2 : s.Length) + 1));
                if (quote)
                {
                    chars[n++] = '"';
                    foreach (char c in s)
                    {
                        if (c == '"') chars[n++] = '"';
                        chars[n++] = c;
                    }
                    chars[n++] = '"';
                }
                else { s.CopyTo(0, chars, n, s.Length); n += s.Length; }
                chars[n++] = ',';
            }

            // Up to six decimal places, always using an ASCII decimal point.
            void Number(double value)
            {
                double abs = Math.Abs(value);
                if (!(abs < 9e12)) { Text(value.ToString("R", Invariant)); return; }
                Reserve(24);
                long scaled = (long)Math.Round(abs * 1000000);
                if (value < 0 && scaled != 0) chars[n++] = '-';
                long whole = scaled / 1000000;
                int start = n;
                do { chars[n++] = (char)('0' + whole % 10); whole /= 10; } while (whole != 0);
                for (int i = start, j = n - 1; i < j; i++, j--)
                {
                    char t = chars[i]; chars[i] = chars[j]; chars[j] = t;
                }
                int fraction = (int)(scaled % 1000000);
                if (fraction != 0)
                {
                    chars[n++] = '.';
                    for (int div = 100000; fraction != 0; div /= 10)
                    {
                        chars[n++] = (char)('0' + fraction / div);
                        fraction %= div;
                    }
                }
                chars[n++] = ',';
            }

            internal int Encode(ref TraceRow r)
            {
                n = 0;
                Number(r.ms); Number(r.play_ms); Number(r.fixed_ms); Number(r.frame); Number(r.step);
                Text(r.evt); Text(r.action); Number(r.id); Text(r.reason); Text(r.skill); Text(r.stage);
                Number(r.stage_ms); Text(r.blade); Number(r.queued); Text(r.flags); Text(r.held);
                Number(r.axis_x); Number(r.axis_y); Number(r.face); Number(r.x); Number(r.y); Number(r.vx); Number(r.vy);
                if (r.target_dx.HasValue) Number(r.target_dx.Value); else Text(null);
                if (r.target_dy.HasValue) Number(r.target_dy.Value); else Text(null);
                Number(r.attack_cd); Number(r.dash_cd); Number(r.attack_age); Text(r.kis_queue); Text(r.queue_steps);
                Number(r.dt_ms); Number(r.scale); Text(r.scene); Number(r.phase); Text(r.extra);
                Reserve(1);
                chars[n - 1] = '\r'; chars[n++] = '\n';
                int bytes = Utf8.GetByteCount(chars, 0, n);
                if (bytes > Bytes.Length) Bytes = new byte[Math.Max(bytes, Bytes.Length * 2)];
                return Utf8.GetBytes(chars, 0, n, Bytes, 0);
            }
        }
    }
}
