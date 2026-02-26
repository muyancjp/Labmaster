using System.Collections.Concurrent;

namespace Labmaster.Services;

/// <summary>
/// 可靠性监控状态
/// </summary>
public enum ReliabilityState
{
    Normal,         // 正常
    Degraded,       // 降级运行
    Locked,         // 锁定状态
    Recovering      // 恢复中
}

/// <summary>
/// 异常事件类型
/// </summary>
public enum AnomalyType
{
    CommunicationTimeout,   // 通讯超时
    DataOutOfRange,         // 数据超限
    DataFrozen,             // 数据冻结
    DataSpike,              // 数据跳变
    AlarmStorm,             // 报警风暴
    CommunicationError,     // 通讯错误
    ConnectionLost          // 连接断开
}

/// <summary>
/// 异常事件记录
/// </summary>
public class AnomalyEvent
{
    public long Id { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public AnomalyType Type { get; set; }
    public string Description { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public double? DataValue { get; set; }
    public bool IsRecovered { get; set; }
    public DateTime? RecoveryTime { get; set; }
}

/// <summary>
/// 可靠性配置
/// </summary>
public class ReliabilityConfig
{
    // 断线检测
    public TimeSpan CommunicationTimeout { get; set; } = TimeSpan.FromSeconds(5);
    
    // 数据过滤
    public double MaxValidTemperature { get; set; } = 500.0;
    public double MinValidTemperature { get; set; } = -100.0;
    public double MaxDataChangeRate { get; set; } = 50.0; // 每秒最大变化
    public int DataFrozenThreshold { get; set; } = 10; // 连续相同值次数
    
    // 报警风暴保护
    public int MaxAlarmsPerMinute { get; set; } = 10;
    public TimeSpan AlarmStormWindow { get; set; } = TimeSpan.FromMinutes(1);
    public TimeSpan AlarmSuppressionDuration { get; set; } = TimeSpan.FromMinutes(5);
    
    // 通信异常锁定
    public int MaxCommunicationErrors { get; set; } = 10;
    public TimeSpan ErrorCounterWindow { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan LockDuration { get; set; } = TimeSpan.FromMinutes(10);
}

/// <summary>
/// 可靠性服务 - 监控系统异常并提供保护机制
/// </summary>
public class ReliabilityService : IDisposable
{
    private readonly ReliabilityConfig _config;
    private readonly DataLoggerService? _dataLogger;
    private readonly ConcurrentQueue<AnomalyEvent> _anomalyQueue;
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _alarmHistory;
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _errorHistory;
    private readonly ConcurrentDictionary<string, double> _lastValidValues;
    private readonly ConcurrentDictionary<string, int> _frozenDataCounters;
    private readonly ConcurrentDictionary<string, DateTime> _lastDataTimestamps;
    private readonly object _stateLock = new();
    private ReliabilityState _currentState = ReliabilityState.Normal;
    private DateTime? _lockExpiryTime;
    private DateTime? _alarmSuppressionExpiry;
    private bool _isDisposed = false;

    public event Action<AnomalyEvent>? AnomalyDetected;
    public event Action<ReliabilityState>? StateChanged;
    public event Action<string>? ErrorOccurred;
    public event Action? AlarmStormDetected;
    public event Action? RecoveredFromLock;

    public ReliabilityState CurrentState 
    { 
        get 
        { 
            lock (_stateLock) return _currentState; 
        } 
    }

    public bool IsAlarmSuppressed 
    { 
        get 
        { 
            return _alarmSuppressionExpiry.HasValue && DateTime.Now < _alarmSuppressionExpiry.Value;
        } 
    }

    public ReliabilityService(ReliabilityConfig config, DataLoggerService? dataLogger = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _dataLogger = dataLogger;
        _anomalyQueue = new ConcurrentQueue<AnomalyEvent>();
        _alarmHistory = new ConcurrentDictionary<string, Queue<DateTime>>();
        _errorHistory = new ConcurrentDictionary<string, Queue<DateTime>>();
        _lastValidValues = new ConcurrentDictionary<string, double>();
        _frozenDataCounters = new ConcurrentDictionary<string, int>();
        _lastDataTimestamps = new ConcurrentDictionary<string, DateTime>();
    }

    /// <summary>
    /// 验证数据有效性
    /// </summary>
    public bool ValidateData(string deviceId, ModbusDeviceData data, out string? rejectionReason)
    {
        rejectionReason = null;

        if (_isDisposed)
        {
            rejectionReason = "服务已释放";
            return false;
        }

        // 检查锁定状态
        if (IsLocked())
        {
            rejectionReason = "系统处于锁定状态";
            return false;
        }

        // 检查数据范围
        if (data.PV < _config.MinValidTemperature || data.PV > _config.MaxValidTemperature)
        {
            rejectionReason = $"PV值 {data.PV} 超出有效范围 [{_config.MinValidTemperature}, {_config.MaxValidTemperature}]";
            RecordAnomaly(deviceId, AnomalyType.DataOutOfRange, rejectionReason, data.PV);
            return false;
        }

        // 检查数据跳变
        if (_lastValidValues.TryGetValue(deviceId, out var lastValue))
        {
            var timeDiff = DateTime.Now - _lastDataTimestamps.GetValueOrDefault(deviceId);
            if (timeDiff.TotalSeconds > 0)
            {
                var changeRate = Math.Abs(data.PV - lastValue) / timeDiff.TotalSeconds;
                if (changeRate > _config.MaxDataChangeRate)
                {
                    rejectionReason = $"PV变化率 {changeRate:F2}°C/s 超过限制 {_config.MaxDataChangeRate}°C/s";
                    RecordAnomaly(deviceId, AnomalyType.DataSpike, rejectionReason, data.PV);
                    return false;
                }
            }
        }

        // 检查数据冻结
        if (Math.Abs(data.PV - _lastValidValues.GetValueOrDefault(deviceId)) < 0.01)
        {
            var counter = _frozenDataCounters.AddOrUpdate(deviceId, 1, (k, v) => v + 1);
            if (counter >= _config.DataFrozenThreshold)
            {
                rejectionReason = $"PV数据冻结，连续 {counter} 次相同值";
                RecordAnomaly(deviceId, AnomalyType.DataFrozen, rejectionReason, data.PV);
                return false;
            }
        }
        else
        {
            _frozenDataCounters[deviceId] = 0;
        }

        // 更新有效值
        _lastValidValues[deviceId] = data.PV;
        _lastDataTimestamps[deviceId] = DateTime.Now;

        return true;
    }

    /// <summary>
    /// 检查通讯超时（断线检测）
    /// </summary>
    public bool CheckCommunicationTimeout(string deviceId)
    {
        if (_isDisposed) return false;

        if (!_lastDataTimestamps.TryGetValue(deviceId, out var lastTimestamp))
        {
            return false;
        }

        var elapsed = DateTime.Now - lastTimestamp;
        if (elapsed > _config.CommunicationTimeout)
        {
            var description = $"通讯超时: 最后数据 {elapsed.TotalSeconds:F0} 秒前";
            RecordAnomaly(deviceId, AnomalyType.CommunicationTimeout, description);
            
            // 检查是否需要进入锁定
            CheckAndEnterLock(deviceId);
            
            return true;
        }

        return false;
    }

    /// <summary>
    /// 记录通讯错误
    /// </summary>
    public void RecordCommunicationError(string deviceId, string errorMessage)
    {
        if (_isDisposed) return;

        RecordAnomaly(deviceId, AnomalyType.CommunicationError, errorMessage);

        // 添加到错误历史
        var errors = _errorHistory.GetOrAdd(deviceId, new Queue<DateTime>());
        lock (errors)
        {
            errors.Enqueue(DateTime.Now);
            // 清理过期错误
            while (errors.Count > 0 && DateTime.Now - errors.Peek() > _config.ErrorCounterWindow)
            {
                errors.Dequeue();
            }

            // 检查是否超过最大错误次数
            if (errors.Count >= _config.MaxCommunicationErrors)
            {
                EnterLockState();
            }
        }
    }

    /// <summary>
    /// 检查报警风暴
    /// </summary>
    public bool CheckAlarmStorm(string deviceId)
    {
        if (_isDisposed) return false;

        var alarms = _alarmHistory.GetOrAdd(deviceId, new Queue<DateTime>());
        lock (alarms)
        {
            alarms.Enqueue(DateTime.Now);
            
            // 清理过期报警记录
            while (alarms.Count > 0 && DateTime.Now - alarms.Peek() > _config.AlarmStormWindow)
            {
                alarms.Dequeue();
            }

            // 检查是否超过阈值
            if (alarms.Count >= _config.MaxAlarmsPerMinute)
            {
                if (!IsAlarmSuppressed)
                {
                    _alarmSuppressionExpiry = DateTime.Now + _config.AlarmSuppressionDuration;
                    RecordAnomaly(deviceId, AnomalyType.AlarmStorm, 
                        $"报警风暴: {alarms.Count} 次报警在 {_config.AlarmStormWindow.TotalMinutes} 分钟内");
                    AlarmStormDetected?.Invoke();
                }
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 记录连接断开
    /// </summary>
    public void RecordConnectionLost(string deviceId)
    {
        if (_isDisposed) return;

        RecordAnomaly(deviceId, AnomalyType.ConnectionLost, "设备连接断开");
        CheckAndEnterLock(deviceId);
    }

    /// <summary>
    /// 记录连接恢复
    /// </summary>
    public void RecordConnectionRestored(string deviceId)
    {
        if (_isDisposed) return;

        // 重置计数器
        _frozenDataCounters[deviceId] = 0;
        _errorHistory.TryRemove(deviceId, out _);
        
        // 尝试退出锁定
        TryExitLockState();
    }

    /// <summary>
    /// 尝试从锁定状态恢复
    /// </summary>
    public bool TryRecover()
    {
        lock (_stateLock)
        {
            if (_currentState == ReliabilityState.Locked)
            {
                if (_lockExpiryTime.HasValue && DateTime.Now >= _lockExpiryTime.Value)
                {
                    _currentState = ReliabilityState.Recovering;
                    _lockExpiryTime = null;
                    StateChanged?.Invoke(_currentState);
                    RecoveredFromLock?.Invoke();
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// 强制重置所有状态
    /// </summary>
    public void ForceReset()
    {
        lock (_stateLock)
        {
            _currentState = ReliabilityState.Normal;
            _lockExpiryTime = null;
            _alarmSuppressionExpiry = null;
            _errorHistory.Clear();
            _frozenDataCounters.Clear();
            StateChanged?.Invoke(_currentState);
        }
    }

    private void RecordAnomaly(string deviceId, AnomalyType type, string description, double? dataValue = null)
    {
        var anomaly = new AnomalyEvent
        {
            DeviceId = deviceId,
            Type = type,
            Description = description,
            Timestamp = DateTime.Now,
            DataValue = dataValue
        };

        _anomalyQueue.Enqueue(anomaly);
        AnomalyDetected?.Invoke(anomaly);

        // 记录到数据库
        _dataLogger?.EnqueueData(new ModbusDeviceData
        {
            DeviceId = $"ANOMALY_{deviceId}",
            Timestamp = DateTime.Now,
            PV = dataValue ?? 0,
            SV = (int)type,
            RunState = RunState.Error,
            CurrentStep = 0,
            IsConnected = false
        });
    }

    private void CheckAndEnterLock(string deviceId)
    {
        // 连续多次超时或错误则进入锁定
        var errors = _errorHistory.GetOrAdd(deviceId, new Queue<DateTime>());
        lock (errors)
        {
            if (errors.Count >= _config.MaxCommunicationErrors / 2)
            {
                EnterLockState();
            }
        }
    }

    private void EnterLockState()
    {
        lock (_stateLock)
        {
            if (_currentState != ReliabilityState.Locked)
            {
                _currentState = ReliabilityState.Locked;
                _lockExpiryTime = DateTime.Now + _config.LockDuration;
                StateChanged?.Invoke(_currentState);
                ErrorOccurred?.Invoke($"系统进入锁定状态，将持续 {_config.LockDuration.TotalMinutes} 分钟");
            }
        }
    }

    private void TryExitLockState()
    {
        lock (_stateLock)
        {
            if (_currentState == ReliabilityState.Locked && 
                _lockExpiryTime.HasValue && 
                DateTime.Now >= _lockExpiryTime.Value)
            {
                _currentState = ReliabilityState.Recovering;
                _lockExpiryTime = null;
                StateChanged?.Invoke(_currentState);
                RecoveredFromLock?.Invoke();
            }
        }
    }

    private bool IsLocked()
    {
        lock (_stateLock)
        {
            if (_currentState == ReliabilityState.Locked)
            {
                // 检查锁定是否过期
                if (_lockExpiryTime.HasValue && DateTime.Now >= _lockExpiryTime.Value)
                {
                    _currentState = ReliabilityState.Recovering;
                    _lockExpiryTime = null;
                    StateChanged?.Invoke(_currentState);
                    RecoveredFromLock?.Invoke();
                    return false;
                }
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 获取异常统计信息
    /// </summary>
    public Dictionary<AnomalyType, int> GetAnomalyStatistics(string deviceId, TimeSpan period)
    {
        var stats = new Dictionary<AnomalyType, int>();
        var cutoff = DateTime.Now - period;

        // 从队列中统计（简化实现）
        foreach (var type in Enum.GetValues<AnomalyType>())
        {
            stats[type] = 0;
        }

        return stats;
    }

    public void Dispose()
    {
        _isDisposed = true;
        _anomalyQueue.Clear();
        _alarmHistory.Clear();
        _errorHistory.Clear();
        _lastValidValues.Clear();
        _frozenDataCounters.Clear();
        _lastDataTimestamps.Clear();
    }
}
