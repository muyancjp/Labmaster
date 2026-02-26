using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Labmaster.Services;
using Labmaster.Models;
using Serilog;

namespace Labmaster.ViewModels;

public enum StepProgramState
{
    Editing,
    Downloading,
    Downloaded,
    Running,
    Paused,
    Completed,
    Aborted
}

public partial class StepControlViewModel : ObservableObject
{
    private readonly ModbusService _device;
    private readonly ExperimentDatabaseService _dbService;
    private readonly ExperimentLifecycleService _lifecycle;
    private readonly ILogger _logger;

    private DispatcherTimer? _monitorTimer;

    [ObservableProperty]
    private StepProgramState _programState = StepProgramState.Editing;

    [ObservableProperty]
    private ObservableCollection<ProgramStepItem> _steps = new();

    [ObservableProperty]
    private int _loopCount = 1;

    [ObservableProperty]
    private string _endAction = "hold";

    [ObservableProperty]
    private string _timeUnit = "min";

    [ObservableProperty]
    private string _estimatedDuration = "预计总时长 ≈ --";

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    private string _downloadProgressText = "";

    [ObservableProperty]
    private int _currentStepIndex = -1;

    [ObservableProperty]
    private string _currentStepDescription = "等待启动";

    [ObservableProperty]
    private string _remainingTimeDisplay = "--:--";

    [ObservableProperty]
    private int _remainingLoops;

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    private double _currentPV;

    [ObservableProperty]
    private double _currentSV;

    [ObservableProperty]
    private double _currentOutput;

    [ObservableProperty]
    private double _deviation;

    [ObservableProperty]
    private string _runStatusText = "等待启动";

    [ObservableProperty]
    private string _runStatusColor = "#6b8299";

    [ObservableProperty]
    private string _heatingStatus = "idle";

    [ObservableProperty]
    private string _runElapsedTime = "00:00:00";

    [ObservableProperty]
    private string _estimatedEndTime = "--:--:--";

    [ObservableProperty]
    private string _associatedExperiment = "无";

    private DateTime _runStartTime;
    private int _totalStepCount;

    public bool CanEditSteps => ProgramState == StepProgramState.Editing 
                             || ProgramState == StepProgramState.Downloaded 
                             || ProgramState == StepProgramState.Completed;

    public bool CanDownload => ProgramState == StepProgramState.Editing 
                            || ProgramState == StepProgramState.Downloaded 
                            || ProgramState == StepProgramState.Completed;

    public bool CanStart => ProgramState == StepProgramState.Downloaded;

    public bool CanStop => ProgramState == StepProgramState.Running 
                       || ProgramState == StepProgramState.Paused;

    public bool CanPause => ProgramState == StepProgramState.Running;

    public bool CanResume => ProgramState == StepProgramState.Paused;

    public bool CanJumpStep => ProgramState == StepProgramState.Running;

    public bool ShowDownloadButton => ProgramState != StepProgramState.Running 
                                  && ProgramState != StepProgramState.Paused 
                                  && ProgramState != StepProgramState.Downloading;

    public bool ShowRunControls => ProgramState == StepProgramState.Running 
                               || ProgramState == StepProgramState.Paused;

    public string RunButtonIcon => (ProgramState == StepProgramState.Running 
                                || ProgramState == StepProgramState.Paused) ? "■" : "▶";

    public string PauseButtonText => ProgramState == StepProgramState.Paused ? "▶ 恢复" : "⏸ 暂停";

