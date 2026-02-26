using System.Windows;
using System.Windows.Controls;
using Labmaster.ViewModels;
using ScottPlot;
using ScottPlot.WPF;

namespace Labmaster.Views;

public partial class ManualView : UserControl
{
    private ManualViewModel? _viewModel;
    private WpfPlot? _plot;
    private dynamic? _pvPlot;
    private dynamic? _svPlot;

    public ManualView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel = DataContext as ManualViewModel;
        if (_viewModel == null) return;

        InitializePlot();

        _viewModel.PropertyChanged += (s, args) =>
        {
            if (args.PropertyName == nameof(ManualViewModel.CurrentTemperature) ||
                args.PropertyName == nameof(ManualViewModel.TargetTemperature))
            {
                UpdatePlot();
            }
        };
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _viewModel = null;
    }

    private void InitializePlot()
    {
        _plot = TemperaturePlot;

        var plt = _plot.Plot;

        plt.FigureBackground.Color = new Color(26, 45, 66);
        plt.DataBackground.Color = new Color(21, 34, 50);

        var grid = plt.Grid;
        grid.MajorLineColor = new Color(36, 52, 71);
        grid.MinorLineColor = new Color(36, 52, 71, 128);
        grid.MajorLineWidth = 1;
        grid.MinorLineWidth = 0.5f;
        grid.IsVisible = true;

        plt.Axes.Color(new Color(107, 130, 153));

        _pvPlot = plt.Add.Scatter(new double[] { }, new double[] { });
        _pvPlot.Color = new Color(0, 180, 216);
        _pvPlot.LineWidth = 2;
        _pvPlot.MarkerSize = 0;

        _svPlot = plt.Add.Scatter(new double[] { }, new double[] { });
        _svPlot.Color = new Color(46, 204, 113);
        _svPlot.LineWidth = 2;
        _svPlot.MarkerSize = 0;
        _svPlot.LinePattern = LinePattern.Dashed;

        plt.Title("");
        plt.XLabel("时间 (秒)");
        plt.YLabel("°C");
        plt.Legend.IsVisible = false;
        plt.Axes.SetLimitsY(0, 100);

        _plot.Refresh();
    }

    private void UpdatePlot()
    {
        if (_viewModel == null || _plot == null) return;

        try
        {
            Dispatcher.Invoke(() =>
            {
                double[] xValues = { 0, 1, 2, 3, 4, 5 };
                double[] pvData = { 
                    _viewModel.CurrentTemperature - 2, 
                    _viewModel.CurrentTemperature - 1,
                    _viewModel.CurrentTemperature - 0.5,
                    _viewModel.CurrentTemperature - 0.2,
                    _viewModel.CurrentTemperature,
                    _viewModel.CurrentTemperature
                };
                double[] svData = { 
                    _viewModel.TargetTemperature,
                    _viewModel.TargetTemperature,
                    _viewModel.TargetTemperature,
                    _viewModel.TargetTemperature,
                    _viewModel.TargetTemperature,
                    _viewModel.TargetTemperature
                };

                _pvPlot.Xs = xValues;
                _pvPlot.Ys = pvData;

                _svPlot.Xs = xValues;
                _svPlot.Ys = svData;

                double maxTemp = Math.Max(_viewModel.CurrentTemperature, _viewModel.TargetTemperature);
                _plot.Plot.Axes.SetLimitsY(0, maxTemp * 1.2);

                _plot.Refresh();
            });
        }
        catch
        {
        }
    }

    private void QuickTemp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tagStr && double.TryParse(tagStr, out double temp))
        {
            if (_viewModel != null)
            {
                _viewModel.TargetTemperature = temp;
            }
        }
    }

    private void IncreaseTemp_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.TargetTemperature = Math.Min(400, _viewModel.TargetTemperature + 1);
        }
    }

    private void DecreaseTemp_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.TargetTemperature = Math.Max(0, _viewModel.TargetTemperature - 1);
        }
    }

    private async void WriteSV_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel != null)
        {
            await _viewModel.SetTargetTemperatureAsync();
        }
    }

    private async void RunStopToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_viewModel == null) return;

        try
        {
            if (_viewModel.IsRunning)
            {
                await _viewModel.StartAsync();
            }
            else
            {
                await _viewModel.StopAsync();
                
                if (DataContext is ViewModels.MainViewModel mainVm)
                {
                    mainVm.NotifyExperimentStopped();
                }
            }
        }
        catch
        {
        }
    }
}
