using Godot;

namespace TemplateGame.Settings;

/// <summary>
///     标准系统设置分类页签排序权重约定；派生游戏可将专属玩法页签挂在 <see cref="Gameplay" />（30）槽位。
/// </summary>
public static class SettingsSectionOrders
{
    /// <summary>显示与视频页签。</summary>
    public const int Display = 10;

    /// <summary>音频与总线页签。</summary>
    public const int Audio = 20;

    /// <summary>预留给派生游戏专属玩法偏好的插槽位置。</summary>
    public const int Gameplay = 30;

    /// <summary>无障碍与辅助页签。</summary>
    public const int Accessibility = 40;

    /// <summary>快捷键重绑页签。</summary>
    public const int Controls = 50;

    /// <summary>性能监控与诊断导出页签。</summary>
    public const int Diagnostics = 60;
}

/// <summary>
///     可自定义重绑的动作元数据条目。
/// </summary>
/// <param name="ActionName">对应 <c>project.godot</c> 中的输入动作名（请使用生成的 <c>InputActions</c> 常量）。</param>
/// <param name="ResolveLabel">返回当前语言下动作展示名的委托（直接使用 <c>GameText.Tr</c> 以便静态本地化检查）。</param>
/// <param name="DefaultKey">默认逻辑键码。</param>
public readonly record struct RebindableActionSpec(string ActionName, Func<string> ResolveLabel, Key DefaultKey);

/// <summary>
///     单次诊断包导出结果。
/// </summary>
public readonly record struct SettingsDiagnosticsExportResult(bool Succeeded, string FilePath, string Message);

/// <summary>
///     设置页诊断操作桥接委托集合，由根宿主在配置阶段注入。
/// </summary>
internal sealed class SettingsDiagnosticsActions
{
    internal Func<SettingsDiagnosticsExportResult>? ExportBundle { get; init; }
    internal Action<Action<SettingsDiagnosticsExportResult>>? ExportBundleAsync { get; init; }
    internal Action<string>? OpenExportFolder { get; init; }
}

/// <summary>
///     可扩展的系统设置分类页签契约：模板内置标准页签与派生游戏专属页签均通过该接口接入 <see cref="SettingsModal" />。
/// </summary>
internal interface IGameSettingsSection
{
    /// <summary>稳定唯一页签标识符（用于节点命名与自动化测试定位）。</summary>
    string SectionId { get; }

    /// <summary>页签排列权重（参考 <see cref="SettingsSectionOrders" />）。</summary>
    int Order { get; }

    /// <summary>解析当前语言下的页签标题文案。</summary>
    string ResolveTabTitle();

    /// <summary>构造本页签的内容控件树并绑定脏态回调。</summary>
    Control BuildContent(Action markDirty);

    /// <summary>将指定设置草稿同步回本页签控件，不得触发额外脏标记。</summary>
    void SyncFromDraft(SettingsDraftSnapshot draft);

    /// <summary>将本页签当前编辑状态回写到草稿快照。</summary>
    SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft);

    /// <summary>在语言切换或打开弹窗时刷新本页签所有本地化文案。</summary>
    void RefreshLocalizedTexts();

    /// <summary>优先拦截取消/Esc 请求（例如快捷键页退出监听态）；返回 <see langword="true" /> 表示已消费。</summary>
    bool HandleCancelInput() => false;

    /// <summary>当切换到其他页签或弹窗收起时清理瞬态交互状态。</summary>
    void ResetTransientState()
    {
    }
}

/// <summary>
///     设置页通用行控件构建辅助器：保持所有分类页统一对齐间距、字号与控件质感，避免重复样板。
/// </summary>
internal static class SettingsRowFactory
{
    internal static VBoxContainer CreatePageColumn()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 12);
        return box;
    }

    internal static Label AddSectionHeader(VBoxContainer parent, string name)
    {
        var label = new Label
        {
            Name = name,
            ThemeTypeVariation = "SectionLabel",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        parent.AddChild(label);
        return label;
    }

    internal static (Label Label, OptionButton Option) AddOptionRow(
        VBoxContainer parent,
        string optionName,
        Action<long> onSelected)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 16);

        var label = new Label
        {
            CustomMinimumSize = new Vector2(220f, 0f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center
        };
        var option = new OptionButton
        {
            Name = optionName,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            CustomMinimumSize = new Vector2(240f, 34f),
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        option.ItemSelected += idx => onSelected(idx);

        row.AddChild(label);
        row.AddChild(option);
        parent.AddChild(row);
        return (label, option);
    }

    internal static (Label Label, HSlider Slider, Label ValueLabel) AddSliderRow(
        VBoxContainer parent,
        string sliderName,
        double min,
        double max,
        double step,
        double initialValue,
        Action<double> onChanged)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 14);

        var label = new Label
        {
            CustomMinimumSize = new Vector2(190f, 0f),
            VerticalAlignment = VerticalAlignment.Center
        };
        var slider = new HSlider
        {
            Name = sliderName,
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = initialValue,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        var valueLabel = new Label
        {
            CustomMinimumSize = new Vector2(56f, 0f),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            ThemeTypeVariation = "NumericHudLabel"
        };
        slider.ValueChanged += value => onChanged(value);

        row.AddChild(label);
        row.AddChild(slider);
        row.AddChild(valueLabel);
        parent.AddChild(row);
        return (label, slider, valueLabel);
    }

    internal static CheckButton AddToggleRow(VBoxContainer parent, string name, Action<bool> onToggled)
    {
        var toggle = new CheckButton
        {
            Name = name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        toggle.Toggled += pressed => onToggled(pressed);
        parent.AddChild(toggle);
        return toggle;
    }

    internal static void SetOptionTexts(OptionButton option, params string[] texts)
    {
        var selected = option.Selected;
        for (var i = 0; i < texts.Length && i < option.ItemCount; i++)
        {
            option.SetItemText(i, texts[i]);
        }

        if (selected >= 0 && selected < option.ItemCount)
        {
            option.Selected = selected;
        }
    }
}
