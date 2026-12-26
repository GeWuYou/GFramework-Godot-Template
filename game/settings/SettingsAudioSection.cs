using System.Globalization;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     音频设置页签：全局静音、五条独立音频总线（主/音乐/环境/音效/界面）实时预览与拖拽松手试听、失焦自动静音。
/// </summary>
internal sealed class SettingsAudioSection(
    Action<bool, float, float, float, float, float> onPreviewAudio,
    Action<AudioPreviewChannel> onAuditionChannel) : IGameSettingsSection
{
    private Action _markDirty = static () => { };
    private bool _syncing;

    private CheckButton _masterMuteToggle = null!;
    private Label _masterLabel = null!;
    private HSlider _masterSlider = null!;
    private Label _masterValueLabel = null!;
    private Label _musicLabel = null!;
    private HSlider _musicSlider = null!;
    private Label _musicValueLabel = null!;
    private Label _ambientLabel = null!;
    private HSlider _ambientSlider = null!;
    private Label _ambientValueLabel = null!;
    private Label _sfxLabel = null!;
    private HSlider _sfxSlider = null!;
    private Label _sfxValueLabel = null!;
    private Label _uiLabel = null!;
    private HSlider _uiSlider = null!;
    private Label _uiValueLabel = null!;
    private CheckButton _muteUnfocusedToggle = null!;

    public string SectionId => "audio";
    public int Order => SettingsSectionOrders.Audio;
    public string ResolveTabTitle() => GameText.Tr("l10n.settings.tab_audio");

    public Control BuildContent(Action markDirty)
    {
        _markDirty = markDirty;
        var box = SettingsRowFactory.CreatePageColumn();

        _masterMuteToggle = SettingsRowFactory.AddToggleRow(box, "MuteToggle", _ => OnAudioControlChanged());
        box.AddChild(new HSeparator());

        (_masterLabel, _masterSlider, _masterValueLabel) = AddVolumeRow(box, "MasterSlider", 100);
        (_musicLabel, _musicSlider, _musicValueLabel) = AddVolumeRow(box, "MusicSlider", 85);
        (_ambientLabel, _ambientSlider, _ambientValueLabel) = AddVolumeRow(box, "AmbientSlider", 85);
        (_sfxLabel, _sfxSlider, _sfxValueLabel) = AddVolumeRow(box, "SfxSlider", 90);
        (_uiLabel, _uiSlider, _uiValueLabel) = AddVolumeRow(box, "UiSlider", 100);

        _ambientSlider.DragEnded += _ => TriggerAudition(AudioPreviewChannel.Ambient);
        _sfxSlider.DragEnded += _ => TriggerAudition(AudioPreviewChannel.Sfx);
        _uiSlider.DragEnded += _ => TriggerAudition(AudioPreviewChannel.Ui);

        box.AddChild(new HSeparator());
        _muteUnfocusedToggle = SettingsRowFactory.AddToggleRow(box, "MuteUnfocusedToggle", _ =>
        {
            if (!_syncing)
            {
                _markDirty();
            }
        });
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

    public SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft) => draft with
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
        _masterMuteToggle.Text = GameText.Tr("l10n.common.settings_mute");
        _masterLabel.Text = GameText.Tr("l10n.common.settings_master_vol");
        _musicLabel.Text = GameText.Tr("l10n.common.settings_music_vol");
        _ambientLabel.Text = GameText.Tr("l10n.settings.ambient_vol");
        _sfxLabel.Text = GameText.Tr("l10n.common.settings_sfx_vol");
        _uiLabel.Text = GameText.Tr("l10n.common.settings_ui_vol");
        _muteUnfocusedToggle.Text = GameText.Tr("l10n.settings.mute_unfocused");
        _muteUnfocusedToggle.TooltipText = GameText.Tr("l10n.settings.tip_mute_unfocused");
    }

    private (Label Label, HSlider Slider, Label ValueLabel) AddVolumeRow(VBoxContainer box, string name, int initialPct)
    {
        Label valueLabel = null!;
        var row = SettingsRowFactory.AddSliderRow(box, name, 0, 100, 1, initialPct, raw =>
        {
            var pct = (int)Math.Round(raw, MidpointRounding.ToEven);
            valueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{pct}%");
            OnAudioControlChanged();
        });
        valueLabel = row.ValueLabel;
        valueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{initialPct}%");
        return row;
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
        _markDirty();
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
        valueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{pct}%");
    }
}
