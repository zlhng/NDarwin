using System.Runtime.InteropServices;

namespace NDarwin.Native
{
    /// <summary>
    /// P/Invoke for OPTController.dll (OPT light controller SDK). Unlike the OPT class in NSW_Components, it can read
    /// the intensity back. The C handle type is "long" (32-bit on Windows): passed as long, the upper half stays 0.
    /// Every call returns 0 (OPT_SUCCEED) on success. Channels count from 1.
    /// </summary>
    internal static class OptControllerApi
    {
        private const string Dll = "OPTController.dll";
        public const int Ok = 0;

        [DllImport(Dll, CharSet = CharSet.Ansi, CallingConvention = CallingConvention.StdCall)]
        public static extern int OPTController_InitSerialPort(string comName, ref long handle);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int OPTController_ReleaseSerialPort(long handle);

        [DllImport(Dll, CharSet = CharSet.Ansi, CallingConvention = CallingConvention.StdCall)]
        public static extern int OPTController_CreateEthernetConnectionByIP(string ip, ref long handle);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int OPTController_DestroyEthernetConnection(long handle);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int OPTController_SetIntensity(long handle, int channel, int intensity);

        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int OPTController_ReadIntensity(long handle, int channel, ref int intensity);
    }
}
