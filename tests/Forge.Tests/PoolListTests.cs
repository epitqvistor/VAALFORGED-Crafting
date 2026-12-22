using System.Diagnostics;
using Vaalytics.Mods.Forge;
using Vaalytics.Mods.Forge.Client;

namespace Forge.Tests;

public class PoolListTests
{
    const long Session = 7;

    static ItemState Item(long revision, uint id = 42, bool corrupted = false, string? refusal = null) => new(id, revision, 2, corrupted, "Title", "Base",
        [.. Enumerable.Range(0, 6).Select(i => new FieldView(i, i > 2, false, false, "", 0, 0, [], ""))],
        [.. Enum.GetValues<ForgeCurrency>().Select(c => new CurrencyView(c, 1, c == ForgeCurrency.Vaal ? [null] : new string?[6]))], refusal);

    static ForgeFlow Flow(ItemState? item = null, int? field = null)
    {
        var flow = new ForgeFlow();
        flow.Opened(new(Session));
        flow.Received(new StateMessage(Session, item));
        if (field is { } f) flow.ClickField(f);
        return flow;
    }

    static PoolFamily Family(string text, double chance = 0.249, int tiers = 1) => new(text, chance,
        [.. Enumerable.Range(1, tiers).Select(t => new PoolTier($"Name {t}", 80, [$"{text} tier {t}"], 0.0027))]);

    static PoolPage Page(int page, int pages, params PoolFamily[] families) => new(Session, 1, 0, page, pages, families);

    static long After(double seconds) => 1_000 + (long)(seconds * Stopwatch.Frequency);

    static PoolList Filled(params PoolFamily[] families)
    {
        var list = new PoolList();
        list.Follow(Flow(Item(1), 0), 0);
        list.Add(Page(0, 1, families), 0);
        return list;
    }

    [Fact]
    public void Follow_AsksOnceForTheFirstPageOfEachFieldAndRevision()
    {
        var flow = Flow(Item(1));
        var list = new PoolList();
        Assert.Null(list.Follow(flow, 0));
        flow.ClickField(0);
        Assert.Equal(new PoolRequest(Session, 1, 0, 0), list.Follow(flow, 0));
        Assert.Null(list.Follow(flow, 0));
        flow.ClickField(3);
        Assert.Equal(new PoolRequest(Session, 1, 3, 0), list.Follow(flow, 0));
        flow.Received(new StateMessage(Session, Item(2)));
        Assert.Equal(new PoolRequest(Session, 2, 3, 0), list.Follow(flow, 0));
        flow.Closed();
        Assert.Null(list.Follow(flow, 0));
    }

    [Fact]
    public void Add_AsksForTheFollowingPages_AndIgnoresOneItHas()
    {
        var list = new PoolList();
        list.Follow(Flow(Item(1), 0), 0);
        Assert.Equal(new PoolRequest(Session, 1, 0, 1), list.Add(Page(0, 3, Family("a")), 0));
        Assert.Null(list.Add(Page(0, 3, Family("a")), 0));
        Assert.Equal(new PoolRequest(Session, 1, 0, 2), list.Add(Page(1, 3, Family("b")), 0));
        Assert.Null(list.Add(Page(2, 3, Family("c")), 0));
        Assert.Equal(["a", "b", "c"], list.Rows.Select(r => r.Text));
    }

    [Fact]
    public void Add_DropsPagesOfAnotherFieldOrRevision()
    {
        var list = new PoolList();
        list.Follow(Flow(Item(1), 0), 0);
        Assert.Null(list.Add(Page(0, 2, Family("a")) with { Field = 1 }, 0));
        Assert.Null(list.Add(Page(0, 2, Family("a")) with { Revision = 2 }, 0));
        Assert.Null(list.Add(Page(0, 2, Family("a")) with { Session = 8 }, 0));
        Assert.Empty(list.Rows);
    }

    [Fact]
    public void Follow_ClearsTheListWithTheFieldAndTheItem()
    {
        var flow = Flow(Item(1), 0);
        var list = new PoolList();
        list.Follow(flow, 0);
        list.Add(Page(0, 1, Family("a")), 0);
        flow.ClickField(1);
        list.Follow(flow, 0);
        Assert.Empty(list.Rows);
        list.Add(Page(0, 1, Family("a")) with { Field = 1 }, 0);
        flow.Received(new StateMessage(Session, Item(2, 43)));
        Assert.Null(list.Follow(flow, 0));
        Assert.Empty(list.Rows);
    }

