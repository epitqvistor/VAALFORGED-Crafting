using Vaalytics.Mods.Forge.Client;

namespace Vaalytics.Mods.Forge.Tests;

public class ForgeFlowTests
{
    const long Session = 7;
    const uint ItemId = 42;
    const string Refused = "Refused by the server.";

    static readonly ForgeCurrency[] Adding =
        [ForgeCurrency.Transmutation, ForgeCurrency.Augmentation, ForgeCurrency.Regal, ForgeCurrency.Exalted];

    /// <summary>An item of six fields, the first <paramref name="filled"/> of them filled, on which exactly the
    /// <paramref name="usable"/> currencies are usable: adding ones on empty fields, the others on filled ones.</summary>
    static ItemState Item(ForgeCurrency[] usable, int filled = 1, long revision = 1, uint id = ItemId, int count = 5,
        bool corrupted = false, string? refusal = null, int fields = 6)
    {
        var views = Enumerable.Range(0, fields)
            .Select(i => new FieldView(i, i >= fields / 2, i < filled, false, "", 0, 0, [], "")).ToList();
        var currencies = Enum.GetValues<ForgeCurrency>().Select(c => new CurrencyView(c, count,
            c == ForgeCurrency.Vaal
                ? [usable.Contains(c) ? null : Refused]
                : [.. views.Select(f => usable.Contains(c) && f.Filled != Adding.Contains(c) ? null : Refused)])).ToList();
        return new(id, revision, 2, corrupted, "Title", "Base", views, currencies, refusal);
    }

    static readonly ForgeCurrency[] Rare =
        [ForgeCurrency.Exalted, ForgeCurrency.Chaos, ForgeCurrency.Conflict, ForgeCurrency.Divine, ForgeCurrency.Vaal];

    sealed class Clock : TimeProvider
    {
        long _now = 1_000;
        public override long TimestampFrequency => 1_000;
        public override long GetTimestamp() => _now;
        public void Pass(int milliseconds) => _now += milliseconds;
    }

    static ForgeFlow Flow(ItemState? item = null, TimeProvider? time = null)
    {
        var flow = new ForgeFlow(time);
        flow.Opened(new(Session));
        if (item is not null) flow.Received(new StateMessage(Session, item));
        return flow;
    }

    static ForgeResult Result(ForgeRequest request, ItemState? state, bool done = true, string message = "Done.") =>
        new(request.Session, request.Request, done, message, state);

    [Theory]
    [InlineData(ForgeCurrency.Transmutation)]
    [InlineData(ForgeCurrency.Augmentation)]
    [InlineData(ForgeCurrency.Regal)]
    [InlineData(ForgeCurrency.Exalted)]
    public void SelectField_PicksUsualCurrency(ForgeCurrency usable)
    {
        var flow = Flow(Item([usable, ForgeCurrency.Vaal]));
        flow.ClickField(3);
        Assert.Equal(usable, flow.Currency);
    }

    [Theory]
    [InlineData(ForgeCurrency.Alteration)]
    [InlineData(ForgeCurrency.Chaos)]
    public void SelectField_PicksUsualCurrencyOfAFilledField(ForgeCurrency usable)
    {
        var flow = Flow(Item([ForgeCurrency.Conflict, usable]));
        flow.ClickField(0);
        Assert.Equal(usable, flow.Currency);
    }

    [Fact]
    public void SelectField_PicksNothingWithoutAnOrb()
    {
        var flow = Flow(Item(Rare, count: 0));
        flow.ClickField(0);
        Assert.Null(flow.Currency);
        Assert.False(flow.CanForge);
    }

    static ItemState AllowedByRule(ForgeCurrency[] allowed, ForgeCurrency outOfStock, int filled) => Without(Item(allowed, filled), outOfStock);

    /// <summary>The usual orb that is out of stock is not replaced by a dearer one the server would also take.</summary>
    [Theory]
    [InlineData(ForgeCurrency.Augmentation, ForgeCurrency.Regal, 3)]
    [InlineData(ForgeCurrency.Transmutation, ForgeCurrency.Exalted, 3)]
    [InlineData(ForgeCurrency.Alteration, ForgeCurrency.Chaos, 0)]
    public void SelectField_UsualCurrencyOutOfStock_PicksNoOther(ForgeCurrency usual, ForgeCurrency next, int field)
    {
        var flow = Flow(AllowedByRule([usual, next], usual, filled: 1));
        flow.ClickField(field);
        Assert.Equal(field, flow.Field);
        Assert.Null(flow.Currency);
        Assert.False(flow.CanForge);
        Assert.Equal("You have none left.", flow.Hint);
    }

