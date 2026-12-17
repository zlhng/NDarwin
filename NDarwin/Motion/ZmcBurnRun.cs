using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using NDarwin.Functions;
using NDarwin.Native;
using NDarwin.Profiles;
using NDarwin.Reporting;
using NDarwin.Utils;

namespace NDarwin.Motion
{
    /// <summary>
    /// Burn run: every profile burn axis moves from "from" to "to" and back, all axes together, until burn.minutes is
    /// up. Runs only on a homed gantry. Each stroke is checked: the axis must finish in time, end where it was sent and
    /// raise no alarm (AXISSTATUS). On a failure every axis is stopped. SPEED is put back at the end.
    /// </summary>
    internal sealed class ZmcBurnRun
    {
        // AXISSTATUS bits that mean the axis is in trouble: driver comms/alarm, hard and soft limits,
        // following error over limit, pulse frequency over MAX_SPEED, alarm input
        private const int ErrorBits = 0x4 | 0x8 | 0x10 | 0x20 | 0x100 | 0x200 | 0x400 | 0x1000 | 0x400000;

        private readonly ScanConfig _cfg;
        private readonly MachineProfile _profile;
        private readonly Action<string> _log;

        public ZmcBurnRun(ScanConfig cfg, MachineProfile profile, Action<string> log)
        {
            _cfg = cfg; _profile = profile; _log = log;
        }

        /// <summary>One FunctionCheck per burn axis. error = why the run could not start (null = it ran).</summary>
        public List<FunctionCheck> Run(out string error)
        {
            error = null;
            var axes = _profile.BurnAxes;
            var recs = axes.ToDictionary(a => a, a => new CheckRecorder(a.Name, "axis " + a.Axis, $"{F(a.From)} <-> {F(a.To)} @ {F(a.Speed)}", _log));

            using (var zmc = new ZmcConnection())
            {
                if (!zmc.Open(_profile.ZmcIp)) { error = L.T("msg.zmcOpenFail", _profile.ZmcIp); return new List<FunctionCheck>(); }

                var speeds = new Dictionary<BurnAxis, double>();
                try
                {
                    if (!Prepare(zmc, recs, speeds)) return recs.Values.Select(r => r.Done()).ToList();

                    var limit = TimeSpan.FromMinutes(_profile.BurnMinutes);
                    var clock = Stopwatch.StartNew();
                    int cycles = 0;
                    _log($"  burn run {_profile.BurnMinutes:0.#} min, {axes.Count} axis(es)");
                    while (clock.Elapsed < limit)
                    {
                        if (!Stroke(zmc, recs, a => a.To) || !Stroke(zmc, recs, a => a.From)) break;
                        cycles++;
                        if (cycles % 10 == 0) _log($"  {cycles} cycle(s), {clock.Elapsed:mm\\:ss}");
                    }
                    foreach (var r in recs.Values) r.Note($"{cycles} cycle(s) in {clock.Elapsed:mm\\:ss}");
                }
                catch (Exception ex)
                {
                    foreach (var r in recs.Values) r.Step("burn run", false, CheckRecorder.Reason(ex));
                }
                finally
                {
                    if (recs.Values.Any(r => r.Failed)) Stop(zmc, axes);
                    foreach (var s in speeds)
                    {
                        double back = s.Value;
                        recs[s.Key].Try($"restore SPEED {F(back)}", () => zmc.Execute(Inv($"SPEED({s.Key.Axis})={back}")) == 0);
                    }
                }
            }
            return recs.Values.Select(r => r.Done()).ToList();
        }

