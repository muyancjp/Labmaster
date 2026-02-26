namespace Labmaster.Services;

public class DirectSetStrategy : ITemperatureControlStrategy
{
    private double _setTemp = 100.0;
    private double _currentTargetTemp = 25.0;

    public double CurrentTargetTemp => _currentTargetTemp;

    public double SetTemp
    {
        get => _setTemp;
        set => _setTemp = value;
    }

    public void Start(double currentTemp = 25.0)
    {
        _currentTargetTemp = _setTemp;
    }

    public void Stop() { }

    public void Update(double deltaTime)
    {
        _currentTargetTemp = _setTemp;
    }
}
