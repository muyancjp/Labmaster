namespace Labmaster.Services;

public static class RegisterAddresses
{
    public const ushort PV = 0x1000;
    public const ushort SV = 0x1004;
    public const ushort RunState = 0x1010;
    public const ushort CurrentStep = 0x102C;
    public const ushort Command = 0x2000;
    public const ushort AlarmStatus = 0x1030;
    public const ushort AlarmHistory = 0x1031;

    public const ushort CH1_PV = 0x1000;
    public const ushort CH1_SV = 0x1004;
    public const ushort CH1_OUT1 = 0x1008;
    public const ushort CH1_OUT2 = 0x100C;
    public const ushort CH1_RUN_STOP = 0x1010;
    public const ushort CH1_AT = 0x1014;

    public const ushort CH2_PV = 0x1001;
    public const ushort CH2_SV = 0x1005;
    public const ushort CH2_OUT1 = 0x1009;
    public const ushort CH2_OUT2 = 0x100D;
    public const ushort CH2_RUN_STOP = 0x1011;
    public const ushort CH2_AT = 0x1015;

    public const ushort CH3_PV = 0x1002;
    public const ushort CH3_SV = 0x1006;
    public const ushort CH3_OUT1 = 0x100A;
    public const ushort CH3_OUT2 = 0x100E;
    public const ushort CH3_RUN_STOP = 0x1012;
    public const ushort CH3_AT = 0x1016;

    public const ushort CH4_PV = 0x1003;
    public const ushort CH4_SV = 0x1007;
    public const ushort CH4_OUT1 = 0x100B;
    public const ushort CH4_OUT2 = 0x100F;
    public const ushort CH4_RUN_STOP = 0x1013;
    public const ushort CH4_AT = 0x1017;

    public const ushort INPUT_SENSOR_TYPE = 0x1100;
    public const ushort INPUT_PV_FILTER = 0x1104;
    public const ushort INPUT_PV_FILTER_RANGE = 0x1108;
    public const ushort INPUT_ERROR_OFFSET = 0x110C;
    public const ushort INPUT_ERROR_GAIN = 0x1110;
    public const ushort INPUT_DISPLAY_UPDATE = 0x1114;
    public const ushort INPUT_COLD_JUNCTION = 0x1120;

    public const ushort CONTROL_METHOD = 0x1408;
    public const ushort CONTROL_BEHAVIOR = 0x140C;
    public const ushort PID_MODE = 0x1410;
    public const ushort SV_LIMIT_HIGH = 0x1420;
    public const ushort SV_LIMIT_LOW = 0x1424;
    public const ushort ERROR_MV1_OUTPUT = 0x1428;
    public const ushort ERROR_MV2_OUTPUT = 0x142C;
    public const ushort STANDBY_MV1_OUTPUT = 0x1430;
    public const ushort STANDBY_MV2_OUTPUT = 0x1434;
    public const ushort MANUAL_MV1_OUTPUT = 0x1438;
    public const ushort MANUAL_MV2_OUTPUT = 0x143C;
    public const ushort HEATING_COOLING_DEADBAND = 0x1444;
    public const ushort ONOFF_SENSITIVITY = 0x1448;
    public const ushort ONOFF_COOLING_SENSITIVITY = 0x144C;
    public const ushort MANUAL_MODE = 0x1488;

    public const ushort MV1_OUTPUT_LIMIT_HIGH = 0x1474;
    public const ushort MV1_OUTPUT_LIMIT_LOW = 0x1478;
    public const ushort MV2_OUTPUT_LIMIT_HIGH = 0x147C;
    public const ushort MV2_OUTPUT_LIMIT_LOW = 0x1480;

    public const ushort PID_P = 0x1500;
    public const ushort PID_I = 0x1501;
    public const ushort PID_D = 0x1502;
    public const ushort PID_COOLING_P = 0x1503;
    public const ushort PID_COOLING_I = 0x1504;
    public const ushort PID_COOLING_D = 0x1505;
    public const ushort PID_GROUP_SELECT = 0x1540;

