using System;
using System.Collections.Generic;
using NDarwin.Profiles;
using NDarwin.Reporting;
using NSW_Components;

namespace NDarwin.Functions
{
    /// <summary>
    /// Autonics temperature controllers (TK/TX single loop, TM2/TM4 multi channel): open, write the profile's input
    /// sensor and control output (the parameters OneDispenser writes at connect), read the present value, read the set
    /// value, set the test value, read it back, put the original set value back, close. Run/stop is not touched:
    /// the heater stays on or off as it was.
    /// </summary>
    internal sealed class TempFunction
    {
        private readonly Action<string> _log;

        public TempFunction(Action<string> log) { _log = log; }

        public List<FunctionCheck> RunAll(IEnumerable<TempTest> temps)
        {
            var results = new List<FunctionCheck>();
            foreach (var t in temps) results.Add(t.Model == "TK" || t.Model == "TX" ? Txtk(t) : Tm(t));
            return results;
        }

        private FunctionCheck Txtk(TempTest t)
        {
            var rec = new CheckRecorder(t.Name, t.Model, $"{t.Port} slave {t.Slave}", _log);
            var d = new AutonicTXTK();
            bool open = false;
            int original = int.MinValue;
            try
            {
                var model = (AutonicTXTK.ETempModel)Enum.Parse(typeof(AutonicTXTK.ETempModel), t.Model);
                open = rec.Try("open", () => d.Open(t.Port, model));
                if (!open) return rec.Done();

                if (t.Output != null)
                {
                    if (Enum.TryParse(t.Output, out AutonicTXTK.EControlOutputMode mode)) rec.Try($"output {t.Output}", () => d.SetControlOutput(t.Slave, mode));
                    else rec.Step($"output {t.Output}", false, "not HEAT, COOL or HC");
                }
                if (t.Sensor != null)
                {
                    if (Enum.TryParse(t.Sensor, out AutonicTXTK.EInputSensorTX sensor)) rec.Try($"sensor {t.Sensor}", () => d.SetInputSensor(t.Slave, sensor));
                    else rec.Step($"sensor {t.Sensor}", false, $"not one of {string.Join(", ", Enum.GetNames(typeof(AutonicTXTK.EInputSensorTX)))}");
                }

                int pv = 0, sv = 0;
                if (rec.Try("read present value", () => d.Read_PresentValue(t.Slave, out pv))) PresentValue(rec, pv);
                if (!rec.Try("read set value", () => d.Read_SettingValue(t.Slave, out sv))) return rec.Done();
                original = sv;
                rec.Note($"set value was {original} °C, running: {Safe(() => d.IsRunning(t.Slave))}");

                if (!rec.Try($"set {t.SetValue} °C", () => d.SetValue(t.Slave, t.SetValue))) return rec.Done();
                int back = 0;
                if (rec.Try("read back", () => d.Read_SettingValue(t.Slave, out back)))
                    rec.Step($"read {back}, expected {t.SetValue}", back == t.SetValue);
            }
            catch (Exception ex) { rec.Step("temperature", false, CheckRecorder.Reason(ex)); }
            finally
            {
                if (open)
                {
                    if (original != int.MinValue)
                    {
                        int back = 0;
                        rec.Try($"restore {original} °C", () => d.SetValue(t.Slave, original) && d.Read_SettingValue(t.Slave, out back) && back == original);
                    }
                    rec.Try("close", () => { d.Close(); return true; });
                }
            }
            return rec.Done();
        }

        private FunctionCheck Tm(TempTest t)
        {
            var rec = new CheckRecorder(t.Name, t.Model, $"{t.Port} slave {t.Slave} CH{t.Channel}", _log);
            var d = new AutonicTM();
            bool open = false;
            int original = int.MinValue;
            try
            {
                var model = (AutonicTM.ETempModel)Enum.Parse(typeof(AutonicTM.ETempModel), t.Model);
                open = rec.Try("open", () => d.Open(t.Port, model));
                if (!open) return rec.Done();

                if (t.Output != null)
                {
                    if (Enum.TryParse(t.Output, out AutonicTM.EControlOutputMode mode)) rec.Try($"output {t.Output}", () => d.SetControlOutput(t.Slave, t.Channel, mode));
                    else rec.Step($"output {t.Output}", false, "not HEAT, COOL or HC");
                }
                if (t.Sensor != null)
                {
                    if (Enum.TryParse(t.Sensor, out AutonicTM.EInputSensor sensor)) rec.Try($"sensor {t.Sensor}", () => d.SetInputSensor(t.Slave, t.Channel, sensor));
                    else rec.Step($"sensor {t.Sensor}", false, $"not one of {string.Join(", ", Enum.GetNames(typeof(AutonicTM.EInputSensor)))}");
                }

                int pv = 0, sv = 0;
                if (rec.Try("read present value", () => d.Read_PresentValue(t.Slave, t.Channel, out pv))) PresentValue(rec, pv);
                if (!rec.Try("read set value", () => d.Read_SettingValue(t.Slave, t.Channel, out sv))) return rec.Done();
                original = sv;
                rec.Note($"set value was {original} °C, running: {Safe(() => d.IsRunning(t.Slave, t.Channel))}");

                if (!rec.Try($"set {t.SetValue} °C", () => d.SetValue(t.Slave, t.Channel, t.SetValue))) return rec.Done();
                int back = 0;
                if (rec.Try("read back", () => d.Read_SettingValue(t.Slave, t.Channel, out back)))
                    rec.Step($"read {back}, expected {t.SetValue}", back == t.SetValue);
            }
            catch (Exception ex) { rec.Step("temperature", false, CheckRecorder.Reason(ex)); }
            finally
            {
                if (open)
                {
                    if (original != int.MinValue)
                    {
                        int back = 0;
                        rec.Try($"restore {original} °C", () => d.SetValue(t.Slave, t.Channel, original)
                                                                && d.Read_SettingValue(t.Slave, t.Channel, out back) && back == original);
                    }
                    rec.Try("close", () => { d.Close(); return true; });
                }
            }
            return rec.Done();
        }

        /// <summary>OneDispenser shows a present value above 30000 as an open (unconnected) sensor.</summary>
        private static void PresentValue(CheckRecorder rec, int pv)
        {
            if (pv > 30000) rec.Warn($"present value {pv}: sensor open / not connected");
            else rec.Note($"present value {pv} °C");
        }

        private static string Safe(Func<bool> f)
        {
            try { return f() ? "yes" : "no"; } catch { return "?"; }
        }
    }
}
