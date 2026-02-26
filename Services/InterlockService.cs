namespace Labmaster.Services;

/// <summary>
/// 联锁状态枚举
/// </summary>
public enum InterlockState
{
    Normal,           // 正常 - 允许所有操作
    Warning,          // 警告 - 允许运行但需关注
    Alarm,            // 报警 - 禁止启动，运行中需停止
    EmergencyStop     // 紧急停止 - 立即停止所有操作
}

/// <summary>
/// 联锁检查结果
/// </summary>
public class InterlockCheckResult
{
    public bool IsAllowed { get; set; }
    public string Reason { get; set; } = string.Empty;
    public InterlockState State { get; set; }
}

/// <summary>
/// 安全联锁服务 - 管理设备操作的安全联锁逻辑
/// </summary>
public class InterlockService
{
    private readonly AlarmService? _alarmService;
    private readonly DeviceStateMachine? _stateMachine;
    private readonly object _lock = new();
    private InterlockState _currentState = InterlockState.Normal;

    public event Action<InterlockState>? StateChanged;
    public event Action<string>? EmergencyStopTriggered;

    public InterlockState CurrentState 
    { 
        get 
        { 
            lock (_lock) return _currentState; 
        } 
    }

    public InterlockService(AlarmService? alarmService = null, DeviceStateMachine? stateMachine = null)
    {
        _alarmService = alarmService;
        _stateMachine = stateMachine;

        // 订阅报警事件
        if (_alarmService != null)
        {
            _alarmService.AlarmTriggered += OnAlarmTriggered;
            _alarmService.AlarmCleared += OnAlarmCleared;
        }
    }

    /// <summary>
    /// 检查是否可以执行启动命令
    /// </summary>
    public InterlockCheckResult CanExecuteStart(string deviceId)
    {
        lock (_lock)
        {
            // 检查是否有活动报警
            if (_alarmService != null && _alarmService.HasActiveAlarm(deviceId))
            {
                var criticalAlarms = _alarmService.ActiveAlarms
                    .Where(a => a.DeviceId == deviceId && a.Severity == AlarmSeverity.Critical)
                    .ToList();

                if (criticalAlarms.Any())
                {
                    return new InterlockCheckResult
                    {
                        IsAllowed = false,
                        Reason = $"存在严重报警未清除: {string.Join(", ", criticalAlarms.Select(a => a.Description))}",
                        State = InterlockState.Alarm
                    };
                }

                var warningAlarms = _alarmService.ActiveAlarms
                    .Where(a => a.DeviceId == deviceId && a.Severity == AlarmSeverity.Warning)
                    .ToList();

                if (warningAlarms.Any())
                {
                    return new InterlockCheckResult
                    {
                        IsAllowed = true,
                        Reason = $"存在警告报警: {string.Join(", ", warningAlarms.Select(a => a.Description))}",
                        State = InterlockState.Warning
                    };
                }
            }

            // 检查当前联锁状态
            if (_currentState == InterlockState.Alarm || _currentState == InterlockState.EmergencyStop)
            {
                return new InterlockCheckResult
                {
                    IsAllowed = false,
                    Reason = "设备处于联锁状态，禁止启动",
                    State = _currentState
                };
            }

            // 检查设备状态机
            if (_stateMachine != null)
            {
                var currentState = _stateMachine.CurrentState;
                if (currentState == DeviceWorkingState.Alarm)
                {
                    return new InterlockCheckResult
                    {
                        IsAllowed = false,
                        Reason = "设备处于报警状态，请先复位报警",
                        State = InterlockState.Alarm
                    };
                }
            }

            return new InterlockCheckResult
            {
                IsAllowed = true,
                Reason = "允许启动",
                State = InterlockState.Normal
            };
        }
    }

    /// <summary>
    /// 检查是否可以执行停止命令
    /// </summary>
    public InterlockCheckResult CanExecuteStop(string deviceId)
    {
        lock (_lock)
        {
            // 停止命令通常总是允许
            return new InterlockCheckResult
            {
                IsAllowed = true,
                Reason = "允许停止",
                State = _currentState
            };
        }
    }

    /// <summary>
    /// 检查当前是否需要自动停止
    /// </summary>
    public bool ShouldAutoStop(string deviceId)
    {
        lock (_lock)
        {
            // 检查是否有严重报警
            if (_alarmService != null && _alarmService.HasCriticalAlarm(deviceId))
            {
                return true;
            }

            // 检查联锁状态
            if (_currentState == InterlockState.Alarm || _currentState == InterlockState.EmergencyStop)
            {
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// 触发紧急停止
    /// </summary>
    public void TriggerEmergencyStop(string reason)
    {
        lock (_lock)
        {
            _currentState = InterlockState.EmergencyStop;
            StateChanged?.Invoke(_currentState);
            EmergencyStopTriggered?.Invoke(reason);
        }
    }

    /// <summary>
    /// 复位联锁状态
    /// </summary>
    public bool ResetInterlock(string deviceId)
    {
        lock (_lock)
        {
            // 检查是否还有活动报警
            if (_alarmService != null && _alarmService.HasActiveAlarm(deviceId))
            {
                return false;
            }

            _currentState = InterlockState.Normal;
            StateChanged?.Invoke(_currentState);
            return true;
        }
    }

    /// <summary>
    /// 手动设置联锁状态
    /// </summary>
    public void SetInterlockState(InterlockState state)
    {
        lock (_lock)
        {
            _currentState = state;
            StateChanged?.Invoke(_currentState);
        }
    }

    private void OnAlarmTriggered(ProtocolAlarmRecord alarm)
    {
        lock (_lock)
        {
            if (alarm.Severity == AlarmSeverity.Critical)
            {
                _currentState = InterlockState.Alarm;
                StateChanged?.Invoke(_currentState);
            }
            else if (alarm.Severity == AlarmSeverity.Warning && _currentState == InterlockState.Normal)
            {
                _currentState = InterlockState.Warning;
                StateChanged?.Invoke(_currentState);
            }
        }
    }

    private void OnAlarmCleared(ProtocolAlarmRecord alarm)
    {
        lock (_lock)
        {
            // 检查是否还有活动报警
            if (_alarmService != null)
            {
                var hasCritical = _alarmService.ActiveAlarms.Any(a => 
                    a.Severity == AlarmSeverity.Critical && a.Status == AlarmStatus.Active);
                
                var hasWarning = _alarmService.ActiveAlarms.Any(a => 
                    a.Severity == AlarmSeverity.Warning && a.Status == AlarmStatus.Active);

                if (!hasCritical && !hasWarning)
                {
                    _currentState = InterlockState.Normal;
                }
                else if (!hasCritical && hasWarning)
                {
                    _currentState = InterlockState.Warning;
                }

                StateChanged?.Invoke(_currentState);
            }
        }
    }

    /// <summary>
    /// 获取当前联锁状态的描述
    /// </summary>
    public static string GetInterlockStateDescription(InterlockState state)
    {
        return state switch
        {
            InterlockState.Normal => "正常",
            InterlockState.Warning => "警告",
            InterlockState.Alarm => "报警联锁",
            InterlockState.EmergencyStop => "紧急停止",
            _ => "未知状态"
        };
    }
}
