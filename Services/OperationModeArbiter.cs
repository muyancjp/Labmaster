namespace Labmaster.Services;

/// <summary>
/// 运行模式枚举
/// </summary>
public enum OperationMode
{
    Idle,           // 空闲模式
    Manual,         // 手动模式 - 直接设定目标温度
    Program,        // 程序模式 - 执行配方步骤
    Curve,          // 曲线模式 - 跟随预设曲线
    Recovery        // 恢复模式 - 故障恢复后继续
}

/// <summary>
/// 模式切换结果
/// </summary>
public class ModeSwitchResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public OperationMode? PreviousMode { get; set; }
    public OperationMode? NewMode { get; set; }
}

/// <summary>
/// 模式上下文 - 保存模式状态
/// </summary>
public class ModeContext
{
    public OperationMode Mode { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public DateTime ActivatedAt { get; set; }
    public DateTime? DeactivatedAt { get; set; }
    public TimeSpan Duration => (DeactivatedAt ?? DateTime.Now) - ActivatedAt;
    public string? ActivatedBy { get; set; }
    public string? DeactivationReason { get; set; }
    public Dictionary<string, object> ModeData { get; set; } = new();
}

/// <summary>
/// 模式切换事件参数
/// </summary>
public class ModeSwitchEventArgs : EventArgs
{
    public string DeviceId { get; set; } = string.Empty;
    public OperationMode PreviousMode { get; set; }
    public OperationMode NewMode { get; set; }
    public DateTime SwitchTime { get; set; }
    public string? TriggeredBy { get; set; }
    public string? Reason { get; set; }
}

/// <summary>
/// 模式生命周期阶段
/// </summary>
public enum ModeLifecyclePhase
{
    Validating,     // 验证中
    Exiting,        // 退出当前模式
    Entering,       // 进入新模式
    Activated,      // 已激活
    Failed          // 切换失败
}

/// <summary>
/// 模式生命周期事件参数
/// </summary>
public class ModeLifecycleEventArgs : EventArgs
{
    public string DeviceId { get; set; } = string.Empty;
    public OperationMode Mode { get; set; }
    public ModeLifecyclePhase Phase { get; set; }
    public DateTime Timestamp { get; set; }
    public string? Message { get; set; }
}

/// <summary>
/// 运行模式仲裁器 - 管理设备运行模式的互斥切换
/// </summary>
public class OperationModeArbiter : IDisposable
{
    private readonly InterlockService? _interlockService;
    private readonly AbnormalResponseService? _responseService;
    private readonly DeviceStateMachine? _stateMachine;
    private readonly DataLoggerService? _dataLogger;
    
    private readonly Dictionary<string, ModeContext> _activeModes;
    private readonly Dictionary<string, ModeContext> _modeHistory;
    private readonly object _lock = new();
    private bool _isDisposed = false;

    // 生命周期事件
    public event EventHandler<ModeLifecycleEventArgs>? ModeLifecycleChanged;
    public event EventHandler<ModeSwitchEventArgs>? ModeSwitched;
    public event Action<string, string>? ErrorOccurred;
    public event Action<string, OperationMode>? ModeActivated;
    public event Action<string, OperationMode, string>? ModeDeactivated;

    public OperationModeArbiter(
        InterlockService? interlockService = null,
        AbnormalResponseService? responseService = null,
        DeviceStateMachine? stateMachine = null,
        DataLoggerService? dataLogger = null)
    {
        _interlockService = interlockService;
        _responseService = responseService;
        _stateMachine = stateMachine;
        _dataLogger = dataLogger;
        _activeModes = new Dictionary<string, ModeContext>();
        _modeHistory = new Dictionary<string, ModeContext>();

        // 订阅异常响应
        if (_responseService != null)
        {
            _responseService.ResponseTriggered += OnAbnormalResponseTriggered;
        }
    }

    /// <summary>
    /// 获取设备当前模式
    /// </summary>
    public OperationMode GetCurrentMode(string deviceId)
    {
        lock (_lock)
        {
            if (_activeModes.TryGetValue(deviceId, out var context))
            {
                return context.Mode;
            }
            return OperationMode.Idle;
        }
    }

