using GFramework.Game.Abstractions.UI;
using GFramework.Game.Setting;
using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using GFramework.Godot.UI;
using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     可扩展分类标签式系统设置弹窗：通过 <see cref="IUiService" /> 保留路由托管，
///     复用 <see cref="SettingsRowFactory" />、<see cref="GodotRebindRow" />、<see cref="SettingsDraftController{TDraft}" />
///     与三态 <see cref="GodotConfirmDialog" /> 实现实时预览、脏态高亮、未保存确认守卫与 4 秒恢复默认二次确认。
/// </summary>
internal sealed partial class SettingsModal : Control, IUiActionTarget, IGodotUiInitialFocus, IGodotUiLifecycle
{
    private static readonly Vector2 IdealCardSize = new(740f, 596f);
    private const float ViewportMargin = 48f;
    private const float ResetConfirmWindowSeconds = 4.0f;

    private readonly List<ITemplateSettingsSection> _sections = [];
    private readonly List<Button> _tabButtons = [];
    private readonly List<Control> _tabPages = [];
    private readonly SettingsDraftController<SettingsDraftSnapshot> _draftController = new(
        SettingsDraftEqualityComparer.Instance,
        static snapshot => snapshot.DeepCopy());
    private readonly SettingsRowFactory _rowFactory = new(new SettingsRowFactoryOptions
    {
        LabelMinWidth = 200f,
        ControlMinWidth = 220f,
        SliderValueMinWidth = 56f,
        RowSeparation = 14,
        RowMinHeight = 36f,
        SectionHeaderVariation = "SectionLabel"
    });

    private GameSettingsService _settings = null!;
    private GameAudioService _audio = null!;
    private SettingsControlsSection? _controlsSection;
    private SettingsDiagnosticsSection? _diagnosticsSection;
    private Func<CancellationToken, Task<UiOperationResult>>? _closeRouteAsync;
    private CancellationTokenSource? _unsavedDialogCts;
    private Viewport? _viewport;
    private PanelContainer _card = null!;
    private Label _titleLabel = null!;
    private HBoxContainer _tabBarRow = null!;
    private PanelContainer _tabBodyPanel = null!;
    private Button _resetAllButton = null!;
    private Button _closeButton = null!;
    private Button _applyButton = null!;

    private bool _built;
    private bool _syncing;
    private bool _revertDraftOnClose = true;
    private int _activeTab;
    private bool _confirmResetPending;
    private float _confirmResetRemaining;

    internal SettingsModal() => Visible = false;

    internal bool IsOpen => Visible;
    internal bool IsListeningForKeybind => _controlsSection?.IsListening == true;
    internal bool HasUnsavedChanges => _draftController.HasActiveDraft && _draftController.IsDirty;
    internal int TabCount => _sections.Count;
    internal PanelContainer CardForTest => _card;
    internal Button ApplyButtonForTest => _applyButton;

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
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        GameText.LocaleChanged += RefreshLocalizedTexts;

        if (!_built)
        {
            RegisterDefaultSections(customSections);
            BuildUi();
        }

