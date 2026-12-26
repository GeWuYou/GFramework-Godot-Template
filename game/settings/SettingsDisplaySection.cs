using System.Globalization;
using GFramework.Game.Abstractions.Setting.Data;
using Godot;
using TemplateGame.Localization;
using TemplateGame.Presentation;

namespace TemplateGame.Settings;

/// <summary>
///     显示与视频设置页签：语言、窗口模式、分辨率、垂直同步、帧率上限、界面缩放、文字字号与帧率角标。
/// </summary>
internal sealed class SettingsDisplaySection(Action<string> onPreviewLocale) : IGameSettingsSection
{
    private Action _markDirty = static () => { };
    private bool _syncing;

    private Label _languageLabel = null!;
    private OptionButton _languageOption = null!;
    private Label _windowModeLabel = null!;
    private OptionButton _windowModeOption = null!;
    private Label _resolutionLabel = null!;
    private OptionButton _resolutionOption = null!;
    private CheckButton _vsyncToggle = null!;
    private Label _maxFpsLabel = null!;
    private OptionButton _maxFpsOption = null!;
    private Label _uiScaleLabel = null!;
    private HSlider _uiScaleSlider = null!;
    private Label _uiScaleValueLabel = null!;
    private Label _textSizeLabel = null!;
    private OptionButton _textSizeOption = null!;
    private CheckButton _showFpsToggle = null!;

    public string SectionId => "display";
    public int Order => SettingsSectionOrders.Display;
    public string ResolveTabTitle() => GameText.Tr("l10n.settings.tab_display");

    public Control BuildContent(Action markDirty)
    {
        _markDirty = markDirty;
        var box = SettingsRowFactory.CreatePageColumn();
        BuildWindowRows(box);
        box.AddChild(new HSeparator());
        BuildRenderingRows(box);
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
            _uiScaleValueLabel.Text = FormatPercent(draft.UiScale);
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
        _languageLabel.Text = GameText.Tr("l10n.common.settings_language");
        SettingsRowFactory.SetOptionTexts(_languageOption, GameText.Tr("l10n.common.lang_zh"), GameText.Tr("l10n.common.lang_en"));

        _windowModeLabel.Text = GameText.Tr("l10n.settings.window_mode");
        SettingsRowFactory.SetOptionTexts(
            _windowModeOption,
            GameText.Tr("l10n.settings.window_mode_windowed"),
            GameText.Tr("l10n.settings.window_mode_borderless"),
            GameText.Tr("l10n.settings.window_mode_fullscreen"));

        _resolutionLabel.Text = GameText.Tr("l10n.settings.resolution");
        _vsyncToggle.Text = GameText.Tr("l10n.common.settings_vsync");

        _maxFpsLabel.Text = GameText.Tr("l10n.settings.max_fps");
        SettingsRowFactory.SetOptionTexts(
            _maxFpsOption,
            GameText.Tr("l10n.settings.fps_unlimited"),
            GameText.Fmt("l10n.settings.fps_cap_value", 60),
            GameText.Fmt("l10n.settings.fps_cap_value", 120),
            GameText.Fmt("l10n.settings.fps_cap_value", 144));

        _uiScaleLabel.Text = GameText.Tr("l10n.settings.ui_scale");
        _textSizeLabel.Text = GameText.Tr("l10n.settings.text_size");
        SettingsRowFactory.SetOptionTexts(
            _textSizeOption,
            GameText.Tr("l10n.settings.text_size_standard"),
            GameText.Tr("l10n.settings.text_size_large"),
            GameText.Tr("l10n.settings.text_size_extra_large"));
        _showFpsToggle.Text = GameText.Tr("l10n.common.settings_show_fps");
    }

    private void BuildWindowRows(VBoxContainer box)
    {
        (_languageLabel, _languageOption) = SettingsRowFactory.AddOptionRow(box, "LanguageOption", OnLanguageSelected);
        _languageOption.AddItem(string.Empty, 0);
        _languageOption.AddItem(string.Empty, 1);

        (_windowModeLabel, _windowModeOption) = SettingsRowFactory.AddOptionRow(box, "WindowModeOption", OnWindowModeSelected);
        _windowModeOption.AddItem(string.Empty, (int)WindowDisplayMode.Windowed);
        _windowModeOption.AddItem(string.Empty, (int)WindowDisplayMode.BorderlessFullscreen);
        _windowModeOption.AddItem(string.Empty, (int)WindowDisplayMode.ExclusiveFullscreen);

        (_resolutionLabel, _resolutionOption) = SettingsRowFactory.AddOptionRow(box, "ResolutionOption", _ => NotifyDirty());
        for (var i = 0; i < SettingsDraftSnapshot.SupportedResolutions.Count; i++)
        {
            var r = SettingsDraftSnapshot.SupportedResolutions[i];
            _resolutionOption.AddItem(string.Create(CultureInfo.InvariantCulture, $"{r.X} × {r.Y}"), i);
        }
    }

    private void BuildRenderingRows(VBoxContainer box)
    {
        _vsyncToggle = SettingsRowFactory.AddToggleRow(box, "VSyncToggle", _ => NotifyDirty());

        (_maxFpsLabel, _maxFpsOption) = SettingsRowFactory.AddOptionRow(box, "MaxFpsOption", _ => NotifyDirty());
        for (var i = 0; i < SettingsDraftSnapshot.SupportedMaxFps.Count; i++)
        {
            _maxFpsOption.AddItem(string.Empty, i);
        }

        (_uiScaleLabel, _uiScaleSlider, _uiScaleValueLabel) = SettingsRowFactory.AddSliderRow(
            box,
            "UiScaleSlider",
            SettingsDraftSnapshot.MinUiScale,
            SettingsDraftSnapshot.MaxUiScale,
            0.05,
            1.0,
            val =>
            {
                _uiScaleValueLabel.Text = FormatPercent(val);
                NotifyDirty();
            });

        (_textSizeLabel, _textSizeOption) = SettingsRowFactory.AddOptionRow(box, "TextSizeOption", _ => NotifyDirty());
        _textSizeOption.AddItem(string.Empty, (int)UiTextSizePreset.Standard);
        _textSizeOption.AddItem(string.Empty, (int)UiTextSizePreset.Large);
        _textSizeOption.AddItem(string.Empty, (int)UiTextSizePreset.ExtraLarge);

        _showFpsToggle = SettingsRowFactory.AddToggleRow(box, "ShowFpsToggle", _ => NotifyDirty());
    }

    private void OnLanguageSelected(long index)
    {
        if (_syncing)
        {
            return;
        }

        var locale = index == 1 ? GameText.EnglishLocale : GameText.DefaultLocale;
        onPreviewLocale(locale);
        _markDirty();
    }

    private void OnWindowModeSelected(long index)
    {
        _resolutionOption.Disabled = index != (long)WindowDisplayMode.Windowed;
        NotifyDirty();
    }

    private void NotifyDirty()
    {
        if (!_syncing)
        {
            _markDirty();
        }
    }

    private static string FormatPercent(double value) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(value * 100.0, MidpointRounding.ToEven)}%");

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