    /// <summary>
    /// 获取设备模式上下文
    /// </summary>
    public ModeContext? GetModeContext(string deviceId)
    {
        lock (_lock)
        {
            _activeModes.TryGetValue(deviceId, out var context);
            return context;
        }
    }

    /// <summary>
    /// 请求切换模式
    /// </summary>
    public ModeSwitchResult RequestModeSwitch(
        string deviceId, 
        OperationMode targetMode, 
        string? requestedBy = null,
        Dictionary<string, object>? modeData = null)
    {
        if (_isDisposed)
        {
            return new ModeSwitchResult 
            { 
                Success = false, 
                Message = "仲裁器已释放" 
            };
        }

        lock (_lock)
        {
            // 获取当前模式
            var currentMode = GetCurrentMode(deviceId);
            
            // 如果目标模式与当前模式相同
            if (currentMode == targetMode)
            {
                return new ModeSwitchResult 
                { 
                    Success = true, 
                    Message = $"已在 {targetMode} 模式",
                    PreviousMode = currentMode,
                    NewMode = targetMode
                };
            }

            // 触发验证阶段事件
            RaiseLifecycleEvent(deviceId, targetMode, ModeLifecyclePhase.Validating, "开始验证模式切换");

            // 1. 验证切换条件
            var validationResult = ValidateModeSwitch(deviceId, currentMode, targetMode);
            if (!validationResult.Success)
            {
                RaiseLifecycleEvent(deviceId, targetMode, ModeLifecyclePhase.Failed, validationResult.Message);
                return validationResult;
            }

            // 2. 执行切换
            return ExecuteModeSwitch(deviceId, currentMode, targetMode, requestedBy, modeData);
        }
    }

    /// <summary>
    /// 验证模式切换条件
    /// </summary>
    private ModeSwitchResult ValidateModeSwitch(
        string deviceId, 
        OperationMode currentMode, 
        OperationMode targetMode)
    {
        // 检查联锁状态
        if (_interlockService != null)
        {
            var interlockState = _interlockService.CurrentState;
            if (interlockState == InterlockState.EmergencyStop || 
                interlockState == InterlockState.Alarm)
            {
                // 只允许切换到 Idle 或 Recovery
                if (targetMode != OperationMode.Idle && targetMode != OperationMode.Recovery)
                {
                    return new ModeSwitchResult
                    {
                        Success = false,
                        Message = $"联锁状态 {interlockState} 不允许切换到 {targetMode}"
                    };
                }
            }
        }

        // 检查设备状态机
        if (_stateMachine != null)
        {
            var deviceState = _stateMachine.CurrentState;
            
            // 报警状态下只允许 Idle 或 Recovery
            if (deviceState == DeviceWorkingState.Alarm)
            {
                if (targetMode != OperationMode.Idle && targetMode != OperationMode.Recovery)
                {
                    return new ModeSwitchResult
                    {
                        Success = false,
                        Message = "设备报警状态，只允许切换到空闲或恢复模式"
                    };
                }
            }

            // 运行中不允许切换到某些模式
            if (deviceState == DeviceWorkingState.Running)
            {
                if (targetMode == OperationMode.Idle)
                {
                    return new ModeSwitchResult
                    {
                        Success = false,
                        Message = "设备运行中，请先停止再切换到空闲模式"
                    };
                }
            }
        }

        // 检查是否有严重异常响应
        if (_responseService != null)
        {
            var severePolicy = _responseService.GetMostSevereActivePolicy();
            if (severePolicy.HasValue && 
                (severePolicy.Value == ResponsePolicy.EmergencyStop || 
                 severePolicy.Value == ResponsePolicy.LockDevice))
            {
                if (targetMode != OperationMode.Idle)
                {
                    return new ModeSwitchResult
                    {
                        Success = false,
                        Message = "存在严重异常，只允许切换到空闲模式"
                    };
                }
            }
        }

        // 验证模式转换规则
        var transitionResult = ValidateModeTransition(currentMode, targetMode);
        if (!transitionResult.Success)
        {
            return transitionResult;
        }

        return new ModeSwitchResult { Success = true, Message = "验证通过" };
    }

