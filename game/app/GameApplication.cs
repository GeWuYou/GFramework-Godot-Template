using GFramework.Core.Abstractions.Pause;
using GFramework.Game.Abstractions.Scene;
using GFramework.Game.Abstractions.UI;
using GFramework.Godot.Generated;
using TemplateGame.Core.Session;
using TemplateGame.Gameplay;
using TemplateGame.Localization;
using TemplateGame.Presentation;
using TemplateGame.Settings;

namespace TemplateGame.App;

/// <summary>
///     顶层导航与用例编排器：负责主菜单路由、保留模态弹窗（暂停/设置）、玩法场景切换、会话重启与转场协调。
/// </summary>
internal sealed class GameApplication(
    GameSession session,
    ISceneRouter scenes,
    IUiService ui,
    ISceneTransitionCoordinator transitions,
    SceneTransitionOverlay transitionOverlay,
    SettingsModal settingsModal)
{
    private static readonly UiRouteOptions PageOptions = new()
    {
        AllowBack = false,
        CapturedActions = UiInputActionMask.None
    };

    private static readonly UiRouteOptions PauseModalOptions = new()
    {
        Kind = UiRouteKind.Window,
        Layer = 70,
        Modal = true,
        ShowScrim = true,
        PauseWhileVisible = true,
        PauseGroup = PauseGroup.Gameplay,
        ContinueProcessingWhenPaused = true,
        CapturedActions = UiInputActionMask.Cancel,
        AllowBack = true,
        RetainInstance = true
    };

    private static readonly UiRouteOptions SettingsModalOptions = new()
    {
        Kind = UiRouteKind.Window,
        Layer = 80,
        Modal = true,
        ShowScrim = true,
        PauseWhileVisible = true,
        PauseGroup = PauseGroup.Gameplay,
        ContinueProcessingWhenPaused = true,
        CapturedActions = UiInputActionMask.Cancel,
        AllowBack = true,
        RetainInstance = true
    };

    internal static readonly UiRoute MainMenuRoute = new("main_menu", PageOptions);
    internal static readonly UiRoute PauseMenuRoute = new("pause_menu", PauseModalOptions);
    internal static readonly UiRoute SettingsModalRoute = new("settings_modal", SettingsModalOptions);
    internal const string GameplaySceneKey = "gameplay";

    internal GameSession Session => session;
    internal GameplayScreen? Screen => scenes.Current?.Original as GameplayScreen;

    internal async Task StartAsync()
    {
        await ui.ReplaceAsync(MainMenuRoute).ConfigureAwait(true);
    }

    internal Task OpenPauseMenuAsync() => ui.ShowAsync(PauseMenuRoute);

    internal Task ClosePauseMenuAsync() => CloseRouteIfOpenAsync(PauseMenuRoute.Key);

    internal Task OpenSettingsModalAsync() => ui.ShowAsync(SettingsModalRoute);

    internal Task CloseSettingsModalAsync(bool revertDraft = true)
    {
        settingsModal.SetNextCloseRevertDraft(revertDraft);
        return CloseRouteIfOpenAsync(SettingsModalRoute.Key);
    }

    internal async Task CloseAllOverlaysAsync()
    {
        await CloseSettingsModalAsync(revertDraft: true).ConfigureAwait(true);
        await ClosePauseMenuAsync().ConfigureAwait(true);
    }

    internal Task StartGameAsync(int? seed = null) =>
        RunTransitionAsync(GameText.Tr(LocalizationKeys.L10n.CommonGameplayHeading), async _ =>
        {
            session.StartNewRun(seed);
            await ui.ClearAsync().ConfigureAwait(true);
            await scenes.ReplaceAsync(GameplaySceneKey).ConfigureAwait(true);
        });

    internal Task ReturnMainMenuAsync() =>
        RunTransitionAsync(GameText.Tr(LocalizationKeys.L10n.CommonAppTitle), async _ =>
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

    private async Task CloseRouteIfOpenAsync(string routeKey)
    {
        foreach (var view in ui.Snapshot.Views)
        {
            if (string.Equals(view.RouteKey, routeKey, StringComparison.Ordinal))
            {
                _ = await ui.CloseAsync(view.Handle).ConfigureAwait(true);
                return;
            }
        }
    }

    private async Task RunTransitionAsync(string heading, Func<CancellationToken, Task> switchAction)
    {
        await CloseAllOverlaysAsync().ConfigureAwait(true);
        transitionOverlay.ConfigureNext(heading);
        await transitions.RunAsync(switchAction).ConfigureAwait(true);
    }
}
