using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Labmaster.Services;

#region Permission System

/// <summary>
/// 权限枚举 - 定义系统中所有可控制的操作
/// </summary>
[Flags]
public enum Permission
{
    // 设备基础操作 (0-7)
    None = 0,
    DeviceView = 1 << 0,           // 查看设备状态
    DeviceControl = 1 << 8,          // 控制设备（启动/停止）
    DeviceConfigure = 1 << 2,        // 配置设备参数
    
    // 配方操作 (8-15)
    RecipeView = 1 << 3,             // 查看配方
    RecipeCreate = 1 << 4,           // 创建配方
    RecipeEdit = 1 << 5,             // 编辑配方
    RecipeDelete = 1 << 6,           // 删除配方
    RecipeExecute = 1 << 7,          // 执行配方
    
    // 报警操作 (16-23)
    AlarmView = 1 << 8,              // 查看报警
    AlarmAcknowledge = 1 << 9,       // 确认报警
    AlarmConfigure = 1 << 10,        // 配置报警
    
    // 数据操作 (24-31)
    DataView = 1 << 11,              // 查看数据
    DataExport = 1 << 12,            // 导出数据
    DataDelete = 1 << 13,            // 删除数据
    
    // 系统管理 (32-39)
    UserManage = 1 << 14,            // 用户管理
    RoleManage = 1 << 15,            // 角色管理
    SystemConfigure = 1 << 16,       // 系统配置
    AuditView = 1 << 17,             // 查看审计日志
    
    // 特殊权限
    EmergencyOverride = 1 << 18,     // 紧急越权
    ElectronicSignature = 1 << 19,   // 电子签名
    
    // 常用组合
    Operator = DeviceView | DeviceControl | RecipeView | RecipeExecute | AlarmView | AlarmAcknowledge | DataView,
    Engineer = Operator | RecipeCreate | RecipeEdit | AlarmConfigure | DataExport,
    Administrator = Engineer | RecipeDelete | UserManage | RoleManage | SystemConfigure | AuditView | EmergencyOverride,
    Auditor = AuditView | DataView | DataExport
}

/// <summary>
/// 用户角色
/// </summary>
public class Role
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public Permission Permissions { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? ModifiedAt { get; set; }
}

/// <summary>
/// 用户
/// </summary>
public class User
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;  // SHA256哈希
    public string Salt { get; set; } = string.Empty;          // 盐值
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public List<string> RoleIds { get; set; } = new();
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastLoginAt { get; set; }
    public string? LastLoginIp { get; set; }
    public int FailedLoginAttempts { get; set; }
    public DateTime? LockedUntil { get; set; }
}

/// <summary>
/// 当前会话
/// </summary>
public class UserSession
{
    public string SessionId { get; set; } = Guid.NewGuid().ToString();
    public string UserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public Permission EffectivePermissions { get; set; }
    public DateTime LoginTime { get; set; } = DateTime.Now;
    public DateTime LastActivityTime { get; set; } = DateTime.Now;
    public string? IpAddress { get; set; }
    public bool IsElectronicSignatureValid { get; set; }
    public DateTime? SignatureExpiry { get; set; }
}

/// <summary>
/// 权限检查结果
/// </summary>
public class AuthorizationResult
{
    public bool IsAllowed { get; set; }
    public string Message { get; set; } = string.Empty;
    public Permission RequiredPermission { get; set; }
    public Permission UserPermissions { get; set; }
    public bool RequiresElectronicSignature { get; set; }
    public string? DeniedReason { get; set; }
}

/// <summary>
/// 电子签名请求
/// </summary>
public class ElectronicSignatureRequest
{
    public string UserId { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public TimeSpan ValidityDuration { get; set; } = TimeSpan.FromMinutes(30);
}

#endregion

#region Authorization Service

/// <summary>
/// 授权服务 - 管理用户认证和权限控制
/// </summary>
public class AuthorizationService : IDisposable
{
    private readonly string _databasePath;
    private readonly AuditService? _auditService;
    private readonly ConcurrentDictionary<string, User> _userCache;
    private readonly ConcurrentDictionary<string, Role> _roleCache;
    private readonly ConcurrentDictionary<string, UserSession> _activeSessions;
    private readonly object _dbLock = new();
    private SqliteConnection? _connection;
    private bool _isInitialized = false;
    private bool _isDisposed = false;

    public event Action<string>? ErrorOccurred;
    public event Action<UserSession>? UserLoggedIn;
    public event Action<UserSession>? UserLoggedOut;
    public event Action<string, Permission, bool>? PermissionChecked;

