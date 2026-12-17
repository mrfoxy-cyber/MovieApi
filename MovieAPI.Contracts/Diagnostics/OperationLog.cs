using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace MovieAPI.Contracts.Diagnostics;

/// <summary>Structured application fields for logging providers, with a compact console representation.</summary>
public sealed class OperationLog : IReadOnlyList<KeyValuePair<string, object?>>
{
    private readonly List<KeyValuePair<string, object?>> _fields;
    private readonly string _summary;

    public OperationLog(string title, string category, string sourceClass, string operation, string outcome,
        double? elapsedMs = null)
    {
        _fields =
        [
            new("TimestampUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)),
            new("Title", title),
            new("Category", category),
            new("SourceClass", sourceClass),
            new("Operation", operation),
            new("Outcome", outcome),
            new("ElapsedMs", elapsedMs),
            new("TraceId", Activity.Current?.TraceId.ToString())
        ];
        _summary = $"{title} | {category} | {sourceClass}.{operation} | {outcome}";
    }

    public void Add(string name, object? value) => _fields.Add(new(name, value));
    public int Count => _fields.Count;
    public KeyValuePair<string, object?> this[int index] => _fields[index];
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => _fields.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // The console provider supplies the timestamp and log level. Keep numeric values intact for other providers.
    public static string Format(OperationLog entry, Exception? _) => entry.ToString();

    public override string ToString()
    {
        var line = new StringBuilder(_summary);
        foreach (var (key, value) in _fields)
        {
            if (value is null || key is "TimestampUtc" or "Title" or "Category" or "SourceClass" or "Operation" or "Outcome")
                continue;
            if (key == "ElapsedMs" && value is double ms)
                line.Append(" | ").Append(ms.ToString("F2", CultureInfo.InvariantCulture)).Append(" ms");
            else
                line.Append(" | ").Append(key).Append('=').Append(value);
        }
        return line.ToString();
    }
}
