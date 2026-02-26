namespace Labmaster.Services;

/// <summary>
/// 异常条件枚举 - 定义系统可能遇到的各种异常状态
/// </summary>
public enum AbnormalCondition
{
    // 通讯类异常
    CommunicationTimeout,       // 通讯超时
    CommunicationError,         // 通讯错误
    ConnectionLost,             // 连接断开
    
    // 数据类异常
    DataOutOfRange,             // 数据超出范围
    DataSpike,                  // 数据跳变
    DataFrozen,                 // 数据冻结
    SensorFault,                // 传感器故障
    
    // 设备类异常
    DeviceOverTemperature,      // 设备超温
    DeviceUnderTemperature,     // 设备欠温
    HeaterFault,                // 加热器故障
    PowerFault,                 // 电源故障
    EmergencyStopActivated,     // 急停触发
    
    // 运行类异常
    RampRateExceeded,           // 升温速率超限
    StepTimeout,                // 步超时
    SystemError,                // 系统错误
    
    // 报警类异常
    CriticalAlarmActive,        // 严重报警激活
    AlarmStormDetected          // 报警风暴
}

/// <summary>
/// 响应策略枚举 - 定义系统对异常的响应方式
/// </summary>
public enum ResponsePolicy
{
    Ignore,                     // 忽略 - 仅记录日志
    LogOnly,                    // 仅记录 - 不采取任何动作
    Warning,                    // 警告 - 提示操作员
    DegradeOperation,           // 降级运行 - 降低功率或速率
    PauseOperation,             // 暂停运行 - 保持当前状态
    StopOperation,              // 停止运行 - 安全停止
    EmergencyStop,              // 紧急停止 - 立即停止所有输出
    LockDevice,                 // 锁定设备 - 禁止所有操作
    RequireAcknowledgment       // 需要确认 - 等待操作员确认
}

