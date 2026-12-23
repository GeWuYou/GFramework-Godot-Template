namespace TemplateGame.Core.Content;

/// <summary>
///     游戏核心基础数值配置模型。
/// </summary>
public sealed class BalanceConfig
{
    /// <summary>
    ///     配置文件结构版本号。
    /// </summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>
    ///     每局开始时的初始生命值。
    /// </summary>
    public int StartingLives { get; set; } = 3;

    /// <summary>
    ///     每个行动步长的基础得分。
    /// </summary>
    public int BaseTurnScore { get; set; } = 10;

    /// <summary>
    ///     每次推进回合可获得的随机额外奖励分上限（含）。
    /// </summary>
    public int MaxBonusScore { get; set; } = 5;

    /// <summary>
    ///     未显式指定种子时使用的默认确定性随机种子。
    /// </summary>
    public int DefaultSeed { get; set; } = 4242;

    /// <summary>
    ///     校验数值配置字段是否处于合法边界内。
    /// </summary>
    /// <exception cref="InvalidDataException">任一字段超出合法范围时抛出。</exception>
    public void Validate()
    {
        if (SchemaVersion < 1)
        {
            throw new InvalidDataException($"Invalid schemaVersion: {SchemaVersion}. Must be >= 1.");
        }

        if (StartingLives < 1)
        {
            throw new InvalidDataException($"Invalid startingLives: {StartingLives}. Must be >= 1.");
        }

        if (BaseTurnScore < 1)
        {
            throw new InvalidDataException($"Invalid baseTurnScore: {BaseTurnScore}. Must be >= 1.");
        }

        if (MaxBonusScore < 0)
        {
            throw new InvalidDataException($"Invalid maxBonusScore: {MaxBonusScore}. Must be >= 0.");
        }
    }
}
