using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core.Agent
{
    /// <summary>
    /// Interface for reporting task progress.
    /// </summary>
    public interface IProgressReporter
    {
        void ReportProgress(Guid taskId, string message, double percentComplete);
        void ReportStepProgress(Guid taskId, Guid stepId, string message, double percentComplete);
        event Action<Guid, string, double> ProgressChanged;
        event Action<Guid, Guid, string, double> StepProgressChanged;
    }

    /// <summary>
    /// Default progress reporter that fires events and logs.
    /// </summary>
    public class ProgressReporter : IProgressReporter
    {
        public event Action<Guid, string, double> ProgressChanged;
        public event Action<Guid, Guid, string, double> StepProgressChanged;

        public void ReportProgress(Guid taskId, string message, double percentComplete)
        {
            var pct = Math.Clamp(percentComplete, 0, 100);
            Logger.LogInfo($"Task {taskId} progress: {pct:F1}% - {message}");
            ProgressChanged?.Invoke(taskId, message, pct);
        }

        public void ReportStepProgress(Guid taskId, Guid stepId, string message, double percentComplete)
        {
            var pct = Math.Clamp(percentComplete, 0, 100);
            Logger.LogInfo($"Task {taskId} step {stepId} progress: {pct:F1}% - {message}");
            StepProgressChanged?.Invoke(taskId, stepId, message, pct);
        }
    }

    /// <summary>
    /// Tracks progress for a specific task with detailed metrics.
    /// </summary>
    public class TaskProgressTracker
    {
        private readonly Guid _taskId;
        private readonly IProgressReporter _reporter;
        private int _totalSteps;
        private int _completedSteps;
        private int _failedSteps;
        private DateTime _startTime;
        private readonly object _lock = new object();

        public TaskProgressTracker(Guid taskId, IProgressReporter reporter, int totalSteps = 0)
        {
            _taskId = taskId;
            _reporter = reporter;
            _totalSteps = totalSteps;
            _startTime = DateTime.UtcNow;
        }

        public void SetTotalSteps(int total)
        {
            lock (_lock) _totalSteps = total;
        }

        public void ReportStepStarted(Guid stepId, string description)
        {
            _reporter.ReportStepProgress(_taskId, stepId, $"Starting: {description}", 0);
        }

        public void ReportStepProgress(Guid stepId, string message, double percent)
        {
            _reporter.ReportStepProgress(_taskId, stepId, message, percent);
        }

        public void ReportStepCompleted(Guid stepId, string summary)
        {
            lock (_lock)
            {
                _completedSteps++;
                var progress = _totalSteps > 0 ? (double)_completedSteps / _totalSteps * 100 : 0;
                _reporter.ReportProgress(_taskId, summary, progress);
            }
        }

        public void ReportStepFailed(Guid stepId, string error)
        {
            lock (_lock)
            {
                _failedSteps++;
            }
            _reporter.ReportStepProgress(_taskId, stepId, $"Failed: {error}", 100);
        }

        public void ReportProgress(string message, double percent)
        {
            _reporter.ReportProgress(_taskId, message, percent);
        }

        public TimeSpan ElapsedTime => DateTime.UtcNow - _startTime;

        public int CompletedSteps
        {
            get { lock (_lock) return _completedSteps; }
        }

        public int FailedSteps
        {
            get { lock (_lock) return _failedSteps; }
        }

        public int TotalSteps
        {
            get { lock (_lock) return _totalSteps; }
        }
    }
}