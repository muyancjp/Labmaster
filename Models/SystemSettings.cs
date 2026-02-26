namespace Labmaster.Models;

public class SystemSettings
{
    public string FirmwareVersion { get; set; } = string.Empty;
    public int TemperatureUnit { get; set; } = 1;
    public int ChannelEnable { get; set; } = 0;
    public int PowerOnStartMode { get; set; } = 0;
    public int LedStatus { get; set; } = 0;
    public int CommWaitTime { get; set; } = 2;
    public int Rs485AddressOffset { get; set; } = 64;
    public int KnobPosition { get; set; } = 0;
    public int PhysicalPosition { get; set; } = 0;
    public int ModuleTransferPeriod { get; set; } = 5;
    public int AnalogSamplingPeriod { get; set; } = 0;
    public int PowerFrequency { get; set; } = 0;
    public int DoModuleCount { get; set; } = 0;
    public int DiModuleCount { get; set; } = 0;
    public int AlarmInStandbyMode { get; set; } = 0;
    public int DisturbanceCompensation { get; set; } = 0;
    public int DynamicSvSwitch { get; set; } = 0;
}

public class SensorSettings
{
    public int SensorType { get; set; } = 14;
    public double PvFilterFactor { get; set; } = 2;
    public double PvFilterRange { get; set; } = 1.0;
    public double InputErrorOffset { get; set; } = 0;
    public double InputErrorGain { get; set; } = 0;
    public int DisplayUpdateCycle { get; set; } = 0;
    public int ColdJunctionCompensation { get; set; } = 0;
}

public class ControlSettings
{
    public int ControlMethod { get; set; } = 0;
    public int ControlBehavior { get; set; } = 0;
    public int PidMode { get; set; } = 0;
    public double SvLimitHigh { get; set; } = 850.0;
    public double SvLimitLow { get; set; } = -200.0;
    public double ErrorMv1Output { get; set; } = 0;
    public double ErrorMv2Output { get; set; } = 0;
    public double StandbyMv1Output { get; set; } = 0;
    public double StandbyMv2Output { get; set; } = 0;
    public double ManualMv1Output { get; set; } = 0;
    public double ManualMv2Output { get; set; } = 0;
    public double HeatingCoolingDeadband { get; set; } = 0;
    public double OnOffSensitivity { get; set; } = 0;
    public double OnOffCoolingSensitivity { get; set; } = 0;
    public int Mv1OutputLimitHigh { get; set; } = 1000;
    public int Mv1OutputLimitLow { get; set; } = 0;
    public int Mv2OutputLimitHigh { get; set; } = 1000;
    public int Mv2OutputLimitLow { get; set; } = 0;
    public int ManualMode { get; set; } = 0;
}

public class PidParameters
{
    public double ProportionalBand { get; set; } = 30.0;
    public int IntegralTime { get; set; } = 120;
    public int DerivativeTime { get; set; } = 30;
    public double CoolingProportionalBand { get; set; } = 30.0;
    public int CoolingIntegralTime { get; set; } = 120;
    public int CoolingDerivativeTime { get; set; } = 30;
    public int PidGroupSelect { get; set; } = 0;
}

public class AlarmSettings
{
    public int Alarm1Mode { get; set; } = 0;
    public int Alarm1Delay { get; set; } = 0;
    public int Alarm1Function { get; set; } = 0;
    public double Alarm1HighLimit { get; set; } = 4.0;
    public double Alarm1LowLimit { get; set; } = 4.0;

    public int Alarm2Mode { get; set; } = 0;
    public int Alarm2Delay { get; set; } = 0;
    public int Alarm2Function { get; set; } = 0;
    public double Alarm2HighLimit { get; set; } = 4.0;
    public double Alarm2LowLimit { get; set; } = 4.0;

    public int Alarm3Mode { get; set; } = 0;
    public int Alarm3Delay { get; set; } = 0;
    public int Alarm3Function { get; set; } = 0;
    public double Alarm3HighLimit { get; set; } = 4.0;
    public double Alarm3LowLimit { get; set; } = 4.0;
}
