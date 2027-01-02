using GFramework.Godot.Generated;
using GFramework.Godot.Scene;
using GFramework.Godot.UI;
using Godot;

namespace TemplateGame.Presentation;

/// <summary>
///     顶层场景转场幕布：继承 <see cref="GodotFadeTransitionCurtain" />，复用框架全屏淡入淡出背景、
///     输入隔离与无障碍减少动态适配，并在满幕阶段叠加可选标题文案层。
/// </summary>
public partial class SceneTransitionOverlay : GodotFadeTransitionCurtain
{
    private static readonly Color FallbackFadeColor = new(0.04f, 0.05f, 0.08f, 1f);
    private CenterContainer _tipLayer = null!;
    private Label _headingLabel = null!;
    private string _nextHeading = string.Empty;
    private bool _nextShowHeading;

    /// <inheritdoc />
    protected override Control TipLayer => _tipLayer;

    /// <inheritdoc />
    protected override double HoldSeconds => 0.35;

    /// <inheritdoc />
    protected override bool ReducedMotion => UseReducedMotion || GodotUiMotion.GlobalReducedMotion;

    /// <inheritdoc />
    public override void _Ready()
    {
        FadeColor = ResolveFadeColor();
        OverlayLayer = 90;
        CloseDurationSeconds = 0.18;
        OpenDurationSeconds = 0.20;
        base._Ready();
        BuildHeadingLayer();
    }

    /// <summary>配置下一次转场闭幕时展示的可选标题文案。</summary>
    /// <param name="heading">转场标题。</param>
    /// <param name="showHeading">是否在满幕阶段短暂显示标题。</param>
    public void ConfigureNext(string heading, bool showHeading = false)
    {
        _nextHeading = heading;
        _nextShowHeading = showHeading && !string.IsNullOrWhiteSpace(heading);
    }

    /// <inheritdoc />
    protected override bool PrepareTransition()
    {
        FadeColor = ResolveFadeColor();
        _headingLabel.Text = _nextHeading;
        _tipLayer.Visible = _nextShowHeading;
        _tipLayer.Modulate = new Color(1f, 1f, 1f, 0f);
        return _nextShowHeading;
    }

    private Color ResolveFadeColor()
    {
        var activeTheme = ResolveActiveTheme();
        return activeTheme is not null
            ? new GodotThemeTokenReader(activeTheme).GetColor(ThemeColors.TransitionCurtainName, FallbackFadeColor)
            : FallbackFadeColor;
    }

    private Theme? ResolveActiveTheme()
    {
        for (var current = GetParent(); current is not null; current = current.GetParent())
        {
            if (current is Control { Theme: { } controlTheme })
            {
                return controlTheme;
            }
        }

        return GetWindow()?.Theme ?? ThemeDB.GetProjectTheme();
    }

    private void BuildHeadingLayer()
    {
        _tipLayer = new CenterContainer
        {
            Name = "TransitionTipLayer",
            Visible = false,
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _tipLayer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_tipLayer);

        _headingLabel = new Label
        {
            Name = "TransitionHeadingLabel",
            ThemeTypeVariation = ThemeVariations.TitleLabel,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _tipLayer.AddChild(_headingLabel);
    }
}
