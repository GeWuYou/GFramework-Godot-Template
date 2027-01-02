using GFramework.Core.Abstractions.Pause;
using GFramework.Game.Abstractions.Data;
using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using GFramework.Godot.Input;
using GFramework.Godot.Pause;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Core.Session;
using TemplateGame.Localization;
using TemplateGame.Save;

namespace TemplateGame.Gameplay;

/// <summary>
///     最小可玩演示场景：绑定核心 <see cref="GameSession" />、<see cref="IPauseStackManager" /> / <see cref="GodotPauseHandler" />、
///     <see cref="GameSaveService" />、<see cref="GodotToastStack" /> 与 <see cref="GodotAnchoredPopover" />，
///     展示回合/分数/生命、版本化检查点保存、轻提示栈与锚定信息浮层。
/// </summary>
public partial class GameplayScreen : Control
{
    private const int MaxVisibleEvents = 8;
    private static readonly StringName ThemeTokensType = new("ThemeTokens");
    private static readonly Color FallbackBackdropColor = new(0.05f, 0.065f, 0.095f, 1f);

    private readonly List<string> _recentEvents = [];
    private readonly Func<GameRunCheckpoint> _checkpointSnapshotProvider;
    private readonly UiDirtyGroup _hudDirty = new();
    private UiDirtySlot<(int Turn, int Score, int Lives)> _statsSlot;
    private GameSession? _session;
    private GameAudioService? _audio;
    private IPauseStackManager? _pauseManager;
    private IDisposable? _pauseGroupBinding;
    private GameSaveService? _saveService;
    private Action? _onOpenSettings;
    private Action? _onReturnMenu;
    private Action? _onOpenPauseMenu;
    private bool _built;

    private Label _headingLabel = null!;
    private Label _statsLabel = null!;
    private Label _eventsLabel = null!;
    private Button _advanceTurnButton = null!;
    private Button _saveCheckpointButton = null!;
    private Button _infoButton = null!;
    private Button _settingsButton = null!;
    private Button _returnMenuButton = null!;
    private GodotToastStack _toastStack = null!;
    private GodotAnchoredPopover _infoPopover = null!;
    private Label _infoPopoverLabel = null!;

    /// <summary>初始化玩法界面并缓存零分配检查点快照委托。</summary>
    public GameplayScreen() => _checkpointSnapshotProvider = CreateCheckpointSnapshot;

    /// <summary>获取当前玩法场景是否因暂停栈（暂停菜单、设置弹窗或场景转场）处于冻结状态。</summary>
    public bool IsPaused => _pauseManager is not null &&
        (_pauseManager.IsPaused(PauseGroup.Gameplay) || _pauseManager.IsPaused(PauseGroup.Global));

    internal GameSaveService? SaveService => _saveService;
    internal GodotToastStack ToastStack => _toastStack;
    internal GodotAnchoredPopover InfoPopover => _infoPopover;

