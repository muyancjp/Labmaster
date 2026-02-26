using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Labmaster.Services;
using Serilog;
using System.Collections.ObjectModel;

namespace Labmaster.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly ModbusService _modbusService;
    private readonly MainViewModel? _mainViewModel;

    // 连接状态变化事件，用于通知 MainViewModel 更新
    public event EventHandler<(string PortName, int BaudRate)>? ConnectionSettingsChanged;

    [ObservableProperty]
    private string _firmwareVersion = "未知";

    [ObservableProperty]
    private int _temperatureUnit = 1;

    [ObservableProperty]
    private int _channelEnable = 0;

    [ObservableProperty]
    private int _powerOnStartMode = 0;

    [ObservableProperty]
    private int _commWaitTime = 2;

    [ObservableProperty]
    private int _rs485AddressOffset = 64;

    [ObservableProperty]
    private int _moduleTransferPeriod = 5;

    [ObservableProperty]
    private int _analogSamplingPeriod = 0;

    [ObservableProperty]
    private int _powerFrequency = 0;

    [ObservableProperty]
    private int _alarmInStandbyMode = 0;

    [ObservableProperty]
    private int _disturbanceCompensation = 0;

    [ObservableProperty]
    private int _dynamicSvSwitch = 0;

    [ObservableProperty]
    private int _sensorType = 14;

    [ObservableProperty]
    private double _pvFilterFactor = 2.0;

    [ObservableProperty]
    private double _pvFilterRange = 1.0;

    [ObservableProperty]
    private double _inputErrorOffset = 0;

    [ObservableProperty]
    private double _inputErrorGain = 0;

    [ObservableProperty]
    private int _coldJunctionCompensation = 0;

    [ObservableProperty]
    private int _controlMethod = 0;

    [ObservableProperty]
    private int _controlBehavior = 0;

    [ObservableProperty]
    private int _pidMode = 0;

    [ObservableProperty]
    private double _svLimitHigh = 850.0;

    [ObservableProperty]
    private double _svLimitLow = -200.0;

    [ObservableProperty]
    private double _manualMv1Output = 0;

    [ObservableProperty]
    private double _manualMv2Output = 0;

    [ObservableProperty]
    private int _manualMode = 0;

    [ObservableProperty]
    private double _proportionalBand = 30.0;

    [ObservableProperty]
    private int _integralTime = 120;

    [ObservableProperty]
    private int _derivativeTime = 30;

    [ObservableProperty]
    private double _coolingProportionalBand = 30.0;

    [ObservableProperty]
    private int _coolingIntegralTime = 120;

    [ObservableProperty]
    private int _coolingDerivativeTime = 30;

    [ObservableProperty]
    private int _alarm1Mode = 0;

    [ObservableProperty]
    private int _alarm1Delay = 0;

    [ObservableProperty]
    private double _alarm1HighLimit = 4.0;

    [ObservableProperty]
    private double _alarm1LowLimit = 4.0;

    [ObservableProperty]
    private int _alarm2Mode = 0;

    [ObservableProperty]
    private int _alarm2Delay = 0;

    [ObservableProperty]
    private double _alarm2HighLimit = 4.0;

    [ObservableProperty]
    private double _alarm2LowLimit = 4.0;

    [ObservableProperty]
    private int _alarm3Mode = 0;

    [ObservableProperty]
    private int _alarm3Delay = 0;

    [ObservableProperty]
    private double _alarm3HighLimit = 4.0;

    [ObservableProperty]
    private double _alarm3LowLimit = 4.0;

    [ObservableProperty]
    private string _statusMessage = "就绪";

    [ObservableProperty]
    private bool _isLoading = false;

    [ObservableProperty]
    private bool _isConnected = false;

    public List<string> TemperatureUnitOptions { get; } = new() { "华氏度 (°F)", "摄氏度 (°C)" };
    public List<string> ChannelEnableOptions { get; } = new() { "CH1", "CH1+CH2", "CH1+CH2+CH3", "CH1+CH2+CH3+CH4" };
    public List<string> PowerOnStartOptions { get; } = new() { "按通道设定", "强制停止" };
    public List<string> ControlMethodOptions { get; } = new() { "PID", "ON/OFF", "程序PID" };
    public List<string> ControlBehaviorOptions { get; } = new() { "反向(加热)", "正向(冷却)", "加热冷却" };
    public List<string> PidModeOptions { get; } = new() { "标准", "快速" };
    public List<string> AlarmModeOptions { get; } = new() { "关闭", "上限绝对值", "下限绝对值", "偏差上限", "偏差下限", "范围", "上限偏差", "下限偏差", "待机" };
    public List<string> SensorTypeOptions { get; } = new() { "TC-K", "TC-J", "TC-T", "TC-E", "TC-N", "TC-R", "TC-S", "TC-B", "TC-L", "TC-U", "TC-TXK", "TC-C", "TC-D", "JPT100", "PT100", "PT1000", "Ni120", "Cu50", "0~5V", "0~10V", "0~20mA", "4~20mA" };

    // RS485 通讯设置
    public ObservableCollection<string> AvailablePorts { get; } = new();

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

    public SettingsViewModel(ModbusService modbusService, string portName = "COM1", int baudRateIndex = 2)
    {
        _modbusService = modbusService;
        _isConnected = _modbusService.IsConnected;
        _selectedPortName = portName;
        _selectedBaudRateIndex = baudRateIndex;
        RefreshAvailablePorts();
    }

    public SettingsViewModel(MainViewModel mainViewModel)
    {
        _mainViewModel = mainViewModel;
        _modbusService = mainViewModel.GetModbusService();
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

            var parityOptions = new[] { System.IO.Ports.Parity.None, System.IO.Ports.Parity.Odd, System.IO.Ports.Parity.Even };
            var parity = parityOptions[SelectedParityIndex];

            StatusMessage = "正在连接...";
            bool success = await _modbusService.ConnectAsync(SelectedPortName, baudRate, (byte)SlaveAddress, parity);

            if (success)
            {
                IsConnected = true;
                StatusMessage = $"已连接到 {SelectedPortName}";
                Log.Information("成功连接到设备: {Port}, 波特率: {BaudRate}, 校验位: {Parity}, 从站地址: {SlaveId}",
                    SelectedPortName, baudRate, parity, SlaveAddress);

                ConnectionSettingsChanged?.Invoke(this, (SelectedPortName, baudRate));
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

        // 通知 MainViewModel 更新连接状态（断开）
        ConnectionSettingsChanged?.Invoke(this, (string.Empty, 0));
    }

    [RelayCommand]
    private async Task LoadSettingsAsync()
    {
        if (!_modbusService.IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "正在读取系统参数...";

            var systemSettings = await _modbusService.ReadSystemSettingsAsync();
            FirmwareVersion = systemSettings.FirmwareVersion;
            TemperatureUnit = systemSettings.TemperatureUnit;
            ChannelEnable = systemSettings.ChannelEnable;
            PowerOnStartMode = systemSettings.PowerOnStartMode;
            CommWaitTime = systemSettings.CommWaitTime;
            Rs485AddressOffset = systemSettings.Rs485AddressOffset;
            ModuleTransferPeriod = systemSettings.ModuleTransferPeriod;
            AnalogSamplingPeriod = systemSettings.AnalogSamplingPeriod;
            PowerFrequency = systemSettings.PowerFrequency;
            AlarmInStandbyMode = systemSettings.AlarmInStandbyMode;
            DisturbanceCompensation = systemSettings.DisturbanceCompensation;
            DynamicSvSwitch = systemSettings.DynamicSvSwitch;

            StatusMessage = "正在读取传感器参数...";

            var sensorSettings = await _modbusService.ReadSensorSettingsAsync();
            SensorType = sensorSettings.SensorType;
            PvFilterFactor = sensorSettings.PvFilterFactor;
            PvFilterRange = sensorSettings.PvFilterRange;
            InputErrorOffset = sensorSettings.InputErrorOffset;
            InputErrorGain = sensorSettings.InputErrorGain;
            ColdJunctionCompensation = sensorSettings.ColdJunctionCompensation;

            StatusMessage = "正在读取控制参数...";

            var controlSettings = await _modbusService.ReadControlSettingsAsync();
            ControlMethod = controlSettings.ControlMethod;
            ControlBehavior = controlSettings.ControlBehavior;
            PidMode = controlSettings.PidMode;
            SvLimitHigh = controlSettings.SvLimitHigh;
            SvLimitLow = controlSettings.SvLimitLow;
            ManualMv1Output = controlSettings.ManualMv1Output;
            ManualMv2Output = controlSettings.ManualMv2Output;
            ManualMode = controlSettings.ManualMode;

            StatusMessage = "正在读取PID参数...";

            var pidParameters = await _modbusService.ReadPidParametersAsync();
            ProportionalBand = pidParameters.ProportionalBand;
            IntegralTime = pidParameters.IntegralTime;
            DerivativeTime = pidParameters.DerivativeTime;
            CoolingProportionalBand = pidParameters.CoolingProportionalBand;
            CoolingIntegralTime = pidParameters.CoolingIntegralTime;
            CoolingDerivativeTime = pidParameters.CoolingDerivativeTime;

            StatusMessage = "正在读取报警参数...";

            var alarmSettings = await _modbusService.ReadAlarmSettingsAsync();
            Alarm1Mode = alarmSettings.Alarm1Mode;
            Alarm1Delay = alarmSettings.Alarm1Delay;
            Alarm1HighLimit = alarmSettings.Alarm1HighLimit;
            Alarm1LowLimit = alarmSettings.Alarm1LowLimit;
            Alarm2Mode = alarmSettings.Alarm2Mode;
            Alarm2Delay = alarmSettings.Alarm2Delay;
            Alarm2HighLimit = alarmSettings.Alarm2HighLimit;
            Alarm2LowLimit = alarmSettings.Alarm2LowLimit;
            Alarm3Mode = alarmSettings.Alarm3Mode;
            Alarm3Delay = alarmSettings.Alarm3Delay;
            Alarm3HighLimit = alarmSettings.Alarm3HighLimit;
            Alarm3LowLimit = alarmSettings.Alarm3LowLimit;

            StatusMessage = "参数加载完成";
            Log.Information("系统参数加载完成");
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载失败: {ex.Message}";
            Log.Error(ex, "加载系统参数失败");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SaveSystemSettingsAsync()
    {
        if (!_modbusService.IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "正在保存系统参数...";

            var settings = new Models.SystemSettings
            {
                TemperatureUnit = TemperatureUnit,
                ChannelEnable = ChannelEnable,
                PowerOnStartMode = PowerOnStartMode,
                CommWaitTime = CommWaitTime,
                Rs485AddressOffset = Rs485AddressOffset,
                ModuleTransferPeriod = ModuleTransferPeriod,
                AnalogSamplingPeriod = AnalogSamplingPeriod,
                PowerFrequency = PowerFrequency,
                AlarmInStandbyMode = AlarmInStandbyMode,
                DisturbanceCompensation = DisturbanceCompensation,
                DynamicSvSwitch = DynamicSvSwitch
            };

            await _modbusService.WriteSystemSettingsAsync(settings);
            StatusMessage = "系统参数保存成功";
            Log.Information("系统参数保存成功");
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存失败: {ex.Message}";
            Log.Error(ex, "保存系统参数失败");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SaveSensorSettingsAsync()
    {
        if (!_modbusService.IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "正在保存传感器参数...";

            var settings = new Models.SensorSettings
            {
                SensorType = SensorType,
                PvFilterFactor = PvFilterFactor,
                PvFilterRange = PvFilterRange,
                InputErrorOffset = InputErrorOffset,
                InputErrorGain = InputErrorGain,
                ColdJunctionCompensation = ColdJunctionCompensation
            };

            await _modbusService.WriteSensorSettingsAsync(settings);
            StatusMessage = "传感器参数保存成功";
            Log.Information("传感器参数保存成功");
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存失败: {ex.Message}";
            Log.Error(ex, "保存传感器参数失败");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SaveControlSettingsAsync()
    {
        if (!_modbusService.IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "正在保存控制参数...";

            var settings = new Models.ControlSettings
            {
                ControlMethod = ControlMethod,
                ControlBehavior = ControlBehavior,
                PidMode = PidMode,
                SvLimitHigh = SvLimitHigh,
                SvLimitLow = SvLimitLow,
                ManualMv1Output = ManualMv1Output,
                ManualMv2Output = ManualMv2Output,
                ManualMode = ManualMode
            };

            await _modbusService.WriteControlSettingsAsync(settings);
            StatusMessage = "控制参数保存成功";
            Log.Information("控制参数保存成功");
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存失败: {ex.Message}";
            Log.Error(ex, "保存控制参数失败");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SavePidParametersAsync()
    {
        if (!_modbusService.IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "正在保存PID参数...";

            var parameters = new Models.PidParameters
            {
                ProportionalBand = ProportionalBand,
                IntegralTime = IntegralTime,
                DerivativeTime = DerivativeTime,
                CoolingProportionalBand = CoolingProportionalBand,
                CoolingIntegralTime = CoolingIntegralTime,
                CoolingDerivativeTime = CoolingDerivativeTime
            };

            await _modbusService.WritePidParametersAsync(parameters);
            StatusMessage = "PID参数保存成功";
            Log.Information("PID参数保存成功");
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存失败: {ex.Message}";
            Log.Error(ex, "保存PID参数失败");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SaveAlarmSettingsAsync()
    {
        if (!_modbusService.IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "正在保存报警参数...";

            var settings = new Models.AlarmSettings
            {
                Alarm1Mode = Alarm1Mode,
                Alarm1Delay = Alarm1Delay,
                Alarm1HighLimit = Alarm1HighLimit,
                Alarm1LowLimit = Alarm1LowLimit,
                Alarm2Mode = Alarm2Mode,
                Alarm2Delay = Alarm2Delay,
                Alarm2HighLimit = Alarm2HighLimit,
                Alarm2LowLimit = Alarm2LowLimit,
                Alarm3Mode = Alarm3Mode,
                Alarm3Delay = Alarm3Delay,
                Alarm3HighLimit = Alarm3HighLimit,
                Alarm3LowLimit = Alarm3LowLimit
            };

            await _modbusService.WriteAlarmSettingsAsync(settings);
            StatusMessage = "报警参数保存成功";
            Log.Information("报警参数保存成功");
        }
        catch (Exception ex)
        {
            StatusMessage = $"保存失败: {ex.Message}";
            Log.Error(ex, "保存报警参数失败");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task StartAutoTuneAsync()
    {
        if (!_modbusService.IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            StatusMessage = "正在启动自整定...";
            await _modbusService.StartAutoTuneAsync();
            StatusMessage = "自整定已启动";
            Log.Information("自整定已启动");
        }
        catch (Exception ex)
        {
            StatusMessage = $"启动失败: {ex.Message}";
            Log.Error(ex, "启动自整定失败");
        }
    }

    [RelayCommand]
    private async Task ScanRegistersAsync()
    {
        if (!_modbusService.IsConnected)
        {
            StatusMessage = "设备未连接";
            return;
        }

        try
        {
            IsLoading = true;
            StatusMessage = "正在扫描寄存器...";

            var registers = await _modbusService.ScanRegistersAsync(0x1000, 44);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("========== 寄存器扫描 ==========");
            sb.AppendLine($"读取44个寄存器，起始地址 0x1000");
            sb.AppendLine();

            for (int i = 0; i < registers.Length; i++)
            {
                ushort raw = registers[i];
                double div10 = raw / 10.0;
                short signed = (short)raw;
                double signedDiv10 = signed / 10.0;

                string addr = $"0x{(0x1000 + i):X4}";
                string line = $"[{i,2}] {addr} = {raw,6} (÷10={div10,8:F1})";

                if (raw > 0 && raw < 1000)
                {
                    line += " ◄ 可能是温度/百分比";
                }

                sb.AppendLine(line);
            }

            sb.AppendLine("================================");

            string result = sb.ToString();

            System.Diagnostics.Debug.WriteLine(result);

            string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "register_scan.txt");
            await System.IO.File.WriteAllTextAsync(path, result);

            StatusMessage = $"扫描完成，已保存到 register_scan.txt";
            Log.Information("寄存器扫描完成，结果已保存到 {Path}", path);
        }
        catch (Exception ex)
        {
            StatusMessage = $"扫描失败: {ex.Message}";
            Log.Error(ex, "寄存器扫描失败");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void TestDatabase()
    {
        if (_mainViewModel?.DatabaseService == null)
        {
            System.Windows.MessageBox.Show("数据库服务不可用", "测试失败", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            return;
        }

        try
        {
            var db = _mainViewModel.DatabaseService;

            var exp = new Labmaster.Models.Experiment
            {
                Name = $"测试实验-{DateTime.Now:HHmmss}",
                Operator = "测试员",
                ControlMode = "Manual",
                SampleInfo = "测试样品",
                CreatedAt = DateTime.Now,
                Status = "created"
            };

            long expId = db.CreateExperiment(exp);
            db.StartExperiment(expId);

            for (int i = 0; i < 5; i++)
            {
                db.InsertRecord(expId, 25.0 + i, 37.0, 50.0, (25.0 + i) - 37.0, "Manual", "");
            }

            db.EndExperiment(expId, "completed");

            var savedExp = db.GetExperiment(expId);
            int count = db.GetRecordCount(expId);

            string msg = $"实验ID={expId}\n记录数={count}\nPV范围={savedExp?.PvMin:F1}~{savedExp?.PvMax:F1}";
            System.Windows.MessageBox.Show(msg, "数据库测试成功", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"测试失败: {ex.Message}", "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private void ViewAllExperiments()
    {
        if (_mainViewModel?.DatabaseService == null)
        {
            System.Windows.MessageBox.Show("数据库服务不可用", "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            return;
        }

        try
        {
            var db = _mainViewModel.DatabaseService;
            var experiments = db.GetExperimentList();

            if (experiments.Count == 0)
            {
                System.Windows.MessageBox.Show("暂无实验记录", "提示", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("ID | 名称 | 操作人 | 状态 | 记录数 | 创建时间");
            sb.AppendLine(new string('-', 80));

            foreach (var exp in experiments)
            {
                int recordCount = db.GetRecordCount(exp.Id);
                sb.AppendLine($"{exp.Id} | {exp.Name} | {exp.Operator} | {exp.Status} | {recordCount} | {exp.CreatedAt:yyyy-MM-dd HH:mm}");
            }

            System.Windows.MessageBox.Show(sb.ToString(), "所有实验", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"查询失败: {ex.Message}", "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }
}
