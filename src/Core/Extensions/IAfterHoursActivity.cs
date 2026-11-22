using Shopkeeper.Core.Models;
using Shopkeeper.Core.State;

namespace Shopkeeper.Core.Extensions;

/// <summary>
/// Extension hook invoked between ClosingSettlement and next-day transition.
/// Reserved for the deferred old warehouse search and SideQuest 6 delivery flow.
/// </summary>
public interface IAfterHoursActivity
{
    string Id { get; }
    string DisplayName { get; }
    bool ShouldTrigger(GameState state, GameDataRepository data);
    void Execute(GameState state, GameDataRepository data);
}
