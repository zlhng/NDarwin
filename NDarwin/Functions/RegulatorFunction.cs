using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NDarwin.Native;
using NDarwin.Profiles;
using NDarwin.Reporting;
using NSW_Components;

namespace NDarwin.Functions
{
    /// <summary>
    /// Pressure regulators: open, read what is set now, set the test pressure, read the set value back, measure the
    /// output pressure, put the original value back, close. A set value that does not read back is a FAIL; a measured
    /// pressure outside the tolerance is a WARN only (the air supply may be off).
    /// </summary>
    internal sealed class RegulatorFunction
    {
        private const double SetTolerance = 0.005;     // MPa between the value written and the value read back
        private readonly ScanConfig _cfg;
        private readonly MachineProfile _profile;
        private readonly Action<string> _log;

        public RegulatorFunction(ScanConfig cfg, MachineProfile profile, Action<string> log)
        {
            _cfg = cfg; _profile = profile; _log = log;
        }

        public List<FunctionCheck> RunAll(IEnumerable<RegulatorTest> regulators)
        {
            var results = new List<FunctionCheck>();
            foreach (var r in regulators)
            {
                switch (r.Type)
                {
                    case RegulatorType.ITV_RS: results.Add(ItvRs(r)); break;
                    case RegulatorType.ITV_DUX02357: results.Add(Dux(r)); break;
                    default: results.Add(ZmcAdc(r)); break;
                }
            }
            return results;
        }

        // ---------- SMC ITV, RS-232C ----------

        private FunctionCheck ItvRs(RegulatorTest t)
        {
            var rec = new CheckRecorder(t.Name, "ITV_RS", t.Address, _log);
            var d = new SMC_ITV_RS_232C();
            bool open = false;
            double original = double.NaN;
            try
            {
                open = rec.Try("open", () => d.Open(t.Address));
                if (!open) return rec.Done();

                double was = 0;
                if (!rec.Try("read set value", () => d.Get(ref was))) return rec.Done();
                original = was;
                rec.Note($"set value was {original:F3} MPa");

                if (!rec.Try($"set {t.Pressure:F3} MPa", () => d.Set(t.Pressure))) return rec.Done();
                Thread.Sleep(_cfg.RegulatorSettleMs);

                double back = 0;
                if (rec.Try("read back", () => d.Get(ref back)))
                    rec.Step($"read {back:F3}, expected {t.Pressure:F3}", Math.Abs(back - t.Pressure) <= SetTolerance);

                double measured = 0;
                if (rec.Try("measure", () => d.Mon(ref measured))) Measured(rec, t, measured);
            }
            catch (Exception ex) { rec.Step("regulator", false, CheckRecorder.Reason(ex)); }
            finally
            {
                if (open)
                {
                    if (!double.IsNaN(original))
                    {
                        double back = 0;
                        rec.Try($"restore {original:F3} MPa", () => d.Set(original) && d.Get(ref back) && Math.Abs(back - original) <= SetTolerance);
                    }
                    rec.Try("close", () => d.Close());
                }
            }
            return rec.Done();
        }

        // ---------- SMC ITV, EtherNet/IP (DUX02357) ----------

        private FunctionCheck Dux(RegulatorTest t)
        {
            var rec = new CheckRecorder(t.Name, "ITV_DUX02357", t.Address, _log);
            var d = new SMC_ITV_DUX02357();
            bool open = false;
            double original = double.NaN;
            try
            {
                open = rec.Try("open", () => d.Open(t.Address));
                if (!open) return rec.Done();

                // same configuration OneDispenser writes at connect: MPa, user gain and sensitivity
                Thread.Sleep(500);
                rec.Try("configure (MPa)", () =>
                {
                    d.SetConfiguration(SMC_ITV_DUX02357.EngineeringType.Mpa, false, true, false, false);
                    d.SetUserGain();
                    d.SetUserSensitivity();
                    return true;
                });

                // the DUX has no set-value read: the pressure measured now is what is restored afterwards
                double was = 0;
                if (!rec.Try("measure", () => { d.MeasureValue(out was); return true; })) return rec.Done();
                original = Math.Round(was, 3);
                rec.Note($"pressure was {original:F3} MPa");

                if (!rec.Try($"set {t.Pressure:F3} MPa", () => { d.SetValue(t.Pressure); return true; })) return rec.Done();
                Thread.Sleep(_cfg.RegulatorSettleMs);

                double measured = 0;
                if (rec.Try("measure", () => { d.MeasureValue(out measured); return true; })) Measured(rec, t, measured);
            }
            catch (Exception ex) { rec.Step("regulator", false, CheckRecorder.Reason(ex)); }
            finally
            {
                if (open)
                {
                    if (!double.IsNaN(original)) rec.Try($"restore {original:F3} MPa", () => { d.SetValue(original); return true; });
                    rec.Try("close", () => { d.Close(); return true; });
                }
            }
            return rec.Done();
        }

        // ---------- analog output of the ZMC (AOUT channel) ----------

        private FunctionCheck ZmcAdc(RegulatorTest t)
        {
            var rec = new CheckRecorder(t.Name, "ZMC_ADC", $"AOUT({t.Address})", _log);
            if (!int.TryParse(t.Address, out int ch)) { rec.Step("address", false, "ZMC_ADC address must be the AOUT channel number"); return rec.Done(); }

            using (var zmc = new ZmcConnection())
            {
                if (!rec.Try($"open ZMC {_profile.ZmcIp}", () => zmc.Open(_profile.ZmcIp))) return rec.Done();

                double original = double.NaN;
                try
                {
                    if (!rec.Try("read AOUT", () => ReadAout(zmc, ch, out original))) return rec.Done();
                    rec.Note($"AOUT was {original:F0} ({ToMpa(original):F3} MPa)");

                    double step = Math.Round(t.Pressure / 0.9 * 4096);     // OneDispenser's scale: 0.9 MPa = 4096
                    if (!rec.Try($"set {t.Pressure:F3} MPa (AOUT {step:F0})", () => zmc.Execute(Inv($"AOUT({ch})={step}")) == 0)) return rec.Done();
                    double back = 0;
                    if (rec.Try("read back", () => ReadAout(zmc, ch, out back)))
                        rec.Step($"read {back:F0}, expected {step:F0}", Math.Abs(back - step) <= 1);
                }
                catch (Exception ex) { rec.Step("regulator", false, CheckRecorder.Reason(ex)); }
                finally
                {
                    if (!double.IsNaN(original))
                    {
                        double back = 0;
                        rec.Try($"restore AOUT {original:F0}", () => zmc.Execute(Inv($"AOUT({ch})={original}")) == 0
                                                                     && ReadAout(zmc, ch, out back) && Math.Abs(back - original) <= 1);
                    }
                    rec.Note("close ZMC");
                }
            }
            return rec.Done();
        }

        private static bool ReadAout(ZmcConnection zmc, int ch, out double value) =>
            double.TryParse(zmc.Query($"AOUT({ch})"), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        private static double ToMpa(double step) => step / 4096 * 0.9;

        private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

        private static void Measured(CheckRecorder rec, RegulatorTest t, double measured)
        {
            string what = $"measured {measured:F3} MPa, set {t.Pressure:F3} ± {t.Tolerance:F3}";
            if (Math.Abs(measured - t.Pressure) <= t.Tolerance) rec.Note(what + " OK");
            else rec.Warn(what + " (is the air supply on?)");
        }
    }
}
