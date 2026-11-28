using System.Text.Json;
using Shopkeeper.Core.Systems;

namespace Shopkeeper.Core.Models;

public sealed class GameDataRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public GameConfig Config { get; set; } = new();
    public Dictionary<string, ItemDef> Items { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, CommissionRecipeDef> Commissions { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<int, DailyPaperDef> Papers { get; set; } = new();
    public Dictionary<string, MailDef> Mails { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, CustomerDef> Customers { get; set; } = new(StringComparer.Ordinal);
    public List<ScheduledStoryVisitDef> ScheduledVisits { get; set; } = new();
    public Dictionary<string, DialogueGraphDef> Dialogues { get; set; } = new(StringComparer.Ordinal);
    public EndingsDef Endings { get; set; } = new();
    public NarrativeTextsDef NarrativeTexts { get; set; } = new();
    public StoryRulesDef StoryRules { get; set; } = new();

    private bool _endingsLoaded;
    private bool _narrativeTextsLoaded;
    private bool _storyRulesLoaded;

    public ItemDef? GetItem(string itemId) => Items.TryGetValue(itemId, out var item) ? item : null;
    public CommissionRecipeDef? GetCommission(string id) => Commissions.TryGetValue(id, out var c) ? c : null;
    public CustomerDef? GetCustomer(string id) => Customers.TryGetValue(id, out var c) ? c : null;
    public DialogueGraphDef? GetDialogue(string id) => Dialogues.TryGetValue(id, out var d) ? d : null;

    public ScheduledStoryVisitDef? GetScheduledVisit(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return ScheduledVisits.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.Ordinal));
    }

    public MailDef? GetMail(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return Mails.TryGetValue(id, out var mail) ? mail : null;
    }

    public DailyPaperDef GetPaperForDay(int day)
    {
        if (Papers.TryGetValue(day, out var paper))
        {
            return paper;
        }
        return new DailyPaperDef
        {
            Day = day,
            Headline = NarrativeTexts.FallbackPaperHeadlineTemplate.Replace("{day}", day.ToString(), StringComparison.Ordinal),
            SubHeadline = NarrativeTexts.FallbackPaperSubHeadline,
            Body = NarrativeTexts.FallbackPaperBody,
            TopicTags = new List<string> { "town_routine" }
        };
    }

    public static GameDataRepository LoadFromDirectory(string dataDir)
    {
        if (string.IsNullOrWhiteSpace(dataDir) || !Directory.Exists(dataDir))
        {
            throw new DirectoryNotFoundException($"Game data directory not found: '{dataDir}'.");
        }

        var repo = new GameDataRepository();
        repo.ApplyDirectoryOverlay(dataDir);
        repo.EnsureRequiredTablesLoaded(dataDir);
        return repo;
    }

    public void EnsureRequiredTablesLoaded(string sourceDescription)
    {
        var missing = new List<string>();
        if (!_storyRulesLoaded) missing.Add("story_rules.json");
        if (!_endingsLoaded) missing.Add("endings.json");
        if (!_narrativeTextsLoaded) missing.Add("narrative_texts.json");

        if (missing.Count > 0)
        {
            throw new FileNotFoundException(
                $"Required game data file(s) missing in '{sourceDescription}': {string.Join(", ", missing)}.");
        }
    }

    public void ApplyDirectoryOverlay(string dataDir)
    {
        if (!Directory.Exists(dataDir)) return;

        foreach (var fileName in TableFileNames)
        {
            var path = Path.Combine(dataDir, fileName);
            if (File.Exists(path))
            {
                ApplyTableFileContent(fileName, File.ReadAllText(path));
            }
        }

        var dialoguesDir = Path.Combine(dataDir, "dialogues");
        if (Directory.Exists(dialoguesDir))
        {
            foreach (var file in Directory.GetFiles(dialoguesDir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                ApplyDialogueJson(File.ReadAllText(file));
            }
            foreach (var file in Directory.GetFiles(dialoguesDir, "*.md").OrderBy(f => f, StringComparer.Ordinal))
            {
                ApplyDialogueMarkdown(File.ReadAllText(file), Path.GetFileNameWithoutExtension(file));
            }
        }
    }

    public static IReadOnlyList<string> TableFileNames { get; } = new[]
    {
        "config.json",
        "items.json",
        "commissions.json",
        "papers.json",
        "mails.json",
        "customers.json",
        "schedule.json",
        "endings.json",
        "narrative_texts.json",
        "story_rules.json"
    };

    public void ApplyTableFileContent(string fileName, string json)
    {
        switch (fileName.ToLowerInvariant())
        {
            case "config.json":
                var cfg = JsonSerializer.Deserialize<GameConfig>(json, JsonOptions);
                if (cfg is not null) Config = cfg;
                break;

            case "items.json":
                foreach (var item in JsonSerializer.Deserialize<List<ItemDef>>(json, JsonOptions) ?? new())
                {
                    if (!string.IsNullOrWhiteSpace(item.Id)) Items[item.Id] = item;
                }
                break;

            case "commissions.json":
                foreach (var comm in JsonSerializer.Deserialize<List<CommissionRecipeDef>>(json, JsonOptions) ?? new())
                {
                    if (!string.IsNullOrWhiteSpace(comm.Id)) Commissions[comm.Id] = comm;
                }
                break;

            case "papers.json":
                foreach (var paper in JsonSerializer.Deserialize<List<DailyPaperDef>>(json, JsonOptions) ?? new())
                {
                    if (paper.Day > 0) Papers[paper.Day] = paper;
                }
                break;

            case "mails.json":
                foreach (var mail in JsonSerializer.Deserialize<List<MailDef>>(json, JsonOptions) ?? new())
                {
                    if (!string.IsNullOrWhiteSpace(mail.Id)) Mails[mail.Id] = mail;
                }
                break;

            case "customers.json":
                foreach (var customer in JsonSerializer.Deserialize<List<CustomerDef>>(json, JsonOptions) ?? new())
                {
                    if (!string.IsNullOrWhiteSpace(customer.Id)) Customers[customer.Id] = customer;
                }
                break;

            case "schedule.json":
                var incoming = JsonSerializer.Deserialize<List<ScheduledStoryVisitDef>>(json, JsonOptions) ?? new();
                if (ScheduledVisits.Count == 0)
                {
                    ScheduledVisits = incoming;
                }
                else
                {
                    var indexById = new Dictionary<string, int>(StringComparer.Ordinal);
                    for (int i = 0; i < ScheduledVisits.Count; i++)
                    {
                        indexById[ScheduledVisits[i].Id] = i;
                    }
                    foreach (var evt in incoming)
                    {
                        if (string.IsNullOrWhiteSpace(evt.Id)) continue;
                        if (indexById.TryGetValue(evt.Id, out int existingIdx))
                        {
                            ScheduledVisits[existingIdx] = evt;
                        }
                        else
                        {
                            indexById[evt.Id] = ScheduledVisits.Count;
                            ScheduledVisits.Add(evt);
                        }
                    }
                }
                break;

            case "endings.json":
                var endings = JsonSerializer.Deserialize<EndingsDef>(json, JsonOptions);
                if (endings is not null)
                {
                    Endings = endings;
                    _endingsLoaded = true;
                }
                break;

            case "narrative_texts.json":
                var texts = JsonSerializer.Deserialize<NarrativeTextsDef>(json, JsonOptions);
                if (texts is not null)
                {
                    NarrativeTexts = texts;
                    _narrativeTextsLoaded = true;
                }
                break;

            case "story_rules.json":
                ApplyStoryRulesJson(json);
                break;
        }
    }

    private void ApplyStoryRulesJson(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return;

        bool hasArcs = TryGetPropertyIgnoreCase(root, "arcs", out var arcsElem);
        bool hasDirectives = TryGetPropertyIgnoreCase(root, "itemDirectives", out var dirElem);
        bool hasFlagCounterMilestones = TryGetPropertyIgnoreCase(root, "flagCounterMilestones", out var fcmElem);
        bool hasPerspective = TryGetPropertyIgnoreCase(root, "perspectiveMilestones", out var pmElem);

        if (!_storyRulesLoaded)
        {
            _storyRulesLoaded = true;
            if (hasArcs)
                StoryRules.Arcs = JsonSerializer.Deserialize<List<StoryArcDef>>(arcsElem.GetRawText(), JsonOptions) ?? new();
            if (hasDirectives)
                StoryRules.ItemDirectives = JsonSerializer.Deserialize<List<StoryItemDirectiveDef>>(dirElem.GetRawText(), JsonOptions) ?? new();
            if (hasFlagCounterMilestones)
                StoryRules.FlagCounterMilestones = JsonSerializer.Deserialize<List<FlagCounterMilestoneDef>>(fcmElem.GetRawText(), JsonOptions) ?? new();
            if (hasPerspective)
                StoryRules.PerspectiveMilestones = JsonSerializer.Deserialize<List<PerspectiveMilestoneDef>>(pmElem.GetRawText(), JsonOptions) ?? new();
            return;
        }

        // Additive overlay merge by ID so expansion/mod overlays only need to declare new or modified rules.
        if (hasArcs)
        {
            var incoming = JsonSerializer.Deserialize<List<StoryArcDef>>(arcsElem.GetRawText(), JsonOptions) ?? new();
            MergeById(StoryRules.Arcs, incoming, a => a.Id);
        }
        if (hasDirectives)
        {
            var incoming = JsonSerializer.Deserialize<List<StoryItemDirectiveDef>>(dirElem.GetRawText(), JsonOptions) ?? new();
            MergeById(StoryRules.ItemDirectives, incoming, d => d.Id);
        }
        if (hasFlagCounterMilestones)
        {
            var incoming = JsonSerializer.Deserialize<List<FlagCounterMilestoneDef>>(fcmElem.GetRawText(), JsonOptions) ?? new();
            MergeById(StoryRules.FlagCounterMilestones, incoming, m => m.GrantFlag);
        }
        if (hasPerspective)
        {
            var incoming = JsonSerializer.Deserialize<List<PerspectiveMilestoneDef>>(pmElem.GetRawText(), JsonOptions) ?? new();
            foreach (var pm in incoming)
            {
                int existingIdx = StoryRules.PerspectiveMilestones.FindIndex(p => p.TargetPerspective == pm.TargetPerspective);
                if (existingIdx >= 0) StoryRules.PerspectiveMilestones[existingIdx] = pm;
                else StoryRules.PerspectiveMilestones.Add(pm);
            }
        }
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static void MergeById<T>(List<T> target, List<T> incoming, Func<T, string> getId)
    {
        var indexById = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < target.Count; i++)
        {
            var id = getId(target[i]);
            if (!string.IsNullOrWhiteSpace(id)) indexById[id] = i;
        }
        foreach (var item in incoming)
        {
            var id = getId(item);
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (indexById.TryGetValue(id, out int existingIdx))
            {
                target[existingIdx] = item;
            }
            else
            {
                indexById[id] = target.Count;
                target.Add(item);
            }
        }
    }

    public void ApplyDialogueJson(string json)
    {
        var graph = JsonSerializer.Deserialize<DialogueGraphDef>(json, JsonOptions);
        if (graph is not null && !string.IsNullOrWhiteSpace(graph.Id))
        {
            Dialogues[graph.Id] = graph;
        }
    }

    public void ApplyDialogueMarkdown(string markdown, string? fallbackId = null)
    {
        var graph = DialogueMarkdown.Parse(markdown, fallbackId);
        if (!string.IsNullOrWhiteSpace(graph.Id))
        {
            Dialogues[graph.Id] = graph;
        }
    }
}
