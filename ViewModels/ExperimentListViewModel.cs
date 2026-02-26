using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Labmaster.Messages;
using Labmaster.Models;
using Labmaster.Services;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Labmaster.ViewModels
{
    public partial class ExperimentListViewModel : ObservableObject, 
        IRecipient<ExperimentStatusChangedMessage>
    {
        private readonly ExperimentDatabaseService _databaseService;
        private readonly Action<Experiment>? _onViewExperimentDetails;
        private readonly Action? _onNewExperimentRequested;
        private DispatcherTimer? _elapsedTimer;

        [ObservableProperty]
        private ObservableCollection<Experiment> _experiments = new();

        [ObservableProperty]
        private Experiment? _selectedExperiment;

        [ObservableProperty]
        private Experiment? _runningExperiment;

        [ObservableProperty]
        private string _runningExperimentName = "";

        [ObservableProperty]
        private string _runningExperimentOperator = "";

        [ObservableProperty]
        private string _runningExperimentSampleInfo = "";

        [ObservableProperty]
        private string _runningExperimentControlMode = "";

        [ObservableProperty]
        private string _runningExperimentSvSummary = "";

        [ObservableProperty]
        private DateTime? _runningExperimentStartedAt;

        [ObservableProperty]
        private string _runningExperimentDuration = "00:00:00";

        [ObservableProperty]
        private string _searchText = "";

        [ObservableProperty]
        private string _selectedStatusFilter = "全部";

        [ObservableProperty]
        private bool _isLoading = false;

        [ObservableProperty]
        private string _statusMessage = "";

        [ObservableProperty]
        private string _activeFilter = "全部";

        [ObservableProperty]
        private int _experimentCount = 0;

        [ObservableProperty]
        private bool _isExperimentSelected = false;

        [ObservableProperty]
        private int _compareCount = 0;

        [ObservableProperty]
        private bool _isCompareMode = false;

        [ObservableProperty]
        private DateTime? _filterFromDate;

        [ObservableProperty]
        private DateTime? _filterToDate;

        [ObservableProperty]
        private string _sortOption = "按时间 ↓ 最新";

        public ObservableCollection<string> StatusFilters { get; } = new()
        {
            "全部", "created", "running", "completed", "stopped", "aborted", "archived"
        };

        public ObservableCollection<string> SortOptions { get; } = new()
        {
            "按时间 ↓ 最新",
            "按时间 ↑ 最早",
            "按名称 A→Z",
            "按操作人",
            "按时长 ↓",
            "按时长 ↑"
        };

        public ExperimentListViewModel(ExperimentDatabaseService databaseService, Action<Experiment>? onViewExperimentDetails = null, Action? onNewExperimentRequested = null)
        {
            _databaseService = databaseService;
            _onViewExperimentDetails = onViewExperimentDetails;
            _onNewExperimentRequested = onNewExperimentRequested;
            
            WeakReferenceMessenger.Default.Register<ExperimentStatusChangedMessage>(this);
            
            LoadExperiments();
            StartRunningExperimentTimer();
        }

        public void Receive(ExperimentStatusChangedMessage message)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                switch (message.NewStatus)
                {
                    case "running":
                        LoadExperiments();
                        break;
                    case "completed":
                    case "user_stopped":
                    case "aborted":
                        RunningExperiment = null;
                        LoadExperiments();
                        break;
                }
            });
        }

        private void StartRunningExperimentTimer()
        {
            _elapsedTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _elapsedTimer.Tick += (s, e) => UpdateRunningDuration();
            _elapsedTimer.Start();
        }

        private void UpdateRunningDuration()
        {
            if (RunningExperimentStartedAt == null) return;

            var elapsed = DateTime.Now - RunningExperimentStartedAt.Value;
            RunningExperimentDuration = elapsed.ToString(@"hh\:mm\:ss");
        }

        [RelayCommand]
        private void LoadExperiments()
        {
            try
            {
                IsLoading = true;
                StatusMessage = "加载中...";

                string? statusFilter = ActiveFilter == "全部" ? null : GetStatusFilterValue(ActiveFilter);
                string? search = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText;
                string sortBy = GetSortByValue(SortOption);

                var experiments = _databaseService.GetExperimentList(
                    search: search,
                    statusFilter: statusFilter,
                    from: FilterFromDate,
                    to: FilterToDate,
                    sortBy: sortBy
                );

                Experiments.Clear();
                RunningExperiment = null;

                foreach (var exp in experiments)
                {
                    if (exp.Status == "running" && RunningExperiment == null)
                    {
                        RunningExperiment = exp;
                        RunningExperimentName = exp.Name;
                        RunningExperimentOperator = exp.Operator ?? "";
                        RunningExperimentSampleInfo = exp.SampleInfo ?? "";
                        RunningExperimentControlMode = exp.ControlMode ?? "";
                        RunningExperimentSvSummary = exp.SvSummary ?? "";
                        RunningExperimentStartedAt = exp.StartedAt;
                    }
                    else
                    {
                        Experiments.Add(exp);
                    }
                }

                ExperimentCount = Experiments.Count;
                StatusMessage = $"共 {Experiments.Count} 条记录";
            }
            catch (Exception ex)
            {
                StatusMessage = $"加载失败: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        private string? GetStatusFilterValue(string filter)
        {
            return filter switch
            {
                "运行中" => "running",
                "已完成" => "completed",
                "已中止" => "aborted",
                "已归档" => "archived",
                _ => null
            };
        }

        private string GetSortByValue(string sortOption)
        {
            return sortOption switch
            {
                "按时间 ↑ 最早" => "created_asc",
                "按名称 A→Z" => "name_asc",
                "按操作人" => "operator",
                "按时长 ↓" => "duration_desc",
                "按时长 ↑" => "duration_asc",
                _ => "created_desc"
            };
        }

        [RelayCommand]
        private void FilterAll()
        {
            ActiveFilter = "全部";
            LoadExperiments();
        }

        [RelayCommand]
        private void FilterRunning()
        {
            ActiveFilter = "运行中";
            LoadExperiments();
        }

        [RelayCommand]
        private void FilterCompleted()
        {
            ActiveFilter = "已完成";
            LoadExperiments();
        }

        [RelayCommand]
        private void FilterAborted()
        {
            ActiveFilter = "已中止";
            LoadExperiments();
        }

        [RelayCommand]
        private void FilterArchived()
        {
            ActiveFilter = "已归档";
            LoadExperiments();
        }

        [RelayCommand]
        private void Search()
        {
            LoadExperiments();
        }

        [RelayCommand]
        private void ClearSearch()
        {
            SearchText = "";
            ActiveFilter = "全部";
            LoadExperiments();
        }

        [RelayCommand]
        private void ClearDateFilter()
        {
            FilterFromDate = null;
            FilterToDate = null;
            LoadExperiments();
        }

        [RelayCommand]
        private void ToggleCompare(Experiment? experiment)
        {
            if (experiment == null) return;

            var item = Experiments.FirstOrDefault(e => e.Id == experiment.Id);
            if (item != null)
            {
                var experimentType = item.GetType();
                var isSelectedProperty = experimentType.GetProperty("IsSelected");
                if (isSelectedProperty != null)
                {
                    var currentValue = (bool?)isSelectedProperty.GetValue(item) ?? false;
                    isSelectedProperty.SetValue(item, !currentValue);
                }
            }

            UpdateCompareCount();
        }

        private void UpdateCompareCount()
        {
            var count = 0;
            foreach (var exp in Experiments)
            {
                var experimentType = exp.GetType();
                var isSelectedProperty = experimentType.GetProperty("IsSelected");
                if (isSelectedProperty != null)
                {
                    var value = isSelectedProperty.GetValue(exp);
                    if (value is bool b && b) count++;
                }
            }
            CompareCount = count;
            IsCompareMode = count > 0;
        }

        [RelayCommand]
        private void SelectExperiment(Experiment? experiment)
        {
            SelectedExperiment = experiment;
        }

        [RelayCommand]
        private void DeleteExperiment()
        {
            if (SelectedExperiment == null) return;

            var result = System.Windows.MessageBox.Show(
                $"确定要删除实验 \"{SelectedExperiment.Name}\" 吗？\n\n此操作将同时删除所有相关温度记录，且无法恢复。",
                "确认删除",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning);

            if (result == System.Windows.MessageBoxResult.Yes)
            {
                try
                {
                    _databaseService.DeleteExperiment(SelectedExperiment.Id);
                    Experiments.Remove(SelectedExperiment);
                    SelectedExperiment = null;
                    StatusMessage = "实验已删除";
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"删除失败: {ex.Message}", "错误",
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        [RelayCommand]
        private void ExportToCsv()
        {
            if (SelectedExperiment == null) return;

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"{SelectedExperiment.Name}_{SelectedExperiment.CreatedAt:yyyyMMdd_HHmmss}.csv",
                DefaultExt = ".csv",
                Filter = "CSV 文件 (*.csv)|*.csv"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    _databaseService.ExportToCsv(SelectedExperiment.Id, dialog.FileName);
                    System.Windows.MessageBox.Show($"已导出到: {dialog.FileName}", "导出成功",
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"导出失败: {ex.Message}", "错误",
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        [RelayCommand]
        private void BatchExport()
        {
            System.Windows.MessageBox.Show("批量导出功能开发中...", "提示",
                System.Windows.MessageBoxButton.OK, MessageBoxImage.Information);
        }

        [RelayCommand]
        private void CreateNewExperiment()
        {
            _onNewExperimentRequested?.Invoke();
        }

        [RelayCommand]
        private void ViewExperimentDetails(Experiment? experiment)
        {
            var targetExperiment = experiment ?? SelectedExperiment ?? RunningExperiment;
            if (targetExperiment == null) return;

            if (_onViewExperimentDetails != null)
            {
                _onViewExperimentDetails(targetExperiment);
            }
            else
            {
                var details = $@"实验名称: {targetExperiment.Name}
操作人员: {targetExperiment.Operator}
样品编号: {targetExperiment.SampleId}
样品信息: {targetExperiment.SampleInfo}
控温模式: {targetExperiment.ControlMode}
标签: {targetExperiment.Tags}
备注: {targetExperiment.Notes}
状态: {targetExperiment.Status}
创建时间: {targetExperiment.CreatedAt:yyyy-MM-dd HH:mm:ss}
开始时间: {targetExperiment.StartedAt:yyyy-MM-dd HH:mm:ss}
结束时间: {targetExperiment.EndedAt:yyyy-MM-dd HH:mm:ss}
持续时间: {targetExperiment.DurationSeconds} 秒
温度统计:
  最低: {targetExperiment.PvMin?.ToString("F1") ?? "--"}°C
  最高: {targetExperiment.PvMax?.ToString("F1") ?? "--"}°C
  平均: {targetExperiment.PvAvg?.ToString("F1") ?? "--"}°C
记录数: {targetExperiment.RecordCount}";

                MessageBox.Show(details, "实验详情", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        [RelayCommand]
        private void ArchiveExperiment()
        {
            if (SelectedExperiment == null) return;

            var result = MessageBox.Show(
                $"确定要归档实验 \"{SelectedExperiment.Name}\" 吗？",
                "确认归档",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    SelectedExperiment.Status = "archived";
                    _databaseService.UpdateExperiment(SelectedExperiment);
                    LoadExperiments();
                    MessageBox.Show("实验已归档", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"归档失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        partial void OnSelectedExperimentChanged(Experiment? value)
        {
            IsExperimentSelected = value != null;
        }

        partial void OnSortOptionChanged(string value)
        {
            LoadExperiments();
        }

        partial void OnSearchTextChanged(string value)
        {
        }

        public void Dispose()
        {
            _elapsedTimer?.Stop();
        }
    }
}
