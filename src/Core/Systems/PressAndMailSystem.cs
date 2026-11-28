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
        bool claimAttachment = true) =>
        ReadMail(state, data, mailId, claimAttachment, out _);

    public ActionResult ReadMail(
        GameState state,
        GameDataRepository data,
        string mailId,
        bool claimAttachment,
        out ItemPlacementLocation attachmentLocation)
    {
        attachmentLocation = ItemPlacementLocation.None;
        var mail = data.GetMail(mailId);
        if (mail is null)
        {
            return new ActionResult(false, "未找到该信件。", ActionErrorCode.MailNotFound);
        }
        if (!_story.IsMailAvailable(mail, state, data))
        {
            return new ActionResult(false, "该信件尚未送达。", ActionErrorCode.MailNotArrived);
        }

        _story.OnMailRead(mail, state);

        if (claimAttachment && !string.IsNullOrWhiteSpace(mail.AttachedItemId) &&
            !state.Story.ClaimedMailAttachments.Contains(mail.Id))
        {
            int qty = Math.Max(1, mail.AttachedQuantity);
            int toCounter = 0;
            int toPending = 0;
            int toMemorial = 0;
            for (int k = 0; k < qty; k++)
            {
                var loc = _economy.AddItemWithFallback(state, data, mail.AttachedItemId, allowPendingOverflow: true);
                if (loc == ItemPlacementLocation.Counter) toCounter++;
                else if (loc == ItemPlacementLocation.PendingDelivery) toPending++;
                else if (loc == ItemPlacementLocation.MemorialVault) toMemorial++;
            }

            state.Story.ClaimedMailAttachments.Add(mail.Id);
            var itemName = data.GetItem(mail.AttachedItemId)?.Name ?? mail.AttachedItemId;
            if (toMemorial > 0)
            {
                attachmentLocation = ItemPlacementLocation.MemorialVault;
                return new ActionResult(true, $"已阅信件，附带的「{itemName}」已收入留念库。");
            }
            if (toPending > 0)
            {
                attachmentLocation = ItemPlacementLocation.PendingDelivery;
                return new ActionResult(true, $"已阅信件，附带的「{itemName}」因仓库已满暂存待收。");
            }
            if (toCounter > 0)
            {
                attachmentLocation = ItemPlacementLocation.Counter;
                return new ActionResult(true, $"已阅信件，附带的「{itemName}」已放到柜台。");
            }
            attachmentLocation = ItemPlacementLocation.Warehouse;
            return new ActionResult(true, $"已阅信件，已收下附带的「{itemName}」。");
        }

        return new ActionResult(true, $"已阅「{mail.Title}」。");
    }
}
