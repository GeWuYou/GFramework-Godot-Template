using GFramework.Game.Abstractions.Setting;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     游戏偏好设置数据节：通过 <see cref="ISettingsData" /> 接入统一单文件持久化，保存界面语言与帧率角标开关。
/// </summary>
public sealed class GameplayPreferenceSettings : ISettingsData
{
    /// <summary>界面显示语言代码（<c>zh_CN</c> 或 <c>en</c>）。</summary>
    public string Language { get; set; } = GameText.DefaultLocale;

    /// <summary>是否显示右上角帧率角标。</summary>
    public bool ShowFpsCounter { get; set; }

    /// <inheritdoc />
    public int Version { get; set; } = 1;

    /// <inheritdoc />
    public DateTime LastModified { get; set; } = DateTime.UtcNow;

    /// <inheritdoc />
    public void Reset()
    {
        Language = GameText.DefaultLocale;
        ShowFpsCounter = false;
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
        Version = other.Version;
        LastModified = other.LastModified;
        Clamp();
    }

    /// <summary>创建当前偏好设置的独立浅拷贝。</summary>
    /// <returns>拷贝后的设置数据实例。</returns>
    public GameplayPreferenceSettings Clone() => new()
    {
        Language = Language,
        ShowFpsCounter = ShowFpsCounter,
        Version = Version,
        LastModified = LastModified
    };

    /// <summary>规范化语言与版本号字段。</summary>
    /// <returns>当前设置实例。</returns>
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

/// <summary>设置弹窗编辑草稿，支持音频与语言实时预览以及关闭回滚。</summary>
internal sealed class SettingsModalDraft
{
    internal bool VSync { get; set; } = true;
    internal bool MasterMuted { get; set; }
    internal float MasterVolume { get; set; } = 1.0f;
    internal float BgmVolume { get; set; } = 0.85f;
    internal float SfxVolume { get; set; } = 0.90f;
    internal float UiVolume { get; set; } = 1.0f;
    internal string Language { get; set; } = GameText.DefaultLocale;
    internal bool ShowFpsCounter { get; set; }

    internal SettingsModalDraft Clone() => new()
    {
        VSync = VSync,
        MasterMuted = MasterMuted,
        MasterVolume = MasterVolume,
        BgmVolume = BgmVolume,
        SfxVolume = SfxVolume,
        UiVolume = UiVolume,
        Language = Language,
        ShowFpsCounter = ShowFpsCounter
    };

    internal SettingsModalDraft Clamp()
    {
        MasterVolume = float.IsFinite(MasterVolume) ? Math.Clamp(MasterVolume, 0f, 1f) : 1.0f;
        BgmVolume = float.IsFinite(BgmVolume) ? Math.Clamp(BgmVolume, 0f, 1f) : 0.85f;
        SfxVolume = float.IsFinite(SfxVolume) ? Math.Clamp(SfxVolume, 0f, 1f) : 0.90f;
        UiVolume = float.IsFinite(UiVolume) ? Math.Clamp(UiVolume, 0f, 1f) : 1.0f;
        Language = GameText.NormalizeLocale(Language);
        return this;
    }
}
