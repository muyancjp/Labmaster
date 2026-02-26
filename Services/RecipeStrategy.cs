namespace Labmaster.Services;

public class RecipeStep
{
    public double TargetTemp { get; set; }
    public double HoldTime { get; set; }
}

public class RecipeStrategy : ITemperatureControlStrategy
{
    private int _currentIndex = 0;
    private double _elapsedTime = 0;

    public List<RecipeStep> Steps { get; set; } = new();

    public double CurrentTargetTemp { get; private set; } = 25.0;

    public void Start(double currentTemp = 25.0)
    {
        System.Diagnostics.Debug.WriteLine($"[Recipe] Start called, Steps.Count={Steps.Count}");
        
        if (Steps.Count == 0)
        {
            CurrentTargetTemp = currentTemp;
            return;
        }

        _currentIndex = 0;
        _elapsedTime = 0;
        CurrentTargetTemp = Steps[0].TargetTemp;
        System.Diagnostics.Debug.WriteLine($"[Recipe] Step 0: TargetTemp={Steps[0].TargetTemp}, HoldTime={Steps[0].HoldTime}");
    }

    public void Stop()
    {
    }

    public void Update(double deltaTime)
    {
        if (Steps.Count == 0)
        {
            System.Diagnostics.Debug.WriteLine("[Recipe] Steps is empty");
            return;
        }
        
        if (_currentIndex >= Steps.Count)
        {
            System.Diagnostics.Debug.WriteLine($"[Recipe] Index {_currentIndex} >= Count {Steps.Count}, done");
            return;
        }

        _elapsedTime += deltaTime;
        
        System.Diagnostics.Debug.WriteLine($"[Recipe] Index={_currentIndex}, Elapsed={_elapsedTime:F1}, HoldTime={Steps[_currentIndex].HoldTime}");

        if (_elapsedTime >= Steps[_currentIndex].HoldTime)
        {
            System.Diagnostics.Debug.WriteLine($"[Recipe] Step completed, switching to next");
            _currentIndex++;
            _elapsedTime = 0;

            if (_currentIndex < Steps.Count)
            {
                CurrentTargetTemp = Steps[_currentIndex].TargetTemp;
                System.Diagnostics.Debug.WriteLine($"[Recipe] Now at Step {_currentIndex}: TargetTemp={CurrentTargetTemp}");
            }
        }
    }

    public void LoadRecipe(List<RecipeStep> steps)
    {
        Steps = steps;
    }

    public void Clear()
    {
        Steps.Clear();
        _currentIndex = 0;
        _elapsedTime = 0;
    }
}
