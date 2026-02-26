using System;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Labmaster.Models;
using Labmaster.Services;

namespace Labmaster.ViewModels;

public partial class NewExperimentDialogViewModel : ObservableObject
{
    private readonly ExperimentDatabaseService? _dbService;

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _selectedOperator = "";

    [ObservableProperty]
    private string _sampleId = "";

    [ObservableProperty]
    private string _sampleInfo = "";

    [ObservableProperty]
    private string _selectedControlMode = "step";

    [ObservableProperty]
    private string _tags = "";

    [ObservableProperty]
    private string _notes = "";

    [ObservableProperty]
    private ObservableCollection<string> _operators = new() { "李明", "张三", "王五", "赵六" };

    [ObservableProperty]
    private bool _isValid;

    public Experiment? Result { get; private set; }

    public bool IsConfirmed { get; private set; }

    public bool ShouldNavigate { get; private set; }

    public Action? CloseAction { get; set; }

    public NewExperimentDialogViewModel(ExperimentDatabaseService? dbService = null)
    {
        _dbService = dbService;
        LoadOperators();
    }

    private void LoadOperators()
    {
        if (_dbService != null)
        {
            try
            {
                var operators = _dbService.GetOperators();
                foreach (var op in operators)
                {
                    if (!string.IsNullOrEmpty(op) && !Operators.Contains(op))
                    {
                        Operators.Add(op);
                    }
                }
            }
            catch
            {
            }
        }
    }

    partial void OnNameChanged(string value) => Validate();
    partial void OnSelectedOperatorChanged(string value) => Validate();

    private void Validate()
    {
        IsValid = !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(SelectedOperator);
    }

    public void OnCancel()
    {
        IsConfirmed = false;
        Result = null;
        ShouldNavigate = false;
        CloseAction?.Invoke();
    }

    public void OnCreate()
    {
        Result = BuildExperiment();
        IsConfirmed = true;
        ShouldNavigate = false;
        CloseAction?.Invoke();
    }

    public void OnCreateAndNavigate()
    {
        Result = BuildExperiment();
        IsConfirmed = true;
        ShouldNavigate = true;
        CloseAction?.Invoke();
    }

    private Experiment BuildExperiment()
    {
        var exp = new Experiment
        {
            Name = Name.Trim(),
            Operator = SelectedOperator,
            SampleId = SampleId.Trim(),
            SampleInfo = SampleInfo.Trim(),
            ControlMode = SelectedControlMode,
            Tags = Tags.Trim(),
            Notes = Notes.Trim(),
            Status = "created",
            StartedAt = DateTime.Now,
            CreatedAt = DateTime.Now
        };
        return exp;
    }
}
