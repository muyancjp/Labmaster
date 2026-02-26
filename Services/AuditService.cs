using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Labmaster.Services;

#region Recipe Version Management

/// <summary>
/// 配方版本
/// </summary>
public class RecipeVersion
{
    public long Id { get; set; }
    public string RecipeId { get; set; } = string.Empty;
    public int VersionNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string StepsJson { get; set; } = string.Empty;  // JSON序列化的步骤
    public string Checksum { get; set; } = string.Empty;   // 数据完整性校验
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public bool IsActive { get; set; } = true;
    public string? PreviousVersionId { get; set; }
    public string? ChangeDescription { get; set; }
}

/// <summary>
/// 配方版本管理服务
/// </summary>
public class RecipeVersionService : IDisposable
{
    private readonly string _databasePath;
    private readonly ConcurrentDictionary<string, RecipeVersion> _versionCache;
    private readonly object _dbLock = new();
    private SqliteConnection? _connection;
    private bool _isInitialized = false;

    public event Action<string>? ErrorOccurred;

    public RecipeVersionService(string databasePath)
    {
        _databasePath = databasePath;
        _versionCache = new ConcurrentDictionary<string, RecipeVersion>();
    }

    public void Initialize()
    {
        if (_isInitialized) return;

        lock (_dbLock)
        {
            _connection = new SqliteConnection($"Data Source={_databasePath}");
            _connection.Open();

            using var command = _connection.CreateCommand();
            command.CommandText = @"
                CREATE TABLE IF NOT EXISTS RecipeVersions (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    RecipeId TEXT NOT NULL,
                    VersionNumber INTEGER NOT NULL,
                    Name TEXT NOT NULL,
                    Description TEXT,
                    StepsJson TEXT NOT NULL,
                    Checksum TEXT NOT NULL,
                    CreatedBy TEXT NOT NULL,
                    CreatedAt TEXT NOT NULL,
                    IsActive INTEGER NOT NULL DEFAULT 1,
                    PreviousVersionId TEXT,
                    ChangeDescription TEXT,
                    UNIQUE(RecipeId, VersionNumber)
                );

                CREATE INDEX IF NOT EXISTS IX_RecipeVersions_RecipeId ON RecipeVersions(RecipeId);
                CREATE INDEX IF NOT EXISTS IX_RecipeVersions_VersionNumber ON RecipeVersions(VersionNumber);
                CREATE INDEX IF NOT EXISTS IX_RecipeVersions_IsActive ON RecipeVersions(IsActive);
            ";
            command.ExecuteNonQuery();
            _isInitialized = true;
        }
    }

