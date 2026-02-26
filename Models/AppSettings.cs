using Newtonsoft.Json;
using System;
using System.IO;

namespace MicroscopeTempController.Models
{
    /// <summary>
    /// 应用程序设置
    /// </summary>
    public class AppSettings
    {
        #region 通讯设置
        /// <summary>
        /// 串口号（如 "COM3"）
        /// </summary>
        public string PortName { get; set; } = "COM1";

        /// <summary>
        /// 波特率
        /// </summary>
        public int BaudRate { get; set; } = 9600;

        /// <summary>
        /// Modbus 从站地址
        /// </summary>
        public byte SlaveAddress { get; set; } = 1;
        #endregion

        #region 采集设置
        /// <summary>
        /// 轮询间隔（毫秒）
        /// </summary>
        public int PollingIntervalMs { get; set; } = 500;

        /// <summary>
        /// 记录间隔（秒）
        /// </summary>
        public int RecordIntervalSeconds { get; set; } = 1;
        #endregion

        #region 温度限制（与 DeviceProfile 整合）
        /// <summary>
        /// 最低温度限制 (°C)
        /// </summary>
        public double MinTemperature { get; set; } = -50.0;

        /// <summary>
        /// 最高温度限制 (°C)
        /// </summary>
        public double MaxTemperature { get; set; } = 300.0;

        /// <summary>
        /// 安全最低温度 (°C)
        /// </summary>
        public double SafeMinTemperature { get; set; } = 0.0;

        /// <summary>
        /// 安全最高温度 (°C)
        /// </summary>
        public double SafeMaxTemperature { get; set; } = 200.0;

        /// <summary>
        /// 最大升温速率 (°C/min)
        /// </summary>
        public double MaxRampRate { get; set; } = 10.0;
        #endregion

        private static readonly string SettingsFilePath = "appsettings.json";

        /// <summary>
        /// 保存设置到文件
        /// </summary>
        public void Save()
        {
            try
            {
                string json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(SettingsFilePath, json);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"保存设置失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 从文件加载设置
        /// </summary>
        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath);
                    var settings = JsonConvert.DeserializeObject<AppSettings>(json);
                    return settings ?? new AppSettings();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"加载设置失败: {ex.Message}");
            }

            return new AppSettings();
        }

        /// <summary>
        /// 验证温度是否在允许范围内
        /// </summary>
        public bool IsTemperatureValid(double temperature)
        {
            return temperature >= MinTemperature && temperature <= MaxTemperature;
        }

        /// <summary>
        /// 验证温度是否在安全范围内
        /// </summary>
        public bool IsTemperatureSafe(double temperature)
        {
            return temperature >= SafeMinTemperature && temperature <= SafeMaxTemperature;
        }
    }
}
