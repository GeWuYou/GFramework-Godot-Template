using GFramework.Core.Abstractions.Pause;
using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using GFramework.Godot.Input;
using GFramework.Godot.Pause;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Core.Session;
using TemplateGame.Localization;

namespace TemplateGame.Gameplay;

/// <summary>
///     最小可玩演示场景：绑定核心 <see cref="GameSession" /> 与 <see cref="IPauseStackManager" /> / <see cref="GodotPauseHandler" />，
///     展示回合/分数/生命与事件流，支持按键推进回合、ESC 局内暂停冻结、打开系统设置与返回主菜单。
/// </summary>
public partial class GameplayScreen : Control
{
    private const int MaxVisibleEvents = 8;

    private readonly List<string> _recentEvents = [];
    private GameSession? _session;
    private GameAudioService? _audio;
    private IPauseStackManager? _pauseManager;
    private IDisposable? _pauseGroupBinding;
    private Action? _onOpenSettings;
    private Action? _onReturnMenu;
    private Action? _onOpenPauseMenu;
    private bool _built;

    private Label _headingLabel = null!;
    private Label _statsLabel = null!;
    private Label _eventsLabel = null!;
    private Button _advanceTurnButton = null!;
    private Button _settingsButton = null!;
    private Button _returnMenuButton = null!;

    /// <summary>获取当前玩法场景是否因暂停栈（暂停菜单、设置弹窗或场景转场）处于冻结状态。</summary>
    public bool IsPaused => _pauseManager is not null &&
        (_pauseManager.IsPaused(PauseGroup.Gameplay) || _pauseManager.IsPaused(PauseGroup.Global));

    internal void Configure(
        GameSession session,
        GameAudioService audio,
        IPauseStackManager pauseManager,
        GodotPauseHandler pauseHandler,
        Action onOpenSettings,
        Action onReturnMenu,
        Action? onOpenPauseMenu = null)
    {
        DetachPauseBindings();

        _session = session;
        _audio = audio;
        _pauseManager = pauseManager;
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
    public override void _ExitTree()
    {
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

        _statsLabel.Text = GameText.Fmt("l10n.common.gameplay_stats", _session.Turn, _session.Score, _session.Lives);
        _eventsLabel.Text = _recentEvents.Count == 0 ? "-" : string.Join('\n', _recentEvents);
    }

    private void OnPauseStateChanged(object? sender, PauseStateChangedEventArgs args)
    {
        if (args.Group is PauseGroup.Gameplay or PauseGroup.Global)
        {
            SyncPauseControls();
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

        var backdrop = new ColorRect { Name = "GameplayBackdrop", Color = new Color(0.05f, 0.065f, 0.095f, 1f) };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { Name = "GameplayCenter" };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer
        {
            Name = "GameplayCard",
            ThemeTypeVariation = "PanelElevated",
            CustomMinimumSize = new Vector2(640f, 0f)
        };
        center.AddChild(card);

        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 14);
        card.AddChild(column);

        _headingLabel = new Label
        {
            Name = "GameplayHeading",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "TitleLabel"
        };
        column.AddChild(_headingLabel);

        _statsLabel = new Label
        {
            Name = "GameplayStatsLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "SectionLabel"
        };
        column.AddChild(_statsLabel);
        column.AddChild(new HSeparator());

        var eventsPanel = new PanelContainer
        {
            Name = "RecentEventsPanel",
            ThemeTypeVariation = "PanelRecessed",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        column.AddChild(eventsPanel);

        _eventsLabel = new Label
        {
            Name = "RecentEventsLabel",
            ThemeTypeVariation = "MutedLabel",
            CustomMinimumSize = new Vector2(0f, 160f),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        eventsPanel.AddChild(_eventsLabel);
        column.AddChild(new HSeparator());

        BuildActionsRow(column);
    }

    private void BuildActionsRow(VBoxContainer parent)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        parent.AddChild(row);

        _advanceTurnButton = CreateActionButton("AdvanceTurnButton", "PrimaryButton", OnAdvanceTurnPressed);
        _settingsButton = CreateActionButton("SettingsButton", "SecondaryButton", () => _onOpenSettings?.Invoke());
        _returnMenuButton = CreateActionButton("ReturnMenuButton", "SecondaryButton", () => _onReturnMenu?.Invoke());

        row.AddChild(_advanceTurnButton);
        row.AddChild(_settingsButton);
        row.AddChild(_returnMenuButton);
    }

    private static Button CreateActionButton(string name, string variation, Action onPressed)
    {
        var button = new Button
        {
            Name = name,
            ThemeTypeVariation = variation,
            CustomMinimumSize = new Vector2(150f, 42f)
        };
        button.Pressed += onPressed;
        return button;
    }

    private void SyncPauseControls()
    {
        if (!_built)
        {
            return;
        }

        var paused = IsPaused;
        _advanceTurnButton.Disabled = paused;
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
        RefreshFromSession();
    }

    private void RefreshLocalizedTexts()
    {
        if (!_built)
        {
            return;
        }

        _headingLabel.Text = GameText.Tr("l10n.common.gameplay_heading");
        _advanceTurnButton.Text = GameText.Tr("l10n.common.btn_advance_turn");
        _settingsButton.Text = GameText.Tr("l10n.common.btn_settings");
        _returnMenuButton.Text = GameText.Tr("l10n.common.btn_back_menu");
        if (_session is not null)
        {
            _statsLabel.Text = GameText.Fmt("l10n.common.gameplay_stats", _session.Turn, _session.Score, _session.Lives);
        }
    }
}
