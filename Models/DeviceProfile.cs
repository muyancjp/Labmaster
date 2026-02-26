namespace Labmaster.Models;

public class DeviceProfile
{
    public string Name { get; set; } = "默认配置";
    public double MinTemp { get; set; } = -50.0;
    public double MaxTemp { get; set; } = 300.0;
    public double SafeMinTemp { get; set; } = 0.0;
    public double SafeMaxTemp { get; set; } = 200.0;
    public double MaxRampRate { get; set; } = 10.0;

    public bool IsTemperatureValid(double temp)
    {
        return temp >= MinTemp && temp <= MaxTemp;
    }

    public bool IsTemperatureSafe(double temp)
    {
        return temp >= SafeMinTemp && temp <= SafeMaxTemp;
    }

    public bool IsRampRateValid(double previousTemp, double currentTemp, double timeInterval)
    {
        if (timeInterval <= 0) return true;
        double rampRate = Math.Abs((currentTemp - previousTemp) / timeInterval);
        return rampRate <= MaxRampRate;
    }

    public override string ToString() => Name;
}
