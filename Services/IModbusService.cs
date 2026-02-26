using System;
using System.Threading.Tasks;
using Labmaster.Services;

namespace MicroscopeTempController.Services
{
    /// <summary>
    /// Modbus 通讯服务接口
    /// </summary>
    public interface IModbusService
    {
        #region 连接管理
        /// <summary>
        /// 连接到设备
        /// </summary>
        /// <param name="portName">串口名称（如 "COM3"）</param>
        /// <param name="baudRate">波特率</param>
        /// <param name="slaveAddress">从站地址</param>
        /// <param name="parity">校验位</param>
        /// <returns>是否连接成功</returns>
        Task<bool> ConnectAsync(string portName, int baudRate, byte slaveAddress, System.IO.Ports.Parity parity = System.IO.Ports.Parity.Even);

        /// <summary>
        /// 断开连接
        /// </summary>
        void Disconnect();

        /// <summary>
        /// 是否已连接
        /// </summary>
        bool IsConnected { get; }
        #endregion

        #region 数据读取
        /// <summary>
        /// 读取所有数据（PV、SV、MV等）- 只发送一次Modbus请求
        /// </summary>
        /// <returns>ModbusData 包含所有数据</returns>
        Task<ModbusData> ReadAllDataAsync();

        /// <summary>
        /// 读取实际温度 PV (Process Value)
        /// </summary>
        /// <returns>实际温度（°C）</returns>
        Task<double> ReadPVAsync();

        /// <summary>
        /// 读取设定温度 SV (Set Value)
        /// </summary>
        /// <returns>设定温度（°C）</returns>
        Task<double> ReadSVAsync();

        /// <summary>
        /// 读取输出百分比 MV (Manipulated Value)
        /// </summary>
        /// <returns>输出百分比（0-100%）</returns>
        Task<double> ReadMVAsync();

        /// <summary>
        /// 读取运行状态
        /// </summary>
        /// <returns>true=运行中, false=停止</returns>
        Task<bool> ReadRunStatusAsync();
        #endregion

        #region 数据写入
        /// <summary>
        /// 写入设定温度 SV
        /// </summary>
        /// <param name="value">目标温度（°C）</param>
        Task<double> WriteSVAsync(double value, int channel = 1);

        /// <summary>
        /// 启动控制（发送 RUN 命令）
        /// </summary>
        /// <param name="channel">通道号 (1-4)</param>
        Task RunAsync(int channel = 1);

        /// <summary>
        /// 停止控制（发送 STOP 命令）
        /// </summary>
        /// <param name="channel">通道号 (1-4)</param>
        Task StopAsync(int channel = 1);

        /// <summary>
        /// 启动自整定 AT (Auto Tuning)
        /// </summary>
        Task StartAutoTuneAsync();
        #endregion

        #region 事件
        /// <summary>
        /// 通讯错误事件
        /// </summary>
        event EventHandler<string>? ErrorOccurred;

        /// <summary>
        /// 连接状态变化事件
        /// </summary>
        event EventHandler<bool>? ConnectionChanged;

        /// <summary>
        /// 收到Modbus数据事件
        /// </summary>
        event Action<ModbusData>? DataReceived;
        #endregion
    }
}
