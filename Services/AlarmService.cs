using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;

namespace Labmaster.Services;

public enum AlarmSeverity
{
    Info,       // 信息
    Warning,    // 警告
    Critical    // 严重
}

public enum AlarmStatus
{
    Active,         // 激活中
    Cleared,        // 已清除
    Acknowledged    // 已确认
}

public class ProtocolAlarmRecord
{
    public long Id { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public AlarmCode AlarmCode { get; set; }
    public string Description { get; set; } = string.Empty;
    public AlarmSeverity Severity { get; set; }
    public AlarmStatus Status { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public DateTime? AckTime { get; set; }
    public string? AckBy { get; set; }
    public ushort RawAlarmValue { get; set; }
}

public class AlarmConfig
{
    public string DatabasePath { get; set; } = "temperature_data.db";
    public bool AutoAcknowledgeOnClear { get; set; } = false;
}

public class AlarmService : IDisposable
{
    private readonly AlarmConfig _config;
    private readonly ConcurrentDictionary<string, ProtocolAlarmRecord> _activeAlarms;
    private readonly ConcurrentQueue<ProtocolAlarmRecord> _alarmQueue;
    private readonly CancellationTokenSource _cts;
    private readonly Task _processTask;
    private readonly object _dbLock = new();
    private SqliteConnection? _connection;
    private bool _isInitialized = false;
    private bool _isDisposed = false;

    public event Action<ProtocolAlarmRecord>? AlarmTriggered;
    public event Action<ProtocolAlarmRecord>? AlarmCleared;
    public event Action<ProtocolAlarmRecord>? AlarmAcknowledged;
    public event Action<string>? ErrorOccurred;

    public bool IsInitialized => _isInitialized;
    public int ActiveAlarmCount => _activeAlarms.Count;
    public IEnumerable<ProtocolAlarmRecord> ActiveAlarms => _activeAlarms.Values;

    public AlarmService(AlarmConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _activeAlarms = new ConcurrentDictionary<string, ProtocolAlarmRecord>();
        _alarmQueue = new ConcurrentQueue<ProtocolAlarmRecord>();
        _cts = new CancellationTokenSource();
        _processTask = Task.Run(() => ProcessAlarmQueueAsync(_cts.Token));
    }

    public void Initialize()
    {
        if (_isInitialized || _isDisposed) return;

        try
        {
            InitializeDatabase();
            _isInitialized = true;
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke($"初始化报警数据库失败: {ex.Message}");
            throw;
        }
    }

    private void InitializeDatabase()
    {
        lock (_dbLock)
        {
            _connection?.Close();
            _connection = new SqliteConnection($"Data Source={_config.DatabasePath}");
            _connection.Open();

            using var command = _connection.CreateCommand();
            command.CommandText = @"
                CREATE TABLE IF NOT EXISTS ProtocolAlarms (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    DeviceId TEXT NOT NULL,
                    AlarmCode INTEGER NOT NULL,
                    Description TEXT NOT NULL,
                    Severity INTEGER NOT NULL,
                    Status INTEGER NOT NULL,
                    StartTime TEXT NOT NULL,
                    EndTime TEXT,
                    AckTime TEXT,
                    AckBy TEXT,
                    RawAlarmValue INTEGER NOT NULL
                );

                CREATE INDEX IF NOT EXISTS IX_ProtocolAlarms_DeviceId ON ProtocolAlarms(DeviceId);
                CREATE INDEX IF NOT EXISTS IX_ProtocolAlarms_Status ON ProtocolAlarms(Status);
                CREATE INDEX IF NOT EXISTS IX_ProtocolAlarms_StartTime ON ProtocolAlarms(StartTime);
                CREATE INDEX IF NOT EXISTS IX_ProtocolAlarms_DeviceId_Status ON ProtocolAlarms(DeviceId, Status);
                CREATE INDEX IF NOT EXISTS IX_ProtocolAlarms_AlarmCode ON ProtocolAlarms(AlarmCode);
            ";
            command.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// 处理从设备读取的报警状态寄存器
    /// </summary>
    public void ProcessAlarmStatus(string deviceId, ushort alarmStatusValue)
    {
        if (!_isInitialized || _isDisposed) return;

        var currentAlarms = RegisterMap.ParseAlarmStatus(alarmStatusValue);

        // 检查新激活的报警
        foreach (var alarmCode in currentAlarms)
        {
            if (alarmCode == AlarmCode.None) continue;

            var key = $"{deviceId}_{alarmCode}";
            if (!_activeAlarms.ContainsKey(key))
            {
                // 新报警触发
                var alarm = new ProtocolAlarmRecord
                {
                    DeviceId = deviceId,
                    AlarmCode = alarmCode,
                    Description = RegisterMap.GetAlarmDescription(alarmCode),
                    Severity = RegisterMap.GetAlarmSeverity(alarmCode),
                    Status = AlarmStatus.Active,
                    StartTime = DateTime.Now,
                    RawAlarmValue = alarmStatusValue
                };

                if (_activeAlarms.TryAdd(key, alarm))
                {
                    _alarmQueue.Enqueue(alarm);
                    AlarmTriggered?.Invoke(alarm);
                }
            }
        }

        // 检查已清除的报警
        var keysToRemove = _activeAlarms
            .Where(kv => kv.Key.StartsWith($"{deviceId}_") && 
                        !currentAlarms.Contains(kv.Value.AlarmCode))
            .Select(kv => kv.Key)
            .ToList();

        foreach (var key in keysToRemove)
        {
            if (_activeAlarms.TryRemove(key, out var alarm))
            {
                alarm.Status = AlarmStatus.Cleared;
                alarm.EndTime = DateTime.Now;

                if (_config.AutoAcknowledgeOnClear)
                {
                    alarm.Status = AlarmStatus.Acknowledged;
                    alarm.AckTime = DateTime.Now;
                    alarm.AckBy = "System";
                }

                _alarmQueue.Enqueue(alarm);
                AlarmCleared?.Invoke(alarm);
            }
        }
    }

    /// <summary>
    /// 确认单个报警
    /// </summary>
    public bool AcknowledgeAlarm(long alarmId, string acknowledgedBy)
    {
        if (!_isInitialized || _isDisposed) return false;

        lock (_dbLock)
        {
            if (_connection == null) return false;

            try
            {
                using var command = _connection.CreateCommand();
                command.CommandText = @"
                    UPDATE ProtocolAlarms 
                    SET Status = @Status, AckTime = @AckTime, AckBy = @AckBy
                    WHERE Id = @Id AND Status = @ActiveStatus
                ";
                command.Parameters.AddWithValue("@Status", (int)AlarmStatus.Acknowledged);
                command.Parameters.AddWithValue("@AckTime", DateTime.Now.ToString("O"));
                command.Parameters.AddWithValue("@AckBy", acknowledgedBy);
                command.Parameters.AddWithValue("@Id", alarmId);
                command.Parameters.AddWithValue("@ActiveStatus", (int)AlarmStatus.Active);

                var rowsAffected = command.ExecuteNonQuery();

                if (rowsAffected > 0)
                {
                    // 更新内存中的报警状态
                    var alarm = _activeAlarms.Values.FirstOrDefault(a => a.Id == alarmId);
                    if (alarm != null)
                    {
                        alarm.Status = AlarmStatus.Acknowledged;
                        alarm.AckTime = DateTime.Now;
                        alarm.AckBy = acknowledgedBy;
                        AlarmAcknowledged?.Invoke(alarm);
                    }
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"确认报警失败: {ex.Message}");
                return false;
            }
        }
    }

    /// <summary>
    /// 确认设备的所有报警
    /// </summary>
    public bool AcknowledgeAllAlarms(string deviceId, string acknowledgedBy)
    {
        if (!_isInitialized || _isDisposed) return false;

        lock (_dbLock)
        {
            if (_connection == null) return false;

            try
            {
                using var command = _connection.CreateCommand();
                command.CommandText = @"
                    UPDATE ProtocolAlarms 
                    SET Status = @Status, AckTime = @AckTime, AckBy = @AckBy
                    WHERE DeviceId = @DeviceId AND Status = @ActiveStatus
                ";
                command.Parameters.AddWithValue("@Status", (int)AlarmStatus.Acknowledged);
                command.Parameters.AddWithValue("@AckTime", DateTime.Now.ToString("O"));
                command.Parameters.AddWithValue("@AckBy", acknowledgedBy);
                command.Parameters.AddWithValue("@DeviceId", deviceId);
                command.Parameters.AddWithValue("@ActiveStatus", (int)AlarmStatus.Active);

                var rowsAffected = command.ExecuteNonQuery();

                // 更新内存状态
                foreach (var alarm in _activeAlarms.Values.Where(a => a.DeviceId == deviceId))
                {
                    alarm.Status = AlarmStatus.Acknowledged;
                    alarm.AckTime = DateTime.Now;
                    alarm.AckBy = acknowledgedBy;
                    AlarmAcknowledged?.Invoke(alarm);
                }

                return rowsAffected > 0;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"批量确认报警失败: {ex.Message}");
                return false;
            }
        }
    }

    /// <summary>
    /// 检查是否有严重级别的活动报警
    /// </summary>
    public bool HasCriticalAlarm(string deviceId)
    {
        return _activeAlarms.Values.Any(a => 
            a.DeviceId == deviceId && 
            a.Severity == AlarmSeverity.Critical && 
            a.Status == AlarmStatus.Active);
    }

    /// <summary>
    /// 检查是否有任何活动报警
    /// </summary>
    public bool HasActiveAlarm(string deviceId)
    {
        return _activeAlarms.Values.Any(a => 
            a.DeviceId == deviceId && 
            a.Status == AlarmStatus.Active);
    }

    private async Task ProcessAlarmQueueAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && !_isDisposed)
        {
            try
            {
                await Task.Delay(100, cancellationToken);
                await FlushAlarmQueueAsync();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"处理报警队列失败: {ex.Message}");
            }
        }
    }

