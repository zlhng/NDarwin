using System.Collections.Generic;

namespace NDarwin.Profiles
{
    /// <summary>
    /// Everything that differs from one machine to the next. Loaded from a .profile text file,
    /// so testing a new machine means copying a file, not changing code.
    /// </summary>
    internal sealed class MachineProfile
    {
        public string Name { get; set; } = "unnamed";
        public string SourcePath { get; set; }

        // ----- controller -----
        public string ZmcIp { get; set; }
        public string InitProgram { get; set; } = "INITSYSTEM";
        public List<string> HomePrograms { get; } = new List<string>();
        public int[] HomeAxes { get; set; } = new int[0];          // empty = auto-discover

        // ----- devices that must be present -----
        public int[] TempSlaves { get; set; } = { 1, 2, 3, 4 };
        public List<ExpectedDevice> ExpectedIp { get; } = new List<ExpectedDevice>();
        public List<ExpectedDevice> ExpectedCom { get; } = new List<ExpectedDevice>();

        // ----- discrete IO loopback -----
        public List<IoTestCase> IoTests { get; } = new List<IoTestCase>();

        // ----- function tests: open, set, read back, restore, close -----
        public double BurnMinutes { get; set; } = 2;
        public List<BurnAxis> BurnAxes { get; } = new List<BurnAxis>();
        public List<CameraTest> Cameras { get; } = new List<CameraTest>();
        public List<LightTest> Lights { get; } = new List<LightTest>();
        public List<RegulatorTest> Regulators { get; } = new List<RegulatorTest>();
        public List<TempTest> Temps { get; } = new List<TempTest>();
    }

    /// <summary>One axis of the burn run: moves between two absolute positions until the time is up.</summary>
    internal sealed class BurnAxis
    {
        public string Name { get; set; }
        public int Axis { get; set; }
        public double From { get; set; }
        public double To { get; set; }
        public double Speed { get; set; }
    }

    /// <summary>Address = IP (GigE) or serial number (USB).</summary>
    internal sealed class CameraTest
    {
        public string Name { get; set; }
        public string Address { get; set; }
        public double Exposure { get; set; }          // µs, 0 = leave as it is
    }

    internal enum LightType { OPT, LC18 }

    internal sealed class LightTest
    {
        public string Name { get; set; }
        public string Address { get; set; }           // IP or COM port
        public LightType Type { get; set; }
        public int Channel { get; set; }
        public int Intensity { get; set; }            // value set during the test
        public int Board { get; set; } = 1;           // LC18 board address
    }

    internal enum RegulatorType { ITV_RS, ITV_DUX02357, ZMC_ADC }

    internal sealed class RegulatorTest
    {
        public string Name { get; set; }
        public string Address { get; set; }           // COM port, IP, or AOUT channel for ZMC_ADC
        public RegulatorType Type { get; set; }
        public double Pressure { get; set; }          // MPa set during the test
        public double Tolerance { get; set; } = 0.02; // MPa: measured pressure vs set
    }

    internal sealed class TempTest
    {
        public string Name { get; set; }
        public string Port { get; set; }
        public string Model { get; set; }             // TK, TX, TM2, TM4
        public int Slave { get; set; }
        public int Channel { get; set; } = 1;         // TM2/TM4 only
        public string Sensor { get; set; }            // input sensor written at open; null = leave as it is
        public string Output { get; set; }            // HEAT, COOL, HC written at open; null = leave as it is
        public int SetValue { get; set; }             // °C set during the test
    }

    /// <summary>A device the profile says must answer at an IP address or COM port.</summary>
    internal sealed class ExpectedDevice
    {
        public string Address { get; }     // IP or COM port
        public string Name { get; }        // must match a DeviceProbe name

        public ExpectedDevice(string address, string name) { Address = address; Name = name; }
    }

    /// <summary>One output that should make one input follow.</summary>
    internal sealed class IoTestCase
    {
        public string Name { get; }
        public int Out { get; }
        public int? In { get; }            // null = just report which inputs react
        public int SettleMs { get; }       // 0 = use ScanConfig.IoSettleMs
        public bool Optional { get; }      // failure is a warning only

        public IoTestCase(string name, int outNo, int? inNo, int settleMs, bool optional)
        {
            Name = name; Out = outNo; In = inNo; SettleMs = settleMs; Optional = optional;
        }
    }
}
