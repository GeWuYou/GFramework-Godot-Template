#if DEBUG
using System.Globalization;
using System.Text;
using GFramework.Gameplay.Common.Commands;
#endif
using GFramework.Core.Abstractions.Serializer;
using GFramework.Core.Abstractions.Storage;
using GFramework.Game.Abstractions.Runtime;
using GFramework.Godot.Generated;
using GFramework.Godot.Host;
using GFramework.Godot.Input;
using GFramework.Godot.Testing;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.Acceptance;
using TemplateGame.Audio;
using TemplateGame.Menu;
using TemplateGame.Presentation;
using TemplateGame.Settings;
using JsonSerializer = GFramework.Game.Serializer.JsonSerializer;

namespace TemplateGame.App;

/// <summary>
///     Godot 原生根宿主：基于 <see cref="GodotGameHost" /> 托管架构生命周期、音频、专业分页设置、
///     局内 ESC 暂停菜单、诊断与性能监控、调试台、帧率角标与受控验收流程。
/// </summary>
public partial class GameRoot : GodotGameHost
{
    private GameArchitecture? _architecture;
    private GameApplication? _application;
    private GodotFpsOverlay? _fpsOverlay;
#if DEBUG
    private GodotDebugConsoleOverlay? _debugConsole;
#endif

    /// <summary>主菜单打包场景资源。</summary>
    [Export]
    public PackedScene MainMenuScene { get; set; } = null!;

    /// <summary>玩法演示打包场景资源。</summary>
    [Export]
    public PackedScene GameplayScene { get; set; } = null!;

    internal GodotAcceptance Acceptance { get; private set; } = null!;
    internal GodotUiRoot HostUiRoot => UiRoot;
    internal IStorage Documents { get; private set; } = null!;
    internal IRuntimeTypeSerializer Serializer { get; private set; } = null!;
    internal GameAudioService Audio { get; private set; } = null!;
    internal GameSettingsService Settings { get; private set; } = null!;
    internal PauseMenuModal PauseMenuModal { get; private set; } = null!;
    internal SettingsModal SettingsModal { get; private set; } = null!;
    internal SceneTransitionOverlay Transition { get; private set; } = null!;
    internal GameApplication Application => _application ?? throw new InvalidOperationException("Application is not attached.");
    internal bool IsSmokeMode => Acceptance.IsIsolated;

    /// <summary>配置窗口标题、失焦防卡键动作集与命令行验收参数，并启动根宿主。</summary>
    public override void _Ready()
    {
        GetWindow().Title = "TemplateGame"; // l10n-hygiene:ignore
        if (TryParseLaunch(OS.GetCmdlineUserArgs()) is not { } launch)
        {
            GD.PushError("Specify one --capture or --capture-dir flag with a non-empty output path.");
            GetTree().Quit(2);
            return;
        }

        Acceptance = launch;
        ReconcileFocusIntervalSeconds = 0.5;
        HeldActionsToReleaseOnFocusLoss = [new StringName(InputActions.AdvanceTurn)];
        base._Ready();
    }

    internal static GodotAcceptance? TryParseLaunch(string[] args)
    {
        var launch = new GodotAcceptance(args, "--export-opening-smoke");
        var captureRequested = false;
        foreach (var flag in args)
        {
            if (flag.StartsWith("--capture=", StringComparison.Ordinal) ||
                flag.StartsWith("--capture-dir=", StringComparison.Ordinal))
            {
                return null;
            }

            if (flag is not ("--capture" or "--capture-dir"))
            {
                continue;
            }

            if (captureRequested || string.IsNullOrWhiteSpace(launch.Value(flag)))
            {
                return null;
            }

            captureRequested = true;
        }

        return launch;
    }

    internal void AttachApplication(GameApplication application) => _application = application;

    internal Task OpenSettingsModalAsync() => Application.OpenSettingsModalAsync();
    internal Task CloseSettingsModalAsync(bool revertDraft = true) => Application.CloseSettingsModalAsync(revertDraft);
    internal Task OpenPauseMenuAsync() => Application.OpenPauseMenuAsync();
    internal Task ClosePauseMenuAsync() => Application.ClosePauseMenuAsync();

    internal void OpenSettingsModal() => ObserveUiTask(OpenSettingsModalAsync());
    internal void CloseSettingsModal(bool revertDraft = true) => ObserveUiTask(CloseSettingsModalAsync(revertDraft));
    internal void OpenPauseMenu() => ObserveUiTask(OpenPauseMenuAsync());
    internal void ClosePauseMenu() => ObserveUiTask(ClosePauseMenuAsync());

    internal void RequestStartGame() => _ = RequestAction(() => Application.StartGameAsync());
    internal void RequestRestartGame() => _ = RequestAction(() => Application.StartGameAsync());
    internal void RequestReturnMainMenu() => _ = RequestAction(() => Application.ReturnMainMenuAsync());

