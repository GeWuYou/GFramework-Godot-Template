using GFramework.Godot.Generated;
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
    private readonly Vector2[] _diamondPoints = new Vector2[4];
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
        _diamondPoints[0] = center + new Vector2(0f, -radius);
        _diamondPoints[1] = center + new Vector2(radius, 0f);
        _diamondPoints[2] = center + new Vector2(0f, radius);
        _diamondPoints[3] = center + new Vector2(-radius, 0f);
        DrawColoredPolygon(_diamondPoints, activePress ? AccentPressed : AccentNormal);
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
        ThemeTypeVariation = ThemeVariations.PrimaryButton;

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

    private void ApplySecondaryOpenStyles() =>
        ThemeTypeVariation = _compact ? ThemeVariations.MenuSecondaryButtonCompact : ThemeVariations.MenuSecondaryButton;

    private Label EnsureSubtitleLabel()
    {
        if (_subtitleLabel is not null)
        {
            return _subtitleLabel;
        }

        _subtitleLabel = new Label
        {
            Name = "PrimarySubtitle",
            ThemeTypeVariation = ThemeVariations.MutedLabel,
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