    /// <summary>
    /// 验证模式转换规则
    /// </summary>
    private ModeSwitchResult ValidateModeTransition(OperationMode currentMode, OperationMode targetMode)
    {
        // 定义允许的转换
        var allowedTransitions = new Dictionary<OperationMode, OperationMode[]>
        {
            [OperationMode.Idle] = new[] { OperationMode.Manual, OperationMode.Program, OperationMode.Curve, OperationMode.Recovery },
            [OperationMode.Manual] = new[] { OperationMode.Idle, OperationMode.Program, OperationMode.Curve },
            [OperationMode.Program] = new[] { OperationMode.Idle, OperationMode.Manual, OperationMode.Recovery },
            [OperationMode.Curve] = new[] { OperationMode.Idle, OperationMode.Manual, OperationMode.Program },
            [OperationMode.Recovery] = new[] { OperationMode.Idle, OperationMode.Manual, OperationMode.Program, OperationMode.Curve }
        };

        if (allowedTransitions.TryGetValue(currentMode, out var allowedModes))
        {
            if (!allowedModes.Contains(targetMode))
            {
                return new ModeSwitchResult
                {
                    Success = false,
                    Message = $"不允许从 {currentMode} 切换到 {targetMode}"
                };
            }
        }

        return new ModeSwitchResult { Success = true };
    }

    /// <summary>
    /// 执行模式切换
    /// </summary>
    private ModeSwitchResult ExecuteModeSwitch(
        string deviceId, 
        OperationMode previousMode, 
        OperationMode newMode,
        string? requestedBy,
        Dictionary<string, object>? modeData)
    {
        try
        {
            // 退出当前模式
            if (previousMode != OperationMode.Idle && _activeModes.TryGetValue(deviceId, out var oldContext))
            {
                RaiseLifecycleEvent(deviceId, previousMode, ModeLifecyclePhase.Exiting, $"退出 {previousMode} 模式");
                
                oldContext.DeactivatedAt = DateTime.Now;
                oldContext.DeactivationReason = $"切换到 {newMode}";
                
                // 保存到历史
                _modeHistory[$"{deviceId}_{oldContext.ActivatedAt:O}"] = oldContext;
                
                ModeDeactivated?.Invoke(deviceId, previousMode, $"切换到 {newMode}");
            }

            // 进入新模式
            RaiseLifecycleEvent(deviceId, newMode, ModeLifecyclePhase.Entering, $"进入 {newMode} 模式");

            var newContext = new ModeContext
            {
                Mode = newMode,
                DeviceId = deviceId,
                ActivatedAt = DateTime.Now,
                ActivatedBy = requestedBy ?? "System",
                ModeData = modeData ?? new Dictionary<string, object>()
            };

            _activeModes[deviceId] = newContext;

            RaiseLifecycleEvent(deviceId, newMode, ModeLifecyclePhase.Activated, $"{newMode} 模式已激活");
            ModeActivated?.Invoke(deviceId, newMode);

            // 触发切换事件
            var switchArgs = new ModeSwitchEventArgs
            {
                DeviceId = deviceId,
                PreviousMode = previousMode,
                NewMode = newMode,
                SwitchTime = DateTime.Now,
                TriggeredBy = requestedBy,
                Reason = modeData?.GetValueOrDefault("Reason")?.ToString()
            };
            ModeSwitched?.Invoke(this, switchArgs);

            // 记录到数据库
            LogModeSwitch(deviceId, previousMode, newMode, requestedBy);

            return new ModeSwitchResult
            {
                Success = true,
                Message = $"成功从 {previousMode} 切换到 {newMode}",
                PreviousMode = previousMode,
                NewMode = newMode
            };
        }
        catch (Exception ex)
        {
            RaiseLifecycleEvent(deviceId, newMode, ModeLifecyclePhase.Failed, $"切换失败: {ex.Message}");
            ErrorOccurred?.Invoke(deviceId, $"模式切换失败: {ex.Message}");
            
            return new ModeSwitchResult
            {
                Success = false,
                Message = $"切换失败: {ex.Message}"
            };
        }
    }

