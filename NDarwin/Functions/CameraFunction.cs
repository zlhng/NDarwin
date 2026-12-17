using System;
using System.Collections.Generic;
using System.Threading;
using NDarwin.Profiles;
using NDarwin.Reporting;
using NSW_Components;

namespace NDarwin.Functions
{
    /// <summary>
    /// Cameras, through the same MVC_GenTL class OneDispenser uses: open (IP = GigE, anything else = USB serial),
    /// set the exposure if the profile gives one, live (start grab, frames must arrive), stop grab, put the exposure
    /// back, close.
    /// </summary>
    internal sealed class CameraFunction
    {
        private readonly ScanConfig _cfg;
        private readonly Action<string> _log;

        public CameraFunction(ScanConfig cfg, Action<string> log) { _cfg = cfg; _log = log; }

        public List<FunctionCheck> RunAll(IEnumerable<CameraTest> cameras)
        {
            var results = new List<FunctionCheck>();
            foreach (var c in cameras) results.Add(Run(c));
            return results;
        }

        private FunctionCheck Run(CameraTest t)
        {
            bool gige = t.Address.Contains(".");
            var rec = new CheckRecorder(t.Name, gige ? "Camera GigE" : "Camera USB", t.Address, _log);
            MVC_GenTL d = null;
            bool open = false, grabbing = false;
            double exposure = double.NaN;
            try
            {
                d = new MVC_GenTL();
                open = rec.Try("open", () => (gige ? d.OpenDevice("NDarwin", t.Address) : d.OpenUSBDevice("NDarwin", t.Address)) && d.IsConnected);
                if (!open) return rec.Done();

                if (t.Exposure > 0)
                {
                    exposure = d.Exposure;
                    rec.Note($"exposure was {exposure:F0} us");
                    rec.Try($"set exposure {t.Exposure:F0} us", () => { d.Exposure = t.Exposure; return Math.Abs(d.Exposure - t.Exposure) <= Math.Max(1, t.Exposure * 0.01); });
                }

                // live: count frames for a while (FPSUpdated / ImageTriggered fire as frames come in)
                int frames = 0;
                float fps = 0;
                EventHandler<float> onFps = (s, f) => { if (f > 0) { fps = f; Interlocked.Increment(ref frames); } };
                d.FPSUpdated += onFps;
                try
                {
                    grabbing = rec.Try("live (start grab)", () => d.StartGrab() && d.IsGrabbing);
                    if (grabbing)
                    {
                        Thread.Sleep(_cfg.CameraLiveMs);
                        fps = Math.Max(fps, d.CurrentFPS);
                        rec.Step($"frames arriving ({fps:F1} fps)", fps > 0 || frames > 0, "no frame within " + _cfg.CameraLiveMs + " ms (trigger mode on? cable?)");
                    }
                }
                finally { d.FPSUpdated -= onFps; }
            }
            catch (Exception ex) { rec.Step("camera", false, CheckRecorder.Reason(ex)); }
            finally
            {
                if (grabbing) rec.Try("stop grab", () => d.StopGrab() && !d.IsGrabbing);
                if (open)
                {
                    if (!double.IsNaN(exposure)) rec.Try($"restore exposure {exposure:F0} us", () => { d.Exposure = exposure; return true; });
                    rec.Try("close", () => { d.CloseDevice(); return !d.IsConnected; });
                }
            }
            return rec.Done();
        }
    }
}
