using GFramework.Game.Abstractions.Setting;
using GFramework.Game.SourceGenerators.Abstractions;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     游戏通用偏好设置数据节：通过 <see cref="GenerateSettingsDataAttribute" /> 编译期生成零反射的
///     <c>Clone()</c>、<c>CopyFrom()</c>、<c>LoadFrom()</c>、<c>Reset()</c> 与版本成员，接入统一单文件持久化。
/// </summary>
[GenerateSettingsData]
public sealed partial class GameplayPreferenceSettings : ISettingsData
{
    /// <summary>界面显示语言代码（<c>zh_CN</c> 或 <c>en</c>）。</summary>
    public string Language { get; set; } = GameText.DefaultLocale;

    /// <summary>是否显示右上角帧率角标。</summary>
    public bool ShowFpsCounter { get; set; }

    /// <summary>局内窗口失去系统焦点时是否自动弹出暂停菜单（默认开启）。</summary>
    public bool AutoPauseOnFocusLoss { get; set; } = true;

    /// <summary>是否启用低开销运行时帧率与卡顿监控（默认开启）。</summary>
    public bool PerfMonitoringEnabled { get; set; } = true;

    /// <summary>检测到卡顿或持续掉帧时是否自动输出告警日志（默认开启）。</summary>
    public bool PerfAutoLogWarnings { get; set; } = true;

    /// <summary>规范化语言与版本号字段。</summary>
    public GameplayPreferenceSettings Clamp()
    {
        Version = 1;
        Language = GameText.NormalizeLocale(Language);
        return this;
    }
}

/// <summary>
///     游戏偏好设置应用器：在统一设置系统应用阶段校验范围并同步运行时语言。
/// </summary>
internal sealed class GameplayPreferenceSettingsApplicator(ISettingsModel model, Action? onApplied = null)
    : IResetApplyAbleSettings
{
    private readonly GameplayPreferenceSettings _data = model.GetData<GameplayPreferenceSettings>();

    /// <inheritdoc />
    public ISettingsData Data => _data;

    /// <inheritdoc />
    public Type DataType => typeof(GameplayPreferenceSettings);

    /// <inheritdoc />
    public Task ApplyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _data.Clamp();
        GameText.SetLocale(_data.Language);
        onApplied?.Invoke();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Reset() => _data.Reset();
}
