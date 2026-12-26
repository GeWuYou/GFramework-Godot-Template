using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Presentation;

/// <summary>
///     局内 ESC 暂停菜单浮层（Layer 70，<c>ProcessMode = Always</c>，位于系统设置 Layer 80 之下）：
///     提供「继续游戏 / 系统设置 / 重新开始(二次确认) / 返回主菜单(二次确认)」闭环。
/// </summary>
internal sealed partial class PauseMenuModal : Control
{
    private enum ConfirmKind
    {
        None = 0,
        Restart = 1,
        ReturnMenu = 2
    }

    private GameAudioService _audio = null!;
    private Func<bool> _isSettingsOpen = static () => false;
    private Action _onResume = null!;
    private Action _onOpenSettings = null!;
    private Action _onRestart = null!;
    private Action _onReturnMenu = null!;
    private bool _built;
    private ConfirmKind _confirmKind;

    private PanelContainer _card = null!;
    private Label _titleLabel = null!;
    private Label _subtitleLabel = null!;
    private VBoxContainer _mainGroup = null!;
    private VBoxContainer _confirmGroup = null!;
    private Button _resumeButton = null!;
    private Button _settingsButton = null!;
    private Button _restartButton = null!;
    private Button _returnMenuButton = null!;
    private Button _confirmCancelButton = null!;
    private Button _confirmAcceptButton = null!;

    internal PauseMenuModal() => Visible = false;

    internal bool IsOpen => Visible;

    internal event Action<bool>? OpenStateChanged;

    internal void Configure(
        GameAudioService audio,
        Func<bool> isSettingsOpen,
        Action onResume,
        Action onOpenSettings,
        Action onRestart,
        Action onReturnMenu)
    {
        _audio = audio;
        _isSettingsOpen = isSettingsOpen;
        _onResume = onResume;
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
        GodotUiAudioBinder.MarkCustomClick(_confirmCancelButton);
        GodotUiAudioBinder.AttachTree(this, _audio);
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        base._ExitTree();
    }

    /// <summary>打开局内暂停菜单并切回主按钮分组。</summary>
    internal void Open()
    {
        if (!_built)
        {
            BuildUi();
        }

        _confirmKind = ConfirmKind.None;
        SyncConfirmView();
        RefreshLocalizedTexts();
        if (!Visible)
        {
            Visible = true;
            MoveToFront();
            _ = GodotUiMotion.AnimatePopup(_card);
            OpenStateChanged?.Invoke(true);
        }

        _resumeButton.GrabFocus();
    }

    /// <summary>关闭局内暂停菜单并恢复玩法状态。</summary>
    internal void Close(bool notifyResume = false)
    {
        if (!Visible)
        {
            return;
        }

        _confirmKind = ConfirmKind.None;
        Visible = false;
        OpenStateChanged?.Invoke(false);
        if (notifyResume)
        {
            _onResume();
        }
    }

