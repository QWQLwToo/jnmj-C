using System.Text.Json.Serialization;

namespace Jinnangdai.Common.Diagnostics;

public enum DiagnosticLevel { Info, Success, Warning, Error }

internal sealed record RuntimeOutput(long Sequence, DateTimeOffset Time, string Category, string Message, DiagnosticLevel Level)
{
    internal RuntimeOperation? Operation { get; init; }
    internal long MonotonicTimestamp { get; init; } = System.Diagnostics.Stopwatch.GetTimestamp();
    public string LevelLabel => Level switch { DiagnosticLevel.Success => "OK   ", DiagnosticLevel.Warning => "WARN ", DiagnosticLevel.Error => "ERROR", _ => "INFO " };
    public string Text => $"{Time:HH:mm:ss.fff}  {LevelLabel}  [{Category}] {Message}";
}

internal sealed record RuntimeOutputBatch(RuntimeOutput[] Entries, long Cursor, long Dropped);
internal enum OperationSource { Client, Daxiaochao, Jinnangdai, ChannelProtocol, CustomPlugin }
internal enum OperationResult { Accepted, Success, Cancelled, Failure }
internal sealed record RuntimeOperation(OperationSource Source, string Action, OperationResult Result, int? DisplaySlot,
    string? OperationId = null, bool Count = true, long Generation = 0, string Phase = "completed", string? ErrorCode = null);
internal sealed record RuntimeOperationCounts(long total, long client, long daxiaochao, long jinnangdai, long channelProtocol = 0, long customPlugin = 0);
public sealed record RuntimeEvent(int SchemaVersion, long Sequence, DateTimeOffset TimestampUtc, long ElapsedMilliseconds,
    string Source, string Module, string Action, string? OperationId, long Generation, string Phase, string Result,
    string? ErrorCode, int? DisplaySlot, string Detail);
public sealed record RuntimeSlotSnapshot(
    [property: JsonPropertyName("sequence")] long Sequence,
    [property: JsonPropertyName("activeSlotCount")] int ActiveSlotCount,
    [property: JsonPropertyName("windowSlotCount")] int WindowSlotCount,
    [property: JsonPropertyName("loadingCount")] int LoadingCount,
    [property: JsonPropertyName("failedCount")] int FailedCount);

public static class RuntimeSlotSnapshotStore
{
    private static readonly object Gate = new();
    private static RuntimeSlotSnapshot _current = new(0, 0, 0, 0, 0);

    public static RuntimeSlotSnapshot Current { get { lock (Gate) return _current; } }

    public static RuntimeSlotSnapshot Publish(int activeSlotCount, int windowSlotCount, int loadingCount, int failedCount)
    {
        lock (Gate)
        {
            if (_current.ActiveSlotCount == activeSlotCount && _current.WindowSlotCount == windowSlotCount &&
                _current.LoadingCount == loadingCount && _current.FailedCount == failedCount) return _current;
            _current = new(_current.Sequence + 1, activeSlotCount, windowSlotCount, loadingCount, failedCount);
            return _current;
        }
    }
}

// Readers own cursors. Neither a slow UI nor a closed settings window retains callbacks or blocks writers.
internal sealed class RuntimeOutputBuffer(int capacity = 1000)
{
    private readonly object _gate = new();
    private readonly Queue<RuntimeOutput> _entries = new();
    private readonly int _capacity = Math.Clamp(capacity, 1, 2000);
    private long _sequence;
    private long _clientOperations, _daxiaochaoOperations, _jinnangdaiOperations, _channelProtocolOperations;
    private long _customOperations, _warnings;
    internal long WarningCount { get { lock (_gate) return _warnings; } }
    private readonly HashSet<(OperationSource, string)> _counted = [];
    private readonly Queue<(OperationSource, string)> _countedOrder = new();
    internal long LatestSequence { get { lock (_gate) return _sequence; } }
    internal RuntimeOperationCounts OperationCounts
    {
        get { lock (_gate) return new(_clientOperations + _daxiaochaoOperations + _jinnangdaiOperations + _channelProtocolOperations + _customOperations,
            _clientOperations, _daxiaochaoOperations, _jinnangdaiOperations, _channelProtocolOperations, _customOperations); }
    }