        /// <summary>Init, idle and not in alarm, both positions inside the soft limits, speed set.</summary>
        private bool Prepare(ZmcConnection zmc, Dictionary<BurnAxis, CheckRecorder> recs, Dictionary<BurnAxis, double> speeds)
        {
            bool ready = new ZmcInit(_cfg, _profile.InitProgram, _log).EnsureReady(zmc);
            foreach (var r in recs.Values) r.Step("controller ready (sysstate 1)", ready);
            if (!ready) return false;

            foreach (var kv in recs)
            {
                BurnAxis a = kv.Key; var rec = kv.Value;
                if (!rec.Step("axis idle", zmc.TryGetIdle(a.Axis, out bool idle) && idle, "busy or not readable")) continue;
                int status = zmc.QueryInt($"AXISSTATUS({a.Axis})");
                if (!rec.Step("no alarm", status >= 0 && (status & ErrorBits) == 0, $"AXISSTATUS = 0x{status:X}")) continue;

                double fs = QueryDouble(zmc, $"FS_LIMIT({a.Axis})"), rs = QueryDouble(zmc, $"RS_LIMIT({a.Axis})");
                double lo = Math.Min(a.From, a.To), hi = Math.Max(a.From, a.To);
                rec.Step($"inside soft limits {F(rs)} .. {F(fs)}", !double.IsNaN(fs) && !double.IsNaN(rs) && lo >= rs && hi <= fs,
                         double.IsNaN(fs) || double.IsNaN(rs) ? "FS_LIMIT / RS_LIMIT not readable" : $"{F(lo)} .. {F(hi)} is outside");
                if (a.Speed <= 0) rec.Step("speed", false, "must be above 0");
            }
            if (recs.Values.Any(r => r.Failed)) return false;

            foreach (var kv in recs)
            {
                double was = QueryDouble(zmc, $"SPEED({kv.Key.Axis})");
                if (!double.IsNaN(was)) speeds[kv.Key] = was;
                double speed = kv.Key.Speed;
                kv.Value.Try($"SPEED {F(speed)} (was {F(was)})", () => zmc.Execute(Inv($"SPEED({kv.Key.Axis})={speed}")) == 0);
            }
            return !recs.Values.Any(r => r.Failed);
        }

        /// <summary>Sends every axis to its target, waits for all of them, checks position and status.</summary>
        private bool Stroke(ZmcConnection zmc, Dictionary<BurnAxis, CheckRecorder> recs, Func<BurnAxis, double> target)
        {
            foreach (var kv in recs)
            {
                double pos = target(kv.Key);
                int rc = zmc.Execute(Inv($"MOVEABS({pos}) AXIS({kv.Key.Axis})"), out string resp);
                if (rc != 0 || resp.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                    return kv.Value.Step($"MOVEABS {F(pos)}", false, $"rc={rc} {resp}");
            }

            // longest stroke at its speed, times 3, plus acceleration slack
            double seconds = recs.Keys.Max(a => Math.Abs(a.To - a.From) / a.Speed) * 3 + 5;
            var clock = Stopwatch.StartNew();
            var waiting = new HashSet<BurnAxis>(recs.Keys);
            while (waiting.Count > 0)
            {
                foreach (var a in waiting.ToList())
                    if (zmc.TryGetIdle(a.Axis, out bool idle) && idle) waiting.Remove(a);
                if (waiting.Count == 0) break;
                if (clock.Elapsed.TotalSeconds > seconds)
                {
                    foreach (var a in waiting) recs[a].Step($"move to {F(target(a))}", false, $"not done after {seconds:F0} s");
                    return false;
                }
                Thread.Sleep(20);
            }

            bool ok = true;
            foreach (var kv in recs)
            {
                BurnAxis a = kv.Key;
                int status = zmc.QueryInt($"AXISSTATUS({a.Axis})");
                double dpos = QueryDouble(zmc, $"DPOS({a.Axis})");
                if (status < 0 || (status & ErrorBits) != 0)
                    ok &= kv.Value.Step($"move to {F(target(a))}", false, $"AXISSTATUS = 0x{status:X}, MPOS {F(QueryDouble(zmc, $"MPOS({a.Axis})"))}");
                else if (double.IsNaN(dpos) || Math.Abs(dpos - target(a)) > 0.001)
                    ok &= kv.Value.Step($"move to {F(target(a))}", false, $"stopped at DPOS {F(dpos)} (cancelled?)");
            }
            return ok;
        }

        private void Stop(ZmcConnection zmc, IEnumerable<BurnAxis> axes)
        {
            foreach (var a in axes) zmc.Execute($"BASE({a.Axis}) CANCEL(2)");
            _log("  axes stopped (CANCEL 2)");
        }

        private static double QueryDouble(ZmcConnection zmc, string expr) =>
            double.TryParse(zmc.Query(expr), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : double.NaN;

        private static string F(double v) => double.IsNaN(v) ? "?" : v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
    }
}
