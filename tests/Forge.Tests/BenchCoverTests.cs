using Vaalytics.Mods.Forge.Client;

namespace Forge.Tests;

/// <summary>When the window covers a bench that the server has not called the forge yet.</summary>
public class BenchCoverTests
{
    const string Hideout = "HideoutCosmicAtlas";

    [Fact]
    public void AHideoutsBench_IsCoveredUntilTheAnswer()
    {
        var cover = new BenchCover();
        Assert.True(cover.Begin(Hideout, linked: true));
        Assert.True(cover.Waiting);
        Assert.True(cover.Answered());
        Assert.False(cover.Waiting);
        Assert.False(cover.GiveUp());
    }

    [Theory]
    [InlineData("1_1_town", true)] // the forge is a hideout decoration
    [InlineData(null, true)]
    [InlineData(Hideout, false)] // a server without this mod never answers
    public void OtherBenches_AreNotCovered(string? area, bool linked)
    {
        var cover = new BenchCover();
        Assert.False(cover.Begin(area, linked));
        Assert.False(cover.Waiting);
        Assert.True(cover.Answered()); // the window still opens when the server says so
    }

    [Fact]
    public void WithoutAnAnswer_TheStockBenchComes_AndIsNotCoveredThereAgain()
    {
        var cover = new BenchCover();
        cover.Begin(Hideout, true);
        Assert.False(cover.PanelSeen(Hideout, true));
        Assert.True(cover.GiveUp());
        Assert.False(cover.Waiting);
        cover.End();
        Assert.False(cover.Begin(Hideout, true));
        Assert.True(cover.Begin("HideoutOther", true));
    }

    [Fact]
    public void ALateAnswer_StillOpensTheWindow_AndTheBenchIsCoveredAgain()
    {
        var cover = new BenchCover();
        cover.Begin(Hideout, true);
        Assert.False(cover.PanelSeen(Hideout, true));
        cover.GiveUp();
        Assert.True(cover.Answered());
        cover.End();
        Assert.True(cover.Begin(Hideout, true));
    }

    /// <summary>The game was told to open a bench, but no panel came: that says nothing about the bench.</summary>
    [Fact]
    public void WithoutAPanel_NothingIsLearnt()
    {
        var cover = new BenchCover();
        cover.Begin(Hideout, true);
        Assert.True(cover.GiveUp());
        Assert.True(cover.Begin(Hideout, true));
    }

    /// <summary>Close, Crafting Bench or a failure before the answer: the answer must not bring the window back.</summary>
    [Fact]
    public void AfterTheWindowWasPutAway_TheAnswerDoesNotOpenIt()
    {
        var cover = new BenchCover();
        cover.Begin(Hideout, true);
        cover.PutAway();
        Assert.False(cover.Waiting);
        Assert.False(cover.GiveUp());
        Assert.False(cover.Answered());
        cover.End();
        Assert.True(cover.Begin(Hideout, true));
        Assert.True(cover.Answered());
    }

    /// <summary>The same opening is seen twice: in the server's message and as the panel.</summary>
    [Fact]
    public void ThePanelOfACoveredOpening_ChangesNothing()
    {
        var cover = new BenchCover();
        Assert.True(cover.Begin(Hideout, true));
        Assert.False(cover.PanelSeen(Hideout, true));
        Assert.True(cover.Waiting);
        cover.End();
        cover.Begin(Hideout, true);
        cover.PutAway();
        Assert.False(cover.PanelSeen(Hideout, true));
        Assert.False(cover.Answered());
    }

    /// <summary>When the message was not seen, the panel itself begins it.</summary>
    [Fact]
    public void APanelWithoutAMessage_IsCovered()
    {
        var cover = new BenchCover();
        Assert.True(cover.PanelSeen(Hideout, true));
        Assert.True(cover.Waiting);
        cover.End();
        Assert.True(cover.PanelSeen(Hideout, true));
    }

