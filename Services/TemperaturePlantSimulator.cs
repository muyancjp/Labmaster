namespace Labmaster.Services;

public class TemperaturePlantSimulator
{
    public double CurrentTemp { get; private set; } = 25.0;

    public void Update(double targetTemp, double deltaTime)
    {
        CurrentTemp += (targetTemp - CurrentTemp) * 0.1;
    }

    public void Reset(double initialTemp = 25.0)
    {
        CurrentTemp = initialTemp;
    }
}
