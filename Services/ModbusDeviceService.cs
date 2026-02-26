using System.IO.Ports;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using Modbus.Device;

namespace Labmaster.Services;

public class ModbusDeviceData
{
    public string DeviceId { get; set; } = string.Empty;
    public double PV { get; set; }
    public double SV { get; set; }
    public RunState RunState { get; set; }
    public int CurrentStep { get; set; }
    public DateTime Timestamp { get; set; }
    public bool IsConnected { get; set; }
    public DeviceWorkingState WorkingState { get; set; }
}

public class ModbusDeviceConfig
{
    public string DeviceId { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string PortName { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public byte SlaveId { get; set; } = 1;
    public int PollingIntervalMs { get; set; } = 200;
    public int ReadTimeoutMs { get; set; } = 1000;
    public int WriteTimeoutMs { get; set; } = 1000;
    public int ReconnectDelayMs { get; set; } = 3000;
    public int CommandTimeoutMs { get; set; } = 3000;
    public int CommandRetryCount { get; set; } = 3;
}

public class ModbusDeviceService : IDisposable
{
    private readonly ModbusDeviceConfig _config;
    private readonly DeviceStateMachine _stateMachine;
    private readonly AlarmService? _alarmService;
    private readonly InterlockService? _interlockService;
    private SerialPort? _serialPort;
    private IModbusMaster? _modbusMaster;
    private CancellationTokenSource? _cts;
    private Task? _pollingTask;
    private readonly object _lock = new();
    private bool _isRunning = false;
    private bool _isConnected = false;
    private ModbusDeviceData? _lastData;

    public event Action<ModbusDeviceData>? DataUpdated;
    public event Action<string, string>? ErrorOccurred;
    public event Action<string>? Connected;
    public event Action<string>? Disconnected;
    public event EventHandler<StateChangedEventArgs>? StateChanged
    {
        add => _stateMachine.StateChanged += value;
        remove => _stateMachine.StateChanged -= value;
    }

    public string DeviceId => _config.DeviceId;
    public bool IsRunning => _isRunning;
    public bool IsConnected => _isConnected;
    public DeviceWorkingState CurrentState => _stateMachine.CurrentState;
    public InterlockState? CurrentInterlockState => _interlockService?.CurrentState;

    public ModbusDeviceService(ModbusDeviceConfig config, AlarmService? alarmService = null, InterlockService? interlockService = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _stateMachine = new DeviceStateMachine();
        _alarmService = alarmService;
        _interlockService = interlockService;
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_isRunning) return;

            _isRunning = true;
            _cts = new CancellationTokenSource();
            _pollingTask = Task.Run(() => PollingLoopAsync(_cts.Token));
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            if (!_isRunning) return;

            _isRunning = false;
            _cts?.Cancel();

            try
            {
                _pollingTask?.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
            }

            DisconnectInternal();
        }
    }

