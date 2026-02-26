using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Labmaster.Models;
using Labmaster.Services;
using MicroscopeTempController.Models;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;

namespace Labmaster.ViewModels
{
    public partial class ExperimentDetailViewModel : ObservableObject
    {
        private readonly ExperimentDatabaseService _databaseService;
        private readonly Action? _onGoBack;
        private readonly Experiment _experiment;

        [ObservableProperty]
        private string _experimentName = "";

        [ObservableProperty]
        private string _operator = "";

        [ObservableProperty]
        private string _sampleId = "";

        [ObservableProperty]
        private string _sampleInfo = "";

        [ObservableProperty]
        private string _controlMode = "";

        [ObservableProperty]
        private string _tags = "";

        [ObservableProperty]
        private string _notes = "";

        [ObservableProperty]
        private string _editNotes = "";

        [ObservableProperty]
        private string _editTags = "";

        [ObservableProperty]
        private bool _hasUnsavedNotes = false;

        partial void OnEditNotesChanged(string value) => HasUnsavedNotes = true;
        partial void OnEditTagsChanged(string value) => HasUnsavedNotes = true;

        [RelayCommand]
        private void SaveNotes()
        {
            if (_experiment == null) return;
            try
            {
                _experiment.Notes = EditNotes;
                _experiment.Tags = EditTags;
                _databaseService.UpdateExperiment(_experiment);
                Notes = EditNotes;
                Tags = EditTags;
                HasUnsavedNotes = false;
                System.Diagnostics.Debug.WriteLine("实验备注已保存");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"保存实验备注失败: {ex.Message}");
            }
        }

        [RelayCommand]
        private void DiscardNotes()
        {
            EditNotes = Notes;
            EditTags = Tags;
            HasUnsavedNotes = false;
        }

        [ObservableProperty]
        private string _status = "";

        [ObservableProperty]
        private DateTime _createdAt;

        [ObservableProperty]
        private DateTime? _startedAt;

        [ObservableProperty]
        private DateTime? _endedAt;

        [ObservableProperty]
        private int? _durationSeconds;

        [ObservableProperty]
        private double? _pvMin;

        [ObservableProperty]
        private double? _pvMax;

        [ObservableProperty]
        private double? _pvAvg;

        [ObservableProperty]
        private int? _recordCount;

        [ObservableProperty]
        private string _svSummary = "";

        [ObservableProperty]
        private string _durationDisplay = "--";

        [ObservableProperty]
        private string _selectedTab = "curve";

        [ObservableProperty]
        private ObservableCollection<TemperatureRecord> _temperatureRecords = new();

        [ObservableProperty]
        private bool _showPv = true;

        [ObservableProperty]
        private bool _showSv = true;

        [ObservableProperty]
        private bool _showMv = false;

        [ObservableProperty]
        private string _selectedDataFilter = "全部数据";

        [ObservableProperty]
        private string _dataFilterSummary = "";

        [ObservableProperty]
        private ObservableCollection<ProgramSegment> _programSegments = new();

        [ObservableProperty]
        private double? _pidP = 8.0;

        [ObservableProperty]
        private double? _pidI = 120;

        [ObservableProperty]
        private double? _pidD = 30;

        public ObservableCollection<string> DataFilterOptions { get; } = new()
        {
            "全部数据",
            "仅报警数据",
            "每10秒采样",
            "每1分钟采样"
        };

        public ObservableCollection<string> Tabs { get; } = new()
        {
            "curve", "data", "program", "notes"
        };

        public ExperimentDetailViewModel(Experiment experiment, ExperimentDatabaseService databaseService, Action? onGoBack = null)
        {
            _experiment = experiment;
            _databaseService = databaseService;
            _onGoBack = onGoBack;

            LoadExperimentDetails();
            LoadTemperatureRecords();
        }

        private void LoadExperimentDetails()
        {
            ExperimentName = _experiment.Name;
            Operator = _experiment.Operator ?? "";
            SampleId = _experiment.SampleId ?? "";
            SampleInfo = _experiment.SampleInfo ?? "";
            ControlMode = _experiment.ControlMode ?? "";
            Tags = _experiment.Tags ?? "";
            Notes = _experiment.Notes ?? "";
            EditNotes = _experiment.Notes ?? "";
            EditTags = _experiment.Tags ?? "";
            HasUnsavedNotes = false;
            Status = _experiment.Status;
            CreatedAt = _experiment.CreatedAt;
            StartedAt = _experiment.StartedAt;
            EndedAt = _experiment.EndedAt;
            DurationSeconds = _experiment.DurationSeconds;
            PvMin = _experiment.PvMin;
            PvMax = _experiment.PvMax;
            PvAvg = _experiment.PvAvg;
            RecordCount = _experiment.RecordCount;
            SvSummary = _experiment.SvSummary ?? "";

            LoadProgramSegments();

            if (DurationSeconds.HasValue && DurationSeconds.Value > 0)
            {
                var ts = TimeSpan.FromSeconds(DurationSeconds.Value);
                if (ts.TotalHours >= 1)
                    DurationDisplay = $"{(int)ts.TotalHours}h {ts.Minutes}min {ts.Seconds}s";
                else if (ts.TotalMinutes >= 1)
                    DurationDisplay = $"{ts.Minutes}min {ts.Seconds}s";
                else
                    DurationDisplay = $"{ts.Seconds}s";
            }
            else
            {
                DurationDisplay = "--";
            }
        }

        private void LoadTemperatureRecords()
        {
            try
            {
                var records = _databaseService.GetRecords(_experiment.Id);
                TemperatureRecords.Clear();
                foreach (var record in records)
                {
                    TemperatureRecords.Add(record);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"加载温度记录失败: {ex.Message}");
            }
        }

