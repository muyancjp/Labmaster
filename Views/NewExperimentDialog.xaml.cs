using System.Windows;
using System.Windows.Input;
using Labmaster.ViewModels;

namespace Labmaster.Views;

public partial class NewExperimentDialog : Window
{
    public NewExperimentDialog()
    {
        InitializeComponent();
    }

    private void OnTitleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is not NewExperimentDialogViewModel vm) return;

        if (rbManual?.IsChecked == true) vm.SelectedControlMode = "manual";
        else if (rbStep?.IsChecked == true) vm.SelectedControlMode = "step";
        else if (rbRamp?.IsChecked == true) vm.SelectedControlMode = "ramp";
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is NewExperimentDialogViewModel vm)
        {
            vm.OnCancel();
        }
    }

    private void OnCreateClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is NewExperimentDialogViewModel vm)
        {
            vm.OnCreate();
        }
    }

    private void OnCreateAndNavigateClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is NewExperimentDialogViewModel vm)
        {
            vm.OnCreateAndNavigate();
        }
    }
}
