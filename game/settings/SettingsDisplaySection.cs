using System.Globalization;
using GFramework.Game.Abstractions.Setting.Data;
using GFramework.Game.Setting;
using GFramework.Godot.Generated;
using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Localization;
using TemplateGame.Presentation;

namespace TemplateGame.Settings;

/// <summary>
///     显示与视频设置页签：语言、窗口模式、分辨率、垂直同步、帧率上限、界面缩放、文字字号与帧率角标。
/// </summary>
internal sealed class SettingsDisplaySection(Action<string> onPreviewLocale) : IGameSettingsSection<SettingsDraftSnapshot>
{
    private SettingsDraftController<SettingsDraftSnapshot>? _draft;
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
    public string Title => GameText.Tr(LocalizationKeys.L10n.SettingsTabDisplay);

    public Control BuildContent(SettingsRowFactory rows, SettingsDraftController<SettingsDraftSnapshot> draft)
    {
        _draft = draft;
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

    public bool HandleCancelInput() => false;

    public SettingsDraftSnapshot ResetSectionToDefaults(SettingsDraftSnapshot currentDraft, SettingsDraftSnapshot defaultDraft) =>
        currentDraft with
        {
            Language = defaultDraft.Language,
            WindowMode = defaultDraft.WindowMode,
            ResolutionWidth = defaultDraft.ResolutionWidth,
            ResolutionHeight = defaultDraft.ResolutionHeight,
            VSync = defaultDraft.VSync,
            MaxFps = defaultDraft.MaxFps,
            UiScale = defaultDraft.UiScale,
            TextScaleIndex = defaultDraft.TextScaleIndex,
            ShowFpsCounter = defaultDraft.ShowFpsCounter
        };

    private SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft)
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
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_languageRow, _languageLabel, _languageOption, GameText.Tr(LocalizationKeys.L10n.CommonSettingsLanguage));
        SettingsSectionUiHelpers.SetOptionTexts(_languageOption, GameText.Tr(LocalizationKeys.L10n.CommonLangZh), GameText.Tr(LocalizationKeys.L10n.CommonLangEn));

        SettingsSectionUiHelpers.SetRowTextAndTooltip(_windowModeRow, _windowModeLabel, _windowModeOption, GameText.Tr(LocalizationKeys.L10n.SettingsWindowMode));
        SettingsSectionUiHelpers.SetOptionTexts(
            _windowModeOption,
            GameText.Tr(LocalizationKeys.L10n.SettingsWindowModeWindowed),
            GameText.Tr(LocalizationKeys.L10n.SettingsWindowModeBorderless),
            GameText.Tr(LocalizationKeys.L10n.SettingsWindowModeFullscreen));

        SettingsSectionUiHelpers.SetRowTextAndTooltip(_resolutionRow, _resolutionLabel, _resolutionOption, GameText.Tr(LocalizationKeys.L10n.SettingsResolution));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_vsyncRow, _vsyncLabel, _vsyncToggle, GameText.Tr(LocalizationKeys.L10n.CommonSettingsVsync));

        SettingsSectionUiHelpers.SetRowTextAndTooltip(_maxFpsRow, _maxFpsLabel, _maxFpsOption, GameText.Tr(LocalizationKeys.L10n.SettingsMaxFps));
        SettingsSectionUiHelpers.SetOptionTexts(
            _maxFpsOption,
            GameText.Tr(LocalizationKeys.L10n.SettingsFpsUnlimited),
            GameText.Fmt(LocalizationKeys.L10n.SettingsFpsCapValue, 60),
            GameText.Fmt(LocalizationKeys.L10n.SettingsFpsCapValue, 120),
            GameText.Fmt(LocalizationKeys.L10n.SettingsFpsCapValue, 144));

        SettingsSectionUiHelpers.SetRowTextAndTooltip(_uiScaleRow, _uiScaleLabel, _uiScaleSlider, GameText.Tr(LocalizationKeys.L10n.SettingsUiScale));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_textSizeRow, _textSizeLabel, _textSizeOption, GameText.Tr(LocalizationKeys.L10n.SettingsTextSize));
        SettingsSectionUiHelpers.SetOptionTexts(
            _textSizeOption,
            GameText.Tr(LocalizationKeys.L10n.SettingsTextSizeStandard),
            GameText.Tr(LocalizationKeys.L10n.SettingsTextSizeLarge),
            GameText.Tr(LocalizationKeys.L10n.SettingsTextSizeExtraLarge));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_showFpsRow, _showFpsLabel, _showFpsToggle, GameText.Tr(LocalizationKeys.L10n.CommonSettingsShowFps));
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
        _uiScaleValueLabel.ThemeTypeVariation = ThemeVariations.NumericHudLabel;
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
        NotifyDirty();
    }

    private void OnWindowModeSelected(int index)
    {
        _resolutionOption.Disabled = index != (int)WindowDisplayMode.Windowed;
        NotifyDirty();
    }

    private void NotifyDirty()
    {
        if (!_syncing && _draft is { HasActiveDraft: true })
        {
            _ = _draft.Update(WriteToDraft);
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
