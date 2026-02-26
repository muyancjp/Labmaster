using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Labmaster.Services;
using Labmaster.ViewModels;
using Labmaster.Views;
using MicroscopeTempController.Services;

namespace Labmaster;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _clockTimer;
    private ManualView? _manualView;
    private StepControlView? _stepControlView;
    private Button? _currentNavButton;
    
    private ModbusService? _sharedModbusService;
    private ExperimentDatabaseService? _sharedDatabaseService;
    private ExperimentLifecycleService? _lifecycleService;

    public MainWindow()
    {
        InitializeComponent();

        _sharedModbusService = new ModbusService();
        
        string dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "experiments.db");
        _sharedDatabaseService = new ExperimentDatabaseService(dbPath);
        
        _lifecycleService = new ExperimentLifecycleService(_sharedDatabaseService, Serilog.Log.Logger);
        
        _viewModel = new MainViewModel(_sharedModbusService, _sharedDatabaseService, _lifecycleService);
        DataContext = _viewModel;

        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += (s, e) => UpdateClock();
        _clockTimer.Start();

        UpdateClock();

        Loaded += (s, e) => NavManual_Click(this, new RoutedEventArgs());
    }

    private void UpdateClock()
    {
        ClockText.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    }

    private void ResetNavButtons()
    {
        NavDash.Style = (Style)FindResource("NavButtonStyle");
        NavManual.Style = (Style)FindResource("NavButtonStyle");
        NavStep.Style = (Style)FindResource("NavButtonStyle");
        NavRamp.Style = (Style)FindResource("NavButtonStyle");
        NavExpList.Style = (Style)FindResource("NavButtonStyle");
        NavSettings.Style = (Style)FindResource("NavButtonStyle");
    }

    private void SetActiveNav(Button button)
    {
        ResetNavButtons();
        _currentNavButton = button;
        button.Style = (Style)FindResource("NavButtonActiveStyle");
    }

    private void NavDash_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(NavDash);

        ContentArea.Content = new DashboardView
        {
            DataContext = new DashboardViewModel(_sharedModbusService!)
        };
    }

    private void NavManual_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(NavManual);

        _manualView = new ManualView
        {
            DataContext = new ManualViewModel(_viewModel!)
        };

        ContentArea.Content = _manualView;
    }

    private void NavStep_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(NavStep);
        
        if (_stepControlView == null && _sharedModbusService != null && _sharedDatabaseService != null && _lifecycleService != null)
        {
            var vm = new StepControlViewModel(
                _sharedModbusService, 
                _sharedDatabaseService, 
                _lifecycleService,
                Serilog.Log.Logger);
            _stepControlView = new StepControlView { DataContext = vm };
        }
        
        ContentArea.Content = _stepControlView;
    }

    private void NavRamp_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(NavRamp);
        ContentArea.Content = new TextBlock
        {
            Text = "升温曲线模式开发中...",
            Foreground = System.Windows.Media.Brushes.White,
            FontSize = 24,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private void NavExpList_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(NavExpList);

        ContentArea.Content = new ExperimentListView
        {
            DataContext = new ExperimentListViewModel(_sharedDatabaseService!, OpenExperimentDetails, OpenNewExperimentDialog)
        };
    }

    private void OpenNewExperimentDialog()
    {
        _viewModel.NewExperimentCommand.Execute(null);
    }

    private void OpenExperimentDetails(Labmaster.Models.Experiment experiment)
    {
        ContentArea.Content = new ExperimentDetailView
        {
            DataContext = new ExperimentDetailViewModel(experiment, _sharedDatabaseService!, () =>
            {
                NavExpList_Click(this, new RoutedEventArgs());
            })
        };
    }

    private void NavSettings_Click(object sender, RoutedEventArgs e)
    {
        SetActiveNav(NavSettings);

        var settingsViewModel = new SettingsViewModel(_viewModel!);

        settingsViewModel.ConnectionSettingsChanged += (s, settings) =>
        {
            if (string.IsNullOrEmpty(settings.PortName))
            {
                _viewModel.IsDeviceConnected = false;
                _viewModel.ConnectionStatus = "未连接";
            }
            else
            {
                _viewModel.SelectedPortName = settings.PortName;
                _viewModel.SelectedBaudRate = settings.BaudRate;
                _viewModel.IsDeviceConnected = true;
                _viewModel.ConnectionStatus = $"已连接 {settings.PortName}";
            }
        };

        ContentArea.Content = new SettingsView
        {
            DataContext = settingsViewModel
        };
    }

    private int GetBaudRateIndex(int baudRate)
    {
        return baudRate switch
        {
            4800 => 0,
            9600 => 1,
            19200 => 2,
            38400 => 3,
            57600 => 4,
            115200 => 5,
            _ => 2 // default 19200
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        _clockTimer.Stop();
        _viewModel.Dispose();
        base.OnClosed(e);
    }

    // Window Control Buttons
    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
            MaximizeButton.Content = "□";
        }
        else
        {
            WindowState = WindowState.Maximized;
            MaximizeButton.Content = "❐";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.MainViewModel vm)
        {
            vm.StopCurrentExperiment("user_stopped");
        }
    }

    // Window Dragging
    private void TopBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            // Double click to maximize/restore
            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
                MaximizeButton.Content = "□";
            }
            else
            {
                WindowState = WindowState.Maximized;
                MaximizeButton.Content = "❐";
            }
        }
        else
        {
            // Drag window
            DragMove();
        }
    }
}
