using GFramework.Godot.Generated;
using GFramework.Godot.Typography;
using Godot;

namespace TemplateGame.Presentation;

/// <summary>
///     模板语义字号角色。
/// </summary>
public enum UiFontRole
{
    /// <summary>正文与通用控件默认字号。</summary>
    Body = 0,

    /// <summary>弹窗与页面标题字号。</summary>
    Title = 1,

    /// <summary>主菜单展示大标题字号。</summary>
    HeroTitle = 2,

    /// <summary>分组小标题字号。</summary>
    Section = 3,

    /// <summary>辅助说明与次要提示字号。</summary>
    Muted = 4,

    /// <summary>等宽数字与角标字号。</summary>
    NumericHud = 5
}

/// <summary>
///     全局文字缩放档位（标准 / 大号 / 超大）。
/// </summary>
public enum UiTextSizePreset
{
    /// <summary>默认标准字号。</summary>
    Standard = 0,

    /// <summary>大号字号。</summary>
    Large = 1,

    /// <summary>超大高可读性字号。</summary>
    ExtraLarge = 2
}

/// <summary>
///     基于 <see cref="GodotTextScaleCoordinator{TRole, TPreset}" /> 的全局字号缩放门面：
///     统一驱动活跃主题与已登记控件的实时字号切换，所有档位字号均不低于 12px。
/// </summary>
public static class UiTypography
{
    private static readonly StringName ThemeTokensType = new("ThemeTokens");

    private static readonly (StringName ThemeType, UiFontRole Role)[] ScaledThemeTypes =
    [
        (new StringName("Label"), UiFontRole.Body),
        (new StringName("Button"), UiFontRole.Body),
        (new StringName("CheckButton"), UiFontRole.Body),
        (new StringName("CheckBox"), UiFontRole.Body),
        (new StringName("OptionButton"), UiFontRole.Body),
        (new StringName("PopupMenu"), UiFontRole.Body),
        (ThemeVariations.PrimaryButton, UiFontRole.Body),
        (ThemeVariations.SecondaryButton, UiFontRole.Body),
        (ThemeVariations.DangerButton, UiFontRole.Body),
        (ThemeVariations.MenuSecondaryButton, UiFontRole.Body),
        (ThemeVariations.MenuSecondaryButtonCompact, UiFontRole.Body),
        (ThemeVariations.SegmentedButton, UiFontRole.Body),
        (ThemeVariations.CompactSecondaryButton, UiFontRole.Muted),
        (ThemeVariations.TitleLabel, UiFontRole.Title),
        (ThemeVariations.HeroTitleLabel, UiFontRole.HeroTitle),
        (ThemeVariations.SectionLabel, UiFontRole.Section),
        (ThemeVariations.MutedLabel, UiFontRole.Muted),
        (ThemeVariations.NumericHudLabel, UiFontRole.NumericHud)
    ];

    private static readonly GodotTextScaleCoordinator<UiFontRole, UiTextSizePreset> Coordinator = new(
        UiTextSizePreset.Standard,
        UiFontRole.Body,
        ResolveSizeCore,
        NormalizePreset,
        scaledThemeTypes: ScaledThemeTypes);

    /// <summary>获取当前生效的全局文字档位。</summary>
    public static UiTextSizePreset CurrentPreset => Coordinator.CurrentPreset;

    /// <summary>当全局文字档位发生实际变更后触发。</summary>
    public static event EventHandler? TextSizeChanged
    {
        add => Coordinator.TextSizeChanged += value;
        remove => Coordinator.TextSizeChanged -= value;
    }

    /// <summary>将档位枚举规范化至已定义值，非法值回落标准字号。</summary>
    public static UiTextSizePreset NormalizePreset(UiTextSizePreset preset) =>
        Enum.IsDefined(preset) ? preset : UiTextSizePreset.Standard;

    /// <summary>将持久化整型索引规范化至合法字号档位。</summary>
    public static UiTextSizePreset NormalizePresetIndex(int index) =>
        NormalizePreset((UiTextSizePreset)Math.Clamp(index, (int)UiTextSizePreset.Standard, (int)UiTextSizePreset.ExtraLarge));

    /// <summary>解析当前档位下指定语义角色的像素字号。</summary>
    public static int ResolveSize(UiFontRole role) => Coordinator.ResolveSize(role);

    /// <summary>解析指定档位与语义角色的像素字号。</summary>
    public static int ResolveSize(UiFontRole role, UiTextSizePreset preset) => Coordinator.ResolveSize(role, preset);

    /// <summary>解析主题声明的正文字体令牌（由源生成 <see cref="ThemeFonts" /> 强类型绑定），缺失时回退至默认字体。</summary>
    public static Font? ResolveBodyFont(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.HasThemeFont(ThemeFonts.Body, ThemeTokensType)
            ? control.GetThemeFont(ThemeFonts.Body, ThemeTokensType)
            : control.GetThemeDefaultFont();
    }

    /// <summary>为单个控件应用语义字号并自动追踪后续档位变化。</summary>
    public static void Apply(Control control, UiFontRole role) => Coordinator.Apply(control, role);

    /// <summary>按枚举档位切换全局文字缩放并刷新活跃主题。</summary>
    public static void SetPreset(UiTextSizePreset preset, bool applyToSceneTree = true) =>
        Coordinator.SetPreset(preset, applyToSceneTree);

    /// <summary>按整型档位索引切换全局文字缩放并刷新活跃主题。</summary>
    public static void SetPresetIndex(int index, bool applyToSceneTree = true) =>
        Coordinator.SetPreset(NormalizePresetIndex(index), applyToSceneTree);

    private static int ResolveSizeCore(UiFontRole role, UiTextSizePreset preset)
    {
        var baseSize = role switch
        {
            UiFontRole.HeroTitle => 40,
            UiFontRole.Title => 24,
            UiFontRole.Section => 15,
            UiFontRole.Muted => 13,
            UiFontRole.NumericHud => 14,
            _ => 16
        };

        var bonus = preset switch
        {
            UiTextSizePreset.Large => 2,
            UiTextSizePreset.ExtraLarge => 4,
            _ => 0
        };

        return Math.Max(12, baseSize + bonus);
    }
}
