using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Data.Sqlite;
using MicroscopeTempController.Models;
using MicroscopeTempController.Services;

namespace Labmaster.Services;

public class LoggedDataPoint
{
    public long Id { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public double PV { get; set; }
    public double SV { get; set; }
    public int RunState { get; set; }
    public int CurrentStep { get; set; }
    public bool IsConnected { get; set; }
    public long SequenceNumber { get; set; }
}

public class DataLoggerConfig
{
    public string DatabasePath { get; set; } = "temperature_data.db";
    public int BatchSize { get; set; } = 100;
    public int FlushIntervalMs { get; set; } = 1000;
    public int MaxQueueSize { get; set; } = 10000;
    public int QueueOverflowThreshold { get; set; } = 8000;
    public bool AutoCreateDatabase { get; set; } = true;
    public int MaxRetryCount { get; set; } = 3;
    public int RetryDelayMs { get; set; } = 100;
}

public class DatabaseIntegrityReport
{
    public bool IsValid { get; set; }
    public long TotalRecords { get; set; }
    public long OrphanedRecords { get; set; }
    public List<string> MissingIndexes { get; set; } = new();
    public List<string> Errors { get; set; } = new();
    public DateTime CheckTime { get; set; }
}

public class DataLoggerService : IDatabaseService, IDisposable
{
    private readonly DataLoggerConfig _config;
    private readonly ConcurrentQueue<LoggedDataPoint> _dataQueue;
    private readonly CancellationTokenSource _cts;
    private readonly Task _flushTask;
    private readonly object _dbLock = new();
    private SqliteConnection? _connection;
    private bool _isInitialized = false;
    private long _sequenceNumber = 0;
    private bool _isDisposed = false;
    private readonly SemaphoreSlim _flushSemaphore = new(1, 1);

    public event Action<string>? ErrorOccurred;
    public event Action<int>? BatchWritten;
    public event Action<bool>? ConnectionStateChanged;

    public bool IsInitialized => _isInitialized;
    public int QueueCount => _dataQueue.Count;
    public bool IsQueueOverloaded => _dataQueue.Count >= _config.QueueOverflowThreshold;

    public DataLoggerService() : this(new DataLoggerConfig())
    {
    }

    public DataLoggerService(DataLoggerConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _dataQueue = new ConcurrentQueue<LoggedDataPoint>();
        _cts = new CancellationTokenSource();
        _flushTask = Task.Run(() => FlushLoopAsync(_cts.Token));
    }

    public void Initialize()
    {
        if (_isInitialized || _isDisposed) return;

        try
        {
            EnsureDatabaseExists();
            InitializeDatabase();
            VerifyAndRepairIndexes();
            _isInitialized = true;
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke($"初始化数据库失败: {ex.Message}");
            throw;
        }
    }

