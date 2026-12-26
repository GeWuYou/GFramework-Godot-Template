using GFramework.Game.Setting;
using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     可扩展分类标签式系统设置弹窗：托管标准分类页（显示/音频/无障碍/按键/诊断）与派生游戏自定义页签，
///     基于 <see cref="SettingsDraftController{TDraft}" /> 提供实时预览、脏态高亮、三态未保存确认守卫与 4 秒恢复默认二次确认。
/// </summary>
internal sealed partial class SettingsModal : Control
{
    private static readonly Vector2 IdealCardSize = new(740f, 596f);
    private const float ViewportMargin = 48f;
    private const float ResetConfirmWindowSeconds = 4.0f;

    private readonly List<IGameSettingsSection> _sections = [];
    private readonly List<Button> _tabButtons = [];
    private readonly List<Control> _tabPages = [];
    private readonly SettingsDraftController<SettingsDraftSnapshot> _draftController = new(
        SettingsDraftEqualityComparer.Instance,
        static snapshot => snapshot.DeepCopy());

    private GameSettingsService _settings = null!;
    private GameAudioService _audio = null!;
    private SettingsControlsSection? _controlsSection;
    private SettingsDiagnosticsSection? _diagnosticsSection;
    private Viewport? _viewport;
    private PanelContainer _card = null!;
    private Label _titleLabel = null!;
    private HBoxContainer _tabBarRow = null!;
    private PanelContainer _tabBodyPanel = null!;
    private Button _resetAllButton = null!;
    private Button _closeButton = null!;
    private Button _applyButton = null!;
    private SettingsUnsavedGuard _unsavedGuard = null!;

    private bool _built;
    private bool _syncing;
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
    internal SettingsUnsavedGuard UnsavedGuardForTest => _unsavedGuard;

    internal event Action? Opened;
    internal event Action? Closed;

    internal void Configure(
        GameSettingsService settings,
        GameAudioService audio,
        SettingsDiagnosticsActions? diagnosticsActions = null,
        IEnumerable<IGameSettingsSection>? customSections = null)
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
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        Resized -= ClampCardToViewport;
        if (_viewport is not null && IsInstanceValid(_viewport))
        {
            _viewport.SizeChanged -= ClampCardToViewport;
        }

        base._ExitTree();
    }

    /// <summary>打开系统设置弹窗并开启新的草稿事务。</summary>
    internal void Open()
    {
        if (!_built)
        {
            RegisterDefaultSections(customSections: null);
            BuildUi();
        }

        _draftController.BeginEdit(_settings.CaptureDraft());
        SyncSectionsFromCurrentDraft();
        ResetConfirmAllState();
        SelectTab(0);
        RefreshLocalizedTexts();
        UpdateApplyButtonState();

        if (!Visible)
        {
            Visible = true;
            MoveToFront();
            ClampCardToViewport();
            _ = GodotUiMotion.AnimatePopup(_card);
            Opened?.Invoke();
        }
    }

    /// <summary>立即关闭系统设置弹窗（程序化调用跳过未保存确认弹窗并按需回滚实时预览）。</summary>
    internal void Close(bool revertDraft = true)
    {
        if (!Visible)
        {
            return;
        }

        CancelAllSectionTransients();
        ResetConfirmAllState();
        _unsavedGuard?.Dismiss();
        if (revertDraft && _draftController.HasActiveDraft)
        {
            _ = _draftController.CancelAsync(RevertLivePreviewAsync);
        }

        Visible = false;
        Closed?.Invoke();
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

    /// <inheritdoc />
    public override void _Input(InputEvent @event)
    {
        if (!Visible)
        {
            return;
        }

        if (_controlsSection is { IsListening: true } && _controlsSection.TryHandleCaptureInput(@event))
        {
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (key.IsActionPressed(InputActions.CancelAction) || key.IsActionPressed(InputActions.PauseMenu))
        {
            HandleCancelRequested();
            GetViewport()?.SetInputAsHandled();
        }
    }

    private void RegisterDefaultSections(IEnumerable<IGameSettingsSection>? customSections)
    {
        _sections.Clear();
        _controlsSection = new SettingsControlsSection(_settings, cue => _audio.Play(cue));
        _diagnosticsSection = new SettingsDiagnosticsSection();

        _sections.Add(new SettingsDisplaySection(OnPreviewLocale));
        _sections.Add(new SettingsAudioSection(OnPreviewAudio, channel => _audio.PlaySliderPreview(channel)));
        _sections.Add(new SettingsAccessibilitySection());
        _sections.Add(_controlsSection);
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

    private void HandleCancelRequested()
    {
        if (_activeTab >= 0 && _activeTab < _sections.Count && _sections[_activeTab].HandleCancelInput())
        {
            _audio.Play(UiCue.Back);
            return;
        }

        if (_unsavedGuard is { Visible: true })
        {
            _unsavedGuard.Dismiss();
            _audio.Play(UiCue.Back);
            return;
        }

        OnCloseButtonPressed();
    }

    private void OnCloseButtonPressed()
    {
        CancelAllSectionTransients();
        if (_draftController.HasActiveDraft && _draftController.IsDirty)
        {
            _unsavedGuard.Open(OnSaveAndClosePressed, OnDiscardAndClosePressed, () => _audio.Play(UiCue.Back), _audio);
            return;
        }

        _audio.Play(UiCue.Back);
        Close(revertDraft: true);
    }

    private void OnDiscardAndClosePressed()
    {
        _audio.Play(UiCue.Back);
        Close(revertDraft: true);
    }

    private void OnSaveAndClosePressed() => _ = SaveAndCloseAsync();

    private async Task SaveAndCloseAsync()
    {
        await CommitCurrentDraftAsync().ConfigureAwait(true);
        _audio.Play(UiCue.Back);
        Close(revertDraft: false);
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
            _resetAllButton.Text = GameText.Tr("l10n.settings.reset_all_confirm");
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
            _resetAllButton.Text = GameText.Tr("l10n.settings.reset_all");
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

    private void RefreshLocalizedTexts()
    {
        if (!_built)
        {
            return;
        }

        _titleLabel.Text = GameText.Tr("l10n.common.settings_title");
        for (var i = 0; i < _sections.Count; i++)
        {
            _tabButtons[i].Text = _sections[i].ResolveTabTitle();
            _sections[i].RefreshLocalizedTexts();
        }

        _resetAllButton.Text = _confirmResetPending
            ? GameText.Tr("l10n.settings.reset_all_confirm")
            : GameText.Tr("l10n.settings.reset_all");
        _closeButton.Text = GameText.Tr("l10n.common.btn_close");
        _applyButton.Text = GameText.Tr("l10n.common.btn_save");
        _unsavedGuard?.RefreshLocalizedTexts();
    }
}
