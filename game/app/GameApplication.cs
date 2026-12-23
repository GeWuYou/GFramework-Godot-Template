using GFramework.Game.Abstractions.Scene;
using GFramework.Game.Abstractions.UI;
using TemplateGame.Core.Session;
using TemplateGame.Gameplay;
using TemplateGame.Localization;
using TemplateGame.Presentation;

namespace TemplateGame.App;

/// <summary>
///     顶层导航与用例编排器：负责主菜单路由与玩法场景之间的切换、会话重启与转场协调。
/// </summary>
internal sealed class GameApplication(
    GameSession session,
    ISceneRouter scenes,
    IUiService ui,
    ISceneTransitionCoordinator transitions,
    SceneTransitionOverlay transitionOverlay,
    Action? onCloseSettingsModal = null)
{
    private static readonly UiRouteOptions PageOptions = new()
    {
        AllowBack = false,
        CapturedActions = UiInputActionMask.None
    };

    internal static readonly UiRoute MainMenuRoute = new("main_menu", PageOptions);
    internal const string GameplaySceneKey = "gameplay";

    internal GameSession Session => session;
    internal GameplayScreen? Screen => scenes.Current?.Original as GameplayScreen;

    internal async Task StartAsync()
    {
        await ui.ReplaceAsync(MainMenuRoute).ConfigureAwait(true);
    }

    internal Task StartGameAsync(int? seed = null) =>
        RunTransitionAsync(GameText.Tr("l10n.common.gameplay_heading"), async _ =>
        {
            session.StartNewRun(seed);
            await ui.ClearAsync().ConfigureAwait(true);
            await scenes.ReplaceAsync(GameplaySceneKey).ConfigureAwait(true);
        });

    internal Task ReturnMainMenuAsync() =>
        RunTransitionAsync(GameText.Tr("l10n.common.app_title"), async _ =>
        {
            await scenes.ClearAsync().ConfigureAwait(true);
            await ui.ReplaceAsync(MainMenuRoute).ConfigureAwait(true);
        });

    internal async Task StopAsync()
    {
        await transitions.StopAsync().ConfigureAwait(true);
        await scenes.ClearAsync().ConfigureAwait(true);
        await ui.ClearAsync().ConfigureAwait(true);
    }

    private Task RunTransitionAsync(string heading, Func<CancellationToken, Task> switchAction)
    {
        onCloseSettingsModal?.Invoke();
        transitionOverlay.ConfigureNext(heading);
        return transitions.RunAsync(switchAction);
    }
}