    public const ushort ALARM1_MODE = 0x1300;
    public const ushort ALARM1_DELAY = 0x1304;
    public const ushort ALARM1_FUNCTION = 0x1308;
    public const ushort ALARM1_HIGH_LIMIT = 0x130C;
    public const ushort ALARM1_LOW_LIMIT = 0x1310;

    public const ushort ALARM2_MODE = 0x1320;
    public const ushort ALARM2_DELAY = 0x1324;
    public const ushort ALARM2_FUNCTION = 0x1328;
    public const ushort ALARM2_HIGH_LIMIT = 0x132C;
    public const ushort ALARM2_LOW_LIMIT = 0x1330;

    public const ushort ALARM3_MODE = 0x1340;
    public const ushort ALARM3_DELAY = 0x1344;
    public const ushort ALARM3_FUNCTION = 0x1348;
    public const ushort ALARM3_HIGH_LIMIT = 0x134C;
    public const ushort ALARM3_LOW_LIMIT = 0x1350;

    public const ushort SYSTEM_FIRMWARE_VERSION = 0x2000;
    public const ushort SYSTEM_TEMPERATURE_UNIT = 0x2001;
    public const ushort SYSTEM_CHANNEL_ENABLE = 0x2002;
    public const ushort SYSTEM_POWERON_START_MODE = 0x2003;
    public const ushort SYSTEM_ALL_CHANNEL_RUN_STOP = 0x2004;
    public const ushort SYSTEM_ALL_CHANNEL_AT = 0x2005;
    public const ushort SYSTEM_LED_STATUS = 0x2006;
    public const ushort SYSTEM_COMM_WAIT_TIME = 0x2007;
    public const ushort SYSTEM_RS485_ADDRESS_OFFSET = 0x2008;
    public const ushort SYSTEM_KNOB_POSITION = 0x2009;
    public const ushort SYSTEM_PHYSICAL_POSITION = 0x200A;
    public const ushort SYSTEM_MODULE_TRANSFER_PERIOD = 0x200B;
    public const ushort SYSTEM_ANALOG_SAMPLING_PERIOD = 0x200C;
    public const ushort SYSTEM_POWER_FREQUENCY = 0x200D;
    public const ushort SYSTEM_DO_MODULE_COUNT = 0x200E;
    public const ushort SYSTEM_DI_MODULE_COUNT = 0x200F;
    public const ushort SYSTEM_ALARM_IN_STANDBY = 0x2010;
    public const ushort SYSTEM_DISTURBANCE_COMPENSATION = 0x2011;
    public const ushort SYSTEM_DYNAMIC_SV_SWITCH = 0x2012;

    // ===== 可程序控制参数地址 (CH1) =====
    public const ushort CH1_STEP_BASE = 0x1600;
    public const ushort CH1_STEP1_TEMP = 0x1600;
    public const ushort CH1_STEP1_TIME = 0x1604;
    public const ushort CH1_STEP2_TEMP = 0x1608;
    public const ushort CH1_STEP2_TIME = 0x160C;
    public const ushort CH1_STEP3_TEMP = 0x1610;
    public const ushort CH1_STEP3_TIME = 0x1614;
    public const ushort CH1_STEP4_TEMP = 0x1618;
    public const ushort CH1_STEP4_TIME = 0x161C;
    public const ushort CH1_STEP5_TEMP = 0x1620;
    public const ushort CH1_STEP5_TIME = 0x1624;
    public const ushort CH1_STEP6_TEMP = 0x1628;
    public const ushort CH1_STEP6_TIME = 0x162C;
    public const ushort CH1_STEP7_TEMP = 0x1630;
    public const ushort CH1_STEP7_TIME = 0x1634;
    public const ushort CH1_STEP8_TEMP = 0x1638;
    public const ushort CH1_STEP8_TIME = 0x163C;
    public const ushort CH1_VALID_STEPS = 0x1680;
    public const ushort CH1_LOOP_COUNT = 0x1684;
    public const ushort CH1_LINK_PROGRAM = 0x1688;

