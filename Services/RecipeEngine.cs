namespace Labmaster.Services;

/// <summary>
/// 步骤类型
/// </summary>
public enum StepType
{
    Ramp,           // 斜坡升温/降温
    Hold,           // 保温
    Jump,           // 跳转到指定步骤
    End             // 结束
}

/// <summary>
/// 程序步骤定义
/// </summary>
public class ProgramStep
{
    public int StepNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public StepType Type { get; set; }
    
    // Ramp 参数
    public double? TargetTemperature { get; set; }
    public double? RampRate { get; set; }  // °C/min
    
    // Hold 参数
    public TimeSpan? HoldTime { get; set; }
    
    // 超时参数
    public TimeSpan? StepTimeout { get; set; }
    public TimeSpan? RampTimeout { get; set; }
    
    // 容错参数
    public double TemperatureTolerance { get; set; } = 1.0;  // °C
    public TimeSpan? SoakTime { get; set; }  // 温度稳定时间
    
    // 跳转参数
    public int? JumpToStep { get; set; }
    public int? JumpCondition { get; set; }
    
    // 步骤选项
    public bool ContinueOnAlarm { get; set; } = false;
    public bool SkipOnTimeout { get; set; } = false;
}

/// <summary>
/// 配方（程序）定义
/// </summary>
public class Recipe
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<ProgramStep> Steps { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? ModifiedAt { get; set; }
    public bool IsTemplate { get; set; } = false;
}

/// <summary>
/// 步骤执行状态
/// </summary>
public enum StepExecutionState
{
    Pending,        // 等待执行
    RampToTarget,   // 斜坡升温中
    Soaking,        // 温度稳定中
    Holding,        // 保温中
    Completed,      // 完成
    Timeout,        // 超时
    Failed          // 失败
}

/// <summary>
/// 步骤执行上下文
/// </summary>
public class StepExecutionContext
{
    public ProgramStep Step { get; set; } = null!;
    public StepExecutionState State { get; set; } = StepExecutionState.Pending;
    public DateTime StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public TimeSpan ElapsedTime => DateTime.Now - StartTime;
    public double StartTemperature { get; set; }
    public double CurrentTargetTemperature { get; set; }
    public TimeSpan? RemainingHoldTime { get; set; }
    public string? FailureReason { get; set; }
}

/// <summary>
/// 程序执行状态
/// </summary>
public enum RecipeExecutionState
{
    Idle,           // 空闲
    Starting,       // 启动中
    Running,        // 运行中
    Paused,         // 暂停
    Completed,      // 完成
    Stopped,        // 停止
    Failed          // 失败
}

/// <summary>
/// 程序执行上下文
/// </summary>
public class RecipeExecutionContext
{
    public string RecipeId { get; set; } = string.Empty;
    public string RecipeName { get; set; } = string.Empty;
    public RecipeExecutionState State { get; set; } = RecipeExecutionState.Idle;
    public int CurrentStepIndex { get; set; } = -1;
    public StepExecutionContext? CurrentStepContext { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public TimeSpan TotalElapsed => DateTime.Now - StartTime;
    public List<StepExecutionContext> StepHistory { get; set; } = new();
}

/// <summary>
/// 配方引擎配置
/// </summary>
public class RecipeEngineConfig
{
    public int UpdateIntervalMs { get; set; } = 200;
    public double DefaultRampRate { get; set; } = 10.0;  // °C/min
    public TimeSpan DefaultStepTimeout { get; set; } = TimeSpan.FromHours(1);
    public TimeSpan DefaultRampTimeout { get; set; } = TimeSpan.FromMinutes(30);
    public TimeSpan DefaultSoakTime { get; set; } = TimeSpan.FromMinutes(1);
    public double DefaultTemperatureTolerance { get; set; } = 1.0;
}

/// <summary>
/// 配方引擎 - 管理程序步骤的顺序执行
/// </summary>
public class RecipeEngine : IDisposable
{
    private readonly RecipeEngineConfig _config;
    private readonly ModbusDeviceService _deviceService;
    private readonly InterlockService? _interlockService;
    private readonly AbnormalResponseService? _responseService;
    private readonly DataLoggerService? _dataLogger;
    
