using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class PressAndMailSystem
{
    private readonly EconomySystem _economy;

    public PressAndMailSystem(EconomySystem economy)
    {
        _economy = economy;
    }

    public DailyPaperDef GetTodayPaper(GameState state, GameDataRepository data)
    {
        return data.GetPaperForDay(state.Day);
    }

    public DailyPaperDef ReadTodayPaper(GameState state, GameDataRepository data)
    {
        var paper = data.GetPaperForDay(state.Day);
        state.Story.ReadPaperDays.Add(state.Day);
        foreach (var tag in paper.TopicTags)
        {
            state.Story.TodayTopics.Add(tag);
        }
        return paper;
    }

    public List<MailDef> GetAvailableMails(GameState state, GameDataRepository data)
    {
        return data.Mails.Values
            .Where(m => m.Day <= state.Day && m.RequiredFlags.All(f => state.Story.HasFlag(f)))
            .OrderByDescending(m => m.Day)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .ToList();
    }

    public ActionResult ReadMail(GameState state, GameDataRepository data, string mailId, bool claimAttachment = true)
    {
        if (!data.Mails.TryGetValue(mailId, out var mail))
        {
            return new ActionResult(false, "未找到该信件。");
        }
        if (mail.Day > state.Day || !mail.RequiredFlags.All(f => state.Story.HasFlag(f)))
        {
            return new ActionResult(false, "该信件尚未送达。");
        }

        state.Story.ReadMailIds.Add(mailId);

        if (claimAttachment && !string.IsNullOrWhiteSpace(mail.AttachedItemId) &&
            !state.Story.ClaimedMailAttachments.Contains(mailId))
        {
            _economy.AddItem(state, mail.AttachedItemId, Math.Max(1, mail.AttachedQuantity));
            state.Story.ClaimedMailAttachments.Add(mailId);
            var itemName = data.GetItem(mail.AttachedItemId)?.Name ?? mail.AttachedItemId;
            return new ActionResult(true, $"已阅信件，并收下随信附带的「{itemName}」。");
        }

        return new ActionResult(true, $"已阅「{mail.Title}」。");
    }
}
