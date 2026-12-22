using GameServer.Core.Protocol.Instance;

namespace Forge.Server.Tests;

/// <summary>A bag and orbs without a server. A commit keeps the promise of <see cref="IForgeWorld.Commit"/>: item and orb
/// change together, and only when the item is still the expected one.</summary>
sealed class FakeForgeWorld : IForgeWorld
{
    public readonly Dictionary<uint, Item> Bag = [];
    public readonly Dictionary<ForgeCurrency, int> Orbs = Enum.GetValues<ForgeCurrency>().ToDictionary(c => c, _ => 10);

    /// <summary>When set, the first commit waits for it.</summary>
    public TaskCompletionSource? Gate;
    /// <summary>Runs when a commit starts.</summary>
    public Action? OnCommit;
    public int Commits;
    public string? ItemAnswer;
    public Func<ForgeCurrency, string?> OrbAnswer = _ => null;

    public bool BenchActive { get; set; } = true;
    public Item? Find(uint itemId) => Bag.GetValueOrDefault(itemId);
    public int Count(ForgeCurrency currency) => Orbs[currency];
    public string? ItemRefusal(Item item) => ItemAnswer;
    public string? OrbRefusal(Item item, ForgeCurrency currency) => OrbAnswer(currency);

    public async Task<PayOutcome> Commit(uint itemId, Item expected, Item result, ForgeCurrency currency)
    {
        Commits++;
        OnCommit?.Invoke();
        if (Gate is not null && Commits == 1) await Gate.Task;
        if (Orbs[currency] == 0) return PayOutcome.NotEnough;
        if (!ReferenceEquals(Find(itemId), expected)) return PayOutcome.ItemChanged;
        Orbs[currency]--;
        Bag[itemId] = result;
        return PayOutcome.Done;
    }
}
