using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class GenerateBusinessRules : Task
{
    [Required] public string Definitions { get; set; }
    [Required] public ITaskItem[] Sources { get; set; }
    public ITaskItem[] TestSources { get; set; } = new ITaskItem[0];
    [Required] public string CatalogueFile { get; set; }

    private readonly Dictionary<string, XElement> catalogue = new Dictionary<string, XElement>();
    private static readonly Regex Marker = new Regex(
        @"^\s*(?://|--)\s*(BR-\d+)\s+(start|finish|notes:\s*.+?)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public override bool Execute()
    {
        var definitions = XDocument.Load(Definitions);
        var design = definitions.Descendants("design").Single();
        foreach (var rule in definitions.Descendants("businessRule"))
        {
            var id = (string)rule.Attribute("id");
            if (string.IsNullOrEmpty(id) || catalogue.ContainsKey(id))
            {
                Log.LogError($"Missing or duplicate business rule ID '{id}' in {Definitions}.");
                return false;
            }

            catalogue.Add(id, rule);
        }

        foreach (var source in TestSources.OrderBy(item => item.ItemSpec, StringComparer.Ordinal))
            ReadTestLinks(source.GetMetadata("FullPath"));

        foreach (var source in Sources.OrderBy(item => item.ItemSpec, StringComparer.Ordinal))
            ReadBlocks(source.GetMetadata("FullPath"));

        if (Log.HasLoggedErrors) return false;
        new XElement("businessRules", design, catalogue.OrderBy(pair => pair.Key).Select(pair => pair.Value))
            .Save(CatalogueFile);
        return true;
    }

    // Links are for navigation. BusinessRuleCoverageTests verifies compiled xUnit traits.
    private void ReadTestLinks(string path)
    {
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
                if (!catalogue.TryGetValue(id, out var rule)) continue;
                foreach (var caseId in cases.Where(value => value.StartsWith(id + "-T", StringComparison.Ordinal)))
                {
                    rule.Add(new XElement("method",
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
            if (!catalogue.ContainsKey(id))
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
                var indent = code.Where(line => line.Trim().Length > 0)
                    .Select(line => line.Length - line.TrimStart().Length).DefaultIfEmpty().Min();
                var snippet = string.Join("\n", code.Select(line => line.Length > indent ? line.Substring(indent) : ""));
                catalogue[id].Add(new XElement("snippet",
                    new XAttribute("file", Path.GetFileName(path)),
                    new XAttribute("start", start + 1), new XAttribute("end", index),
                    notes.Select(note => new XElement("note", note)),
                    new XElement("code", snippet)));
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