    public AuthorizationService(string databasePath, AuditService? auditService = null)
    {
        _databasePath = databasePath;
        _auditService = auditService;
        _userCache = new ConcurrentDictionary<string, User>();
        _roleCache = new ConcurrentDictionary<string, Role>();
        _activeSessions = new ConcurrentDictionary<string, UserSession>();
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
                -- 角色表
                CREATE TABLE IF NOT EXISTS Roles (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL UNIQUE,
                    Description TEXT,
                    Permissions INTEGER NOT NULL,
                    IsActive INTEGER NOT NULL DEFAULT 1,
                    CreatedAt TEXT NOT NULL,
                    ModifiedAt TEXT
                );

                -- 用户表
                CREATE TABLE IF NOT EXISTS Users (
                    Id TEXT PRIMARY KEY,
                    Username TEXT NOT NULL UNIQUE,
                    PasswordHash TEXT NOT NULL,
                    Salt TEXT NOT NULL,
                    DisplayName TEXT,
                    Email TEXT,
                    IsActive INTEGER NOT NULL DEFAULT 1,
                    CreatedAt TEXT NOT NULL,
                    LastLoginAt TEXT,
                    LastLoginIp TEXT,
                    FailedLoginAttempts INTEGER DEFAULT 0,
                    LockedUntil TEXT
                );

                -- 用户角色关联表
                CREATE TABLE IF NOT EXISTS UserRoles (
                    UserId TEXT NOT NULL,
                    RoleId TEXT NOT NULL,
                    AssignedAt TEXT NOT NULL,
                    AssignedBy TEXT,
                    PRIMARY KEY (UserId, RoleId),
                    FOREIGN KEY (UserId) REFERENCES Users(Id),
                    FOREIGN KEY (RoleId) REFERENCES Roles(Id)
                );

                -- 会话表
                CREATE TABLE IF NOT EXISTS UserSessions (
                    SessionId TEXT PRIMARY KEY,
                    UserId TEXT NOT NULL,
                    LoginTime TEXT NOT NULL,
                    LastActivityTime TEXT NOT NULL,
                    IpAddress TEXT,
                    IsElectronicSignatureValid INTEGER DEFAULT 0,
                    SignatureExpiry TEXT,
                    FOREIGN KEY (UserId) REFERENCES Users(Id)
                );

                -- 电子签名记录表
                CREATE TABLE IF NOT EXISTS ElectronicSignatures (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    SessionId TEXT NOT NULL,
                    UserId TEXT NOT NULL,
                    SignedAt TEXT NOT NULL,
                    Reason TEXT NOT NULL,
                    ValidUntil TEXT NOT NULL,
                    FOREIGN KEY (SessionId) REFERENCES UserSessions(SessionId),
                    FOREIGN KEY (UserId) REFERENCES Users(Id)
                );

                CREATE INDEX IF NOT EXISTS IX_Users_Username ON Users(Username);
                CREATE INDEX IF NOT EXISTS IX_UserRoles_UserId ON UserRoles(UserId);
                CREATE INDEX IF NOT EXISTS IX_UserSessions_UserId ON UserSessions(UserId);
            ";
            command.ExecuteNonQuery();

            // 加载角色到缓存
            LoadRolesToCache();

            _isInitialized = true;
        }
    }

    #region User Management

    /// <summary>
    /// 创建用户
    /// </summary>
    public User CreateUser(string username, string password, string displayName, string? email = null, List<string>? roleIds = null)
    {
        if (!_isInitialized) throw new InvalidOperationException("服务未初始化");

        var salt = GenerateSalt();
        var passwordHash = HashPassword(password, salt);

        var user = new User
        {
            Username = username,
            PasswordHash = passwordHash,
            Salt = salt,
            DisplayName = displayName,
            Email = email ?? string.Empty,
            RoleIds = roleIds ?? new List<string>(),
            CreatedAt = DateTime.Now
        };

        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Users (Id, Username, PasswordHash, Salt, DisplayName, Email, IsActive, CreatedAt)
                VALUES (@Id, @Username, @PasswordHash, @Salt, @DisplayName, @Email, @IsActive, @CreatedAt)
            ";
            cmd.Parameters.AddWithValue("@Id", user.Id);
            cmd.Parameters.AddWithValue("@Username", user.Username);
            cmd.Parameters.AddWithValue("@PasswordHash", user.PasswordHash);
            cmd.Parameters.AddWithValue("@Salt", user.Salt);
            cmd.Parameters.AddWithValue("@DisplayName", user.DisplayName);
            cmd.Parameters.AddWithValue("@Email", user.Email);
            cmd.Parameters.AddWithValue("@IsActive", user.IsActive ? 1 : 0);
            cmd.Parameters.AddWithValue("@CreatedAt", user.CreatedAt.ToString("O"));
            cmd.ExecuteNonQuery();

            // 关联角色
            foreach (var roleId in user.RoleIds)
            {
                using var roleCmd = _connection.CreateCommand();
                roleCmd.CommandText = @"
                    INSERT INTO UserRoles (UserId, RoleId, AssignedAt, AssignedBy)
                    VALUES (@UserId, @RoleId, @AssignedAt, @AssignedBy)
                ";
                roleCmd.Parameters.AddWithValue("@UserId", user.Id);
                roleCmd.Parameters.AddWithValue("@RoleId", roleId);
                roleCmd.Parameters.AddWithValue("@AssignedAt", DateTime.Now.ToString("O"));
                roleCmd.Parameters.AddWithValue("@AssignedBy", "System");
                roleCmd.ExecuteNonQuery();
            }
        }

