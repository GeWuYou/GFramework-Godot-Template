using GFramework.Gameplay.Common;
using TemplateGame.Core.Content;

namespace TemplateGame.Core.Session;

/// <summary>
///     引擎无关的纯 C# 确定性对局会话，管理回合推进、计分与有序事件缓冲。
/// </summary>
public sealed class GameSession
{
    private readonly List<string> _pendingEvents = [];
    private DeterministicRandom _random;

    /// <summary>
    ///     使用指定规则目录初始化对局会话（初始处于未开始状态）。
    /// </summary>
    /// <param name="catalog">只读规则目录。</param>
    /// <exception cref="ArgumentNullException"><paramref name="catalog" /> 为空引用时抛出。</exception>
    public GameSession(GameCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        Catalog = catalog;
        _random = new DeterministicRandom(catalog.Balance.DefaultSeed);
    }

    /// <summary>
    ///     获取当前会话使用的规则目录。
    /// </summary>
    public GameCatalog Catalog { get; }

    /// <summary>
    ///     获取当前已推进的回合数。
    /// </summary>
    public int Turn { get; private set; }

    /// <summary>
    ///     获取当前累计得分。
    /// </summary>
    public int Score { get; private set; }

    /// <summary>
    ///     获取当前剩余生命值。
    /// </summary>
    public int Lives { get; private set; }

    /// <summary>
    ///     获取当前对局是否处于进行中状态。
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    ///     开始一局新的确定性对局并重置全部运行时状态与待消费事件。
    /// </summary>
    /// <param name="seed">可选的确定性随机种子；未指定时使用规则目录中的默认种子。</param>
    public void StartNewRun(int? seed = null)
    {
        var activeSeed = seed ?? Catalog.Balance.DefaultSeed;
        _random = new DeterministicRandom(activeSeed);
        _pendingEvents.Clear();

        Turn = 0;
        Score = 0;
        Lives = Catalog.Balance.StartingLives;
        IsActive = true;

        _pendingEvents.Add($"run_started:seed={activeSeed};lives={Lives}");
    }

    /// <summary>
    ///     按指定行动步长推进回合，计算确定性得分并记录会话事件。
    /// </summary>
    /// <param name="actionDelta">本次推进的回合步长，必须大于 0。</param>
    /// <returns>本回合获得的得分。</returns>
    /// <exception cref="InvalidOperationException">尚未调用 <see cref="StartNewRun" /> 启动对局时抛出。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="actionDelta" /> 小于等于 0 时抛出。</exception>
    public int AdvanceTurn(int actionDelta = 1)
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("Game session is not active. Call StartNewRun first.");
        }

        if (actionDelta <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(actionDelta), actionDelta, "Action delta must be positive.");
        }

        Turn += actionDelta;
        var maxBonus = Catalog.Balance.MaxBonusScore;
        var bonus = maxBonus > 0 ? _random.NextInt(maxBonus + 1) : 0;
        var gained = (Catalog.Balance.BaseTurnScore * actionDelta) + bonus;
        Score += gained;

        _pendingEvents.Add($"turn_advanced:turn={Turn};delta={actionDelta};gained={gained};score={Score}");
        return gained;
    }

    /// <summary>
    ///     提取当前缓冲的全部有序会话事件并清空内部缓冲区。
    /// </summary>
    /// <returns>按发生顺序排列的只读事件快照。</returns>
    public IReadOnlyList<string> DrainEvents()
    {
        return EventBuffer.Drain(_pendingEvents);
    }
}
