using System;
using System.Collections.Concurrent;
using System.IO.Ports;
using System.Threading.Tasks;
using Labmaster.Models;
using MicroscopeTempController.Models;
using Modbus.Device;
using MicroscopeTempController.Services;
using Serilog;

namespace Labmaster.Services;

public class ModbusData
{
    public double PV { get; set; }
    public double SV { get; set; }
    public double MV1 { get; set; }
    public double MV2 { get; set; }
    public int Status { get; set; }
    public int CurrentStep { get; set; }
    public DateTime Timestamp { get; set; }

    // 多通道数据
    public double CH1_PV { get; set; }
    public double CH2_PV { get; set; }
    public double CH3_PV { get; set; }
    public double CH4_PV { get; set; }

    public double CH1_SV { get; set; }
    public double CH2_SV { get; set; }
    public double CH3_SV { get; set; }
    public double CH4_SV { get; set; }

    public double CH1_MV1 { get; set; }
    public double CH2_MV1 { get; set; }
    public double CH3_MV1 { get; set; }
    public double CH4_MV1 { get; set; }

    // 每个通道的运行状态 (0:待机, 1:执行, 2:程序结束, 3:程序暂停, 4:程序跳步骤)
    public int CH1_Status { get; set; }
    public int CH2_Status { get; set; }
    public int CH3_Status { get; set; }
    public int CH4_Status { get; set; }

    /// <summary>
    /// 获取指定通道的PV值
    /// </summary>
    public double GetPV(int channel) => channel switch
    {
        1 => CH1_PV,
        2 => CH2_PV,
        3 => CH3_PV,
        4 => CH4_PV,
        _ => CH1_PV
    };

    /// <summary>
    /// 获取指定通道的SV值
    /// </summary>
    public double GetSV(int channel) => channel switch
    {
        1 => CH1_SV,
        2 => CH2_SV,
        3 => CH3_SV,
        4 => CH4_SV,
        _ => CH1_SV
    };

    /// <summary>
    /// 获取指定通道的MV1值
    /// </summary>
    public double GetMV1(int channel) => channel switch
    {
        1 => CH1_MV1,
        2 => CH2_MV1,
        3 => CH3_MV1,
        4 => CH4_MV1,
        _ => CH1_MV1
    };

    /// <summary>
    /// 获取指定通道的运行状态
    /// </summary>
    public int GetStatus(int channel) => channel switch
    {
        1 => CH1_Status,
        2 => CH2_Status,
        3 => CH3_Status,
        4 => CH4_Status,
        _ => CH1_Status
    };
}

public class ModbusCommLog
{
    public DateTime Timestamp { get; set; }
    public bool IsSend { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public string HexString => BitConverter.ToString(Data).Replace("-", " ");
    public string Description { get; set; } = string.Empty;
}

public class ModbusService : IModbusService, IDisposable
{
    private IModbusMaster? _modbusMaster;
    private SerialPort? _serialPort;
    private string _portName;
    private int _baudRate;
    private byte _slaveId = 1;
    private Parity _parity = Parity.Even;
    private bool _isConnected = false;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private System.Timers.Timer? _pollingTimer;
    private int _pollingIntervalMs = 1000;
    
    private readonly ConcurrentQueue<ModbusWriteRequest> _writeQueue = new();
    
    private class ModbusWriteRequest
    {
        public ushort Address { get; set; }
        public ushort Value { get; set; }
        public TaskCompletionSource<bool> Completion { get; set; } = new();
        public string? DebugInfo { get; set; }
    }

    public event Action<ModbusData>? DataReceived;
    public event EventHandler<string>? ErrorOccurred;
    public event EventHandler<bool>? ConnectionChanged;
    public event Action<ModbusCommLog>? CommLog;

    public bool IsConnected => _isConnected;

    public ModbusService(string portName = "COM2", int baudRate = 19200)
    {
        _portName = portName;
        _baudRate = baudRate;
    }

    public ModbusService() : this("COM2", 19200)
    {
    }

    public async Task<bool> ConnectAsync(string portName, int baudRate, byte slaveAddress, Parity parity = Parity.Even)
    {
        try
        {
            _portName = portName;
            _baudRate = baudRate;
            _slaveId = slaveAddress;
            _parity = parity;

            await Task.Run(() => Connect());
            
            StartPolling();
            
            ConnectionChanged?.Invoke(this, true);
            Log.Information("Modbus 连接成功: {PortName}, BaudRate: {BaudRate}, Parity: {Parity}, SlaveId: {SlaveId}", 
                portName, baudRate, parity, slaveAddress);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Modbus 连接失败");
            ErrorOccurred?.Invoke(this, $"连接失败: {ex.Message}");
            return false;
        }
    }

