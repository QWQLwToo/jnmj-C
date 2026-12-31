using System.Text.Json;
using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Shell.Helpers;

// One ledger per game tab. Origin/document-token checks belong to its caller.
// Terminal messages consume a matching start and are exempt from start throttling.
internal sealed class ComponentOperationLedger
{
    private sealed record Pending(string Token, OperationSource Source, string Action, string Description, int Slot);
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Queue<string> _seenOrder = new();
    private long _second;
    private int _starts;

    internal bool Accept(JsonElement message, string token, int displaySlot)
    {
        if (message.ValueKind != JsonValueKind.Object) return false;
        string? Field(string name) => message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (!message.TryGetProperty("schemaVersion", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out int version) || version != 1) return false;
        string? id = Field("operationId"), action = Field("action");
        if (id is not { Length: > 0 and <= 96 } || !id.StartsWith(token + ":", StringComparison.Ordinal) ||
            !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or ':' or '_')) return false;
        OperationSource? source = Field("source") switch
        { "daxiaochao" => OperationSource.Daxiaochao, "jinnangdai" => OperationSource.Jinnangdai, _ => null };
        string? description = action switch
        {
            "initialize" => "初始化组件", "configure" => "更改组件设置", "toggle-panel" => "切换组件面板",
            "activate-control" => "操作组件功能", "shortcut" when source == OperationSource.Daxiaochao => "使用小抄快捷键", _ => null
        };
        if (source is not { } owner || action == null || description == null) return false;
        var result = Field("result") switch
        { "accepted" => OperationResult.Accepted, "success" => OperationResult.Success, "failure" => OperationResult.Failure,
            "cancelled" => OperationResult.Cancelled, _ => (OperationResult?)null };
        if (result == null || Field("phase") != (result == OperationResult.Accepted ? "accepted" : "completed")) return false;
        if (result == OperationResult.Accepted)
        {
            long second = Environment.TickCount64 / 1000;
            if (_second != second) { _second = second; _starts = 0; }
            if (_pending.Count >= 120 || _starts >= 120 || _seen.Contains(id)) return false;
            _starts++;
            _pending.Add(id, new(token, owner, action, description, displaySlot));
            _seen.Add(id); _seenOrder.Enqueue(id);
            while (_seenOrder.Count > 2000) _seen.Remove(_seenOrder.Dequeue());
        }
        else
        {
            if (!_pending.TryGetValue(id, out var start) || start.Token != token || start.Source != owner || start.Action != action) return false;
            _pending.Remove(id);
        }
        DiagnosticLog.RecordOperation(owner, action, result.Value, description, displaySlot, id, count: result == OperationResult.Accepted);
        return true;
    }

    internal void CancelDocument(string? token = null)
    {
        foreach (var (id, start) in _pending.Where(pair => token == null || pair.Value.Token == token).ToArray())
        {
            _pending.Remove(id);
            DiagnosticLog.RecordOperation(start.Source, start.Action, OperationResult.Cancelled, start.Description, start.Slot, id, count: false);
        }
    }
}
