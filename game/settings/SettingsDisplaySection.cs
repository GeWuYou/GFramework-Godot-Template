using System.Globalization;
using GFramework.Game.Abstractions.Setting.Data;
using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Localization;
using TemplateGame.Presentation;

namespace TemplateGame.Settings;

/// <summary>
///     显示与视频设置页签：语言、窗口模式、分辨率、垂直同步、帧率上限、界面缩放、文字字号与帧率角标。
/// </summary>
internal sealed class SettingsDisplaySection(Action<string> onPreviewLocale) : ITemplateSettingsSection
{
    private Action _markDirty = static () => { };
    private bool _syncing;

    private HBoxContainer _languageRow = null!;
    private Label _languageLabel = null!;
    private OptionButton _languageOption = null!;
    private HBoxContainer _windowModeRow = null!;
    private Label _windowModeLabel = null!;
    private OptionButton _windowModeOption = null!;
    private HBoxContainer _resolutionRow = null!;
    private Label _resolutionLabel = null!;
    private OptionButton _resolutionOption = null!;
    private HBoxContainer _vsyncRow = null!;
    private Label _vsyncLabel = null!;
    private CheckButton _vsyncToggle = null!;
    private HBoxContainer _maxFpsRow = null!;
    private Label _maxFpsLabel = null!;
    private OptionButton _maxFpsOption = null!;
    private HBoxContainer _uiScaleRow = null!;
    private Label _uiScaleLabel = null!;
    private HSlider _uiScaleSlider = null!;
    private Label _uiScaleValueLabel = null!;
    private HBoxContainer _textSizeRow = null!;
    private Label _textSizeLabel = null!;
    private OptionButton _textSizeOption = null!;
    private HBoxContainer _showFpsRow = null!;
    private Label _showFpsLabel = null!;
    private CheckButton _showFpsToggle = null!;

    public string SectionId => "display";
    public int Order => SettingsSectionOrders.General;
    public string ResolveTabTitle() => GameText.Tr("l10n.settings.tab_display");

    public Control BuildContent(SettingsRowFactory rows, Action markDirty)
    {
        _markDirty = markDirty;
        var box = SettingsSectionUiHelpers.CreatePageColumn();
        BuildWindowRows(box, rows);
        box.AddChild(new HSeparator());
        BuildRenderingRows(box, rows);
        return box;
    }

    public void SyncFromDraft(SettingsDraftSnapshot draft)
    {
        _syncing = true;
        try
        {
            _languageOption.Selected = string.Equals(draft.Language, GameText.EnglishLocale, StringComparison.Ordinal) ? 1 : 0;
            _windowModeOption.Selected = (int)draft.WindowMode;
            _resolutionOption.Selected = FindResolutionIndex(draft.ResolutionWidth, draft.ResolutionHeight);
            _resolutionOption.Disabled = draft.WindowMode != WindowDisplayMode.Windowed;
            _vsyncToggle.ButtonPressed = draft.VSync;
            _maxFpsOption.Selected = FindMaxFpsIndex(draft.MaxFps);
            _uiScaleSlider.Value = draft.UiScale;
            _uiScaleValueLabel.Text = SettingsRowFactory.FormatPercentage(draft.UiScale);
            _textSizeOption.Selected = (int)UiTypography.NormalizePresetIndex(draft.TextScaleIndex);
            _showFpsToggle.ButtonPressed = draft.ShowFpsCounter;
        }
        finally
        {
            _syncing = false;
        }
    }

