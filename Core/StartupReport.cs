using System;
using System.Collections.Generic;

namespace Nova.Core
{
    /// <summary>
    /// A single subsystem's startup result. Kept as a small data class
    /// rather than a stringly-typed log line so the architecture-view
    /// widget can show the same data the diagnostics log wrote, and
    /// the user can see exactly which subsystem is in which state.
    /// </summary>
    public class StartupReportEntry
    {
        public string Service { get; }
        public StartupStatus Status { get; }
        public string? Error { get; }
        public string? PossibleReason { get; }

        public StartupReportEntry(
            string service,
            StartupStatus status,
            string? error = null,
            string? possibleReason = null)
        {
            Service = service;
            Status = status;
            Error = error;
            PossibleReason = possibleReason;
        }

        public bool IsFailure => Status == StartupStatus.Failed;
        public bool IsWarning => Status == StartupStatus.Failed || Status == StartupStatus.Optional && Error != null;
    }

    /// <summary>
    /// The full set of startup results across every subsystem. Built up
    /// during <c>Program.Main</c> / <c>MainWindow_Loaded</c> and passed
    /// to the logger + the architecture view + any UI that wants to
    /// show "here's how Nova came up."
    /// </summary>
    public class StartupReport
    {
        private readonly List<StartupReportEntry> _entries = new();

        public IReadOnlyList<StartupReportEntry> Entries => _entries;

        public void Add(StartupReportEntry entry)
        {
            _entries.Add(entry);
        }

        public void Add(string service, StartupStatus status, string? error = null, string? possibleReason = null)
        {
            _entries.Add(new StartupReportEntry(service, status, error, possibleReason));
        }

        public int FailureCount
        {
            get
            {
                var n = 0;
                foreach (var e in _entries)
                {
                    if (e.IsFailure) n++;
                }
                return n;
            }
        }

        public bool HasFailures => FailureCount > 0;
    }
}
