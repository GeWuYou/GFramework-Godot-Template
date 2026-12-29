using GFramework.Game.Abstractions.UI;
using GFramework.Godot.Audio;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Presentation;

/// <summary>
///     局内 ESC 暂停菜单浮层（通过 <see cref="IUiService" /> 保留路由挂载于 Layer 70，自动推入 <c>PauseGroup.Gameplay</c>）：
///     提供「继续游戏 / 系统设置 / 重新开始(破坏性二次确认) / 返回主菜单(破坏性二次确认)」闭环。
/// </summary>
internal sealed partial class PauseMenuModal : Control, IUiActionTarget, IGodotUiInitialFocus, IGodotUiLifecycle
{
    private GameAudioService _audio = null!;
    private Action _onOpenSettings = null!;
    private Action _onRestart = null!;
    private Action _onReturnMenu = null!;
    private Func<CancellationToken, Task<UiOperationResult>>? _closeRouteAsync;
    private CancellationTokenSource? _confirmDialogCts;
    private bool _built;

    private PanelContainer _card = null!;
    private Label _titleLabel = null!;
    private Button _resumeButton = null!;
    private Button _settingsButton = null!;
    private Button _restartButton = null!;
    private Button _returnMenuButton = null!;

    internal PauseMenuModal() => Visible = false;

    internal bool IsOpen => Visible;

    internal void Configure(
        GameAudioService audio,
        Action onOpenSettings,
        Action onRestart,
        Action onReturnMenu)
    {
        _audio = audio;
        _onOpenSettings = onOpenSettings;
        _onRestart = onRestart;
        _onReturnMenu = onReturnMenu;

        GameText.LocaleChanged -= RefreshLocalizedTexts;
        GameText.LocaleChanged += RefreshLocalizedTexts;
        if (!_built)
        {
            BuildUi();
        }

        RefreshLocalizedTexts();
        GodotUiAudioBinder.MarkCustomClick(_resumeButton);
        GodotUiAudioBinder.AttachTree(this, _audio);
    }

    internal void BindRouteContext(UiViewContext context) => _closeRouteAsync = context.CloseAsync;

    /// <inheritdoc />
    public Control? GetInitialFocusControl() => _resumeButton;

