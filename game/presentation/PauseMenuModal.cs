using GFramework.Game.Abstractions.UI;
using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Presentation;

/// <summary>
///     局内 ESC 暂停菜单浮层（基于 <see cref="GodotModalShell" /> 装配，通过 <see cref="IUiService" /> 保留路由挂载于 Layer 70）：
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
    private GodotModalShell? _shell;

    private Label _titleLabel = null!;
    private Button _resumeButton = null!;
    private Button _settingsButton = null!;
    private Button _restartButton = null!;
    private Button _returnMenuButton = null!;

    internal PauseMenuModal()
    {
        Name = "PauseMenuModal";
        Visible = false;
    }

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

        if (_shell is null)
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
        if (_shell is null)
        {
            BuildUi();
        }

        RefreshLocalizedTexts();
        _shell?.OnOpen();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CloseAsync(CancellationToken cancellationToken = default)
    {
        CancelConfirmDialog();
        _shell?.OnClose();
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
        base._ExitTree();
    }

    private void BuildUi()
    {
        _shell = GodotModalShell.Build(
            this,
            new GodotModalShellSpec(
                CardVariation: ThemeVariations.PanelElevated,
                PreferredSize: new Vector2(400f, 0f),
                ShowBackdropScrim: false,
                DismissOnBackdropClick: false,
                DismissOnCancel: false,
                AnimateEntrance: true,
                CaptureAndRestoreFocus: false));

        var root = Ui.VBox(ThemeVariations.VBoxStandard).AddTo(_shell.Card);
        root.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _titleLabel = Ui.Label(ThemeVariations.TitleLabel, HorizontalAlignment.Center)
            .WithName("PauseTitleLabel")
            .AddTo(root);
        root.AddChild(new HSeparator());

        var buttons = Ui.VBox(ThemeVariations.VBoxCompact).WithName("PauseMainGroup").AddTo(root);
        buttons.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _resumeButton = AddMenuButton(buttons, "PauseResumeButton", ThemeVariations.PrimaryButton, OnResumePressed);
        _settingsButton = AddMenuButton(buttons, "PauseSettingsButton", ThemeVariations.SecondaryButton, () => _onOpenSettings());
        buttons.AddChild(new HSeparator());
        _restartButton = AddMenuButton(buttons, "PauseRestartButton", ThemeVariations.SecondaryButton, OnRestartPressed);
        _returnMenuButton = AddMenuButton(buttons, "PauseReturnMenuButton", ThemeVariations.DangerButton, OnReturnMenuPressed);

        _shell.Scope.AddRebindableAction(
            () => GameText.LocaleChanged += RefreshLocalizedTexts,
            () => GameText.LocaleChanged -= RefreshLocalizedTexts);
    }

    private static Button AddMenuButton(VBoxContainer parent, string name, StringName variation, Action onPressed)
    {
        var button = Ui.Button(variation, onPressed: onPressed, minSize: new Vector2(0f, 40f))
            .WithName(name)
            .AddTo(parent);
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return button;
    }

    private void OnResumePressed()
    {
        _audio.Play(UiCue.Back);
        _ = CloseViaRouteAsync();
    }

    private void OnRestartPressed() => _ = ConfirmDestructiveActionAsync(
        GameText.Tr(LocalizationKeys.L10n.SettingsPauseConfirmRestartTitle),
        GameText.Tr(LocalizationKeys.L10n.SettingsPauseConfirmRestartBody),
        _onRestart);

    private void OnReturnMenuPressed() => _ = ConfirmDestructiveActionAsync(
        GameText.Tr(LocalizationKeys.L10n.SettingsPauseConfirmMenuTitle),
        GameText.Tr(LocalizationKeys.L10n.SettingsPauseConfirmMenuBody),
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
                ConfirmText: GameText.Tr(LocalizationKeys.L10n.SettingsPauseConfirmYes),
                CancelText: GameText.Tr(LocalizationKeys.L10n.SettingsPauseConfirmCancel),
                IsDestructive: true);
            var options = new GodotConfirmDialogOptions
            {
                MinWidth = 420f,
                MaxWidth = 520f,
                ConfirmDebounceMs = 300,
                PanelThemeTypeVariation = ThemeVariations.PanelElevatedName,
                TitleThemeTypeVariation = ThemeVariations.SectionLabelName,
                MessageThemeTypeVariation = string.Empty,
                DestructiveButtonThemeTypeVariation = ThemeVariations.DangerButtonName,
                CancelButtonThemeTypeVariation = ThemeVariations.SecondaryButtonName,
                AudioCuePlayer = _audio,
                OpenCueId = GameAudioService.UiClick,
                ConfirmCueId = GameAudioService.UiClick,
                CancelCueId = GameAudioService.UiBack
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
        if (_shell is null)
        {
            return;
        }

        _titleLabel.Text = GameText.Tr(LocalizationKeys.L10n.SettingsPauseTitle);
        _resumeButton.Text = GameText.Tr(LocalizationKeys.L10n.SettingsPauseResume);
        _settingsButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnSettings);
        _restartButton.Text = GameText.Tr(LocalizationKeys.L10n.SettingsPauseRestart);
        _returnMenuButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnBackMenu);
    }
}
