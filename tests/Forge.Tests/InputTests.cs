using System.Diagnostics;
using Vaalytics.Mods.Forge.Client;

namespace Forge.Tests;

public class InputTests
{
    [Fact]
    public void Key_ActsOnceForAPress_AndKeepsAllOfItFromTheGame()
    {
        var key = new HeldKey();
        Assert.Equal((true, true), key.Press(isDown: true, isRepeat: false, wanted: true));
        Assert.Equal((false, true), key.Press(isDown: true, isRepeat: true, wanted: true));
        Assert.Equal((false, true), key.Press(isDown: false, isRepeat: false, wanted: true));
        Assert.Equal((true, true), key.Press(isDown: true, isRepeat: false, wanted: true));
    }

    [Fact]
    public void Key_HeldSinceBeforeItWasWanted_IsTheGames()
    {
        var key = new HeldKey();
        Assert.Equal((false, false), key.Press(isDown: true, isRepeat: false, wanted: false));
        Assert.Equal((false, false), key.Press(isDown: true, isRepeat: true, wanted: true));
        Assert.Equal((false, false), key.Press(isDown: false, isRepeat: false, wanted: true));
    }

    [Fact]
    public void Key_ReleasedAfterTheWindowClosed_StaysOurs()
    {
        var key = new HeldKey();
        key.Press(isDown: true, isRepeat: false, wanted: true);
        Assert.Equal((false, true), key.Press(isDown: true, isRepeat: true, wanted: false));
        Assert.Equal((false, true), key.Press(isDown: false, isRepeat: false, wanted: false));
        Assert.Equal((false, false), key.Press(isDown: false, isRepeat: false, wanted: false));
    }

    static long After(double seconds) => 1_000 + (long)(seconds * Stopwatch.Frequency);

    [Fact]
    public void Clock_IsDueOnceFiveSecondsAfterTheLastMessage()
    {
        var clock = new AnswerClock();
        Assert.False(clock.Due(waiting: true, After(100))); // nothing sent
        clock.Sent(After(0));
        Assert.False(clock.Due(waiting: true, After(4.9)));
        clock.Sent(After(4));
        Assert.False(clock.Due(waiting: true, After(8.9)));
        Assert.True(clock.Due(waiting: true, After(9.1)));
        Assert.False(clock.Due(waiting: true, After(20)));
    }

    [Fact]
    public void Clock_StopsWithTheAnswer()
    {
        var clock = new AnswerClock();
        clock.Sent(After(0));
        Assert.False(clock.Due(waiting: false, After(1)));
        Assert.False(clock.Due(waiting: true, After(9)));
    }
}
