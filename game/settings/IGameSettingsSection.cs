using GFramework.Godot.Generated;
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
///     针对 <see cref="SettingsRowFactory" /> 的轻量动态本地化与页面容器辅助方法。
/// </summary>
internal static class SettingsSectionUiHelpers
{
    internal static VBoxContainer CreatePageColumn() =>
        new() { ThemeTypeVariation = ThemeVariations.VBoxStandard, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

    internal static void SetRowTextAndTooltip(HBoxContainer row, Label label, Control control, string text, string? tooltip = null)
    {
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
