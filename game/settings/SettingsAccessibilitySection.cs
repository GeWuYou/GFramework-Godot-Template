using GFramework.Game.Setting;
using GFramework.Godot.Generated;
using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     无障碍与舒适度设置页签：减少动态、减弱闪烁、震屏强度、高对比度、飘字开关、打字机显影与失焦自动暂停。
/// </summary>
internal sealed class SettingsAccessibilitySection : IGameSettingsSection<SettingsDraftSnapshot>
{
    private SettingsDraftController<SettingsDraftSnapshot>? _draft;
    private bool _syncing;

    private Label _visualHeader = null!;
    private HBoxContainer _reducedMotionRow = null!;
    private Label _reducedMotionLabel = null!;
    private CheckButton _reducedMotionToggle = null!;
    private HBoxContainer _reducedFlashRow = null!;
    private Label _reducedFlashLabel = null!;
    private CheckButton _reducedFlashToggle = null!;
    private HBoxContainer _screenShakeRow = null!;
    private Label _screenShakeLabel = null!;
    private HSlider _screenShakeSlider = null!;
    private Label _screenShakeValueLabel = null!;
    private HBoxContainer _highContrastRow = null!;
    private Label _highContrastLabel = null!;
    private CheckButton _highContrastToggle = null!;

    private Label _behaviorHeader = null!;
    private HBoxContainer _damageNumbersRow = null!;
    private Label _damageNumbersLabel = null!;
    private CheckButton _damageNumbersToggle = null!;
    private HBoxContainer _typewriterRow = null!;
    private Label _typewriterLabel = null!;
    private CheckButton _typewriterToggle = null!;
    private HBoxContainer _autoPauseFocusRow = null!;
    private Label _autoPauseFocusLabel = null!;
    private CheckButton _autoPauseFocusToggle = null!;

    public string SectionId => "accessibility";
    public int Order => SettingsSectionOrders.Accessibility;
    public string Title => GameText.Tr(LocalizationKeys.L10n.SettingsTabAccessibility);

    public Control BuildContent(SettingsRowFactory rows, SettingsDraftController<SettingsDraftSnapshot> draft)
    {
        _draft = draft;
        var box = SettingsSectionUiHelpers.CreatePageColumn();

        _visualHeader = rows.CreateSectionHeader(string.Empty);
        _visualHeader.Name = "AccessibilityVisualHeader";
        box.AddChild(_visualHeader);

        (_reducedMotionRow, _reducedMotionLabel, _reducedMotionToggle) = AddToggle(box, rows, "ReducedMotionToggle", false);
        (_reducedFlashRow, _reducedFlashLabel, _reducedFlashToggle) = AddToggle(box, rows, "ReducedFlashToggle", false);

        (_screenShakeRow, _screenShakeLabel, _screenShakeSlider, _screenShakeValueLabel) = rows.CreateSliderRow(new SettingsSliderRowSpec(
            Label: string.Empty,
            Min: 0,
            Max: 100,
            Step: 5,
            InitialValue: 100,
            OnChanged: _ => NotifyDirty(),
            ValueFormatter: static v => SettingsRowFactory.FormatPercentage(v / 100.0)));
        _screenShakeSlider.Name = "ScreenShakeSlider";
        _screenShakeValueLabel.ThemeTypeVariation = ThemeVariations.NumericHudLabel;
        box.AddChild(_screenShakeRow);

        (_highContrastRow, _highContrastLabel, _highContrastToggle) = AddToggle(box, rows, "HighContrastToggle", false);

        box.AddChild(new HSeparator());
        _behaviorHeader = rows.CreateSectionHeader(string.Empty);
        _behaviorHeader.Name = "AccessibilityBehaviorHeader";
        box.AddChild(_behaviorHeader);

        (_damageNumbersRow, _damageNumbersLabel, _damageNumbersToggle) = AddToggle(box, rows, "ShowDamageNumbersToggle", true);
        (_typewriterRow, _typewriterLabel, _typewriterToggle) = AddToggle(box, rows, "EnableTypewriterToggle", true);
        (_autoPauseFocusRow, _autoPauseFocusLabel, _autoPauseFocusToggle) = AddToggle(box, rows, "AutoPauseFocusToggle", true);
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

    public bool HandleCancelInput() => false;

    public SettingsDraftSnapshot ResetSectionToDefaults(SettingsDraftSnapshot currentDraft, SettingsDraftSnapshot defaultDraft) =>
        currentDraft with
        {
            ReducedMotion = defaultDraft.ReducedMotion,
            ReducedFlash = defaultDraft.ReducedFlash,
            ScreenShakeScale = defaultDraft.ScreenShakeScale,
            HighContrast = defaultDraft.HighContrast,
            ShowDamageNumbers = defaultDraft.ShowDamageNumbers,
            EnableTypewriterText = defaultDraft.EnableTypewriterText,
            AutoPauseOnFocusLoss = defaultDraft.AutoPauseOnFocusLoss
        };

    private SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft) => draft with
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
        _visualHeader.Text = GameText.Tr(LocalizationKeys.L10n.SettingsSectionVisualComfort);
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _reducedMotionRow, _reducedMotionLabel, _reducedMotionToggle,
            GameText.Tr(LocalizationKeys.L10n.SettingsReducedMotion), GameText.Tr(LocalizationKeys.L10n.SettingsTipReducedMotion));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _reducedFlashRow, _reducedFlashLabel, _reducedFlashToggle,
            GameText.Tr(LocalizationKeys.L10n.SettingsReducedFlash), GameText.Tr(LocalizationKeys.L10n.SettingsTipReducedFlash));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_screenShakeRow, _screenShakeLabel, _screenShakeSlider, GameText.Tr(LocalizationKeys.L10n.SettingsScreenShake));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _highContrastRow, _highContrastLabel, _highContrastToggle,
            GameText.Tr(LocalizationKeys.L10n.SettingsHighContrast), GameText.Tr(LocalizationKeys.L10n.SettingsTipHighContrast));

        _behaviorHeader.Text = GameText.Tr(LocalizationKeys.L10n.SettingsSectionGameplayAssist);
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_damageNumbersRow, _damageNumbersLabel, _damageNumbersToggle, GameText.Tr(LocalizationKeys.L10n.SettingsShowDamageNumbers));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(_typewriterRow, _typewriterLabel, _typewriterToggle, GameText.Tr(LocalizationKeys.L10n.SettingsEnableTypewriter));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _autoPauseFocusRow, _autoPauseFocusLabel, _autoPauseFocusToggle,
            GameText.Tr(LocalizationKeys.L10n.SettingsAutoPauseFocusLoss), GameText.Tr(LocalizationKeys.L10n.SettingsTipAutoPauseFocusLoss));
    }

    private (HBoxContainer Row, Label Label, CheckButton Toggle) AddToggle(
        VBoxContainer box,
        SettingsRowFactory rows,
        string name,
        bool initialValue)
    {
        var (row, label, toggle) = rows.CreateToggleRow(string.Empty, initialValue, _ => NotifyDirty());
        toggle.Name = name;
        box.AddChild(row);
        return (row, label, toggle);
    }

    private void NotifyDirty()
    {
        if (!_syncing && _draft is { HasActiveDraft: true })
        {
            _ = _draft.Update(WriteToDraft);
        }
    }
}