/// <summary>
/// 响应动作定义
/// </summary>
public class ResponseAction
{
    public ResponsePolicy Policy { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool AffectsInterlock { get; set; }
    public bool AffectsStateMachine { get; set; }
    public bool RequiresAutoStop { get; set; }
    public bool RequiresAcknowledgment { get; set; }
    public TimeSpan? AutoRecoveryDelay { get; set; }
}

/// <summary>
/// 异常响应记录
/// </summary>
public class AbnormalResponseRecord
{
    public long Id { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public AbnormalCondition Condition { get; set; }
    public ResponsePolicy AppliedPolicy { get; set; }
    public DateTime TriggerTime { get; set; }
    public DateTime? RecoveryTime { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsAcknowledged { get; set; }
    public string? AcknowledgedBy { get; set; }
    public DateTime? AcknowledgedTime { get; set; }
}

/// <summary>
/// 异常响应配置
/// </summary>
public class AbnormalResponseConfig
{
    public string DatabasePath { get; set; } = "temperature_data.db";
    public Dictionary<AbnormalCondition, ResponsePolicy> PolicyMappings { get; set; } = new()
    {
        // 通讯类 - 逐步升级
        [AbnormalCondition.CommunicationTimeout] = ResponsePolicy.Warning,
        [AbnormalCondition.CommunicationError] = ResponsePolicy.DegradeOperation,
        [AbnormalCondition.ConnectionLost] = ResponsePolicy.StopOperation,
        
        // 数据类 - 根据严重程度
        [AbnormalCondition.DataOutOfRange] = ResponsePolicy.Warning,
        [AbnormalCondition.DataSpike] = ResponsePolicy.DegradeOperation,
        [AbnormalCondition.DataFrozen] = ResponsePolicy.PauseOperation,
        [AbnormalCondition.SensorFault] = ResponsePolicy.StopOperation,
        
        // 设备类 - 立即停止
        [AbnormalCondition.DeviceOverTemperature] = ResponsePolicy.EmergencyStop,
        [AbnormalCondition.DeviceUnderTemperature] = ResponsePolicy.Warning,
        [AbnormalCondition.HeaterFault] = ResponsePolicy.StopOperation,
        [AbnormalCondition.PowerFault] = ResponsePolicy.EmergencyStop,
        [AbnormalCondition.EmergencyStopActivated] = ResponsePolicy.EmergencyStop,
        
        // 运行类 - 根据类型
        [AbnormalCondition.RampRateExceeded] = ResponsePolicy.DegradeOperation,
        [AbnormalCondition.StepTimeout] = ResponsePolicy.Warning,
        [AbnormalCondition.SystemError] = ResponsePolicy.LockDevice,
        
        // 报警类 - 特殊处理
        [AbnormalCondition.CriticalAlarmActive] = ResponsePolicy.StopOperation,
        [AbnormalCondition.AlarmStormDetected] = ResponsePolicy.RequireAcknowledgment
    };
}

/// <summary>
/// 异常响应服务 - 管理异常到控制策略的映射和执行
/// </summary>
public class AbnormalResponseService : IDisposable
{
    private readonly AbnormalResponseConfig _config;
    private readonly ReliabilityService? _reliabilityService;
    private readonly InterlockService? _interlockService;
    private readonly DataLoggerService? _dataLogger;
    private readonly Dictionary<AbnormalCondition, DateTime> _activeConditions;
    private readonly object _lock = new();
    private bool _isDisposed = false;

    public event Action<AbnormalCondition, ResponsePolicy>? ResponseTriggered;
    public event Action<AbnormalCondition>? ConditionRecovered;
    public event Action<string>? ErrorOccurred;

    public AbnormalResponseService(
        AbnormalResponseConfig config,
        ReliabilityService? reliabilityService = null,
        InterlockService? interlockService = null,
        DataLoggerService? dataLogger = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _reliabilityService = reliabilityService;
        _interlockService = interlockService;
        _dataLogger = dataLogger;
        _activeConditions = new Dictionary<AbnormalCondition, DateTime>();

        // 订阅可靠性服务事件
        if (_reliabilityService != null)
        {
            _reliabilityService.AnomalyDetected += OnAnomalyDetected;
            _reliabilityService.StateChanged += OnReliabilityStateChanged;
        }
    }

    /// <summary>
    /// 处理异常检测事件
    /// </summary>
    private void OnAnomalyDetected(AnomalyEvent anomaly)
    {
        var condition = MapAnomalyToCondition(anomaly.Type);
        if (condition.HasValue)
        {
            ExecuteResponse(anomaly.DeviceId, condition.Value, anomaly.Description);
        }
    }

    /// <summary>
    /// 处理可靠性状态变化
    /// </summary>
    private void OnReliabilityStateChanged(ReliabilityState state)
    {
        switch (state)
        {
            case ReliabilityState.Locked:
                // 锁定状态下触发设备锁定
                ExecuteResponse("SYSTEM", AbnormalCondition.SystemError, "系统进入锁定状态");
                break;
            case ReliabilityState.Recovering:
                // 恢复中可以尝试清除某些条件
                ClearCondition(AbnormalCondition.SystemError);
                break;
        }
    }

    /// <summary>
    /// 将异常类型映射到异常条件
    /// </summary>
    private AbnormalCondition? MapAnomalyToCondition(AnomalyType anomalyType)
    {
        return anomalyType switch
        {
            AnomalyType.CommunicationTimeout => AbnormalCondition.CommunicationTimeout,
            AnomalyType.CommunicationError => AbnormalCondition.CommunicationError,
            AnomalyType.ConnectionLost => AbnormalCondition.ConnectionLost,
            AnomalyType.DataOutOfRange => AbnormalCondition.DataOutOfRange,
            AnomalyType.DataSpike => AbnormalCondition.DataSpike,
            AnomalyType.DataFrozen => AbnormalCondition.DataFrozen,
            AnomalyType.AlarmStorm => AbnormalCondition.AlarmStormDetected,
            _ => null
        };
    }

    /// <summary>
    /// 执行异常响应
    /// </summary>
    public void ExecuteResponse(string deviceId, AbnormalCondition condition, string description)
    {
        if (_isDisposed) return;

        lock (_lock)
        {
            // 检查是否已激活
            if (_activeConditions.ContainsKey(condition))
            {
                return; // 已处理，避免重复
            }

            // 获取响应策略
            if (!_config.PolicyMappings.TryGetValue(condition, out var policy))
            {
                policy = ResponsePolicy.Warning; // 默认策略
            }

            // 记录激活
            _activeConditions[condition] = DateTime.Now;

            // 执行策略
            var action = CreateResponseAction(policy);
            ApplyResponseAction(deviceId, condition, policy, action, description);

            // 记录到数据库
            RecordResponse(deviceId, condition, policy, description);

            // 触发事件
            ResponseTriggered?.Invoke(condition, policy);
        }
    }

    /// <summary>
    /// 创建响应动作
    /// </summary>
    private ResponseAction CreateResponseAction(ResponsePolicy policy)
    {
        return policy switch
        {
            ResponsePolicy.Ignore => new ResponseAction
            {
                Policy = policy,
                Description = "忽略异常",
                AffectsInterlock = false,
                AffectsStateMachine = false,
                RequiresAutoStop = false,
                RequiresAcknowledgment = false
            },
            ResponsePolicy.LogOnly => new ResponseAction
            {
                Policy = policy,
                Description = "仅记录日志",
                AffectsInterlock = false,
                AffectsStateMachine = false,
                RequiresAutoStop = false,
                RequiresAcknowledgment = false
            },
            ResponsePolicy.Warning => new ResponseAction
            {
                Policy = policy,
                Description = "发出警告",
                AffectsInterlock = false,
                AffectsStateMachine = false,
                RequiresAutoStop = false,
                RequiresAcknowledgment = false
            },
            ResponsePolicy.DegradeOperation => new ResponseAction
            {
                Policy = policy,
                Description = "降级运行",
                AffectsInterlock = true,
                AffectsStateMachine = false,
                RequiresAutoStop = false,
                RequiresAcknowledgment = false
            },
            ResponsePolicy.PauseOperation => new ResponseAction
            {
                Policy = policy,
                Description = "暂停运行",
                AffectsInterlock = true,
                AffectsStateMachine = true,
                RequiresAutoStop = true,
                RequiresAcknowledgment = false
            },
            ResponsePolicy.StopOperation => new ResponseAction
            {
                Policy = policy,
                Description = "停止运行",
                AffectsInterlock = true,
                AffectsStateMachine = true,
                RequiresAutoStop = true,
                RequiresAcknowledgment = false
            },
            ResponsePolicy.EmergencyStop => new ResponseAction
            {
                Policy = policy,
                Description = "紧急停止",
                AffectsInterlock = true,
                AffectsStateMachine = true,
                RequiresAutoStop = true,
                RequiresAcknowledgment = true
            },
            ResponsePolicy.LockDevice => new ResponseAction
            {
                Policy = policy,
                Description = "锁定设备",
                AffectsInterlock = true,
                AffectsStateMachine = true,
                RequiresAutoStop = true,
                RequiresAcknowledgment = true
            },
            ResponsePolicy.RequireAcknowledgment => new ResponseAction
            {
                Policy = policy,
                Description = "需要确认",
                AffectsInterlock = true,
                AffectsStateMachine = false,
                RequiresAutoStop = false,
                RequiresAcknowledgment = true
            },
            _ => new ResponseAction { Policy = policy, Description = "未知策略" }
        };
    }

    /// <summary>
    /// 应用响应动作
    /// </summary>
    private void ApplyResponseAction(string deviceId, AbnormalCondition condition, 
        ResponsePolicy policy, ResponseAction action, string description)
    {
        // 影响联锁状态
        if (action.AffectsInterlock && _interlockService != null)
        {
            var interlockState = MapPolicyToInterlockState(policy);
            _interlockService.SetInterlockState(interlockState);
        }

        // 影响设备状态机（通过事件通知）
        if (action.AffectsStateMachine)
        {
            // 状态机影响由调用方处理
        }

        // 记录错误
        ErrorOccurred?.Invoke($"[{policy}] {description}");
    }

    /// <summary>
    /// 将响应策略映射到联锁状态
    /// </summary>
    private InterlockState MapPolicyToInterlockState(ResponsePolicy policy)
    {
        return policy switch
        {
            ResponsePolicy.Warning => InterlockState.Warning,
            ResponsePolicy.DegradeOperation => InterlockState.Warning,
            ResponsePolicy.PauseOperation => InterlockState.Alarm,
            ResponsePolicy.StopOperation => InterlockState.Alarm,
            ResponsePolicy.EmergencyStop => InterlockState.EmergencyStop,
            ResponsePolicy.LockDevice => InterlockState.EmergencyStop,
            ResponsePolicy.RequireAcknowledgment => InterlockState.Alarm,
            _ => InterlockState.Normal
        };
    }

    /// <summary>
    /// 清除异常条件
    /// </summary>
    public void ClearCondition(AbnormalCondition condition)
    {
        lock (_lock)
        {
            if (_activeConditions.Remove(condition))
            {
                ConditionRecovered?.Invoke(condition);
            }
        }
    }

    /// <summary>
    /// 确认异常响应
    /// </summary>
    public bool AcknowledgeResponse(long recordId, string acknowledgedBy)
    {
        // 实际实现需要数据库操作
        return true;
    }

    /// <summary>
    /// 获取当前活跃的异常条件
    /// </summary>
    public IReadOnlyDictionary<AbnormalCondition, DateTime> GetActiveConditions()
    {
        lock (_lock)
        {
            return new Dictionary<AbnormalCondition, DateTime>(_activeConditions);
        }
    }

    /// <summary>
    /// 检查是否有指定条件活跃
    /// </summary>
    public bool IsConditionActive(AbnormalCondition condition)
    {
        lock (_lock)
        {
            return _activeConditions.ContainsKey(condition);
        }
    }

    /// <summary>
    /// 获取最严重的活跃策略
    /// </summary>
    public ResponsePolicy? GetMostSevereActivePolicy()
    {
        lock (_lock)
        {
            if (_activeConditions.Count == 0) return null;

            ResponsePolicy? mostSevere = null;
            foreach (var condition in _activeConditions.Keys)
            {
                if (_config.PolicyMappings.TryGetValue(condition, out var policy))
                {
                    if (mostSevere == null || GetPolicySeverity(policy) > GetPolicySeverity(mostSevere.Value))
                    {
                        mostSevere = policy;
                    }
                }
            }
            return mostSevere;
        }
    }

    /// <summary>
    /// 获取策略严重程度（数值越大越严重）
    /// </summary>
    private int GetPolicySeverity(ResponsePolicy policy)
    {
        return policy switch
        {
            ResponsePolicy.Ignore => 0,
            ResponsePolicy.LogOnly => 1,
            ResponsePolicy.Warning => 2,
            ResponsePolicy.RequireAcknowledgment => 3,
            ResponsePolicy.DegradeOperation => 4,
            ResponsePolicy.PauseOperation => 5,
            ResponsePolicy.StopOperation => 6,
            ResponsePolicy.LockDevice => 7,
            ResponsePolicy.EmergencyStop => 8,
            _ => 0
        };
    }

    /// <summary>
    /// 记录响应到数据库
    /// </summary>
    private void RecordResponse(string deviceId, AbnormalCondition condition, 
        ResponsePolicy policy, string description)
    {
        var record = new AbnormalResponseRecord
        {
            DeviceId = deviceId,
            Condition = condition,
            AppliedPolicy = policy,
            TriggerTime = DateTime.Now,
            Description = description
        };

        // 通过 DataLogger 记录
        _dataLogger?.EnqueueData(new ModbusDeviceData
        {
            DeviceId = $"RESPONSE_{deviceId}",
            Timestamp = DateTime.Now,
            PV = (int)condition,
            SV = (int)policy,
            RunState = RunState.Error,
            CurrentStep = 0,
            IsConnected = false
        });
    }

    /// <summary>
    /// 获取策略描述
    /// </summary>
    public static string GetPolicyDescription(ResponsePolicy policy)
    {
        return policy switch
        {
            ResponsePolicy.Ignore => "忽略",
            ResponsePolicy.LogOnly => "仅记录",
            ResponsePolicy.Warning => "警告",
            ResponsePolicy.DegradeOperation => "降级运行",
            ResponsePolicy.PauseOperation => "暂停运行",
            ResponsePolicy.StopOperation => "停止运行",
            ResponsePolicy.EmergencyStop => "紧急停止",
            ResponsePolicy.LockDevice => "锁定设备",
            ResponsePolicy.RequireAcknowledgment => "需要确认",
            _ => "未知"
        };
    }

    /// <summary>
    /// 获取异常条件描述
    /// </summary>
    public static string GetConditionDescription(AbnormalCondition condition)
    {
        return condition switch
        {
            AbnormalCondition.CommunicationTimeout => "通讯超时",
            AbnormalCondition.CommunicationError => "通讯错误",
            AbnormalCondition.ConnectionLost => "连接断开",
            AbnormalCondition.DataOutOfRange => "数据超限",
            AbnormalCondition.DataSpike => "数据跳变",
            AbnormalCondition.DataFrozen => "数据冻结",
            AbnormalCondition.SensorFault => "传感器故障",
            AbnormalCondition.DeviceOverTemperature => "设备超温",
            AbnormalCondition.DeviceUnderTemperature => "设备欠温",
            AbnormalCondition.HeaterFault => "加热器故障",
            AbnormalCondition.PowerFault => "电源故障",
            AbnormalCondition.EmergencyStopActivated => "急停触发",
            AbnormalCondition.RampRateExceeded => "升温速率超限",
            AbnormalCondition.StepTimeout => "步超时",
            AbnormalCondition.SystemError => "系统错误",
            AbnormalCondition.CriticalAlarmActive => "严重报警激活",
            AbnormalCondition.AlarmStormDetected => "报警风暴",
            _ => "未知异常"
        };
    }

    public void Dispose()
    {
        _isDisposed = true;
        _activeConditions.Clear();
    }
}