    private Recipe? _currentRecipe;
    private RecipeExecutionContext? _executionContext;
    private CancellationTokenSource? _cts;
    private Task? _executionTask;
    private readonly object _lock = new();
    private bool _isDisposed = false;

    public event Action<RecipeExecutionContext>? RecipeStarted;
    public event Action<RecipeExecutionContext>? RecipeCompleted;
    public event Action<RecipeExecutionContext, string>? RecipeFailed;
    public event Action<RecipeExecutionContext>? RecipeStopped;
    public event Action<StepExecutionContext>? StepStarted;
    public event Action<StepExecutionContext>? StepCompleted;
    public event Action<StepExecutionContext, string>? StepFailed;
    public event Action<double>? TargetTemperatureChanged;
    public event Action<string>? ErrorOccurred;

    public RecipeExecutionState CurrentState => _executionContext?.State ?? RecipeExecutionState.Idle;
    public RecipeExecutionContext? ExecutionContext => _executionContext;
    public bool IsRunning => CurrentState == RecipeExecutionState.Running;

    public RecipeEngine(
        RecipeEngineConfig config,
        ModbusDeviceService deviceService,
        InterlockService? interlockService = null,
        AbnormalResponseService? responseService = null,
        DataLoggerService? dataLogger = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
        _interlockService = interlockService;
        _responseService = responseService;
        _dataLogger = dataLogger;

        // 订阅异常响应
        if (_responseService != null)
        {
            _responseService.ResponseTriggered += OnAbnormalResponseTriggered;
        }
    }

    /// <summary>
    /// 加载配方
    /// </summary>
    public void LoadRecipe(Recipe recipe)
    {
        lock (_lock)
        {
            if (IsRunning)
            {
                throw new InvalidOperationException("程序运行中，无法加载新配方");
            }

            _currentRecipe = recipe;
            _executionContext = null;
        }
    }

    /// <summary>
    /// 启动程序
    /// </summary>
    public async Task<bool> StartAsync()
    {
        lock (_lock)
        {
            if (_currentRecipe == null)
            {
                ErrorOccurred?.Invoke("未加载配方");
                return false;
            }

            if (IsRunning)
            {
                ErrorOccurred?.Invoke("程序已在运行");
                return false;
            }

            // 检查联锁
            if (_interlockService != null)
            {
                var checkResult = _interlockService.CanExecuteStart(_deviceService.DeviceId);
                if (!checkResult.IsAllowed)
                {
                    ErrorOccurred?.Invoke($"联锁检查失败: {checkResult.Reason}");
                    return false;
                }
            }

            // 初始化执行上下文
            _executionContext = new RecipeExecutionContext
            {
                RecipeId = _currentRecipe.Id,
                RecipeName = _currentRecipe.Name,
                State = RecipeExecutionState.Starting,
                CurrentStepIndex = -1,
                StartTime = DateTime.Now
            };

            _cts = new CancellationTokenSource();
            _executionTask = Task.Run(() => ExecuteRecipeAsync(_cts.Token));
        }

        return true;
    }

