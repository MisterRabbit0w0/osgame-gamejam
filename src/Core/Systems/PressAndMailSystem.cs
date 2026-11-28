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

    public DailyPaperDef GetTodayPaper(GameState state, GameDataRepository data) =>
        new() { Day = Math.Max(1, state.Day) };

    public DailyPaperDef ReadTodayPaper(GameState state, GameDataRepository data) =>
        new() { Day = Math.Max(1, state.Day) };

    public List<MailDef> GetAvailableMails(GameState state, GameDataRepository data) =>
        new();

    public int GetMailDisplayDay(GameState state, MailDef mail) =>
        _story.GetMailDisplayDay(mail, state);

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
        if (data.GetMail(mailId) is null)
        {
            return new ActionResult(false, "未找到该信件。", ActionErrorCode.MailNotFound);
        }
        return new ActionResult(false, "信箱功能已停用。", ActionErrorCode.MailNotArrived);
    }
}