    [Fact]
    public void SelectField_AugmentationRefusedByRule_PicksRegal()
    {
        // Also when there is none of it: the rule comes first.
        var flow = Flow(Without(Item([ForgeCurrency.Regal]), ForgeCurrency.Augmentation));
        flow.ClickField(3);
        Assert.Equal(ForgeCurrency.Regal, flow.Currency);
    }

    [Fact]
    public void SelectField_AsksForThePool()
    {
        var flow = Flow(Item(Rare, revision: 3));
        Assert.Equal(new PoolRequest(Session, 3, 2, 0), flow.ClickField(2));
        Assert.Equal(2, flow.Field);
        Assert.Null(flow.ClickField(6));
        Assert.Null(flow.ClickField(-1));
        Assert.Equal(2, flow.Field);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "This item cannot be forged.")]
    public void SelectField_OfAFinishedItemDoesNothing(bool corrupted, string? refusal)
    {
        var flow = Flow(Item(Rare, corrupted: corrupted, refusal: refusal ?? "Corrupted."));
        Assert.Null(flow.ClickField(0));
        Assert.Null(flow.Field);
    }

    [Fact]
    public void SelectField_KeepsUsableCurrency()
    {
        var flow = Flow(Item(Rare, filled: 2));
        flow.ClickField(0);
        flow.ClickCurrency(ForgeCurrency.Divine);
        flow.ClickField(1);
        Assert.Equal(ForgeCurrency.Divine, flow.Currency);
        flow.ClickField(2);
        Assert.Equal(ForgeCurrency.Exalted, flow.Currency);
    }

    [Fact]
    public void SelectField_ReplacesVaalOrb()
    {
        var flow = Flow(Item(Rare));
        flow.ClickCurrency(ForgeCurrency.Vaal);
        flow.ClickField(0);
        Assert.Equal(ForgeCurrency.Chaos, flow.Currency);
    }

    [Fact]
    public void UnusableCurrency_LeavesNoneSelected_AndSaysWhy()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        flow.ClickCurrency(ForgeCurrency.Alteration);
        Assert.Null(flow.Currency);
        Assert.Null(flow.Forge());
        Assert.Equal(Refused, flow.Hint);
    }

    [Fact]
    public void EmptyStockCurrency_LeavesNoneSelected()
    {
        var flow = Flow(Without(Item(Rare), ForgeCurrency.Divine));
        flow.ClickField(0);
        flow.ClickCurrency(ForgeCurrency.Divine);
        Assert.Null(flow.Currency);
        Assert.Null(flow.Forge());
        Assert.Equal("You have none left.", flow.Hint);
    }

    [Fact]
    public void CurrencyClick_ExplainsWhatIsMissing()
    {
        var flow = Flow();
        flow.ClickCurrency(ForgeCurrency.Chaos);
        Assert.Equal("Put an item on the altar first.", flow.Hint);

        flow.Received(new StateMessage(Session, Item(Rare)));
        flow.ClickCurrency(ForgeCurrency.Chaos);
        Assert.Equal("Select a prefix or suffix field.", flow.Hint);
        Assert.Null(flow.Currency);

        flow.Received(new StateMessage(Session, Item(Rare, count: 0, revision: 2)));
        flow.ClickField(0);
        flow.ClickCurrency(ForgeCurrency.Chaos);
        Assert.Equal("You have none left.", flow.Hint);

        flow.Received(new StateMessage(Session, Item(Rare, revision: 3, refusal: "Uniques cannot be forged.")));
        flow.ClickCurrency(ForgeCurrency.Vaal);
        Assert.Equal("Uniques cannot be forged.", flow.Hint);
        Assert.Null(flow.Currency);
    }

    [Fact]
    public void Forge_NeedsFieldCurrencyAndCount()
    {
        var flow = Flow(Item(Rare, revision: 4));
        Assert.False(flow.CanForge);
        Assert.Null(flow.Forge());
        flow.ClickField(0);
        Assert.True(flow.CanForge);
        Assert.Equal(new ForgeRequest(Session, 1, ItemId, 4, 0, ForgeCurrency.Chaos), flow.Forge());

        var broke = Flow(Item(Rare, count: 0));
        broke.ClickField(0);
        broke.ClickCurrency(ForgeCurrency.Chaos);
        Assert.False(broke.CanForge);
        Assert.Null(broke.Forge());
    }

    [Fact]
    public void Forge_NamesTheSelectedItemAndField()
    {
        var flow = Flow(Item(Rare, filled: 6, revision: 4));
        flow.ClickField(3);
        Assert.Equal(new ForgeRequest(Session, 1, ItemId, 4, 3, ForgeCurrency.Chaos), flow.Forge());
    }

    [Fact]
    public void Forge_NamesTheNewItemAfterAChange()
    {
        var flow = Flow(Item(Rare, filled: 6, revision: 4));
        flow.ClickField(3);
        flow.Received(Result(flow.Forge()!, Item(Rare, filled: 6, revision: 5)));
        flow.ClickItem(43);
        flow.Received(new StateMessage(Session, Item(Rare, filled: 6, revision: 6, id: 43)));
        flow.ClickField(4);
        Assert.Equal(new ForgeRequest(Session, 2, 43, 6, 4, ForgeCurrency.Chaos), flow.Forge());
    }

    [Theory]
    [InlineData(43u)]
    [InlineData(0u)]
    public void Forge_SendsNothingUntilTheClickedItemIsAnswered(uint clicked)
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        if (clicked == 0) flow.ClickAltar();
        else flow.ClickItem(clicked);
        Assert.False(flow.CanForge);
        Assert.Null(flow.Forge());

        // The answer to an earlier click, still of the item the player left.
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2)));
        Assert.Null(flow.Forge());

        flow.Received(new StateMessage(Session, clicked == 0 ? null : Item(Rare, revision: 3, id: clicked)));
        if (clicked == 0) flow.Received(new StateMessage(Session, Item(Rare, revision: 4)));
        flow.ClickField(0);
        Assert.NotNull(flow.Forge());
    }

    [Fact]
    public void Forge_AfterAnUnansweredClick_WorksAgainWithANewSession()
    {
        var flow = Flow(Item(Rare));
        flow.ClickItem(43);
        flow.Opened(new(Session + 1));
        flow.Received(new StateMessage(Session + 1, Item(Rare)));
        flow.ClickField(0);
        Assert.True(flow.CanForge);
    }

    [Fact]
    public void Vaal_IsDisarmedByALateResult()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        var request = flow.Forge()!;
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2)));
        flow.ClickCurrency(ForgeCurrency.Vaal);
        flow.Forge();
        Assert.True(flow.CorruptArmed);
        flow.Received(Result(request, Item(Rare, revision: 3)));
        Assert.False(flow.CorruptArmed);
        Assert.Null(flow.Forge());
    }

    [Fact]
    public void Vaal_IsDisarmedByAnotherItem()
    {
        var flow = Flow(Item(Rare));
        flow.ClickCurrency(ForgeCurrency.Vaal);
        flow.Forge();
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2, id: 43)));
        Assert.False(flow.CorruptArmed);
        Assert.Null(flow.Currency);
    }

    [Fact]
    public void Space_WhileWaiting_SendsNothing()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        Assert.NotNull(flow.Forge());
        Assert.True(flow.Waiting);
        Assert.False(flow.CanForge);
        Assert.Null(flow.Forge());
    }

    [Fact]
    public void Waiting_EndsWithANewState_AndTheLateResultStillCounts()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        var request = flow.Forge()!;
        Assert.Equal(new SelectItem(Session, ItemId), flow.ClickItem(ItemId));
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2)));
        Assert.False(flow.Waiting);

        var next = flow.Forge()!;
        Assert.Equal(request.Request + 1, next.Request);
        flow.Received(Result(request, Item(Rare, revision: 3)));
        Assert.True(flow.Waiting);
        Assert.Equal(1, flow.Spent[ForgeCurrency.Chaos]);
        flow.Received(Result(next, Item(Rare, revision: 4)));
        Assert.False(flow.Waiting);
        Assert.Equal(2, flow.Spent[ForgeCurrency.Chaos]);
    }

    [Fact]
    public void Waiting_EndsWithClosedOrANewSession()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        flow.Forge();
        flow.Opened(new(Session + 1));
        Assert.False(flow.Waiting);

        flow.Received(new StateMessage(Session + 1, Item(Rare)));
        flow.ClickField(0);
        flow.Forge();
        flow.Closed();
        Assert.False(flow.Waiting);
    }

    [Fact]
    public void Vaal_NeedsSecondClick()
    {
        var clock = new Clock();
        var flow = Flow(Item(Rare), clock);
        flow.ClickCurrency(ForgeCurrency.Vaal);
        Assert.True(flow.CanForge);
        Assert.Null(flow.Forge());
        clock.Pass(500);
        Assert.True(flow.CorruptArmed);
        Assert.False(flow.Waiting);
        Assert.Equal(new ForgeRequest(Session, 1, ItemId, 1, 0, ForgeCurrency.Vaal), flow.Forge());
        Assert.False(flow.CorruptArmed);
        Assert.True(flow.Waiting);
    }

    [Fact]
    public void Vaal_IsNotConfirmedByADoubleClick()
    {
        var clock = new Clock();
        var flow = Flow(Item(Rare), clock);
        flow.ClickCurrency(ForgeCurrency.Vaal);
        flow.Forge();
        clock.Pass(499);
        Assert.Null(flow.Forge());
        Assert.True(flow.CorruptArmed);
        clock.Pass(1); // counted from the first click, not from the last
        Assert.NotNull(flow.Forge());
        // The next item asks and waits again.
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2, id: 43)));
        flow.ClickCurrency(ForgeCurrency.Vaal);
        Assert.Null(flow.Forge());
        Assert.Null(flow.Forge());
    }

    public static TheoryData<Action<ForgeFlow>> OtherThings => new()
    {
        flow => flow.ClickField(0),
        flow => flow.ClickCurrency(ForgeCurrency.Vaal),
        flow => flow.ClickCurrency(ForgeCurrency.Alteration),
        flow => flow.ClickItem(ItemId),
        flow => flow.ClickAltar(),
        flow => flow.Received(new StateMessage(Session, Item(Rare, revision: 2))),
        flow => flow.Closed(),
    };

    [Theory]
    [MemberData(nameof(OtherThings))]
    public void Vaal_IsDisarmedByAnythingElse(Action<ForgeFlow> other)
    {
        var flow = Flow(Item(Rare));
        flow.ClickCurrency(ForgeCurrency.Vaal);
        flow.Forge();
        other(flow);
        Assert.False(flow.CorruptArmed);
    }

    [Fact]
    public void Result_UpdatesItemAndSpent()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        var after = Item(Rare, revision: 2);
        flow.Received(Result(flow.Forge()!, after, message: "Rerolled."));
        Assert.Same(after, flow.Item);
        Assert.False(flow.Waiting);
        Assert.Equal(1, flow.Spent[ForgeCurrency.Chaos]);
        Assert.StartsWith("Rerolled.\n", flow.Hint, StringComparison.Ordinal);

        var refused = Item(Rare, revision: 3);
        var request = flow.Forge()!;
        flow.Received(Result(request, refused, done: false, message: "No."));
        Assert.Same(refused, flow.Item);
        Assert.Equal(1, flow.Spent[ForgeCurrency.Chaos]);

        // A result that was already taken, or that was never asked for, does nothing.
        flow.Received(Result(request, Item(Rare, revision: 9)));
        Assert.Same(refused, flow.Item);
        Assert.Equal(1, flow.Spent[ForgeCurrency.Chaos]);
    }

    [Fact]
    public void Spent_BelongsToTheItem()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        flow.Received(Result(flow.Forge()!, Item(Rare, revision: 2)));
        flow.Received(new StateMessage(Session, Item(Rare, revision: 3, id: 43)));
        Assert.Empty(flow.Spent);
        flow.Received(new StateMessage(Session, Item(Rare, revision: 4)));
        Assert.Equal(1, flow.Spent[ForgeCurrency.Chaos]);
        flow.Opened(new(Session + 1));
        flow.Received(new StateMessage(Session + 1, Item(Rare)));
        Assert.Empty(flow.Spent);
    }

    [Theory]
    [InlineData(true, 1)] // paid, but the item could not be shown
    [InlineData(false, 0)] // the item left the inventory
    public void Result_WithoutState_EmptiesTheAltar(bool done, int spent)
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        flow.Received(Result(flow.Forge()!, null, done, message: "Gone."));
        Assert.False(flow.Waiting);
        Assert.Null(flow.Item);
        Assert.Null(flow.Field);
        Assert.Null(flow.Currency);
        Assert.False(flow.CanForge);
        Assert.False(flow.Received(new PoolPage(Session, 1, 0, 0, 1, [])));
        Assert.Equal("Gone.\nStep 1\nPick one of your items to put it on the altar.", flow.Hint);

        flow.Received(new StateMessage(Session, Item(Rare, revision: 2)));
        Assert.Equal(spent, flow.Spent.GetValueOrDefault(ForgeCurrency.Chaos));
    }

    [Fact]
    public void Result_WithoutState_OfAnotherSessionOrAnOldRequestClearsNothing()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        var first = flow.Forge()!;
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2)));
        var second = flow.Forge()!;

        flow.Received(Result(second, null) with { Session = Session - 1 });
        flow.Received(Result(first, null)); // an earlier craft than the one waited for
        Assert.NotNull(flow.Item);
        Assert.Equal(0, flow.Field);
        Assert.True(flow.Waiting);
        Assert.Equal(1, flow.Spent[ForgeCurrency.Chaos]);

        var shown = Item(Rare, revision: 3);
        flow.Received(Result(second, shown));
        flow.Received(Result(second, null)); // taken already
        Assert.Same(shown, flow.Item);
        Assert.Equal(0, flow.Field);
    }

    [Theory]
    [InlineData(ForgeCurrency.Divine)]
    [InlineData(ForgeCurrency.Conflict)]
    [InlineData(ForgeCurrency.Chaos)]
    public void Result_KeepsFieldAndUsableCurrency(ForgeCurrency currency)
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        flow.ClickCurrency(currency);
        flow.Received(Result(flow.Forge()!, Item(Rare, revision: 2)));
        Assert.Equal(0, flow.Field);
        Assert.Equal(currency, flow.Currency);
        Assert.True(flow.CanForge);
    }

    static ItemState Without(ItemState item, ForgeCurrency currency) => item with
    {
        Currencies = [.. item.Currencies.Select(c => c.Currency == currency ? c with { Count = 0 } : c)],
    };

    public static TheoryData<ForgeCurrency, int, ItemState, string> OrbsThatCannotGoOn => new()
    {
        // Conflict at the best tier now, and the last Divine Orb used.
        { ForgeCurrency.Conflict, 1, Item([ForgeCurrency.Chaos, ForgeCurrency.Divine], revision: 2), Refused },
        { ForgeCurrency.Divine, 1, Without(Item(Rare, revision: 2), ForgeCurrency.Divine), "You have none left." },
        // The field filled.
        { ForgeCurrency.Exalted, 0, Item(Rare, revision: 2), Refused },
        { ForgeCurrency.Transmutation, 0, Item([ForgeCurrency.Alteration, ForgeCurrency.Transmutation], revision: 2), Refused },
    };

    [Theory]
    [MemberData(nameof(OrbsThatCannotGoOn))]
    public void Result_NeverPicksAnotherCurrency(ForgeCurrency used, int filled, ItemState after, string reason)
    {
        var flow = Flow(Item([used], filled));
        flow.ClickField(0);
        flow.ClickCurrency(used);
        Assert.Equal(used, flow.Currency);
        flow.Received(Result(flow.Forge()!, after));
        Assert.Equal(0, flow.Field);
        Assert.Null(flow.Currency);
        Assert.False(flow.CanForge);
        Assert.Null(flow.Forge());
        Assert.Equal($"Done.\n{reason}", flow.Hint);
    }

    static readonly ForgeCurrency[] Annulling = [ForgeCurrency.Annulment, ForgeCurrency.Chaos, ForgeCurrency.Exalted];

    static ForgeFlow Annulled(out ForgeRequest request)
    {
        var flow = Flow(Item(Annulling, filled: 3));
        flow.ClickField(0);
        flow.ClickCurrency(ForgeCurrency.Annulment);
        request = flow.Forge()!;
        return flow;
    }

    /// <summary>The modifiers after the removed one move up, so the field holds one the player never chose.</summary>
    [Fact]
    public void Annulment_LeavesNoFieldSelected_AndStaysForTheNextOne()
    {
        var flow = Annulled(out var request);
        flow.Received(Result(request, Item(Annulling, filled: 2, revision: 2), message: "Removed."));
        Assert.Null(flow.Field);
        Assert.Equal(ForgeCurrency.Annulment, flow.Currency);
        Assert.False(flow.CanForge);
        Assert.Null(flow.Forge());
        Assert.False(flow.Received(new PoolPage(Session, 2, 0, 0, 1, [])));
        Assert.Equal("Removed.\nStep 2\nSelect one prefix or suffix field.", flow.Hint);

        flow.ClickField(1);
        Assert.Equal(ForgeCurrency.Annulment, flow.Currency);
        Assert.Equal(1, flow.Forge()!.Field);
    }

    [Fact]
    public void Annulment_LastOne_IsNotKept()
    {
        var flow = Annulled(out var request);
        flow.Received(Result(request, Without(Item(Annulling, filled: 2, revision: 2), ForgeCurrency.Annulment)));
        Assert.Null(flow.Field);
        Assert.Null(flow.Currency);
        Assert.Equal("Done.\nYou have none left.", flow.Hint);
    }

    [Fact]
    public void Annulment_NotDone_KeepsTheField()
    {
        var flow = Annulled(out var request);
        flow.Received(Result(request, Item(Annulling, filled: 3, revision: 2), done: false, message: "No."));
        Assert.Equal(0, flow.Field);
        Assert.True(flow.CanForge);
    }

    /// <summary>What the player selected meanwhile has moved as well.</summary>
    [Fact]
    public void Annulment_ClearsAlsoAFieldSelectedMeanwhile()
    {
        var flow = Annulled(out var request);
        flow.ClickField(1);
        flow.ClickCurrency(ForgeCurrency.Chaos);
        flow.Received(Result(request, Item(Annulling, filled: 2, revision: 2)));
        Assert.Null(flow.Field);
        Assert.False(flow.CanForge);
        Assert.Equal(ForgeCurrency.Chaos, flow.Currency);
    }

    /// <summary>The answer was lost, so the item asked for again may be the one without the modifier.</summary>
    [Fact]
    public void Annulment_WithoutItsAnswer_ClearsTheField()
    {
        var flow = Annulled(out var request);
        flow.SelectAgain();
        flow.Received(new StateMessage(Session, Item(Annulling, filled: 2, revision: 2)));
        Assert.Null(flow.Field);
        Assert.False(flow.CanForge);

        // Its late answer is of an older item and leaves the new selection alone.
        flow.ClickField(1);
        flow.Received(Result(request, Item(Annulling, filled: 2, revision: 1)));
        Assert.Equal(1, flow.Field);
    }

    [Fact]
    public void State_NeverPicksAnotherCurrency()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        flow.Received(new StateMessage(Session, Item([ForgeCurrency.Divine], revision: 2)));
        Assert.Null(flow.Currency);
        Assert.Equal(Refused, flow.Hint);
        flow.Received(new StateMessage(Session, Item(Rare, revision: 3)));
        Assert.Null(flow.Currency);
        Assert.Equal("Step 3\nChoose a currency for this field.", flow.Hint);
    }

    [Fact]
    public void Result_DropsAFieldThatIsGone()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(5);
        flow.Received(Result(flow.Forge()!, Item(Rare, revision: 2, fields: 4)));
        Assert.Null(flow.Field);
        Assert.Null(flow.Currency);
    }

    [Fact]
    public void Result_OfACorruptionClearsTheSelection()
    {
        var clock = new Clock();
        var flow = Flow(Item(Rare), clock);
        flow.ClickCurrency(ForgeCurrency.Vaal);
        flow.Forge();
        clock.Pass(500);
        flow.Received(Result(flow.Forge()!, Item(Rare, revision: 2, corrupted: true, refusal: Refused), message: "Corrupted."));
        Assert.Null(flow.Field);
        Assert.Null(flow.Currency);
        Assert.Equal(1, flow.Spent[ForgeCurrency.Vaal]);
        Assert.Equal("Corrupted.\nCorrupted\nThis item is finished.", flow.Hint);
    }

    [Fact]
    public void AnotherItem_ClearsTheSelection()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2, id: 43)));
        Assert.Null(flow.Field);
        Assert.Null(flow.Currency);
    }

    [Fact]
    public void StaleSession_IsIgnored()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        var request = flow.Forge()!;
        flow.Received(new StateMessage(Session - 1, null));
        flow.Received(Result(request, null) with { Session = Session - 1 });
        Assert.NotNull(flow.Item);
        Assert.True(flow.Waiting);
        Assert.Empty(flow.Spent);
        Assert.False(flow.Received(new PoolPage(Session - 1, 1, 0, 0, 1, [])));
    }

    [Fact]
    public void OlderState_IsIgnored()
    {
        var newer = Item(Rare, revision: 5);
        var flow = Flow(newer);
        flow.Received(new StateMessage(Session, Item(Rare, revision: 4)));
        Assert.Same(newer, flow.Item);

        // Nor does it come back after the altar was emptied.
        flow.Received(new StateMessage(Session, null));
        flow.Received(new StateMessage(Session, Item(Rare, revision: 4)));
        Assert.Null(flow.Item);
    }

    [Fact]
    public void Closed_ResetsEverything()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        flow.Received(Result(flow.Forge()!, Item(Rare, revision: 2)));
        flow.Closed();
        Assert.Null(flow.Session);
        Assert.Null(flow.Item);
        Assert.Null(flow.Field);
        Assert.Null(flow.Currency);
        Assert.Empty(flow.Spent);
        Assert.Null(flow.ClickItem(ItemId));
        Assert.Null(flow.ClickAltar());
        flow.Received(new StateMessage(Session, Item(Rare)));
        Assert.Null(flow.Item);
    }

    [Fact]
    public void OldPoolPage_IsIgnored()
    {
        var flow = Flow(Item(Rare, revision: 2));
        Assert.False(flow.Received(new PoolPage(Session, 2, 0, 0, 1, [])));
        flow.ClickField(0);
        Assert.True(flow.Received(new PoolPage(Session, 2, 0, 0, 1, [])));
        Assert.False(flow.Received(new PoolPage(Session, 1, 0, 0, 1, [])));
        Assert.False(flow.Received(new PoolPage(Session, 2, 1, 0, 1, [])));
    }

    [Fact]
    public void ItemTakenOff_ClearsSelection()
    {
        var flow = Flow(Item(Rare));
        Assert.Null(Flow().ClickAltar());
        flow.ClickField(0);
        Assert.Equal(new SelectItem(Session, 0), flow.ClickAltar());
        flow.Received(new StateMessage(Session, null));
        Assert.Null(flow.Item);
        Assert.Null(flow.Field);
        Assert.Null(flow.Currency);
        Assert.False(flow.CanForge);
        Assert.False(flow.Received(new PoolPage(Session, 1, 0, 0, 1, [])));
    }

    [Fact]
    public void Hints_FollowPrototype()
    {
        var flow = Flow();
        Assert.Equal("Step 1\nPick one of your items to put it on the altar.", flow.Hint);
        flow.Received(new StateMessage(Session, Item([ForgeCurrency.Divine])));
        Assert.Equal("Step 2\nSelect one prefix or suffix field.", flow.Hint);
        flow.ClickField(0);
        Assert.Equal("Step 3\nChoose a currency for this field.", flow.Hint);
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2)));
        flow.ClickCurrency(ForgeCurrency.Chaos);
        Assert.Equal("Chaos Orb\nRare item: rerolls only the selected field. The other fields stay untouched.", flow.Hint);
        flow.Received(new StateMessage(Session, Item(Rare, revision: 3, corrupted: true, refusal: Refused)));
        Assert.Equal("Corrupted\nThis item is finished.", flow.Hint);
        flow.Received(new StateMessage(Session, Item(Rare, revision: 4, refusal: "Uniques cannot be forged.")));
        Assert.Equal("Uniques cannot be forged.", flow.Hint);
    }

    [Fact]
    public void Hints_NameEveryCurrency()
    {
        var flow = Flow(Item(Enum.GetValues<ForgeCurrency>()));
        var hints = Enum.GetValues<ForgeCurrency>().Select(currency =>
        {
            flow.ClickField(Adding.Contains(currency) ? 1 : 0);
            flow.ClickCurrency(currency);
            return flow.Hint.Split('\n')[0];
        });
        Assert.Equal(["Orb of Transmutation", "Orb of Augmentation", "Regal Orb", "Exalted Orb", "Orb of Alteration",
            "Chaos Orb", "Orb of Conflict", "Divine Orb", "Orb of Annulment", "Vaal Orb"], hints);
    }

    /// <summary>The chance is a setting of the server, an item can have fewer than six fields, and the modifiers of a side
    /// always fill its first fields.</summary>
    [Fact]
    public void Hints_PromiseNothingThatDependsOnTheItemOrTheServer()
    {
        var flow = Flow(Item([]));
        string Text(ForgeCurrency c) => flow.Notes(c)[1].Text;
        Assert.Equal("Moves the selected modifier one tier up or one tier down, by chance.", Text(ForgeCurrency.Conflict));
        Assert.Equal("Removes the selected modifier. The ones after it move up.", Text(ForgeCurrency.Annulment));
        Assert.All(Adding, c => Assert.Contains("adds a prefix or a suffix, as selected", Text(c)));
        Assert.All(Enum.GetValues<ForgeCurrency>(), c => Assert.DoesNotContain("%", Text(c)));
    }

    /// <summary>The line about the last craft and a refusal need the other two rows.</summary>
    [Fact]
    public void Hints_OfAnOrbTakeThreeRowsAtMost()
    {
        var flow = Flow(Item(Enum.GetValues<ForgeCurrency>()));
        Assert.All(Enum.GetValues<ForgeCurrency>(), c => Assert.InRange(flow.Notes(c).Where(n => n.Kind != HintKind.Refusal)
            .Sum(n => Fontin.Wrap(n.Text, ForgeLayout.HintFont, ForgeLayout.HintWidth).Count), 2, ForgeIds.Hint.Length - 2));
    }

    [Fact]
    public void Refusal_IsTheServersOrWhatIsMissing()
    {
        var flow = Flow();
        Assert.Equal("Put an item on the altar first.", flow.Refusal(ForgeCurrency.Chaos));
        flow.Received(new StateMessage(Session, Without(Item(Rare), ForgeCurrency.Divine)));
        Assert.Equal("Select a prefix or suffix field.", flow.Refusal(ForgeCurrency.Chaos));
        flow.ClickField(0);
        Assert.Null(flow.Refusal(ForgeCurrency.Chaos));
        Assert.Equal(Refused, flow.Refusal(ForgeCurrency.Alteration));
        Assert.Equal("You have none left.", flow.Refusal(ForgeCurrency.Divine));
    }

    [Fact]
    public void Notes_TellWhatEachLineIs()
    {
        var flow = Flow();
        Assert.Equal([new(HintKind.Title, "Step 1"), new(HintKind.Text, "Pick one of your items to put it on the altar.")], flow.Notes());
        flow.Received(new StateMessage(Session, Item([ForgeCurrency.Conflict])));
        flow.ClickField(0);
        flow.ClickCurrency(ForgeCurrency.Conflict);
        flow.Received(Result(flow.Forge()!, Item([ForgeCurrency.Chaos], revision: 2)));
        Assert.Equal([new(HintKind.Message, "Done."), new(HintKind.Refusal, Refused)], flow.Notes());
        flow.Received(new StateMessage(Session, Item(Rare, revision: 3, refusal: "Uniques cannot be forged.")));
        Assert.Equal([new(HintKind.Refusal, "Uniques cannot be forged.")], flow.Notes());
    }

    [Fact]
    public void Notes_OfAnOrbUnderTheMouse_AreItsDescriptionAndRefusal()
    {
        var flow = Flow(Item(Rare));
        flow.ClickField(0);
        Assert.Equal([new(HintKind.Title, "Divine Orb"), new(HintKind.Text, "Rerolls the numbers of the selected modifier within its tier.")],
            flow.Notes(ForgeCurrency.Divine));
        Assert.Equal(new HintLine(HintKind.Refusal, Refused), flow.Notes(ForgeCurrency.Alteration)[^1]);
        // The line about the last craft shows wherever the mouse rests.
        flow.Received(Result(flow.Forge()!, Item(Rare, revision: 2)));
        Assert.Equal(new HintLine(HintKind.Message, "Done."), flow.Notes(ForgeCurrency.Chaos)[0]);
        Assert.Equal([new(HintKind.Message, "Done."), new(HintKind.Title, "Divine Orb"),
            new(HintKind.Text, "Rerolls the numbers of the selected modifier within its tier.")], flow.Notes(ForgeCurrency.Divine));
        Assert.Equal(new HintLine(HintKind.Message, "Done."), flow.Notes(ForgeCurrency.Alteration)[0]);
        flow.ClickField(0);
        Assert.Equal("Divine Orb", flow.Notes(ForgeCurrency.Divine)[0].Text);
    }

    [Fact]
    public void Action_NamesWhatTheButtonDoes()
    {
        var flow = Flow(Item(Rare));
        Assert.Equal("Forge", flow.Action);
        flow.ClickCurrency(ForgeCurrency.Vaal);
        Assert.Equal("Corrupt", flow.Action);
        flow.Forge();
        Assert.Equal("Corrupt?", flow.Action);
        flow.ClickField(0);
        Assert.Equal("Forge", flow.Action);
    }

    [Fact]
    public void SelectAgain_AfterALostCraft_EndsTheWait()
    {
        var flow = Flow(Item(Rare));
        Assert.False(flow.Unanswered);
        flow.ClickField(0);
        flow.Forge();
        Assert.True(flow.Unanswered);
        Assert.Equal(new SelectItem(Session, ItemId), flow.SelectAgain());
        Assert.True(flow.Unanswered);
        flow.Received(new StateMessage(Session, Item(Rare, revision: 2)));
        Assert.False(flow.Unanswered);
        Assert.True(flow.CanForge);
        Assert.Null(flow.SelectAgain());
    }

    [Theory]
    [InlineData(43u)]
    [InlineData(0u)]
    public void SelectAgain_AfterALostClick_IsTheItemClicked(uint clicked)
    {
        var flow = Flow(Item(Rare));
        if (clicked == 0) flow.ClickAltar();
        else flow.ClickItem(clicked);
        Assert.True(flow.Unanswered);
        Assert.Equal(new SelectItem(Session, clicked), flow.SelectAgain());
        flow.Closed();
        Assert.False(flow.Unanswered);
        Assert.Null(flow.SelectAgain());
    }
}
