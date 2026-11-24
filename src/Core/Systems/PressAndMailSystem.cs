using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Systems;

public sealed class PressAndMailSystem
{
    private readonly EconomySystem _economy;
    private readonly StoryProcessor _story;

    public PressAndMailSystem(EconomySystem economy, StoryProcessor? story = null)
    {
        _economy = economy;
        _story = story ?? new StoryProcessor(economy);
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
        return _story.GetAvailableMails(state, data);
    }

    public int GetMailDisplayDay(GameState state, MailDef mail)
    {
        return _story.GetMailDisplayDay(mail, state);
    }

    public ActionResult ReadMail(
        GameState state,
        GameDataRepository data,
        string mailId,
        bool claimAttachment = true,
        List<string>? notifications = null)
    {
        var mail = data.GetMail(mailId);
        if (mail is null)
        {
            return new ActionResult(false, "未找到该信件。");
        }
        if (!_story.IsMailAvailable(mail, state, data))
        {
            return new ActionResult(false, "该信件尚未送达。");
        }

        _story.OnMailRead(mail, state, data, notifications ?? new List<string>());

        if (claimAttachment && !string.IsNullOrWhiteSpace(mail.AttachedItemId) &&
            !state.Story.ClaimedMailAttachments.Contains(mail.Id))
        {
            _economy.AddItem(state, mail.AttachedItemId, Math.Max(1, mail.AttachedQuantity));
            state.Story.ClaimedMailAttachments.Add(mail.Id);
            var itemName = data.GetItem(mail.AttachedItemId)?.Name ?? mail.AttachedItemId;
            return new ActionResult(true, $"已阅信件，并收下随信附带的「{itemName}」。");
        }

        return new ActionResult(true, $"已阅「{mail.Title}」。");
    }
}
