using GFramework.Core.Abstractions.Architectures;
using GFramework.Core.Abstractions.Localization;
using GFramework.Core.Abstractions.Pause;
using GFramework.Core.Abstractions.Properties;
using GFramework.Core.Architectures;
using GFramework.Game.Abstractions.Runtime;
using GFramework.Game.Abstractions.Scene;
using GFramework.Game.Abstractions.UI;
using GFramework.Game.Data;
using GFramework.Game.UI;
using GFramework.Godot.Generated;
using GFramework.Godot.Host;
using GFramework.Godot.Localization;
using GFramework.Godot.Pause;
using GFramework.Godot.Scene;
using GFramework.Godot.UI;
using Godot;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TemplateGame.Core.Content;
using TemplateGame.Core.Session;
using TemplateGame.Gameplay;
using TemplateGame.Localization;
using TemplateGame.Menu;
using TemplateGame.Save;

namespace TemplateGame.App;

/// <summary>
///     单一组合根：注册 GFramework DI 服务、本地化、暂停处理器、UI 保留路由、场景工厂与带暂停锁的转场协调器（零 Autoload）。
/// </summary>
internal sealed class GameArchitecture(GameRoot host, IGameDispatcher dispatcher, ILoggerFactory loggerFactory)
    : Architecture(new ArchitectureConfiguration
    {
        LoggerProperties = new LoggerProperties { LoggerFactory = loggerFactory }
    }), IAsyncArchitectureHost
{
    private GameApplication? _application;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton(loggerFactory);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddSingleton(host);
        services.AddSingleton(host.Audio);
        services.AddSingleton(host.Settings);
        services.AddSingleton<ILocalizationService>(GameText.Service);
        services.AddSingleton(GameText.Service);
        services.AddSingleton(_ => new GameSession(GameCatalog.Default));
        services.AddSingleton(_ => new GameSaveService(host.Documents));
        services.AddDocumentStorage(host.Documents);
        services.AddSingleton(_ => new GodotPauseHandler(host.GetTree()));

        services.AddGodotGameRuntime(
            dispatcher,
            CreateRoutes(),
            host.HostUiRoot,
            CreateSceneFactory(),
            host,
            host.Transition,
            skipAnimation: host.IsSmokeMode,
            options: new GodotRuntimeOptions
            {
                WireUiInputBridge = true,
                PauseDuringTransition = true,
                TransitionPauseGroup = PauseGroup.Gameplay,
                UiInputBridge = new GodotUiInputBridgeOptions
                {
                    UnhandledCancelAsync = HandleUnhandledCancelAsync
                }
            });

        services.AddSingleton(provider => new GameApplication(
            provider.GetRequiredService<GameSession>(),
            provider.GetRequiredService<ISceneRouter>(),
            provider.GetRequiredService<IUiService>(),
            provider.GetRequiredService<ISceneTransitionCoordinator>(),
            host.Transition,
            host.SettingsModal));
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
        routes.RegisterGodotRetained(
            GameApplication.PauseMenuRoute,
            host.PauseMenuModal,
            host.PauseMenuModal.BindRouteContext,
            ownsControl: true);
        routes.RegisterGodotRetained(
            GameApplication.SettingsModalRoute,
            host.SettingsModal,
            host.SettingsModal.BindRouteContext,
            ownsControl: true);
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
                var pauseManager = Services.GetRequiredService<IPauseStackManager>();
                var pauseHandler = Services.GetRequiredService<GodotPauseHandler>();
                var saveService = Services.GetRequiredService<GameSaveService>();
                screen.Configure(
                    app.Session,
                    host.Audio,
                    pauseManager,
                    pauseHandler,
                    saveService,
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
            ConfigureUiRootScrims();
            await _application.StartAsync().ConfigureAwait(true);
        }, cancellationToken));

    protected override ValueTask OnStoppingAsync() =>
        new(dispatcher.InvokeAsync(async () =>
        {
            if (_application is not null)
            {
                await _application.StopAsync().ConfigureAwait(true);
            }
        }));

    private void ConfigureUiRootScrims()
    {
        var activeTheme = host.Theme ?? ThemeDB.GetProjectTheme();
        var reader = activeTheme is not null ? new GodotThemeTokenReader(activeTheme) : null;
        var pauseScrim = reader?.GetColor(ThemeColors.OverlayScrimName, new Color(0.02f, 0.03f, 0.05f, 0.72f))
            ?? new Color(0.02f, 0.03f, 0.05f, 0.72f);
        var settingsScrim = reader?.GetColor(ThemeColors.OverlayScrimStrongName, new Color(0.02f, 0.03f, 0.05f, 0.78f))
            ?? new Color(0.02f, 0.03f, 0.05f, 0.78f);

        host.HostUiRoot.ConfigureRouteScrim(
            GameApplication.PauseMenuRoute.Key,
            scrimColor: pauseScrim,
            dismissOnClick: false,
            enabled: true);
        host.HostUiRoot.ConfigureRouteScrim(
            GameApplication.SettingsModalRoute.Key,
            scrimColor: settingsScrim,
            dismissOnClick: false,
            enabled: true);
    }

    private async Task HandleUnhandledCancelAsync()
    {
        if (_application?.Screen is not null && !host.PauseMenuModal.IsOpen && !host.SettingsModal.IsOpen)
        {
            await _application.OpenPauseMenuAsync().ConfigureAwait(true);
        }
    }
}
