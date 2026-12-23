using NUnit.Framework;
using TemplateGame.Core.Content;

namespace TemplateGame.Core.Tests;

/// <summary>
///     验证 <see cref="GameCatalog" /> 嵌入式 JSON 规则加载与 <see cref="BalanceConfig" /> 数值边界校验。
/// </summary>
[TestFixture]
public sealed class GameCatalogTests
{
    /// <summary>
    ///     校验默认规则目录能够从内嵌 <c>balance.json</c> 正确加载预期配置且返回缓存单例。
    /// </summary>
    [Test]
    public void DefaultCatalog_LoadsEmbeddedBalanceJsonWithValidBounds()
    {
        var catalog = GameCatalog.Default;

        Assert.That(catalog, Is.SameAs(GameCatalog.Default));
        Assert.That(catalog.Balance, Is.Not.Null);
        Assert.That(catalog.Balance.SchemaVersion, Is.EqualTo(1));
        Assert.That(catalog.Balance.StartingLives, Is.EqualTo(3));
        Assert.That(catalog.Balance.BaseTurnScore, Is.EqualTo(10));
        Assert.That(catalog.Balance.MaxBonusScore, Is.EqualTo(5));
        Assert.That(catalog.Balance.DefaultSeed, Is.EqualTo(4242));
    }

    /// <summary>
    ///     校验非法字段值在构造 <see cref="GameCatalog" /> 时会触发 <see cref="InvalidDataException" />。
    /// </summary>
    [TestCase(0, 3, 10, 5)]
    [TestCase(1, 0, 10, 5)]
    [TestCase(1, 3, 0, 5)]
    [TestCase(1, 3, 10, -1)]
    public void Constructor_RejectsOutOfRangeBalanceValues(
        int schemaVersion,
        int startingLives,
        int baseTurnScore,
        int maxBonusScore)
    {
        var invalid = new BalanceConfig
        {
            SchemaVersion = schemaVersion,
            StartingLives = startingLives,
            BaseTurnScore = baseTurnScore,
            MaxBonusScore = maxBonusScore,
        };

        Assert.Throws<InvalidDataException>(() => _ = new GameCatalog(invalid));
    }
}
