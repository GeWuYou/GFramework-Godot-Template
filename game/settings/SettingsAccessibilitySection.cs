using System.Globalization;
using Godot;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     无障碍与舒适度设置页签：减少动态、减弱闪烁、震屏强度、高对比度、飘字开关、打字机显影与失焦自动暂停。
/// </summary>
internal sealed class SettingsAccessibilitySection : IGameSettingsSection
{
    private Action _markDirty = static () => { };
    private bool _syncing;

    private Label _visualHeader = null!;
    private CheckButton _reducedMotionToggle = null!;
    private CheckButton _reducedFlashToggle = null!;
    private Label _screenShakeLabel = null!;
    private HSlider _screenShakeSlider = null!;
    private Label _screenShakeValueLabel = null!;
    private CheckButton _highContrastToggle = null!;

    private Label _behaviorHeader = null!;
    private CheckButton _damageNumbersToggle = null!;
    private CheckButton _typewriterToggle = null!;
    private CheckButton _autoPauseFocusToggle = null!;

    public string SectionId => "accessibility";
    public int Order => SettingsSectionOrders.Accessibility;
    public string ResolveTabTitle() => GameText.Tr("l10n.settings.tab_accessibility");

    public Control BuildContent(Action markDirty)
    {
        _markDirty = markDirty;
        var box = SettingsRowFactory.CreatePageColumn();

        _visualHeader = SettingsRowFactory.AddSectionHeader(box, "AccessibilityVisualHeader");
        _reducedMotionToggle = SettingsRowFactory.AddToggleRow(box, "ReducedMotionToggle", _ => NotifyDirty());
        _reducedFlashToggle = SettingsRowFactory.AddToggleRow(box, "ReducedFlashToggle", _ => NotifyDirty());

        (_screenShakeLabel, _screenShakeSlider, _screenShakeValueLabel) = SettingsRowFactory.AddSliderRow(
            box,
            "ScreenShakeSlider",
            0,
            100,
            5,
            100,
            val =>
            {
                _screenShakeValueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{(int)Math.Round(val, MidpointRounding.ToEven)}%");
                NotifyDirty();
            });

        _highContrastToggle = SettingsRowFactory.AddToggleRow(box, "HighContrastToggle", _ => NotifyDirty());

        box.AddChild(new HSeparator());
        _behaviorHeader = SettingsRowFactory.AddSectionHeader(box, "AccessibilityBehaviorHeader");
        _damageNumbersToggle = SettingsRowFactory.AddToggleRow(box, "ShowDamageNumbersToggle", _ => NotifyDirty());
        _typewriterToggle = SettingsRowFactory.AddToggleRow(box, "EnableTypewriterToggle", _ => NotifyDirty());
        _autoPauseFocusToggle = SettingsRowFactory.AddToggleRow(box, "AutoPauseFocusToggle", _ => NotifyDirty());
        return box;
    }

    public void SyncFromDraft(SettingsDraftSnapshot draft)
    {
        _syncing = true;
        try
        {
            _reducedMotionToggle.ButtonPressed = draft.ReducedMotion;
            _reducedFlashToggle.ButtonPressed = draft.ReducedFlash;
            var shakePct = Math.Clamp((int)Math.Round(draft.ScreenShakeScale * 100f, MidpointRounding.ToEven), 0, 100);
            _screenShakeSlider.Value = shakePct;
            _screenShakeValueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{shakePct}%");
            _highContrastToggle.ButtonPressed = draft.HighContrast;
            _damageNumbersToggle.ButtonPressed = draft.ShowDamageNumbers;
            _typewriterToggle.ButtonPressed = draft.EnableTypewriterText;
            _autoPauseFocusToggle.ButtonPressed = draft.AutoPauseOnFocusLoss;
        }
        finally
        {
            _syncing = false;
        }
    }

    public SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft) => draft with
    {
        ReducedMotion = _reducedMotionToggle.ButtonPressed,
        ReducedFlash = _reducedFlashToggle.ButtonPressed,
        ScreenShakeScale = Math.Clamp((float)Math.Round(_screenShakeSlider.Value, MidpointRounding.ToEven) / 100f, 0f, 1f),
        HighContrast = _highContrastToggle.ButtonPressed,
        ShowDamageNumbers = _damageNumbersToggle.ButtonPressed,
        EnableTypewriterText = _typewriterToggle.ButtonPressed,
        AutoPauseOnFocusLoss = _autoPauseFocusToggle.ButtonPressed
    };

    public void RefreshLocalizedTexts()
    {
        _visualHeader.Text = GameText.Tr("l10n.settings.section_visual_comfort");
        _reducedMotionToggle.Text = GameText.Tr("l10n.settings.reduced_motion");
        _reducedMotionToggle.TooltipText = GameText.Tr("l10n.settings.tip_reduced_motion");
        _reducedFlashToggle.Text = GameText.Tr("l10n.settings.reduced_flash");
        _reducedFlashToggle.TooltipText = GameText.Tr("l10n.settings.tip_reduced_flash");
        _screenShakeLabel.Text = GameText.Tr("l10n.settings.screen_shake");
        _highContrastToggle.Text = GameText.Tr("l10n.settings.high_contrast");
        _highContrastToggle.TooltipText = GameText.Tr("l10n.settings.tip_high_contrast");

        _behaviorHeader.Text = GameText.Tr("l10n.settings.section_gameplay_assist");
        _damageNumbersToggle.Text = GameText.Tr("l10n.settings.show_damage_numbers");
        _typewriterToggle.Text = GameText.Tr("l10n.settings.enable_typewriter");
        _autoPauseFocusToggle.Text = GameText.Tr("l10n.settings.auto_pause_focus_loss");
        _autoPauseFocusToggle.TooltipText = GameText.Tr("l10n.settings.tip_auto_pause_focus_loss");
    }

    private void NotifyDirty()
    {
        if (!_syncing)
        {
            _markDirty();
        }
    }
}
