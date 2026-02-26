using System;

namespace Labmaster.Models
{
    public class Experiment
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Operator { get; set; } = string.Empty;
        public string SampleInfo { get; set; } = string.Empty;
        public string SampleId { get; set; } = string.Empty;
        public string ControlMode { get; set; } = string.Empty;
        public string ProgramJson { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string Tags { get; set; } = string.Empty;
        public string Status { get; set; } = "created";
        public DateTime CreatedAt { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public int? DurationSeconds { get; set; }
        public string SvSummary { get; set; } = string.Empty;
        public double? PvMin { get; set; }
        public double? PvMax { get; set; }
        public double? PvAvg { get; set; }
        public int? RecordCount { get; set; }

        public DateTime? EndTime { get; set; }

        public string DurationDisplay
        {
            get
            {
                if (DurationSeconds == null || DurationSeconds == 0)
                {
                    if (StartedAt.HasValue && EndedAt.HasValue)
                    {
                        var dur = (EndedAt.Value - StartedAt.Value);
                        return dur.ToString(@"hh\:mm\:ss");
                    }
                    if (StartedAt.HasValue)
                    {
                        var dur = DateTime.Now - StartedAt.Value;
                        return dur.ToString(@"hh\:mm\:ss");
                    }
                    return "--:--:--";
                }
                var ts = TimeSpan.FromSeconds(DurationSeconds.Value);
                return ts.ToString(@"hh\:mm\:ss");
            }
        }

        public int DataPointCount => RecordCount ?? 0;
    }
}