    public void Connect()
    {
        try
        {
            if (_isConnected) return;

            _serialPort = new SerialPort(_portName, _baudRate)
            {
                DataBits = 8,
                Parity = _parity,
                StopBits = StopBits.One,
                ReadTimeout = 3000,
                WriteTimeout = 3000,
                RtsEnable = false,
                DtrEnable = false,
            };

            _serialPort.Open();

            _serialPort.DiscardInBuffer();
            _serialPort.DiscardOutBuffer();

            _modbusMaster = ModbusSerialMaster.CreateRtu(_serialPort);
            _modbusMaster.Transport.ReadTimeout = 3000;
            _modbusMaster.Transport.WriteTimeout = 3000;
            
            _serialPort.DataReceived += SerialPort_DataReceived;
            
            // 设置Modbus RTU传输参数
            _modbusMaster.Transport.Retries = 0;  // 不重试我们自己控制

            _isConnected = true;
            Log.Information("Modbus 连接成功，串口配置: Port={Port}, Baud={Baud}, Parity={Parity}", 
                _portName, _baudRate, _parity);
        }
        catch (Exception ex)
        {
            _isConnected = false;
            ErrorOccurred?.Invoke(this, $"连接失败: {ex.Message}");
            Log.Error(ex, "Modbus 连接失败");
            throw;
        }
    }

    public void Disconnect()
    {
        try
        {
            StopPolling();
            
            _isConnected = false;
            _modbusMaster?.Dispose();
            _modbusMaster = null;

            if (_serialPort != null && _serialPort.IsOpen)
            {
                _serialPort.DataReceived -= SerialPort_DataReceived;
                _serialPort.Close();
                _serialPort.Dispose();
                _serialPort = null;
            }
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(this, $"断开连接失败: {ex.Message}");
        }
    }

    private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        try
        {
            if (_serialPort == null || !_serialPort.IsOpen) return;

            int bytesToRead = _serialPort.BytesToRead;
            if (bytesToRead > 0)
            {
                byte[] buffer = new byte[bytesToRead];
                _serialPort.Read(buffer, 0, bytesToRead);

                CommLog?.Invoke(new ModbusCommLog
                {
                    Timestamp = DateTime.Now,
                    IsSend = false,
                    Data = buffer,
                    Description = "接收"
                });
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "捕获接收数据失败");
        }
    }

    private byte[] BuildReadRequest(byte slaveId, ushort startAddress, ushort quantity)
    {
        byte[] request = new byte[8];
        request[0] = slaveId;
        request[1] = 0x03;
        request[2] = (byte)(startAddress >> 8);
        request[3] = (byte)(startAddress & 0xFF);
        request[4] = (byte)(quantity >> 8);
        request[5] = (byte)(quantity & 0xFF);
        ushort crc = CalculateCRC(request, 6);
        request[6] = (byte)crc;
        request[7] = (byte)(crc >> 8);
        return request;
    }

    private byte[] BuildReadResponse(ushort[] registers)
    {
        byte byteCount = (byte)(registers.Length * 2);
        byte[] response = new byte[5 + byteCount];
        response[0] = _slaveId;
        response[1] = 0x03;
        response[2] = byteCount;
        for (int i = 0; i < registers.Length; i++)
        {
            response[3 + i * 2] = (byte)(registers[i] >> 8);
            response[4 + i * 2] = (byte)(registers[i] & 0xFF);
        }
        ushort crc = CalculateCRC(response, 3 + byteCount);
        response[3 + byteCount] = (byte)crc;
        response[4 + byteCount] = (byte)(crc >> 8);
        return response;
    }

    private byte[] BuildWriteSingleRegisterRequest(byte slaveId, ushort registerAddress, ushort value)
    {
        byte[] request = new byte[8];
        request[0] = slaveId;
        request[1] = 0x06;
        request[2] = (byte)(registerAddress >> 8);
        request[3] = (byte)(registerAddress & 0xFF);
        request[4] = (byte)(value >> 8);
        request[5] = (byte)(value & 0xFF);
        ushort crc = CalculateCRC(request, 6);
        request[6] = (byte)crc;
        request[7] = (byte)(crc >> 8);
        return request;
    }

    private ushort CalculateCRC(byte[] data, int length)
    {
        ushort crc = 0xFFFF;
        for (int i = 0; i < length; i++)
        {
            crc ^= data[i];
            for (int j = 0; j < 8; j++)
            {
                if ((crc & 0x0001) != 0)
                {
                    crc >>= 1;
                    crc ^= 0xA001;
                }
                else
                {
                    crc >>= 1;
                }
            }
        }
        return crc;
    }

