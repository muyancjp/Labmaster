using System;

namespace Labmaster.ViewModels
{
    public class ProgramSegment
    {
        public int SegmentNumber { get; set; }
        public string TargetTemp { get; set; } = "";
        public string RampRate { get; set; } = "-";
        public string HoldTime { get; set; } = "-";
        public string ActualTime { get; set; } = "-";
        public string MaxDeviation { get; set; } = "-";
        public string Status { get; set; } = "-";
    }
}
