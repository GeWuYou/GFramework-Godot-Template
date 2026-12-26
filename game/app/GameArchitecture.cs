using GFramework.Core.Abstractions.Architectures;
using GFramework.Core.Architectures;
using GFramework.Game.Abstractions.Runtime;
using GFramework.Game.Abstractions.Scene;
using GFramework.Game.Abstractions.UI;
using GFramework.Game.Data;
using GFramework.Game.UI;
using GFramework.Godot.Host;
using GFramework.Godot.Scene;
using GFramework.Godot.UI;
using Microsoft.Extensions.DependencyInjection;
using TemplateGame.Core.Content;
using TemplateGame.Core.Session;
using TemplateGame.Gameplay;
using TemplateGame.Menu;

namespace TemplateGame.App;

/// <summary>
///     单一组合根：注册 GFramework DI 服务、UI 路由、场景工厂与转场协调器（零 Autoload）。
/// </summary>
internal sealed class GameArchitecture(GameRoot host, IGameDispatcher dispatcher) : Architecture, IAsyncArchitectureHost
{
    private GameApplication? _application;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton(host);
        services.AddSingleton(host.Audio);
        services.AddSingleton(host.Settings);
        services.AddSingleton(_ => new GameSession(GameCatalog.Default));
        services.AddDocumentStorage(host.Documents);

        services.AddGodotGameRuntime(
            dispatcher,
            CreateRoutes(),
            host.HostUiRoot,
            CreateSceneFactory(),
            host,
            host.Transition,
            skipAnimation: host.IsSmokeMode);

        services.AddSingleton(provider => new GameApplication(
            provider.GetRequiredService<GameSession>(),
            provider.GetRequiredService<ISceneRouter>(),
            provider.GetRequiredService<IUiService>(),
            provider.GetRequiredService<ISceneTransitionCoordinator>(),
            host.Transition,
            host.CloseAllOverlays));
    }

    private UiRegistry CreateRoutes()
    {
        var routes = new UiRegistry();
        routes.RegisterGodotScene<MainMenu>(GameApplication.MainMenuRoute, host.MainMenuScene, (menu, _) =>
        {
            menu.Configure(
                host.Audio,
                host.RequestStartGame,
                host.OpenSettingsModal,
                host.RequestQuit);
        });
        return routes;
    }

    private ISceneFactory CreateSceneFactory()
    {
        var registry = new GodotSceneRegistry();
        registry.RegisterGodotScene<GameplayScreen>(
            GameApplication.GameplaySceneKey,
            host.GameplayScene,
            screen =>
            {
                var app = _application ?? throw new InvalidOperationException("GameApplication is not attached.");
                screen.Configure(
                    app.Session,
                    host.Audio,
                    host.OpenSettingsModal,
                    host.RequestReturnMainMenu,
                    host.OpenPauseMenu);
            });
        return new GodotSceneFactory(registry);
    }

    ValueTask IAsyncArchitectureHost.StartHostAsync(CancellationToken cancellationToken) =>
        new(dispatcher.InvokeAsync(async () =>
        {
            _application = Services.GetRequiredService<GameApplication>();
            host.AttachApplication(_application);
            await _application.StartAsync().ConfigureAwait(true);
        }, cancellationToken));

    protected override ValueTask OnStoppingAsync() =>
        new(dispatcher.InvokeAsync(() => _application?.StopAsync() ?? Task.CompletedTask));
}
