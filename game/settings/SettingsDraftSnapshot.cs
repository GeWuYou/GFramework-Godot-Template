using GFramework.Game.Abstractions.Input;
using GFramework.Game.Abstractions.Setting.Data;
using Godot;
using TemplateGame.Localization;
using TemplateGame.Presentation;

namespace TemplateGame.Settings;

/// <summary>
///     设置弹窗事务型草稿快照，配合 <c>SettingsDraftController&lt;SettingsDraftSnapshot&gt;</c>
///     完成脏态检测、音频与语言实时预览、原子提交及取消回滚。
/// </summary>
internal sealed record SettingsDraftSnapshot
{
    internal const int DefaultResolutionWidth = 1280;
    internal const int DefaultResolutionHeight = 720;
    internal const float MinUiScale = 0.85f;
    internal const float MaxUiScale = 1.25f;

    internal static readonly IReadOnlyList<Vector2I> SupportedResolutions =
    [
        new(1280, 720),
        new(1280, 800),
        new(1440, 810),
        new(1600, 900),
        new(1920, 1080),
        new(2560, 1440)
    ];

    internal static readonly IReadOnlyList<int> SupportedMaxFps = [0, 60, 120, 144];

    /// <summary>默认窗口显示模式：调试与自动化保持窗口化，发行版默认无边框全屏。</summary>
    internal static WindowDisplayMode DefaultWindowMode =>
        OS.IsDebugBuild() ? WindowDisplayMode.Windowed : WindowDisplayMode.BorderlessFullscreen;

    internal string Language { get; init; } = GameText.DefaultLocale;
    internal WindowDisplayMode WindowMode { get; init; } = DefaultWindowMode;
    internal int ResolutionWidth { get; init; } = DefaultResolutionWidth;
    internal int ResolutionHeight { get; init; } = DefaultResolutionHeight;
    internal bool VSync { get; init; } = true;
    internal int MaxFps { get; init; }
    internal float UiScale { get; init; } = 1.0f;
    internal int TextScaleIndex { get; init; }
    internal bool ShowFpsCounter { get; init; }

    internal bool MasterMuted { get; init; }
    internal float MasterVolume { get; init; } = 1.0f;
    internal float BgmVolume { get; init; } = 0.85f;
    internal float AmbientVolume { get; init; } = 0.85f;
    internal float SfxVolume { get; init; } = 0.90f;
    internal float UiVolume { get; init; } = 1.0f;
    internal bool MuteWhenUnfocused { get; init; } = true;

    internal bool ReducedMotion { get; init; }
    internal bool ReducedFlash { get; init; }
    internal float ScreenShakeScale { get; init; } = 1.0f;
    internal bool HighContrast { get; init; }
    internal bool ShowDamageNumbers { get; init; } = true;
    internal bool EnableTypewriterText { get; init; } = true;
    internal bool AutoPauseOnFocusLoss { get; init; } = true;

    internal IReadOnlyDictionary<string, InputBindingDescriptor> KeybindOverrides { get; init; } =
        new Dictionary<string, InputBindingDescriptor>(StringComparer.Ordinal);

    internal bool PerfMonitoringEnabled { get; init; } = true;
    internal bool PerfAutoLogWarnings { get; init; } = true;

    /// <summary>供派生游戏自定义页签递增以触发脏态检测的轻量修订计数。</summary>
    internal int CustomSectionRevision { get; init; }

    /// <summary>创建隔离可变字典引用的独立草稿副本。</summary>
    internal SettingsDraftSnapshot DeepCopy() => this with
    {
        KeybindOverrides = new Dictionary<string, InputBindingDescriptor>(KeybindOverrides, StringComparer.Ordinal)
    };

    /// <summary>将所有数值字段规整至安全区间，非法或非数回落默认值。</summary>
    internal SettingsDraftSnapshot Clamp()
    {
        var res = ClampResolution(ResolutionWidth, ResolutionHeight);
        return this with
        {
            Language = GameText.NormalizeLocale(Language),
            WindowMode = Enum.IsDefined(WindowMode) ? WindowMode : DefaultWindowMode,
            ResolutionWidth = res.X,
            ResolutionHeight = res.Y,
            MaxFps = NormalizeMaxFps(MaxFps),
            UiScale = ClampUiScale(UiScale),
            TextScaleIndex = (int)UiTypography.NormalizePresetIndex(TextScaleIndex),
            MasterVolume = ClampLinear(MasterVolume, 1.0f),
            BgmVolume = ClampLinear(BgmVolume, 0.85f),
            AmbientVolume = ClampLinear(AmbientVolume, 0.85f),
            SfxVolume = ClampLinear(SfxVolume, 0.90f),
            UiVolume = ClampLinear(UiVolume, 1.0f),
            ScreenShakeScale = ClampLinear(ScreenShakeScale, 1.0f),
            KeybindOverrides = new Dictionary<string, InputBindingDescriptor>(KeybindOverrides, StringComparer.Ordinal)
        };
    }

