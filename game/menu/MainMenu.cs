using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.App;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Menu;

/// <summary>
///     主菜单开放式左轨界面：支持通过 <see cref="IMainMenuBackdropHost" /> 插拔全屏动态封面，
///     叠加 5 段 GPU 平滑左侧可读性遮罩、微视差环境粒子、无外框标题铭牌与动效导航按钮，并实时响应语言切换。
/// </summary>
public partial class MainMenu : Control
{
    private const float MaxParallaxPx = 12f;

    private readonly List<MenuAmbientParticle> _particles = MainMenuScrimRenderer.CreateInitialParticles();
    private GameAudioService? _audio;
    private Action? _onStartGame;
    private Action? _onOpenSettings;
    private Action? _onQuit;
    private IMainMenuBackdropHost? _backdropHost;
    private Control? _mountedBackdrop;
    private bool _built;
    private bool _suspended;
    private float _elapsed;
    private Vector2 _parallaxOffset;

    private Control _backdropSlot = null!;
    private Control _scrimOverlay = null!;
    private MarginContainer _leftRailMargin = null!;
    private VBoxContainer _railColumn = null!;
    private Label _titleLabel = null!;
    private Label _subtitleLabel = null!;
    private MainMenuNavButton _startButton = null!;
    private MainMenuNavButton _settingsButton = null!;
    private MainMenuNavButton _quitButton = null!;

    internal void Configure(
        GameAudioService audio,
        Action onStartGame,
        Action onOpenSettings,
        Action onQuit,
        IMainMenuBackdropHost? backdropHost = null)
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

        if (backdropHost is not null)
        {
            AttachBackdropHost(backdropHost);
        }

