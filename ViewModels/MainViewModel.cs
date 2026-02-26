using System.IO.Ports;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Labmaster.Messages;
using Labmaster.Models;
using Labmaster.Services;
using MicroscopeTempController.Models;
using MicroscopeTempController.Services;
using Serilog;

namespace Labmaster.ViewModels;

public partial class MainViewModel : ViewModelBase, IDisposable
{
    private IModbusService? _modbusService;
    private ExperimentDatabaseService? _databaseService;
    private ExperimentLifecycleService? _lifecycleService;
    private long? _currentExperimentId = null;
    private string _loggingMode = "Manual";
    private int? _currentSegmentIndex = null;

    private DateTime? _experimentStartTime = null;
    private System.Windows.Threading.DispatcherTimer? _elapsedTimer = null;
    private Experiment? _currentRunningExperiment = null;

    [ObservableProperty]
    private bool _isExperimentRunning = false;

    [ObservableProperty]
    private string _currentExperimentName = "";

    [ObservableProperty]
    private string _experimentElapsedTime = "00:00:00";

    [ObservableProperty]
    private string _topBarExperimentInfo = "";

    [ObservableProperty]
    private bool _canCreateExperiment = false;

    public List<double> XValues { get; } = new();
    public List<double> CurrentHistory { get; } = new();
    public List<double> TargetHistory { get; } = new();

    public Action? PlotUpdateAction { get; set; }

    public List<string> AvailablePorts { get; } = new();

    [ObservableProperty]
    private double _currentTemperature;

    [ObservableProperty]
    private double _targetTemperature;

    [ObservableProperty]
    private double _power;

    [ObservableProperty]
    private string _status = "待机";

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private bool _isDeviceConnected;

    [ObservableProperty]
    private string _deviceStatus = "未连接";

    [ObservableProperty]
    private double _setpointTemperature = 100.0;

    [ObservableProperty]
    private double _rampRate = 10.0;

    [ObservableProperty]
    private double _rampStartTemp = 25.0;

    [ObservableProperty]
    private double _rampEndTemp = 100.0;

    [ObservableProperty]
    private DeviceProfile _currentProfile = new();

    [ObservableProperty]
    private ControlMode _currentMode = ControlMode.DirectSet;

    [ObservableProperty]
    private bool _useSimulation = true;

    [ObservableProperty]
    private int _currentStep;

    [ObservableProperty]
    private string _selectedPortName = "COM1";

    [ObservableProperty]
    private int _selectedBaudRate = 9600;

    [ObservableProperty]
    private object? _currentView;

    [ObservableProperty]
    private string _currentPageName = "Manual";

    [ObservableProperty]
    private string _connectionStatus = "未连接";

    public double YAxisMin => CurrentProfile.SafeMinTemp - 10;
    public double YAxisMax => CurrentProfile.SafeMaxTemp + 20;

    public ModbusService GetModbusService()
    {
        if (_modbusService is not ModbusService service)
        {
            throw new InvalidOperationException("ModbusService is not available");
        }
        return service;
    }

