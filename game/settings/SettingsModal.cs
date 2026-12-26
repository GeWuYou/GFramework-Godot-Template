using System.Globalization;
using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     全屏居中系统设置弹窗：提供音频滑块、静音/垂直同步/帧率角标开关、实时语言切换与保存/回滚闭环。
/// </summary>
internal sealed partial class SettingsModal : Control
{
    private readonly record struct VolumeRow(Label Title, HSlider Slider, Label Value);

    private GameSettingsService _settings = null!;
    private GameAudioService _audio = null!;
    private SettingsModalDraft _initialDraft = new();
    private SettingsModalDraft _draft = new();
    private bool _built;
    private bool _syncing;

    private Label _titleLabel = null!;
    private Label _languageLabel = null!;
    private VolumeRow _masterRow;
    private VolumeRow _musicRow;
    private VolumeRow _sfxRow;
    private VolumeRow _uiRow;
    private CheckBox _muteCheck = null!;
    private CheckBox _vsyncCheck = null!;
    private CheckBox _showFpsCheck = null!;
    private Button _languageButton = null!;
    private Button _saveButton = null!;
    private Button _closeButton = null!;

    internal SettingsModal() => Visible = false;

    internal bool IsOpen => Visible;

    internal void Configure(GameSettingsService settings, GameAudioService audio)
    {
        _settings = settings;
        _audio = audio;
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        GameText.LocaleChanged += RefreshLocalizedTexts;
        if (!_built) { BuildUi(); }
        RefreshLocalizedTexts();
        GodotUiAudioBinder.MarkCustomClick(_closeButton);
        GodotUiAudioBinder.AttachTree(this, _audio);
    }

    public override void _ExitTree()
    {
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        base._ExitTree();
    }

    internal void Open()
    {
        if (!_built) { BuildUi(); }
        _initialDraft = _settings.CaptureDraft();
        _draft = _initialDraft.Clone();
        SyncControlsFromDraft();
        RefreshLocalizedTexts();
        Visible = true;
        MoveToFront();
    }

