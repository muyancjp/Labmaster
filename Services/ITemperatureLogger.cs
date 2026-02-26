using MicroscopeTempController.Models;
using System;

namespace MicroscopeTempController.Services
{
    /// <summary>
    /// 温度记录服务接口
    /// </summary>
    public interface ITemperatureLogger
    {
        /// <summary>
        /// 启动记录
        /// </summary>
        void Start();

        /// <summary>
        /// 停止记录
        /// </summary>
        void Stop();

        /// <summary>
        /// 是否正在记录
        /// </summary>
        bool IsLogging { get; }

        /// <summary>
        /// 设置记录间隔（秒）- 已废弃，数据记录由 ModbusService 轮询驱动
        /// </summary>
        [System.Obsolete("已废弃，数据记录由 ModbusService 轮询驱动")]
        void SetInterval(int seconds);

        /// <summary>
        /// 设置当前控制模式（Manual/Step/Ramp）
        /// </summary>
        void SetCurrentMode(string mode);

        /// <summary>
        /// 设置当前段号（用于 Step/Ramp 模式）
        /// </summary>
        void SetCurrentSegment(int? segmentIndex);

        /// <summary>
        /// 新记录已记录事件（用于实时曲线更新）
        /// </summary>
        event EventHandler<TemperatureRecord>? NewRecordLogged;

        /// <summary>
        /// 记录错误事件
        /// </summary>
        event EventHandler<string>? LogError;
    }
}
