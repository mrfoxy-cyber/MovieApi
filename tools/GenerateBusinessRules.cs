using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class GenerateBusinessRules : Task
{
    [Required] public string Definitions { get; set; }
    [Required] public ITaskItem[] Sources { get; set; }
    [Required] public string OutputFile { get; set; }

    private readonly Dictionary<string, StringBuilder> sections = new Dictionary<string, StringBuilder>();
    private static readonly Regex Marker = new Regex(
        @"^\s*(?://|--)\s*(BR-\d+)\s+(start|finish|notes:\s*.+?)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public override bool Execute()
    {
        foreach (var rule in XDocument.Load(Definitions).Descendants("businessRule"))
        {
            var id = (string)rule.Attribute("id");
            if (string.IsNullOrEmpty(id) || sections.ContainsKey(id))
            {
                Log.LogError($"Missing or duplicate business rule ID '{id}' in {Definitions}.");
                return false;
            }

            var description = Regex.Replace(rule.Value.Trim(), @"\s+", " ");
            sections[id] = new StringBuilder()
                .AppendLine($"## {id}").AppendLine()
                .AppendLine(description).AppendLine()
                .AppendLine($"**Enforced by:** {rule.Attribute("enforcedBy").Value} · `{rule.Attribute("source").Value}`");
        }

        foreach (var source in Sources.OrderBy(item => item.ItemSpec, StringComparer.Ordinal))
            ReadBlocks(source.GetMetadata("FullPath"));

        if (Log.HasLoggedErrors) return false;
        var document = new StringBuilder("# Movie API business rules").AppendLine();
        foreach (var id in sections.Keys.OrderBy(key => key, StringComparer.Ordinal))
            document.AppendLine().Append(sections[id]);
        File.WriteAllText(OutputFile, document.ToString());
        return true;
    }

    private void ReadBlocks(string path)
    {
        string active = null;
        int start = 0;
        var notes = new List<string>();
        var code = new List<string>();
        var lines = File.ReadAllLines(path);
        for (int index = 0; index < lines.Length; index++)
        {
            var match = Marker.Match(lines[index]);
            if (!match.Success)
            {
                if (active != null) code.Add(lines[index]);
                continue;
            }

            var id = match.Groups[1].Value.ToUpperInvariant();
            var marker = match.Groups[2].Value;
            if (!sections.ContainsKey(id))
            {
                Log.LogError($"{path}({index + 1}): No XML definition for {id}.");
                return;
            }
            if (marker.Equals("start", StringComparison.OrdinalIgnoreCase) && active == null)
            {
                active = id;
                start = index + 1;
                notes.Clear();
                code.Clear();
            }
            else if (active == id && marker.StartsWith("notes:", StringComparison.OrdinalIgnoreCase))
                notes.Add(marker.Substring("notes:".Length).Trim());
            else if (active == id && marker.Equals("finish", StringComparison.OrdinalIgnoreCase))
            {
                var location = new Uri(Path.GetFullPath(OutputFile)).MakeRelativeUri(new Uri(path));
                var language = path.EndsWith(".sql", StringComparison.OrdinalIgnoreCase) ? "sql" : "csharp";
                var section = sections[id].AppendLine()
                    .AppendLine($"[{Path.GetFileName(path)}:{start}–{index + 1}]({location}#L{start})");
                foreach (var note in notes) section.AppendLine().AppendLine(note);
                var indent = code.Where(line => line.Trim().Length > 0)
                    .Select(line => line.Length - line.TrimStart().Length).DefaultIfEmpty().Min();
                section.AppendLine().AppendLine("```" + language);
                foreach (var line in code) section.AppendLine(line.Length > indent ? line.Substring(indent) : "");
                section.AppendLine("```");
                active = null;
            }
            else
            {
                Log.LogError($"{path}({index + 1}): Unexpected {id} {marker}. Expected {(active == null ? "a start marker" : active + " finish")}.");
                return;
            }
        }
        if (active != null) Log.LogError($"{path}({start}): Missing {active} finish.");
    }
}