        private void LoadProgramSegments()
        {
            ProgramSegments.Clear();
            
            if (string.IsNullOrEmpty(SvSummary))
            {
                ProgramSegments.Add(new ProgramSegment
                {
                    SegmentNumber = 1,
                    TargetTemp = "37.0",
                    RampRate = "- (初始保持)",
                    HoldTime = "30 min",
                    ActualTime = "--",
                    MaxDeviation = "--",
                    Status = "-"
                });
                return;
            }

            var segments = SvSummary.Split(new[] { '→' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segments.Length; i++)
            {
                ProgramSegments.Add(new ProgramSegment
                {
                    SegmentNumber = i + 1,
                    TargetTemp = segments[i].Trim(),
                    RampRate = i < segments.Length - 1 ? "2.0 °C/min" : "-",
                    HoldTime = i < segments.Length - 1 ? "10 min" : "60 min",
                    ActualTime = "--",
                    MaxDeviation = "±0.2°C",
                    Status = Status == "completed" ? "✓ 完成" : (Status == "running" ? "● 进行中" : "-")
                });
            }
        }

        [RelayCommand]
        private void GoBack()
        {
            _onGoBack?.Invoke();
        }

        [RelayCommand]
        private void SelectTab(string tab)
        {
            SelectedTab = tab;
        }

        [RelayCommand]
        private void EditExperiment()
        {
            var editWindow = new Window
            {
                Title = "编辑实验",
                Width = 500,
                Height = 450,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(13, 17, 23)),
                ResizeMode = ResizeMode.NoResize
            };

            var grid = new WpfControls.Grid { Margin = new Thickness(20) };
            grid.RowDefinitions.Add(new WpfControls.RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var panel = new WpfControls.StackPanel();
            
            var titleLabel = new WpfControls.TextBlock 
            { 
                Text = "编辑实验功能开发中...\n\n可编辑: 实验名称、样品信息、标签、备注等",
                Foreground = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(107, 130, 153)),
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 20, 0, 0)
            };
            panel.Children.Add(titleLabel);

            var closeBtn = new WpfControls.Button
            {
                Content = "关闭",
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 30, 0, 0),
                Padding = new Thickness(20, 8, 20, 8)
            };
            closeBtn.Click += (s, e) => editWindow.Close();
            panel.Children.Add(closeBtn);

            grid.Children.Add(panel);
            editWindow.Content = grid;
            editWindow.ShowDialog();
        }

        [RelayCommand]
        private void ExportReport()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"{ExperimentName}_{CreatedAt:yyyyMMdd}_报告",
                DefaultExt = ".txt",
                Filter = "文本文件 (*.txt)|*.txt"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    var report = $@"实验报告
================================================================================
实验名称: {ExperimentName}
操作人员: {Operator}
样品编号: {SampleId}
样品信息: {SampleInfo}
控温模式: {ControlMode}
标签: {Tags}

--------------------------------------------------------------------------------
实验时间
--------------------------------------------------------------------------------
创建时间: {CreatedAt:yyyy-MM-dd HH:mm:ss}
开始时间: {StartedAt:yyyy-MM-dd HH:mm:ss}
结束时间: {EndedAt:yyyy-MM-dd HH:mm:ss}
总时长: {DurationDisplay}

--------------------------------------------------------------------------------
温度统计
--------------------------------------------------------------------------------
平均温度: {PvAvg?.ToString("F1") ?? "--"} °C
最低温度: {PvMin?.ToString("F1") ?? "--"} °C
最高温度: {PvMax?.ToString("F1") ?? "--"} °C
数据点数: {RecordCount:N0} 条

--------------------------------------------------------------------------------
实验备注
--------------------------------------------------------------------------------
{Notes ?? "无"}

================================================================================
报告生成时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss}
";

                    System.IO.File.WriteAllText(dialog.FileName, report);
                    MessageBox.Show($"已导出报告到: {dialog.FileName}", "导出成功",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"导出失败: {ex.Message}", "错误",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        [RelayCommand]
        private void ExportToCsv()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"{ExperimentName}_{CreatedAt:yyyyMMdd_HHmmss}.csv",
                DefaultExt = ".csv",
                Filter = "CSV 文件 (*.csv)|*.csv"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    _databaseService.ExportToCsv(_experiment.Id, dialog.FileName);
                    MessageBox.Show($"已导出到: {dialog.FileName}", "导出成功",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"导出失败: {ex.Message}", "错误",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        [RelayCommand]
        private void Archive()
        {
            var result = MessageBox.Show(
                $"确定要归档实验 \"{ExperimentName}\" 吗？",
                "确认归档",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    _experiment.Status = "archived";
                    _databaseService.UpdateExperiment(_experiment);
                    Status = "archived";
                    MessageBox.Show("实验已归档", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"归档失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        [RelayCommand]
        private void Delete()
        {
            var result = MessageBox.Show(
                $"确定要删除实验 \"{ExperimentName}\" 吗？\n\n此操作将同时删除所有相关温度记录，且无法恢复。",
                "确认删除",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    _databaseService.DeleteExperiment(_experiment.Id);
                    MessageBox.Show("实验已删除", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
                    GoBack();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"删除失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        public string GetStatusDisplay()
        {
            return Status switch
            {
                "running" => "● 运行中",
                "completed" => "✓ 已完成",
                "aborted" => "✕ 已中止",
                "archived" => "📦 已归档",
                _ => Status
            };
        }
    }
}
