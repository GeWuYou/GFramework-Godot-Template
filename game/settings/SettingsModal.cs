using GFramework.Game.Abstractions.UI;
using GFramework.Game.Setting;
using GFramework.Godot.Generated;
using GFramework.Godot.UI;
using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     基于 <see cref="GodotSettingsModal" /> 装配的分类标签式系统设置弹窗：
///     复用框架提供的槽位模态壳、分段页签栏、安全滚动、4 秒恢复默认二次确认与三态未保存确认守卫。
/// </summary>
internal sealed partial class SettingsModal : Control, IUiActionTarget, IGodotUiInitialFocus, IGodotUiLifecycle
{
    private readonly List<ITemplateSettingsSection> _sections = [];
    private readonly SettingsDraftController<SettingsDraftSnapshot> _draftController = new(
        SettingsDraftEqualityComparer.Instance,
        static snapshot => snapshot.DeepCopy());
    private readonly UiSubscriptionScope _scope = new();

    private GameSettingsService _settings = null!;
    private GameAudioService _audio = null!;
    private SettingsControlsSection? _controlsSection;
    private SettingsDiagnosticsSection? _diagnosticsSection;
    private GodotSettingsModal? _modal;
    private bool _syncing;

    internal SettingsModal()
    {
        Name = "SettingsModal";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    internal bool IsOpen => Visible;
    internal bool IsListeningForKeybind => _controlsSection?.IsListening == true;
    internal bool HasUnsavedChanges => _modal?.HasUnsavedChanges == true;
    internal int TabCount => _modal?.TabCount ?? _sections.Count;
    internal PanelContainer CardForTest => _modal!.Card!;
    internal Button ApplyButtonForTest => _modal!.ApplyButton!;

    internal event Action? Opened;
    internal event Action? Closed;

    internal void Configure(
        GameSettingsService settings,
        GameAudioService audio,
        SettingsDiagnosticsActions? diagnosticsActions = null,
        IEnumerable<ITemplateSettingsSection>? customSections = null)
    {
        _settings = settings;
        _audio = audio;

        if (_modal is null)
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            BuildModal(customSections);
            _scope.AddRebindableAction(
                () => GameText.LocaleChanged += RefreshLocalizedTexts,
                () => GameText.LocaleChanged -= RefreshLocalizedTexts);
            _scope.BindToTreeLifecycle(this);
        }

        _diagnosticsSection?.SetActions(diagnosticsActions);
        RefreshLocalizedTexts();
    }

    internal void BindRouteContext(UiViewContext context) => _modal?.CloseRouteAsync = context.CloseAsync;

    internal void SetNextCloseRevertDraft(bool revertDraft) => _modal?.SetNextCloseRevertDraft(revertDraft);

    internal void SelectTab(int index)
    {
        ResetAllSectionTransients();
        _modal?.SelectTab(index);
    }

    /// <inheritdoc />
    public Control? GetInitialFocusControl() => _modal?.GetInitialFocusControl();

    /// <inheritdoc />
    public Task OpenAsync(CancellationToken cancellationToken = default) =>
        _modal?.OpenAsync(cancellationToken) ?? Task.CompletedTask;

