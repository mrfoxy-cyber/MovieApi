using System.ComponentModel;
using System.Reflection;
using Microsoft.VisualBasic.FileIO;

namespace MovieAPI.Tests.Fixtures;

[AttributeUsage(AttributeTargets.Class)]
internal sealed class FixtureFileAttribute(string fileName) : Attribute
{
    public string FileName { get; } = fileName;
}

internal static class FixtureReader
{
    public static IReadOnlyList<T> Load<T>()
    {
        var file = typeof(T).GetCustomAttribute<FixtureFileAttribute>()
            ?? throw new InvalidOperationException($"{typeof(T).Name} needs a [FixtureFile] attribute.");
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Data", file.FileName);
        using var reader = File.OpenText(path);
        return Read<T>(reader, file.FileName);
    }

    internal static IReadOnlyList<T> Read<T>(TextReader reader, string fileName)
    {
        using var parser = new TextFieldParser(reader);
        parser.SetDelimiters("|");
        var constructor = typeof(T).GetConstructors().Single();
        var columns = BindColumns(parser, constructor.GetParameters(), fileName);
        var rows = new List<T>();

        while (!parser.EndOfData)
        {
            var line = parser.LineNumber;
            string[]? fields;
            try
            {
                fields = parser.ReadFields();
            }
            catch (MalformedLineException ex)
            {
                throw new InvalidDataException($"{fileName} line {ex.LineNumber} has malformed quoting.", ex);
            }
            if (fields is null) break;
            if (fields.Length != columns.Length)
                throw new InvalidDataException($"{fileName} line {line} expected {columns.Length} values, found {fields.Length}.");

            var values = columns.Select(column => column.Convert(fields[column.Index], fileName, line)).ToArray();
            rows.Add((T)constructor.Invoke(values));
        }
        return rows;
    }

    private static Column[] BindColumns(TextFieldParser parser, ParameterInfo[] parameters, string fileName)
    {
        var headers = parser.ReadFields() ?? throw new InvalidDataException($"{fileName} has no header.");
        var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headers.Length; i++)
        {
            if (!positions.TryAdd(headers[i], i))
                throw new InvalidDataException($"{fileName} has a duplicate column '{headers[i]}'.");
        }

        var names = parameters.Select(p => p.Name!).ToArray();
        var missing = names.Except(headers, StringComparer.OrdinalIgnoreCase);
        var unexpected = headers.Except(names, StringComparer.OrdinalIgnoreCase);
        var errors = missing.Select(name => $"Missing column '{name}'.")
            .Concat(unexpected.Select(name => $"Unknown column '{name}'.")).ToArray();
        if (errors.Length > 0)
            throw new InvalidDataException($"{fileName} — {string.Join(" ", errors)}");

        return parameters.Select(p => new Column(p.Name!, positions[p.Name!],
            TypeDescriptor.GetConverter(p.ParameterType))).ToArray();
    }

    private sealed record Column(string Name, int Index, TypeConverter Converter)
    {
        public object? Convert(string text, string fileName, long line)
        {
            try
            {
                return Converter.ConvertFromInvariantString(text);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or NotSupportedException or OverflowException)
            {
                throw new InvalidDataException($"{fileName} line {line} has invalid {Name} '{text}'.", ex);
            }
        }
    }
}