    public SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft)
    {
        var locale = _languageOption.Selected == 1 ? GameText.EnglishLocale : GameText.DefaultLocale;
        var windowMode = (WindowDisplayMode)Math.Clamp(_windowModeOption.Selected, 0, 2);
        var resIdx = Math.Clamp(_resolutionOption.Selected, 0, SettingsDraftSnapshot.SupportedResolutions.Count - 1);
        var res = SettingsDraftSnapshot.SupportedResolutions[resIdx];
        var fpsIdx = Math.Clamp(_maxFpsOption.Selected, 0, SettingsDraftSnapshot.SupportedMaxFps.Count - 1);

        return draft with
        {
            Language = locale,
            WindowMode = windowMode,
            ResolutionWidth = res.X,
            ResolutionHeight = res.Y,
            VSync = _vsyncToggle.ButtonPressed,
            MaxFps = SettingsDraftSnapshot.SupportedMaxFps[fpsIdx],
            UiScale = (float)_uiScaleSlider.Value,
            TextScaleIndex = Math.Clamp(_textSizeOption.Selected, 0, 2),
            ShowFpsCounter = _showFpsToggle.ButtonPressed
        };
    }

    public void RefreshLocalizedTexts()
    {
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_languageRow, _languageLabel, _languageOption, GameText.Tr("l10n.common.settings_language"));
        SettingsSectionUiHelpers.SetOptionTexts(_languageOption, GameText.Tr("l10n.common.lang_zh"), GameText.Tr("l10n.common.lang_en"));

        SettingsSectionUiHelpers.SetRowTextAndTooltip(_windowModeRow, _windowModeLabel, _windowModeOption, GameText.Tr("l10n.settings.window_mode"));
        SettingsSectionUiHelpers.SetOptionTexts(
            _windowModeOption,
            GameText.Tr("l10n.settings.window_mode_windowed"),
            GameText.Tr("l10n.settings.window_mode_borderless"),
            GameText.Tr("l10n.settings.window_mode_fullscreen"));

        SettingsSectionUiHelpers.SetRowTextAndTooltip(_resolutionRow, _resolutionLabel, _resolutionOption, GameText.Tr("l10n.settings.resolution"));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_vsyncRow, _vsyncLabel, _vsyncToggle, GameText.Tr("l10n.common.settings_vsync"));

        SettingsSectionUiHelpers.SetRowTextAndTooltip(_maxFpsRow, _maxFpsLabel, _maxFpsOption, GameText.Tr("l10n.settings.max_fps"));
        SettingsSectionUiHelpers.SetOptionTexts(
            _maxFpsOption,
            GameText.Tr("l10n.settings.fps_unlimited"),
            GameText.Fmt("l10n.settings.fps_cap_value", 60),
            GameText.Fmt("l10n.settings.fps_cap_value", 120),
            GameText.Fmt("l10n.settings.fps_cap_value", 144));

        SettingsSectionUiHelpers.SetRowTextAndTooltip(_uiScaleRow, _uiScaleLabel, _uiScaleSlider, GameText.Tr("l10n.settings.ui_scale"));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_textSizeRow, _textSizeLabel, _textSizeOption, GameText.Tr("l10n.settings.text_size"));
        SettingsSectionUiHelpers.SetOptionTexts(
            _textSizeOption,
            GameText.Tr("l10n.settings.text_size_standard"),
            GameText.Tr("l10n.settings.text_size_large"),
            GameText.Tr("l10n.settings.text_size_extra_large"));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_showFpsRow, _showFpsLabel, _showFpsToggle, GameText.Tr("l10n.common.settings_show_fps"));
    }

    private void BuildWindowRows(VBoxContainer box, SettingsRowFactory rows)
    {
        (_languageRow, _languageLabel, _languageOption) = AddOptionRow(box, rows, "LanguageOption", [string.Empty, string.Empty], OnLanguageSelected);
        (_windowModeRow, _windowModeLabel, _windowModeOption) = AddOptionRow(box, rows, "WindowModeOption", [string.Empty, string.Empty, string.Empty], OnWindowModeSelected);

        var resItems = SettingsDraftSnapshot.SupportedResolutions
            .Select(static r => string.Create(CultureInfo.InvariantCulture, $"{r.X} × {r.Y}"))
            .ToArray();
        (_resolutionRow, _resolutionLabel, _resolutionOption) = AddOptionRow(box, rows, "ResolutionOption", resItems, _ => NotifyDirty());
    }

    private void BuildRenderingRows(VBoxContainer box, SettingsRowFactory rows)
    {
        (_vsyncRow, _vsyncLabel, _vsyncToggle) = rows.CreateToggleRow(string.Empty, initialValue: true, _ => NotifyDirty());
        _vsyncToggle.Name = "VSyncToggle";
        box.AddChild(_vsyncRow);

        var fpsPlaceholders = new string[SettingsDraftSnapshot.SupportedMaxFps.Count];
        Array.Fill(fpsPlaceholders, string.Empty);
        (_maxFpsRow, _maxFpsLabel, _maxFpsOption) = AddOptionRow(box, rows, "MaxFpsOption", fpsPlaceholders, _ => NotifyDirty());

        (_uiScaleRow, _uiScaleLabel, _uiScaleSlider, _uiScaleValueLabel) = rows.CreateSliderRow(new SettingsSliderRowSpec(
            Label: string.Empty,
            Min: SettingsDraftSnapshot.MinUiScale,
            Max: SettingsDraftSnapshot.MaxUiScale,
            Step: 0.05,
            InitialValue: 1.0,
            OnChanged: _ => NotifyDirty(),
            ValueFormatter: SettingsRowFactory.FormatPercentage));
        _uiScaleSlider.Name = "UiScaleSlider";
        _uiScaleValueLabel.ThemeTypeVariation = "NumericHudLabel";
        box.AddChild(_uiScaleRow);

        (_textSizeRow, _textSizeLabel, _textSizeOption) = AddOptionRow(box, rows, "TextSizeOption", [string.Empty, string.Empty, string.Empty], _ => NotifyDirty());

        (_showFpsRow, _showFpsLabel, _showFpsToggle) = rows.CreateToggleRow(string.Empty, initialValue: false, _ => NotifyDirty());
        _showFpsToggle.Name = "ShowFpsToggle";
        box.AddChild(_showFpsRow);
    }

    private static (HBoxContainer Row, Label Label, OptionButton Option) AddOptionRow(
        VBoxContainer parent,
        SettingsRowFactory rows,
        string name,
        IReadOnlyList<string> items,
        Action<int> onSelected)
    {
        var (row, label, option) = rows.CreateOptionRow(string.Empty, items, 0, onSelected);
        option.Name = name;
        option.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        option.ClipText = true;
        option.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        parent.AddChild(row);
        return (row, label, option);
    }

    private void OnLanguageSelected(int index)
    {
        if (_syncing)
        {
            return;
        }

        var locale = index == 1 ? GameText.EnglishLocale : GameText.DefaultLocale;
        onPreviewLocale(locale);
        _markDirty();
    }

    private void OnWindowModeSelected(int index)
    {
        _resolutionOption.Disabled = index != (int)WindowDisplayMode.Windowed;
        NotifyDirty();
    }

    private void NotifyDirty()
    {
        if (!_syncing)
        {
            _markDirty();
        }
    }

    private static int FindResolutionIndex(int width, int height)
    {
        for (var i = 0; i < SettingsDraftSnapshot.SupportedResolutions.Count; i++)
        {
            var r = SettingsDraftSnapshot.SupportedResolutions[i];
            if (r.X == width && r.Y == height)
            {
                return i;
            }
        }

        return 0;
    }

    private static int FindMaxFpsIndex(int fps)
    {
        for (var i = 0; i < SettingsDraftSnapshot.SupportedMaxFps.Count; i++)
        {
            if (SettingsDraftSnapshot.SupportedMaxFps[i] == fps)
            {
                return i;
            }
        }

        return 0;
    }
}