    /// <inheritdoc />
    public Task CloseAsync(CancellationToken cancellationToken = default)
    {
        ResetAllSectionTransients();
        return _modal?.CloseAsync(cancellationToken) ?? Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool> HandleActionAsync(UiInputAction action, CancellationToken cancellationToken = default) =>
        _modal?.HandleActionAsync(action, cancellationToken) ?? Task.FromResult(false);

    private void BuildModal(IEnumerable<ITemplateSettingsSection>? customSections)
    {
        _sections.Clear();
        _controlsSection = new SettingsControlsSection(_settings, _audio);
        _diagnosticsSection = new SettingsDiagnosticsSection();
        _sections.Add(new SettingsDisplaySection(OnPreviewLocale));
        _sections.Add(new SettingsAudioSection(OnPreviewAudio, channel => _audio.PlaySliderPreview(channel)));
        _sections.Add(_controlsSection);
        _sections.Add(new SettingsAccessibilitySection());
        _sections.Add(_diagnosticsSection);
        if (customSections is not null)
        {
            _sections.AddRange(customSections);
        }

        _modal = new GodotSettingsModal(CreateSpec(), CreateTexts())
        {
            Name = "SettingsModalHost",
            ResetAllOverrideAsync = ct =>
            {
                ResetAllSectionTransients();
                return _settings.ResetAllToDefaultsAsync(ct);
            }
        };
        _modal.ConfigureDraft(
            _draftController,
            _settings.CaptureDraft,
            static () => new SettingsDraftSnapshot(),
            (snapshot, ct) =>
            {
                ResetAllSectionTransients();
                return _settings.ApplyDraftAsync(snapshot, ct);
            },
            RevertLivePreviewAsync);
        foreach (var section in _sections)
        {
            _modal.RegisterDraftSection(new TemplateSectionAdapter(section, CaptureDraftFromSections, () => _syncing, SetSyncing));
        }

        _modal.Opened += (_, _) => Opened?.Invoke();
        _modal.Closed += (_, _) => Closed?.Invoke();
        AddChild(_modal);
    }

    private GodotSettingsModalSpec CreateSpec() => new(
        PanelVariation: ThemeVariations.PanelElevated,
        BodyPanelVariation: ThemeVariations.PanelRecessed,
        RootBoxVariation: ThemeVariations.VBoxStandard,
        TabBarVariation: ThemeVariations.HBoxTight,
        TabButtonVariation: ThemeVariations.SegmentedButton,
        PageMarginVariation: ThemeVariations.SettingsPageMargin,
        FooterVariation: ThemeVariations.HBoxStandard,
        TitleVariation: ThemeVariations.TitleLabel,
        PrimaryButtonVariation: ThemeVariations.PrimaryButton,
        SecondaryButtonVariation: ThemeVariations.SecondaryButton,
        DangerButtonVariation: ThemeVariations.DangerButton,
        RowFactoryOptions: new SettingsRowFactoryOptions
        {
            LabelMinWidth = 200f,
            ControlMinWidth = 220f,
            SliderValueMinWidth = 56f,
            RowSeparation = 14,
            RowMinHeight = 36f,
            SectionHeaderVariation = ThemeVariations.SectionLabelName
        },
        AudioCuePlayer: _audio,
        ClickCueId: GameAudioService.UiClick,
        BackCueId: GameAudioService.UiBack,
        ConfirmDialogOptionsFactory: CreateUnsavedDialogOptions);

    private static GodotSettingsModalTexts CreateTexts() => new(
        Title: () => GameText.Tr(LocalizationKeys.L10n.CommonSettingsTitle),
        ResetAll: () => GameText.Tr(LocalizationKeys.L10n.SettingsResetAll),
        ResetAllConfirm: () => GameText.Tr(LocalizationKeys.L10n.SettingsResetAllConfirm),
        Apply: () => GameText.Tr(LocalizationKeys.L10n.CommonBtnSave),
        Close: () => GameText.Tr(LocalizationKeys.L10n.CommonBtnClose),
        UnsavedConfirmArgs: () => new ConfirmDialogArgs(
            Title: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedTitle),
            Message: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedBody),
            ConfirmText: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedSaveClose),
            CancelText: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedKeepEditing),
            IsDestructive: false,
            SecondaryText: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedDiscard)));

    private GodotConfirmDialogOptions CreateUnsavedDialogOptions() => new()
    {
        MinWidth = 460f,
        MaxWidth = 560f,
        ConfirmDebounceMs = 300,
        PanelThemeTypeVariation = ThemeVariations.PanelElevatedName,
        TitleThemeTypeVariation = ThemeVariations.SectionLabelName,
        MessageThemeTypeVariation = string.Empty,
        ConfirmButtonThemeTypeVariation = ThemeVariations.PrimaryButtonName,
        SecondaryButtonThemeTypeVariation = ThemeVariations.DangerButtonName,
        CancelButtonThemeTypeVariation = ThemeVariations.SecondaryButtonName,
        AudioCuePlayer = _audio,
        OpenCueId = GameAudioService.UiClick,
        ConfirmCueId = GameAudioService.UiClick,
        CancelCueId = GameAudioService.UiBack
    };

    private void OnPreviewLocale(string locale)
    {
        if (_syncing || !_draftController.HasActiveDraft)
        {
            return;
        }

        _ = _draftController.PreviewAsync(
            current => current with { Language = locale },
            static (draft, _) => { GameText.SetLocale(draft.Language); return Task.CompletedTask; });
        RefreshLocalizedTexts();
    }

    private void OnPreviewAudio(bool muted, float master, float bgm, float ambient, float sfx, float ui)
    {
        if (_syncing || !_draftController.HasActiveDraft)
        {
            return;
        }

        _ = _draftController.PreviewAsync(
            current => current with { MasterMuted = muted, MasterVolume = master, BgmVolume = bgm, AmbientVolume = ambient, SfxVolume = sfx, UiVolume = ui },
            (draft, _) => { _settings.PreviewAudio(draft.MasterMuted, draft.MasterVolume, draft.BgmVolume, draft.SfxVolume, draft.UiVolume, draft.AmbientVolume); return Task.CompletedTask; });
    }

    private Task RevertLivePreviewAsync(SettingsDraftSnapshot original, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _settings.PreviewAudio(original.MasterMuted, original.MasterVolume, original.BgmVolume, original.SfxVolume, original.UiVolume, original.AmbientVolume);
        GameText.SetLocale(original.Language);
        return Task.CompletedTask;
    }

    private SettingsDraftSnapshot CaptureDraftFromSections(SettingsDraftSnapshot current)
    {
        var draft = current;
        for (var i = 0; i < _sections.Count; i++)
        {
            draft = _sections[i].WriteToDraft(draft);
        }

        return draft;
    }

    private void SetSyncing(bool value) => _syncing = value;

    private void ResetAllSectionTransients()
    {
        for (var i = 0; i < _sections.Count; i++)
        {
            _sections[i].ResetTransientState();
        }
    }

    private void RefreshLocalizedTexts() => _modal?.RefreshLocalizedTexts();

    private sealed class TemplateSectionAdapter(
        ITemplateSettingsSection inner,
        Func<SettingsDraftSnapshot, SettingsDraftSnapshot> captureAll,
        Func<bool> isSyncing,
        Action<bool> setSyncing) : IGameSettingsSection<SettingsDraftSnapshot>
    {
        public string SectionId => inner.SectionId;
        public string Title => inner.ResolveTabTitle();
        public int Order => inner.Order;

        public Control BuildContent(SettingsRowFactory rows, SettingsDraftController<SettingsDraftSnapshot> draft) =>
            inner.BuildContent(rows, () => { if (!isSyncing() && draft.HasActiveDraft) { _ = draft.Update(captureAll); } });

        public void SyncFromDraft(SettingsDraftSnapshot draft)
        {
            setSyncing(true);
            try { inner.SyncFromDraft(draft); }
            finally { setSyncing(false); }
        }

        public void RefreshLocalizedTexts() => inner.RefreshLocalizedTexts();

        public bool HandleCancelInput()
        {
            if (inner.HandleCancelInput())
            {
                return true;
            }

            inner.ResetTransientState();
            return false;
        }

        public SettingsDraftSnapshot ResetSectionToDefaults(SettingsDraftSnapshot currentDraft, SettingsDraftSnapshot defaultDraft) => defaultDraft;
    }
}
