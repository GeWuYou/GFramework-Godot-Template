using GFramework.Godot.UI;
using Godot;

namespace TemplateGame.Menu;

/// <summary>
///     主菜单开放式左轨导航按钮：主 CTA 使用主题 <c>PrimaryButton</c> 实体框（可选副标题行），
///     次级按钮常态无框保持动态封面呼吸感，悬停/聚焦/按压时切换为半透明切角铭牌并绘制左侧亮棱与菱形标，
///     配合 <see cref="GodotButtonFeedback" /> 提供零缩放锐利受光反馈。
/// </summary>
public partial class MainMenuNavButton : Button
{
    private const float DefaultWidth = 320f;
    private const float PrimaryHeight = 52f;
    private const float PrimarySubtitleHeight = 64f;
    private const float SecondaryHeight = 44f;
    private const float SecondaryCompactHeight = 38f;

    private static readonly Color AccentNormal = new(0.49f, 0.69f, 0.95f, 0.92f);
    private static readonly Color AccentPressed = new(0.76f, 0.89f, 1.00f, 1.00f);
    private static readonly Color AccentSubtle = new(0.49f, 0.69f, 0.95f, 0.56f);
    private static readonly Color HoverModulate = new(1.06f, 1.07f, 1.09f, 1.00f);
    private static readonly Color PressModulate = new(0.92f, 0.95f, 0.99f, 1.00f);

    private bool _isPrimary;
    private bool _compact;
    private bool _hovered;
    private bool _focused;
    private bool _pressedDown;
    private string? _subtitle;
    private Label? _subtitleLabel;
    private GodotButtonFeedback? _feedback;

    /// <summary>是否为主行动按钮（使用实体高亮框体）。</summary>
    public bool IsPrimary
    {
        get => _isPrimary;
        set
        {
            if (_isPrimary == value)
            {
                return;
            }

            _isPrimary = value;
            if (IsNodeReady())
            {
                ApplyVisualMode();
            }
        }
    }

    /// <summary>主 CTA 可选底部副标题行；次级模式下自动隐藏。</summary>
    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (string.Equals(_subtitle, normalized, StringComparison.Ordinal))
            {
                return;
            }