    internal static Vector2I ClampResolution(int width, int height)
    {
        if (width < 960 || height < 540)
        {
            return new Vector2I(DefaultResolutionWidth, DefaultResolutionHeight);
        }

        return new Vector2I(Math.Clamp(width, 960, 3840), Math.Clamp(height, 540, 2160));
    }

    internal static int NormalizeMaxFps(int fps) => fps switch
    {
        <= 0 => 0,
        <= 60 => 60,
        <= 120 => 120,
        _ => 144
    };

    internal static float ClampUiScale(float scale) =>
        !float.IsFinite(scale) || scale <= 0.1f ? 1.0f : Math.Clamp(scale, MinUiScale, MaxUiScale);

    internal static float ClampLinear(float value, float fallback) =>
        float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : fallback;
}

/// <summary>
///     设置草稿值相等比较器：对浮点音量/缩放采用容差比对，并对快捷键覆盖表做深层键码比对。
/// </summary>
internal sealed class SettingsDraftEqualityComparer : IEqualityComparer<SettingsDraftSnapshot>
{
    private const float FloatEpsilon = 0.0005f;
    internal static readonly SettingsDraftEqualityComparer Instance = new();

    public bool Equals(SettingsDraftSnapshot? x, SettingsDraftSnapshot? y)
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        if (x is null || y is null)
        {
            return false;
        }

        return DisplayEquals(x, y) && AudioEquals(x, y) && AccessibilityEquals(x, y) &&
               x.PerfMonitoringEnabled == y.PerfMonitoringEnabled &&
               x.PerfAutoLogWarnings == y.PerfAutoLogWarnings &&
               x.CustomSectionRevision == y.CustomSectionRevision &&
               KeybindsEqual(x.KeybindOverrides, y.KeybindOverrides);
    }

    public int GetHashCode(SettingsDraftSnapshot obj) =>
        HashCode.Combine(obj.Language, obj.WindowMode, obj.ResolutionWidth, obj.ResolutionHeight, obj.VSync, obj.MaxFps, obj.MasterMuted, obj.CustomSectionRevision);

    private static bool DisplayEquals(SettingsDraftSnapshot x, SettingsDraftSnapshot y) =>
        string.Equals(x.Language, y.Language, StringComparison.Ordinal) &&
        x.WindowMode == y.WindowMode &&
        x.ResolutionWidth == y.ResolutionWidth &&
        x.ResolutionHeight == y.ResolutionHeight &&
        x.VSync == y.VSync &&
        x.MaxFps == y.MaxFps &&
        Approx(x.UiScale, y.UiScale) &&
        x.TextScaleIndex == y.TextScaleIndex &&
        x.ShowFpsCounter == y.ShowFpsCounter;

    private static bool AudioEquals(SettingsDraftSnapshot x, SettingsDraftSnapshot y) =>
        x.MasterMuted == y.MasterMuted &&
        Approx(x.MasterVolume, y.MasterVolume) &&
        Approx(x.BgmVolume, y.BgmVolume) &&
        Approx(x.AmbientVolume, y.AmbientVolume) &&
        Approx(x.SfxVolume, y.SfxVolume) &&
        Approx(x.UiVolume, y.UiVolume) &&
        x.MuteWhenUnfocused == y.MuteWhenUnfocused;

    private static bool AccessibilityEquals(SettingsDraftSnapshot x, SettingsDraftSnapshot y) =>
        x.ReducedMotion == y.ReducedMotion &&
        x.ReducedFlash == y.ReducedFlash &&
        Approx(x.ScreenShakeScale, y.ScreenShakeScale) &&
        x.HighContrast == y.HighContrast &&
        x.ShowDamageNumbers == y.ShowDamageNumbers &&
        x.EnableTypewriterText == y.EnableTypewriterText &&
        x.AutoPauseOnFocusLoss == y.AutoPauseOnFocusLoss;

    private static bool KeybindsEqual(
        IReadOnlyDictionary<string, InputBindingDescriptor> left,
        IReadOnlyDictionary<string, InputBindingDescriptor> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        foreach (var pair in left)
        {
            if (!right.TryGetValue(pair.Key, out var other) ||
                pair.Value.DeviceKind != other.DeviceKind ||
                pair.Value.BindingKind != other.BindingKind ||
                !string.Equals(pair.Value.Code, other.Code, StringComparison.Ordinal) ||
                !Nullable.Equals(pair.Value.AxisDirection, other.AxisDirection))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Approx(float a, float b) => MathF.Abs(a - b) <= FloatEpsilon;
}
