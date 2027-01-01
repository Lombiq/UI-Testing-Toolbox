using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Lombiq.Tests.UI.SqlQueryMonitoring;

/// <summary>
/// A thread-safe store of recent SQL query monitoring summaries.
/// </summary>
public sealed class SqlQueryMonitoringStore : ISqlQueryMonitoringStore
{
    private readonly ConcurrentBag<SqlQueryMonitoringSummary> _summaries = [];

    public void AddSummary(SqlQueryMonitoringSummary? summary)
    {
        if (summary != null) _summaries.Add(summary);
    }

    public bool TryGetMostRecentMatching(
        Predicate<SqlQueryMonitoringSummary?>? predicate,
        [NotNullWhen(true)] out SqlQueryMonitoringSummary? summary)
    {
        summary = GetSummaries(predicate).FirstOrDefault();
        return summary != null;
    }

    public bool TryGetMostRecentMatches(
        Predicate<SqlQueryMonitoringSummary?>? predicate,
        out IList<SqlQueryMonitoringSummary> summary)
    {
        summary = [.. GetSummaries(predicate)];
        return summary.Count > 0;
    }

    private IEnumerable<SqlQueryMonitoringSummary> GetSummaries(Predicate<SqlQueryMonitoringSummary?>? predicate) =>
        _summaries
            .Where(summary => predicate?.Invoke(summary) == true)
            .OrderByDescending(summary => summary.CompletedUtc);
}