    /// <inheritdoc />
    protected override async Task OnHostStartupAsync(IGameDispatcher dispatcher)
    {
        if (MainMenuScene is null || GameplayScene is null)
        {
            throw new InvalidOperationException("Scene exports MainMenuScene and GameplayScene are required on main.tscn.");
        }

        Transition = new SceneTransitionOverlay { Name = "SceneTransitionOverlay" };
        AddChild(Transition);

        var serializer = new JsonSerializer();
        Serializer = serializer;
        Documents = Acceptance.CreateStorage(serializer);

        Audio = new GameAudioService { Name = "GameAudioService" };
        Acceptance.ConfigureAudio(Audio);
        AddChild(Audio);

        Settings = new GameSettingsService();
        await Settings.LoadAsync(Documents, serializer, dispatcher, GetWindow(), skipWindowGeometry: IsSmokeMode).ConfigureAwait(true);

        MountDiagnostics();
        CreateRetainedModals();
        MountFpsOverlay();
#if DEBUG
        MountDebugConsole();
#endif
        Settings.SettingsChanged += SyncRuntimeFromSettings;
        SyncRuntimeFromSettings();

        _architecture = new GameArchitecture(this, dispatcher);
        await _architecture.InitializeAsync().ConfigureAwait(true);
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (Settings is null || SettingsModal is not { } modal || modal.IsListeningForKeybind)
        {
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key ||
            GodotImeKeyHelper.IsTextInputOrImeActive(GetViewport()))
        {
            return;
        }

        if (key.IsActionPressed(InputActions.QuickMute))
        {
            Settings.ToggleMasterMuted();
            GetViewport()?.SetInputAsHandled();
        }
        else if (key.IsActionPressed(InputActions.ToggleFps))
        {
            Settings.ToggleFpsCounter();
            GetViewport()?.SetInputAsHandled();
        }
    }

    /// <inheritdoc />
    protected override void OnApplicationFocusChanged(bool focused)
    {
        Settings?.SetApplicationFocused(focused);
        SyncMainMenuBackdropSuspension();

        if (!focused &&
            !IsSmokeMode &&
            Settings?.Gameplay.AutoPauseOnFocusLoss == true &&
            _application?.Screen is not null &&
            !PauseMenuModal.IsOpen &&
            !SettingsModal.IsOpen)
        {
            OpenPauseMenu();
        }
    }

    /// <inheritdoc />
    protected override void OnPostStartup()
    {
        if (Lifecycle.HasFailed || Lifecycle.IsClosing || !IsSmokeMode)
        {
            return;
        }

        _ = RunAcceptanceAsync();
    }

    /// <inheritdoc />
    protected override async Task<bool> ConfirmShutdownAsync()
    {
        if (Settings is not null && !Lifecycle.HasFailed)
        {
            return await Settings.ConfirmShutdownAsync().ConfigureAwait(true);
        }

        return true;
    }

    /// <inheritdoc />
    protected override async Task OnHostShutdownAsync()
    {
        try
        {
            if (Settings is not null)
            {
                Settings.SettingsChanged -= SyncRuntimeFromSettings;
                await Settings.CloseAsync(discardPendingOnFailure: true).ConfigureAwait(true);
            }
        }
        finally
        {
            if (_architecture is not null)
            {
                await _architecture.DestroyAsync().ConfigureAwait(true);
            }

            ReleaseRetainedModal(SettingsModal);
            ReleaseRetainedModal(PauseMenuModal);
            ShutdownDiagnostics(cleanShutdown: !Lifecycle.HasFailed);
            (Documents as IDisposable)?.Dispose();
            Audio?.Shutdown();
            ReleaseOwnedNode(Audio);
        }
    }

    private void CreateRetainedModals()
    {
        PauseMenuModal = new PauseMenuModal { Visible = false };
        PauseMenuModal.Configure(
            Audio,
            OpenSettingsModal,
            RequestRestartGame,
            RequestReturnMainMenu);

        SettingsModal = new SettingsModal { Visible = false };
        SettingsModal.Configure(Settings, Audio, CreateDiagnosticsUiActions());
        SettingsModal.Opened += SyncMainMenuBackdropSuspension;
        SettingsModal.Closed += SyncMainMenuBackdropSuspension;
    }

    private void MountFpsOverlay()
    {
        _fpsOverlay = new GodotFpsOverlay
        {
            Name = "FpsOverlay",
            Layer = 100,
            UpdateIntervalSeconds = 0.25,
            IsOverlayVisible = false
        };
        AddChild(_fpsOverlay);
    }

#if DEBUG
    private void MountDebugConsole()
    {
        if (IsSmokeMode)
        {
            return;
        }

        var registry = CreateSlashCommandRegistry();
        _debugConsole = new GodotDebugConsoleOverlay();
        _debugConsole.Configure(new GodotDebugConsoleOptions
        {
            Layer = 110,
            Registry = registry,
            Labels = new GodotDebugConsoleLabels
            {
                Title = "TemplateGame Debug Console (~ / F10)", // l10n-hygiene:ignore
                InputPlaceholder = "Type /help or /turn [delta]...",
                WelcomeMessage = "Debug console ready. Supported commands: /help, /turn."
            }
        });
        AddChild(_debugConsole);
    }

