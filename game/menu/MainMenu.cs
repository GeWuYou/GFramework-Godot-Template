using GFramework.Godot.Audio;
using Godot;
using TemplateGame.App;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Menu;

/// <summary>
///     主菜单界面：展示应用标题、核心操作按钮与编译期版本号，并响应运行时语言切换实时刷新文案。
/// </summary>
public partial class MainMenu : Control
{
    private GameAudioService? _audio;
    private Action? _onStartGame;
    private Action? _onOpenSettings;
    private Action? _onQuit;
    private bool _built;

    private Label _titleLabel = null!;
    private Button _startButton = null!;
    private Button _settingsButton = null!;
    private Button _quitButton = null!;

    internal void Configure(
        GameAudioService audio,
        Action onStartGame,
        Action onOpenSettings,
        Action onQuit)
    {
        _audio = audio;
        _onStartGame = onStartGame;
        _onOpenSettings = onOpenSettings;
        _onQuit = onQuit;
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        GameText.LocaleChanged += RefreshLocalizedTexts;

        if (!_built)
        {
            BuildUi();
        }

        RefreshLocalizedTexts();
        GodotUiAudioBinder.AttachTree(this, _audio);
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        if (!_built)
        {
            BuildUi();
            RefreshLocalizedTexts();
        }
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        base._ExitTree();
    }

    private void BuildUi()
    {
        _built = true;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var backdrop = new ColorRect { Name = "MenuBackdrop", Color = new Color(0.06f, 0.07f, 0.10f, 1f) };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { Name = "MenuCenter" };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var card = new PanelContainer { Name = "MenuCard", CustomMinimumSize = new Vector2(420f, 0f) };
        center.AddChild(card);

        var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        column.AddThemeConstantOverride("separation", 14);
        card.AddChild(column);

        _titleLabel = new Label { Name = "Title", HorizontalAlignment = HorizontalAlignment.Center };
        _titleLabel.AddThemeFontSizeOverride("font_size", 34);
        column.AddChild(_titleLabel);
        column.AddChild(new HSeparator());

        _startButton = AddMenuButton(column, "StartButton", () => _onStartGame?.Invoke());
        _settingsButton = AddMenuButton(column, "SettingsButton", () => _onOpenSettings?.Invoke());
        _quitButton = AddMenuButton(column, "QuitButton", () => _onQuit?.Invoke());

        BuildVersionCorner();
    }

    private void BuildVersionCorner()
    {
        var versionLabel = new Label
        {
            Name = "VersionLabel",
            Text = GameVersion.Display,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        versionLabel.AddThemeFontSizeOverride("font_size", 13);
        versionLabel.AddThemeColorOverride("font_color", new Color(0.66f, 0.72f, 0.82f, 0.88f));
        versionLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, LayoutPresetMode.Minsize);
        versionLabel.GrowHorizontal = GrowDirection.Begin;
        versionLabel.GrowVertical = GrowDirection.Begin;
        versionLabel.OffsetLeft = -24f;
        versionLabel.OffsetRight = -24f;
        versionLabel.OffsetTop = -18f;
        versionLabel.OffsetBottom = -18f;
        AddChild(versionLabel);
    }

    private static Button AddMenuButton(VBoxContainer parent, string name, Action onPressed)
    {
        var button = new Button
        {
            Name = name,
            CustomMinimumSize = new Vector2(0f, 44f)
        };
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }

    private void RefreshLocalizedTexts()
    {
        if (!_built)
        {
            return;
        }

        _titleLabel.Text = GameText.Tr("l10n.common.app_title");
        _startButton.Text = GameText.Tr("l10n.common.btn_start");
        _settingsButton.Text = GameText.Tr("l10n.common.btn_settings");
        _quitButton.Text = GameText.Tr("l10n.common.btn_quit");
    }
}
