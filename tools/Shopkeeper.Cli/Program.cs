using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Shopkeeper.Core.Models;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.Cli;

internal static class Program
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions ReadJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
    private static readonly JsonSerializerOptions WriteJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly Regex ActionRegex = new(
        @"\{\n\s+""type"":\s*(""(?:[^""\\]|\\.)*""),\n\s+""target"":\s*(""(?:[^""\\]|\\.)*""),\n\s+""amount"":\s*(-?\d+)\n\s+\}",
        RegexOptions.Compiled);

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = Utf8NoBom; } catch { }
        const string usage = "Usage: Shopkeeper.Cli <import|export|check> [paths...] [--data-dir <dir>] [--md-dir <dir>] [--json-dir <dir>]";

        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            Console.WriteLine(usage);
            return args.Length == 0 ? 1 : 0;
        }

        var command = args[0].ToLowerInvariant();
        if (command is not ("import" or "export" or "check"))
            return Fail($"Unknown command '{args[0]}'.");

        string? optDataDir = null, optMdDir = null, optJsonDir = null;
        var paths = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "-h" or "--help") { Console.WriteLine(usage); return 0; }
            if (arg is "--data-dir" or "--md-dir" or "--json-dir")
            {
                if (++i >= args.Length) return Fail($"Missing value for option '{arg}'.");
                if (arg == "--data-dir") optDataDir = args[i];
                else if (arg == "--md-dir") optMdDir = args[i];
                else optJsonDir = args[i];
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal)) return Fail($"Unknown option '{arg}'.");
            else paths.Add(arg);
        }

        if (command != "import" && paths.Count > 0)
            return Fail($"Command '{command}' does not accept positional arguments.");

        var repoRoot = LocateRepoRoot();
        var dataDir = optDataDir ?? Path.Combine(repoRoot, "data");
        var mdDir = optMdDir ?? Path.Combine(dataDir, "dialogues_md");
        var jsonDir = optJsonDir ?? Path.Combine(dataDir, "dialogues");

        return command switch
        {
            "import" => RunImport(dataDir, mdDir, jsonDir, paths),
            "export" => RunExport(jsonDir, mdDir),
            "check" => RunCheck(repoRoot, dataDir, mdDir, jsonDir),
            _ => 1
        };
    }

    private static int RunExport(string jsonDir, string mdDir)
    {
        if (!Directory.Exists(jsonDir)) return Fail($"JSON directory not found: {jsonDir}");
        var jsonFiles = Directory.GetFiles(jsonDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        if (jsonFiles.Length == 0) return Fail($"No .json files found in {jsonDir}");

        var errors = new List<string>();
        var graphs = new List<DialogueGraphDef>();
        foreach (var jf in jsonFiles)
        {
            try { graphs.Add(DeserializeDialogue(jf)); }
            catch (Exception ex) when (ex is JsonException or FormatException or IOException)
            {
                errors.Add($"{jf}: Failed to parse dialogue JSON: {ex.Message}");
            }
        }
        if (errors.Count > 0) return FailAll(errors);

        Directory.CreateDirectory(mdDir);
        foreach (var graph in graphs)
            WriteUtf8Lf(Path.Combine(mdDir, $"{graph.Id}.md"), DialogueMarkdown.Format(graph));

        Console.WriteLine($"Exported {graphs.Count} dialogue(s) from {jsonDir} -> {mdDir}");
        return 0;
    }

    private static int RunImport(string dataDir, string mdDir, string jsonDir, List<string> paths)
    {
        var mdFiles = new List<string>();
        if (paths.Count == 0)
        {
            if (Directory.Exists(mdDir))
                mdFiles.AddRange(Directory.GetFiles(mdDir, "*.md").OrderBy(f => f, StringComparer.Ordinal));
        }
        else
        {
            foreach (var raw in paths)
            {
                if (Directory.Exists(raw)) mdFiles.AddRange(Directory.GetFiles(raw, "*.md").OrderBy(f => f, StringComparer.Ordinal));
                else if (File.Exists(raw)) mdFiles.Add(raw);
                else return Fail($"Markdown path not found: {raw}");
            }
        }
        if (mdFiles.Count == 0) return Fail("No Markdown (.md) dialogue files found to import.");

        var errors = new List<string>();
        var mdEntries = ParseMarkdownFiles(mdFiles, errors);
        if (errors.Count == 0 && Directory.Exists(dataDir))
        {
            var repo = LoadRepository(dataDir, jsonDir, errors, out _, skipJsonIds: mdEntries.Keys);
            foreach (var (id, (_, graph)) in mdEntries) repo.Dialogues[id] = graph;
            errors.AddRange(GameDataValidator.Validate(repo));
        }
        if (errors.Count > 0) return FailAll(errors);

        Directory.CreateDirectory(jsonDir);
        foreach (var (_, (_, graph)) in mdEntries)
            WriteUtf8Lf(Path.Combine(jsonDir, $"{graph.Id}.json"), FormatDialogueJson(graph));

        Console.WriteLine($"Imported {mdEntries.Count} Markdown dialogue(s) -> {jsonDir}");
        return 0;
    }

    private static int RunCheck(string repoRoot, string dataDir, string mdDir, string jsonDir)
    {
        var errors = new List<string>();
        var repo = LoadRepository(dataDir, jsonDir, errors, out var jsonEntries);
        var mdFiles = Directory.Exists(mdDir)
            ? Directory.GetFiles(mdDir, "*.md").OrderBy(f => f, StringComparer.Ordinal).ToArray()
            : Array.Empty<string>();
        var mdEntries = ParseMarkdownFiles(mdFiles, errors);

        foreach (var (id, (mf, mdGraph)) in mdEntries)
        {
            if (!jsonEntries.TryGetValue(id, out var jsonEntry))
            {
                errors.Add($"{mf}: Markdown dialogue '{id}' has not been imported into {Path.Combine(jsonDir, $"{id}.json")}.");
                repo.Dialogues.TryAdd(id, mdGraph);
            }
            else if (!string.Equals(FormatDialogueJson(mdGraph, canonical: true), FormatDialogueJson(jsonEntry.Graph, canonical: true), StringComparison.Ordinal))
            {
                errors.Add($"{mf}: Out of sync with {jsonEntry.Path} (run 'import').");
            }
        }
        foreach (var (id, (jf, _)) in jsonEntries)
        {
            if (!mdEntries.ContainsKey(id))
                errors.Add($"{jf}: JSON dialogue '{id}' has no matching Markdown source in {mdDir}.");
        }

        errors.AddRange(GameDataValidator.Validate(repo));
        ValidatePortraitExpressionPacks(repoRoot, repo, errors);
        if (errors.Count > 0) return FailAll(errors);

        Console.WriteLine(
            $"OK: {jsonEntries.Count} JSON dialogue(s), {mdFiles.Length} Markdown script(s), " +
            $"{repo.ScheduledVisits.Count} scheduled event(s), and {repo.Mails.Count} mail(s) verified.");
        return 0;
    }

    private static Dictionary<string, (string Path, DialogueGraphDef Graph)> ParseMarkdownFiles(IEnumerable<string> mdFiles, List<string> errors)
    {
        var entries = new Dictionary<string, (string Path, DialogueGraphDef Graph)>(StringComparer.Ordinal);
        foreach (var mf in mdFiles)
        {
            try
            {
                var graph = DialogueMarkdown.Parse(File.ReadAllText(mf), Path.GetFileNameWithoutExtension(mf));
                if (!entries.TryAdd(graph.Id, (mf, graph)))
                    errors.Add($"{mf}: Duplicate Markdown dialogue id '{graph.Id}'.");
            }
            catch (Exception ex) when (ex is FormatException or IOException)
            {
                errors.Add($"{mf}: {ex.Message}");
            }
        }
        return entries;
    }

    private static GameDataRepository LoadRepository(
        string dataDir,
        string jsonDir,
        List<string> errors,
        out Dictionary<string, (string Path, DialogueGraphDef Graph)> jsonEntries,
        IEnumerable<string>? skipJsonIds = null)
    {
        var repo = new GameDataRepository();
        foreach (var fileName in GameDataRepository.TableFileNames)
        {
            var path = Path.Combine(dataDir, fileName);
            if (File.Exists(path))
            {
                repo.ApplyTableFileContent(fileName, File.ReadAllText(path));
            }
        }
        repo.EnsureRequiredTablesLoaded(dataDir);

        var skipped = skipJsonIds != null
            ? new HashSet<string>(skipJsonIds, StringComparer.Ordinal)
            : null;
        jsonEntries = new Dictionary<string, (string Path, DialogueGraphDef Graph)>(StringComparer.Ordinal);
        if (!Directory.Exists(jsonDir)) return repo;

        foreach (var jf in Directory.GetFiles(jsonDir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            if (skipped != null && skipped.Contains(Path.GetFileNameWithoutExtension(jf)))
                continue;
            try
            {
                var graph = DeserializeDialogue(jf);
                if (!jsonEntries.TryAdd(graph.Id, (jf, graph)))
                    errors.Add($"{jf}: Duplicate JSON dialogue id '{graph.Id}'.");
                else
                    repo.Dialogues[graph.Id] = graph;
            }
            catch (Exception ex) when (ex is JsonException or FormatException or IOException)
            {
                errors.Add($"{jf}: Failed to parse dialogue JSON: {ex.Message}");
            }
        }
        return repo;
    }

    private static DialogueGraphDef DeserializeDialogue(string path)
    {
        var graph = JsonSerializer.Deserialize<DialogueGraphDef>(File.ReadAllText(path), ReadJsonOptions)
            ?? throw new FormatException("Dialogue JSON deserialized to null.");
        return string.IsNullOrWhiteSpace(graph.Id) ? throw new FormatException("Dialogue JSON is missing 'id'.") : graph;
    }

    private static void ValidatePortraitExpressionPacks(string repoRoot, GameDataRepository repo, List<string> errors)
    {
        var charsDir = Path.Combine(repoRoot, "assets", "sprites", "characters");
        if (!Directory.Exists(charsDir)) return;

        var portraitKeys = repo.Customers.Values.Select(c => c.PortraitKey.Trim()).Where(k => k.Length > 0).ToHashSet(StringComparer.Ordinal);
        foreach (var (gid, graph) in repo.Dialogues)
        {
            foreach (var (nid, node) in graph.Nodes)
            {
                var key = node.PortraitKey ?? "";
                if (!portraitKeys.Contains(key)) continue;
                bool hasPack = Directory.Exists(Path.Combine(charsDir, key)) ||
                    DialoguePortraitRules.CanonicalExpressions.Any(e => File.Exists(Path.Combine(charsDir, $"{key}_{e}.png")));
                if (!hasPack) continue;

                var expr = string.IsNullOrWhiteSpace(node.Expression) ? "neutral" : node.Expression;
                bool found = expr == "neutral"
                    ? File.Exists(Path.Combine(charsDir, $"{key}.png")) || File.Exists(Path.Combine(charsDir, $"{key}_neutral.png")) || File.Exists(Path.Combine(charsDir, key, $"{key}_neutral.png"))
                    : File.Exists(Path.Combine(charsDir, $"{key}_{expr}.png")) || File.Exists(Path.Combine(charsDir, key, $"{key}_{expr}.png"));
                if (!found) errors.Add($"{gid}::{nid}: missing portrait expression {key}_{expr}.png.");
            }
        }
    }

    private static string FormatDialogueJson(DialogueGraphDef graph, bool canonical = false)
    {
        static JsonArray ToActions(List<DialogueActionDef> actions) => new(actions.Select(a =>
            (JsonNode)new JsonObject { ["type"] = a.Type.ToString(), ["target"] = a.Target, ["amount"] = a.Amount }).ToArray());
        static JsonObject ToBranch(DialogueBranchDef b)
        {
            var o = new JsonObject();
            if (!string.IsNullOrEmpty(b.Condition)) o["condition"] = b.Condition;
            o["nextNodeId"] = b.NextNodeId;
            return o;
        }

        var nodesObj = new JsonObject();
        foreach (var (key, n) in canonical ? graph.Nodes.OrderBy(kv => kv.Key, StringComparer.Ordinal) : graph.Nodes.AsEnumerable())
        {
            var o = new JsonObject { ["id"] = n.Id, ["speaker"] = n.Speaker, ["portraitKey"] = n.PortraitKey, ["expression"] = n.Expression, ["text"] = n.Text };
            if (n.OnEnterActions.Count > 0) o["onEnterActions"] = ToActions(n.OnEnterActions);
            if (n.Choices.Count > 0)
            {
                o["choices"] = new JsonArray(n.Choices.Select(ch =>
                {
                    var co = new JsonObject { ["text"] = ch.Text };
                    if (!string.IsNullOrEmpty(ch.RequireItemId)) co["requireItemId"] = ch.RequireItemId;
                    if (ch.RequireMinCash.HasValue) co["requireMinCash"] = ch.RequireMinCash.Value;
                    if (!string.IsNullOrEmpty(ch.NextNodeId)) co["nextNodeId"] = ch.NextNodeId;
                    if (ch.Actions.Count > 0) co["actions"] = ToActions(ch.Actions);
                    return (JsonNode)co;
                }).ToArray());
            }
            if (n.Branches.Count > 0) o["branches"] = new JsonArray(n.Branches.Select(b => (JsonNode)ToBranch(b)).ToArray());
            if (!string.IsNullOrEmpty(n.NextNodeId)) o["nextNodeId"] = n.NextNodeId;
            nodesObj[key] = o;
        }

        var root = new JsonObject { ["id"] = graph.Id, ["entryNodeId"] = graph.EntryNodeId, ["nodes"] = nodesObj };

        var json = root.ToJsonString(WriteJsonOptions).Replace("\r\n", "\n", StringComparison.Ordinal);
        json = ActionRegex.Replace(json, "{ \"type\": $1, \"target\": $2, \"amount\": $3 }");
        return json + "\n";
    }

    private static void WriteUtf8Lf(string path, string content) =>
        File.WriteAllText(path, content.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal), Utf8NoBom);

    private static string LocateRepoRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "data", "items.json"))) return dir.FullName;
        return Directory.GetCurrentDirectory();
    }

    private static int Fail(string message) { Console.Error.WriteLine($"[ERROR] {message}"); return 1; }
    private static int FailAll(IEnumerable<string> errors) { foreach (var e in errors) Console.Error.WriteLine($"[ERROR] {e}"); return 1; }
}
