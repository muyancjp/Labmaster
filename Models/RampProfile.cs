using Newtonsoft.Json;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace MicroscopeTempController.Models
{
    /// <summary>
    /// 曲线工艺配方
    /// </summary>
    public class RampProfile
    {
        /// <summary>
        /// 配方名称
        /// </summary>
        public string ProfileName { get; set; } = "新建配方";

        /// <summary>
        /// 段列表
        /// </summary>
        public ObservableCollection<StepSegment> Segments { get; set; }

        /// <summary>
        /// 循环次数（0表示无限循环）
        /// </summary>
        public int RepeatCount { get; set; } = 1;

        /// <summary>
        /// 创建时间
        /// </summary>
        public DateTime CreatedTime { get; set; }

        /// <summary>
        /// 配方描述
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// 构造函数
        /// </summary>
        public RampProfile()
        {
            Segments = new ObservableCollection<StepSegment>();
            CreatedTime = DateTime.Now;
        }

        /// <summary>
        /// 序列化为 JSON 字符串
        /// </summary>
        public string ToJson()
        {
            return JsonConvert.SerializeObject(this, Formatting.Indented);
        }

        /// <summary>
        /// 从 JSON 字符串反序列化
        /// </summary>
        public static RampProfile? FromJson(string json)
        {
            try
            {
                return JsonConvert.DeserializeObject<RampProfile>(json);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 保存到文件
        /// </summary>
        public void SaveToFile(string filePath)
        {
            File.WriteAllText(filePath, ToJson());
        }

        /// <summary>
        /// 从文件加载
        /// </summary>
        public static RampProfile? LoadFromFile(string filePath)
        {
            if (!File.Exists(filePath))
                return null;

            string json = File.ReadAllText(filePath);
            return FromJson(json);
        }

        /// <summary>
        /// 计算总执行时间
        /// </summary>
        public TimeSpan CalculateTotalTime()
        {
            TimeSpan total = TimeSpan.Zero;
            foreach (var segment in Segments)
            {
                if (segment.IsEnabled)
                {
                    total += segment.RampTime + segment.SoakTime;
                }
            }
            return total * Math.Max(1, RepeatCount);
        }

        /// <summary>
        /// 验证配方有效性
        /// </summary>
        public bool IsValid()
        {
            if (Segments == null || Segments.Count == 0)
                return false;

            if (RepeatCount < 0)
                return false;

            return Segments.Where(s => s.IsEnabled).All(s => s.TargetTemperature >= -50 && s.TargetTemperature <= 300);
        }
    }
}