    /// <summary>
    /// 创建新版本
    /// </summary>
    public RecipeVersion CreateVersion(Recipe recipe, string createdBy, string? changeDescription = null)
    {
        if (!_isInitialized) throw new InvalidOperationException("服务未初始化");

        lock (_dbLock)
        {
            // 获取当前最大版本号
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = "SELECT COALESCE(MAX(VersionNumber), 0) FROM RecipeVersions WHERE RecipeId = @RecipeId";
            cmd.Parameters.AddWithValue("@RecipeId", recipe.Id);
            var maxVersion = Convert.ToInt32(cmd.ExecuteScalar() ?? 0);

            // 序列化步骤
            var stepsJson = System.Text.Json.JsonSerializer.Serialize(recipe.Steps);
            var checksum = CalculateChecksum(stepsJson);

            var version = new RecipeVersion
            {
                RecipeId = recipe.Id,
                VersionNumber = maxVersion + 1,
                Name = recipe.Name,
                Description = recipe.Description,
                StepsJson = stepsJson,
                Checksum = checksum,
                CreatedBy = createdBy,
                CreatedAt = DateTime.Now,
                IsActive = true,
                ChangeDescription = changeDescription
            };

            // 保存到数据库
            using var insertCmd = _connection.CreateCommand();
            insertCmd.CommandText = @"
                INSERT INTO RecipeVersions 
                (RecipeId, VersionNumber, Name, Description, StepsJson, Checksum, CreatedBy, CreatedAt, IsActive, ChangeDescription)
                VALUES 
                (@RecipeId, @VersionNumber, @Name, @Description, @StepsJson, @Checksum, @CreatedBy, @CreatedAt, @IsActive, @ChangeDescription);
                SELECT last_insert_rowid();
            ";
            insertCmd.Parameters.AddWithValue("@RecipeId", version.RecipeId);
            insertCmd.Parameters.AddWithValue("@VersionNumber", version.VersionNumber);
            insertCmd.Parameters.AddWithValue("@Name", version.Name);
            insertCmd.Parameters.AddWithValue("@Description", version.Description ?? (object)DBNull.Value);
            insertCmd.Parameters.AddWithValue("@StepsJson", version.StepsJson);
            insertCmd.Parameters.AddWithValue("@Checksum", version.Checksum);
            insertCmd.Parameters.AddWithValue("@CreatedBy", version.CreatedBy);
            insertCmd.Parameters.AddWithValue("@CreatedAt", version.CreatedAt.ToString("O"));
            insertCmd.Parameters.AddWithValue("@IsActive", version.IsActive ? 1 : 0);
            insertCmd.Parameters.AddWithValue("@ChangeDescription", version.ChangeDescription ?? (object)DBNull.Value);

            version.Id = (long)(insertCmd.ExecuteScalar() ?? 0L);

            // 缓存
            _versionCache[$"{recipe.Id}_{version.VersionNumber}"] = version;

            return version;
        }
    }

    /// <summary>
    /// 获取最新版本
    /// </summary>
    public RecipeVersion? GetLatestVersion(string recipeId)
    {
        if (!_isInitialized) return null;

        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, RecipeId, VersionNumber, Name, Description, StepsJson, Checksum, 
                       CreatedBy, CreatedAt, IsActive, PreviousVersionId, ChangeDescription
                FROM RecipeVersions
                WHERE RecipeId = @RecipeId AND IsActive = 1
                ORDER BY VersionNumber DESC
                LIMIT 1
            ";
            cmd.Parameters.AddWithValue("@RecipeId", recipeId);

            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                return ReadVersionFromReader(reader);
            }
            return null;
        }
    }

    /// <summary>
    /// 获取指定版本
    /// </summary>
    public RecipeVersion? GetVersion(string recipeId, int versionNumber)
    {
        var cacheKey = $"{recipeId}_{versionNumber}";
        if (_versionCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        if (!_isInitialized) return null;

        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, RecipeId, VersionNumber, Name, Description, StepsJson, Checksum, 
                       CreatedBy, CreatedAt, IsActive, PreviousVersionId, ChangeDescription
                FROM RecipeVersions
                WHERE RecipeId = @RecipeId AND VersionNumber = @VersionNumber
            ";
            cmd.Parameters.AddWithValue("@RecipeId", recipeId);
            cmd.Parameters.AddWithValue("@VersionNumber", versionNumber);

            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                var version = ReadVersionFromReader(reader);
                _versionCache[cacheKey] = version;
                return version;
            }
            return null;
        }
    }

    /// <summary>
    /// 验证数据完整性
    /// </summary>
    public bool VerifyIntegrity(RecipeVersion version)
    {
        var calculatedChecksum = CalculateChecksum(version.StepsJson);
        return calculatedChecksum == version.Checksum;
    }

    /// <summary>
    /// 获取版本历史
    /// </summary>
    public List<RecipeVersion> GetVersionHistory(string recipeId, int maxCount = 100)
    {
        if (!_isInitialized) return new List<RecipeVersion>();

        lock (_dbLock)
        {
            var result = new List<RecipeVersion>();
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                SELECT Id, RecipeId, VersionNumber, Name, Description, StepsJson, Checksum, 
                       CreatedBy, CreatedAt, IsActive, PreviousVersionId, ChangeDescription
                FROM RecipeVersions
                WHERE RecipeId = @RecipeId
                ORDER BY VersionNumber DESC
                LIMIT @MaxCount
            ";
            cmd.Parameters.AddWithValue("@RecipeId", recipeId);
            cmd.Parameters.AddWithValue("@MaxCount", maxCount);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result.Add(ReadVersionFromReader(reader));
            }
            return result;
        }
    }

    private RecipeVersion ReadVersionFromReader(SqliteDataReader reader)
    {
        return new RecipeVersion
        {
            Id = reader.GetInt64(0),
            RecipeId = reader.GetString(1),
            VersionNumber = reader.GetInt32(2),
            Name = reader.GetString(3),
            Description = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
            StepsJson = reader.GetString(5),
            Checksum = reader.GetString(6),
            CreatedBy = reader.GetString(7),
            CreatedAt = DateTime.Parse(reader.GetString(8)),
            IsActive = reader.GetInt32(9) == 1,
            PreviousVersionId = reader.IsDBNull(10) ? null : reader.GetString(10),
            ChangeDescription = reader.IsDBNull(11) ? null : reader.GetString(11)
        };
    }

    private string CalculateChecksum(string data)
    {
        using var sha256 = SHA256.Create();
        var bytes = Encoding.UTF8.GetBytes(data);
        var hash = sha256.ComputeHash(bytes);
        return Convert.ToHexString(hash);
    }

    public void Dispose()
    {
        lock (_dbLock)
        {
            _connection?.Close();
            _connection?.Dispose();
        }
        _versionCache.Clear();
    }
}

