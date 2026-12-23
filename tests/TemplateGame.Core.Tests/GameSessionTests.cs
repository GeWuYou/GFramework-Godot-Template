using NUnit.Framework;
using TemplateGame.Core.Content;
using TemplateGame.Core.Session;

namespace TemplateGame.Core.Tests;

/// <summary>
///     验证 <see cref="GameSession" /> 的确定性随机种子复现、回合推进、事件排空与重开重置行为。
/// </summary>
[TestFixture]
public sealed class GameSessionTests
{
    /// <summary>
    ///     校验新创建的会话处于未开始状态，且在调用 <see cref="GameSession.StartNewRun" /> 前推进回合会抛出异常。
    /// </summary>
    [Test]
    public void NewSession_IsInactiveUntilStartNewRun()
    {
        var session = new GameSession(GameCatalog.Default);

        Assert.That(session.Catalog, Is.SameAs(GameCatalog.Default));
        Assert.That(session.IsActive, Is.False);
        Assert.That(session.Turn, Is.EqualTo(0));
        Assert.That(session.Score, Is.EqualTo(0));
        Assert.That(session.Lives, Is.EqualTo(0));
        Assert.That(session.DrainEvents(), Is.Empty);

        Assert.Throws<InvalidOperationException>(() => session.AdvanceTurn());
    }

    /// <summary>
    ///     校验相同随机种子下，两个独立会话推进多回合后产生完全一致的得分与事件序列。
    /// </summary>
    [Test]
    public void AdvanceTurn_WithSameSeed_ProducesDeterministicResults()
    {
        var first = new GameSession(GameCatalog.Default);
        var second = new GameSession(GameCatalog.Default);

        first.StartNewRun(1337);
        second.StartNewRun(1337);

        int[] deltas = [1, 2, 1, 3, 1];
        var firstGains = new List<int>(deltas.Length);
        var secondGains = new List<int>(deltas.Length);

        foreach (var delta in deltas)
        {
            firstGains.Add(first.AdvanceTurn(delta));
            secondGains.Add(second.AdvanceTurn(delta));
        }

        Assert.That(firstGains, Is.EqualTo(secondGains));
        Assert.That(first.Turn, Is.EqualTo(8));
        Assert.That(second.Turn, Is.EqualTo(8));
        Assert.That(first.Score, Is.EqualTo(second.Score));
        Assert.That(first.Score, Is.GreaterThanOrEqualTo(8 * GameCatalog.Default.Balance.BaseTurnScore));
        Assert.That(first.DrainEvents(), Is.EqualTo(second.DrainEvents()));
    }

    /// <summary>
    ///     校验 <see cref="GameSession.DrainEvents" /> 返回当前批次有序事件并清空内部缓冲。
    /// </summary>
    [Test]
    public void DrainEvents_ReturnsOrderedBatchAndClearsBuffer()
    {
        var session = new GameSession(GameCatalog.Default);
        session.StartNewRun(99);
        var gained = session.AdvanceTurn(2);

        var firstDrain = session.DrainEvents();
        Assert.That(firstDrain, Has.Count.EqualTo(2));
        Assert.That(firstDrain[0], Is.EqualTo("run_started:seed=99;lives=3"));
        Assert.That(firstDrain[1], Is.EqualTo($"turn_advanced:turn=2;delta=2;gained={gained};score={session.Score}"));

        Assert.That(session.DrainEvents(), Is.Empty);
    }

    /// <summary>
    ///     校验重复调用 <see cref="GameSession.StartNewRun" /> 会彻底重置回合、分数、生命值与残留事件，并能重现同种子序列。
    /// </summary>
    [Test]
    public void StartNewRun_ResetsStateAndReproducesSeedSequence()
    {
        var session = new GameSession(GameCatalog.Default);
        session.StartNewRun();
        var initialGain = session.AdvanceTurn();
        var initialScore = session.Score;

        session.StartNewRun();
        Assert.That(session.IsActive, Is.True);
        Assert.That(session.Turn, Is.EqualTo(0));
        Assert.That(session.Score, Is.EqualTo(0));
        Assert.That(session.Lives, Is.EqualTo(GameCatalog.Default.Balance.StartingLives));

        var startEvents = session.DrainEvents();
        Assert.That(startEvents, Has.Count.EqualTo(1));
        Assert.That(startEvents[0], Does.StartWith("run_started:"));

        var replayGain = session.AdvanceTurn();
        Assert.That(replayGain, Is.EqualTo(initialGain));
        Assert.That(session.Score, Is.EqualTo(initialScore));
    }

    /// <summary>
    ///     校验推进回合传入非正数步长时会抛出 <see cref="ArgumentOutOfRangeException" />。
    /// </summary>
    [TestCase(0)]
    [TestCase(-1)]
    public void AdvanceTurn_WithNonPositiveDelta_ThrowsArgumentOutOfRangeException(int invalidDelta)
    {
        var session = new GameSession(GameCatalog.Default);
        session.StartNewRun(7);

        Assert.Throws<ArgumentOutOfRangeException>(() => session.AdvanceTurn(invalidDelta));
    }
}
