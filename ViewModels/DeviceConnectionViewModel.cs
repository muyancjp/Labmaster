using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Labmaster.Services;
using Serilog;

namespace Labmaster.ViewModels;

public partial class DeviceConnectionViewModel : ViewModelBase
{
    private readonly ModbusService _modbusService;

    public List<string> AvailablePorts { get; } = new();

    [ObservableProperty]
    private string _selectedPortName = "COM1";

    [ObservableProperty]
    private int _selectedBaudRateIndex = 2; // 19200

    [ObservableProperty]
    private int _selectedDataBitsIndex = 1; // 8

    [ObservableProperty]
    private int _selectedParityIndex = 0; // None

    [ObservableProperty]
    private int _selectedStopBitsIndex = 0; // 1

    [ObservableProperty]
    private int _slaveAddress = 1;

    [ObservableProperty]
    private int _commTimeout = 1000;

    [ObservableProperty]
    private int _retryCount = 3;

    [ObservableProperty]
    private string _statusMessage = "就绪";

    [ObservableProperty]
    private bool _isConnected = false;

    public DeviceConnectionViewModel(ModbusService modbusService)
    {
        _modbusService = modbusService;
        _isConnected = _modbusService.IsConnected;
        RefreshAvailablePorts();
    }

    private void RefreshAvailablePorts()
    {
        AvailablePorts.Clear();
        var ports = System.IO.Ports.SerialPort.GetPortNames();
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
    private void ScanPorts()
    {
        RefreshAvailablePorts();
        StatusMessage = $"发现 {AvailablePorts.Count} 个串口";
        Log.Information("扫描串口完成，发现 {Count} 个端口", AvailablePorts.Count);
    }

    [RelayCommand]
    private async Task ConnectAsync()
    {
        try
        {
            var baudRates = new[] { 4800, 9600, 19200, 38400, 57600, 115200 };
            int baudRate = baudRates[SelectedBaudRateIndex];

            StatusMessage = "正在连接...";
            bool success = await _modbusService.ConnectAsync(SelectedPortName, baudRate, (byte)SlaveAddress);

            if (success)
            {
                IsConnected = true;
                StatusMessage = $"已连接到 {SelectedPortName}";
                Log.Information("成功连接到设备: {Port}, 波特率: {BaudRate}, 从站地址: {SlaveId}", 
                    SelectedPortName, baudRate, SlaveAddress);
            }
            else
            {
                StatusMessage = "连接失败";
                Log.Warning("连接设备失败: {Port}", SelectedPortName);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"连接错误: {ex.Message}";
            Log.Error(ex, "连接设备时发生错误");
        }
    }

    [RelayCommand]
    private void Disconnect()
    {
        _modbusService.Disconnect();
        IsConnected = false;
        StatusMessage = "已断开连接";
        Log.Information("已断开与设备的连接");
    }
}
