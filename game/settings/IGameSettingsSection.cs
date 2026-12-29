using GFramework.Godot.UI.Settings;
using Godot;

namespace TemplateGame.Settings;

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
///     可扩展的系统设置分类页签契约：模板内置标准页签与派生游戏专属页签均通过该接口接入 <see cref="SettingsModal" />，
///     页签排序复用 <see cref="SettingsSectionOrders" />，行控件构建复用 <see cref="SettingsRowFactory" />。
/// </summary>
internal interface ITemplateSettingsSection
{
    /// <summary>稳定唯一页签标识符（用于节点命名与自动化测试定位）。</summary>
    string SectionId { get; }

    /// <summary>页签排列权重（参考 <see cref="SettingsSectionOrders" />）。</summary>
    int Order { get; }

    /// <summary>解析当前语言下的页签标题文案。</summary>
    string ResolveTabTitle();

    /// <summary>使用共享 <see cref="SettingsRowFactory" /> 构造本页签的内容控件树并绑定脏态回调。</summary>
    Control BuildContent(SettingsRowFactory rows, Action markDirty);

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
///     针对 <see cref="SettingsRowFactory" /> 的轻量动态本地化与页面容器辅助方法。
/// </summary>
internal static class SettingsSectionUiHelpers
{
    internal static VBoxContainer CreatePageColumn()
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 12);
        return box;
    }

    internal static Label GetRowLabel(HBoxContainer row) => row.GetChild<Label>(0);

    internal static void SetRowTextAndTooltip(HBoxContainer row, Control control, string text, string? tooltip = null)
    {
        var label = GetRowLabel(row);
        label.Text = text;
        if (tooltip is not null)
        {
            row.TooltipText = tooltip;
            label.TooltipText = tooltip;
            control.TooltipText = tooltip;
        }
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