    private async Task FlushAlarmQueueAsync()
    {
        if (_alarmQueue.IsEmpty || !_isInitialized) return;

        var batch = new List<ProtocolAlarmRecord>();
        while (_alarmQueue.TryDequeue(out var alarm))
        {
            batch.Add(alarm);
        }

        if (batch.Count == 0) return;

        await Task.Run(() => WriteAlarmsToDatabase(batch));
    }

    private void WriteAlarmsToDatabase(List<ProtocolAlarmRecord> alarms)
    {
        lock (_dbLock)
        {
            if (_connection == null) return;

            using var transaction = _connection.BeginTransaction();
            try
            {
                foreach (var alarm in alarms)
                {
                    using var command = _connection.CreateCommand();
                    
                    if (alarm.Id == 0)
                    {
                        // 新报警 - 插入
                        command.CommandText = @"
                            INSERT INTO ProtocolAlarms 
                            (DeviceId, AlarmCode, Description, Severity, Status, StartTime, RawAlarmValue)
                            VALUES 
                            (@DeviceId, @AlarmCode, @Description, @Severity, @Status, @StartTime, @RawAlarmValue);
                            SELECT last_insert_rowid();
                        ";
                        command.Parameters.AddWithValue("@DeviceId", alarm.DeviceId);
                        command.Parameters.AddWithValue("@AlarmCode", (int)alarm.AlarmCode);
                        command.Parameters.AddWithValue("@Description", alarm.Description);
                        command.Parameters.AddWithValue("@Severity", (int)alarm.Severity);
                        command.Parameters.AddWithValue("@Status", (int)alarm.Status);
                        command.Parameters.AddWithValue("@StartTime", alarm.StartTime.ToString("O"));
                        command.Parameters.AddWithValue("@RawAlarmValue", alarm.RawAlarmValue);

                        alarm.Id = (long)(command.ExecuteScalar() ?? 0L);
                    }
                    else
                    {
                        // 更新现有报警
                        command.CommandText = @"
                            UPDATE ProtocolAlarms 
                            SET Status = @Status, EndTime = @EndTime, AckTime = @AckTime, AckBy = @AckBy
                            WHERE Id = @Id
                        ";
                        command.Parameters.AddWithValue("@Status", (int)alarm.Status);
                        command.Parameters.AddWithValue("@EndTime", alarm.EndTime?.ToString("O") ?? (object)DBNull.Value);
                        command.Parameters.AddWithValue("@AckTime", alarm.AckTime?.ToString("O") ?? (object)DBNull.Value);
                        command.Parameters.AddWithValue("@AckBy", alarm.AckBy ?? (object)DBNull.Value);
                        command.Parameters.AddWithValue("@Id", alarm.Id);

                        command.ExecuteNonQuery();
                    }
                }

                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }
    }

    /// <summary>
    /// 获取报警历史记录
    /// </summary>
    public List<ProtocolAlarmRecord> GetAlarmHistory(string deviceId, DateTime startTime, DateTime endTime, int maxCount = 1000)
    {
        if (!_isInitialized) return new List<ProtocolAlarmRecord>();

        lock (_dbLock)
        {
            if (_connection == null) return new List<ProtocolAlarmRecord>();

            var result = new List<ProtocolAlarmRecord>();

            using var command = _connection.CreateCommand();
            command.CommandText = @"
                SELECT Id, DeviceId, AlarmCode, Description, Severity, Status, StartTime, EndTime, AckTime, AckBy, RawAlarmValue
                FROM ProtocolAlarms
                WHERE DeviceId = @DeviceId 
                AND StartTime >= @StartTime 
                AND StartTime <= @EndTime
                ORDER BY StartTime DESC
                LIMIT @MaxCount
            ";

            command.Parameters.AddWithValue("@DeviceId", deviceId);
            command.Parameters.AddWithValue("@StartTime", startTime.ToString("O"));
            command.Parameters.AddWithValue("@EndTime", endTime.ToString("O"));
            command.Parameters.AddWithValue("@MaxCount", maxCount);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new ProtocolAlarmRecord
                {
                    Id = reader.GetInt64(0),
                    DeviceId = reader.GetString(1),
                    AlarmCode = (AlarmCode)reader.GetInt32(2),
                    Description = reader.GetString(3),
                    Severity = (AlarmSeverity)reader.GetInt32(4),
                    Status = (AlarmStatus)reader.GetInt32(5),
                    StartTime = DateTime.Parse(reader.GetString(6)),
                    EndTime = reader.IsDBNull(7) ? null : DateTime.Parse(reader.GetString(7)),
                    AckTime = reader.IsDBNull(8) ? null : DateTime.Parse(reader.GetString(8)),
                    AckBy = reader.IsDBNull(9) ? null : reader.GetString(9),
                    RawAlarmValue = (ushort)reader.GetInt32(10)
                });
            }

            return result;
        }
    }

    /// <summary>
    /// 获取活动报警列表
    /// </summary>
    public List<ProtocolAlarmRecord> GetActiveAlarms(string deviceId)
    {
        if (!_isInitialized) return new List<ProtocolAlarmRecord>();

        lock (_dbLock)
        {
            if (_connection == null) return new List<ProtocolAlarmRecord>();

            var result = new List<ProtocolAlarmRecord>();

            using var command = _connection.CreateCommand();
            command.CommandText = @"
                SELECT Id, DeviceId, AlarmCode, Description, Severity, Status, StartTime, EndTime, AckTime, AckBy, RawAlarmValue
                FROM ProtocolAlarms
                WHERE DeviceId = @DeviceId AND Status = @Status
                ORDER BY StartTime DESC
            ";

            command.Parameters.AddWithValue("@DeviceId", deviceId);
            command.Parameters.AddWithValue("@Status", (int)AlarmStatus.Active);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new ProtocolAlarmRecord
                {
                    Id = reader.GetInt64(0),
                    DeviceId = reader.GetString(1),
                    AlarmCode = (AlarmCode)reader.GetInt32(2),
                    Description = reader.GetString(3),
                    Severity = (AlarmSeverity)reader.GetInt32(4),
                    Status = (AlarmStatus)reader.GetInt32(5),
                    StartTime = DateTime.Parse(reader.GetString(6)),
                    EndTime = reader.IsDBNull(7) ? null : DateTime.Parse(reader.GetString(7)),
                    AckTime = reader.IsDBNull(8) ? null : DateTime.Parse(reader.GetString(8)),
                    AckBy = reader.IsDBNull(9) ? null : reader.GetString(9),
                    RawAlarmValue = (ushort)reader.GetInt32(10)
                });
            }

            return result;
        }
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        _cts.Cancel();
        try
        {
            _processTask.Wait(TimeSpan.FromSeconds(5));
        }
        catch { }
        _cts.Dispose();

        // 强制刷新剩余报警
        FlushAlarmQueueAsync().Wait(TimeSpan.FromSeconds(5));

        lock (_dbLock)
        {
            _connection?.Close();
            _connection?.Dispose();
        }
    }
}
