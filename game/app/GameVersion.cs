using GFramework.Godot.Versioning;

namespace TemplateGame.App;

/// <summary>
///     读取并格式化由 <c>GeWuYou.GFramework.Godot</c> 在编译期生成的版本号（零运行时反射），供主菜单角标与诊断日志复用。
/// </summary>
public static class GameVersion
{
    /// <summary>获取包含语义版本与提交哈希的完整诊断信息版本号。</summary>
    public static string Raw => GameVersionFormatter.FormatFull(
        BuildVersionInfo.Version,
        BuildVersionInfo.GitCommitShort,
        BuildVersionInfo.InformationalVersion);

    /// <summary>获取适合主菜单角标展示的紧凑版本号（例如 <c>v0.1.0-dev (a1b2c3d)</c>）。</summary>
    public static string Display => GameVersionFormatter.FormatDisplay(
        BuildVersionInfo.Version,
        BuildVersionInfo.GitCommitShort);
}
