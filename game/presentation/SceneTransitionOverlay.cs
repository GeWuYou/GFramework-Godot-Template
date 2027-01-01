using GFramework.Godot.Generated;
using GFramework.Godot.Scene;
using GFramework.Godot.UI;
using Godot;

namespace TemplateGame.Presentation;

/// <summary>
///     顶层场景转场幕布：继承 <see cref="GodotSceneTransitionCurtain" />，在主菜单与玩法场景切换期间提供平滑淡入淡出、
///     减少动态适配与输入隔离。
/// </summary>
public partial class SceneTransitionOverlay : GodotSceneTransitionCurtain
{
    private ColorRect _curtain = null!;
    private CenterContainer _tipLayer = null!;
    private Label _headingLabel = null!;
    private string _nextHeading = string.Empty;
    private bool _nextShowHeading;

    /// <inheritdoc />
    protected override Control Curtain => _curtain;

    /// <inheritdoc />
    protected override Control TipLayer => _tipLayer;

    /// <inheritdoc />
    protected override double CloseSeconds => 0.18;

    /// <inheritdoc />
    protected override double OpenSeconds => 0.20;

    /// <inheritdoc />
    protected override double HoldSeconds => 0.35;

    /// <inheritdoc />
    protected override bool ReducedMotion => GodotUiMotion.GlobalReducedMotion;

    /// <inheritdoc />
    public override void _Ready()
    {
        Layer = 90;
        BuildCurtain();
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
        _headingLabel.Text = _nextHeading;
        _tipLayer.Visible = _nextShowHeading;
        _tipLayer.Modulate = new Color(1f, 1f, 1f, 0f);
        return _nextShowHeading;
    }

    private void BuildCurtain()
    {
        _curtain = new ColorRect
        {
            Name = "TransitionCurtain",
            Color = new Color(0.04f, 0.05f, 0.08f, 1f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_curtain);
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