    private void EnsureDatabaseExists()
    {
        var directory = Path.GetDirectoryName(_config.DatabasePath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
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
                CREATE TABLE IF NOT EXISTS TemperatureData (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    DeviceId TEXT NOT NULL,
                    Timestamp TEXT NOT NULL,
                    PV REAL NOT NULL,
                    SV REAL NOT NULL,
                    RunState INTEGER NOT NULL,
                    CurrentStep INTEGER NOT NULL,
                    IsConnected INTEGER NOT NULL,
                    SequenceNumber INTEGER NOT NULL
                );

                CREATE INDEX IF NOT EXISTS IX_TemperatureData_DeviceId ON TemperatureData(DeviceId);
                CREATE INDEX IF NOT EXISTS IX_TemperatureData_Timestamp ON TemperatureData(Timestamp);
                CREATE INDEX IF NOT EXISTS IX_TemperatureData_DeviceId_Timestamp ON TemperatureData(DeviceId, Timestamp);
                CREATE INDEX IF NOT EXISTS IX_TemperatureData_SequenceNumber ON TemperatureData(SequenceNumber);

                CREATE TABLE IF NOT EXISTS DataMetadata (
                    Key TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS ConnectionLog (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    DeviceId TEXT NOT NULL,
                    Timestamp TEXT NOT NULL,
                    IsConnected INTEGER NOT NULL,
                    DurationSeconds INTEGER
                );

                CREATE INDEX IF NOT EXISTS IX_ConnectionLog_DeviceId ON ConnectionLog(DeviceId);
                CREATE INDEX IF NOT EXISTS IX_ConnectionLog_Timestamp ON ConnectionLog(Timestamp);
            ";
            command.ExecuteNonQuery();

            // 获取当前序列号
            using var seqCommand = _connection.CreateCommand();
            seqCommand.CommandText = "SELECT COALESCE(MAX(SequenceNumber), 0) FROM TemperatureData";
            var result = seqCommand.ExecuteScalar();
            _sequenceNumber = result == DBNull.Value ? 0 : Convert.ToInt64(result);
        }
    }

    private void VerifyAndRepairIndexes()
    {
        lock (_dbLock)
        {
            if (_connection == null) return;

            var requiredIndexes = new[]
            {
                "IX_TemperatureData_DeviceId",
                "IX_TemperatureData_Timestamp",
                "IX_TemperatureData_DeviceId_Timestamp",
                "IX_TemperatureData_SequenceNumber",
                "IX_ConnectionLog_DeviceId",
                "IX_ConnectionLog_Timestamp"
            };

            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index'";
            
            var existingIndexes = new HashSet<string>();
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    existingIndexes.Add(reader.GetString(0));
                }
            }

            foreach (var indexName in requiredIndexes)
            {
                if (!existingIndexes.Contains(indexName))
                {
                    ErrorOccurred?.Invoke($"缺少索引: {indexName}，正在重建...");
                    RecreateIndex(indexName);
                }
            }
        }
    }

    private void RecreateIndex(string indexName)
    {
        if (_connection == null) return;

        using var command = _connection.CreateCommand();
        
        // 删除旧索引（如果存在）
        command.CommandText = $"DROP INDEX IF EXISTS {indexName}";
        command.ExecuteNonQuery();

        // 根据索引名称创建相应的索引
        command.CommandText = indexName switch
        {
            "IX_TemperatureData_DeviceId" => "CREATE INDEX IX_TemperatureData_DeviceId ON TemperatureData(DeviceId)",
            "IX_TemperatureData_Timestamp" => "CREATE INDEX IX_TemperatureData_Timestamp ON TemperatureData(Timestamp)",
            "IX_TemperatureData_DeviceId_Timestamp" => "CREATE INDEX IX_TemperatureData_DeviceId_Timestamp ON TemperatureData(DeviceId, Timestamp)",
            "IX_TemperatureData_SequenceNumber" => "CREATE INDEX IX_TemperatureData_SequenceNumber ON TemperatureData(SequenceNumber)",
            "IX_ConnectionLog_DeviceId" => "CREATE INDEX IX_ConnectionLog_DeviceId ON ConnectionLog(DeviceId)",
            "IX_ConnectionLog_Timestamp" => "CREATE INDEX IX_ConnectionLog_Timestamp ON ConnectionLog(Timestamp)",
            _ => throw new ArgumentException($"未知索引: {indexName}")
        };
        
        command.ExecuteNonQuery();
    }

    public void EnqueueData(ModbusDeviceData data)
    {
        if (!_isInitialized || _isDisposed)
        {
            ErrorOccurred?.Invoke("数据记录器未初始化或已释放");
            return;
        }

        // 队列溢出保护 - 丢弃最旧的数据
        while (_dataQueue.Count >= _config.MaxQueueSize)
        {
            if (_dataQueue.TryDequeue(out _))
            {
                ErrorOccurred?.Invoke($"数据队列已满({_config.MaxQueueSize})，丢弃旧数据");
            }
        }

        // 队列超载警告
        if (_dataQueue.Count >= _config.QueueOverflowThreshold && _dataQueue.Count % 100 == 0)
        {
            ErrorOccurred?.Invoke($"警告: 队列接近满载 ({_dataQueue.Count}/{_config.MaxQueueSize})");
        }

        var logPoint = new LoggedDataPoint
        {
            DeviceId = data.DeviceId,
            Timestamp = data.Timestamp,
            PV = data.PV,
            SV = data.SV,
            RunState = (int)data.RunState,
            CurrentStep = data.CurrentStep,
            IsConnected = data.IsConnected,
            SequenceNumber = Interlocked.Increment(ref _sequenceNumber)
        };

        _dataQueue.Enqueue(logPoint);
    }

