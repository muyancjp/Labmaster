using CommunityToolkit.Mvvm.ComponentModel;
using System;

namespace MicroscopeTempController.Models
{
    /// <summary>
    /// 多段程序的单段定义
    /// </summary>
    public partial class StepSegment : ObservableObject
    {
        /// <summary>
        /// 段号（1-8）
        /// </summary>
        [ObservableProperty]
        private int _segmentNumber;

        /// <summary>
        /// 目标温度 (°C)
        /// </summary>
        [ObservableProperty]
        private double _targetTemperature;

        /// <summary>
        /// 升温/降温时间（从当前温度到目标温度所需时间）
        /// </summary>
        [ObservableProperty]
        private TimeSpan _rampTime;

        /// <summary>
        /// 保温时间（到达目标温度后保持的时间）
        /// </summary>
        [ObservableProperty]
        private TimeSpan _soakTime;

        /// <summary>
        /// 是否启用此段
        /// </summary>
        [ObservableProperty]
        private bool _isEnabled = true;

        /// <summary>
        /// 构造函数
        /// </summary>
        public StepSegment()
        {
            SegmentNumber = 1;
            TargetTemperature = 25.0;
            RampTime = TimeSpan.FromMinutes(5);
            SoakTime = TimeSpan.FromMinutes(10);
        }

        /// <summary>
        /// 带参数的构造函数
        /// </summary>
        public StepSegment(int segmentNumber, double targetTemp, TimeSpan rampTime, TimeSpan soakTime)
        {
            SegmentNumber = segmentNumber;
            TargetTemperature = targetTemp;
            RampTime = rampTime;
            SoakTime = soakTime;
            IsEnabled = true;
        }
    }
}
