using System.Text.Json;

namespace Shopkeeper.Core.Models;

public sealed class GameDataRepository
{
    public GameConfig Config { get; set; } = new();
    public Dictionary<string, ItemDef> Items { get; set; } = new();
    public Dictionary<string, CommissionRecipeDef> Commissions { get; set; } = new();
    public Dictionary<int, DailyPaperDef> Papers { get; set; } = new();
    public Dictionary<string, MailDef> Mails { get; set; } = new();
    public Dictionary<string, CustomerDef> Customers { get; set; } = new();
    public List<ScheduledStoryVisitDef> ScheduledVisits { get; set; } = new();
    public Dictionary<string, DialogueGraphDef> Dialogues { get; set; } = new();

    public ItemDef? GetItem(string itemId) => Items.TryGetValue(itemId, out var item) ? item : null;
    public CommissionRecipeDef? GetCommission(string id) => Commissions.TryGetValue(id, out var c) ? c : null;
    public CustomerDef? GetCustomer(string id) => Customers.TryGetValue(id, out var c) ? c : null;
    public DialogueGraphDef? GetDialogue(string id) => Dialogues.TryGetValue(id, out var d) ? d : null;

    public DailyPaperDef GetPaperForDay(int day)
    {
        if (Papers.TryGetValue(day, out var paper))
        {
            return paper;
        }
        return new DailyPaperDef
        {
            Day = day,
            Headline = $"青山镇报 · 第 {day} 日",
            SubHeadline = "集市如常，秋意渐浓",
            Body = "镇上各条巷子照常开市，供销社与个体小铺往来平稳，街坊们忙着置办入秋用的杂货。",
            TopicTags = new List<string> { "town_routine" }
        };
    }

    public static GameDataRepository LoadFromDirectory(string dataDir)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        var repo = new GameDataRepository();

        var configPath = Path.Combine(dataDir, "config.json");
        if (File.Exists(configPath))
        {
            repo.Config = DeserializeFile<GameConfig>(configPath, options) ?? new GameConfig();
        }

        var itemsPath = Path.Combine(dataDir, "items.json");
        if (File.Exists(itemsPath))
        {
            var list = DeserializeFile<List<ItemDef>>(itemsPath, options) ?? new();
            repo.Items = list.ToDictionary(x => x.Id, StringComparer.Ordinal);
        }

        var commPath = Path.Combine(dataDir, "commissions.json");
        if (File.Exists(commPath))
        {
            var list = DeserializeFile<List<CommissionRecipeDef>>(commPath, options) ?? new();
            repo.Commissions = list.ToDictionary(x => x.Id, StringComparer.Ordinal);
        }

        var papersPath = Path.Combine(dataDir, "papers.json");
        if (File.Exists(papersPath))
        {
            var list = DeserializeFile<List<DailyPaperDef>>(papersPath, options) ?? new();
            repo.Papers = list.ToDictionary(x => x.Day);
        }

        var mailsPath = Path.Combine(dataDir, "mails.json");
        if (File.Exists(mailsPath))
        {
            var list = DeserializeFile<List<MailDef>>(mailsPath, options) ?? new();
            repo.Mails = list.ToDictionary(x => x.Id, StringComparer.Ordinal);
        }

        var customersPath = Path.Combine(dataDir, "customers.json");
        if (File.Exists(customersPath))
        {
            var list = DeserializeFile<List<CustomerDef>>(customersPath, options) ?? new();
            repo.Customers = list.ToDictionary(x => x.Id, StringComparer.Ordinal);
        }

        var schedulePath = Path.Combine(dataDir, "schedule.json");
        if (File.Exists(schedulePath))
        {
            repo.ScheduledVisits = DeserializeFile<List<ScheduledStoryVisitDef>>(schedulePath, options) ?? new();
        }

        var dialoguesDir = Path.Combine(dataDir, "dialogues");
        if (Directory.Exists(dialoguesDir))
        {
            foreach (var file in Directory.GetFiles(dialoguesDir, "*.json"))
            {
                var graph = DeserializeFile<DialogueGraphDef>(file, options);
                if (graph is not null && !string.IsNullOrWhiteSpace(graph.Id))
                {
                    repo.Dialogues[graph.Id] = graph;
                }
            }
        }

        return repo;
    }

    private static T? DeserializeFile<T>(string path, JsonSerializerOptions options)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json, options);
    }
}
