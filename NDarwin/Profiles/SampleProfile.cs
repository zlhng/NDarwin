namespace NDarwin.Profiles
{
    /// <summary>Example profile, written to the Profiles folder the first time the scanner runs with none present.</summary>
    internal static class SampleProfile
    {
        public const string Text = @"# ==============================================================
# NDarwin machine profile
# EXAMPLE built from the SD1X block in FactoryReset - edit it to match the real machine.
# To test another machine, copy this file and change the values. Nothing else needs editing.
#
# Format:  key = value        '#' starts a comment
# Repeatable keys: home.programs, ip.expect, com.expect, io, burn, camera, light, regulator, temp
# ==============================================================

name = SD1X

# ---------- controller ----------
zmc.ip        = 192.168.0.11
zmc.init      = INITSYSTEM
home.programs = GLHOME, GRHOME           # started together, in this order
home.axes     = 6, 7, 8, 9, 10, 11       # axes to wait on; leave empty to auto-discover

# ---------- devices that must be present ----------
# ip.expect  = <ip>   | <device>    device: CL3 (Keyence) | OPT light | Camera GigE | ZMC
# com.expect = <port> | <device>    device: ITV regulator | MT balance | OPT light | LC18 light
#                                           Temp TK | Temp TX | Temp TM2 | Temp TM4
# The ZMC at zmc.ip is checked automatically.
com.slaves = 1, 2, 3, 4                  # temperature controller slave addresses to try

ip.expect  = 192.168.0.101 | Camera GigE
ip.expect  = 192.168.0.102 | Camera GigE
ip.expect  = 192.168.1.11  | CL3 (Keyence)

com.expect = COM6 | LC18 light
com.expect = COM1 | ITV regulator
com.expect = COM7 | ITV regulator
com.expect = COM2 | ITV regulator
com.expect = COM8 | ITV regulator
com.expect = COM5 | Temp TX
com.expect = COM5 | Temp TK
# com.expect = COM3 | MT balance         # weigh is StartUpEnable=false in FactoryReset

# ---------- function tests: open, set, read back, put the original value back, close ----------
# Identical devices found on other ports / IPs are given the profile addresses in ascending order:
# the lowest COM number (or IP) found takes the first line for that device, the next one the next line.
# So list left before right, in the order the devices are cabled.
#
# burn.minutes = <minutes>                                   how long the burn run lasts (default 2)
# burn      = <name> | <axis> | <from> | <to> | <speed>      axis moves from <-> to until the time is up; needs homing first
# camera    = <name> | <IP or USB serial> | <exposure us>    open, live, stop grab, close (exposure optional, put back after)
# light     = <name> | <IP or COM> | OPT or LC18 | <channel> | <intensity> | <LC18 board>
#                                                            OPT: read, set, read back, put back. LC18: set, then off (no read-back)
# regulator = <name> | <COM, IP or AOUT ch> | ITV_RS, ITV_DUX02357 or ZMC_ADC | <MPa> | <tolerance MPa>
#                                                            measured pressure off by more than the tolerance (default 0.02) = WARN
# temp      = <name> | <COM> | TK, TX, TM2 or TM4 | <slave> | <channel> | <set C> | <input sensor> | <output>
#                                                            sensor (e.g. DPT_H) and output (HEAT, COOL, HC) are written at open; '-' = leave

burn.minutes = 2
# burn = X left  | 6 | 10 | 300 | 200        # EDIT: axis numbers and positions inside the soft limits
# burn = Y left  | 7 | 10 | 300 | 200

camera    = Left   | 192.168.0.101
camera    = Right  | 192.168.0.102

light     = Left   | COM6 | LC18 | 1 | 100 | 1     # EDIT: board / channel as wired
light     = Right  | COM6 | LC18 | 2 | 100 | 1

regulator = FLUID (1) | COM1 | ITV_RS | 0.10
regulator = PULSE (1) | COM7 | ITV_RS | 0.10
regulator = FLUID (2) | COM2 | ITV_RS | 0.10
regulator = PULSE (2) | COM8 | ITV_RS | 0.10

temp      = Temp 1 | COM5 | TX | 1 | 1 | 30 | DPT_H | HEAT
temp      = Temp 2 | COM5 | TX | 2 | 1 | 30 | DPT_H | HEAT
temp      = Temp 3 | COM5 | TK | 3 | 1 | 30 | DPT_H | HC
temp      = Temp 4 | COM5 | TK | 4 | 1 | 30 | DPT_H | HC

# ---------- discrete IO loopback ----------
# io = <name> | <output> | <expected input> | <settle ms> | optional
#   expected input blank or '-' : do not check a pair, just report which inputs react
#   settle ms blank             : use IoSettleMs from ScanConfig
#   optional                    : a failure is shown as WARN and does not fail the run
# Outputs really switch while this runs.

io = Pump 1 press             | 4  | 0  | 1000
io = Pump 1 vacuum            | 5  | 1  | 1000
io = Pump 2 press             | 7  | 5  | 1000 | optional    # FactoryReset labels input 5 PUMP_PRESS_ON_1, probably should be _2
io = Pump 2 vacuum            | 8  | 6  | 1000 | optional    # same for input 6

io = Door lock                | 11 | 15 | 1000

io = SMEMA 1 up (MC ready)    | 36 | 32 | 1000 | optional    # needs an SMEMA loopback or the upstream machine
io = SMEMA 1 down (BD ready)  | 37 | 33 | 1000 | optional
io = SMEMA 2 up (MC ready)    | 51 | 34 | 1000 | optional
io = SMEMA 2 down (BD ready)  | 52 | 35 | 1000 | optional

io = Station 1 stopper up     | 39 | 38 | 1000
io = Station 1 lifter up      | 40 | 39 | 1000
io = Station 1 lifter down    | 41 | 40 | 1000
io = Station 1 chuck vac high | 42 | 41 | 1000
io = Station 1 chuck vac low  | 53 | 41 | 1000
io = Station 1 clean press    | 43 | 22 | 1000
io = Station 1 clean vac      | 44 | 22 | 1000

io = Station 2 stopper up     | 45 | 44 | 1000
io = Station 2 lifter up      | 46 | 45 | 1000
io = Station 2 lifter down    | 47 | 46 | 1000
io = Station 2 chuck vac high | 48 | 47 | 1000
io = Station 2 chuck vac low  | 54 | 47 | 1000
io = Station 2 clean press    | 49 | 23 | 1000
io = Station 2 clean vac      | 50 | 23 | 1000

io = Nozzle clean             | 55 | 52 | 1000
";
    }
}