    /// <inheritdoc />
    public override void _Input(InputEvent @event)
    {
        if (!Visible || _isSettingsOpen() || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (key.IsActionPressed(InputActions.CancelAction) || key.IsActionPressed(InputActions.PauseMenu))
        {
            _audio.Play(UiCue.Back);
            if (_confirmKind != ConfirmKind.None)
            {
                _confirmKind = ConfirmKind.None;
                SyncConfirmView();
                RefreshLocalizedTexts();
                _resumeButton.GrabFocus();
            }
            else
            {
                Close(notifyResume: true);
            }

            GetViewport()?.SetInputAsHandled();
        }
    }

    private void BuildUi()
    {
        _built = true;
        Name = "PauseMenuModal";
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var dimmer = new ColorRect
        {
            Name = "PauseDimmer",
            Color = new Color(0.02f, 0.03f, 0.05f, 0.72f),
            MouseFilter = MouseFilterEnum.Stop
        };
        dimmer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dimmer);

        var center = new CenterContainer { Name = "PauseCenter", MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        _card = new PanelContainer
        {
            Name = "PauseCard",
            ThemeTypeVariation = "PanelElevated",
            CustomMinimumSize = new Vector2(400f, 0f)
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

        _subtitleLabel = new Label
        {
            Name = "PauseSubtitleLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "MutedLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false
        };
        root.AddChild(_subtitleLabel);
        root.AddChild(new HSeparator());

        BuildMainButtons(root);
        BuildConfirmButtons(root);
        SyncConfirmView();
    }

    private void BuildMainButtons(VBoxContainer parent)
    {
        _mainGroup = new VBoxContainer { Name = "PauseMainGroup", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _mainGroup.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_mainGroup);

        _resumeButton = AddMenuButton(_mainGroup, "PauseResumeButton", "PrimaryButton", OnResumePressed);
        _settingsButton = AddMenuButton(_mainGroup, "PauseSettingsButton", "SecondaryButton", () => _onOpenSettings());
        _mainGroup.AddChild(new HSeparator());
        _restartButton = AddMenuButton(_mainGroup, "PauseRestartButton", "SecondaryButton", () => EnterConfirm(ConfirmKind.Restart));
        _returnMenuButton = AddMenuButton(_mainGroup, "PauseReturnMenuButton", "DangerButton", () => EnterConfirm(ConfirmKind.ReturnMenu));
    }

    private void BuildConfirmButtons(VBoxContainer parent)
    {
        _confirmGroup = new VBoxContainer { Name = "PauseConfirmGroup", SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        _confirmGroup.AddThemeConstantOverride("separation", 10);
        parent.AddChild(_confirmGroup);

        _confirmAcceptButton = AddMenuButton(_confirmGroup, "PauseConfirmAcceptButton", "DangerButton", OnConfirmAcceptPressed);
        _confirmCancelButton = AddMenuButton(_confirmGroup, "PauseConfirmCancelButton", "SecondaryButton", OnConfirmCancelPressed);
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
        Close(notifyResume: true);
    }

    private void EnterConfirm(ConfirmKind kind)
    {
        _confirmKind = kind;
        SyncConfirmView();
        RefreshLocalizedTexts();
        _confirmCancelButton.GrabFocus();
    }

    private void OnConfirmCancelPressed()
    {
        _audio.Play(UiCue.Back);
        _confirmKind = ConfirmKind.None;
        SyncConfirmView();
        RefreshLocalizedTexts();
        _resumeButton.GrabFocus();
    }

    private void OnConfirmAcceptPressed()
    {
        var kind = _confirmKind;
        Close(notifyResume: false);
        if (kind == ConfirmKind.Restart)
        {
            _onRestart();
        }
        else if (kind == ConfirmKind.ReturnMenu)
        {
            _onReturnMenu();
        }
    }

    private void SyncConfirmView()
    {
        var confirming = _confirmKind != ConfirmKind.None;
        _mainGroup.Visible = !confirming;
        _confirmGroup.Visible = confirming;
        _subtitleLabel.Visible = confirming;
    }

    private void RefreshLocalizedTexts()
    {
        if (!_built)
        {
            return;
        }

        _titleLabel.Text = _confirmKind switch
        {
            ConfirmKind.Restart => GameText.Tr("l10n.settings.pause_confirm_restart_title"),
            ConfirmKind.ReturnMenu => GameText.Tr("l10n.settings.pause_confirm_menu_title"),
            _ => GameText.Tr("l10n.settings.pause_title")
        };
        _subtitleLabel.Text = _confirmKind switch
        {
            ConfirmKind.Restart => GameText.Tr("l10n.settings.pause_confirm_restart_body"),
            ConfirmKind.ReturnMenu => GameText.Tr("l10n.settings.pause_confirm_menu_body"),
            _ => string.Empty
        };

        _resumeButton.Text = GameText.Tr("l10n.settings.pause_resume");
        _settingsButton.Text = GameText.Tr("l10n.common.btn_settings");
        _restartButton.Text = GameText.Tr("l10n.settings.pause_restart");
        _returnMenuButton.Text = GameText.Tr("l10n.common.btn_back_menu");
        _confirmAcceptButton.Text = GameText.Tr("l10n.settings.pause_confirm_yes");
        _confirmCancelButton.Text = GameText.Tr("l10n.settings.pause_confirm_cancel");
    }
}