        _userCache[user.Username] = user;
        return user;
    }

    /// <summary>
    /// 用户登录
    /// </summary>
    public UserSession? Login(string username, string password, string? ipAddress = null)
    {
        if (!_isInitialized) return null;

        var user = GetUserByUsername(username);
        if (user == null)
        {
            _auditService?.Log("SYSTEM", AuditActionType.UserLogin, "登录失败", username, "用户不存在", success: false);
            return null;
        }

        // 检查账户锁定
        if (user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.Now)
        {
            _auditService?.Log("SYSTEM", AuditActionType.UserLogin, "登录失败", username, $"账户锁定至 {user.LockedUntil}", success: false);
            return null;
        }

        // 验证密码
        var passwordHash = HashPassword(password, user.Salt);
        if (passwordHash != user.PasswordHash)
        {
            // 增加失败次数
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= 5)
            {
                user.LockedUntil = DateTime.Now.AddMinutes(30);
            }
            UpdateUser(user);

            _auditService?.Log("SYSTEM", AuditActionType.UserLogin, "登录失败", username, "密码错误", success: false);
            return null;
        }

        // 重置失败次数
        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        user.LastLoginAt = DateTime.Now;
        user.LastLoginIp = ipAddress;
        UpdateUser(user);

        // 创建会话
        var effectivePermissions = CalculateEffectivePermissions(user);
        var session = new UserSession
        {
            UserId = user.Id,
            Username = user.Username,
            EffectivePermissions = effectivePermissions,
            IpAddress = ipAddress
        };

        _activeSessions[session.SessionId] = session;

        // 保存会话到数据库
        SaveSession(session);

        _auditService?.Log("SYSTEM", AuditActionType.UserLogin, "登录成功", username, $"会话ID: {session.SessionId}");
        UserLoggedIn?.Invoke(session);

        return session;
    }

    /// <summary>
    /// 用户登出
    /// </summary>
    public void Logout(string sessionId)
    {
        if (_activeSessions.TryRemove(sessionId, out var session))
        {
            // 从数据库删除会话
            lock (_dbLock)
            {
                using var cmd = _connection!.CreateCommand();
                cmd.CommandText = "DELETE FROM UserSessions WHERE SessionId = @SessionId";
                cmd.Parameters.AddWithValue("@SessionId", sessionId);
                cmd.ExecuteNonQuery();
            }

            _auditService?.Log("SYSTEM", AuditActionType.UserLogout, "登出", session.Username);
            UserLoggedOut?.Invoke(session);
        }
    }

    #endregion

    #region Permission Checking

    /// <summary>
    /// 检查权限
    /// </summary>
    public AuthorizationResult CheckPermission(string sessionId, Permission requiredPermission)
    {
        var result = new AuthorizationResult
        {
            RequiredPermission = requiredPermission
        };

        if (!_activeSessions.TryGetValue(sessionId, out var session))
        {
            result.IsAllowed = false;
            result.Message = "会话无效或已过期";
            result.DeniedReason = "InvalidSession";
            return result;
        }

        // 更新活动时间
        session.LastActivityTime = DateTime.Now;
        result.UserPermissions = session.EffectivePermissions;

        // 检查权限
        if ((session.EffectivePermissions & requiredPermission) != requiredPermission)
        {
            result.IsAllowed = false;
            result.Message = $"需要权限: {requiredPermission}";
            result.DeniedReason = "InsufficientPermission";
        }
        else
        {
            result.IsAllowed = true;
            result.Message = "权限检查通过";

            // 检查是否需要电子签名
            if ((requiredPermission & Permission.ElectronicSignature) == Permission.ElectronicSignature)
            {
                result.RequiresElectronicSignature = true;
                if (!session.IsElectronicSignatureValid || 
                    (session.SignatureExpiry.HasValue && session.SignatureExpiry.Value < DateTime.Now))
                {
                    result.IsAllowed = false;
                    result.Message = "需要有效的电子签名";
                    result.DeniedReason = "ElectronicSignatureRequired";
                }
            }
        }

        PermissionChecked?.Invoke(session.Username, requiredPermission, result.IsAllowed);
        return result;
    }

    /// <summary>
    /// 简化权限检查
    /// </summary>
    public bool HasPermission(string sessionId, Permission permission)
    {
        return CheckPermission(sessionId, permission).IsAllowed;
    }

    /// <summary>
    /// 验证电子签名
    /// </summary>
    public bool ValidateElectronicSignature(string sessionId, ElectronicSignatureRequest request)
    {
        if (!_activeSessions.TryGetValue(sessionId, out var session))
        {
            return false;
        }

        // 验证用户密码
        var user = GetUserById(session.UserId);
        if (user == null) return false;

        var passwordHash = HashPassword(request.Password, user.Salt);
        if (passwordHash != user.PasswordHash)
        {
            _auditService?.Log("SYSTEM", AuditActionType.UserLogin, "电子签名验证失败", user.Username, "密码错误");
            return false;
        }

        // 验证成功，更新会话
        session.IsElectronicSignatureValid = true;
        session.SignatureExpiry = DateTime.Now + request.ValidityDuration;

        // 记录签名
        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO ElectronicSignatures (SessionId, UserId, SignedAt, Reason, ValidUntil)
                VALUES (@SessionId, @UserId, @SignedAt, @Reason, @ValidUntil)
            ";
            cmd.Parameters.AddWithValue("@SessionId", sessionId);
            cmd.Parameters.AddWithValue("@UserId", session.UserId);
            cmd.Parameters.AddWithValue("@SignedAt", DateTime.Now.ToString("O"));
            cmd.Parameters.AddWithValue("@Reason", request.Reason);
            cmd.Parameters.AddWithValue("@ValidUntil", session.SignatureExpiry.Value.ToString("O"));
            cmd.ExecuteNonQuery();

            // 更新会话表
            using var updateCmd = _connection.CreateCommand();
            updateCmd.CommandText = @"
                UPDATE UserSessions 
                SET IsElectronicSignatureValid = 1, SignatureExpiry = @SignatureExpiry
                WHERE SessionId = @SessionId
            ";
            updateCmd.Parameters.AddWithValue("@SignatureExpiry", session.SignatureExpiry.Value.ToString("O"));
            updateCmd.Parameters.AddWithValue("@SessionId", sessionId);
            updateCmd.ExecuteNonQuery();
        }

        _auditService?.Log("SYSTEM", AuditActionType.UserLogin, "电子签名验证成功", user.Username, request.Reason);
        return true;
    }

    #endregion

    #region Role Management

    /// <summary>
    /// 创建角色
    /// </summary>
    public Role CreateRole(string name, string description, Permission permissions)
    {
        var role = new Role
        {
            Name = name,
            Description = description,
            Permissions = permissions
        };

        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO Roles (Id, Name, Description, Permissions, IsActive, CreatedAt)
                VALUES (@Id, @Name, @Description, @Permissions, @IsActive, @CreatedAt)
            ";
            cmd.Parameters.AddWithValue("@Id", role.Id);
            cmd.Parameters.AddWithValue("@Name", role.Name);
            cmd.Parameters.AddWithValue("@Description", role.Description);
            cmd.Parameters.AddWithValue("@Permissions", (long)role.Permissions);
            cmd.Parameters.AddWithValue("@IsActive", role.IsActive ? 1 : 0);
            cmd.Parameters.AddWithValue("@CreatedAt", role.CreatedAt.ToString("O"));
            cmd.ExecuteNonQuery();
        }

        _roleCache[role.Id] = role;
        return role;
    }

    /// <summary>
    /// 获取所有角色
    /// </summary>
    public List<Role> GetAllRoles()
    {
        return _roleCache.Values.ToList();
    }

    #endregion

    #region Helper Methods

    private User? GetUserByUsername(string username)
    {
        if (_userCache.TryGetValue(username, out var cachedUser))
        {
            return cachedUser;
        }

        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                SELECT u.Id, u.Username, u.PasswordHash, u.Salt, u.DisplayName, u.Email, 
                       u.IsActive, u.CreatedAt, u.LastLoginAt, u.LastLoginIp, 
                       u.FailedLoginAttempts, u.LockedUntil,
                       GROUP_CONCAT(ur.RoleId) as RoleIds
                FROM Users u
                LEFT JOIN UserRoles ur ON u.Id = ur.UserId
                WHERE u.Username = @Username
                GROUP BY u.Id
            ";
            cmd.Parameters.AddWithValue("@Username", username);

            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                var user = new User
                {
                    Id = reader.GetString(0),
                    Username = reader.GetString(1),
                    PasswordHash = reader.GetString(2),
                    Salt = reader.GetString(3),
                    DisplayName = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                    Email = reader.IsDBNull(5) ? string.Empty : reader.GetString(5),
                    IsActive = reader.GetInt32(6) == 1,
                    CreatedAt = DateTime.Parse(reader.GetString(7)),
                    LastLoginAt = reader.IsDBNull(8) ? null : DateTime.Parse(reader.GetString(8)),
                    LastLoginIp = reader.IsDBNull(9) ? null : reader.GetString(9),
                    FailedLoginAttempts = reader.GetInt32(10),
                    LockedUntil = reader.IsDBNull(11) ? null : DateTime.Parse(reader.GetString(11)),
                    RoleIds = reader.IsDBNull(12) ? new List<string>() : reader.GetString(12).Split(',').ToList()
                };

                _userCache[username] = user;
                return user;
            }
        }

        return null;
    }

    private User? GetUserById(string userId)
    {
        return _userCache.Values.FirstOrDefault(u => u.Id == userId);
    }

    private void UpdateUser(User user)
    {
        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                UPDATE Users 
                SET FailedLoginAttempts = @FailedLoginAttempts, 
                    LockedUntil = @LockedUntil,
                    LastLoginAt = @LastLoginAt,
                    LastLoginIp = @LastLoginIp
                WHERE Id = @Id
            ";
            cmd.Parameters.AddWithValue("@FailedLoginAttempts", user.FailedLoginAttempts);
            cmd.Parameters.AddWithValue("@LockedUntil", user.LockedUntil?.ToString("O") ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@LastLoginAt", user.LastLoginAt?.ToString("O") ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@LastLoginIp", user.LastLoginIp ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@Id", user.Id);
            cmd.ExecuteNonQuery();
        }
    }

    private void LoadRolesToCache()
    {
        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = "SELECT Id, Name, Description, Permissions, IsActive, CreatedAt FROM Roles WHERE IsActive = 1";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var role = new Role
                {
                    Id = reader.GetString(0),
                    Name = reader.GetString(1),
                    Description = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    Permissions = (Permission)reader.GetInt64(3),
                    IsActive = reader.GetInt32(4) == 1,
                    CreatedAt = DateTime.Parse(reader.GetString(5))
                };
                _roleCache[role.Id] = role;
            }
        }
    }

    private Permission CalculateEffectivePermissions(User user)
    {
        Permission permissions = Permission.None;
        foreach (var roleId in user.RoleIds)
        {
            if (_roleCache.TryGetValue(roleId, out var role))
            {
                permissions |= role.Permissions;
            }
        }
        return permissions;
    }

    private void SaveSession(UserSession session)
    {
        lock (_dbLock)
        {
            using var cmd = _connection!.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO UserSessions (SessionId, UserId, LoginTime, LastActivityTime, IpAddress)
                VALUES (@SessionId, @UserId, @LoginTime, @LastActivityTime, @IpAddress)
            ";
            cmd.Parameters.AddWithValue("@SessionId", session.SessionId);
            cmd.Parameters.AddWithValue("@UserId", session.UserId);
            cmd.Parameters.AddWithValue("@LoginTime", session.LoginTime.ToString("O"));
            cmd.Parameters.AddWithValue("@LastActivityTime", session.LastActivityTime.ToString("O"));
            cmd.Parameters.AddWithValue("@IpAddress", session.IpAddress ?? (object)DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    private string GenerateSalt()
    {
        var bytes = new byte[16];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(bytes);
        }
        return Convert.ToHexString(bytes);
    }

    private string HashPassword(string password, string salt)
    {
        using var sha256 = SHA256.Create();
        var combined = password + salt;
        var bytes = Encoding.UTF8.GetBytes(combined);
        var hash = sha256.ComputeHash(bytes);
        return Convert.ToHexString(hash);
    }

    #endregion

    public void Dispose()
    {
        _isDisposed = true;
        _userCache.Clear();
        _roleCache.Clear();
        _activeSessions.Clear();

        lock (_dbLock)
        {
            _connection?.Close();
            _connection?.Dispose();
        }
    }
}

#endregion