    /// <summary>A window put away before its panel came must not keep the next one shut.</summary>
    [Fact]
    public void ANewMessage_IsANewOpening()
    {
        var cover = new BenchCover();
        cover.Begin(Hideout, true);
        cover.PutAway();
        Assert.True(cover.Begin(Hideout, true));
        Assert.True(cover.Answered());
    }

    /// <summary>The server can answer one opening with two messages, the second after OpenForge (seen in the log of 1.0.1). It must not
    /// start a new wait: nothing would end it, and the working window would go.</summary>
    [Fact]
    public void ASecondMessage_AfterTheAnswer_ChangesNothing()
    {
        var cover = new BenchCover();
        Assert.True(cover.Begin(Hideout, true));
        cover.PanelSeen(Hideout, true);
        Assert.True(cover.Answered());
        Assert.False(cover.Begin(Hideout, true));
        Assert.False(cover.Waiting);
        Assert.False(cover.GiveUp());
    }

    /// <summary>The cover that is there goes on waiting, and its time is not begun again.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASecondMessage_WhileWaiting_DoesNotBeginTheTimeAgain(bool panelSeen)
    {
        var cover = new BenchCover();
        Assert.True(cover.Begin(Hideout, true));
        if (panelSeen) cover.PanelSeen(Hideout, true);
        Assert.False(cover.Begin(Hideout, true));
        Assert.True(cover.Waiting);
        if (!panelSeen) Assert.False(cover.PanelSeen(Hideout, true));
        Assert.True(cover.GiveUp());
        Assert.False(cover.Begin(Hideout, true)); // the stock bench stays
    }

    /// <summary>The player asked for the stock bench and clicks the bench in the world again.</summary>
    [Fact]
    public void AMessageOverTheStockBench_DoesNotCoverIt()
    {
        var cover = new BenchCover();
        cover.Begin(Hideout, true);
        cover.PanelSeen(Hideout, true);
        cover.Answered();
        cover.PutAway();
        Assert.False(cover.Begin(Hideout, true));
        Assert.False(cover.Waiting);
        cover.End();
        Assert.True(cover.Begin(Hideout, true)); // a new opening
        Assert.False(cover.PanelSeen(Hideout, true));
        Assert.True(cover.Answered());
    }

    /// <summary>The mod was loaded while the panel was open: no window can come there before it closes.</summary>
    [Fact]
    public void APanelFromBeforeTheMod_IsNotCovered()
    {
        var cover = new BenchCover();
        cover.AlreadyOpen(Hideout);
        Assert.False(cover.Begin(Hideout, true));
        cover.End();
        Assert.True(cover.Begin(Hideout, true));
    }

    /// <summary>When the closing of a panel was missed, the next openings are still covered.</summary>
    [Fact]
    public void APanelThatIsNotOpenAnyMore_DoesNotKeepTheNextOneUncovered()
    {
        var cover = new BenchCover();
        cover.Begin(Hideout, true);
        cover.PanelSeen(Hideout, true);
        cover.Answered();
        Assert.True(cover.Begin("HideoutOther", true)); // gone to another area
        cover.PanelSeen("HideoutOther", true);
        cover.Answered();
        Assert.False(cover.Begin("HideoutOther", true));
        Assert.True(cover.Begin("HideoutOther", true, panelOpen: false));
    }

    [Fact]
    public void OnlyTheOrdinaryBench_IsTheMessage()
    {
        byte[] bench = [0x33, .. new byte[16]];
        Assert.True(BenchCover.Opens(BenchCover.OpenUiOpcode, bench));
        Assert.False(BenchCover.Opens(0x7c, bench));
        Assert.False(BenchCover.Opens(BenchCover.OpenUiOpcode, [0, .. new byte[16]])); // the waypoint's
        Assert.False(BenchCover.Opens(BenchCover.OpenUiOpcode, [0x33, 0, 0, 0, 1, .. new byte[12]])); // another kind of bench
        Assert.False(BenchCover.Opens(BenchCover.OpenUiOpcode, [0x33]));
        Assert.False(BenchCover.Opens(BenchCover.OpenUiOpcode, []));
    }
}
