using System.Text;

namespace Jinnangdai.Common.Diagnostics;

// Capture actual managed stdout/stderr without opening a system console or changing redirected output.
internal sealed class RuntimeConsoleWriter(TextWriter original, string category, DiagnosticLevel level) : TextWriter
{
    private readonly object _gate = new();
    private readonly StringBuilder _pending = new();
    private bool _discardUntilNewLine;
    public override Encoding Encoding => Encoding.UTF8;
    public override void Write(char value) => Write(value.ToString());
    public override void Write(string? value) { if (value != null) Write(value.AsSpan()); }
    public override void WriteLine(string? value) => Write((value ?? "") + NewLine);
    public override void Write(ReadOnlySpan<char> value)
    {
        lock (_gate)
        {
            try { original.Write(value); } catch { }
            foreach (char character in value)
            {
                if (character is '\n' or '\r') { Emit(); _discardUntilNewLine = false; }
                else if (!_discardUntilNewLine)
                {
                    _pending.Append(character);
                    if (_pending.Length >= 4096)
                    {
                        _pending.Append(" …[超长行截断]"); Emit(); _discardUntilNewLine = true;
                    }
                }
            }
        }
    }
    private void Emit()
    {
        if (_pending.Length == 0) return;
        string line = _pending.ToString(); _pending.Clear();
        DiagnosticLog.Write(category, line, level: level);
    }
    public override void Flush()
    {
        lock (_gate) { Emit(); try { original.Flush(); } catch { } }
    }
    protected override void Dispose(bool disposing) { if (disposing) Flush(); base.Dispose(disposing); }
}
