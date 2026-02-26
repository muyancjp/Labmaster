namespace Labmaster.Services;

public enum DeviceWorkingState
{
    Disconnected,
    Idle,
    Running,
    Alarm,
    Paused
}

public class StateChangedEventArgs : EventArgs
{
    public DeviceWorkingState OldState { get; set; }
    public DeviceWorkingState NewState { get; set; }
    public DateTime Timestamp { get; set; }
}

public class CommandResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public DeviceWorkingState? FinalState { get; set; }
    public TimeSpan ExecutionTime { get; set; }
}

public class DeviceStateMachine
{
    private DeviceWorkingState _currentState = DeviceWorkingState.Disconnected;
    private readonly object _stateLock = new();

    public event EventHandler<StateChangedEventArgs>? StateChanged;

    public DeviceWorkingState CurrentState
    {
        get
        {
            lock (_stateLock)
            {
                return _currentState;
            }
        }
    }

    public void TransitionTo(DeviceWorkingState newState)
    {
        lock (_stateLock)
        {
            if (_currentState == newState) return;

            var oldState = _currentState;
            _currentState = newState;

            StateChanged?.Invoke(this, new StateChangedEventArgs
            {
                OldState = oldState,
                NewState = newState,
                Timestamp = DateTime.Now
            });
        }
    }

    public bool IsInState(DeviceWorkingState state)
    {
        return CurrentState == state;
    }

    public bool CanExecuteCommand(DeviceCommand command)
    {
        var currentState = CurrentState;

        return command switch
        {
            DeviceCommand.Start => currentState is DeviceWorkingState.Idle or DeviceWorkingState.Paused,
            DeviceCommand.Stop => currentState is DeviceWorkingState.Running or DeviceWorkingState.Paused,
            DeviceCommand.Pause => currentState == DeviceWorkingState.Running,
            DeviceCommand.Reset => currentState is DeviceWorkingState.Alarm or DeviceWorkingState.Idle,
            _ => false
        };
    }
}