    private SlashCommandRegistry CreateSlashCommandRegistry()
    {
        var registry = new SlashCommandRegistry();
        registry.Register(new SlashCommandDefinition(
            "help",
            "/help",
            "List available debug commands.",
            _ => FormatHelp(registry),
            maxArguments: 0));
        registry.Register(new SlashCommandDefinition(
            "turn",
            "/turn [delta]",
            "Advance the active session by delta turns (default 1).",
            ExecuteTurnCommand,
            maxArguments: 1));
        return registry;
    }

    private SlashCommandResult ExecuteTurnCommand(IReadOnlyList<string> args)
    {
        if (_application is null || !_application.Session.IsActive)
        {
            return SlashCommandResult.Fail("No active gameplay session.");
        }

        var delta = 1;
        if (args.Count == 1 && (!int.TryParse(args[0], CultureInfo.InvariantCulture, out delta) || delta <= 0))
        {
            return SlashCommandResult.Fail("Delta must be a positive integer.");
        }

        var gained = _application.Session.AdvanceTurn(delta);
        _application.Screen?.RefreshFromSession();
        return SlashCommandResult.Ok(string.Create(
            CultureInfo.InvariantCulture,
            $"Turn={_application.Session.Turn}, Score={_application.Session.Score} (+{gained})"));
    }

    private static SlashCommandResult FormatHelp(SlashCommandRegistry registry)
    {
        var sb = new StringBuilder();
        foreach (var def in registry.Definitions)
        {
            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append(def.Usage).Append(" - ").Append(def.Description);
        }

        return SlashCommandResult.Ok(sb.ToString());
    }
#endif

    private void SyncMainMenuBackdropSuspension()
    {
        if (UiRoot is null || !GodotObject.IsInstanceValid(UiRoot))
        {
            return;
        }

        var suspended = (SettingsModal is { IsOpen: true }) || !IsApplicationFocused;
        foreach (var child in UiRoot.GetChildren())
        {
            foreach (var nested in child.GetChildren())
            {
                if (nested is MainMenu directMenu)
                {
                    directMenu.SetBackdropSuspended(suspended);
                }
                else if (nested.GetNodeOrNull<MainMenu>("MainMenu") is { } mountedMenu)
                {
                    mountedMenu.SetBackdropSuspended(suspended);
                }
            }
        }
    }

    private void SyncRuntimeFromSettings()
    {
        if (_fpsOverlay is not null && GodotObject.IsInstanceValid(_fpsOverlay))
        {
            _fpsOverlay.IsOverlayVisible = !IsSmokeMode && Settings.Gameplay.ShowFpsCounter;
        }

        SyncDiagnosticsMonitorFromSettings();
    }

    private static void ObserveUiTask(Task task) => _ = RunObservedUiTaskAsync(task);

    private static async Task RunObservedUiTaskAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // 取消属于预期控制流。
        }
        catch (Exception ex)
        {
            GD.PushError($"[GameRoot] UI operation failed: {ex}");
        }
    }

    private static void ReleaseRetainedModal(Control? modal)
    {
        if (modal is null || !GodotObject.IsInstanceValid(modal))
        {
            return;
        }

        modal.GetParent()?.RemoveChild(modal);
        if (!modal.IsQueuedForDeletion())
        {
            modal.Free();
        }
    }

    private static void ReleaseOwnedNode(Node? node)
    {
        if (node is null || !GodotObject.IsInstanceValid(node))
        {
            return;
        }

        if (node.IsInsideTree())
        {
            node.QueueFree();
        }
        else
        {
            node.Free();
        }
    }

    private async Task RunAcceptanceAsync()
    {
        var isExportOpeningSmoke = Acceptance.Has("--export-opening-smoke");
        var code = await GodotAcceptance.RunAsync(Lifecycle, _ =>
        {
            if (isExportOpeningSmoke)
            {
                return GameSmoke.RunExportOpeningSmokeAsync(this);
            }

            if (Acceptance.Has("--smoke"))
            {
                return GameSmoke.RunFullSmokeAsync(this);
            }

            if (Acceptance.Value("--capture-dir") is { } directory)
            {
                return GameSmoke.RunCaptureDirAsync(this, directory);
            }

            if (Acceptance.Value("--capture") is { } path)
            {
                return GameSmoke.RunCaptureAsync(this, path);
            }

            throw new InvalidOperationException("Unsupported acceptance arguments.");
        }, TimeSpan.FromSeconds(120)).ConfigureAwait(true);

        if (code == 0)
        {
            GD.Print(isExportOpeningSmoke
                ? "TEMPLATE_GAME_EXPORT_OPENING_PASS"
                : "TEMPLATE_GAME_SMOKE_PASS");
        }

        await RequestQuitAsync().ConfigureAwait(true);
    }
}
