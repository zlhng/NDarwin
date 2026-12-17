using System;
using System.Collections.Generic;
using NDarwin.Native;
using NDarwin.Profiles;
using NDarwin.Reporting;
using NSW_Components;

namespace NDarwin.Functions
{
    /// <summary>
    /// Light controllers. OPT (IP or COM, through OPTController.dll): open, read the intensity, set the test value,
    /// read it back, put the original value back, close. LC18 (COM): open, set the test value, switch the channel off,
    /// close; the LC18 cannot report its intensity, so only the controller's acknowledgement is checked.
    /// </summary>
    internal sealed class LightFunction
    {
        private readonly Action<string> _log;

        public LightFunction(Action<string> log) { _log = log; }

        public List<FunctionCheck> RunAll(IEnumerable<LightTest> lights)
        {
            var results = new List<FunctionCheck>();
            foreach (var l in lights) results.Add(l.Type == LightType.OPT ? Opt(l) : Lc18(l));
            return results;
        }

        private FunctionCheck Opt(LightTest t)
        {
            var rec = new CheckRecorder(t.Name, "OPT", $"{t.Address} CH{t.Channel}", _log);
            bool serial = t.Address.StartsWith("COM", StringComparison.OrdinalIgnoreCase);
            long h = 0;
            bool open = false;
            int original = -1;
            try
            {
                open = rec.Try("open", () => (serial ? OptControllerApi.OPTController_InitSerialPort(t.Address, ref h)
                                                     : OptControllerApi.OPTController_CreateEthernetConnectionByIP(t.Address, ref h)) == OptControllerApi.Ok);
                if (!open) return rec.Done();

                if (!rec.Try("read intensity", () => Read(h, t.Channel, out original))) return rec.Done();
                rec.Note($"intensity was {original}");

                if (!rec.Try($"set {t.Intensity}", () => OptControllerApi.OPTController_SetIntensity(h, t.Channel, t.Intensity) == OptControllerApi.Ok))
                    return rec.Done();
                int now = -1;
                if (rec.Try("read back", () => Read(h, t.Channel, out now)))
                    rec.Step($"read {now}, expected {t.Intensity}", now == t.Intensity);
            }
            catch (Exception ex) { rec.Step("light", false, CheckRecorder.Reason(ex)); }
            finally
            {
                if (open)
                {
                    if (original >= 0)
                    {
                        int back = -1;
                        rec.Try($"restore {original}", () => OptControllerApi.OPTController_SetIntensity(h, t.Channel, original) == OptControllerApi.Ok
                                                              && Read(h, t.Channel, out back) && back == original);
                    }
                    rec.Try("close", () => (serial ? OptControllerApi.OPTController_ReleaseSerialPort(h)
                                                   : OptControllerApi.OPTController_DestroyEthernetConnection(h)) == OptControllerApi.Ok);
                }
            }
            return rec.Done();
        }

        private static bool Read(long h, int channel, out int value)
        {
            int v = -1;
            bool ok = OptControllerApi.OPTController_ReadIntensity(h, channel, ref v) == OptControllerApi.Ok;
            value = v;
            return ok;
        }

        private FunctionCheck Lc18(LightTest t)
        {
            var rec = new CheckRecorder(t.Name, "LC18", $"{t.Address} board {t.Board} CH{t.Channel}", _log);
            var d = new LC18();
            bool open = false;
            try
            {
                open = rec.Try("open", () => d.Open(t.Address, 115200));
                if (!open) return rec.Done();
                rec.Try($"set {t.Intensity}", () => d.SetIntensity(t.Board, t.Channel, t.Intensity));
                rec.Note("LC18 has no intensity read-back: acknowledgement only");
            }
            catch (Exception ex) { rec.Step("light", false, CheckRecorder.Reason(ex)); }
            finally
            {
                if (open)
                {
                    rec.Try("switch off (0)", () => d.SetIntensity(t.Board, t.Channel, 0));
                    rec.Try("close", () => d.Close());
                }
            }
            return rec.Done();
        }
    }
}
