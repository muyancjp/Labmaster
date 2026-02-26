using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Labmaster.Models;
using Labmaster.Services;
using MicroscopeTempController.Models;
using MicroscopeTempController.Services;
using Serilog;

namespace Labmaster.ViewModels;

public partial class ManualViewModel : ViewModelBase
{
    private readonly IModbusService _modbusService;
    private readonly ITemperatureLogger? _temperatureLogger;
    private readonly MainViewModel? _mainViewModel;
    private readonly ExperimentLifecycleService? _lifecycleService;
    private ExperimentDatabaseService? _dbService;

    private const double MinTempLimit = 0.0;
    private const double MaxTempLimit = 400.0;

    public List<int> ChannelOptions { get; } = new() { 1, 2, 3, 4 };

    public ObservableCollection<double> TemperatureHistory { get; } = new();
    public ObservableCollection<double> TargetHistory { get; } = new();
    public ObservableCollection<double> TimeLabels { get; } = new();

    [ObservableProperty]
    private int _selectedChannel = 1;

    [ObservableProperty]
    private double _currentTemperature;

    [ObservableProperty]
    private double _targetTemperature = 100.0;

    [ObservableProperty]
    private double _outputPower;

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private bool _isAutoTuning;

    [ObservableProperty]
    private string _connectionStatus = "未连接";

    [ObservableProperty]
    private string _deviceStatus = "待机";

    [ObservableProperty]
    private double _maxTemperature = MaxTempLimit;

    [ObservableProperty]
    private double _minTemperature = MinTempLimit;

    [ObservableProperty]
    private double _deviation;

    [ObservableProperty]
    private string _runningTime = "00:00:00";

    [ObservableProperty]
    private string _currentExperimentName = "";

    [ObservableProperty]
    private bool _isExperimentRunning = false;

    private DateTime _runStartTime;

    public ManualViewModel(IModbusService modbusService, ITemperatureLogger? temperatureLogger, ExperimentLifecycleService? lifecycleService, ExperimentDatabaseService? dbService)
    {
        _modbusService = modbusService ?? throw new ArgumentNullException(nameof(modbusService));
        _temperatureLogger = temperatureLogger;
        _lifecycleService = lifecycleService;
        _dbService = dbService;

        _modbusService.ConnectionChanged += OnConnectionChanged;
        _modbusService.DataReceived += OnModbusDataReceived;

        IsConnected = _modbusService.IsConnected;
        ConnectionStatus = IsConnected ? "已连接" : "未连接";
    }

    public ManualViewModel(MainViewModel mainViewModel)
    {
        _mainViewModel = mainViewModel;
        _modbusService = mainViewModel.GetModbusService();
        _lifecycleService = mainViewModel.GetLifecycleService();
        _dbService = mainViewModel.DatabaseService;

        _modbusService.ConnectionChanged += OnConnectionChanged;
        _modbusService.DataReceived += OnModbusDataReceived;

        IsConnected = _modbusService.IsConnected;
        ConnectionStatus = IsConnected ? "已连接" : "未连接";
    }

    private void OnModbusDataReceived(ModbusData data)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            CurrentTemperature = data.GetPV(SelectedChannel);
            TargetTemperature = data.GetSV(SelectedChannel);
            OutputPower = data.GetMV1(SelectedChannel);
            Deviation = CurrentTemperature - TargetTemperature;
            
