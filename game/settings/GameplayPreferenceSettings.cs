using GFramework.Game.Abstractions.Setting;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     游戏通用偏好设置数据节：通过 <see cref="ISettingsData" /> 接入统一单文件持久化，
///     保存界面语言、帧率角标、失焦自动暂停与运行时诊断开关（完全兼容旧版 <c>settings.json</c>）。
/// </summary>
public sealed class GameplayPreferenceSettings : ISettingsData, ICloneable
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

    /// <inheritdoc />
    public int Version { get; set; } = 1;

    /// <inheritdoc />
    public DateTime LastModified { get; set; } = DateTime.UtcNow;

    /// <inheritdoc />
    public void Reset()
    {
        Language = GameText.DefaultLocale;
        ShowFpsCounter = false;
        AutoPauseOnFocusLoss = true;
        PerfMonitoringEnabled = true;
        PerfAutoLogWarnings = true;
        Version = 1;
        LastModified = DateTime.UtcNow;
    }

    /// <inheritdoc />
    public void LoadFrom(ISettingsData source)
    {
        if (source is not GameplayPreferenceSettings other)
        {
            return;
        }

        Language = other.Language;
        ShowFpsCounter = other.ShowFpsCounter;
        AutoPauseOnFocusLoss = other.AutoPauseOnFocusLoss;
        PerfMonitoringEnabled = other.PerfMonitoringEnabled;
        PerfAutoLogWarnings = other.PerfAutoLogWarnings;
        Version = other.Version;
        LastModified = other.LastModified;
        Clamp();
    }

    /// <summary>创建当前偏好设置的独立浅拷贝。</summary>
    public GameplayPreferenceSettings Clone() => new()
    {
        Language = Language,
        ShowFpsCounter = ShowFpsCounter,
        AutoPauseOnFocusLoss = AutoPauseOnFocusLoss,
        PerfMonitoringEnabled = PerfMonitoringEnabled,
        PerfAutoLogWarnings = PerfAutoLogWarnings,
        Version = Version,
        LastModified = LastModified
    };

    /// <inheritdoc />
    object ICloneable.Clone() => Clone();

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