    [Fact]
    public void Click_UnfoldsAndFoldsTheTiers()
    {
        var list = Filled(Family("life", tiers: 2), Family("mana"));
        Assert.Equal([("life", "24.9%", false), ("mana", "24.9%", false)], list.Rows.Select(r => (r.Text, r.Chance, r.Tier)));
        list.Click(0);
        Assert.Equal([("life", "24.9%", false), ("T1 · life tier 1", "0.27%", true), ("T2 · life tier 2", "0.27%", true), ("mana", "24.9%", false)],
            list.Rows.Select(r => (r.Text, r.Chance, r.Tier)));
        list.Click(1); // a tier does nothing
        Assert.Equal(4, list.Rows.Count);
        list.Click(3);
        Assert.Equal(5, list.Rows.Count);
        list.Click(0);
        Assert.Equal(3, list.Rows.Count);
        list.Click(99);
        Assert.Equal(3, list.Rows.Count);
    }

    [Fact]
    public void LongTexts_TakeMoreRows_WithOneChance()
    {
        var list = Filled(Family(string.Join(' ', Enumerable.Repeat("increased", 20))));
        Assert.True(list.Rows.Count > 1);
        Assert.Equal("24.9%", list.Rows[0].Chance);
        Assert.All(list.Rows.Skip(1), r => Assert.Equal("", r.Chance));
        Assert.All(list.Rows, r => Assert.True(Fontin.Width(r.Text, ForgeLayout.PoolFont) <= ForgeLayout.PoolTextWidth, r.Text));
        list.Click(1); // any row of the family unfolds it
        Assert.Contains(list.Rows, r => r.Tier);
    }

    [Fact]
    public void Scroll_StopsAtBothEnds()
    {
        var list = Filled([.. Enumerable.Range(0, ForgeLayout.PoolRows + 5).Select(i => Family($"f{i}"))]);
        Assert.Equal(0, list.Top);
        Assert.False(list.Scroll(-3));
        Assert.True(list.Scroll(3));
        Assert.Equal(3, list.Top);
        Assert.True(list.Scroll(30));
        Assert.Equal(5, list.Top);
        list.Click(list.Top); // the clicked row is one of the whole list
        Assert.Equal("T1 · f5 tier 1", list.Rows[6].Text);
        Assert.True(list.Scroll(1));
        list.Click(5);
        Assert.Equal(5, list.Top); // folded: the list is shorter again
    }

    [Fact]
    public void AShortList_DoesNotScroll()
    {
        var list = Filled(Family("a"));
        Assert.False(list.Scroll(3));
        Assert.Equal(0, list.Top);
    }

    [Fact]
    public void Note_SaysWhyTheListIsEmpty()
    {
        const string select = "Select a field to see what can roll there and how often.";
        var list = new PoolList();
        Assert.Equal(select, Note(Flow()));
        Assert.Equal(select, Note(Flow(Item(1))));
        Assert.Equal("Corrupted items cannot be forged.", Note(Flow(Item(1, corrupted: true, refusal: "It is corrupted."))));
        Assert.Equal("Uniques cannot be forged.", Note(Flow(Item(1, refusal: "Uniques cannot be forged."))));
        Assert.Equal("Loading...", Note(Flow(Item(1), 0)));
        list.Add(Page(0, 1), 0);
        Assert.Equal("Nothing can roll on this field.", list.Note);

        string Note(ForgeFlow flow)
        {
            list.Follow(flow, 0);
            return list.Note;
        }
    }

    [Fact]
    public void APageThatDoesNotCome_IsAskedForAgain_ThreeTimesAtMost()
    {
        var list = new PoolList();
        var request = list.Follow(Flow(Item(1), 0), After(0));
        Assert.False(list.Late(After(4.9)));
        foreach (int time in new[] { 5, 10 })
        {
            Assert.True(list.Late(After(time)));
            Assert.Equal(request, list.AskAgain(After(time)));
            Assert.False(list.Late(After(time)));
            Assert.Equal("Loading...", list.Note);
        }
        Assert.True(list.Late(After(15)));
        Assert.Null(list.AskAgain(After(15)));
        Assert.Equal("The list did not come. Click the field to ask again.", list.Note);
        Assert.False(list.Late(After(100)));

        Assert.Equal(request, list.AskAfterClick(After(100))); // a click on the field
        Assert.Equal("Loading...", list.Note);
        Assert.True(list.Late(After(105)));
        Assert.Null(list.Add(Page(0, 1, Family("a")), After(106)));
        Assert.False(list.Late(After(200)));
        Assert.Null(list.AskAfterClick(After(200))); // it is complete
        Assert.Equal(["a"], list.Rows.Select(r => r.Text));
    }