    internal void Configure(
        GameSession session,
        GameAudioService audio,
        IPauseStackManager pauseManager,
        GodotPauseHandler pauseHandler,
        GameSaveService saveService,
        Action onOpenSettings,
        Action onReturnMenu,
        Action? onOpenPauseMenu = null)
    {
        DetachPauseBindings();

        _session = session;
        _audio = audio;
        _pauseManager = pauseManager;
        _saveService = saveService;
        _onOpenSettings = onOpenSettings;
        _onReturnMenu = onReturnMenu;
        _onOpenPauseMenu = onOpenPauseMenu;
        _recentEvents.Clear();

        _pauseGroupBinding = pauseHandler.BindGroup(
            PauseGroup.Gameplay,
            this,
            pausedMode: ProcessModeEnum.Disabled,
            resumedMode: ProcessModeEnum.Inherit,
            currentlyPaused: pauseManager.IsPaused(PauseGroup.Gameplay));
        _pauseManager.OnPauseStateChanged += OnPauseStateChanged;

        GameText.LocaleChanged -= RefreshLocalizedTexts;
        GameText.LocaleChanged += RefreshLocalizedTexts;

        if (!_built)
        {
            BuildUi();
        }

        SyncPauseControls();
        RefreshFromSession();
        RefreshLocalizedTexts();
        GodotUiAudioBinder.AttachTree(this, _audio);
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        if (!_built)
        {
            BuildUi();
            RefreshFromSession();
            RefreshLocalizedTexts();
        }
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (_saveService is null || _session is null || !_session.IsActive)
        {
            return;
        }

        var autosaveTask = _saveService.TickAutosaveAsync(delta, _checkpointSnapshotProvider);
        if (!autosaveTask.IsCompletedSuccessfully)
        {
            _ = ObserveAutosaveAsync(autosaveTask);
        }
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        TriggerHighPriorityAutosaveFlush();
        DetachPauseBindings();
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        base._ExitTree();
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (key.IsActionPressed(InputActions.PauseMenu))
        {
            (_onOpenPauseMenu ?? _onOpenSettings)?.Invoke();
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (IsPaused || GodotImeKeyHelper.IsTextInputOrImeActive(GetViewport()))
        {
            return;
        }

        if (key.IsActionPressed(InputActions.AdvanceTurn))
        {
            OnAdvanceTurnPressed();
            GetViewport()?.SetInputAsHandled();
        }
    }

    /// <summary>从当前对局会话拉取最新数值与事件并刷新界面展示。</summary>
    public void RefreshFromSession()
    {
        if (!_built || _session is null)
        {
            return;
        }

        foreach (var evt in _session.DrainEvents())
        {
            _recentEvents.Add(evt);
            if (_recentEvents.Count > MaxVisibleEvents)
            {
                _recentEvents.RemoveAt(0);
            }
        }

        if (_statsSlot.Update((_session.Turn, _session.Score, _session.Lives)))
        {
            _statsLabel.Text = GameText.Fmt(LocalizationKeys.L10n.CommonGameplayStats, _session.Turn, _session.Score, _session.Lives);
        }

        _eventsLabel.Text = _recentEvents.Count == 0 ? "-" : string.Join('\n', _recentEvents);
    }

    private void OnPauseStateChanged(object? sender, PauseStateChangedEventArgs args)
    {
        if (args.Group is PauseGroup.Gameplay or PauseGroup.Global)
        {
            SyncPauseControls();
            if (args.IsPaused)
            {
                TriggerHighPriorityAutosaveFlush();
            }
        }
    }

    private void DetachPauseBindings()
    {
        if (_pauseManager is not null)
        {
            _pauseManager.OnPauseStateChanged -= OnPauseStateChanged;
            _pauseManager = null;
        }

        _pauseGroupBinding?.Dispose();
        _pauseGroupBinding = null;
    }

    private void BuildUi()
    {
        _built = true;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var backdropColor = HasThemeColor(ThemeColors.SurfaceSunken, ThemeTokensType)
            ? GetThemeColor(ThemeColors.SurfaceSunken, ThemeTokensType)
            : FallbackBackdropColor;
        var backdrop = new ColorRect { Name = "GameplayBackdrop", Color = backdropColor };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        _statsSlot = _hudDirty.CreateSlot<(int, int, int)>();
        var center = Ui.Center(fullRect: true).WithName("GameplayCenter").AddTo(this);

        var card = Ui.Panel(ThemeVariations.PanelElevated).WithName("GameplayCard").AddTo(center);
        card.CustomMinimumSize = new Vector2(640f, 0f);

        var column = Ui.VBox(ThemeVariations.VBoxSpacious).AddTo(card);
        column.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _headingLabel = Ui.Label(ThemeVariations.TitleLabel, HorizontalAlignment.Center)
            .WithName("GameplayHeading")
            .AddTo(column);

        _statsLabel = Ui.Label(ThemeVariations.SectionLabel, HorizontalAlignment.Center)
            .WithName("GameplayStatsLabel")
            .AddTo(column);
        column.AddChild(new HSeparator());

        var eventsPanel = Ui.Panel(ThemeVariations.PanelRecessed).WithName("RecentEventsPanel").AddTo(column);
        eventsPanel.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _eventsLabel = Ui.WrappedLabel(ThemeVariations.MutedLabel)
            .WithName("RecentEventsLabel")
            .AddTo(eventsPanel);
        _eventsLabel.CustomMinimumSize = new Vector2(0f, 160f);
        column.AddChild(new HSeparator());

        BuildActionsRow(column);
        BuildFeedbackOverlays();
    }

    private void BuildActionsRow(VBoxContainer parent)
    {
        var primaryRow = Ui.HBox(ThemeVariations.HBoxStandard, alignment: BoxContainer.AlignmentMode.Center).AddTo(parent);

        _advanceTurnButton = CreateActionButton("AdvanceTurnButton", ThemeVariations.PrimaryButton, OnAdvanceTurnPressed);
        _saveCheckpointButton = CreateActionButton("SaveCheckpointButton", ThemeVariations.SecondaryButton, OnSaveCheckpointPressed);
        _infoButton = CreateActionButton("GameplayInfoButton", ThemeVariations.CompactSecondaryButton, OnInfoPressed);

        primaryRow.AddChild(_advanceTurnButton);
        primaryRow.AddChild(_saveCheckpointButton);
        primaryRow.AddChild(_infoButton);

        var navRow = Ui.HBox(ThemeVariations.HBoxStandard, alignment: BoxContainer.AlignmentMode.Center).AddTo(parent);

        _settingsButton = CreateActionButton("SettingsButton", ThemeVariations.SecondaryButton, () => _onOpenSettings?.Invoke());
        _returnMenuButton = CreateActionButton("ReturnMenuButton", ThemeVariations.SecondaryButton, () => _onReturnMenu?.Invoke());

        navRow.AddChild(_settingsButton);
        navRow.AddChild(_returnMenuButton);
    }

    private void BuildFeedbackOverlays()
    {
        _toastStack = new GodotToastStack
        {
            Name = "GameplayToastStack",
            Layer = 90
        };
        AddChild(_toastStack);

        _infoPopover = new GodotAnchoredPopover
        {
            Name = "GameplayInfoPopover",
            ThemeTypeVariation = ThemeVariations.PanelElevated
        };
        _infoPopoverLabel = Ui.WrappedLabel(ThemeVariations.MutedLabel)
            .WithName("GameplayInfoPopoverLabel")
            .AddTo(_infoPopover);
        _infoPopoverLabel.CustomMinimumSize = new Vector2(320f, 0f);
        AddChild(_infoPopover);
    }

    private static Button CreateActionButton(string name, StringName variation, Action onPressed) =>
        Ui.Button(variation, onPressed: onPressed, minSize: new Vector2(150f, 42f)).WithName(name);

    private void SyncPauseControls()
    {
        if (!_built)
        {
            return;
        }

        var paused = IsPaused;
        _advanceTurnButton.Disabled = paused;
        _saveCheckpointButton.Disabled = paused;
        _infoButton.Disabled = paused;
        _settingsButton.Disabled = paused;
        _returnMenuButton.Disabled = paused;
    }

    private void OnAdvanceTurnPressed()
    {
        if (IsPaused || _session is null || !_session.IsActive)
        {
            return;
        }

        _ = _session.AdvanceTurn();
        _saveService?.MarkCheckpointDirty();
        RefreshFromSession();
    }

    private void OnSaveCheckpointPressed() => _ = SaveCheckpointAsync();

    internal GameRunCheckpoint CreateCheckpointSnapshot()
    {
        var session = _session ?? throw new InvalidOperationException("GameSession is not attached to GameplayScreen.");
        return new GameRunCheckpoint(
            GameRunCheckpoint.CurrentVersion,
            session.Turn,
            session.Score,
            session.Lives);
    }

    internal Task<DocumentSaveResult?> FlushPendingAutosaveAsync(CancellationToken cancellationToken = default)
    {
        if (_saveService is null || _session is null || !_session.IsActive || !_saveService.HasPendingAutosave)
        {
            return Task.FromResult<DocumentSaveResult?>(null);
        }

        _saveService.MarkCheckpointDirty(highPriority: true);
        return _saveService.FlushPendingAutosaveAsync(_checkpointSnapshotProvider, cancellationToken);
    }

    internal async Task<bool> SaveCheckpointAsync(CancellationToken cancellationToken = default)
    {
        if (IsPaused || _session is null || _saveService is null)
        {
            return false;
        }

        var snapshot = CreateCheckpointSnapshot();
        var result = await _saveService.SaveCheckpointAsync(snapshot, cancellationToken).ConfigureAwait(true);
        if (result.Succeeded)
        {
            _toastStack.Show(
                GameText.Fmt(LocalizationKeys.L10n.CommonToastCheckpointSaved, snapshot.Turn, snapshot.Score),
                ToastSeverity.Success);
            return true;
        }

        _toastStack.Show(
            GameText.Fmt(LocalizationKeys.L10n.CommonToastCheckpointFailed, result.Error?.Message ?? result.Status.ToString()),
            ToastSeverity.Error);
        return false;
    }

    private void TriggerHighPriorityAutosaveFlush()
    {
        if (_saveService is null || _session is null || !_session.IsActive || !_saveService.HasPendingAutosave)
        {
            return;
        }

        _saveService.MarkCheckpointDirty(highPriority: true);
        var flushTask = _saveService.FlushPendingAutosaveAsync(_checkpointSnapshotProvider);
        if (!flushTask.IsCompletedSuccessfully)
        {
            _ = ObserveAutosaveAsync(flushTask);
        }
    }

    private async Task ObserveAutosaveAsync(Task<DocumentSaveResult?> autosaveTask)
    {
        try
        {
            var result = await autosaveTask.ConfigureAwait(true);
            if (result is { Succeeded: false } && IsInsideTree() && GodotObject.IsInstanceValid(_toastStack))
            {
                _toastStack.Show(
                    GameText.Fmt(LocalizationKeys.L10n.CommonToastCheckpointFailed, result.Error?.Message ?? result.Status.ToString()),
                    ToastSeverity.Error);
            }
        }
        catch (OperationCanceledException)
        {
            // 取消属于预期控制流。
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[GameplayScreen] Background autosave failed: {ex.Message}");
            if (IsInsideTree() && GodotObject.IsInstanceValid(_toastStack))
            {
                _toastStack.Show(
                    GameText.Fmt(LocalizationKeys.L10n.CommonToastCheckpointFailed, ex.Message),
                    ToastSeverity.Error);
            }
        }
    }

    private void OnInfoPressed()
    {
        if (IsPaused)
        {
            return;
        }

        _infoPopover.ShowAnchoredTo(_infoButton);
    }

    private void RefreshLocalizedTexts()
    {
        if (!_built)
        {
            return;
        }

        _headingLabel.Text = GameText.Tr(LocalizationKeys.L10n.CommonGameplayHeading);
        _advanceTurnButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnAdvanceTurn);
        _saveCheckpointButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnSaveCheckpoint);
        _infoButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnInfo);
        _infoPopoverLabel.Text = GameText.Tr(LocalizationKeys.L10n.CommonGameplayInfoBody);
        _settingsButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnSettings);
        _returnMenuButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnBackMenu);
        _hudDirty.InvalidateAll();
        if (_session is not null && _statsSlot.Update((_session.Turn, _session.Score, _session.Lives)))
        {
            _statsLabel.Text = GameText.Fmt(LocalizationKeys.L10n.CommonGameplayStats, _session.Turn, _session.Score, _session.Lives);
        }
    }
}