    private async Task PollingLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && _isRunning)
        {
            try
            {
                if (!_isConnected)
                {
                    await ConnectAsync(cancellationToken);
                }

                if (_isConnected)
                {
                    await ReadAndPublishDataAsync(cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke(DeviceId, $"轮询异常: {ex.Message}");
                DisconnectInternal();
                await Task.Delay(_config.ReconnectDelayMs, cancellationToken);
            }

            await Task.Delay(_config.PollingIntervalMs, cancellationToken);
        }
    }

    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            DisconnectInternal();

            _serialPort = new SerialPort(_config.PortName, _config.BaudRate)
            {
                DataBits = 8,
                Parity = Parity.None,
                StopBits = StopBits.One,
                ReadTimeout = _config.ReadTimeoutMs,
                WriteTimeout = _config.WriteTimeoutMs
            };

            await Task.Run(() => _serialPort.Open(), cancellationToken);

            _modbusMaster = ModbusSerialMaster.CreateRtu(_serialPort);
            _modbusMaster.Transport.ReadTimeout = _config.ReadTimeoutMs;
            _modbusMaster.Transport.WriteTimeout = _config.WriteTimeoutMs;

            _isConnected = true;
            _stateMachine.TransitionTo(DeviceWorkingState.Idle);
            Connected?.Invoke(DeviceId);
        }
        catch (Exception ex)
        {
            _isConnected = false;
            _stateMachine.TransitionTo(DeviceWorkingState.Disconnected);
            ErrorOccurred?.Invoke(DeviceId, $"连接失败: {ex.Message}");
            throw;
        }
    }

    private void DisconnectInternal()
    {
        try
        {
            _isConnected = false;

            _modbusMaster?.Dispose();
            _modbusMaster = null;

            if (_serialPort != null)
            {
                if (_serialPort.IsOpen)
                {
                    _serialPort.Close();
                }
                _serialPort.Dispose();
                _serialPort = null;
            }

            _stateMachine.TransitionTo(DeviceWorkingState.Disconnected);
            Disconnected?.Invoke(DeviceId);
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(DeviceId, $"断开连接异常: {ex.Message}");
        }
    }

    private async Task ReadAndPublishDataAsync(CancellationToken cancellationToken)
    {
        if (_modbusMaster == null) return;

        try
        {
            // 读取温度数据和报警状态
            ushort[] registers = await Task.Run(() =>
                _modbusMaster.ReadHoldingRegisters(_config.SlaveId, RegisterAddresses.PV, 50),
                cancellationToken);

            var runState = RegisterMap.ParseRunState(registers[0x10]);
            var workingState = MapRunStateToWorkingState(runState);

            // 读取报警状态寄存器 (0x1030 - 0x1000 = 0x30 = 48)
            ushort alarmStatusValue = registers.Length > 0x30 ? registers[0x30] : (ushort)0;

            _stateMachine.TransitionTo(workingState);

            var data = new ModbusDeviceData
            {
                DeviceId = DeviceId,
                PV = RegisterMap.ParsePV(registers[0]),
                SV = RegisterMap.ParseSV(registers[4]),
                RunState = runState,
                CurrentStep = RegisterMap.ParseCurrentStep(registers[0x2C]),
                Timestamp = DateTime.Now,
                IsConnected = true,
                WorkingState = workingState
            };

            _lastData = data;
            DataUpdated?.Invoke(data);

            // 处理协议级报警
            _alarmService?.ProcessAlarmStatus(DeviceId, alarmStatusValue);

            // 检查是否有严重报警，影响状态机
            if (_alarmService != null && _alarmService.HasCriticalAlarm(DeviceId))
            {
                _stateMachine.TransitionTo(DeviceWorkingState.Alarm);
            }

            // 安全联锁检查 - 自动停止
            if (_interlockService != null && _interlockService.ShouldAutoStop(DeviceId))
            {
                if (_stateMachine.CurrentState == DeviceWorkingState.Running)
                {
                    ErrorOccurred?.Invoke(DeviceId, "安全联锁触发自动停止");
                    _ = Task.Run(async () => await ExecuteCommandAsync(DeviceCommand.Stop));
                }
            }
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(DeviceId, $"读取数据失败: {ex.Message}");
            throw;
        }
    }

    private static DeviceWorkingState MapRunStateToWorkingState(RunState runState)
    {
        return runState switch
        {
            RunState.Stopped => DeviceWorkingState.Idle,
            RunState.Running => DeviceWorkingState.Running,
            RunState.Paused => DeviceWorkingState.Paused,
            RunState.Error => DeviceWorkingState.Alarm,
            _ => DeviceWorkingState.Idle
        };
    }

    public async Task<CommandResult> ExecuteCommandAsync(DeviceCommand command)
    {
        var stopwatch = Stopwatch.StartNew();

        if (!_isConnected || _modbusMaster == null)
        {
            return new CommandResult
            {
                Success = false,
                Message = "设备未连接",
                ExecutionTime = stopwatch.Elapsed
            };
        }

        // 联锁检查 - Start命令需要特殊检查
        if (command == DeviceCommand.Start && _interlockService != null)
        {
            var interlockResult = _interlockService.CanExecuteStart(DeviceId);
            if (!interlockResult.IsAllowed)
            {
                return new CommandResult
                {
                    Success = false,
                    Message = $"联锁阻止: {interlockResult.Reason}",
                    ExecutionTime = stopwatch.Elapsed
                };
            }
        }

        if (!_stateMachine.CanExecuteCommand(command))
        {
            return new CommandResult
            {
                Success = false,
                Message = $"当前状态 {_stateMachine.CurrentState} 不允许执行 {command} 命令",
                ExecutionTime = stopwatch.Elapsed
            };
        }

        var expectedState = GetExpectedState(command);

        for (int attempt = 0; attempt < _config.CommandRetryCount; attempt++)
        {
            try
            {
                await Task.Run(() =>
                    _modbusMaster.WriteSingleRegister(_config.SlaveId, RegisterAddresses.Command, (ushort)command));

                bool confirmed = await WaitForStateChangeAsync(expectedState, _config.CommandTimeoutMs);

                if (confirmed)
                {
                    stopwatch.Stop();
                    return new CommandResult
                    {
                        Success = true,
                        Message = $"命令 {command} 执行成功",
                        FinalState = _stateMachine.CurrentState,
                        ExecutionTime = stopwatch.Elapsed
                    };
                }

                if (attempt < _config.CommandRetryCount - 1)
                {
                    await Task.Delay(100);
                }
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke(DeviceId, $"命令执行异常 (尝试 {attempt + 1}): {ex.Message}");
            }
        }

        stopwatch.Stop();
        return new CommandResult
        {
            Success = false,
            Message = $"命令 {command} 执行失败，未能在 {_config.CommandTimeoutMs}ms 内确认状态变化",
            FinalState = _stateMachine.CurrentState,
            ExecutionTime = stopwatch.Elapsed
        };
    }

    private async Task<bool> WaitForStateChangeAsync(DeviceWorkingState expectedState, int timeoutMs)
    {
        var cts = new CancellationTokenSource(timeoutMs);
        var tcs = new TaskCompletionSource<bool>();

        void OnStateChanged(object? sender, StateChangedEventArgs e)
        {
            if (e.NewState == expectedState)
            {
                tcs.TrySetResult(true);
            }
        }

        _stateMachine.StateChanged += OnStateChanged;

        try
        {
            if (_stateMachine.CurrentState == expectedState)
            {
                return true;
            }

            using (cts.Token.Register(() => tcs.TrySetResult(false)))
            {
                return await tcs.Task;
            }
        }
        finally
        {
            _stateMachine.StateChanged -= OnStateChanged;
        }
    }

    private static DeviceWorkingState GetExpectedState(DeviceCommand command)
    {
        return command switch
        {
            DeviceCommand.Start => DeviceWorkingState.Running,
            DeviceCommand.Stop => DeviceWorkingState.Idle,
            DeviceCommand.Pause => DeviceWorkingState.Paused,
            DeviceCommand.Reset => DeviceWorkingState.Idle,
            _ => DeviceWorkingState.Idle
        };
    }

    public async Task<CommandResult> WriteTargetTemperatureAsync(double targetTemperature)
    {
        var stopwatch = Stopwatch.StartNew();

        if (!_isConnected || _modbusMaster == null)
        {
            return new CommandResult
            {
                Success = false,
                Message = "设备未连接",
                ExecutionTime = stopwatch.Elapsed
            };
        }

        try
        {
            ushort value = RegisterMap.FormatSV(targetTemperature);
            await Task.Run(() =>
                _modbusMaster.WriteSingleRegister(_config.SlaveId, RegisterAddresses.SV, value));

            stopwatch.Stop();
            return new CommandResult
            {
                Success = true,
                Message = $"目标温度 {targetTemperature}°C 已写入",
                ExecutionTime = stopwatch.Elapsed
            };
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new CommandResult
            {
                Success = false,
                Message = $"写入目标温度失败: {ex.Message}",
                ExecutionTime = stopwatch.Elapsed
            };
        }
    }

    public async Task<CommandResult> StartRunAsync()
    {
        return await ExecuteCommandAsync(DeviceCommand.Start);
    }

    public async Task<CommandResult> StopRunAsync()
    {
        return await ExecuteCommandAsync(DeviceCommand.Stop);
    }

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}