    public void LogConnectionState(string deviceId, bool isConnected, TimeSpan? duration = null)
    {
        if (!_isInitialized || _isDisposed) return;

        lock (_dbLock)
        {
            if (_connection == null) return;

            try
            {
                using var command = _connection.CreateCommand();
                command.CommandText = @"
                    INSERT INTO ConnectionLog (DeviceId, Timestamp, IsConnected, DurationSeconds)
                    VALUES (@DeviceId, @Timestamp, @IsConnected, @DurationSeconds)
                ";
                command.Parameters.AddWithValue("@DeviceId", deviceId);
                command.Parameters.AddWithValue("@Timestamp", DateTime.Now.ToString("O"));
                command.Parameters.AddWithValue("@IsConnected", isConnected ? 1 : 0);
                command.Parameters.AddWithValue("@DurationSeconds", duration?.TotalSeconds ?? (object)DBNull.Value);
                command.ExecuteNonQuery();

                ConnectionStateChanged?.Invoke(isConnected);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"记录连接状态失败: {ex.Message}");
            }
        }
    }

    private async Task FlushLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && !_isDisposed)
        {
            try
            {
                await Task.Delay(_config.FlushIntervalMs, cancellationToken);
                await FlushBatchAsync();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"刷新数据失败: {ex.Message}");
            }
        }
    }

    private async Task FlushBatchAsync()
    {
        if (_dataQueue.IsEmpty || !_isInitialized || _isDisposed) return;

        await _flushSemaphore.WaitAsync();
        try
        {
            var batch = new List<LoggedDataPoint>();
            while (batch.Count < _config.BatchSize && _dataQueue.TryDequeue(out var point))
            {
                batch.Add(point);
            }

            if (batch.Count == 0) return;

            await WriteBatchWithRetryAsync(batch);
        }
        finally
        {
            _flushSemaphore.Release();
        }
    }

    private async Task WriteBatchWithRetryAsync(List<LoggedDataPoint> batch)
    {
        for (int attempt = 0; attempt < _config.MaxRetryCount; attempt++)
        {
            try
            {
                await Task.Run(() => WriteBatchToDatabase(batch));
                return;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"写入批次失败 (尝试 {attempt + 1}/{_config.MaxRetryCount}): {ex.Message}");
                
                if (attempt < _config.MaxRetryCount - 1)
                {
                    await Task.Delay(_config.RetryDelayMs * (attempt + 1));
                }
                else
                {
                    // 最终失败，将数据放回队列
                    foreach (var point in batch)
                    {
                        _dataQueue.Enqueue(point);
                    }
                    ErrorOccurred?.Invoke("批次写入最终失败，数据已回滚到队列");
                }
            }
        }
    }

    private void WriteBatchToDatabase(List<LoggedDataPoint> batch)
    {
        lock (_dbLock)
        {
            if (_connection == null) throw new InvalidOperationException("数据库连接未初始化");

            using var transaction = _connection.BeginTransaction();
            try
            {
                using var command = _connection.CreateCommand();
                command.CommandText = @"
                    INSERT INTO TemperatureData 
                    (DeviceId, Timestamp, PV, SV, RunState, CurrentStep, IsConnected, SequenceNumber)
                    VALUES 
                    (@DeviceId, @Timestamp, @PV, @SV, @RunState, @CurrentStep, @IsConnected, @SequenceNumber)
                ";

                var deviceIdParam = command.CreateParameter();
                deviceIdParam.ParameterName = "@DeviceId";
                command.Parameters.Add(deviceIdParam);

                var timestampParam = command.CreateParameter();
                timestampParam.ParameterName = "@Timestamp";
                command.Parameters.Add(timestampParam);

                var pvParam = command.CreateParameter();
                pvParam.ParameterName = "@PV";
                command.Parameters.Add(pvParam);

                var svParam = command.CreateParameter();
                svParam.ParameterName = "@SV";
                command.Parameters.Add(svParam);

                var runStateParam = command.CreateParameter();
                runStateParam.ParameterName = "@RunState";
                command.Parameters.Add(runStateParam);

                var currentStepParam = command.CreateParameter();
                currentStepParam.ParameterName = "@CurrentStep";
                command.Parameters.Add(currentStepParam);

                var isConnectedParam = command.CreateParameter();
                isConnectedParam.ParameterName = "@IsConnected";
                command.Parameters.Add(isConnectedParam);

                var sequenceParam = command.CreateParameter();
                sequenceParam.ParameterName = "@SequenceNumber";
                command.Parameters.Add(sequenceParam);

                foreach (var point in batch)
                {
                    deviceIdParam.Value = point.DeviceId;
                    timestampParam.Value = point.Timestamp.ToString("O");
                    pvParam.Value = point.PV;
                    svParam.Value = point.SV;
                    runStateParam.Value = point.RunState;
                    currentStepParam.Value = point.CurrentStep;
                    isConnectedParam.Value = point.IsConnected ? 1 : 0;
                    sequenceParam.Value = point.SequenceNumber;

                    command.ExecuteNonQuery();
                }

                transaction.Commit();
                BatchWritten?.Invoke(batch.Count);
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }
    }

    public DatabaseIntegrityReport CheckIntegrity()
    {
        var report = new DatabaseIntegrityReport { CheckTime = DateTime.Now };

        if (!_isInitialized || _connection == null)
        {
            report.IsValid = false;
            report.Errors.Add("数据库未初始化");
            return report;
        }

        lock (_dbLock)
        {
            try
            {
                // 检查表完整性
                using var pragmaCommand = _connection.CreateCommand();
                pragmaCommand.CommandText = "PRAGMA integrity_check";
                var integrityResult = pragmaCommand.ExecuteScalar()?.ToString();
                
                if (integrityResult != "ok")
                {
                    report.IsValid = false;
                    report.Errors.Add($"数据库完整性检查失败: {integrityResult}");
                    return report;
                }

                // 统计记录数
                using var countCommand = _connection.CreateCommand();
                countCommand.CommandText = "SELECT COUNT(*) FROM TemperatureData";
                report.TotalRecords = (long)(countCommand.ExecuteScalar() ?? 0L);

                // 检查序列号连续性
                using var seqCommand = _connection.CreateCommand();
                seqCommand.CommandText = @"
                    SELECT COUNT(*) FROM (
                        SELECT SequenceNumber FROM TemperatureData 
                        WHERE SequenceNumber > 0
                        EXCEPT
                        SELECT SequenceNumber + 1 FROM TemperatureData 
                        WHERE SequenceNumber < (SELECT MAX(SequenceNumber) FROM TemperatureData)
                    )";
                var gaps = (long)(seqCommand.ExecuteScalar() ?? 0L);
                if (gaps > 0)
                {
                    report.Errors.Add($"发现 {gaps} 个序列号不连续点");
                }

                // 检查缺失的索引
                using var indexCommand = _connection.CreateCommand();
                indexCommand.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index'";
                var existingIndexes = new HashSet<string>();
                using (var reader = indexCommand.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        existingIndexes.Add(reader.GetString(0));
                    }
                }

                var requiredIndexes = new[]
                {
                    "IX_TemperatureData_DeviceId",
                    "IX_TemperatureData_Timestamp",
                    "IX_TemperatureData_DeviceId_Timestamp",
                    "IX_TemperatureData_SequenceNumber"
                };

                foreach (var index in requiredIndexes)
                {
                    if (!existingIndexes.Contains(index))
                    {
                        report.MissingIndexes.Add(index);
                    }
                }

                report.IsValid = report.Errors.Count == 0 && report.MissingIndexes.Count == 0;
            }
            catch (Exception ex)
            {
                report.IsValid = false;
                report.Errors.Add($"完整性检查异常: {ex.Message}");
            }
        }

        return report;
    }

    public List<LoggedDataPoint> GetHistory(string deviceId, DateTime startTime, DateTime endTime, int maxPoints = 1000)
    {
        if (!_isInitialized) return new List<LoggedDataPoint>();

        lock (_dbLock)
        {
            if (_connection == null) return new List<LoggedDataPoint>();

            var result = new List<LoggedDataPoint>();

            using var command = _connection.CreateCommand();
            command.CommandText = @"
                SELECT Id, DeviceId, Timestamp, PV, SV, RunState, CurrentStep, IsConnected, SequenceNumber
                FROM TemperatureData
                WHERE DeviceId = @DeviceId 
                AND Timestamp >= @StartTime 
                AND Timestamp <= @EndTime
                ORDER BY Timestamp DESC
                LIMIT @MaxPoints
            ";

            command.Parameters.AddWithValue("@DeviceId", deviceId);
            command.Parameters.AddWithValue("@StartTime", startTime.ToString("O"));
            command.Parameters.AddWithValue("@EndTime", endTime.ToString("O"));
            command.Parameters.AddWithValue("@MaxPoints", maxPoints);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new LoggedDataPoint
                {
                    Id = reader.GetInt64(0),
                    DeviceId = reader.GetString(1),
                    Timestamp = DateTime.Parse(reader.GetString(2)),
                    PV = reader.GetDouble(3),
                    SV = reader.GetDouble(4),
                    RunState = reader.GetInt32(5),
                    CurrentStep = reader.GetInt32(6),
                    IsConnected = reader.GetInt32(7) == 1,
                    SequenceNumber = reader.GetInt64(8)
                });
            }

            return result;
        }
    }

    public List<LoggedDataPoint> GetLatestData(string deviceId, int count = 100)
    {
        if (!_isInitialized) return new List<LoggedDataPoint>();

        lock (_dbLock)
        {
            if (_connection == null) return new List<LoggedDataPoint>();

            var result = new List<LoggedDataPoint>();

            using var command = _connection.CreateCommand();
            command.CommandText = @"
                SELECT Id, DeviceId, Timestamp, PV, SV, RunState, CurrentStep, IsConnected, SequenceNumber
                FROM TemperatureData
                WHERE DeviceId = @DeviceId
                ORDER BY Timestamp DESC
                LIMIT @Count
            ";

            command.Parameters.AddWithValue("@DeviceId", deviceId);
            command.Parameters.AddWithValue("@Count", count);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new LoggedDataPoint
                {
                    Id = reader.GetInt64(0),
                    DeviceId = reader.GetString(1),
                    Timestamp = DateTime.Parse(reader.GetString(2)),
                    PV = reader.GetDouble(3),
                    SV = reader.GetDouble(4),
                    RunState = reader.GetInt32(5),
                    CurrentStep = reader.GetInt32(6),
                    IsConnected = reader.GetInt32(7) == 1,
                    SequenceNumber = reader.GetInt64(8)
                });
            }

            return result;
        }
    }

    #region IDatabaseService Implementation

    private const string DefaultDeviceId = "DefaultDevice";

    public void InsertRecord(TemperatureRecord record)
    {
        if (!_isInitialized || _isDisposed) return;

        var dataPoint = ToLoggedDataPoint(record);
        var modbusData = new ModbusDeviceData
        {
            DeviceId = dataPoint.DeviceId,
            Timestamp = dataPoint.Timestamp,
            PV = dataPoint.PV,
            SV = dataPoint.SV,
            RunState = (Labmaster.Services.RunState)dataPoint.RunState,
            CurrentStep = dataPoint.CurrentStep,
            IsConnected = dataPoint.IsConnected
        };
        EnqueueData(modbusData);
    }

    public void InsertRecords(IEnumerable<TemperatureRecord> records)
    {
        foreach (var record in records)
        {
            InsertRecord(record);
        }
    }

    public List<TemperatureRecord> GetRecords(DateTime startTime, DateTime endTime)
    {
        var history = GetHistory(DefaultDeviceId, startTime, endTime, 10000);
        return history.Select(ToTemperatureRecord).ToList();
    }

    public List<TemperatureRecord> GetRecentRecords(int count)
    {
        var latest = GetLatestData(DefaultDeviceId, count);
        return latest.Select(ToTemperatureRecord).ToList();
    }

    public int DeleteRecordsBefore(DateTime cutoffDate)
    {
        if (!_isInitialized || _connection == null) return 0;

        lock (_dbLock)
        {
            try
            {
                using var command = _connection.CreateCommand();
                command.CommandText = "DELETE FROM TemperatureData WHERE Timestamp < @CutoffDate";
                command.Parameters.AddWithValue("@CutoffDate", cutoffDate.ToString("O"));
                return command.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"删除记录失败: {ex.Message}");
                return 0;
            }
        }
    }

    public long GetDatabaseSizeBytes()
    {
        try
        {
            var directory = Path.GetDirectoryName(_config.DatabasePath);
            var fileName = Path.GetFileName(_config.DatabasePath);

            if (string.IsNullOrEmpty(directory))
            {
                directory = AppDomain.CurrentDomain.BaseDirectory;
            }

            var fullPath = Path.Combine(directory, fileName);
            if (File.Exists(fullPath))
            {
                return new FileInfo(fullPath).Length;
            }
        }
        catch { }
        return 0;
    }

    public void ExportToCsv(string filePath, DateTime startTime, DateTime endTime)
    {
        var records = GetRecords(startTime, endTime);

        var sb = new StringBuilder();
        sb.AppendLine("Timestamp,SetValue,ProcessValue,OutputPercent,Mode,SegmentIndex");

        foreach (var record in records)
        {
            sb.AppendLine($"{record.Timestamp:O},{record.SetValue},{record.ProcessValue},{record.OutputPercent},{record.Mode},{record.SegmentIndex?.ToString() ?? ""}");
        }

        File.WriteAllText(filePath, sb.ToString());
    }

    #endregion

    #region Helper Methods

    private TemperatureRecord ToTemperatureRecord(LoggedDataPoint dataPoint)
    {
        return new TemperatureRecord
        {
            Id = (int)dataPoint.Id,
            Timestamp = dataPoint.Timestamp,
            SetValue = dataPoint.SV,
            ProcessValue = dataPoint.PV,
            OutputPercent = 0,
            Mode = "Manual",
            SegmentIndex = dataPoint.CurrentStep > 0 ? dataPoint.CurrentStep : null
        };
    }

    private LoggedDataPoint ToLoggedDataPoint(TemperatureRecord record)
    {
        return new LoggedDataPoint
        {
            DeviceId = DefaultDeviceId,
            Timestamp = record.Timestamp,
            PV = record.ProcessValue,
            SV = record.SetValue,
            RunState = 0,
            CurrentStep = record.SegmentIndex ?? 0,
            IsConnected = true,
            SequenceNumber = Interlocked.Increment(ref _sequenceNumber)
        };
    }

    #endregion

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        // 强制刷新剩余数据
        try
        {
            _flushSemaphore.Wait(TimeSpan.FromSeconds(10));
            try
            {
                FlushBatchAsync().Wait(TimeSpan.FromSeconds(10));
            }
            finally
            {
                _flushSemaphore.Release();
            }
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke($"Dispose 时刷新数据失败: {ex.Message}");
        }

        _cts.Cancel();
        try
        {
            _flushTask.Wait(TimeSpan.FromSeconds(5));
        }
        catch { }
        _cts.Dispose();
        _flushSemaphore.Dispose();

        lock (_dbLock)
        {
            _connection?.Close();
            _connection?.Dispose();
        }
    }
}