#endregion

#region Audit Log System

/// <summary>
/// 审计操作类型
/// </summary>
public enum AuditActionType
{
    // 配方操作
    RecipeCreated,
    RecipeModified,
    RecipeDeleted,
    RecipeActivated,
    RecipeDeactivated,
    
    // 运行操作
    RecipeStarted,
    RecipeStopped,
    RecipePaused,
    RecipeResumed,
    RecipeCompleted,
    RecipeFailed,
    
    // 设备操作
    DeviceConnected,
    DeviceDisconnected,
    DeviceStarted,
    DeviceStopped,
    TargetTemperatureChanged,
    
    // 模式操作
    ModeSwitched,
    ModeForced,
    
    // 报警操作
    AlarmAcknowledged,
    AlarmCleared,
    
    // 联锁操作
    InterlockReset,
    EmergencyStopTriggered,
    
    // 系统操作
    SystemStarted,
    SystemStopped,
    ConfigurationChanged,
    UserLogin,
    UserLogout
}

/// <summary>
/// 审计日志记录
/// </summary>
public class AuditLogRecord
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public AuditActionType ActionType { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? PerformedBy { get; set; }
    public string? Details { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? RecipeVersionId { get; set; }
    public string? SessionId { get; set; }
    public string? IpAddress { get; set; }
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
}

/// <summary>
/// 审计日志服务
/// </summary>
public class AuditService : IDisposable
{
    private readonly string _databasePath;
    private readonly ConcurrentQueue<AuditLogRecord> _logQueue;
    private readonly CancellationTokenSource _cts;
    private readonly Task _flushTask;
    private readonly object _dbLock = new();
    private SqliteConnection? _connection;
    private bool _isInitialized = false;
    private bool _isDisposed = false;

    public event Action<string>? ErrorOccurred;

    public AuditService(string databasePath)
    {
        _databasePath = databasePath;
        _logQueue = new ConcurrentQueue<AuditLogRecord>();
        _cts = new CancellationTokenSource();
        _flushTask = Task.Run(() => FlushLoopAsync(_cts.Token));
    }

    public void Initialize()
    {
        if (_isInitialized) return;

        lock (_dbLock)
        {
            _connection = new SqliteConnection($"Data Source={_databasePath}");
            _connection.Open();

            using var command = _connection.CreateCommand();
            command.CommandText = @"
                CREATE TABLE IF NOT EXISTS AuditLog (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Timestamp TEXT NOT NULL,
                    DeviceId TEXT NOT NULL,
                    ActionType INTEGER NOT NULL,
                    Action TEXT NOT NULL,
                    PerformedBy TEXT,
                    Details TEXT,
                    OldValue TEXT,
                    NewValue TEXT,
                    RecipeVersionId TEXT,
                    SessionId TEXT,
                    IpAddress TEXT,
                    Success INTEGER NOT NULL,
                    ErrorMessage TEXT
                );

                CREATE INDEX IF NOT EXISTS IX_AuditLog_Timestamp ON AuditLog(Timestamp);
                CREATE INDEX IF NOT EXISTS IX_AuditLog_DeviceId ON AuditLog(DeviceId);
                CREATE INDEX IF NOT EXISTS IX_AuditLog_ActionType ON AuditLog(ActionType);
                CREATE INDEX IF NOT EXISTS IX_AuditLog_PerformedBy ON AuditLog(PerformedBy);
                CREATE INDEX IF NOT EXISTS IX_AuditLog_RecipeVersionId ON AuditLog(RecipeVersionId);
            ";
            command.ExecuteNonQuery();
            _isInitialized = true;
        }
    }

    /// <summary>
    /// 记录审计日志
    /// </summary>
    public void Log(AuditLogRecord record)
    {
        if (!_isInitialized || _isDisposed) return;

        record.Timestamp = DateTime.Now;
        _logQueue.Enqueue(record);
    }

    /// <summary>
    /// 简化的日志记录方法
    /// </summary>
    public void Log(
        string deviceId,
        AuditActionType actionType,
        string action,
        string? performedBy = null,
        string? details = null,
        string? oldValue = null,
        string? newValue = null,
        string? recipeVersionId = null,
        bool success = true,
        string? errorMessage = null)
    {
        Log(new AuditLogRecord
        {
            DeviceId = deviceId,
            ActionType = actionType,
            Action = action,
            PerformedBy = performedBy,
            Details = details,
            OldValue = oldValue,
            NewValue = newValue,
            RecipeVersionId = recipeVersionId,
            Success = success,
            ErrorMessage = errorMessage
        });
    }

    private async Task FlushLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && !_isDisposed)
        {
            try
            {
                await Task.Delay(1000, cancellationToken);
                await FlushBatchAsync();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"刷新审计日志失败: {ex.Message}");
            }
        }

        // 最后刷新
        await FlushBatchAsync();
    }

    private async Task FlushBatchAsync()
    {
        if (_logQueue.IsEmpty || !_isInitialized) return;

        var batch = new List<AuditLogRecord>();
        while (_logQueue.TryDequeue(out var record))
        {
            batch.Add(record);
        }

        if (batch.Count == 0) return;

        await Task.Run(() => WriteBatchToDatabase(batch));
    }

    private void WriteBatchToDatabase(List<AuditLogRecord> records)
    {
        lock (_dbLock)
        {
            if (_connection == null) return;

            using var transaction = _connection.BeginTransaction();
            try
            {
                foreach (var record in records)
                {
                    using var cmd = _connection.CreateCommand();
                    cmd.CommandText = @"
                        INSERT INTO AuditLog 
                        (Timestamp, DeviceId, ActionType, Action, PerformedBy, Details, OldValue, NewValue, 
                         RecipeVersionId, SessionId, IpAddress, Success, ErrorMessage)
                        VALUES 
                        (@Timestamp, @DeviceId, @ActionType, @Action, @PerformedBy, @Details, @OldValue, @NewValue,
                         @RecipeVersionId, @SessionId, @IpAddress, @Success, @ErrorMessage)
                    ";
                    cmd.Parameters.AddWithValue("@Timestamp", record.Timestamp.ToString("O"));
                    cmd.Parameters.AddWithValue("@DeviceId", record.DeviceId);
                    cmd.Parameters.AddWithValue("@ActionType", (int)record.ActionType);
                    cmd.Parameters.AddWithValue("@Action", record.Action);
                    cmd.Parameters.AddWithValue("@PerformedBy", record.PerformedBy ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@Details", record.Details ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@OldValue", record.OldValue ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@NewValue", record.NewValue ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@RecipeVersionId", record.RecipeVersionId ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@SessionId", record.SessionId ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@IpAddress", record.IpAddress ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@Success", record.Success ? 1 : 0);
                    cmd.Parameters.AddWithValue("@ErrorMessage", record.ErrorMessage ?? (object)DBNull.Value);

                    cmd.ExecuteNonQuery();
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
    /// 查询审计日志
    /// </summary>
    public List<AuditLogRecord> QueryAuditLog(
        string? deviceId = null,
        AuditActionType? actionType = null,
        string? performedBy = null,
        DateTime? startTime = null,
        DateTime? endTime = null,
        int maxCount = 1000)
    {
        if (!_isInitialized) return new List<AuditLogRecord>();

        lock (_dbLock)
        {
            var result = new List<AuditLogRecord>();
            var conditions = new List<string>();
            var parameters = new List<SqliteParameter>();

            if (deviceId != null)
            {
                conditions.Add("DeviceId = @DeviceId");
                parameters.Add(new SqliteParameter("@DeviceId", deviceId));
            }
            if (actionType.HasValue)
            {
                conditions.Add("ActionType = @ActionType");
                parameters.Add(new SqliteParameter("@ActionType", (int)actionType.Value));
            }
            if (performedBy != null)
            {
                conditions.Add("PerformedBy = @PerformedBy");
                parameters.Add(new SqliteParameter("@PerformedBy", performedBy));
            }
            if (startTime.HasValue)
            {
                conditions.Add("Timestamp >= @StartTime");
                parameters.Add(new SqliteParameter("@StartTime", startTime.Value.ToString("O")));
            }
            if (endTime.HasValue)
            {
                conditions.Add("Timestamp <= @EndTime");
                parameters.Add(new SqliteParameter("@EndTime", endTime.Value.ToString("O")));
            }

            var whereClause = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : "";

            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = $@"
                SELECT Id, Timestamp, DeviceId, ActionType, Action, PerformedBy, Details, 
                       OldValue, NewValue, RecipeVersionId, SessionId, IpAddress, Success, ErrorMessage
                FROM AuditLog
                {whereClause}
                ORDER BY Timestamp DESC
                LIMIT @MaxCount
            ";
            cmd.Parameters.AddRange(parameters.ToArray());
            cmd.Parameters.AddWithValue("@MaxCount", maxCount);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new AuditLogRecord
                {
                    Id = reader.GetInt64(0),
                    Timestamp = DateTime.Parse(reader.GetString(1)),
                    DeviceId = reader.GetString(2),
                    ActionType = (AuditActionType)reader.GetInt32(3),
                    Action = reader.GetString(4),
                    PerformedBy = reader.IsDBNull(5) ? null : reader.GetString(5),
                    Details = reader.IsDBNull(6) ? null : reader.GetString(6),
                    OldValue = reader.IsDBNull(7) ? null : reader.GetString(7),
                    NewValue = reader.IsDBNull(8) ? null : reader.GetString(8),
                    RecipeVersionId = reader.IsDBNull(9) ? null : reader.GetString(9),
                    SessionId = reader.IsDBNull(10) ? null : reader.GetString(10),
                    IpAddress = reader.IsDBNull(11) ? null : reader.GetString(11),
                    Success = reader.GetInt32(12) == 1,
                    ErrorMessage = reader.IsDBNull(13) ? null : reader.GetString(13)
                });
            }

            return result;
        }
    }

    public void Dispose()
    {
        _isDisposed = true;
        _cts.Cancel();
        _flushTask.Wait(TimeSpan.FromSeconds(5));
        _cts.Dispose();

        lock (_dbLock)
        {
            _connection?.Close();
            _connection?.Dispose();
        }
    }
}

#endregion