    internal void Close(bool revertDraft = true)
    {
        if (!Visible) { return; }
        if (revertDraft)
        {
            _settings.PreviewAudio(_initialDraft.MasterMuted, _initialDraft.MasterVolume,
                _initialDraft.BgmVolume, _initialDraft.SfxVolume, _initialDraft.UiVolume);
            GameText.SetLocale(_initialDraft.Language);
        }

        Visible = false;
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey { Pressed: true, Echo: false } key) { return; }
        if (key.IsActionPressed(InputActions.CancelAction) || key.IsActionPressed(InputActions.PauseMenu))
        {
            _audio.Play(UiCue.Back);
            Close(revertDraft: true);
            GetViewport()?.SetInputAsHandled();
        }
    }

    private void BuildUi()
    {
        _built = true;
        Name = "SettingsModal";
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var dimmer = new ColorRect { Name = "SettingsDimmer", Color = new Color(0.02f, 0.03f, 0.05f, 0.78f), MouseFilter = MouseFilterEnum.Stop };
        dimmer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dimmer);

        var center = new CenterContainer { Name = "SettingsCenter", MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { Name = "SettingsCard", CustomMinimumSize = new Vector2(560f, 0f) };
        center.AddChild(card);

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 12);
        card.AddChild(root);

        _titleLabel = new Label
        {
            Name = "SettingsTitle",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "TitleLabel"
        };
        root.AddChild(_titleLabel);
        root.AddChild(new HSeparator());
        BuildAudioSection(root);
        root.AddChild(new HSeparator());
        BuildDisplaySection(root);
        root.AddChild(new HSeparator());
        BuildFooter(root);
    }

    private void BuildAudioSection(VBoxContainer parent)
    {
        _masterRow = AddSliderRow(parent, "MasterSlider", v => { _draft.MasterVolume = v; PreviewAudioDraft(); });
        _musicRow = AddSliderRow(parent, "MusicSlider", v => { _draft.BgmVolume = v; PreviewAudioDraft(); });
        _sfxRow = AddSliderRow(parent, "SfxSlider", v => { _draft.SfxVolume = v; PreviewAudioDraft(); });
        _uiRow = AddSliderRow(parent, "UiSlider", v => { _draft.UiVolume = v; PreviewAudioDraft(); });
        _muteCheck = CreateCheckBox(parent, "MuteCheckBox", pressed => { _draft.MasterMuted = pressed; PreviewAudioDraft(); });
    }

    private void BuildDisplaySection(VBoxContainer parent)
    {
        _vsyncCheck = CreateCheckBox(parent, "VSyncCheckBox", pressed => _draft.VSync = pressed);
        _showFpsCheck = CreateCheckBox(parent, "ShowFpsCheckBox", pressed => _draft.ShowFpsCounter = pressed);

        var langRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        langRow.AddThemeConstantOverride("separation", 12);
        parent.AddChild(langRow);

        _languageLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center };
        _languageButton = new Button { Name = "LanguageToggleButton", CustomMinimumSize = new Vector2(140f, 36f) };
        _languageButton.Pressed += OnToggleLanguagePressed;
        langRow.AddChild(_languageLabel);
        langRow.AddChild(_languageButton);
    }

    private void BuildFooter(VBoxContainer parent)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 12);
        parent.AddChild(row);

        _closeButton = new Button { Name = "SettingsCloseButton", CustomMinimumSize = new Vector2(120f, 38f) };
        _closeButton.Pressed += () => { _audio.Play(UiCue.Back); Close(revertDraft: true); };
        _saveButton = new Button { Name = "SettingsSaveButton", CustomMinimumSize = new Vector2(120f, 38f) };
        _saveButton.Pressed += OnSavePressed;
        row.AddChild(_closeButton);
        row.AddChild(_saveButton);
    }

    private CheckBox CreateCheckBox(VBoxContainer parent, string name, Action<bool> onChanged)
    {
        var check = new CheckBox { Name = name };
        check.Toggled += pressed => { if (!_syncing) { onChanged(pressed); } };
        parent.AddChild(check);
        return check;
    }

    private VolumeRow AddSliderRow(VBoxContainer parent, string name, Action<float> onChanged)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 12);
        parent.AddChild(row);

        var title = new Label { CustomMinimumSize = new Vector2(140f, 0f), VerticalAlignment = VerticalAlignment.Center };
        var slider = new HSlider { Name = name, MinValue = 0, MaxValue = 100, Step = 1, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var valueLabel = new Label { CustomMinimumSize = new Vector2(52f, 0f), HorizontalAlignment = HorizontalAlignment.Right };
        slider.ValueChanged += raw =>
        {
            var pct = (int)Math.Round(raw, MidpointRounding.ToEven);
            valueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{pct}%");
            if (!_syncing) { onChanged(pct / 100f); }
        };
        row.AddChild(title);
        row.AddChild(slider);
        row.AddChild(valueLabel);
        return new VolumeRow(title, slider, valueLabel);
    }

    private void OnToggleLanguagePressed()
    {
        _draft.Language = string.Equals(_draft.Language, GameText.EnglishLocale, StringComparison.Ordinal)
            ? GameText.DefaultLocale
            : GameText.EnglishLocale;
        GameText.SetLocale(_draft.Language);
        RefreshLocalizedTexts();
    }

    private void OnSavePressed()
    {
        _settings.ApplyAndSave(_draft);
        _initialDraft = _settings.CaptureDraft();
        Close(revertDraft: false);
    }

    private void PreviewAudioDraft() =>
        _settings.PreviewAudio(_draft.MasterMuted, _draft.MasterVolume, _draft.BgmVolume, _draft.SfxVolume, _draft.UiVolume);

    private void SyncControlsFromDraft()
    {
        _syncing = true;
        try
        {
            SetSliderPercent(_masterRow, _draft.MasterVolume);
            SetSliderPercent(_musicRow, _draft.BgmVolume);
            SetSliderPercent(_sfxRow, _draft.SfxVolume);
            SetSliderPercent(_uiRow, _draft.UiVolume);
            _muteCheck.ButtonPressed = _draft.MasterMuted;
            _vsyncCheck.ButtonPressed = _draft.VSync;
            _showFpsCheck.ButtonPressed = _draft.ShowFpsCounter;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void RefreshLocalizedTexts()
    {
        if (!_built) { return; }
        _titleLabel.Text = GameText.Tr("l10n.common.settings_title");
        _masterRow.Title.Text = GameText.Tr("l10n.common.settings_master_vol");
        _musicRow.Title.Text = GameText.Tr("l10n.common.settings_music_vol");
        _sfxRow.Title.Text = GameText.Tr("l10n.common.settings_sfx_vol");
        _uiRow.Title.Text = GameText.Tr("l10n.common.settings_ui_vol");
        _muteCheck.Text = GameText.Tr("l10n.common.settings_mute");
        _vsyncCheck.Text = GameText.Tr("l10n.common.settings_vsync");
        _showFpsCheck.Text = GameText.Tr("l10n.common.settings_show_fps");
        _languageLabel.Text = GameText.Tr("l10n.common.settings_language");
        var isEnglish = string.Equals(_draft.Language, GameText.EnglishLocale, StringComparison.Ordinal);
        _languageButton.Text = GameText.Tr(isEnglish ? "l10n.common.lang_en" : "l10n.common.lang_zh");
        _saveButton.Text = GameText.Tr("l10n.common.btn_save");
        _closeButton.Text = GameText.Tr("l10n.common.btn_close");
    }

    private static void SetSliderPercent(VolumeRow row, float linear)
    {
        var pct = Math.Clamp((int)Math.Round(linear * 100f, MidpointRounding.ToEven), 0, 100);
        row.Slider.Value = pct;
        row.Value.Text = string.Create(CultureInfo.InvariantCulture, $"{pct}%");
    }
}
