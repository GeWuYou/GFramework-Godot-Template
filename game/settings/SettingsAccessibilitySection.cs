using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     无障碍与舒适度设置页签：减少动态、减弱闪烁、震屏强度、高对比度、飘字开关、打字机显影与失焦自动暂停。
/// </summary>
internal sealed class SettingsAccessibilitySection : ITemplateSettingsSection
{
    private Action _markDirty = static () => { };
    private bool _syncing;

    private Label _visualHeader = null!;
    private HBoxContainer _reducedMotionRow = null!;
    private CheckButton _reducedMotionToggle = null!;
    private HBoxContainer _reducedFlashRow = null!;
    private CheckButton _reducedFlashToggle = null!;
    private HBoxContainer _screenShakeRow = null!;
    private HSlider _screenShakeSlider = null!;
    private Label _screenShakeValueLabel = null!;
    private HBoxContainer _highContrastRow = null!;
    private CheckButton _highContrastToggle = null!;

    private Label _behaviorHeader = null!;
    private HBoxContainer _damageNumbersRow = null!;
    private CheckButton _damageNumbersToggle = null!;
    private HBoxContainer _typewriterRow = null!;
    private CheckButton _typewriterToggle = null!;
    private HBoxContainer _autoPauseFocusRow = null!;
    private CheckButton _autoPauseFocusToggle = null!;

    public string SectionId => "accessibility";
    public int Order => SettingsSectionOrders.Accessibility;
    public string ResolveTabTitle() => GameText.Tr("l10n.settings.tab_accessibility");

    public Control BuildContent(SettingsRowFactory rows, Action markDirty)
    {
        _markDirty = markDirty;
        var box = SettingsSectionUiHelpers.CreatePageColumn();

        _visualHeader = rows.CreateSectionHeader(string.Empty);
        _visualHeader.Name = "AccessibilityVisualHeader";
        box.AddChild(_visualHeader);

        (_reducedMotionRow, _reducedMotionToggle) = AddToggle(box, rows, "ReducedMotionToggle", false);
        (_reducedFlashRow, _reducedFlashToggle) = AddToggle(box, rows, "ReducedFlashToggle", false);

        (_screenShakeRow, _screenShakeSlider, _screenShakeValueLabel) = rows.CreateSliderRow(new SettingsSliderRowSpec(
            Label: string.Empty,
            Min: 0,
            Max: 100,
            Step: 5,
            InitialValue: 100,
            OnChanged: _ => NotifyDirty(),
            ValueFormatter: static v => SettingsRowFactory.FormatPercentage(v / 100.0)));
        _screenShakeSlider.Name = "ScreenShakeSlider";
        _screenShakeValueLabel.ThemeTypeVariation = "NumericHudLabel";
        box.AddChild(_screenShakeRow);

        (_highContrastRow, _highContrastToggle) = AddToggle(box, rows, "HighContrastToggle", false);

        box.AddChild(new HSeparator());
        _behaviorHeader = rows.CreateSectionHeader(string.Empty);
        _behaviorHeader.Name = "AccessibilityBehaviorHeader";
        box.AddChild(_behaviorHeader);

        (_damageNumbersRow, _damageNumbersToggle) = AddToggle(box, rows, "ShowDamageNumbersToggle", true);
        (_typewriterRow, _typewriterToggle) = AddToggle(box, rows, "EnableTypewriterToggle", true);
        (_autoPauseFocusRow, _autoPauseFocusToggle) = AddToggle(box, rows, "AutoPauseFocusToggle", true);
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
            _screenShakeValueLabel.Text = SettingsRowFactory.FormatPercentage(shakePct / 100.0);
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
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _reducedMotionRow, _reducedMotionToggle,
            GameText.Tr("l10n.settings.reduced_motion"), GameText.Tr("l10n.settings.tip_reduced_motion"));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _reducedFlashRow, _reducedFlashToggle,
            GameText.Tr("l10n.settings.reduced_flash"), GameText.Tr("l10n.settings.tip_reduced_flash"));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_screenShakeRow, _screenShakeSlider, GameText.Tr("l10n.settings.screen_shake"));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _highContrastRow, _highContrastToggle,
            GameText.Tr("l10n.settings.high_contrast"), GameText.Tr("l10n.settings.tip_high_contrast"));

        _behaviorHeader.Text = GameText.Tr("l10n.settings.section_gameplay_assist");
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_damageNumbersRow, _damageNumbersToggle, GameText.Tr("l10n.settings.show_damage_numbers"));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_typewriterRow, _typewriterToggle, GameText.Tr("l10n.settings.enable_typewriter"));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _autoPauseFocusRow, _autoPauseFocusToggle,
            GameText.Tr("l10n.settings.auto_pause_focus_loss"), GameText.Tr("l10n.settings.tip_auto_pause_focus_loss"));
    }

    private (HBoxContainer Row, CheckButton Toggle) AddToggle(
        VBoxContainer box,
        SettingsRowFactory rows,
        string name,
        bool initialValue)
    {
        var (row, toggle) = rows.CreateToggleRow(string.Empty, initialValue, _ => NotifyDirty());
        toggle.Name = name;
        box.AddChild(row);
        return (row, toggle);
    }

    private void NotifyDirty()
    {
        if (!_syncing)
        {
            _markDirty();
        }
    }
}
