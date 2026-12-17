using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace NDarwin.Profiles
{
    /// <summary>Reads a .profile text file ("key = value" lines, '#' comments) into a MachineProfile.</summary>
    internal static class ProfileLoader
    {
        public static MachineProfile Load(string path)
        {
            string file = Path.GetFileName(path);
            var p = new MachineProfile { SourcePath = path, Name = Path.GetFileNameWithoutExtension(path) };

            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = StripComment(lines[i]).Trim();
                if (line.Length == 0) continue;

                int eq = line.IndexOf('=');
                if (eq <= 0) throw new FormatException($"{file} line {i + 1}: expected \"key = value\"");

                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();

                try { Apply(p, key, val); }
                catch (FormatException ex) { throw new FormatException($"{file} line {i + 1}: {ex.Message}"); }
            }

            if (string.IsNullOrWhiteSpace(p.ZmcIp)) throw new FormatException($"{file}: zmc.ip is required");
            return p;
        }

        private static void Apply(MachineProfile p, string key, string val)
        {
            switch (key)
            {
                case "name": p.Name = val; break;
                case "zmc.ip": p.ZmcIp = val; break;
                case "zmc.init": p.InitProgram = val; break;
                case "home.programs": p.HomePrograms.AddRange(SplitList(val)); break;
                case "home.axes": p.HomeAxes = SplitList(val).Select(s => ParseInt(s, "axis")).ToArray(); break;
                case "com.slaves": p.TempSlaves = SplitList(val).Select(s => ParseInt(s, "slave address")).ToArray(); break;
                case "ip.expect": p.ExpectedIp.Add(ParseDevice(val)); break;
                case "com.expect": p.ExpectedCom.Add(ParseDevice(val)); break;
                case "io": p.IoTests.Add(ParseIo(val)); break;
                case "burn.minutes": p.BurnMinutes = ParseDouble(val, "burn.minutes"); break;
                case "burn": p.BurnAxes.Add(ParseBurn(val)); break;
                case "camera": p.Cameras.Add(ParseCamera(val)); break;
                case "light": p.Lights.Add(ParseLight(val)); break;
                case "regulator": p.Regulators.Add(ParseRegulator(val)); break;
                case "temp": p.Temps.Add(ParseTemp(val)); break;
                default: throw new FormatException($"unknown key \"{key}\"");
            }
        }

        private static ExpectedDevice ParseDevice(string val)
        {
            string[] f = SplitFields(val);
            if (f.Length != 2 || f[0].Length == 0 || f[1].Length == 0)
                throw new FormatException("expected \"address | device name\"");
            return new ExpectedDevice(f[0], f[1]);
        }

        private static IoTestCase ParseIo(string val)
        {
            string[] f = SplitFields(val);
            if (f.Length < 2 || f.Length > 5 || f[0].Length == 0)
                throw new FormatException("expected \"name | output | input | settle ms | optional\"");

            int outNo = ParseInt(f[1], "output");
            int? inNo = f.Length > 2 && f[2].Length > 0 && f[2] != "-" ? ParseInt(f[2], "input") : (int?)null;
            int settle = f.Length > 3 && f[3].Length > 0 ? ParseInt(f[3], "settle ms") : 0;

            bool optional = false;
            if (f.Length > 4 && f[4].Length > 0)
            {
                if (!f[4].Equals("optional", StringComparison.OrdinalIgnoreCase))
                    throw new FormatException($"last field must be \"optional\" or empty, got \"{f[4]}\"");
                optional = true;
            }

            return new IoTestCase(f[0], outNo, inNo, settle, optional);
        }

        // ---------- function tests ----------

        private static string[] Fields(string val, int min, int max, string usage)
        {
            string[] f = SplitFields(val);
            if (f.Length < min || f.Length > max || f.Take(min).Any(x => x.Length == 0))
                throw new FormatException("expected \"" + usage + "\"");
            return f;
        }

        private static string Opt(string[] f, int i) => i < f.Length && f[i].Length > 0 && f[i] != "-" ? f[i] : null;

        private static BurnAxis ParseBurn(string val)
        {
            var f = Fields(val, 5, 5, "name | axis | from | to | speed");
            return new BurnAxis
            {
                Name = f[0], Axis = ParseInt(f[1], "axis"), From = ParseDouble(f[2], "from"),
                To = ParseDouble(f[3], "to"), Speed = ParseDouble(f[4], "speed"),
            };
        }

        private static CameraTest ParseCamera(string val)
        {
            var f = Fields(val, 2, 3, "name | IP or USB serial | exposure us");
            return new CameraTest { Name = f[0], Address = f[1], Exposure = Opt(f, 2) == null ? 0 : ParseDouble(f[2], "exposure") };
        }

        private static LightTest ParseLight(string val)
        {
            var f = Fields(val, 5, 6, "name | IP or COM | OPT or LC18 | channel | intensity | board");
            return new LightTest
            {
                Name = f[0], Address = f[1], Type = ParseEnum<LightType>(f[2], "light type"),
                Channel = ParseInt(f[3], "channel"), Intensity = ParseInt(f[4], "intensity"),
                Board = Opt(f, 5) == null ? 1 : ParseInt(f[5], "board"),
            };
        }

        private static RegulatorTest ParseRegulator(string val)
        {
            var f = Fields(val, 4, 5, "name | COM, IP or AOUT channel | ITV_RS, ITV_DUX02357 or ZMC_ADC | MPa | tolerance MPa");
            var r = new RegulatorTest
            {
                Name = f[0], Address = f[1], Type = ParseEnum<RegulatorType>(f[2], "regulator type"),
                Pressure = ParseDouble(f[3], "MPa"),
            };
            if (Opt(f, 4) != null) r.Tolerance = ParseDouble(f[4], "tolerance");
            return r;
        }

        private static TempTest ParseTemp(string val)
        {
            var f = Fields(val, 6, 8, "name | COM | TK, TX, TM2 or TM4 | slave | channel | set C | sensor | output");
            string model = f[2].ToUpperInvariant();
            if (!new[] { "TK", "TX", "TM2", "TM4" }.Contains(model)) throw new FormatException($"temperature model must be TK, TX, TM2 or TM4, got \"{f[2]}\"");
            return new TempTest
            {
                Name = f[0], Port = f[1], Model = model, Slave = ParseInt(f[3], "slave"),
                Channel = Opt(f, 4) == null ? 1 : ParseInt(f[4], "channel"), SetValue = ParseInt(f[5], "set C"),
                Sensor = Opt(f, 6)?.ToUpperInvariant(), Output = Opt(f, 7)?.ToUpperInvariant(),
            };
        }

        private static T ParseEnum<T>(string s, string what) where T : struct =>
            Enum.TryParse(s, true, out T v) && Enum.IsDefined(typeof(T), v)
                ? v : throw new FormatException($"{what} must be one of {string.Join(", ", Enum.GetNames(typeof(T)))}, got \"{s}\"");

        private static double ParseDouble(string s, string what) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                ? v : throw new FormatException($"{what} must be a number, got \"{s}\"");

        // ---------- small helpers ----------

        private static string StripComment(string s)
        {
            int hash = s.IndexOf('#');
            return hash < 0 ? s : s.Substring(0, hash);
        }

        private static string[] SplitList(string s) =>
            s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
             .Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();

        private static string[] SplitFields(string s) =>
            s.Split('|').Select(x => x.Trim()).ToArray();

        private static int ParseInt(string s, string what) =>
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                ? v : throw new FormatException($"{what} must be a whole number, got \"{s}\"");
    }
}
