using System.Text.Json;
using GFramework.Gameplay.Common;

namespace TemplateGame.Core.Content;

/// <summary>
///     游戏核心强类型规则目录，从程序集内嵌 JSON 规则加载并缓存为只读实例。
/// </summary>
public sealed class GameCatalog
{
    /// <summary>
    ///     默认内嵌平衡规则资源的逻辑名称。
    /// </summary>
    public const string BalanceResourceName = "TemplateGame.Core.Rules.balance.json";

    private static readonly Lazy<GameCatalog> LazyDefault = new(LoadDefault);

    /// <summary>
    ///     使用已校验的数值配置初始化规则目录实例。
    /// </summary>
    /// <param name="balance">核心基础数值配置。</param>
    /// <exception cref="ArgumentNullException"><paramref name="balance" /> 为空引用时抛出。</exception>
    /// <exception cref="InvalidDataException"><paramref name="balance" /> 字段非法时抛出。</exception>
    public GameCatalog(BalanceConfig balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        balance.Validate();
        Balance = balance;
    }

    /// <summary>
    ///     获取默认只读规则目录单例。
    /// </summary>
    public static GameCatalog Default => LazyDefault.Value;

    /// <summary>
    ///     获取顶层基础数值配置。
    /// </summary>
    public BalanceConfig Balance { get; }

    private static GameCatalog LoadDefault()
    {
        var bytes = EmbeddedRules.ReadBytes(typeof(GameCatalog).Assembly, BalanceResourceName);
        var balance = JsonSerializer.Deserialize(bytes, TemplateGameJsonContext.Default.BalanceConfig)
            ?? throw new InvalidDataException($"Empty JSON resource: {BalanceResourceName}");
        return new GameCatalog(balance);
    }
}