    public ModbusData? ReadData()
    {
        WriteLog($"[ReadData] _isConnected={_isConnected}, _modbusMaster={_modbusMaster != null}");
        
        if (!_isConnected || _modbusMaster == null)
        {
            WriteLog("[ReadData] 连接未建立，返回null");
            return null;
        }

        lock (_lock)
        {
            try
            {
                ushort startAddress = 0x1000;
                ushort quantity = 45;
                
                _modbusMaster.Transport.ReadTimeout = 1000;
                
                ushort[] registers = _modbusMaster.ReadHoldingRegisters(_slaveId, startAddress, quantity);

                WriteLog($"[ReadData] 读取到registers长度={registers.Length}");
                
                if (registers == null || registers.Length < 45)
                {
                    WriteLog($"[ReadData] 寄存器数据不足(需要45个，实际{registers?.Length ?? 0}个)，返回null");
                    return null;
                }

                byte[] responseBytes = BuildReadResponse(registers);
                Log.Debug("返回: {Hex}", BitConverter.ToString(responseBytes).Replace("-", " "));
                
                CommLog?.Invoke(new ModbusCommLog
                {
                    Timestamp = DateTime.Now,
                    IsSend = false,
                    Data = responseBytes,
                    Description = "返回PV/SV/MV数据"
                });

                // CH1 数据 (registers[0-15] 对应地址 0x1000-0x100F)
                double ch1_pv = registers[0] / 10.0;
                double ch1_sv = registers[4] / 10.0;
                double ch1_mv1 = registers[8] / 10.0;

                // CH2 数据 (registers[1,5,9] 对应地址 0x1001,0x1005,0x1009)
                double ch2_pv = registers[1] / 10.0;
                double ch2_sv = registers[5] / 10.0;
                double ch2_mv1 = registers[9] / 10.0;

                // CH3 数据 (registers[2,6,10] 对应地址 0x1002,0x1006,0x100A)
                double ch3_pv = registers[2] / 10.0;
                double ch3_sv = registers[6] / 10.0;
                double ch3_mv1 = registers[10] / 10.0;

                // CH4 数据 (registers[3,7,11] 对应地址 0x1003,0x1007,0x100B)
                double ch4_pv = registers[3] / 10.0;
                double ch4_sv = registers[7] / 10.0;
                double ch4_mv1 = registers[11] / 10.0;

                double mv2 = registers[12] / 10.0;
                int ch1_status = registers[16];
                int ch2_status = registers[17];
                int ch3_status = registers[18];
                int ch4_status = registers[19];
                int currentStep = registers[44];

                WriteLog($"[ReadData] registers数组长度={registers.Length}");
                WriteLog($"[ReadData] 原始数据: CH1_PV={registers[0]}, CH2_PV={registers[1]}, CH3_PV={registers[2]}, CH4_PV={registers[3]}");
                WriteLog($"[ReadData] 计算后: CH1_PV={ch1_pv}, CH2_PV={ch2_pv}, CH3_PV={ch3_pv}, CH4_PV={ch4_pv}");

                WriteLog("[ReadData] 准备返回ModbusData");

                Log.Information("解析结果: CH1_PV={CH1_PV:F1}°C, CH2_PV={CH2_PV:F1}°C, CH3_PV={CH3_PV:F1}°C, CH4_PV={CH4_PV:F1}°C", 
                    ch1_pv, ch2_pv, ch3_pv, ch4_pv);

                return new ModbusData
                {
                    // 默认显示CH1数据（兼容旧代码）
                    PV = ch1_pv,
                    SV = ch1_sv,
                    MV1 = ch1_mv1,
                    MV2 = mv2,
                    Status = ch1_status,
                    CurrentStep = currentStep,
                    Timestamp = DateTime.Now,

                    // 多通道数据
                    CH1_PV = ch1_pv,
                    CH2_PV = ch2_pv,
                    CH3_PV = ch3_pv,
                    CH4_PV = ch4_pv,

                    CH1_SV = ch1_sv,
                    CH2_SV = ch2_sv,
                    CH3_SV = ch3_sv,
                    CH4_SV = ch4_sv,

                    CH1_MV1 = ch1_mv1,
                    CH2_MV1 = ch2_mv1,
                    CH3_MV1 = ch3_mv1,
                    CH4_MV1 = ch4_mv1,

                    // 每个通道的运行状态
                    CH1_Status = ch1_status,
                    CH2_Status = ch2_status,
                    CH3_Status = ch3_status,
                    CH4_Status = ch4_status
                };
            }
            catch (Exception ex)
            {
                WriteLog($"[ReadData] 异常: {ex.Message}");
                Log.Error(ex, "读取数据失败: {Error}", ex.Message);
                ErrorOccurred?.Invoke(this, $"读取数据失败: {ex.Message}");
                return null;
            }
        }
    }

    public void ReadDataAsync()
    {
        Task.Run(() =>
        {
            var data = ReadData();
            if (data != null)
            {
                DataReceived?.Invoke(data);
            }
        });
    }