            _subtitle = normalized;
            if (IsNodeReady())
            {
                ApplyVisualMode();
            }
        }
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        Alignment = HorizontalAlignment.Left;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () => SetHovered(true);
        MouseExited += () => SetHovered(false);
        FocusEntered += () => { _focused = true; QueueRedraw(); };
        FocusExited += () => { _focused = false; QueueRedraw(); };
        ButtonDown += () => { _pressedDown = true; QueueRedraw(); };
        ButtonUp += () => { _pressedDown = false; QueueRedraw(); };

        _feedback = GodotButtonFeedback.Attach(
            this,
            hoverScale: 1f,
            pressedScale: 1f,
            reducedMotion: () => GodotUiMotion.GlobalReducedMotion,
            render: RenderFeedbackModulate);

        ApplyVisualMode();
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        _feedback?.Dispose();
        _feedback = null;
        base._ExitTree();
    }

    /// <summary>在低高度视口下收紧次级按钮高度，避免左轨溢出。</summary>
    /// <param name="compact">是否启用紧凑高度。</param>
    public void ApplyCompactHeight(bool compact)
    {
        if (_compact == compact)
        {
            return;
        }

        _compact = compact;
        if (IsNodeReady())
        {
            ApplyVisualMode();
        }
    }

    /// <inheritdoc />
    public override void _Draw()
    {
        if (_isPrimary || Disabled)
        {
            return;
        }

        var rect = new Rect2(Vector2.Zero, Size);
        if (rect.Size.X <= 8f || rect.Size.Y <= 8f)
        {
            return;
        }

        var activePress = _pressedDown || ButtonPressed;
        if (!_hovered && !_focused && !activePress)
        {
            return;
        }

        var barCol = activePress ? AccentPressed : (_hovered ? AccentNormal : AccentSubtle);
        DrawLine(new Vector2(2f, 5f), new Vector2(2f, rect.Size.Y - 5f), barCol, 2.0f, antialiased: true);
        if (_hovered && !activePress)
        {
            var sheenEnd = MathF.Min(rect.Size.X - 6f, rect.Size.X * 0.62f);
            DrawLine(
                new Vector2(5f, rect.Size.Y - 2f),
                new Vector2(sheenEnd, rect.Size.Y - 2f),
                AccentNormal with { A = 0.30f },
                1.0f);
        }

        var center = new Vector2(12f, rect.Size.Y * 0.5f);
        var radius = activePress ? 3.2f : 3.8f;
        Vector2[] diamond =
        [
            center + new Vector2(0f, -radius),
            center + new Vector2(radius, 0f),
            center + new Vector2(0f, radius),
            center + new Vector2(-radius, 0f)
        ];
        DrawColoredPolygon(diamond, activePress ? AccentPressed : AccentNormal);
    }

    private void SetHovered(bool hovered)
    {
        _hovered = hovered;
        QueueRedraw();
    }

    private void RenderFeedbackModulate(bool hovered, bool focused, bool pressed)
    {
        if (!GodotObject.IsInstanceValid(this))
        {
            return;
        }

        if (Disabled || GodotUiMotion.GlobalReducedMotion)
        {
            SelfModulate = Colors.White;
            return;
        }

        SelfModulate = pressed ? PressModulate : (hovered || focused) ? HoverModulate : Colors.White;
    }

    private void ApplyVisualMode()
    {
        var hasSubtitle = _isPrimary && !string.IsNullOrEmpty(_subtitle);
        var targetH = _isPrimary
            ? (hasSubtitle ? PrimarySubtitleHeight : PrimaryHeight)
            : (_compact ? SecondaryCompactHeight : SecondaryHeight);
        CustomMinimumSize = new Vector2(MathF.Max(CustomMinimumSize.X, DefaultWidth), targetH);

        if (_isPrimary)
        {
            ApplyPrimaryStyles(hasSubtitle);
        }
        else
        {
            if (_subtitleLabel is not null)
            {
                _subtitleLabel.Visible = false;
            }

            ApplySecondaryOpenStyles();
        }

        QueueRedraw();
    }

    private void ApplyPrimaryStyles(bool hasSubtitle)
    {
        ClearSecondaryStyleOverrides();
        ThemeTypeVariation = "PrimaryButton";

        if (!hasSubtitle)
        {
            if (_subtitleLabel is not null)
            {
                _subtitleLabel.Visible = false;
            }

            return;
        }

        var label = EnsureSubtitleLabel();
        label.Text = _subtitle!;
        label.Visible = true;
    }

    private void ApplySecondaryOpenStyles()
    {
        ThemeTypeVariation = string.Empty;
        var padY = _compact ? 6f : 8f;
        var empty = new StyleBoxEmpty
        {
            ContentMarginLeft = 24f,
            ContentMarginTop = padY,
            ContentMarginRight = 16f,
            ContentMarginBottom = padY
        };
        var hover = CreatePlaqueStyle(
            new Color(0.118f, 0.149f, 0.212f, 0.80f),
            new Color(0.39f, 0.54f, 0.76f, 0.56f),
            padY);
        var pressed = CreatePlaqueStyle(
            new Color(0.078f, 0.098f, 0.145f, 0.92f),
            new Color(0.56f, 0.76f, 0.98f, 0.82f),
            padY);

        AddThemeStyleboxOverride("normal", empty);
        AddThemeStyleboxOverride("hover", hover);
        AddThemeStyleboxOverride("pressed", pressed);
        AddThemeStyleboxOverride("hover_pressed", pressed);
        AddThemeStyleboxOverride("disabled", empty);

        AddThemeColorOverride("font_color", new Color(0.84f, 0.89f, 0.96f, 0.92f));
        AddThemeColorOverride("font_hover_color", Colors.White);
        AddThemeColorOverride("font_focus_color", new Color(0.95f, 0.98f, 1.0f, 1.0f));
        AddThemeColorOverride("font_pressed_color", AccentPressed);
        AddThemeColorOverride("font_disabled_color", new Color(0.52f, 0.57f, 0.66f, 0.62f));
    }

    private void ClearSecondaryStyleOverrides()
    {
        RemoveThemeStyleboxOverride("normal");
        RemoveThemeStyleboxOverride("hover");
        RemoveThemeStyleboxOverride("pressed");
        RemoveThemeStyleboxOverride("hover_pressed");
        RemoveThemeStyleboxOverride("disabled");
        RemoveThemeColorOverride("font_color");
        RemoveThemeColorOverride("font_hover_color");
        RemoveThemeColorOverride("font_focus_color");
        RemoveThemeColorOverride("font_pressed_color");
        RemoveThemeColorOverride("font_disabled_color");
    }

    private static StyleBoxFlat CreatePlaqueStyle(Color bg, Color border, float padY) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 2,
        BorderWidthTop = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomRight = 4,
        CornerRadiusBottomLeft = 4,
        ContentMarginLeft = 24f,
        ContentMarginTop = padY,
        ContentMarginRight = 16f,
        ContentMarginBottom = padY
    };

    private Label EnsureSubtitleLabel()
    {
        if (_subtitleLabel is not null)
        {
            return _subtitleLabel;
        }

        _subtitleLabel = new Label
        {
            Name = "PrimarySubtitle",
            ThemeTypeVariation = "MutedLabel",
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            ClipText = true,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        AddChild(_subtitleLabel);
        _subtitleLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _subtitleLabel.OffsetLeft = 16f;
        _subtitleLabel.OffsetRight = -16f;
        _subtitleLabel.OffsetTop = -22f;
        _subtitleLabel.OffsetBottom = -5f;
        return _subtitleLabel;
    }
}
