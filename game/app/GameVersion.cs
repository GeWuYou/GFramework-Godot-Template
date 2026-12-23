namespace TemplateGame.App;

/// <summary>
///     读取并格式化当前构建的编译期版本号（零运行时反射），供主菜单角标与诊断日志复用。
/// </summary>
public static class GameVersion
{
    /// <summary>获取 MSBuild 编译期生成的原始信息版本号。</summary>
    public static string Raw => BuildVersionInfo.InformationalVersion;

    /// <summary>获取适合主菜单展示的紧凑版本号（自动缩短超过 7 位的 Git 提交哈希）。</summary>
    public static string Display => Format(Raw);

    /// <summary>将原始版本字符串格式化为带 <c>v</c> 前缀的紧凑展示文本。</summary>
    /// <param name="raw">原始版本号字符串。</param>
    /// <returns>格式化后的展示文本。</returns>
    public static string Format(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length == 0 || string.Equals(trimmed, "unknown", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        var plus = trimmed.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0 && trimmed.Length - plus - 1 > 7)
        {
            trimmed = trimmed[..(plus + 8)];
        }

        return trimmed[0] is 'v' or 'V' ? trimmed : string.Concat('v', trimmed);
    }
}
