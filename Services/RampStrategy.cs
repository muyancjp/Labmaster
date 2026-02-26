namespace Labmaster.Services;

public class RampStrategy : ITemperatureControlStrategy
{
    private double _startTemp = 25.0;
    private double _endTemp = 100.0;
    private double _rampRate = 10.0;
    private double _currentTargetTemp = 25.0;
    private bool _isRunning = false;
    private bool _isStarted = false;

    public double CurrentTargetTemp => _currentTargetTemp;

    public double StartTemp
    {
        get => _startTemp;
        set => _startTemp = value;
    }

    public double EndTemp
    {
        get => _endTemp;
        set => _endTemp = value;
    }

    public double RampRate
    {
        get => _rampRate;
        set => _rampRate = value;
    }

    public void Start(double currentTemp = 25.0)
    {
        _startTemp = currentTemp;
        _currentTargetTemp = _startTemp;
        _isRunning = true;
        _isStarted = true;
    }

    public void Stop()
    {
        _isRunning = false;
    }

    public void Update(double deltaTime)
    {
        if (!_isRunning || !_isStarted) return;

        double diff = _endTemp - _currentTargetTemp;
        double maxChange = _rampRate * deltaTime;

        if (Math.Abs(diff) <= maxChange)
        {
            _currentTargetTemp = _endTemp;
            _isRunning = false;
        }
        else
        {
            _currentTargetTemp += Math.Sign(diff) * maxChange;
        }
    }

    public void SetTarget(double startTemp, double endTemp, double rampRate)
    {
        _startTemp = startTemp;
        _endTemp = endTemp;
        _rampRate = rampRate;
    }

    public void Reset()
    {
        _currentTargetTemp = _startTemp;
        _isStarted = false;
        _isRunning = false;
    }
}