    /// <summary>
    /// 强制切换到空闲模式（用于紧急情况）
    /// </summary>
    public void ForceIdle(string deviceId, string reason)
    {
        lock (_lock)
        {
            var currentMode = GetCurrentMode(deviceId);
            if (currentMode != OperationMode.Idle)
            {
                ExecuteModeSwitch(deviceId, currentMode, OperationMode.Idle, "System", 
                    new Dictionary<string, object> { ["Reason"] = reason });
            }
        }
    }

    /// <summary>
    /// 处理异常响应 - 自动切换模式
    /// </summary>
    private void OnAbnormalResponseTriggered(AbnormalCondition condition, ResponsePolicy policy)
    {
        // 根据策略自动切换模式
        foreach (var deviceId in _activeModes.Keys.ToList())
        {
            switch (policy)
            {
                case ResponsePolicy.EmergencyStop:
                case ResponsePolicy.LockDevice:
                    ForceIdle(deviceId, $"异常响应: {condition} -> {policy}");
                    break;
                case ResponsePolicy.StopOperation:
                    var currentMode = GetCurrentMode(deviceId);
                    if (currentMode == OperationMode.Program || currentMode == OperationMode.Curve)
                    {
                        RequestModeSwitch(deviceId, OperationMode.Manual, "System", 
                            new Dictionary<string, object> { ["Reason"] = $"异常: {condition}" });
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// 获取模式历史
    /// </summary>
    public IEnumerable<ModeContext> GetModeHistory(string deviceId, TimeSpan period)
    {
        lock (_lock)
        {
            var cutoff = DateTime.Now - period;
            return _modeHistory.Values
                .Where(m => m.DeviceId == deviceId && m.ActivatedAt > cutoff)
                .OrderByDescending(m => m.ActivatedAt);
        }
    }

    /// <summary>
    /// 检查是否处于特定模式
    /// </summary>
    public bool IsInMode(string deviceId, OperationMode mode)
    {
        return GetCurrentMode(deviceId) == mode;
    }

    /// <summary>
    /// 检查是否处于运行模式
    /// </summary>
    public bool IsInRunningMode(string deviceId)
    {
        var mode = GetCurrentMode(deviceId);
        return mode == OperationMode.Manual || 
               mode == OperationMode.Program || 
               mode == OperationMode.Curve;
    }

    private void RaiseLifecycleEvent(string deviceId, OperationMode mode, ModeLifecyclePhase phase, string message)
    {
        ModeLifecycleChanged?.Invoke(this, new ModeLifecycleEventArgs
        {
            DeviceId = deviceId,
            Mode = mode,
            Phase = phase,
            Timestamp = DateTime.Now,
            Message = message
        });
    }

    private void LogModeSwitch(string deviceId, OperationMode previousMode, OperationMode newMode, string? requestedBy)
    {
        _dataLogger?.EnqueueData(new ModbusDeviceData
        {
            DeviceId = $"MODE_{deviceId}",
            Timestamp = DateTime.Now,
            PV = (int)previousMode,
            SV = (int)newMode,
            RunState = RunState.Stopped,
            CurrentStep = 0,
            IsConnected = true
        });
    }

    /// <summary>
    /// 获取模式描述
    /// </summary>
    public static string GetModeDescription(OperationMode mode)
    {
        return mode switch
        {
            OperationMode.Idle => "空闲",
            OperationMode.Manual => "手动",
            OperationMode.Program => "程序",
            OperationMode.Curve => "曲线",
            OperationMode.Recovery => "恢复",
            _ => "未知"
        };
    }

    public void Dispose()
    {
        _isDisposed = true;
        _activeModes.Clear();
        _modeHistory.Clear();
    }
}
