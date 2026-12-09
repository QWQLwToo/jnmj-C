namespace Jinnangdai.Common.Diagnostics;

public enum DiagnosticLevel { Info, Success, Warning, Error }

internal sealed record RuntimeOutput(long Sequence, DateTimeOffset Time, string Category, string Message, DiagnosticLevel Level)
{
    internal RuntimeOperation? Operation { get; init; }
    public string LevelLabel => Level switch { DiagnosticLevel.Success => "OK   ", DiagnosticLevel.Warning => "WARN ", DiagnosticLevel.Error => "ERROR", _ => "INFO " };
    public string Text => $"{Time:HH:mm:ss.fff}  {LevelLabel}  [{Category}] {Message}";
}

internal sealed record RuntimeOutputBatch(RuntimeOutput[] Entries, long Cursor, long Dropped);
internal enum OperationSource { Client, Daxiaochao, Jinnangdai }
internal enum OperationResult { Accepted, Success, Cancelled, Failure }
internal sealed record RuntimeOperation(OperationSource Source, string Action, OperationResult Result, int? DisplaySlot,
    string? OperationId = null, bool Count = true);
internal sealed record RuntimeOperationCounts(long total, long client, long daxiaochao, long jinnangdai);

// Readers own cursors. Neither a slow UI nor a closed settings window retains callbacks or blocks writers.
internal sealed class RuntimeOutputBuffer(int capacity = 1000)
{
    private readonly object _gate = new();
    private readonly Queue<RuntimeOutput> _entries = new();
    private readonly int _capacity = Math.Clamp(capacity, 1, 2000);
    private long _sequence;
    private long _clientOperations, _daxiaochaoOperations, _jinnangdaiOperations;
    private readonly HashSet<(OperationSource, string)> _counted = [];
    private readonly Queue<(OperationSource, string)> _countedOrder = new();
    internal long LatestSequence { get { lock (_gate) return _sequence; } }
    internal RuntimeOperationCounts OperationCounts
    {
        get { lock (_gate) return new(_clientOperations + _daxiaochaoOperations + _jinnangdaiOperations, _clientOperations, _daxiaochaoOperations, _jinnangdaiOperations); }
    }

    internal RuntimeOutput Append(string category, string message, DiagnosticLevel level, RuntimeOperation? operation = null)
    {
        lock (_gate)
        {
            var entry = new RuntimeOutput(++_sequence, DateTimeOffset.Now, DiagnosticLog.Redact(category).Replace('\n', ' '), DiagnosticLog.Redact(message), level)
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
            }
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
}
