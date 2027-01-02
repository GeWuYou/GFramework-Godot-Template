using GFramework.Game.Setting;
using GFramework.Godot.Generated;
using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     音频设置页签：全局静音、五条独立音频总线（主/音乐/环境/音效/界面）实时预览与拖拽松手试听、失焦自动静音。
/// </summary>
internal sealed class SettingsAudioSection(
    Action<bool, float, float, float, float, float> onPreviewAudio,
    Action<AudioPreviewChannel> onAuditionChannel) : IGameSettingsSection<SettingsDraftSnapshot>
{
    private SettingsDraftController<SettingsDraftSnapshot>? _draft;
    private bool _syncing;

    private HBoxContainer _masterMuteRow = null!;
    private Label _masterMuteLabel = null!;
    private CheckButton _masterMuteToggle = null!;
    private HBoxContainer _masterRow = null!;
    private Label _masterLabel = null!;
    private HSlider _masterSlider = null!;
    private Label _masterValueLabel = null!;
    private HBoxContainer _musicRow = null!;
    private Label _musicLabel = null!;
    private HSlider _musicSlider = null!;
    private Label _musicValueLabel = null!;
    private HBoxContainer _ambientRow = null!;
    private Label _ambientLabel = null!;
    private HSlider _ambientSlider = null!;
    private Label _ambientValueLabel = null!;
    private HBoxContainer _sfxRow = null!;
    private Label _sfxLabel = null!;
    private HSlider _sfxSlider = null!;
    private Label _sfxValueLabel = null!;
    private HBoxContainer _uiRow = null!;
    private Label _uiLabel = null!;
    private HSlider _uiSlider = null!;
    private Label _uiValueLabel = null!;
    private HBoxContainer _muteUnfocusedRow = null!;
    private Label _muteUnfocusedLabel = null!;
    private CheckButton _muteUnfocusedToggle = null!;

    public string SectionId => "audio";
    public int Order => SettingsSectionOrders.Audio;
    public string Title => GameText.Tr(LocalizationKeys.L10n.SettingsTabAudio);

    public Control BuildContent(SettingsRowFactory rows, SettingsDraftController<SettingsDraftSnapshot> draft)
    {
        _draft = draft;
        var box = SettingsSectionUiHelpers.CreatePageColumn();

        (_masterMuteRow, _masterMuteLabel, _masterMuteToggle) = rows.CreateToggleRow(string.Empty, initialValue: false, _ => OnAudioControlChanged());
        _masterMuteToggle.Name = "MuteToggle";
        box.AddChild(_masterMuteRow);
        box.AddChild(new HSeparator());

        (_masterRow, _masterLabel, _masterSlider, _masterValueLabel) = AddVolumeRow(box, rows, "MasterSlider", 100);
        (_musicRow, _musicLabel, _musicSlider, _musicValueLabel) = AddVolumeRow(box, rows, "MusicSlider", 85);
        (_ambientRow, _ambientLabel, _ambientSlider, _ambientValueLabel) = AddVolumeRow(box, rows, "AmbientSlider", 85);
        (_sfxRow, _sfxLabel, _sfxSlider, _sfxValueLabel) = AddVolumeRow(box, rows, "SfxSlider", 90);
        (_uiRow, _uiLabel, _uiSlider, _uiValueLabel) = AddVolumeRow(box, rows, "UiSlider", 100);

        _ambientSlider.DragEnded += _ => TriggerAudition(AudioPreviewChannel.Ambient);
        _sfxSlider.DragEnded += _ => TriggerAudition(AudioPreviewChannel.Sfx);
        _uiSlider.DragEnded += _ => TriggerAudition(AudioPreviewChannel.Ui);

        box.AddChild(new HSeparator());
        (_muteUnfocusedRow, _muteUnfocusedLabel, _muteUnfocusedToggle) = rows.CreateToggleRow(string.Empty, initialValue: true, _ => NotifyDirty());
        _muteUnfocusedToggle.Name = "MuteUnfocusedToggle";
        box.AddChild(_muteUnfocusedRow);
        return box;
    }

    public void SyncFromDraft(SettingsDraftSnapshot draft)
    {
        _syncing = true;
        try
        {
            _masterMuteToggle.ButtonPressed = draft.MasterMuted;
            SetSliderPercent(_masterSlider, _masterValueLabel, draft.MasterVolume);
            SetSliderPercent(_musicSlider, _musicValueLabel, draft.BgmVolume);
            SetSliderPercent(_ambientSlider, _ambientValueLabel, draft.AmbientVolume);
            SetSliderPercent(_sfxSlider, _sfxValueLabel, draft.SfxVolume);
            SetSliderPercent(_uiSlider, _uiValueLabel, draft.UiVolume);
            _muteUnfocusedToggle.ButtonPressed = draft.MuteWhenUnfocused;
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
            MasterMuted = defaultDraft.MasterMuted,
            MasterVolume = defaultDraft.MasterVolume,
            BgmVolume = defaultDraft.BgmVolume,
            AmbientVolume = defaultDraft.AmbientVolume,
            SfxVolume = defaultDraft.SfxVolume,
            UiVolume = defaultDraft.UiVolume,
            MuteWhenUnfocused = defaultDraft.MuteWhenUnfocused
        };

    private SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft) => draft with
    {
        MasterMuted = _masterMuteToggle.ButtonPressed,
        MasterVolume = ReadLinear(_masterSlider),
        BgmVolume = ReadLinear(_musicSlider),
        AmbientVolume = ReadLinear(_ambientSlider),
        SfxVolume = ReadLinear(_sfxSlider),
        UiVolume = ReadLinear(_uiSlider),
        MuteWhenUnfocused = _muteUnfocusedToggle.ButtonPressed
    };

    public void RefreshLocalizedTexts()
    {
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_masterMuteRow, _masterMuteLabel, _masterMuteToggle, GameText.Tr(LocalizationKeys.L10n.CommonSettingsMute));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_masterRow, _masterLabel, _masterSlider, GameText.Tr(LocalizationKeys.L10n.CommonSettingsMasterVol));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_musicRow, _musicLabel, _musicSlider, GameText.Tr(LocalizationKeys.L10n.CommonSettingsMusicVol));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_ambientRow, _ambientLabel, _ambientSlider, GameText.Tr(LocalizationKeys.L10n.SettingsAmbientVol));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_sfxRow, _sfxLabel, _sfxSlider, GameText.Tr(LocalizationKeys.L10n.CommonSettingsSfxVol));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_uiRow, _uiLabel, _uiSlider, GameText.Tr(LocalizationKeys.L10n.CommonSettingsUiVol));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _muteUnfocusedRow,
            _muteUnfocusedLabel,
            _muteUnfocusedToggle,
            GameText.Tr(LocalizationKeys.L10n.SettingsMuteUnfocused),
            GameText.Tr(LocalizationKeys.L10n.SettingsTipMuteUnfocused));
    }

    private (HBoxContainer Row, Label Label, HSlider Slider, Label ValueLabel) AddVolumeRow(
        VBoxContainer box,
        SettingsRowFactory rows,
        string name,
        int initialPct)
    {
        var (row, label, slider, valueLabel) = rows.CreateSliderRow(new SettingsSliderRowSpec(
            Label: string.Empty,
            Min: 0,
            Max: 100,
            Step: 1,
            InitialValue: initialPct,
            OnChanged: _ => OnAudioControlChanged(),
            ValueFormatter: static v => SettingsRowFactory.FormatPercentage(v / 100.0)));
        slider.Name = name;
        valueLabel.ThemeTypeVariation = ThemeVariations.NumericHudLabel;
        box.AddChild(row);
        return (row, label, slider, valueLabel);
    }

    private void OnAudioControlChanged()
    {
        if (_syncing)
        {
            return;
        }

        onPreviewAudio(
            _masterMuteToggle.ButtonPressed,
            ReadLinear(_masterSlider),
            ReadLinear(_musicSlider),
            ReadLinear(_ambientSlider),
            ReadLinear(_sfxSlider),
            ReadLinear(_uiSlider));
        NotifyDirty();
    }

    private void NotifyDirty()
    {
        if (!_syncing && _draft is { HasActiveDraft: true })
        {
            _ = _draft.Update(WriteToDraft);
        }
    }

    private void TriggerAudition(AudioPreviewChannel channel)
    {
        if (_syncing || _masterMuteToggle.ButtonPressed)
        {
            return;
        }

        onAuditionChannel(channel);
    }

    private static float ReadLinear(HSlider slider) =>
        Math.Clamp((float)Math.Round(slider.Value, MidpointRounding.ToEven) / 100f, 0f, 1f);

    private static void SetSliderPercent(HSlider slider, Label valueLabel, float linear)
    {
        var pct = Math.Clamp((int)Math.Round(linear * 100f, MidpointRounding.ToEven), 0, 100);
        slider.Value = pct;
        valueLabel.Text = SettingsRowFactory.FormatPercentage(pct / 100.0);
    }
}
