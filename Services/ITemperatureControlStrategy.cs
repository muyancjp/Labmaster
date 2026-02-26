namespace Labmaster.Services;

public interface ITemperatureControlStrategy
{
    void Start(double currentTemp = 25.0);
    void Stop();
    void Update(double deltaTime);

    double CurrentTargetTemp { get; }
}
