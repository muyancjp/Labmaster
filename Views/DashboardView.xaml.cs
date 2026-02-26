using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using ScottPlot;
using ScottPlot.WPF;
using ScottPlot.Plottables;
using Labmaster.ViewModels;

namespace Labmaster.Views
{
    public partial class DashboardView : UserControl
    {
        private DashboardViewModel? _viewModel;
        private WpfPlot? _plot;

        private const int BUFFER_SIZE = 3600;
        private double[] _pvBuffer = new double[BUFFER_SIZE];
        private double[] _svBuffer = new double[BUFFER_SIZE];
        private int _dataCount = 0;
        private dynamic? _pvSignal;
        private dynamic? _svSignal;

        public DashboardView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void WriteLog(string message)
        {
            try
            {
                string logPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "debug_log.txt");
                string logEntry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}";
                System.IO.File.AppendAllText(logPath, logEntry);
            }
            catch { }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            WriteLog("[DashboardView] OnLoaded 被调用");
            
            _viewModel = DataContext as DashboardViewModel;
            if (_viewModel == null) 
            {
                WriteLog("[DashboardView] _viewModel 是 null");
                return;
            }

            WriteLog("[DashboardView] 开始初始化图表");
            InitializePlot();
            
            WriteLog("[DashboardView] 订阅 RefreshPlot 事件");
            _viewModel.RefreshPlot += UpdatePlot;
            
            WriteLog("[DashboardView] 初始化完成");
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
            {
                _viewModel.RefreshPlot -= UpdatePlot;
            }
        }

        private void InitializePlot()
        {
            _plot = TemperaturePlot;
            if (_plot == null) return;

            var plt = _plot.Plot;
            
            Array.Clear(_pvBuffer, 0, BUFFER_SIZE);
            Array.Clear(_svBuffer, 0, BUFFER_SIZE);
            _dataCount = 0;

            plt.Clear();

            var grid = plt.Grid;
            grid.MajorLineColor = ScottPlot.Colors.DarkGray;
            grid.MajorLineWidth = 1;
            grid.IsVisible = true;

            plt.Axes.Color(new ScottPlot.Color(148, 163, 184));

            plt.Title("");
            plt.XLabel("时间 (秒)");
            plt.YLabel("温度 (°C)");
            plt.Legend.IsVisible = false;

            _pvSignal = plt.Add.Signal(_pvBuffer);
            _pvSignal.Color = new ScottPlot.Color(0, 180, 216);
            _pvSignal.LineWidth = 2;

            _svSignal = plt.Add.Signal(_svBuffer);
            _svSignal.Color = new ScottPlot.Color(46, 204, 113);
            _svSignal.LineWidth = 1;

            plt.Axes.SetLimitsX(0, 300);
            plt.Axes.SetLimitsY(0, 100);

            _plot.Refresh();
        }

        private void UpdatePlot()
        {
            WriteLog("[曲线X-UpdatePlot] 开始");
            
            if (_viewModel == null || _plot == null)
            {
                WriteLog($"[曲线X-UpdatePlot] _viewModel={_viewModel != null}, _plot={_plot != null}");
                return;
            }

            try
            {
                Dispatcher.Invoke(() =>
                {
                    var pvData = _viewModel.TemperatureHistory.ToArray();
                    var svData = _viewModel.TargetHistory.ToArray();
                    
                    WriteLog($"[曲线3-UpdatePlot] pvData.Length={pvData.Length}");
                    
                    try
                    {
                        var plt = _plot.Plot;

                        int newCount = pvData.Length;
                        if (newCount > BUFFER_SIZE)
                            newCount = BUFFER_SIZE;

                        for (int i = 0; i < newCount; i++)
                        {
                            _pvBuffer[i] = pvData[i];
                            if (i < svData.Length)
                                _svBuffer[i] = svData[i];
                        }

                        _dataCount = newCount;

                        if (_pvSignal != null)
                            _pvSignal.MaxRenderIndex = _dataCount - 1;
                        if (_svSignal != null)
                            _svSignal.MaxRenderIndex = _dataCount - 1;

                        int displaySeconds = 300;
                        if (_dataCount < displaySeconds)
                            displaySeconds = _dataCount;

                        double maxTemp = 100;
                        if (_dataCount > 0)
                        {
                            maxTemp = _pvBuffer.Take(_dataCount).Max();
                            if (maxTemp < 50) maxTemp = 50;
                            maxTemp = maxTemp * 1.2;
                        }

                        plt.Axes.SetLimitsX(_dataCount - displaySeconds, _dataCount);
                        plt.Axes.SetLimitsY(0, maxTemp);

                        WriteLog("[曲线4-Refresh] 调用Refresh");
                        _plot.Refresh();
                    }
                    catch (Exception ex)
                    {
                        WriteLog($"[曲线3-错误] {ex.Message}");
                    }
                });
            }
            catch (Exception ex)
            {
                WriteLog($"[曲线X-错误] {ex.Message}");
            }
        }
    }
}
