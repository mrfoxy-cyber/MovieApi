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
    public ITaskItem[] TestSources { get; set; } = new ITaskItem[0];
    [Required] public string OutputFile { get; set; }
    [Required] public string CatalogueFile { get; set; }

    private readonly Dictionary<string, StringBuilder> sections = new Dictionary<string, StringBuilder>();
    private readonly Dictionary<string, XElement> catalogue = new Dictionary<string, XElement>();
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

            catalogue.Add(id, rule);
            var description = (string)rule.Element("summary");
            sections[id] = new StringBuilder()
                .AppendLine($"## {id}").AppendLine()
                .AppendLine(description);

            var section = sections[id];
            if (rule.Element("status") is XElement status)
                section.AppendLine().AppendLine($"**Clarification status** · {status.Value}");
            foreach (var assumption in rule.Elements("assumption"))
                section.AppendLine().AppendLine($"**Assumption** · {assumption.Value}");
            foreach (var edge in rule.Elements("edgeCase"))
            {
                var testCase = (string)edge.Attribute("testCase");
                var link = testCase == null ? "" : $" [{testCase}](BusinessRules.html#{testCase})";
                section.AppendLine().AppendLine($"**Edge case** · {edge.Value}{link}");
            }
            section.AppendLine().AppendLine($"**Current interpretation** · {(string)rule.Element("interpretation")}");
            section.AppendLine().AppendLine($"**Enforcement rationale** · {(string)rule.Element("enforcementRationale")}");
            section.AppendLine().AppendLine($"**Enforced by** · {rule.Attribute("enforcedBy").Value} · `{rule.Attribute("source").Value}`");
            section.AppendLine().AppendLine($"**Enforcement scope** · {(string)rule.Element("enforcementScope")}");
        }

        foreach (var source in TestSources.OrderBy(item => item.ItemSpec, StringComparer.Ordinal))
            ReadTestLinks(source.GetMetadata("FullPath"));

        foreach (var source in Sources.OrderBy(item => item.ItemSpec, StringComparer.Ordinal))
            ReadBlocks(source.GetMetadata("FullPath"));

        if (Log.HasLoggedErrors) return false;
        var document = new StringBuilder("# Movie API business rules").AppendLine().AppendLine()
            .AppendLine("Test links show the priority and method for each rule. Building this guide does not run the tests.")
            .AppendLine("Filter by rule with `dotnet test MovieAPI.Tests --filter \"BusinessRule=BR-003\"` or by scenario with `dotnet test MovieAPI.Tests --filter \"TestCase=BR-003-T01\"`.");
        foreach (var id in sections.Keys.OrderBy(key => key, StringComparer.Ordinal))
            document.AppendLine().Append(sections[id]);
        File.WriteAllText(OutputFile, document.ToString());
        new XElement("businessRules", catalogue.OrderBy(pair => pair.Key).Select(pair => pair.Value))
            .Save(CatalogueFile);
        return true;
    }

    // Links are for navigation. BusinessRuleCoverageTests verifies compiled xUnit traits.
    private void ReadTestLinks(string path)
    {
        var location = new Uri(Path.GetFullPath(OutputFile)).MakeRelativeUri(new Uri(path));
        var rules = new List<string>();
        var cases = new List<string>();
        string classPriority = null, priority = null, classType = null, testType = null;
        int lineNumber = 0;
        foreach (var line in File.ReadLines(path))
        {
            lineNumber++;
            var trait = Regex.Match(line, @"^\s*\[Trait\(""(?<key>Priority|BusinessRule|TestType|TestCase)"",\s*""(?<value>[^""]+)""\)\]");
            if (trait.Success)
            {
                var value = trait.Groups["value"].Value;
                if (trait.Groups["key"].Value == "Priority") priority = value;
                else if (trait.Groups["key"].Value == "TestType") testType = value;
                else if (trait.Groups["key"].Value == "TestCase") cases.Add(value);
                else rules.Add(value);
                continue;
            }

            if (Regex.IsMatch(line, @"^\s*public .*\bclass\s+"))
            {
                classPriority = priority;
                classType = testType;
                testType = null;
                priority = null;
            }

            var method = Regex.Match(line, @"^\s*public\s+.*?\s+(\w+)\s*\(");
            if (!method.Success) continue;
            // A shared theory can cover several rules. Match each case by its parent ID.
            foreach (var id in rules)
            {
                if (!sections.TryGetValue(id, out var section)) continue;
                foreach (var caseId in cases.Where(value => value.StartsWith(id + "-T", StringComparison.Ordinal)))
                {
                    section.AppendLine().AppendLine($"- **{priority ?? classPriority}** [{caseId}](BusinessRules.html#{caseId}) · [{method.Groups[1].Value}]({location}#L{lineNumber})");
                    catalogue[id].Add(new XElement("method",
                        new XAttribute("caseId", caseId),
                        new XAttribute("type", testType ?? classType ?? "Unclassified"),
                        new XAttribute("priority", priority ?? classPriority ?? "Unknown"),
                        new XAttribute("file", Path.GetFileName(path)),
                        new XAttribute("line", lineNumber), method.Groups[1].Value));
                }
            }
            rules.Clear();
            cases.Clear();
            testType = null;
            priority = null;
        }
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
