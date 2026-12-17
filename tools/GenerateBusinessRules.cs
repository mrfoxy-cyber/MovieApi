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
    [Required] public ITaskItem[] ImplementationDocs { get; set; }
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
        AddImplementationDocs(design, definitions);
        foreach (var rule in definitions.Descendants("businessRule"))
        {
            var id = (string)rule.Attribute("id");
            if (string.IsNullOrEmpty(id) || catalogue.ContainsKey(id))
            {
                Log.LogError($"Missing or duplicate business rule ID '{id}' in {Definitions}.");
                return false;
            }

            catalogue.Add(id, rule);
            var inputs = rule.Elements("input").ToList();
            if (inputs.Count == 0)
                Log.LogError($"Business rule '{id}' has no documented frontier inputs.");
            if (inputs.Any(input => string.IsNullOrWhiteSpace((string)input.Attribute("path")) ||
                                    string.IsNullOrWhiteSpace((string)input.Attribute("target"))))
                Log.LogError($"Each input for '{id}' needs a frontier path and a plan target.");
            if (inputs.GroupBy(input => new { Path = (string)input.Attribute("path"), Target = (string)input.Attribute("target") })
                .Any(group => group.Count() > 1))
                Log.LogError($"Business rule '{id}' has duplicate frontier inputs.");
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

    private void AddImplementationDocs(XElement design, XDocument core)
    {
        var index = design.Descendants("implementation").Single();
        var documents = ImplementationDocs.Select(file => XDocument.Load(file.GetMetadata("FullPath")));
        var comments = documents.Concat(new[] { core })
            .SelectMany(doc => doc.Root.Element("members").Elements("member"))
            .Where(member => member.Element("summary") != null || member.Element("remarks") != null)
            .Select(ReadComment).Where(comment => comment != null).ToList();

        foreach (var group in comments.GroupBy(c => (string)c.Attribute("group")).OrderBy(g => g.Key))
        {
            var section = new XElement("group", new XAttribute("name", group.Key));
            foreach (var type in group.GroupBy(c => (string)c.Attribute("type")).OrderBy(t => t.Key))
            {
                // The compiler also emits the class comment on its primary constructor.
                var heading = type.FirstOrDefault(c => (string)c.Attribute("name") == "");
                var entries = type.Where(c => (string)c.Attribute("name") != "Constructor" ||
                    heading == null || !heading.Elements().SequenceEqual(c.Elements(), XNode.EqualityComparer));
                section.Add(new XElement("type", new XAttribute("name", type.Key), entries));
            }
            index.Add(section);
        }

        // Walkthroughs can quote the same comment. A rename must not silently empty the guide.
        foreach (var slot in design.Descendants().Where(e => e.Attribute("doc") != null))
        {
            var key = (string)slot.Attribute("doc");
            var matches = comments.Where(c => (string)c.Attribute("key") == key).ToList();
            if (matches.Count != 1)
                Log.LogError($"Expected one XML comment for '{key}' in the implementation guide, found {matches.Count}.");
            else
                slot.Add(matches[0].Elements("summary"), matches[0].Elements("remarks"));
        }
    }

    private static XElement ReadComment(XElement member)
    {
        // Compiler IDs start with T: for types or M:, P:, etc. for their members.
        // Drop the parameter list before looking at dots in the declaring type.
        var id = (string)member.Attribute("name");
        var path = Regex.Replace(id.Substring(2).Split('(')[0], @"`+\d+", "");
        var declaringType = id.StartsWith("T:") ? path : path.Substring(0, path.LastIndexOf('.'));
        var separator = declaringType.LastIndexOf('.');
        if (separator < 0) return null;
        var ns = declaringType.Substring(0, separator);
        var type = declaringType.Substring(separator + 1);
        string group;
        if (ns == "MovieAPI.Services" || ns == "MovieAPI.Contracts.Services" || ns == "MovieAPI.BackgroundServices")
            group = "Services";
        else if (ns == "MovieAPI.Services.Validation" || ns == "MovieAPI.Contracts.Validation")
            group = "Standard validation";
        else if (ns == "MovieAPI.Services.BusinessRules" || ns == "MovieAPI.Contracts.BusinessRules")
            group = "Business rules";
        else if (ns == "MovieAPI.Data.ChangeTracking")
            group = "Change tracking";
        else if (ns == "MovieAPI.Data.Transactions")
            group = "Transactions";
        else if (ns == "MovieAPI.Data.Repositories" || ns == "MovieAPI.Contracts.Repositories")
            group = "Repositories";
        else
            return null;
        if (type == "UnitOfWork" || type == "IUnitOfwork" || type == "UnitOfWorkAttribute" ||
            type == "PendingChangesReader" || type == "MovieLimitCheck" ||
            type == "ReviewRefresh" || type == "ServiceInterceptor" || type == "ServiceTransaction")
            group = "Unit of work";

        var key = path.Substring(separator + 1);
        var name = key == type ? "" : key.Substring(type.Length + 1);
        return new XElement("comment", new XAttribute("group", group), new XAttribute("type", type),
            new XAttribute("key", key), new XAttribute("name", name == "#ctor" ? "Constructor" : name),
            member.Elements().Where(e => e.Name == "summary" || e.Name == "remarks" ||
                e.Name == "param" || e.Name == "typeparam" || e.Name == "returns" || e.Name == "exception"));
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
