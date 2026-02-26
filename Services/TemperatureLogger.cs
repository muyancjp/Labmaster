using Labmaster.Services;
using MicroscopeTempController.Models;
using Serilog;
using System;

namespace MicroscopeTempController.Services
{
    public class TemperatureLogger : ITemperatureLogger
    {
        private readonly IModbusService _modbusService;
        private readonly IDatabaseService _databaseService;

        private string _currentMode = "Manual";
        private int? _currentSegmentIndex = null;
        private bool _isLogging = false;

        public bool IsLogging => _isLogging;

        public event EventHandler<TemperatureRecord>? NewRecordLogged;

        public event EventHandler<string>? LogError;

        public TemperatureLogger(IModbusService modbusService, IDatabaseService databaseService)
        {
            _modbusService = modbusService ?? throw new ArgumentNullException(nameof(modbusService));
            _databaseService = databaseService ?? throw new ArgumentNullException(nameof(databaseService));
        }

        public void Start()
        {
            if (_isLogging)
            {
                Log.Warning("温度记录服务已在运行");
                System.Diagnostics.Debug.WriteLine("[温度Logger] 已在运行，跳过");
                return;
            }

            if (!_modbusService.IsConnected)
            {
                string error = "无法启动温度记录：设备未连接";
                System.Diagnostics.Debug.WriteLine($"[温度Logger] {error}");
                Log.Error(error);
                LogError?.Invoke(this, error);
                return;
            }

            _modbusService.DataReceived += OnModbusDataReceived;
            _isLogging = true;
            
            System.Diagnostics.Debug.WriteLine("[温度Logger] 已启动，订阅 DataReceived 事件");
            Log.Information("温度记录服务已启动，订阅 DataReceived 事件");
        }

        public void Stop()
        {
            if (!_isLogging)
                return;

            _modbusService.DataReceived -= OnModbusDataReceived;
            _isLogging = false;
            Log.Information("温度记录服务已停止");
        }

        public void SetInterval(int seconds)
        {
            Log.Debug("SetInterval 已废弃，数据记录由 ModbusService 轮询驱动");
        }

        public void SetCurrentMode(string mode)
        {
            _currentMode = mode ?? "Manual";
        }

        public void SetCurrentSegment(int? segmentIndex)
        {
            _currentSegmentIndex = segmentIndex;
        }

        private void OnModbusDataReceived(ModbusData data)
        {
            if (!_isLogging) return;

            try
            {
                var record = new TemperatureRecord
                {
                    Timestamp = DateTime.Now,
                    SetValue = data.SV,
                    ProcessValue = data.PV,
                    OutputPercent = data.MV1,
                    Mode = _currentMode,
                    SegmentIndex = _currentSegmentIndex
                };

                _databaseService.InsertRecord(record);
                NewRecordLogged?.Invoke(this, record);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[错误] 温度记录失败: {ex.Message}");
                Log.Error(ex, "温度记录失败");
                LogError?.Invoke(this, $"温度记录失败: {ex.Message}");
            }
        }
    }
}