    // 控制方式
    public const ushort CH1_CONTROL_MODE = 0x1408;
    public const ushort CH1_TIME_UNIT = 0x1450;
    public const ushort CH1_START_PATTERN = 0x1454;
    public const ushort CH1_START_STEP = 0x1458;
    public const ushort CH1_START_RAMP = 0x1468;
    public const ushort CH1_WAIT_TEMP = 0x146C;
    public const ushort CH1_WAIT_TIME = 0x1470;

    // 运行时状态
    public const ushort CH1_DYNAMIC_TARGET = 0x1024;
    public const ushort CH1_PATTERN = 0x1028;
    public const ushort CH1_STEP = 0x102C;
    public const ushort CH1_REMAIN_MIN = 0x1030;
    public const ushort CH1_REMAIN_SEC = 0x1034;
    public const ushort CH1_REMAIN_LOOP = 0x103C;
    public const ushort CH1_PROGRAM_STATUS = 0x1040;

    // 控制值常量
    public const ushort CONTROL_MODE_PID = 0;
    public const ushort CONTROL_MODE_ONOFF = 1;
    public const ushort CONTROL_MODE_PROGRAM_PID = 2;
    public const ushort TIME_UNIT_MINUTE = 0;
    public const ushort TIME_UNIT_SECOND = 1;
    public const ushort LINK_HOLD_LAST = 4;
    public const ushort LINK_STOP_OUTPUT = 5;

    // 运行控制值
    public const ushort STOP_VALUE = 0;
    public const ushort START_VALUE = 1;
    public const ushort PAUSE_VALUE = 2;
    public const ushort RUN_VALUE = 1;
    public const ushort JUMP_STEP_VALUE = 3;
    public const ushort PROG_END_VALUE = 2;

    // 输入状态
    public const ushort CH1_INPUT_STATUS = 0x1020;
}

public class DeviceProgramStep
{
    public int StepNumber { get; set; }
    public double TargetTemperature { get; set; }
    public int HoldTime { get; set; }
}

public class DeviceProgramConfig
{
    public List<DeviceProgramStep> Steps { get; set; } = new();
    public int ValidStepCount { get; set; }
    public int LoopCount { get; set; }
    public int EndAction { get; set; }
    public int TimeUnit { get; set; }
    public int StartStep { get; set; }
    public double StartRamp { get; set; }
}

public class ProgramRunStatus
{
    public const ushort PROG_END_VALUE = 2;
    
    public int CurrentStep { get; set; }
    public int RemainingMinutes { get; set; }
    public int RemainingSeconds { get; set; }
    public int RemainingLoops { get; set; }
    public int ProgramStatus { get; set; }
    public double DynamicTarget { get; set; }
    public int RunStopValue { get; set; }
    public int InputStatus { get; set; }

    public TimeSpan RemainingTime => TimeSpan.FromMinutes(RemainingMinutes) + TimeSpan.FromSeconds(RemainingSeconds);
    public string RemainingTimeDisplay => $"{RemainingMinutes:D2}:{RemainingSeconds:D2}";

    public bool IsProgramEnd => (ProgramStatus & 0x01) != 0 || (ProgramStatus & 0x04) != 0;
    public bool IsPaused => (ProgramStatus & 0x02) != 0;
    public bool IsEndHolding => (ProgramStatus & 0x01) != 0;
    public bool IsEndStopped => (ProgramStatus & 0x04) != 0;
    
    public bool IsProgramEnded => IsProgramEnd || RunStopValue == RegisterAddresses.PROG_END_VALUE;
    public bool HasSensorError => (InputStatus & 0x08) != 0;
}

public enum RunState
{
    Stopped = 0,
    Running = 1,
    Paused = 2,
    Error = 3
}

public enum DeviceCommand
{
    Stop = 0,
    Start = 1,
    Pause = 2,
    Reset = 3
}

// 报警代码枚举 - 对应协议位定义
[Flags]
public enum AlarmCode
{
    None = 0,
    OverTemperature = 1 << 0,        // 位0: 超温报警
    UnderTemperature = 1 << 1,       // 位1: 欠温报警
    SensorFault = 1 << 2,            // 位2: 传感器故障
    HeaterFault = 1 << 3,            // 位3: 加热器故障
    PowerFault = 1 << 4,             // 位4: 电源故障
    EmergencyStop = 1 << 5,          // 位5: 急停
    CommunicationError = 1 << 6,     // 位6: 通讯错误
    RampRateExceeded = 1 << 7,       // 位7: 升温速率超限
    StepTimeout = 1 << 8,            // 位8: 步超时
    CalibrationError = 1 << 9,       // 位9: 校准错误
    MemoryError = 1 << 10,           // 位10: 存储器错误
    SystemError = 1 << 15            // 位15: 系统错误
}

