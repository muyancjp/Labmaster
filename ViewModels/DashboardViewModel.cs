using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Labmaster.Services;
using MicroscopeTempController.Models;
using MicroscopeTempController.Services;
using Serilog;

namespace Labmaster.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    private readonly IModbusService _modbusService;

    private const double MinTempLimit = 0.0;
    private const double MaxTempLimit = 400.0;

    public ObservableCollection<double> TemperatureHistory { get; } = new();
    public ObservableCollection<double> TargetHistory { get; } = new();
    public ObservableCollection<double> OutputHistory { get; } = new();

    [ObservableProperty]
    private double _currentTemperature;

    [ObservableProperty]
    private double _targetTemperature;

    [ObservableProperty]
    private double _outputPower;

    [ObservableProperty]
    private double _deviation;

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private string _connectionStatus = "未连接";

    [ObservableProperty]
    private string _deviceStatus = "待机";

    [ObservableProperty]
    private string _alarmStatus = "正常";

    [ObservableProperty]
    private string _currentMode = "单点设定";

    [ObservableProperty]
    private int _currentSegment = 1;

    [ObservableProperty]
    private int _totalSegments = 1;

    [ObservableProperty]
    private double _maxTemperature = MaxTempLimit;

    [ObservableProperty]
    private double _minTemperature = MinTempLimit;

    [ObservableProperty]
    private int _selectedTimeRange = 30;

    public DashboardViewModel(ModbusService modbusService)
    {
        _modbusService = modbusService ?? throw new ArgumentNullException(nameof(modbusService));

        WriteLog("[DashboardVM] 构造函数被调用");
        
        _modbusService.ConnectionChanged += OnConnectionChanged;
        _modbusService.DataReceived += OnModbusDataReceived;

        IsConnected = _modbusService.IsConnected;
        ConnectionStatus = IsConnected ? "已连接" : "未连接";
        
        WriteLog($"[DashboardVM] 初始化完成, IsConnected={IsConnected}");
    }

    private void WriteLog(string message)
    {
        try
        {
            string logPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "debug_log.txt");
            string logEntry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}";
            System.IO.File.AppendAllText(logPath, logEntry);
        }
        catch { }
    }

    private void OnModbusDataReceived(ModbusData data)
    {
        WriteLog($"[DashboardVM-DataReceived] 收到: PV={data.PV}, SV={data.SV}, MV={data.MV1}");
        
        WriteLog($"[曲线0-开始] Dispatcher检查");
        
        try
        {
            if (System.Windows.Application.Current == null)
            {
                WriteLog("[曲线0] Application.Current是null，直接添加");
                AddToHistory(data);
                WriteLog("[曲线0] Application.Current是null，调用RefreshPlot");
                RefreshPlot?.Invoke();
                return;
            }
            
            var dispatcher = System.Windows.Application.Current.Dispatcher;
            if (dispatcher.CheckAccess())
            {
                WriteLog("[曲线0] 已在UI线程，直接添加");
                AddToHistory(data);
                WriteLog("[曲线0] 调用RefreshPlot");
                RefreshPlot?.Invoke();
            }
            else
            {
                WriteLog("[曲线0] 切换到UI线程");
                dispatcher.Invoke(() => {
                    AddToHistory(data);
                    WriteLog("[曲线0] 调用RefreshPlot");
                    RefreshPlot?.Invoke();
                });
            }
        }
        catch (Exception ex)
        {
            WriteLog($"[曲线0-错误] {ex.Message}");
            try { AddToHistory(data); } catch { }
        }
    }

    public event Action? RefreshPlot;
    
    private void AddToHistory(ModbusData data)
    {
        CurrentTemperature = data.PV;
        TargetTemperature = data.SV;
        OutputPower = data.MV1;
        Deviation = data.PV - data.SV;

        TemperatureHistory.Add(data.PV);
        WriteLog($"[曲线1-Add] TemperatureHistory.Count={TemperatureHistory.Count}, 新增PV={data.PV}");
        TargetHistory.Add(data.SV);
        OutputHistory.Add(data.MV1);

        int maxPoints = SelectedTimeRange * 60;
        while (TemperatureHistory.Count > maxPoints)
        {
            TemperatureHistory.RemoveAt(0);
            TargetHistory.RemoveAt(0);
            OutputHistory.RemoveAt(0);
        }
    }

    private void OnConnectionChanged(object? sender, bool isConnected)
    {
        IsConnected = isConnected;
        ConnectionStatus = isConnected ? "已连接" : "未连接";
    }

    [RelayCommand]
    private void SetTimeRange(int minutes)
    {
        SelectedTimeRange = minutes;
        TemperatureHistory.Clear();
        TargetHistory.Clear();
        OutputHistory.Clear();
    }

    public void Cleanup()
    {
        _modbusService.ConnectionChanged -= OnConnectionChanged;
        _modbusService.DataReceived -= OnModbusDataReceived;
    }
}
