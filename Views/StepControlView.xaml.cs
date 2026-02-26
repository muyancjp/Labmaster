using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Labmaster.ViewModels;

namespace Labmaster.Views;

public partial class StepControlView : UserControl
{
    public StepControlView()
    {
        InitializeComponent();
    }

    private void RunButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is StepControlViewModel vm)
        {
            if (vm.ProgramState == StepProgramState.Running || vm.ProgramState == StepProgramState.Paused)
            {
                vm.StopCommand.Execute(null);
            }
            else
            {
                vm.StartCommand.Execute(null);
            }
        }
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is StepControlViewModel vm)
        {
            vm.TogglePauseCommand.Execute(null);
        }
    }
}

public class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
            return !boolValue;
        return value;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
            return !boolValue;
        return value;
    }
}

public class ProgramStateToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is StepProgramState state && parameter is string targetState)
        {
            if (Enum.TryParse<StepProgramState>(targetState, out var target))
            {
                return state == target ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class HeatingStatusToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            return status switch
            {
                "heating" => "● 加热中",
                "cooling" => "● 冷却中",
                "stable" => "● 恒温中",
                "idle" => "○ 空闲",
                _ => "○ 空闲"
            };
        }
        return "○ 空闲";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