    internal RuntimeOutput Append(string category, string message, DiagnosticLevel level, RuntimeOperation? operation = null)
    {
        // Sanitizing untrusted detail is deliberately outside the shared writer lock.
        string safeCategory = DiagnosticLog.Redact(category).Replace('\n', ' ');
        string safeMessage = DiagnosticLog.Redact(message);
        lock (_gate)
        {
            var entry = new RuntimeOutput(++_sequence, DateTimeOffset.Now, safeCategory, safeMessage, level)
            { Operation = operation };
            bool count = operation?.Count == true;
            if (count && operation?.OperationId is { } id)
            {
                var key = (operation.Source, id);
                count = _counted.Add(key);
                if (count) _countedOrder.Enqueue(key);
                // Bounded replay protection; lifecycle follow-ups explicitly
                // set Count=false, even when their IDs leave this recent set.
                while (_countedOrder.Count > 2000) _counted.Remove(_countedOrder.Dequeue());
            }
            switch (count ? operation?.Source : null)
            {
                case OperationSource.Client: _clientOperations++; break;
                case OperationSource.Daxiaochao: _daxiaochaoOperations++; break;
                case OperationSource.Jinnangdai: _jinnangdaiOperations++; break;
                case OperationSource.ChannelProtocol: _channelProtocolOperations++; break;
                case OperationSource.CustomPlugin: _customOperations++; break;
            }
            if (level is DiagnosticLevel.Warning or DiagnosticLevel.Error) _warnings++;
            _entries.Enqueue(entry);
            while (_entries.Count > _capacity) _entries.Dequeue();
            return entry;
        }
    }

    internal RuntimeOutputBatch ReadAfter(long cursor, int limit = 200)
    {
        lock (_gate)
        {
            cursor = Math.Clamp(cursor, 0, _sequence);
            long dropped = _entries.TryPeek(out var first) ? Math.Max(0, first.Sequence - cursor - 1) : 0;
            var entries = _entries.Where(e => e.Sequence > cursor).Take(Math.Clamp(limit, 1, _capacity)).ToArray();
            return new(entries, entries.Length > 0 ? entries[^1].Sequence : cursor, dropped);
        }
    }

    internal RuntimeEvent[] ReadEventsAfter(long cursor, int limit = 200)
    {
        lock (_gate)
        {
            cursor = Math.Clamp(cursor, 0, _sequence);
            return _entries.Where(entry => entry.Sequence > cursor && entry.Operation is not null)
                .Take(Math.Clamp(limit, 1, _capacity))
                .Select(entry => new RuntimeEvent(1, entry.Sequence, entry.Time.ToUniversalTime(),
                    (long)System.Diagnostics.Stopwatch.GetElapsedTime(DiagnosticLog.SessionStartedTimestamp, entry.MonotonicTimestamp).TotalMilliseconds,
                    SourceName(entry.Operation!.Source), ModuleName(entry.Operation), entry.Operation.Action, entry.Operation.OperationId,
                    entry.Operation.Generation, entry.Operation.Phase, ResultName(entry.Operation.Result),
                    entry.Operation.ErrorCode, entry.Operation.DisplaySlot, entry.Message))
                .ToArray();
        }
    }

    private static string SourceName(OperationSource source) => source switch
    { OperationSource.ChannelProtocol => "channel-protocol", OperationSource.Daxiaochao => "daxiaochao", OperationSource.Jinnangdai => "jinnangdai", OperationSource.CustomPlugin => "custom-plugin", _ => "client" };
    private static string ModuleName(RuntimeOperation operation) => operation.Source == OperationSource.ChannelProtocol
        ? operation.Action.Split('.', 2)[0] : SourceName(operation.Source);
    private static string ResultName(OperationResult result) => result.ToString().ToLowerInvariant();
}