    partial void OnProgramStateChanged(StepProgramState value)
    {
        OnPropertyChanged(nameof(CanEditSteps));
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(CanResume));
        OnPropertyChanged(nameof(CanJumpStep));
        OnPropertyChanged(nameof(ShowDownloadButton));
        OnPropertyChanged(nameof(ShowRunControls));
        OnPropertyChanged(nameof(RunButtonIcon));
        OnPropertyChanged(nameof(PauseButtonText));
        UpdateStatusDisplay();
    }

    private void UpdateStatusDisplay()
    {
        switch (ProgramState)
        {
            case StepProgramState.Editing:
                RunStatusText = "编辑中";
                RunStatusColor = "#6b8299";
                break;
            case StepProgramState.Downloading:
                RunStatusText = "⏳ 正在下载到设备...";
                RunStatusColor = "#f39c12";
                break;
            case StepProgramState.Downloaded:
                RunStatusText = "✓ 已下载，点击启动";
                RunStatusColor = "#00b4d8";
                break;
            case StepProgramState.Running:
                RunStatusText = "● 程序运行中";
                RunStatusColor = "#2ecc71";
                break;
            case StepProgramState.Paused:
                RunStatusText = "⏸ 已暂停";
                RunStatusColor = "#f39c12";
                break;
            case StepProgramState.Completed:
                RunStatusText = "✓ 程序已完成";
                RunStatusColor = "#00b4d8";
                break;
            case StepProgramState.Aborted:
                RunStatusText = "✕ 异常中止";
                RunStatusColor = "#e74c3c";
                break;
        }
    }

    public StepControlViewModel(
        ModbusService device,
        ExperimentDatabaseService dbService,
        ExperimentLifecycleService lifecycle,
        ILogger logger)
    {
        _device = device;
        _dbService = dbService;
        _lifecycle = lifecycle;
        _logger = logger;

        Steps.CollectionChanged += (s, e) => OnStepsChanged();
        
        InitializeDefaultSteps();
    }

    private void OnStepsChanged()
    {
        if (ProgramState == StepProgramState.Downloaded)
        {
            ProgramState = StepProgramState.Editing;
            _logger.Debug("步骤已修改，需要重新下载");
        }
        
        UpdateEstimatedDuration();
    }

    private void InitializeDefaultSteps()
    {
        Steps.Clear();
        AddStepWithListener(1, 30.0, 5, false);
        AddStepWithListener(2, 37.0, 30, false);
        AddStepWithListener(3, 42.0, 10, false);
        AddStepWithListener(4, 37.0, 60, false);
        AddStepWithListener(5, 25.0, 0, false);
    }

    private void AddStepWithListener(int stepNumber, double temp, int holdTime, bool isCurrentStep = false)
    {
        var step = new ProgramStepItem
        {
            StepNumber = stepNumber,
            TargetTemperature = temp,
            HoldTime = holdTime,
            IsCurrentStep = isCurrentStep
        };
        step.ValueChanged += OnStepsChanged;
        Steps.Add(step);
    }

    [RelayCommand]
    private void AddStep()
    {
        if (ProgramState != StepProgramState.Editing && ProgramState != StepProgramState.Downloaded && ProgramState != StepProgramState.Completed) return;
        if (Steps.Count >= 16) return;

        double lastTemp = Steps.LastOrDefault()?.TargetTemperature ?? 25.0;
        AddStepWithListener(Steps.Count + 1, lastTemp, 5);
    }

    [RelayCommand]
    private void RemoveStep(ProgramStepItem step)
    {
        if (ProgramState != StepProgramState.Editing && ProgramState != StepProgramState.Downloaded && ProgramState != StepProgramState.Completed) return;
        if (Steps.Count <= 1) return;

        step.ValueChanged -= OnStepsChanged;
        Steps.Remove(step);
        for (int i = 0; i < Steps.Count; i++)
            Steps[i].StepNumber = i + 1;
    }

    [RelayCommand]
    private void MoveStepUp(ProgramStepItem step)
    {
        if (ProgramState != StepProgramState.Editing && ProgramState != StepProgramState.Downloaded && ProgramState != StepProgramState.Completed) return;
        int idx = Steps.IndexOf(step);
        if (idx <= 0) return;
        Steps.Move(idx, idx - 1);
        for (int i = 0; i < Steps.Count; i++)
            Steps[i].StepNumber = i + 1;
    }

    [RelayCommand]
    private void MoveStepDown(ProgramStepItem step)
    {
        if (ProgramState != StepProgramState.Editing && ProgramState != StepProgramState.Downloaded && ProgramState != StepProgramState.Completed) return;
        int idx = Steps.IndexOf(step);
        if (idx < 0 || idx >= Steps.Count - 1) return;
        Steps.Move(idx, idx + 1);
        for (int i = 0; i < Steps.Count; i++)
            Steps[i].StepNumber = i + 1;
    }

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadToDeviceAsync()
    {
        if (ProgramState != StepProgramState.Editing && ProgramState != StepProgramState.Downloaded && ProgramState != StepProgramState.Completed) return;

        ProgramState = StepProgramState.Downloading;
        DownloadProgress = 0;
        DownloadProgressText = "准备下载...";

        try
        {
            int totalOperations = Steps.Count * 2 + 8;
            int completedOps = 0;

            DownloadProgressText = "停止设备...";
            await _device.WriteRegisterAsync(RegisterAddresses.CH1_RUN_STOP, RegisterAddresses.STOP_VALUE);
            await Task.Delay(100);
            completedOps++;
            DownloadProgress = (double)completedOps / totalOperations * 100;

            DownloadProgressText = "设置控制模式...";
            await _device.WriteRegisterAsync(RegisterAddresses.CH1_CONTROL_MODE, RegisterAddresses.CONTROL_MODE_PROGRAM_PID);
            await Task.Delay(50);
            completedOps++;
            DownloadProgress = (double)completedOps / totalOperations * 100;

            ushort timeUnitValue = (ushort)(TimeUnit == "min" ? 0 : 1);
            await _device.WriteRegisterAsync(RegisterAddresses.CH1_TIME_UNIT, timeUnitValue);
            await Task.Delay(50);
            completedOps++;
            DownloadProgress = (double)completedOps / totalOperations * 100;

            for (int i = 0; i < Steps.Count && i < 16; i++)
            {
                var step = Steps[i];
                DownloadProgressText = $"写入步骤 {i + 1}/{Steps.Count}...";

                ushort tempAddr = (ushort)(RegisterAddresses.CH1_STEP_BASE + i * 8);
                short tempValue = (short)(step.TargetTemperature * 10);
                await _device.WriteRegisterAsync(tempAddr, (ushort)tempValue);
                await Task.Delay(30);
                completedOps++;
                DownloadProgress = (double)completedOps / totalOperations * 100;

                ushort timeAddr = (ushort)(tempAddr + 4);
                await _device.WriteRegisterAsync(timeAddr, (ushort)step.HoldTime);
                await Task.Delay(30);
                completedOps++;
                DownloadProgress = (double)completedOps / totalOperations * 100;
            }

            DownloadProgressText = "设置程序参数...";
            await _device.WriteRegisterAsync(RegisterAddresses.CH1_VALID_STEPS, (ushort)(Steps.Count - 1));
            await Task.Delay(50);

            int deviceLoopCount = LoopCount <= 1 ? 0 : LoopCount - 1;
            await _device.WriteRegisterAsync(RegisterAddresses.CH1_LOOP_COUNT, (ushort)deviceLoopCount);
            await Task.Delay(50);

            ushort endActionValue = (ushort)(EndAction == "hold" ? 4 : 5);
            await _device.WriteRegisterAsync(RegisterAddresses.CH1_LINK_PROGRAM, endActionValue);
            await Task.Delay(50);

            await _device.WriteRegisterAsync(RegisterAddresses.CH1_START_PATTERN, 0);
            await Task.Delay(30);
            await _device.WriteRegisterAsync(RegisterAddresses.CH1_START_STEP, 0);
            await Task.Delay(30);

            DownloadProgress = 100;
            DownloadProgressText = "下载完成 ✓";

            ProgramState = StepProgramState.Downloaded;

            _logger.Information("程序下载完成: {Count}步, 循环{Loop}次, 结束动作={End}",
                Steps.Count, LoopCount, EndAction);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "程序下载失败");
            DownloadProgressText = "下载失败: " + ex.Message;
            ProgramState = StepProgramState.Editing;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        if (ProgramState != StepProgramState.Downloaded) return;

        try
        {
            if (_lifecycle.CurrentExperiment == null)
            {
                var quickExp = new Experiment
                {
                    Name = $"多段程序 {DateTime.Now:MM-dd HH:mm}",
                    ControlMode = "step",
                    Operator = "系统",
                    Status = "pending",
                    CreatedAt = DateTime.Now
                };
                quickExp.Id = _dbService.CreateExperiment(quickExp);
                _lifecycle.AttachExperiment(quickExp);
                
                _logger.Information("自动创建多段程序实验: {Id}", quickExp.Id);
            }
            
            _runStartTime = DateTime.Now;
            _totalStepCount = Steps.Count;
            
            await _device.WriteRegisterAsync(
                RegisterAddresses.CH1_RUN_STOP,
                RegisterAddresses.RUN_VALUE);
            
            ProgramState = StepProgramState.Running;
            CurrentStepIndex = 0;
            ProgressPercent = 0;
            
            HeatingStatus = "heating";
            UpdateCurrentStepHighlight(0);
            CalculateEstimatedEndTime();
            StartMonitoring();
            
            AssociatedExperiment = _lifecycle.CurrentExperiment?.Name ?? "无";
            
            _lifecycle.OnDeviceStarted();
            
            _logger.Information("多段程序已启动, 步骤数={Count}, 循环={Loop}", 
                Steps.Count, LoopCount);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "启动程序失败");
            ProgramState = StepProgramState.Downloaded;
            CurrentStepDescription = "启动失败: " + ex.Message;
        }
    }

    [RelayCommand]
    private async Task TogglePauseAsync()
    {
        if (ProgramState == StepProgramState.Running)
        {
            await PauseAsync();
        }
        else if (ProgramState == StepProgramState.Paused)
        {
            await ResumeAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private async Task StopAsync()
    {
        if (ProgramState != StepProgramState.Running && ProgramState != StepProgramState.Paused) return;

        try
        {
            await _device.WriteRegisterAsync(
                RegisterAddresses.CH1_RUN_STOP,
                RegisterAddresses.STOP_VALUE);

            StopMonitoring();

            ProgramState = StepProgramState.Editing;
            CurrentStepIndex = -1;
            HeatingStatus = "idle";
            ClearCurrentStepHighlight();

            _lifecycle.OnDeviceStopped(isAutoComplete: false);

            _logger.Information("用户手动停止程序");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "停止程序失败");
            StopMonitoring();
            ProgramState = StepProgramState.Editing;
        }
    }

    private async Task PauseAsync()
    {
        try
        {
            await _device.WriteRegisterAsync(
                RegisterAddresses.CH1_RUN_STOP,
                RegisterAddresses.PAUSE_VALUE);

            ProgramState = StepProgramState.Paused;
            _lifecycle.OnDevicePaused();
            _logger.Information("程序已暂停, 当前Step={Step}", CurrentStepIndex + 1);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "暂停失败");
        }
    }

    private async Task ResumeAsync()
    {
        try
        {
            await _device.WriteRegisterAsync(
                RegisterAddresses.CH1_RUN_STOP,
                RegisterAddresses.RUN_VALUE);

            ProgramState = StepProgramState.Running;
            _lifecycle.OnDeviceResumed();
            _logger.Information("程序已恢复");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "恢复失败");
        }
    }

    [RelayCommand(CanExecute = nameof(CanJumpStep))]
    private async Task JumpStepAsync()
    {
        try
        {
            await _device.WriteRegisterAsync(
                RegisterAddresses.CH1_RUN_STOP,
                RegisterAddresses.JUMP_STEP_VALUE);

            _logger.Information("跳步骤: 从Step {From}", CurrentStepIndex + 1);

            await Task.Delay(200);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "跳步骤失败");
        }
    }

    private DeviceProgramConfig BuildDeviceConfig()
    {
        var config = new DeviceProgramConfig
        {
            ValidStepCount = Steps.Count,
            LoopCount = LoopCount <= 1 ? 0 : LoopCount - 1,
            EndAction = EndAction == "hold" ? 4 : 5,
            TimeUnit = TimeUnit == "min" ? 0 : 1,
            StartStep = 0,
            StartRamp = 0
        };

        foreach (var step in Steps)
        {
            config.Steps.Add(new DeviceProgramStep
            {
                StepNumber = step.StepNumber - 1,
                TargetTemperature = step.TargetTemperature,
                HoldTime = step.HoldTime
            });
        }

        return config;
    }

    private void UpdateCurrentStepHighlight(int stepIndex)
    {
        for (int i = 0; i < Steps.Count; i++)
        {
            Steps[i].IsCurrentStep = (i == stepIndex);
        }
    }

    private void ClearCurrentStepHighlight()
    {
        foreach (var step in Steps)
            step.IsCurrentStep = false;
    }

    private void StartMonitoring()
    {
        StopMonitoring();
        
        _monitorTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _monitorTimer.Tick += OnMonitorTick;
        _monitorTimer.Start();
        
        _logger.Debug("监控轮询已启动");
    }

    private void StopMonitoring()
    {
        if (_monitorTimer != null)
        {
            _monitorTimer.Tick -= OnMonitorTick;
            _monitorTimer.Stop();
            _monitorTimer = null;
            _logger.Debug("监控轮询已停止");
        }
    }

    private bool _isPolling = false;
    private int _commErrorCount = 0;

    private async void OnMonitorTick(object? sender, EventArgs e)
    {
        if (_isPolling) return;
        if (ProgramState != StepProgramState.Running && ProgramState != StepProgramState.Paused) return;
        
        _isPolling = true;
        
        try
        {
            await PollDeviceStatusAsync();
        }
        catch (Exception ex)
        {
            _commErrorCount++;
            _logger.Warning(ex, "轮询异常, 连续失败{Count}次", _commErrorCount);
            
            if (_commErrorCount >= 3)
            {
                _logger.Error("通讯连续失败{Count}次, 中止程序", _commErrorCount);
                await HandleFatalErrorAsync("RS485通讯连续失败3次");
            }
        }
        finally
        {
            _isPolling = false;
        }
    }

    private async Task HandleFatalErrorAsync(string reason)
    {
        try
        {
            await _device.WriteRegisterAsync(
                RegisterAddresses.CH1_RUN_STOP,
                RegisterAddresses.STOP_VALUE);
        }
        catch { }
        
        StopMonitoring();
        
        ProgramState = StepProgramState.Aborted;
        CurrentStepIndex = -1;
        CurrentStepDescription = $"异常中止: {reason}";
        ClearCurrentStepHighlight();
        
        _lifecycle.OnDeviceError(reason);
        
        _logger.Error("程序异常中止: {Reason}", reason);
    }

    private async Task HandleProgramCompletedAsync(int programStatus)
    {
        StopMonitoring();
        
        bool isHolding = (programStatus & 0x01) != 0;
        bool isStopped = (programStatus & 0x04) != 0;
        
        ProgramState = StepProgramState.Completed;
        CurrentStepIndex = -1;
        ProgressPercent = 100;
        ClearCurrentStepHighlight();
        
        if (isHolding)
        {
            CurrentStepDescription = "程序完成，保持末段温度中";
            HeatingStatus = "stable";
            _logger.Information("程序自然结束: 保持末段温度 {Temp}°C", CurrentSV);
        }
        else
        {
            CurrentStepDescription = "程序完成，输出已关闭";
            HeatingStatus = "idle";
            _logger.Information("程序自然结束: 输出已关闭");
        }
        
        _lifecycle.OnDeviceStopped(isAutoComplete: true);
    }

    private async Task PollDeviceStatusAsync()
    {
        var pvRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_PV);
        var svRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_SV);
        var outRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_OUT1);
        
        CurrentPV = (short)pvRaw / 10.0;
        CurrentSV = (short)svRaw / 10.0;
        CurrentOutput = outRaw / 10.0;
        Deviation = Math.Round(CurrentPV - CurrentSV, 1);
        
        var stepRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_STEP);
        var remainMinRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_REMAIN_MIN);
        var remainSecRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_REMAIN_SEC);
        var remainLoopRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_REMAIN_LOOP);
        var progStatusRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_PROGRAM_STATUS);
        var dynamicSvRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_DYNAMIC_TARGET);
        var runStopRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_RUN_STOP);
        var inputStatusRaw = await _device.ReadRegisterAsync(RegisterAddresses.CH1_INPUT_STATUS);
        
        _commErrorCount = 0;
        
        bool sensorFault = (inputStatusRaw & 0x08) != 0;
        if (sensorFault)
        {
            _logger.Error("检测到传感器故障! 输入状态=0x{Status:X4}", inputStatusRaw);
            await HandleFatalErrorAsync("传感器故障 (断线或异常)");
            return;
        }
        
        bool isProgramEnd = (progStatusRaw & 0x01) != 0
                         || (progStatusRaw & 0x04) != 0
                         || runStopRaw == RegisterAddresses.PROG_END_VALUE;
        
        if (isProgramEnd)
        {
            _logger.Information("检测到程序自然结束, ProgramStatus=0x{Status:X4}, RunStop={RS}", 
                progStatusRaw, runStopRaw);
            await HandleProgramCompletedAsync(progStatusRaw);
            return;
        }
        
        bool hwPaused = (progStatusRaw & 0x02) != 0;
        if (hwPaused && ProgramState == StepProgramState.Running)
        {
            ProgramState = StepProgramState.Paused;
            _logger.Warning("检测到硬件侧暂停 (可能由外部事件触发)");
        }
        else if (!hwPaused && ProgramState == StepProgramState.Paused)
        {
            ProgramState = StepProgramState.Running;
            _logger.Warning("检测到硬件侧恢复");
        }
        
        int deviceStep = (int)stepRaw;
        if (deviceStep != CurrentStepIndex && deviceStep >= 0 && deviceStep < Steps.Count)
        {
            _logger.Information("步骤切换: {From} → {To}", CurrentStepIndex + 1, deviceStep + 1);
            CurrentStepIndex = deviceStep;
            UpdateCurrentStepHighlight(deviceStep);
        }
        
        RemainingTimeDisplay = $"{remainMinRaw:D2}:{remainSecRaw:D2}";
        RemainingLoops = (int)remainLoopRaw;
        
        if (CurrentStepIndex >= 0 && CurrentStepIndex < Steps.Count)
        {
            var curStep = Steps[CurrentStepIndex];
            string unit = TimeUnit == "min" ? "min" : "s";
            
            double dynamicSV = (short)dynamicSvRaw / 10.0;
            bool isRamping = Math.Abs(dynamicSV - curStep.TargetTemperature) > 0.3;
            
            if (isRamping)
            {
                CurrentStepDescription =
                    $"Step {CurrentStepIndex + 1}/{Steps.Count}: " +
                    $"→ {curStep.TargetTemperature:F1}°C (升温中 {dynamicSV:F1}°C)";
            }
            else
            {
                CurrentStepDescription =
                    $"Step {CurrentStepIndex + 1}/{Steps.Count}: " +
                    $"{curStep.TargetTemperature:F1}°C 保持中, 剩余 {remainMinRaw}:{remainSecRaw:D2}";
            }
        }
        
        var elapsed = DateTime.Now - _runStartTime;
        RunElapsedTime = $"{(int)elapsed.TotalHours:D2}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
        
        CalculateProgress(deviceStep, (int)remainLoopRaw);
        
        if (Math.Abs(Deviation) < 0.5)
            HeatingStatus = "stable";
        else if (CurrentPV < CurrentSV)
            HeatingStatus = "heating";
        else
            HeatingStatus = "cooling";
    }

    private void CalculateProgress(int currentStep, int remainingLoops)
    {
        if (_totalStepCount <= 0) { ProgressPercent = 0; return; }

        double stepProgress = (double)currentStep / _totalStepCount;

        int totalLoops = LoopCount <= 1 ? 1 : LoopCount;
        int completedLoops = totalLoops - remainingLoops - 1;
        if (completedLoops < 0) completedLoops = 0;

        double loopProgress = (double)completedLoops / totalLoops;
        double inLoopProgress = stepProgress / totalLoops;

        ProgressPercent = Math.Min(100, (loopProgress + inLoopProgress) * 100);
    }

    private void UpdateHeatingStatus()
    {
        if (Math.Abs(Deviation) < 0.5)
            HeatingStatus = "stable";
        else if (CurrentPV < CurrentSV)
            HeatingStatus = "heating";
        else
            HeatingStatus = "cooling";
    }

    private void UpdateEstimatedDuration()
    {
        int totalTime = Steps.Sum(s => s.HoldTime);

        if (TimeUnit == "min")
        {
            int hours = totalTime / 60;
            int mins = totalTime % 60;
            EstimatedDuration = hours > 0
                ? $"共 {Steps.Count} 段 · 预计保持时长 ≈ {hours}h {mins}min"
                : $"共 {Steps.Count} 段 · 预计保持时长 ≈ {mins}min";
        }
        else
        {
            EstimatedDuration = $"共 {Steps.Count} 段 · 预计保持时长 ≈ {totalTime}s";
        }
    }

    private void CalculateEstimatedEndTime()
    {
        int totalMinutes = TimeUnit == "min"
            ? Steps.Sum(s => s.HoldTime)
            : Steps.Sum(s => s.HoldTime) / 60;

        double totalTempChange = 0;
        double prevTemp = CurrentPV;
        foreach (var step in Steps)
        {
            totalTempChange += Math.Abs(step.TargetTemperature - prevTemp);
            prevTemp = step.TargetTemperature;
        }

        int rampMinutes = (int)(totalTempChange / 2.0);

        var endTime = DateTime.Now.AddMinutes(totalMinutes + rampMinutes);
        EstimatedEndTime = endTime.ToString("HH:mm:ss");
    }

    [RelayCommand]
    private void LoadTemplate(string templateName)
    {
        if (ProgramState != StepProgramState.Editing && ProgramState != StepProgramState.Downloaded && ProgramState != StepProgramState.Completed) return;

        Steps.Clear();

        switch (templateName)
        {
            case "热休克":
                AddStepWithListener(1, 37.0, 30);
                AddStepWithListener(2, 42.0, 10);
                AddStepWithListener(3, 37.0, 60);
                break;

            case "梯度升温":
                AddStepWithListener(1, 25.0, 5);
                AddStepWithListener(2, 30.0, 10);
                AddStepWithListener(3, 37.0, 15);
                AddStepWithListener(4, 42.0, 10);
                AddStepWithListener(5, 25.0, 0);
                break;

            case "低温保存":
                AddStepWithListener(1, 37.0, 10);
                AddStepWithListener(2, 4.0, 60);
                AddStepWithListener(3, 37.0, 30);
                break;

            default:
                InitializeDefaultSteps();
                break;
        }

        UpdateEstimatedDuration();
        ProgramState = StepProgramState.Editing;
        _logger.Information("加载模板: {Name}", templateName);
    }

    public void Cleanup()
    {
        StopMonitoring();
    }
}

public partial class ProgramStepItem : ObservableObject
{
    [ObservableProperty]
    private int _stepNumber;

    [ObservableProperty]
    private double _targetTemperature;

    [ObservableProperty]
    private double _rampRate;

    [ObservableProperty]
    private int _holdTime;

    [ObservableProperty]
    private bool _isCurrentStep;

    public event Action? ValueChanged;

    partial void OnTargetTemperatureChanged(double value) => ValueChanged?.Invoke();
    partial void OnHoldTimeChanged(int value) => ValueChanged?.Invoke();
}