        _diagnosticsSection?.SetActions(diagnosticsActions);
        RefreshLocalizedTexts();
        GodotUiAudioBinder.MarkCustomClick(_closeButton);
        GodotUiAudioBinder.AttachTree(this, _audio);
    }

    internal void BindRouteContext(UiViewContext context) => _closeRouteAsync = context.CloseAsync;

    internal void SetNextCloseRevertDraft(bool revertDraft) => _revertDraftOnClose = revertDraft;

    /// <inheritdoc />
    public Control? GetInitialFocusControl() =>
        _tabButtons.Count > 0 ? _tabButtons[Math.Clamp(_activeTab, 0, _tabButtons.Count - 1)] : _closeButton;

    /// <inheritdoc />
    public Task OpenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_built)
        {
            RegisterDefaultSections(customSections: null);
            BuildUi();
        }

        _revertDraftOnClose = true;
        _draftController.BeginEdit(_settings.CaptureDraft());
        SyncSectionsFromCurrentDraft();
        ResetConfirmAllState();
        SelectTab(0);
        RefreshLocalizedTexts();
        UpdateApplyButtonState();
        ClampCardToViewport();
        _ = GodotUiMotion.AnimatePopup(_card);
        Opened?.Invoke();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task CloseAsync(CancellationToken cancellationToken = default)
    {
        CancelAllSectionTransients();
        ResetConfirmAllState();
        CancelUnsavedDialog();
        var shouldRevert = _revertDraftOnClose;
        _revertDraftOnClose = true;
        if (shouldRevert && _draftController.HasActiveDraft)
        {
            await _draftController.CancelAsync(RevertLivePreviewAsync, cancellationToken).ConfigureAwait(true);
        }

        Closed?.Invoke();
    }

    /// <inheritdoc />
    public Task<bool> HandleActionAsync(UiInputAction action, CancellationToken cancellationToken = default)
    {
        if (action != UiInputAction.Cancel)
        {
            return Task.FromResult(false);
        }

        if (_unsavedDialogCts is not null)
        {
            CancelUnsavedDialog();
            return Task.FromResult(true);
        }

        if (_activeTab >= 0 && _activeTab < _sections.Count && _sections[_activeTab].HandleCancelInput())
        {
            _audio.Play(UiCue.Back);
            return Task.FromResult(true);
        }

        if (_draftController.HasActiveDraft && _draftController.IsDirty)
        {
            _ = ShowUnsavedChangesDialogAsync();
            return Task.FromResult(true);
        }

        _audio.Play(UiCue.Back);
        return Task.FromResult(false);
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_confirmResetPending)
        {
            return;
        }

        _confirmResetRemaining -= (float)delta;
        if (_confirmResetRemaining <= 0f)
        {
            ResetConfirmAllState();
        }
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        CancelUnsavedDialog();
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        Resized -= ClampCardToViewport;
        if (_viewport is not null && IsInstanceValid(_viewport))
        {
            _viewport.SizeChanged -= ClampCardToViewport;
        }

        base._ExitTree();
    }

    /// <summary>切换到指定索引的分类页签。</summary>
    internal void SelectTab(int index)
    {
        if (_tabPages.Count == 0)
        {
            return;
        }

        CancelAllSectionTransients();
        ResetConfirmAllState();
        _activeTab = Math.Clamp(index, 0, _tabPages.Count - 1);
        for (var i = 0; i < _tabPages.Count; i++)
        {
            _tabPages[i].Visible = i == _activeTab;
            _tabButtons[i].ButtonPressed = i == _activeTab;
        }
    }

    private void RegisterDefaultSections(IEnumerable<ITemplateSettingsSection>? customSections)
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

        _sections.Sort(static (a, b) => a.Order.CompareTo(b.Order));
    }

    private void OnSectionDirty()
    {
        if (_syncing || !_draftController.HasActiveDraft)
        {
            return;
        }

        _ = _draftController.Update(CaptureDraftFromSections);
        UpdateApplyButtonState();
    }

    private void OnPreviewLocale(string locale)
    {
        if (_syncing || !_draftController.HasActiveDraft)
        {
            return;
        }

        _ = _draftController.PreviewAsync(
            current => current with { Language = locale },
            static (draft, _) =>
            {
                GameText.SetLocale(draft.Language);
                return Task.CompletedTask;
            });
        RefreshLocalizedTexts();
    }

    private void OnPreviewAudio(bool muted, float master, float bgm, float ambient, float sfx, float ui)
    {
        if (_syncing || !_draftController.HasActiveDraft)
        {
            return;
        }

        _ = _draftController.PreviewAsync(
            current => current with
            {
                MasterMuted = muted,
                MasterVolume = master,
                BgmVolume = bgm,
                AmbientVolume = ambient,
                SfxVolume = sfx,
                UiVolume = ui
            },
            (draft, _) =>
            {
                _settings.PreviewAudio(draft.MasterMuted, draft.MasterVolume, draft.BgmVolume, draft.SfxVolume, draft.UiVolume, draft.AmbientVolume);
                return Task.CompletedTask;
            });
    }

    private Task RevertLivePreviewAsync(SettingsDraftSnapshot original, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _settings.PreviewAudio(original.MasterMuted, original.MasterVolume, original.BgmVolume, original.SfxVolume, original.UiVolume, original.AmbientVolume);
        GameText.SetLocale(original.Language);
        return Task.CompletedTask;
    }

    private void OnCloseButtonPressed()
    {
        CancelAllSectionTransients();
        if (_draftController.HasActiveDraft && _draftController.IsDirty)
        {
            _ = ShowUnsavedChangesDialogAsync();
            return;
        }

        _audio.Play(UiCue.Back);
        _ = RequestRouteCloseAsync(revertDraft: true);
    }

    private async Task ShowUnsavedChangesDialogAsync()
    {
        if (_unsavedDialogCts is not null)
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        _unsavedDialogCts = cts;
        ConfirmDialogChoice choice;
        try
        {
            var args = new ConfirmDialogArgs(
                Title: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedTitle),
                Message: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedBody),
                ConfirmText: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedSaveClose),
                CancelText: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedKeepEditing),
                IsDestructive: false,
                SecondaryText: GameText.Tr(LocalizationKeys.L10n.SettingsUnsavedDiscard));
            choice = await GodotConfirmDialog.ShowStandaloneAsync(
                this,
                args,
                CreateUnsavedDialogOptions(),
                cts.Token).ConfigureAwait(true);
        }
        finally
        {
            if (ReferenceEquals(_unsavedDialogCts, cts))
            {
                _unsavedDialogCts = null;
            }
        }

        if (choice == ConfirmDialogChoice.Confirmed)
        {
            await CommitCurrentDraftAsync().ConfigureAwait(true);
            await RequestRouteCloseAsync(revertDraft: false).ConfigureAwait(true);
        }
        else if (choice == ConfirmDialogChoice.Secondary)
        {
            await RequestRouteCloseAsync(revertDraft: true).ConfigureAwait(true);
        }
    }

    private void CancelUnsavedDialog()
    {
        if (_unsavedDialogCts is null)
        {
            return;
        }

        try
        {
            _unsavedDialogCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已释放时忽略。
        }
    }

    private async Task RequestRouteCloseAsync(bool revertDraft)
    {
        _revertDraftOnClose = revertDraft;
        if (_closeRouteAsync is not null)
        {
            _ = await _closeRouteAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void OnApplyPressed() => _ = CommitCurrentDraftAsync();

    private async Task CommitCurrentDraftAsync()
    {
        if (!_draftController.HasActiveDraft)
        {
            return;
        }

        CancelAllSectionTransients();
        ResetConfirmAllState();
        _ = _draftController.Update(CaptureDraftFromSections);
        _ = await _draftController.CommitAsync(
            (snapshot, ct) => _settings.ApplyDraftAsync(snapshot, ct)).ConfigureAwait(true);
        _draftController.BeginEdit(_settings.CaptureDraft());
        SyncSectionsFromCurrentDraft();
        UpdateApplyButtonState();
        RefreshLocalizedTexts();
    }

    private void OnResetAllPressed() => _ = ResetAllAsync();

    private async Task ResetAllAsync()
    {
        CancelAllSectionTransients();
        if (!_confirmResetPending)
        {
            _confirmResetPending = true;
            _confirmResetRemaining = ResetConfirmWindowSeconds;
            _resetAllButton.Text = GameText.Tr(LocalizationKeys.L10n.SettingsResetAllConfirm);
            _resetAllButton.ThemeTypeVariation = "DangerButton";
            _audio.Play(UiCue.Click);
            return;
        }

        ResetConfirmAllState();
        await _settings.ResetAllToDefaultsAsync().ConfigureAwait(true);
        _draftController.BeginEdit(_settings.CaptureDraft());
        SyncSectionsFromCurrentDraft();
        UpdateApplyButtonState();
        RefreshLocalizedTexts();
    }

    private void ResetConfirmAllState()
    {
        _confirmResetPending = false;
        _confirmResetRemaining = 0f;
        if (_resetAllButton is not null && IsInsideTree())
        {
            _resetAllButton.Text = GameText.Tr(LocalizationKeys.L10n.SettingsResetAll);
            _resetAllButton.ThemeTypeVariation = "SecondaryButton";
        }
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

    private void SyncSectionsFromCurrentDraft()
    {
        if (!_draftController.HasActiveDraft)
        {
            return;
        }

        _syncing = true;
        try
        {
            var current = _draftController.Current;
            for (var i = 0; i < _sections.Count; i++)
            {
                _sections[i].SyncFromDraft(current);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void CancelAllSectionTransients()
    {
        for (var i = 0; i < _sections.Count; i++)
        {
            _sections[i].ResetTransientState();
        }
    }

    private void UpdateApplyButtonState()
    {
        if (_applyButton is null)
        {
            return;
        }

        var dirty = _draftController.HasActiveDraft && (_draftController.IsDirty || _draftController.HasLivePreview);
        _applyButton.Disabled = !dirty;
        _applyButton.ThemeTypeVariation = dirty ? "PrimaryButton" : "SecondaryButton";
    }
}