        RefreshLocalizedTexts();
        GodotUiAudioBinder.AttachTree(this, _audio);
    }

    /// <summary>挂载或替换可插拔主菜单动态背景宿主。</summary>
    /// <param name="backdropHost">外部背景宿主；传入 <see langword="null" /> 时切回默认大气背景。</param>
    public void AttachBackdropHost(IMainMenuBackdropHost? backdropHost)
    {
        DetachMountedBackdrop(releaseHost: false);
        _backdropHost = backdropHost;
        if (_built)
        {
            MountActiveBackdrop();
        }
    }

    /// <summary>在弹窗打开或失焦时挂起主菜单动态封面与粒子步进，关闭后无缝恢复。</summary>
    /// <param name="suspended">是否挂起。</param>
    public void SetBackdropSuspended(bool suspended)
    {
        if (_suspended == suspended)
        {
            return;
        }

        _suspended = suspended;
        _backdropHost?.SetSuspended(suspended);
    }

    /// <summary>可选设置标题下方副标题文案；为空时自动隐藏。</summary>
    /// <param name="subtitle">本地化后的副标题文本。</param>
    public void SetSubtitle(string? subtitle)
    {
        if (!_built)
        {
            return;
        }

        var hasText = !string.IsNullOrWhiteSpace(subtitle);
        _subtitleLabel.Text = hasText ? subtitle!.Trim() : string.Empty;
        _subtitleLabel.Visible = hasText;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        if (!_built)
        {
            BuildUi();
            RefreshLocalizedTexts();
        }

        MountActiveBackdrop();
        Resized += ApplyResponsiveRailMargins;
        ApplyResponsiveRailMargins();

        if (!ShouldSkipEntranceAnimation())
        {
            _railColumn.Modulate = new Color(1f, 1f, 1f, 0f);
        }

        Callable.From(PlayEntranceAnimation).CallDeferred();
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        GameText.LocaleChanged -= RefreshLocalizedTexts;
        Resized -= ApplyResponsiveRailMargins;
        DetachMountedBackdrop(releaseHost: _backdropHost is { RendersExternally: false });
        base._ExitTree();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (_suspended || !IsVisibleInTree())
        {
            return;
        }

        var rect = GetRect();
        if (rect.Size.X <= 1f || rect.Size.Y <= 1f)
        {
            return;
        }

        var dt = MathF.Min(0.1f, (float)delta);
        if (!GodotUiMotion.GlobalReducedMotion)
        {
            _elapsed += dt;
            UpdateParallax(rect, dt);
            MainMenuScrimRenderer.StepParticles(_particles, rect, _elapsed, dt);
            _backdropHost?.SetParallaxOffset(_parallaxOffset);
        }

        QueueRedraw();
        _scrimOverlay.QueueRedraw();
    }

    /// <inheritdoc />
    public override void _Draw()
    {
        if (_backdropHost is { RendersExternally: true } || _mountedBackdrop is not null)
        {
            return;
        }

        MainMenuScrimRenderer.DrawDefaultAtmosphere(this, GetRect(), _elapsed, _parallaxOffset);
    }

    private void BuildUi()
    {
        _built = true;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _backdropSlot = new Control
        {
            Name = "MenuBackdropSlot",
            MouseFilter = MouseFilterEnum.Ignore,
            ClipContents = true
        };
        _backdropSlot.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_backdropSlot);

        _scrimOverlay = new ScrimOverlayNode(this)
        {
            Name = "MenuScrimOverlay",
            MouseFilter = MouseFilterEnum.Ignore
        };
        _scrimOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_scrimOverlay);

        BuildLeftRail();
        BuildVersionCorner();
    }

    private void BuildLeftRail()
    {
        _leftRailMargin = new MarginContainer
        {
            Name = "LeftRailMargin",
            ThemeTypeVariation = ThemeVariations.LeftRailMargin,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _leftRailMargin.SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
        _leftRailMargin.OffsetRight = 460f;
        AddChild(_leftRailMargin);

        var center = new CenterContainer { Name = "RailCenter", MouseFilter = MouseFilterEnum.Ignore };
        _leftRailMargin.AddChild(center);

        _railColumn = new VBoxContainer
        {
            Name = "MenuRailColumn",
            ThemeTypeVariation = ThemeVariations.MenuRailColumn,
            CustomMinimumSize = new Vector2(340f, 0f),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        center.AddChild(_railColumn);

        BuildHeaderBlock(_railColumn);
        _railColumn.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 18f), MouseFilter = MouseFilterEnum.Ignore });

        _startButton = AddNavButton(_railColumn, "StartButton", isPrimary: true, useBackCue: false, () => _onStartGame?.Invoke());
        _settingsButton = AddNavButton(_railColumn, "SettingsButton", isPrimary: false, useBackCue: false, () => _onOpenSettings?.Invoke());
        _railColumn.AddChild(new HSeparator());
        _quitButton = AddNavButton(_railColumn, "QuitButton", isPrimary: false, useBackCue: true, () => _onQuit?.Invoke());
        GodotUiAudioBinder.MarkCustomClick(_quitButton);
    }

    private void BuildHeaderBlock(VBoxContainer parent)
    {
        _titleLabel = new Label
        {
            Name = "Title",
            ThemeTypeVariation = ThemeVariations.HeroTitleLabel,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        parent.AddChild(_titleLabel);

        var rule = new TitleAccentRule { Name = "TitleRule", CustomMinimumSize = new Vector2(0f, 10f), MouseFilter = MouseFilterEnum.Ignore };
        parent.AddChild(rule);

        _subtitleLabel = new Label
        {
            Name = "Subtitle",
            ThemeTypeVariation = ThemeVariations.MutedLabel,
            HorizontalAlignment = HorizontalAlignment.Left,
            Visible = false
        };
        parent.AddChild(_subtitleLabel);
    }

    private void BuildVersionCorner()
    {
        var versionLabel = new Label
        {
            Name = "VersionLabel",
            Text = GameVersion.Display,
            ThemeTypeVariation = ThemeVariations.MutedLabel,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = MouseFilterEnum.Ignore
        };
        versionLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, LayoutPresetMode.Minsize);
        versionLabel.GrowHorizontal = GrowDirection.Begin;
        versionLabel.GrowVertical = GrowDirection.Begin;
        versionLabel.OffsetLeft = -24f;
        versionLabel.OffsetRight = -24f;
        versionLabel.OffsetTop = -18f;
        versionLabel.OffsetBottom = -18f;
        AddChild(versionLabel);
    }

    private MainMenuNavButton AddNavButton(
        VBoxContainer parent,
        string name,
        bool isPrimary,
        bool useBackCue,
        Action onPressed)
    {
        var button = new MainMenuNavButton
        {
            Name = name,
            IsPrimary = isPrimary,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        button.Pressed += () =>
        {
            if (useBackCue)
            {
                _audio?.Play(UiCue.Back);
            }

            onPressed();
        };
        parent.AddChild(button);
        return button;
    }

    private void MountActiveBackdrop()
    {
        if (!_built || _backdropHost is null)
        {
            return;
        }

        if (_backdropHost.RendersExternally)
        {
            _ = _backdropHost.AcquireBackdrop();
            _backdropHost.SetSuspended(_suspended);
            return;
        }

        if (_mountedBackdrop is not null && GodotObject.IsInstanceValid(_mountedBackdrop))
        {
            return;
        }

        var view = _backdropHost.AcquireBackdrop();
        if (view is null)
        {
            return;
        }

        _mountedBackdrop = view;
        if (view.GetParent() is null)
        {
            view.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _backdropSlot.AddChild(view);
        }

        _backdropHost.SetSuspended(_suspended);
    }

    private void DetachMountedBackdrop(bool releaseHost)
    {
        if (_mountedBackdrop is not null && GodotObject.IsInstanceValid(_mountedBackdrop))
        {
            if (_mountedBackdrop.GetParent() == _backdropSlot)
            {
                _backdropSlot.RemoveChild(_mountedBackdrop);
            }

            _mountedBackdrop = null;
        }

        if (releaseHost)
        {
            _backdropHost?.ReleaseBackdrop();
        }
    }

    private void ApplyResponsiveRailMargins()
    {
        if (!_built)
        {
            return;
        }

        var compact = Size.Y > 1f && Size.Y <= 780f;
        _leftRailMargin.ThemeTypeVariation = compact ? ThemeVariations.LeftRailMarginCompact : ThemeVariations.LeftRailMargin;
        _railColumn.ThemeTypeVariation = compact ? ThemeVariations.MenuRailColumnCompact : ThemeVariations.MenuRailColumn;
        _startButton.ApplyCompactHeight(compact);
        _settingsButton.ApplyCompactHeight(compact);
        _quitButton.ApplyCompactHeight(compact);
    }

    private void PlayEntranceAnimation()
    {
        if (!GodotObject.IsInstanceValid(_railColumn) || !IsInsideTree())
        {
            return;
        }

        if (ShouldSkipEntranceAnimation())
        {
            _railColumn.Modulate = Colors.White;
        }
        else
        {
            _ = GodotUiMotion.AnimateEntrance(_railColumn, offsetY: 16f, durationSeconds: 0.26);
        }

        _startButton.GrabFocus();
    }

    private bool ShouldSkipEntranceAnimation()
    {
        if (GodotUiMotion.GlobalReducedMotion)
        {
            return true;
        }

        for (Node? cur = this; cur is not null; cur = cur.GetParent())
        {
            if (cur is GameRoot root)
            {
                return root.IsSmokeMode;
            }
        }

        return false;
    }

    private void UpdateParallax(Rect2 rect, float dt)
    {
        var mouse = GetLocalMousePosition();
        var norm = new Vector2(
            Math.Clamp((mouse.X / rect.Size.X) - 0.5f, -0.5f, 0.5f),
            Math.Clamp((mouse.Y / rect.Size.Y) - 0.5f, -0.5f, 0.5f));
        var target = new Vector2(
            Math.Clamp(-norm.X * 22f, -MaxParallaxPx, MaxParallaxPx),
            Math.Clamp(-norm.Y * 18f, -MaxParallaxPx, MaxParallaxPx));
        _parallaxOffset = _parallaxOffset.Lerp(target, MathF.Min(1f, dt * 4.5f));
    }

    private void DrawScrimOverlay(Control canvas) =>
        MainMenuScrimRenderer.DrawLiveCoverOverlay(canvas, canvas.GetRect(), _elapsed, _parallaxOffset, _particles);

    private void RefreshLocalizedTexts()
    {
        if (!_built)
        {
            return;
        }

        _titleLabel.Text = GameText.Tr(LocalizationKeys.L10n.CommonAppTitle);
        _startButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnStart);
        _settingsButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnSettings);
        _quitButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnQuit);
    }

    private sealed partial class ScrimOverlayNode(MainMenu owner) : Control
    {
        public override void _Draw() => owner.DrawScrimOverlay(this);
    }

    private sealed partial class TitleAccentRule : Control
    {
        private static readonly Color LineBase = new(0.45f, 0.57f, 0.74f, 0.72f);
        private static readonly Color LineBright = new(0.70f, 0.84f, 0.99f, 0.58f);
        private static readonly Color PipColor = new(0.62f, 0.80f, 0.98f, 0.94f);

        public override void _Draw()
        {
            var w = Size.X;
            var cy = MathF.Round(Size.Y * 0.5f);
            if (w < 40f)
            {
                return;
            }

            var rightEnd = w * 0.84f;
            DrawLine(new Vector2(8f, cy), new Vector2(rightEnd, cy), LineBase, 1.2f, antialiased: true);
            DrawLine(new Vector2(8f, cy - 0.8f), new Vector2(rightEnd * 0.68f, cy - 0.8f), LineBright, 0.9f, antialiased: true);
            DrawDiamond(new Vector2(3.5f, cy), 3.4f, PipColor);
            DrawDiamond(new Vector2(rightEnd + 5f, cy), 2.5f, LineBase);
        }

        private void DrawDiamond(Vector2 c, float r, Color col)
        {
            Vector2[] pts =
            [
                c + new Vector2(0f, -r),
                c + new Vector2(r, 0f),
                c + new Vector2(0f, r),
                c + new Vector2(-r, 0f)
            ];
            DrawColoredPolygon(pts, col);
        }
    }
}