    /// <summary>
    /// 停止程序
    /// </summary>
    public async Task StopAsync()
    {
        lock (_lock)
        {
            if (!IsRunning) return;

            _cts?.Cancel();
            _executionContext!.State = RecipeExecutionState.Stopped;
        }

        if (_executionTask != null)
        {
            try
            {
                await _executionTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        RecipeStopped?.Invoke(_executionContext!);
    }

    /// <summary>
    /// 暂停程序
    /// </summary>
    public void Pause()
    {
        lock (_lock)
        {
            if (!IsRunning) return;

            _executionContext!.State = RecipeExecutionState.Paused;
        }
    }

    /// <summary>
    /// 继续程序
    /// </summary>
    public void Resume()
    {
        lock (_lock)
        {
            if (_executionContext?.State != RecipeExecutionState.Paused) return;

            _executionContext.State = RecipeExecutionState.Running;
        }
    }

    /// <summary>
    /// 执行配方主循环
    /// </summary>
    private async Task ExecuteRecipeAsync(CancellationToken cancellationToken)
    {
        if (_currentRecipe == null || _executionContext == null) return;

        try
        {
            _executionContext.State = RecipeExecutionState.Running;
            RecipeStarted?.Invoke(_executionContext);

            // 依次执行每个步骤
            for (int i = 0; i < _currentRecipe.Steps.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested) break;

                // 检查联锁
                if (CheckInterlockAndStop())
                {
                    FailRecipe("联锁触发，程序停止");
                    return;
                }

                // 检查暂停
                while (_executionContext.State == RecipeExecutionState.Paused)
                {
                    await Task.Delay(100, cancellationToken);
                }

                _executionContext.CurrentStepIndex = i;
                var step = _currentRecipe.Steps[i];

                // 执行步骤
                var stepContext = await ExecuteStepAsync(step, cancellationToken);
                _executionContext.StepHistory.Add(stepContext);

                // 检查步骤结果
                if (stepContext.State == StepExecutionState.Failed)
                {
                    FailRecipe($"步骤 {step.StepNumber} 失败: {stepContext.FailureReason}");
                    return;
                }

                if (stepContext.State == StepExecutionState.Timeout && !step.SkipOnTimeout)
                {
                    FailRecipe($"步骤 {step.StepNumber} 超时");
                    return;
                }
            }

            // 完成
            _executionContext.State = RecipeExecutionState.Completed;
            _executionContext.EndTime = DateTime.Now;
            RecipeCompleted?.Invoke(_executionContext);
        }
        catch (OperationCanceledException)
        {
            _executionContext!.State = RecipeExecutionState.Stopped;
        }
        catch (Exception ex)
        {
            FailRecipe($"执行异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 执行单个步骤
    /// </summary>
    private async Task<StepExecutionContext> ExecuteStepAsync(ProgramStep step, CancellationToken cancellationToken)
    {
        var context = new StepExecutionContext
        {
            Step = step,
            State = StepExecutionState.Pending,
            StartTime = DateTime.Now,
            StartTemperature = _deviceService.CurrentState == DeviceWorkingState.Running 
                ? _lastKnownTemperature 
                : 25.0
        };

        StepStarted?.Invoke(context);
        context.State = StepExecutionState.RampToTarget;

        try
        {
            switch (step.Type)
            {
                case StepType.Ramp:
                    await ExecuteRampStepAsync(context, cancellationToken);
                    break;
                case StepType.Hold:
                    await ExecuteHoldStepAsync(context, cancellationToken);
                    break;
                case StepType.Jump:
                    ExecuteJumpStep(context);
                    break;
                case StepType.End:
                    context.State = StepExecutionState.Completed;
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            context.State = StepExecutionState.Failed;
            context.FailureReason = ex.Message;
            StepFailed?.Invoke(context, ex.Message);
        }

        context.EndTime = DateTime.Now;
        StepCompleted?.Invoke(context);
        return context;
    }

    /// <summary>
    /// 执行 Ramp 步骤
    /// </summary>
    private async Task ExecuteRampStepAsync(StepExecutionContext context, CancellationToken cancellationToken)
    {
        var step = context.Step;
        var targetTemp = step.TargetTemperature ?? throw new InvalidOperationException("Ramp步骤需要目标温度");
        var rampRate = step.RampRate ?? _config.DefaultRampRate;
        var timeout = step.RampTimeout ?? _config.DefaultRampTimeout;

        context.CurrentTargetTemperature = targetTemp;
        TargetTemperatureChanged?.Invoke(targetTemp);

        // 写入目标温度
        await _deviceService.WriteTargetTemperatureAsync(targetTemp);

        var startTime = DateTime.Now;
        var tolerance = step.TemperatureTolerance;

        while (!cancellationToken.IsCancellationRequested)
        {
            // 检查超时
            if (DateTime.Now - startTime > timeout)
            {
                context.State = StepExecutionState.Timeout;
                return;
            }

            // 检查联锁
            if (CheckInterlockAndStop())
            {
                throw new InvalidOperationException("联锁触发");
            }

            // 获取当前温度
            var currentTemp = _lastKnownTemperature;

            // 检查是否到达目标
            if (Math.Abs(currentTemp - targetTemp) <= tolerance)
            {
                // 进入 soak 阶段
                context.State = StepExecutionState.Soaking;
                var soakTime = step.SoakTime ?? _config.DefaultSoakTime;
                await Task.Delay(soakTime, cancellationToken);
                
                context.State = StepExecutionState.Completed;
                return;
            }

            await Task.Delay(_config.UpdateIntervalMs, cancellationToken);
        }
    }

    /// <summary>
    /// 执行 Hold 步骤
    /// </summary>
    private async Task ExecuteHoldStepAsync(StepExecutionContext context, CancellationToken cancellationToken)
    {
        var step = context.Step;
        var holdTime = step.HoldTime ?? throw new InvalidOperationException("Hold步骤需要保温时间");
        var timeout = step.StepTimeout ?? _config.DefaultStepTimeout;

        context.RemainingHoldTime = holdTime;
        context.State = StepExecutionState.Holding;

        var startTime = DateTime.Now;
        var holdStartTime = DateTime.Now;
        var tolerance = step.TemperatureTolerance;

        while (!cancellationToken.IsCancellationRequested)
        {
            // 检查总超时
            if (DateTime.Now - startTime > timeout)
            {
                context.State = StepExecutionState.Timeout;
                return;
            }

            // 检查联锁
            if (CheckInterlockAndStop())
            {
                throw new InvalidOperationException("联锁触发");
            }

            // 获取当前温度
            var currentTemp = _lastKnownTemperature;
            var targetTemp = context.CurrentTargetTemperature;

            // 检查温度是否在范围内
            if (Math.Abs(currentTemp - targetTemp) > tolerance * 2)
            {
                // 温度偏离，重新开始计时
                holdStartTime = DateTime.Now;
            }

            // 检查保温时间
            var elapsedHoldTime = DateTime.Now - holdStartTime;
            context.RemainingHoldTime = holdTime - elapsedHoldTime;

            if (elapsedHoldTime >= holdTime)
            {
                context.State = StepExecutionState.Completed;
                return;
            }

            await Task.Delay(_config.UpdateIntervalMs, cancellationToken);
        }
    }

    /// <summary>
    /// 执行 Jump 步骤
    /// </summary>
    private void ExecuteJumpStep(StepExecutionContext context)
    {
        var step = context.Step;
        if (step.JumpToStep.HasValue)
        {
            // 修改当前步骤索引（减1是因为外层循环会+1）
            _executionContext!.CurrentStepIndex = step.JumpToStep.Value - 2;
        }
        context.State = StepExecutionState.Completed;
    }

    /// <summary>
    /// 检查联锁并自动停止
    /// </summary>
    private bool CheckInterlockAndStop()
    {
        if (_interlockService == null) return false;

        if (_interlockService.ShouldAutoStop(_deviceService.DeviceId))
        {
            _ = Task.Run(async () => await _deviceService.StopRunAsync());
            return true;
        }

        return false;
    }

    /// <summary>
    /// 处理异常响应
    /// </summary>
    private void OnAbnormalResponseTriggered(AbnormalCondition condition, ResponsePolicy policy)
    {
        if (_executionContext == null) return;

        // 根据策略决定是否停止程序
        switch (policy)
        {
            case ResponsePolicy.StopOperation:
            case ResponsePolicy.EmergencyStop:
            case ResponsePolicy.LockDevice:
                _ = Task.Run(async () => 
                {
                    await StopAsync();
                    FailRecipe($"异常响应触发停止: {condition}");
                });
                break;
        }
    }

    /// <summary>
    /// 标记程序失败
    /// </summary>
    private void FailRecipe(string reason)
    {
        if (_executionContext == null) return;

        _executionContext.State = RecipeExecutionState.Failed;
        _executionContext.EndTime = DateTime.Now;
        RecipeFailed?.Invoke(_executionContext, reason);
    }

    private double _lastKnownTemperature = 25.0;

    /// <summary>
    /// 更新当前温度（由外部调用）
    /// </summary>
    public void UpdateCurrentTemperature(double temperature)
    {
        _lastKnownTemperature = temperature;
    }

    public void Dispose()
    {
        _isDisposed = true;
        _cts?.Cancel();
        _executionTask?.Wait(TimeSpan.FromSeconds(5));
        _cts?.Dispose();
    }
}