    [Fact]
    public void AClickWhileTheListIsLoading_AsksNothing()
    {
        var list = new PoolList();
        list.Follow(Flow(Item(1), 0), After(0));
        Assert.Null(list.AskAfterClick(After(0.1)));
        list.Add(Page(0, 2, Family("a")), After(1));
        Assert.Null(list.AskAfterClick(After(1.1)));
        // Nor does it put off the time at which the page is late.
        Assert.True(list.Late(After(6)));
    }

    static PoolFamily[] Many(int count) => [.. Enumerable.Range(0, count).Select(i => Family($"f{i}", tiers: 2))];

    /// <summary>A list with family 1 open, scrolled down by 4.</summary>
    static PoolList OpenAndScrolled(ForgeFlow flow)
    {
        var list = new PoolList();
        list.Follow(flow, 0);
        list.Add(Page(0, 1, Many(ForgeLayout.PoolRows + 5)), 0);
        list.Click(1);
        list.Scroll(4);
        return list;
    }

    [Fact]
    public void ACraftOnTheSameField_KeepsTheOpenFamilyAndThePlace()
    {
        var flow = Flow(Item(1), 0);
        var list = OpenAndScrolled(flow);
        // The second craft comes before the list of the first.
        foreach (long revision in new[] { 2, 3 })
        {
            flow.Received(new StateMessage(Session, Item(revision)));
            Assert.Equal(new PoolRequest(Session, revision, 0, 0), list.Follow(flow, 0));
            Assert.Empty(list.Rows);
            Assert.Equal(0, list.Top);
        }
        var families = Many(ForgeLayout.PoolRows + 5);
        list.Add(Page(0, 2, families[..3]) with { Revision = 3 }, 0);
        // Another place in the list, the same family.
        list.Add(Page(1, 2, [families[4], families[3], .. families[5..]]) with { Revision = 3 }, 0);
        Assert.Equal(4, list.Top);
        Assert.Equal(["f0", "f1", "T1 \u00b7 f1 tier 1", "T2 \u00b7 f1 tier 2", "f2"], list.Rows.Take(5).Select(r => r.Text));
        Assert.Equal(2, list.Rows.Count(r => r.Tier));
    }

    [Fact]
    public void AShorterListAfterACraft_StopsAtItsEnd()
    {
        var flow = Flow(Item(1), 0);
        var list = OpenAndScrolled(flow);
        flow.Received(new StateMessage(Session, Item(2)));
        list.Follow(flow, 0);
        list.Add(Page(0, 1, Many(2)) with { Revision = 2 }, 0);
        Assert.Equal(0, list.Top);
    }

    [Fact]
    public void AnotherFieldOrItem_StartsFoldedAtTheTop()
    {
        foreach (bool otherItem in new[] { false, true })
        {
            var flow = Flow(Item(1), 0);
            var list = OpenAndScrolled(flow);
            if (otherItem) flow.Received(new StateMessage(Session, Item(2, 43)));
            flow.ClickField(otherItem ? 0 : 1);
            var request = list.Follow(flow, 0)!;
            list.Add(Page(0, 1, Many(ForgeLayout.PoolRows + 5)) with { Revision = request.Revision, Field = request.Field }, 0);
            Assert.Equal(0, list.Top);
            Assert.DoesNotContain(list.Rows, r => r.Tier);
        }
    }

    [Fact]
    public void AListWithoutItsLastPages_SaysSoAtItsEnd()
    {
        var list = new PoolList();
        list.Follow(Flow(Item(1), 0), After(0));
        list.Add(Page(0, 2, Family("a")), After(1));
        Assert.Equal(["a", "Loading..."], list.Rows.Select(r => r.Text));
        list.Click(1); // no family
        Assert.Equal(2, list.Rows.Count);
        Assert.False(list.Late(After(5.9))); // counted from the second request
        for (int i = 0; i < 2; i++) Assert.Equal(new PoolRequest(Session, 1, 0, 1), list.AskAgain(After(6 + i * 5)));
        Assert.Null(list.AskAgain(After(16)));
        Assert.StartsWith("The list did not come.", list.Rows[1].Text);
        Assert.Equal(new PoolRequest(Session, 1, 0, 1), list.AskAfterClick(After(20)));
        list.Add(Page(1, 2, Family("b")), After(21));
        Assert.Equal(["a", "b"], list.Rows.Select(r => r.Text));
    }

    [Fact]
    public void NothingIsLate_WithoutAField()
    {
        var list = new PoolList();
        var flow = Flow(Item(1), 0);
        list.Follow(flow, After(0));
        flow.Closed();
        list.Follow(flow, After(1));
        Assert.False(list.Late(After(100)));
        Assert.Null(list.AskAfterClick(After(100)));
    }
}
