using System;

namespace MicroscopeTempController.Models
{
    /// <summary>
    /// 温度记录数据模型（用于数据库存储）
    /// </summary>
    public class TemperatureRecord
    {
        /// <summary>
        /// 记录ID（数据库主键，自增）
        /// </summary>
        public int Id { get; set; }

        /// <summary>
        /// 记录时间戳
        /// </summary>
        public DateTime Timestamp { get; set; }

        /// <summary>
        /// 设定温度 SV (°C)
        /// </summary>
        public double SetValue { get; set; }

        /// <summary>
        /// 实际温度 PV (°C)
        /// </summary>
        public double ProcessValue { get; set; }

        /// <summary>
        /// 输出百分比 MV (%)
        /// </summary>
        public double OutputPercent { get; set; }

        /// <summary>
        /// 当前控制模式: Manual/Step/Ramp
        /// </summary>
        public string Mode { get; set; } = string.Empty;

        /// <summary>
        /// 当前段号（仅在 Step/Ramp 模式下有值）
        /// </summary>
        public int? SegmentIndex { get; set; }

        /// <summary>
        /// 偏差 PV - SV (°C) - 显示用
        /// </summary>
        public double Deviation => ProcessValue - SetValue;

        /// <summary>
        /// 格式化偏差字符串 (显示用)
        /// </summary>
        public string DeviationDisplay
        {
            get
            {
                var d = Deviation;
                if (Math.Abs(d) < 0.01) return "0.0";
                return d > 0 ? $"+{d:F1}" : $"{d:F1}";
            }
        }

        /// <summary>
        /// 格式化程序段 (显示用)
        /// </summary>
        public string SegmentDisplay => SegmentIndex.HasValue ? $"Step-{SegmentIndex + 1}" : "-";

        /// <summary>
        /// 加热状态显示
        /// </summary>
        public string HeatingStatus => Mode == "Manual" ? "开" : (OutputPercent > 0 ? "开" : "关");

        /// <summary>
        /// 制冷状态显示
        /// </summary>
        public string CoolingStatus => "关";

        /// <summary>
        /// 从 RuntimeData 创建 TemperatureRecord
        /// </summary>
        public static TemperatureRecord FromRuntimeData(Labmaster.Models.RuntimeData data, string mode, int? segmentIndex = null, double outputPercent = 0)
        {
            return new TemperatureRecord
            {
                Timestamp = data.Timestamp,
                SetValue = data.TargetTemperature,
                ProcessValue = data.RealTemperature,
                OutputPercent = outputPercent,
                Mode = mode,
                SegmentIndex = segmentIndex
            };
        }
    }
}