    public MainViewModel(IModbusService modbusService, ExperimentDatabaseService databaseService, ExperimentLifecycleService? lifecycleService = null)
    {
        _modbusService = modbusService ?? throw new ArgumentNullException(nameof(modbusService));
        _databaseService = databaseService ?? throw new ArgumentNullException(nameof(databaseService));
        _lifecycleService = lifecycleService ?? new ExperimentLifecycleService(_databaseService, Serilog.Log.Logger);

        _modbusService.ConnectionChanged += OnConnectionChanged;
        _modbusService.ErrorOccurred += OnModbusError;
        _modbusService.DataReceived += OnModbusDataReceived;

        _lifecycleService.EndDialogRequested += OnEndDialogRequested;
        _lifecycleService.ExperimentStatusChanged += OnExperimentStatusChanged;

        WeakReferenceMessenger.Default.Register<ExperimentStatusChangedMessage>(this, (r, m) =>
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                if (m.NewStatus == "running")
                {
                    IsExperimentRunning = true;
                }
                else
                {
                    IsExperimentRunning = false;
                    TopBarExperimentInfo = "";
                    _elapsedTimer?.Stop();
                    _elapsedTimer = null;
                }
            });
        });

        RefreshAvailablePorts();
    }

    public MainViewModel()
    {
        _modbusService = new ModbusService();
        _databaseService = new ExperimentDatabaseService("experiments.db");
        _lifecycleService = new ExperimentLifecycleService(_databaseService, Serilog.Log.Logger);

        _lifecycleService.EndDialogRequested += OnEndDialogRequested;
        _lifecycleService.ExperimentStatusChanged += OnExperimentStatusChanged;

        WeakReferenceMessenger.Default.Register<ExperimentStatusChangedMessage>(this, (r, m) =>
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                if (m.NewStatus == "running")
                {
                    IsExperimentRunning = true;
                }
                else
                {
                    IsExperimentRunning = false;
                    TopBarExperimentInfo = "";
                    _elapsedTimer?.Stop();
                    _elapsedTimer = null;
                }
            });
        });

        _modbusService.ConnectionChanged += OnConnectionChanged;
        _modbusService.ErrorOccurred += OnModbusError;
        _modbusService.DataReceived += OnModbusDataReceived;

        RefreshAvailablePorts();
        NavigateToManual();
    }

    private void OnEndDialogRequested(Experiment experiment)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            var vm = new NewExperimentDialogViewModel(_databaseService);
            vm.Name = experiment.Name;
            vm.SelectedOperator = experiment.Operator;
            vm.SampleInfo = experiment.SampleInfo;
            vm.Notes = experiment.Notes ?? "";
            vm.Tags = experiment.Tags ?? "";
            vm.IsValid = true;

            var dialog = new Views.NewExperimentDialog();
            vm.CloseAction = () => dialog.Close();
            dialog.DataContext = vm;
            dialog.Owner = System.Windows.Application.Current.MainWindow;
            dialog.ShowDialog();

            if (vm.IsConfirmed)
            {
                experiment.Notes = vm.Notes;
                experiment.Tags = vm.Tags;
                _databaseService.UpdateExperiment(experiment);
            }

            _lifecycleService.DetachExperiment();
        });
    }

    private void OnExperimentStatusChanged(Experiment experiment, string status)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            if (status == "running")
            {
                CurrentExperimentName = experiment.Name;
                IsExperimentRunning = true;
                _currentRunningExperiment = experiment;
                _experimentStartTime = experiment.StartedAt;
                StartRunTimer();
            }
            else
            {
                CurrentExperimentName = "";
                IsExperimentRunning = false;
                StopRunTimer();
                TopBarExperimentInfo = "";
                _currentRunningExperiment = null;
            }
        });
    }

    private void StartRunTimer()
    {
        _elapsedTimer?.Stop();
        _elapsedTimer = new System.Windows.Threading.DispatcherTimer 
        { 
            Interval = TimeSpan.FromSeconds(1) 
        };
        _elapsedTimer.Tick += (s, e) =>
        {
            if (_currentRunningExperiment?.StartedAt != null)
            {
                var elapsed = DateTime.Now - _currentRunningExperiment.StartedAt.Value;
                ExperimentElapsedTime = elapsed.ToString(@"hh\:mm\:ss");
                TopBarExperimentInfo = $"🧪 {_currentRunningExperiment.Name} 运行中 {ExperimentElapsedTime}";
            }
        };
        _elapsedTimer.Start();
    }

    private void StopRunTimer()
    {
        _elapsedTimer?.Stop();
        _elapsedTimer = null;
    }

    private void RefreshAvailablePorts()
    {
        AvailablePorts.Clear();
        var ports = SerialPort.GetPortNames();
        foreach (var port in ports)
        {
            AvailablePorts.Add(port);
        }
        if (AvailablePorts.Count > 0 && !AvailablePorts.Contains(SelectedPortName))
        {
            SelectedPortName = AvailablePorts[0];
        }
    }

    [RelayCommand]
    private void RefreshPorts()
    {
        RefreshAvailablePorts();
    }

    [RelayCommand]
    private void NavigateToMonitor()
    {
        CurrentPageName = "Monitor";
        CurrentView = null;
    }

    [RelayCommand]
    private void NavigateToManual()
    {
        if (CurrentView is ManualViewModel)
            return;

        if (_modbusService == null)
        {
            Log.Warning("服务未初始化，无法创建 ManualViewModel");
            return;
        }

        CurrentView = new ManualViewModel(_modbusService, null, _lifecycleService, _databaseService);
        CurrentPageName = "Manual";
        Log.Information("已导航到单点控温页面");
    }

    [RelayCommand]
    private void NavigateToStep()
    {
        if (_modbusService == null || _databaseService == null)
        {
            Log.Warning("服务未初始化，无法创建 StepViewModel");
            return;
        }

        CurrentPageName = "Step";
        Log.Information("已导航到多段程序页面");
    }

    [RelayCommand]
    private void NavigateToRamp()
    {
        if (_modbusService == null || _databaseService == null)
        {
            Log.Warning("服务未初始化，无法创建 RampViewModel");
            return;
        }

        CurrentPageName = "Ramp";
        Log.Information("已导航到升温曲线页面");
    }

    [RelayCommand]
    private void NavigateToSettings()
    {
        if (_modbusService == null || _databaseService == null)
        {
            Log.Warning("服务未初始化，无法创建 SettingsViewModel");
            return;
        }

        CurrentPageName = "Settings";
        Log.Information("已导航到系统设置页面");
    }

    private void NavigateToControlPage(string? controlMode)
    {
        if (string.IsNullOrEmpty(controlMode)) return;

        switch (controlMode.ToLower())
        {
            case "manual":
                NavigateToManual();
                break;
            case "step":
                NavigateToStep();
                break;
            case "ramp":
                NavigateToRamp();
                break;
            default:
                Log.Warning("未知的控温模式: {Mode}", controlMode);
                break;
        }
    }

    partial void OnCurrentModeChanged(ControlMode value)
    {
    }

    partial void OnSetpointTemperatureChanged(double value)
    {
    }

    private void AddDataPoint(double current, double target)
    {
        XValues.Add(XValues.Count);
        CurrentHistory.Add(current);
        TargetHistory.Add(target);

        while (CurrentHistory.Count > 3000)
        {
            XValues.RemoveAt(0);
            CurrentHistory.RemoveAt(0);
            TargetHistory.RemoveAt(0);
        }
    }

    private void OnConnectionChanged(object? sender, bool isConnected)
    {
        IsDeviceConnected = isConnected;
        ConnectionStatus = isConnected ? $"已连接 {SelectedPortName}" : "未连接";
        CanCreateExperiment = isConnected && _databaseService != null;
    }

    private void OnModbusError(object? sender, string error)
    {
        Status = $"错误: {error}";
    }

    private void OnModbusDataReceived(Labmaster.Services.ModbusData data)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            CurrentTemperature = data.PV;
            TargetTemperature = data.SV;
            Power = data.MV1;
            AddDataPoint(data.PV, data.SV);
        });

        if (_currentExperimentId.HasValue)
        {
            try
            {
                var record = new MicroscopeTempController.Models.TemperatureRecord
                {
                    Timestamp = DateTime.Now,
                    SetValue = data.SV,
                    ProcessValue = data.PV,
                    OutputPercent = data.MV1,
                    Mode = _loggingMode,
                    SegmentIndex = _currentSegmentIndex
                };
                _databaseService?.InsertRecord(_currentExperimentId!.Value, record);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "数据库写入失败");
            }
        }
    }

    public void StartExperiment(long experimentId)
    {
        _currentExperimentId = experimentId;
        Log.Information("开始实验记录, experimentId={ExperimentId}", experimentId);
    }

    public long StartNewExperiment(Experiment exp)
    {
        long id = _databaseService!.CreateExperiment(exp);
        _databaseService.StartExperiment(id);
        _currentExperimentId = id;
        _loggingMode = exp.ControlMode;
        
        CurrentExperimentName = exp.Name;
        IsExperimentRunning = true;
        _experimentStartTime = DateTime.Now;
        ExperimentElapsedTime = "00:00:00";
        
        _elapsedTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _elapsedTimer.Tick += (s, e) =>
        {
            if (_experimentStartTime.HasValue)
            {
                var elapsed = DateTime.Now - _experimentStartTime.Value;
                ExperimentElapsedTime = elapsed.ToString(@"hh\:mm\:ss");
            }
        };
        _elapsedTimer.Start();
        
        Log.Information("创建并启动实验, experimentId={ExperimentId}, Name={Name}", id, exp.Name);
        return id;
    }

    public void StopExperiment()
    {
        if (_currentExperimentId.HasValue)
        {
            Log.Information("停止实验记录, experimentId={ExperimentId}", _currentExperimentId.Value);
            _currentExperimentId = null;
        }
    }

    public void NotifyExperimentStopped()
    {
        IsExperimentRunning = false;
        CurrentExperimentName = "";
        ExperimentElapsedTime = "00:00:00";
        TopBarExperimentInfo = "";
        _elapsedTimer?.Stop();
        _elapsedTimer = null;
    }

    public void StopCurrentExperiment(string status = "completed")
    {
        Log.Information("StopCurrentExperiment 被调用, status={Status}, 当前实验ID={ExperimentId}", status, _currentExperimentId);
        
        if (_currentExperimentId.HasValue)
        {
            Log.Information("准备结束实验, experimentId={ExperimentId}", _currentExperimentId.Value);
            _databaseService!.EndExperiment(_currentExperimentId.Value, status);
            Log.Information("数据库 EndExperiment 完成, experimentId={ExperimentId}", _currentExperimentId.Value);
            
            _currentExperimentId = null;
            _loggingMode = "Manual";
            
            IsExperimentRunning = false;
            CurrentExperimentName = "";
            ExperimentElapsedTime = "00:00:00";
            _experimentStartTime = null;
            _elapsedTimer?.Stop();
            _elapsedTimer = null;
            
            Log.Information("实验已停止, UI状态已更新");
        }
        else
        {
            Log.Warning("没有正在运行的实验, 无需停止");
        }
    }

    public ExperimentDatabaseService? DatabaseService => _databaseService;

    public ExperimentLifecycleService? GetLifecycleService() => _lifecycleService;

    public void SetCurrentMode(string mode)
    {
        _loggingMode = mode ?? "Manual";
    }

    public void SetCurrentSegment(int? segmentIndex)
    {
        _currentSegmentIndex = segmentIndex;
    }

    [RelayCommand]
    private async Task ConnectDeviceAsync()
    {
        try
        {
            IsDeviceConnected = false;
            ConnectionStatus = "正在连接...";

            bool success = await _modbusService!.ConnectAsync(
                SelectedPortName,
                SelectedBaudRate,
                1,
                System.IO.Ports.Parity.Even);

            if (success)
            {
                IsDeviceConnected = true;
                ConnectionStatus = $"已连接 {SelectedPortName}";
            }
            else
            {
                ConnectionStatus = "连接失败";
            }
        }
        catch (Exception ex)
        {
            ConnectionStatus = $"连接错误: {ex.Message}";
        }
    }

    [RelayCommand]
    private void DisconnectDevice()
    {
        try
        {
            _modbusService?.Disconnect();

            IsDeviceConnected = false;
            ConnectionStatus = "未连接";
        }
        catch (Exception ex)
        {
            Status = $"断开失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task WriteTargetTemperatureAsync()
    {
        if (!_modbusService.IsConnected)
        {
            Status = "设备未连接";
            return;
        }

        try
        {
            double actualSV = await _modbusService.WriteSVAsync(SetpointTemperature);
            TargetTemperature = actualSV;
            Status = $"目标温度已设置为 {actualSV}°C";
        }
        catch (Exception ex)
        {
            Status = $"设置失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task StartDeviceRunAsync()
    {
        if (!_modbusService.IsConnected)
        {
            Status = "设备未连接";
            return;
        }

        try
        {
            await _modbusService.RunAsync();
            Status = "设备已启动";
        }
        catch (Exception ex)
        {
            Status = $"启动失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task StopDeviceRunAsync()
    {
        if (!_modbusService.IsConnected)
        {
            Status = "设备未连接";
            return;
        }

        try
        {
            await _modbusService.StopAsync();
            Status = "设备已停止";
        }
        catch (Exception ex)
        {
            Status = $"停止失败: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Start()
    {
        IsRunning = true;
        Status = "运行中";
    }

    [RelayCommand]
    private void Stop()
    {
        IsRunning = false;
        Status = "待机";
    }

    [RelayCommand]
    private void ClearInternal()
    {
        XValues.Clear();
        CurrentHistory.Clear();
        TargetHistory.Clear();
    }

    public void Clear()
    {
        ClearInternal();
    }

    public void UpdateSimulation(double deltaTime)
    {
    }

    public void Dispose()
    {
        try
        {
            if (_modbusService != null)
            {
                _modbusService.ConnectionChanged -= OnConnectionChanged;
                _modbusService.ErrorOccurred -= OnModbusError;
                _modbusService.DataReceived -= OnModbusDataReceived;
            }

            (_modbusService as IDisposable)?.Dispose();
            (_databaseService as IDisposable)?.Dispose();
            
            _elapsedTimer?.Stop();
        }
        catch
        {
        }
    }

    [RelayCommand]
    private void NewExperiment()
    {
        Log.Information("新建实验按钮被点击");
        
        if (_databaseService == null)
        {
            System.Windows.MessageBox.Show("数据库服务不可用", "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            return;
        }

        var dialog = new Views.NewExperimentDialog();
        var vm = new NewExperimentDialogViewModel(_databaseService);
        vm.CloseAction = () => dialog.Close();
        dialog.DataContext = vm;
        dialog.Owner = System.Windows.Application.Current.MainWindow;

        dialog.ShowDialog();

        if (vm.IsConfirmed && vm.Result != null)
        {
            long expId = StartNewExperiment(vm.Result);
            Log.Information("实验已创建, IsExperimentRunning={IsRunning}", IsExperimentRunning);

            if (vm.ShouldNavigate)
            {
                _lifecycleService?.AttachExperiment(vm.Result);
                NavigateToControlPage(vm.Result.ControlMode);
            }
        }
    }

    [RelayCommand]
    private void StopExperimentCommand()
    {
        Log.Information("停止实验按钮被点击, 当前实验ID={ExperimentId}", _currentExperimentId);
        System.Windows.MessageBox.Show($"停止实验按钮被点击! 实验ID: {_currentExperimentId}", "调试");
        
        try
        {
            StopCurrentExperiment("user_stopped");
            Log.Information("停止实验完成");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"停止实验失败: {ex.Message}", "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            Log.Error(ex, "停止实验失败");
        }
    }
}
