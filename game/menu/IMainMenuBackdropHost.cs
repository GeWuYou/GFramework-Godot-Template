using Godot;

namespace TemplateGame.Menu;

/// <summary>
///     主菜单全屏动态背景宿主的通用插槽协议：允许具体游戏注入实景战场、动态场景或自定义封面，
///     并在打开设置弹窗/切入对局时精确控制挂起、微视差与资源释放。
/// </summary>
public interface IMainMenuBackdropHost
{
    /// <summary>
    ///     为 <see langword="true" /> 时表示宿主已在主菜单下方独立挂载持久图层（例如 <c>UiRoot</c> 底层），
    ///     主菜单将保持背景透明并仅绘制可读性遮罩；为 <see langword="false" /> 时由主菜单挂载 <see cref="AcquireBackdrop" /> 返回的控件。
    /// </summary>
    bool RendersExternally => false;

    /// <summary>主菜单激活时获取或恢复背景视图控件；若外部渲染或回退默认背景可返回 <see langword="null" />。</summary>
    Control? AcquireBackdrop();

    /// <summary>在弹窗打开、失焦或切至不透明子页时挂起背景模拟，关闭后无缝恢复。</summary>
    /// <param name="suspended">是否挂起背景渲染与模拟。</param>
    void SetSuspended(bool suspended);

    /// <summary>主菜单退出或切入真实对局时释放底层背景资源。</summary>
    void ReleaseBackdrop();

    /// <summary>可选接收主菜单鼠标微视差偏移（单位：屏幕像素）。</summary>
    /// <param name="screenOffsetPx">限制在安全范围内的视差偏移。</param>
    void SetParallaxOffset(Vector2 screenOffsetPx)
    {
    }
}
