using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Labmaster.ViewModels;
using ScottPlot;
using ScottPlot.WPF;

namespace Labmaster.Views
{
    public partial class ExperimentDetailView : UserControl
    {
        private bool _chartInitialized = false;

        public ExperimentDetailView()
        {
            InitializeComponent();
            Loaded += ExperimentDetailView_Loaded;
        }

        private void ExperimentDetailView_Loaded(object sender, RoutedEventArgs e)
        {
            InitializeChart();
            UpdateChart();
        }

        private void InitializeChart()
        {
            if (_chartInitialized) return;

            var plot = TemperatureChart.Plot;

            plot.Title("温度曲线");
            plot.XLabel("时间 (秒)");
            plot.YLabel("温度 (°C)");

            TemperatureChart.Refresh();
            _chartInitialized = true;
        }

        private void UpdateChart()
        {
            if (DataContext is not ExperimentDetailViewModel vm) return;
            if (!_chartInitialized) return;

            var plot = TemperatureChart.Plot;
            plot.Clear();

            if (vm.TemperatureRecords == null || vm.TemperatureRecords.Count == 0)
            {
                TemperatureChart.Refresh();
                return;
            }

            var records = vm.TemperatureRecords.ToList();
            if (records.Count == 0) return;

            double baseTime = records[0].Timestamp.Ticks / TimeSpan.TicksPerSecond;
            double[] times = records.Select(r => (r.Timestamp.Ticks / TimeSpan.TicksPerSecond - baseTime)).ToArray();
            double[] pvs = records.Select(r => (double)r.ProcessValue).ToArray();
            double[] svs = records.Select(r => (double)r.SetValue).ToArray();
            double[] mvs = records.Select(r => (double)r.OutputPercent).ToArray();

            if (ChkPv.IsChecked == true)
            {
                var pvScatter = plot.Add.Scatter(times, pvs);
                pvScatter.LegendText = "PV 实际温度";
                pvScatter.Color = Colors.Cyan;
                pvScatter.LineWidth = 2;
                pvScatter.MarkerSize = 0;
            }

            if (ChkSv.IsChecked == true)
            {
                var svScatter = plot.Add.Scatter(times, svs);
                svScatter.LegendText = "SV 设定温度";
                svScatter.Color = Colors.Green;
                svScatter.LineWidth = 2;
                svScatter.MarkerSize = 0;
            }

            if (ChkMv.IsChecked == true)
            {
                var mvScatter = plot.Add.Scatter(times, mvs);
                mvScatter.LegendText = "MV 输出 %";
                mvScatter.Color = Colors.Orange;
                mvScatter.LineWidth = 1.5f;
                mvScatter.MarkerSize = 0;
            }

            if (pvs.Length > 0)
            {
                double minTemp = pvs.Min() - 2;
                double maxTemp = pvs.Max() + 2;
                plot.Axes.SetLimitsY(minTemp, maxTemp);
            }

            TemperatureChart.Refresh();
        }

        private void ChartOption_Click(object sender, RoutedEventArgs e)
        {
            UpdateChart();
        }

        private void TabCurve_Click(object sender, RoutedEventArgs e)
        {
            ShowTab("curve");
            if (_chartInitialized)
            {
                TemperatureChart.Refresh();
            }
        }

        private void TabData_Click(object sender, RoutedEventArgs e)
        {
            ShowTab("data");
        }

        private void TabProgram_Click(object sender, RoutedEventArgs e)
        {
            ShowTab("program");
        }

        private void TabNotes_Click(object sender, RoutedEventArgs e)
        {
            ShowTab("notes");
        }

        private void ShowTab(string tabName)
        {
            TabCurvePanel.Visibility = tabName == "curve" ? Visibility.Visible : Visibility.Collapsed;
            TabDataPanel.Visibility = tabName == "data" ? Visibility.Visible : Visibility.Collapsed;
            TabProgramPanel.Visibility = tabName == "program" ? Visibility.Visible : Visibility.Collapsed;
            TabNotesPanel.Visibility = tabName == "notes" ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
