using System;
using NDarwin.Reporting;

namespace NDarwin.Functions
{
    /// <summary>
    /// Builds one FunctionCheck step by step and logs each step as it happens. The first FAIL stops the steps that
    /// depend on it; restore and close steps still run (callers put them in a finally).
    /// </summary>
    internal sealed class CheckRecorder
    {
        private readonly Action<string> _log;
        public FunctionCheck Check { get; }
        public bool Failed => Check.Status == CheckStatus.Fail;

        public CheckRecorder(string name, string device, string address, Action<string> log)
        {
            Check = new FunctionCheck { Name = name, Device = device, Address = address };
            _log = log;
            _log($"\n[{name}] {device} @ {address}");
        }

        /// <summary>Records a step; false marks the check FAIL (first reason kept). Returns ok.</summary>
        public bool Step(string what, bool ok, string why = null)
        {
            string line = ok ? what + " OK" : what + " FAILED" + (string.IsNullOrEmpty(why) ? "" : ": " + why);
            Check.Steps.Add(line);
            _log("  " + line);
            if (!ok)
            {
                if (Check.Problem.Length == 0 || Check.Status != CheckStatus.Fail) Check.Problem = line;
                Check.Status = CheckStatus.Fail;
            }
            return ok;
        }

        /// <summary>The step worked but its result looks wrong (e.g. no air supply): WARN unless already FAIL.</summary>
        public void Warn(string what)
        {
            Check.Steps.Add(what + " (WARN)");
            _log("  WARN: " + what);
            if (Check.Status == CheckStatus.Pass) { Check.Status = CheckStatus.Unverified; Check.Problem = what; }
        }

        /// <summary>Information only.</summary>
        public void Note(string what)
        {
            Check.Steps.Add(what);
            _log("  " + what);
        }

        /// <summary>Runs one step that may throw (vendor DLLs report errors as exceptions).</summary>
        public bool Try(string what, Func<bool> action)
        {
            try { return Step(what, action()); }
            catch (Exception ex) { return Step(what, false, Reason(ex)); }
        }

        public static string Reason(Exception ex) =>
            ex is DllNotFoundException || ex is BadImageFormatException || ex is TypeLoadException || ex is EntryPointNotFoundException
                ? "vendor DLL not available (" + ex.Message + ")"
                : ex.Message;

        public FunctionCheck Done()
        {
            _log($"  {(Check.Status == CheckStatus.Pass ? "PASS" : Check.Status == CheckStatus.Fail ? "FAIL" : "WARN")}");
            return Check;
        }
    }
}
