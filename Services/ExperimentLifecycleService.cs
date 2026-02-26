using CommunityToolkit.Mvvm.Messaging;
using Labmaster.Models;
using Labmaster.Messages;
using Labmaster.Services;
using Serilog;

namespace Labmaster.Services;

public class ExperimentLifecycleService
{
    private readonly ExperimentDatabaseService _dbService;
    private readonly ILogger _logger;

    private Experiment? _currentExperiment;
    private DateTime? _startedAt;

    public event Action<Experiment, string>? ExperimentStatusChanged;
    public event Action<Experiment>? EndDialogRequested;

    public ExperimentLifecycleService(ExperimentDatabaseService dbService, ILogger logger)
    {
        _dbService = dbService;
        _logger = logger;
    }

    public Experiment? CurrentExperiment => _currentExperiment;

    public bool HasRunningExperiment => _currentExperiment != null 
                                       && _currentExperiment.Status == "running";

    public void AttachExperiment(Experiment experiment)
    {
        _currentExperiment = experiment;
        _logger.Information("关联实验: {Id} {Name}", experiment.Id, experiment.Name);
    }

    public void DetachExperiment()
    {
        _currentExperiment = null;
        _startedAt = null;
    }

    public void OnDeviceStarted()
    {
        if (_currentExperiment == null) return;

        try
        {
            _startedAt = DateTime.Now;
            _currentExperiment.Status = "running";
            _currentExperiment.StartedAt = _startedAt.Value;

            _dbService.StartExperiment(_currentExperiment.Id);

            _logger.Information("实验启动: {Id} {Name}, 时间: {Time}", 
                _currentExperiment.Id, _currentExperiment.Name, _startedAt);

            ExperimentStatusChanged?.Invoke(_currentExperiment, "running");

            WeakReferenceMessenger.Default.Send(
                new ExperimentStatusChangedMessage(_currentExperiment.Id, "running"));
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "更新实验启动状态失败");
        }
    }

    public void OnDeviceStopped(bool isAutoComplete = false)
    {
        if (_currentExperiment == null) return;
        if (_currentExperiment.Status != "running") return;

        try
        {
            var endTime = DateTime.Now;
            _currentExperiment.Status = "completed";
            _currentExperiment.EndTime = endTime;

            _dbService.EndExperiment(_currentExperiment.Id, "completed");
            UpdateStatistics();

            _logger.Information(
                "实验完成: {Id} {Name}, 方式: {Way}",
                _currentExperiment.Id,
                _currentExperiment.Name,
                isAutoComplete ? "程序自动完成" : "用户手动停止");

            ExperimentStatusChanged?.Invoke(_currentExperiment, "completed");

            WeakReferenceMessenger.Default.Send(
                new ExperimentStatusChangedMessage(_currentExperiment.Id, "completed"));

            EndDialogRequested?.Invoke(_currentExperiment);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "更新实验完成状态失败");
        }
    }

    public void OnDeviceStoppedByUser()
    {
        if (_currentExperiment == null) return;
        if (_currentExperiment.Status != "running") return;

        try
        {
            _currentExperiment.Status = "user_stopped";
            _currentExperiment.EndTime = DateTime.Now;

            _dbService.EndExperiment(_currentExperiment.Id, "user_stopped");
            UpdateStatistics();

            _logger.Information("实验手动停止: {Id} {Name}", 
                _currentExperiment.Id, _currentExperiment.Name);

            ExperimentStatusChanged?.Invoke(_currentExperiment, "user_stopped");

            WeakReferenceMessenger.Default.Send(
                new ExperimentStatusChangedMessage(_currentExperiment.Id, "user_stopped"));

            EndDialogRequested?.Invoke(_currentExperiment);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "更新实验停止状态失败");
        }
    }

    public void OnDeviceError(string reason)
    {
        if (_currentExperiment == null) return;
        if (_currentExperiment.Status != "running") return;

        try
        {
            _currentExperiment.Status = "aborted";
            _currentExperiment.EndTime = DateTime.Now;

            var errorNote = $"\n\n⚠ 异常中止 [{DateTime.Now:yyyy-MM-dd HH:mm:ss}]\n原因: {reason}";
            _currentExperiment.Notes = (_currentExperiment.Notes ?? "") + errorNote;

            _dbService.EndExperiment(_currentExperiment.Id, "aborted");
            UpdateStatistics();

            _logger.Warning("实验异常中止: {Id} {Name}, 原因: {Reason}", 
                _currentExperiment.Id, _currentExperiment.Name, reason);

            ExperimentStatusChanged?.Invoke(_currentExperiment, "aborted");

            WeakReferenceMessenger.Default.Send(
                new ExperimentStatusChangedMessage(_currentExperiment.Id, "aborted"));
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "更新实验中止状态失败");
        }
    }

    public void OnDevicePaused()
    {
        if (_currentExperiment == null) return;
        _logger.Information("实验暂停: {Id}", _currentExperiment.Id);
    }

    public void OnDeviceResumed()
    {
        if (_currentExperiment == null) return;
        _logger.Information("实验恢复: {Id}", _currentExperiment.Id);
    }

    private void UpdateStatistics()
    {
        if (_currentExperiment == null) return;

        try
        {
            _dbService.UpdateExperimentStatistics(_currentExperiment.Id);

            var updated = _dbService.GetExperiment(_currentExperiment.Id);
            if (updated != null)
            {
                _currentExperiment.PvAvg = updated.PvAvg;
                _currentExperiment.PvMin = updated.PvMin;
                _currentExperiment.PvMax = updated.PvMax;
                _currentExperiment.RecordCount = updated.RecordCount;
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "计算实验统计数据失败");
        }
    }
}