    /// <inheritdoc />
    public Task OpenAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_built)
        {
            BuildUi();
        }

        RefreshLocalizedTexts();
        _ = GodotUiMotion.AnimatePopup(_card);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CloseAsync(CancellationToken cancellationToken = default)
    {
        CancelConfirmDialog();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool> HandleActionAsync(UiInputAction action, CancellationToken cancellationToken = default)
    {
        if (action != UiInputAction.Cancel)
        {
            return Task.FromResult(false);
        }

        if (_confirmDialogCts is not null)
        {
            CancelConfirmDialog();
            return Task.FromResult(true);
        }

        _audio.Play(UiCue.Back);
        return Task.FromResult(false);
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        CancelConfirmDialog();
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        base._ExitTree();
    }

    private void BuildUi()
    {
        _built = true;
        Name = "PauseMenuModal";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var center = new CenterContainer { Name = "PauseCenter", MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        _card = new PanelContainer
        {
            Name = "PauseCard",
            ThemeTypeVariation = "PanelElevated",
            CustomMinimumSize = new Vector2(400f, 0f),
            MouseFilter = MouseFilterEnum.Stop
        };
        center.AddChild(_card);

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 12);
        _card.AddChild(root);

        _titleLabel = new Label
        {
            Name = "PauseTitleLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "TitleLabel"
        };
        root.AddChild(_titleLabel);
        root.AddChild(new HSeparator());

        var buttons = new VBoxContainer { Name = "PauseMainGroup", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        buttons.AddThemeConstantOverride("separation", 10);
        root.AddChild(buttons);

        _resumeButton = AddMenuButton(buttons, "PauseResumeButton", "PrimaryButton", OnResumePressed);
        _settingsButton = AddMenuButton(buttons, "PauseSettingsButton", "SecondaryButton", () => _onOpenSettings());
        buttons.AddChild(new HSeparator());
        _restartButton = AddMenuButton(buttons, "PauseRestartButton", "SecondaryButton", OnRestartPressed);
        _returnMenuButton = AddMenuButton(buttons, "PauseReturnMenuButton", "DangerButton", OnReturnMenuPressed);
    }

    private static Button AddMenuButton(VBoxContainer parent, string name, string variation, Action onPressed)
    {
        var button = new Button
        {
            Name = name,
            ThemeTypeVariation = variation,
            CustomMinimumSize = new Vector2(0f, 40f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }

    private void OnResumePressed()
    {
        _audio.Play(UiCue.Back);
        _ = CloseViaRouteAsync();
    }

    private void OnRestartPressed() => _ = ConfirmDestructiveActionAsync(
        GameText.Tr("l10n.settings.pause_confirm_restart_title"),
        GameText.Tr("l10n.settings.pause_confirm_restart_body"),
        _onRestart);

    private void OnReturnMenuPressed() => _ = ConfirmDestructiveActionAsync(
        GameText.Tr("l10n.settings.pause_confirm_menu_title"),
        GameText.Tr("l10n.settings.pause_confirm_menu_body"),
        _onReturnMenu);

    private async Task ConfirmDestructiveActionAsync(string title, string message, Action onConfirmed)
    {
        if (_confirmDialogCts is not null)
        {
            return;
        }

        using var cts = new CancellationTokenSource();
        _confirmDialogCts = cts;
        ConfirmDialogChoice choice;
        try
        {
            var args = new ConfirmDialogArgs(
                Title: title,
                Message: message,
                ConfirmText: GameText.Tr("l10n.settings.pause_confirm_yes"),
                CancelText: GameText.Tr("l10n.settings.pause_confirm_cancel"),
                IsDestructive: true);
            var options = new GodotConfirmDialogOptions
            {
                MinWidth = 420f,
                MaxWidth = 520f,
                ConfirmDebounceMs = 300,
                PanelThemeTypeVariation = "PanelElevated",
                TitleThemeTypeVariation = "SectionLabel",
                MessageThemeTypeVariation = string.Empty,
                DestructiveButtonThemeTypeVariation = "DangerButton",
                CancelButtonThemeTypeVariation = "SecondaryButton",
                AudioCuePlayer = _audio,
                OpenCueId = "ui.click",
                ConfirmCueId = "ui.click",
                CancelCueId = "ui.back"
            };
            choice = await GodotConfirmDialog.ShowStandaloneAsync(this, args, options, cts.Token).ConfigureAwait(true);
        }
        finally
        {
            if (ReferenceEquals(_confirmDialogCts, cts))
            {
                _confirmDialogCts = null;
            }
        }

        if (choice == ConfirmDialogChoice.Confirmed)
        {
            await CloseViaRouteAsync().ConfigureAwait(true);
            onConfirmed();
        }
    }

    private async Task CloseViaRouteAsync()
    {
        if (_closeRouteAsync is not null)
        {
            _ = await _closeRouteAsync(CancellationToken.None).ConfigureAwait(true);
        }
    }

    private void CancelConfirmDialog()
    {
        if (_confirmDialogCts is null)
        {
            return;
        }

        try
        {
            _confirmDialogCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已释放时忽略。
        }
    }

    private void RefreshLocalizedTexts()
    {
        if (!_built)
        {
            return;
        }

        _titleLabel.Text = GameText.Tr("l10n.settings.pause_title");
        _resumeButton.Text = GameText.Tr("l10n.settings.pause_resume");
        _settingsButton.Text = GameText.Tr("l10n.common.btn_settings");
        _restartButton.Text = GameText.Tr("l10n.settings.pause_restart");
        _returnMenuButton.Text = GameText.Tr("l10n.common.btn_back_menu");
    }
}