public static class RegisterMap
{
    public static double ParsePV(ushort rawValue)
    {
        return rawValue / 10.0;
    }

    public static ushort FormatPV(double value)
    {
        return (ushort)(value * 10);
    }

    public static double ParseSV(ushort rawValue)
    {
        return rawValue / 10.0;
    }

    public static ushort FormatSV(double value)
    {
        return (ushort)(value * 10);
    }

    public static RunState ParseRunState(ushort rawValue)
    {
        return rawValue switch
        {
            0 => RunState.Stopped,
            1 => RunState.Running,
            2 => RunState.Paused,
            _ => RunState.Error
        };
    }

    public static ushort FormatRunState(RunState state)
    {
        return (ushort)state;
    }

    public static int ParseCurrentStep(ushort rawValue)
    {
        return rawValue;
    }

    /// <summary>
    /// 解析报警状态寄存器
    /// </summary>
    public static List<AlarmCode> ParseAlarmStatus(ushort rawValue)
    {
        var alarms = new List<AlarmCode>();
        
        foreach (AlarmCode code in Enum.GetValues(typeof(AlarmCode)))
        {
            if (code != AlarmCode.None && (rawValue & (ushort)code) != 0)
            {
                alarms.Add(code);
            }
        }
        
        return alarms;
    }

    /// <summary>
    /// 获取报警代码的描述
    /// </summary>
    public static string GetAlarmDescription(AlarmCode code)
    {
        return code switch
        {
            AlarmCode.None => "无报警",
            AlarmCode.OverTemperature => "超温报警",
            AlarmCode.UnderTemperature => "欠温报警",
            AlarmCode.SensorFault => "传感器故障",
            AlarmCode.HeaterFault => "加热器故障",
            AlarmCode.PowerFault => "电源故障",
            AlarmCode.EmergencyStop => "急停",
            AlarmCode.CommunicationError => "通讯错误",
            AlarmCode.RampRateExceeded => "升温速率超限",
            AlarmCode.StepTimeout => "步超时",
            AlarmCode.CalibrationError => "校准错误",
            AlarmCode.MemoryError => "存储器错误",
            AlarmCode.SystemError => "系统错误",
            _ => "未知报警"
        };
    }

    /// <summary>
    /// 获取报警的严重程度
    /// </summary>
    public static AlarmSeverity GetAlarmSeverity(AlarmCode code)
    {
        return code switch
        {
            AlarmCode.None => AlarmSeverity.Info,
            AlarmCode.OverTemperature => AlarmSeverity.Critical,
            AlarmCode.UnderTemperature => AlarmSeverity.Warning,
            AlarmCode.SensorFault => AlarmSeverity.Critical,
            AlarmCode.HeaterFault => AlarmSeverity.Critical,
            AlarmCode.PowerFault => AlarmSeverity.Critical,
            AlarmCode.EmergencyStop => AlarmSeverity.Critical,
            AlarmCode.CommunicationError => AlarmSeverity.Warning,
            AlarmCode.RampRateExceeded => AlarmSeverity.Warning,
            AlarmCode.StepTimeout => AlarmSeverity.Warning,
            AlarmCode.CalibrationError => AlarmSeverity.Warning,
            AlarmCode.MemoryError => AlarmSeverity.Critical,
            AlarmCode.SystemError => AlarmSeverity.Critical,
            _ => AlarmSeverity.Info
        };
    }

    /// <summary>
    /// 格式化报警代码为ushort写入寄存器
    /// </summary>
    public static ushort FormatAlarmStatus(IEnumerable<AlarmCode> alarms)
    {
        ushort value = 0;
        foreach (var alarm in alarms)
        {
            value |= (ushort)alarm;
        }
        return value;
    }
}