            int channelStatus = data.GetStatus(SelectedChannel);
            if (channelStatus >= 0)
            {
                IsRunning = channelStatus == 1;
                DeviceStatus = channelStatus switch
                {
                    0 => "待机",
                    1 => "运行中",
                    2 => "程序结束",
                    3 => "程序暂停",
                    4 => "程序跳步骤",
                    _ => "未知"
                };
            }
        });
    }

    private void OnConnectionChanged(object? sender, bool isConnected)
    {
        IsConnected = isConnected;
        ConnectionStatus = isConnected ? "已连接" : "未连接";
    }

    private void OnNewRecordLogged(object? sender, TemperatureRecord record)
    {
        System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            TemperatureHistory.Add(record.ProcessValue);
            TargetHistory.Add(record.SetValue);
            TimeLabels.Add(TimeLabels.Count);

            while (TemperatureHistory.Count > 600)
            {
                TemperatureHistory.RemoveAt(0);
                TargetHistory.RemoveAt(0);
                TimeLabels.RemoveAt(0);
            }

            if (IsRunning)
            {
                var elapsed = DateTime.Now - _runStartTime;
                RunningTime = elapsed.ToString(@"hh\:mm\:ss");
            }
        });
    }

    partial void OnTargetTemperatureChanged(double value)
    {
        Log.Debug("[ManualVM] TargetTemperature 变化: {Value}", value);
        if (value < MinTempLimit)
        {
            TargetTemperature = MinTempLimit;
        }
        else if (value > MaxTempLimit)
        {
            TargetTemperature = MaxTempLimit;
        }
    }

    partial void OnSelectedChannelChanged(int value)
    {
        // 通道切换时，请求一次最新数据更新显示
        if (IsConnected && _modbusService != null)
        {
            _modbusService.ReadAllDataAsync();
        }
    }

    [RelayCommand]
    public async Task SetTargetTemperatureAsync()
    {
        string logPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sv_debug.txt");
        System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] SetTargetTemperatureAsync 被调用, TargetTemperature={TargetTemperature}, IsConnected={IsConnected}\n");
        
        if (!IsConnected)
        {
            StatusMessage = "设备未连接";
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] 设备未连接\n");
            System.Windows.MessageBox.Show("设备未连接，请先连接设备！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (TargetTemperature < MinTempLimit || TargetTemperature > MaxTempLimit)
        {
            StatusMessage = $"温度必须在 {MinTempLimit}-{MaxTempLimit}°C 之间";
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] 温度超出范围\n");
            return;
        }

        try
        {
            IsBusy = true;
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] 开始写入SV: {TargetTemperature}, Channel={SelectedChannel}\n");
            System.Diagnostics.Debug.WriteLine($"[ManualVM] 开始写入SV: TargetTemperature={TargetTemperature}, Channel={SelectedChannel}");
            Log.Information("[ManualVM] 开始写入SV: TargetTemperature={Value}, Channel={Channel}", TargetTemperature, SelectedChannel);
            
            double actualSV = await _modbusService.WriteSVAsync(TargetTemperature, SelectedChannel);
            
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] WriteSVAsync返回: actualSV={actualSV}\n");
            System.Diagnostics.Debug.WriteLine($"[ManualVM] WriteSVAsync返回: actualSV={actualSV}");
            Log.Information("[ManualVM] WriteSVAsync返回: actualSV={Value}", actualSV);
            
            TargetTemperature = actualSV;
            StatusMessage = $"目标温度已设置为 {actualSV}°C";
            Log.Information("目标温度设置为 {Temp}°C", actualSV);
            System.Windows.MessageBox.Show($"目标温度已设置为 {actualSV}°C", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] SetTargetTemperatureAsync 异常: {ex.Message}\n");
            System.Diagnostics.Debug.WriteLine($"[ManualVM] 异常: {ex.Message}");
            StatusMessage = $"设置失败: {ex.Message}";
            Log.Error(ex, "设置目标温度失败");
            System.Windows.MessageBox.Show($"设置失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
            System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:HH:mm:ss.fff}] SetTargetTemperatureAsync 结束\n");
        }
    }

    [RelayCommand]
    public async Task StartAsync()
    {
        if (!IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        if (_lifecycleService != null && _dbService != null && !_lifecycleService.HasRunningExperiment)
        {
            var autoExp = new Experiment
            {
                Name = $"快速控温 {DateTime.Now:MM-dd HH:mm}",
                ControlMode = "manual",
                Operator = "未指定",
                Status = "pending"
            };
            _dbService.CreateExperiment(autoExp);
            _lifecycleService.AttachExperiment(autoExp);
            Log.Information("自动创建快速实验: {Name}", autoExp.Name);
        }

        try
        {
            IsBusy = true;
            await _modbusService.RunAsync(SelectedChannel);
            IsRunning = true;
            _runStartTime = DateTime.Now;
            RunningTime = "00:00:00";
            DeviceStatus = "运行中";
            StatusMessage = $"CH{SelectedChannel} 已启动";
            Log.Information("CH{Channel} 已启动", SelectedChannel);

            _lifecycleService?.OnDeviceStarted();
        }
        catch (Exception ex)
        {
            StatusMessage = $"启动失败: {ex.Message}";
            Log.Error(ex, "启动设备失败");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task StopAsync()
    {
        if (!IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            IsBusy = true;
            await _modbusService.StopAsync(SelectedChannel);
            IsRunning = false;
            DeviceStatus = "待机";
            StatusMessage = $"CH{SelectedChannel} 已停止";
            Log.Information("CH{Channel} 已停止", SelectedChannel);

            _lifecycleService?.OnDeviceStoppedByUser();
        }
        catch (Exception ex)
        {
            StatusMessage = $"停止失败: {ex.Message}";
            Log.Error(ex, "停止设备失败");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task StartAutoTuneAsync()
    {
        if (!IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        if (IsAutoTuning)
        {
            StatusMessage = "自整定正在进行中";
            return;
        }

        try
        {
            IsBusy = true;
            await _modbusService.StartAutoTuneAsync();
            IsAutoTuning = true;
            DeviceStatus = "自整定中";
            StatusMessage = "自整定已启动";
            Log.Information("自整定已启动");
        }
        catch (Exception ex)
        {
            StatusMessage = $"启动自整定失败: {ex.Message}";
            Log.Error(ex, "启动自整定失败");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ClearHistory()
    {
        TemperatureHistory.Clear();
        TargetHistory.Clear();
        TimeLabels.Clear();
        StatusMessage = "历史记录已清除";
    }

    public void Cleanup()
    {
        _modbusService.ConnectionChanged -= OnConnectionChanged;
        _modbusService.DataReceived -= OnModbusDataReceived;
    }
}