    public async Task<ushort[]> ScanRegistersAsync(ushort startAddress, ushort quantity)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            return await Task.Run(() =>
                _modbusMaster.ReadHoldingRegisters(_slaveId, startAddress, quantity));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "扫描寄存器失败: Start={StartAddress}, Quantity={Quantity}", startAddress, quantity);
            throw;
        }
    }

    #region IModbusService Implementation

    public async Task<ModbusData> ReadAllDataAsync()
    {
        try
        {
            var data = await Task.Run(() => ReadData());
            WriteLog($"[ReadAllDataAsync] data={(data == null ? "null" : "not null")}");
            return data ?? new ModbusData { PV = 0, SV = 0, MV1 = 0, MV2 = 0, Status = 0, CurrentStep = 0, Timestamp = DateTime.Now };
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取所有数据失败");
            ErrorOccurred?.Invoke(this, $"读取所有数据失败: {ex.Message}");
            return new ModbusData { PV = 0, SV = 0, MV1 = 0, MV2 = 0, Status = 0, CurrentStep = 0, Timestamp = DateTime.Now };
        }
    }

    public async Task<double> ReadPVAsync()
    {
        try
        {
            var data = await Task.Run(() => ReadData());
            return data?.PV ?? 0.0;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取 PV 失败");
            ErrorOccurred?.Invoke(this, $"读取 PV 失败: {ex.Message}");
            return 0.0;
        }
    }

    public async Task<double> ReadSVAsync()
    {
        try
        {
            var data = await Task.Run(() => ReadData());
            return data?.SV ?? 0.0;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取 SV 失败");
            ErrorOccurred?.Invoke(this, $"读取 SV 失败: {ex.Message}");
            return 0.0;
        }
    }

    public async Task<double> ReadMVAsync()
    {
        try
        {
            var data = await Task.Run(() => ReadData());
            return data?.MV1 ?? 0.0;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取 MV 失败");
            ErrorOccurred?.Invoke(this, $"读取 MV 失败: {ex.Message}");
            return 0.0;
        }
    }

    public async Task<bool> ReadRunStatusAsync()
    {
        try
        {
            var data = await Task.Run(() => ReadData());
            return data?.Status == 1;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取运行状态失败");
            ErrorOccurred?.Invoke(this, $"读取运行状态失败: {ex.Message}");
            return false;
        }
    }

    public async Task<double> WriteSVAsync(double value, int channel = 1)
    {
        string debugPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sv_debug.txt");
        System.IO.File.AppendAllText(debugPath, $"[{DateTime.Now:HH:mm:ss.fff}] WriteSVAsync 开始, value={value}, channel={channel}\n");
        
        if (!_isConnected || _modbusMaster == null)
        {
            System.IO.File.AppendAllText(debugPath, $"[{DateTime.Now:HH:mm:ss.fff}] WriteSVAsync 失败: 未连接\n");
            throw new InvalidOperationException("未连接到设备");
        }

        ushort svAddress = channel switch
        {
            1 => RegisterAddresses.CH1_SV,
            2 => RegisterAddresses.CH2_SV,
            3 => RegisterAddresses.CH3_SV,
            4 => RegisterAddresses.CH4_SV,
            _ => throw new ArgumentException($"无效的通道号: {channel}，仅支持1-4")
        };

        ushort svRegister = (ushort)(value * 10);
        
        var writeRequest = new ModbusWriteRequest
        {
            Address = svAddress,
            Value = svRegister,
        };

        await Task.Run(() =>
        {
            lock (_lock)
            {
                try
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, writeRequest.Address, writeRequest.Value);
                }
                catch (Exception ex)
                {
                    System.IO.File.AppendAllText(debugPath, $"[{DateTime.Now:HH:mm:ss.fff}] WriteSVAsync Modbus异常: {ex.Message}\n");
                    throw;
                }
            }
        });
        
        System.IO.File.AppendAllText(debugPath, $"[{DateTime.Now:HH:mm:ss.fff}] WriteSVAsync 完成\n");
        
        return value;
    }

    public async Task WriteRegisterAsync(ushort address, ushort value)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        await Task.Run(() =>
        {
            lock (_lock)
            {
                _modbusMaster.WriteSingleRegister(_slaveId, address, value);
            }
        });
    }

    public async Task<ushort> ReadRegisterAsync(ushort address)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        return await Task.Run(() =>
        {
            lock (_lock)
            {
                ushort[] registers = _modbusMaster.ReadHoldingRegisters(_slaveId, address, 1);
                return registers[0];
            }
        });
    }

    public async Task RunAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        if (channel < 1 || channel > 4)
        {
            throw new ArgumentException($"无效的通道号: {channel}，仅支持1-4");
        }

        ushort runAddress = (ushort)(RegisterAddresses.CH1_RUN_STOP + (channel - 1));

        var writeRequest = new ModbusWriteRequest
        {
            Address = runAddress,
            Value = 1,
            DebugInfo = $"RUN CH{channel}"
        };
        
        _writeQueue.Enqueue(writeRequest);
        
        try
        {
            await writeRequest.Completion.Task;
            Log.Information("发送 RUN 命令成功 (CH{Channel}, 地址 0x{Address:X4})", channel, runAddress);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "发送 RUN 命令失败");
            ErrorOccurred?.Invoke(this, $"发送 RUN 命令失败: {ex.Message}");
            throw;
        }
    }

    public async Task StopAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        if (channel < 1 || channel > 4)
        {
            throw new ArgumentException($"无效的通道号: {channel}，仅支持1-4");
        }

        ushort runAddress = (ushort)(RegisterAddresses.CH1_RUN_STOP + (channel - 1));

        var writeRequest = new ModbusWriteRequest
        {
            Address = runAddress,
            Value = 0,
            DebugInfo = $"STOP CH{channel}"
        };
        
        _writeQueue.Enqueue(writeRequest);
        
        try
        {
            await writeRequest.Completion.Task;
            Log.Information("发送 STOP 命令成功 (CH{Channel}, 地址 0x{Address:X4})", channel, runAddress);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "发送 STOP 命令失败");
            ErrorOccurred?.Invoke(this, $"发送 STOP 命令失败: {ex.Message}");
            throw;
        }
    }

    public async Task StartAutoTuneAsync()
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        var writeRequest = new ModbusWriteRequest
        {
            Address = 0x1014,
            Value = 1,
            DebugInfo = "AutoTune"
        };
        
        _writeQueue.Enqueue(writeRequest);
        
        try
        {
            await writeRequest.Completion.Task;
            Log.Information("发送自整定 AT 命令成功");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "发送自整定 AT 命令失败");
            ErrorOccurred?.Invoke(this, $"发送自整定 AT 命令失败: {ex.Message}");
            throw;
        }
    }

    public async Task<SystemSettings> ReadSystemSettingsAsync()
    {
        var settings = new SystemSettings();

        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            ushort[] registers = await Task.Run(() =>
                _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.SYSTEM_FIRMWARE_VERSION, 20));

            settings.FirmwareVersion = registers[0].ToString("X4");
            settings.TemperatureUnit = registers[1];
            settings.ChannelEnable = registers[2];
            settings.PowerOnStartMode = registers[3];
            settings.LedStatus = registers[6];
            settings.CommWaitTime = registers[7];
            settings.Rs485AddressOffset = registers[8];
            settings.KnobPosition = registers[9];
            settings.PhysicalPosition = registers[10];
            settings.ModuleTransferPeriod = registers[11];
            settings.AnalogSamplingPeriod = registers[12];
            settings.PowerFrequency = registers[13];
            settings.DoModuleCount = registers[14];
            settings.DiModuleCount = registers[15];
            settings.AlarmInStandbyMode = registers[16];
            settings.DisturbanceCompensation = registers[17];
            settings.DynamicSvSwitch = registers[18];

            Log.Information("读取系统参数成功");
            return settings;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取系统参数失败");
            ErrorOccurred?.Invoke(this, $"读取系统参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task WriteSystemSettingsAsync(SystemSettings settings)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_TEMPERATURE_UNIT, (ushort)settings.TemperatureUnit);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_CHANNEL_ENABLE, (ushort)settings.ChannelEnable);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_POWERON_START_MODE, (ushort)settings.PowerOnStartMode);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_COMM_WAIT_TIME, (ushort)settings.CommWaitTime);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_RS485_ADDRESS_OFFSET, (ushort)settings.Rs485AddressOffset);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_MODULE_TRANSFER_PERIOD, (ushort)settings.ModuleTransferPeriod);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_ANALOG_SAMPLING_PERIOD, (ushort)settings.AnalogSamplingPeriod);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_POWER_FREQUENCY, (ushort)settings.PowerFrequency);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_ALARM_IN_STANDBY, (ushort)settings.AlarmInStandbyMode);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_DISTURBANCE_COMPENSATION, (ushort)settings.DisturbanceCompensation);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SYSTEM_DYNAMIC_SV_SWITCH, (ushort)settings.DynamicSvSwitch);
                }
            });
            Log.Information("写入系统参数成功");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "写入系统参数失败");
            ErrorOccurred?.Invoke(this, $"写入系统参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task<SensorSettings> ReadSensorSettingsAsync()
    {
        var settings = new SensorSettings();

        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            ushort[] registers = await Task.Run(() =>
                _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.INPUT_SENSOR_TYPE, 0x21));

            settings.SensorType = registers[0];
            settings.PvFilterFactor = registers[4] / 10.0;
            settings.PvFilterRange = registers[8] / 10.0;
            settings.InputErrorOffset = registers[12] / 1000.0;
            settings.InputErrorGain = registers[16] / 1000.0;
            settings.DisplayUpdateCycle = registers[20];
            settings.ColdJunctionCompensation = registers[32];

            Log.Information("读取传感器参数成功");
            return settings;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取传感器参数失败");
            ErrorOccurred?.Invoke(this, $"读取传感器参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task WriteSensorSettingsAsync(SensorSettings settings)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.INPUT_SENSOR_TYPE, (ushort)settings.SensorType);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.INPUT_PV_FILTER, (ushort)(settings.PvFilterFactor * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.INPUT_PV_FILTER_RANGE, (ushort)(settings.PvFilterRange * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.INPUT_ERROR_OFFSET, (ushort)(settings.InputErrorOffset * 1000));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.INPUT_ERROR_GAIN, (ushort)(settings.InputErrorGain * 1000));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.INPUT_DISPLAY_UPDATE, (ushort)settings.DisplayUpdateCycle);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.INPUT_COLD_JUNCTION, (ushort)settings.ColdJunctionCompensation);
                }
            });
            Log.Information("写入传感器参数成功");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "写入传感器参数失败");
            ErrorOccurred?.Invoke(this, $"写入传感器参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task<ControlSettings> ReadControlSettingsAsync()
    {
        var settings = new ControlSettings();

        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            ushort[] registers = await Task.Run(() =>
                _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.CONTROL_METHOD, 0x50));

            settings.ControlMethod = registers[0];
            settings.ControlBehavior = registers[4];
            settings.PidMode = registers[8];
            settings.SvLimitHigh = registers[24] / 10.0;
            settings.SvLimitLow = registers[28] / 10.0;
            settings.ErrorMv1Output = registers[32] / 10.0;
            settings.ErrorMv2Output = registers[36] / 10.0;
            settings.StandbyMv1Output = registers[40] / 10.0;
            settings.StandbyMv2Output = registers[44] / 10.0;
            settings.ManualMv1Output = registers[48] / 10.0;
            settings.ManualMv2Output = registers[52] / 10.0;
            settings.HeatingCoolingDeadband = registers[68] / 10.0;
            settings.OnOffSensitivity = registers[72] / 10.0;
            settings.OnOffCoolingSensitivity = registers[76] / 10.0;
            settings.ManualMode = registers[136];

            Log.Information("读取控制参数成功");
            return settings;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取控制参数失败");
            ErrorOccurred?.Invoke(this, $"读取控制参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task WriteControlSettingsAsync(ControlSettings settings)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CONTROL_METHOD, (ushort)settings.ControlMethod);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CONTROL_BEHAVIOR, (ushort)settings.ControlBehavior);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.PID_MODE, (ushort)settings.PidMode);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SV_LIMIT_HIGH, (ushort)(settings.SvLimitHigh * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.SV_LIMIT_LOW, (ushort)(settings.SvLimitLow * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ERROR_MV1_OUTPUT, (ushort)(settings.ErrorMv1Output * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ERROR_MV2_OUTPUT, (ushort)(settings.ErrorMv2Output * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.STANDBY_MV1_OUTPUT, (ushort)(settings.StandbyMv1Output * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.STANDBY_MV2_OUTPUT, (ushort)(settings.StandbyMv2Output * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.MANUAL_MV1_OUTPUT, (ushort)(settings.ManualMv1Output * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.MANUAL_MV2_OUTPUT, (ushort)(settings.ManualMv2Output * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.HEATING_COOLING_DEADBAND, (ushort)(settings.HeatingCoolingDeadband * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ONOFF_SENSITIVITY, (ushort)(settings.OnOffSensitivity * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ONOFF_COOLING_SENSITIVITY, (ushort)(settings.OnOffCoolingSensitivity * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.MANUAL_MODE, (ushort)settings.ManualMode);
                }
            });
            Log.Information("写入控制参数成功");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "写入控制参数失败");
            ErrorOccurred?.Invoke(this, $"写入控制参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task<PidParameters> ReadPidParametersAsync()
    {
        var parameters = new PidParameters();

        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            ushort[] registers = await Task.Run(() =>
                _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.PID_P, 6));

            parameters.ProportionalBand = registers[0] / 10.0;
            parameters.IntegralTime = registers[1];
            parameters.DerivativeTime = registers[2];
            parameters.CoolingProportionalBand = registers[3] / 10.0;
            parameters.CoolingIntegralTime = registers[4];
            parameters.CoolingDerivativeTime = registers[5];

            ushort[] pidGroupReg = await Task.Run(() =>
                _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.PID_GROUP_SELECT, 1));
            parameters.PidGroupSelect = pidGroupReg[0];

            Log.Information("读取PID参数成功");
            return parameters;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取PID参数失败");
            ErrorOccurred?.Invoke(this, $"读取PID参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task WritePidParametersAsync(PidParameters parameters)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.PID_P, (ushort)(parameters.ProportionalBand * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.PID_I, (ushort)parameters.IntegralTime);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.PID_D, (ushort)parameters.DerivativeTime);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.PID_COOLING_P, (ushort)(parameters.CoolingProportionalBand * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.PID_COOLING_I, (ushort)parameters.CoolingIntegralTime);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.PID_COOLING_D, (ushort)parameters.CoolingDerivativeTime);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.PID_GROUP_SELECT, (ushort)parameters.PidGroupSelect);
                }
            });
            Log.Information("写入PID参数成功");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "写入PID参数失败");
            ErrorOccurred?.Invoke(this, $"写入PID参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task<AlarmSettings> ReadAlarmSettingsAsync()
    {
        var settings = new AlarmSettings();

        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            ushort[] registers = await Task.Run(() =>
                _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.ALARM1_MODE, 0x60));

            settings.Alarm1Mode = registers[0];
            settings.Alarm1Delay = registers[4];
            settings.Alarm1Function = registers[8];
            settings.Alarm1HighLimit = registers[12] / 10.0;
            settings.Alarm1LowLimit = registers[16] / 10.0;

            settings.Alarm2Mode = registers[32];
            settings.Alarm2Delay = registers[36];
            settings.Alarm2Function = registers[40];
            settings.Alarm2HighLimit = registers[44] / 10.0;
            settings.Alarm2LowLimit = registers[48] / 10.0;

            settings.Alarm3Mode = registers[64];
            settings.Alarm3Delay = registers[68];
            settings.Alarm3Function = registers[72];
            settings.Alarm3HighLimit = registers[76] / 10.0;
            settings.Alarm3LowLimit = registers[80] / 10.0;

            Log.Information("读取报警参数成功");
            return settings;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取报警参数失败");
            ErrorOccurred?.Invoke(this, $"读取报警参数失败: {ex.Message}");
            throw;
        }
    }

    public async Task WriteAlarmSettingsAsync(AlarmSettings settings)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM1_MODE, (ushort)settings.Alarm1Mode);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM1_DELAY, (ushort)settings.Alarm1Delay);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM1_FUNCTION, (ushort)settings.Alarm1Function);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM1_HIGH_LIMIT, (ushort)(settings.Alarm1HighLimit * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM1_LOW_LIMIT, (ushort)(settings.Alarm1LowLimit * 10));

                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM2_MODE, (ushort)settings.Alarm2Mode);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM2_DELAY, (ushort)settings.Alarm2Delay);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM2_FUNCTION, (ushort)settings.Alarm2Function);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM2_HIGH_LIMIT, (ushort)(settings.Alarm2HighLimit * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM2_LOW_LIMIT, (ushort)(settings.Alarm2LowLimit * 10));

                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM3_MODE, (ushort)settings.Alarm3Mode);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM3_DELAY, (ushort)settings.Alarm3Delay);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM3_FUNCTION, (ushort)settings.Alarm3Function);
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM3_HIGH_LIMIT, (ushort)(settings.Alarm3HighLimit * 10));
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.ALARM3_LOW_LIMIT, (ushort)(settings.Alarm3LowLimit * 10));
                }
            });
            Log.Information("写入报警参数成功");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "写入报警参数失败");
            ErrorOccurred?.Invoke(this, $"写入报警参数失败: {ex.Message}");
            throw;
        }
    }

    #endregion

    public void SetPollingInterval(int intervalMs)
    {
        _pollingIntervalMs = Math.Max(100, intervalMs);
        if (_pollingTimer != null)
        {
            _pollingTimer.Interval = _pollingIntervalMs;
        }
    }

    private void StartPolling()
    {
        StopPolling();
        
        _pollingTimer = new System.Timers.Timer(_pollingIntervalMs);
        _pollingTimer.Elapsed += OnPollingTimerElapsed;
        _pollingTimer.AutoReset = true;
        _pollingTimer.Start();
        
        Log.Information("Modbus 自动轮询已启动，间隔 {Interval}ms", _pollingIntervalMs);
    }

    private void StopPolling()
    {
        if (_pollingTimer != null)
        {
            _pollingTimer.Stop();
            _pollingTimer.Elapsed -= OnPollingTimerElapsed;
            _pollingTimer.Dispose();
            _pollingTimer = null;
            Log.Information("Modbus 自动轮询已停止");
        }
    }

    private async void OnPollingTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        _pollingTimer?.Stop();
        
        try
        {
            WriteLog("[轮询] 定时器触发，开始处理...");
            
            while (_writeQueue.TryDequeue(out var writeReq))
            {
                try
                {
                    WriteLog($"[轮询] 处理写请求: 地址={writeReq.Address:X4}, 值={writeReq.Value}, Info={writeReq.DebugInfo}");
                    
                    lock (_lock)
                    {
                        _modbusMaster!.Transport.WriteTimeout = 3000;
                        _modbusMaster.WriteSingleRegister(_slaveId, writeReq.Address, writeReq.Value);
                    }
                    
                    writeReq.Completion.TrySetResult(true);
                    WriteLog($"[轮询] 写请求完成: {writeReq.DebugInfo}");
                    Thread.Sleep(50);
                }
                catch (Exception ex)
                {
                    writeReq.Completion.TrySetResult(false);
                    WriteLog($"[轮询] 写请求失败: {ex.Message}");
                    Log.Error(ex, "轮询中写入失败: {Info}", writeReq.DebugInfo);
                }
            }
            
            var data = await ReadAllDataAsync();
            
            WriteLog($"[轮询] 读取完成: PV={data?.PV}, SV={data?.SV}, MV={data?.MV1}");
            
            if (data != null)
            {
                DataReceived?.Invoke(data);
                WriteLog("[轮询] DataReceived事件已触发");
            }
        }
        catch (Exception ex)
        {
            WriteLog($"[轮询] 错误: {ex.Message}");
            Log.Error(ex, "自动轮询读取数据失败");
        }
        finally
        {
            if (_isConnected)
                _pollingTimer?.Start();
        }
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

    public void Dispose()
    {
        Disconnect();
    }

    #region 程序控制方法

    public async Task DownloadProgramAsync(DeviceProgramConfig config, int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        Log.Information("开始下载程序到设备, 步骤数={Count}, 循环={Loop}",
            config.ValidStepCount, config.LoopCount);

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_RUN_STOP, (ushort)RegisterAddresses.STOP_VALUE);
                }
            });
            await Task.Delay(100);

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_CONTROL_MODE, RegisterAddresses.CONTROL_MODE_PROGRAM_PID);
                }
            });
            await Task.Delay(50);

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_TIME_UNIT, (ushort)config.TimeUnit);
                }
            });
            await Task.Delay(50);

            for (int i = 0; i < config.Steps.Count && i < 16; i++)
            {
                var step = config.Steps[i];
                ushort tempAddr = (ushort)(RegisterAddresses.CH1_STEP_BASE + i * 8);
                ushort tempValue = (ushort)(step.TargetTemperature * 10);

                await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        _modbusMaster.WriteSingleRegister(_slaveId, tempAddr, tempValue);
                    }
                });
                await Task.Delay(30);

                ushort timeAddr = (ushort)(RegisterAddresses.CH1_STEP_BASE + i * 8 + 4);
                ushort timeValue = (ushort)step.HoldTime;

                await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        _modbusMaster.WriteSingleRegister(_slaveId, timeAddr, timeValue);
                    }
                });
                await Task.Delay(30);

                Log.Debug("写入步骤{Step}: 温度={Temp}°C, 时间={Time}",
                    i, step.TargetTemperature, step.HoldTime);
            }

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_VALID_STEPS,
                        (ushort)(config.ValidStepCount - 1));
                }
            });
            await Task.Delay(50);

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_LOOP_COUNT,
                        (ushort)config.LoopCount);
                }
            });
            await Task.Delay(50);

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_LINK_PROGRAM,
                        (ushort)config.EndAction);
                }
            });
            await Task.Delay(50);

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_START_PATTERN, 0);
                }
            });
            await Task.Delay(30);

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_START_STEP,
                        (ushort)config.StartStep);
                }
            });
            await Task.Delay(30);

            if (config.StartRamp > 0)
            {
                await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_START_RAMP,
                            (ushort)(config.StartRamp * 10));
                    }
                });
            }

            Log.Information("程序下载完成, 步骤数={Count}", config.ValidStepCount);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "下载程序失败");
            throw;
        }
    }

    public async Task StartProgramAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        Log.Information("启动程序");

        await Task.Run(() =>
        {
            lock (_lock)
            {
                _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_CONTROL_MODE, RegisterAddresses.CONTROL_MODE_PROGRAM_PID);
            }
        });
        await Task.Delay(50);

        await Task.Run(() =>
        {
            lock (_lock)
            {
                _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_RUN_STOP, (ushort)RegisterAddresses.START_VALUE);
            }
        });

        Log.Information("程序已启动");
    }

    public async Task PauseProgramAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        Log.Information("暂停程序");

        await Task.Run(() =>
        {
            lock (_lock)
            {
                _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_RUN_STOP, (ushort)RegisterAddresses.PAUSE_VALUE);
            }
        });
    }

    public async Task<ProgramRunStatus> ReadProgramStatusAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        var status = new ProgramRunStatus();

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    ushort[] registers = _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.CH1_DYNAMIC_TARGET, 20);
                    status.DynamicTarget = registers[0] / 10.0;
                    status.CurrentStep = registers[7];
                    status.RemainingMinutes = registers[12];
                    status.RemainingSeconds = registers[13];
                    status.RemainingLoops = registers[15];
                    status.ProgramStatus = registers[16];
                }
            });

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    status.RunStopValue = _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.CH1_RUN_STOP, 1)[0];
                }
            });

            await Task.Run(() =>
            {
                lock (_lock)
                {
                    status.InputStatus = _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.CH1_INPUT_STATUS, 1)[0];
                }
            });
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取程序状态失败");
        }

        return status;
    }

    public async Task StopProgramAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        Log.Information("程序已停止");

        await Task.Run(() =>
        {
            lock (_lock)
            {
                _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_RUN_STOP, RegisterAddresses.STOP_VALUE);
            }
        });
    }

    public async Task ResumeProgramAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        Log.Information("程序已恢复");

        await Task.Run(() =>
        {
            lock (_lock)
            {
                _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_RUN_STOP, RegisterAddresses.RUN_VALUE);
            }
        });
    }

    public async Task JumpToNextStepAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        Log.Information("跳步骤");

        await Task.Run(() =>
        {
            lock (_lock)
            {
                _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_RUN_STOP, RegisterAddresses.JUMP_STEP_VALUE);
            }
        });

        await Task.Delay(100);

        await Task.Run(() =>
        {
            lock (_lock)
            {
                _modbusMaster.WriteSingleRegister(_slaveId, RegisterAddresses.CH1_RUN_STOP, RegisterAddresses.RUN_VALUE);
            }
        });
    }

    public async Task<DeviceProgramConfig> ReadProgramConfigAsync(int channel = 1)
    {
        if (!_isConnected || _modbusMaster == null)
        {
            throw new InvalidOperationException("未连接到设备");
        }

        var config = new DeviceProgramConfig();

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    config.TimeUnit = _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.CH1_TIME_UNIT, 1)[0];
                    int validSteps = _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.CH1_VALID_STEPS, 1)[0] + 1;
                    config.ValidStepCount = validSteps;
                    config.LoopCount = _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.CH1_LOOP_COUNT, 1)[0];
                    config.EndAction = _modbusMaster.ReadHoldingRegisters(_slaveId, RegisterAddresses.CH1_LINK_PROGRAM, 1)[0];
                }
            });

            for (int i = 0; i < config.ValidStepCount && i < 16; i++)
            {
                ushort tempAddr = (ushort)(RegisterAddresses.CH1_STEP_BASE + i * 8);
                ushort timeAddr = (ushort)(tempAddr + 4);

                int tempValue = 0, timeValue = 0;
                await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        tempValue = _modbusMaster.ReadHoldingRegisters(_slaveId, tempAddr, 1)[0];
                        timeValue = _modbusMaster.ReadHoldingRegisters(_slaveId, timeAddr, 1)[0];
                    }
                });

                config.Steps.Add(new DeviceProgramStep
                {
                    StepNumber = i,
                    TargetTemperature = tempValue / 10.0,
                    HoldTime = timeValue
                });
            }

            Log.Information("读取程序配置完成, 步骤数={Count}", config.ValidStepCount);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "读取程序配置失败");
            throw;
        }

        return config;
    }

    #endregion
}
