using GFramework.Godot.Acceptance;
using GFramework.Godot.Generated;
using Godot;
using TemplateGame.App;
using TemplateGame.Audio;
using TemplateGame.Gameplay;
using TemplateGame.Localization;
using static GFramework.Godot.Acceptance.GodotAcceptance;

namespace TemplateGame.Acceptance;

/// <summary>
///     引擎内受控自动化冒烟验收与关键界面视觉截图入口。
/// </summary>
internal static class GameSmoke
{
    internal static async Task RunExportOpeningSmokeAsync(GameRoot root)
    {
        await WaitFramesAsync(root, 3).ConfigureAwait(true);
        VerifyMainMenuMounted(root);
    }

    internal static async Task RunFullSmokeAsync(GameRoot root)
    {
        await WaitFramesAsync(root, 3).ConfigureAwait(true);
        VerifyMainMenuMounted(root);

        await VerifySettingsModalAsync(root).ConfigureAwait(true);
        await SettingsCompatibilitySmoke.VerifyAsync(root).ConfigureAwait(true);
        await VerifyAudioBusesAndCuesAsync(root).ConfigureAwait(true);
        await VerifyLocaleToggleAsync(root).ConfigureAwait(true);
        await VerifyGameplayFlowAsync(root).ConfigureAwait(true);

        await root.Application.ReturnMainMenuAsync().ConfigureAwait(true);
        await WaitFramesAsync(root, 2).ConfigureAwait(true);
        VerifyMainMenuMounted(root);
        if (root.Application.Screen is not null)
        {
            throw new InvalidOperationException("GameplayScreen should be cleared after returning to MainMenu.");
        }
    }

    internal static async Task RunCaptureAsync(GameRoot root, string outputPath)
    {
        await WaitFramesAsync(root, 3).ConfigureAwait(true);
        await root.Application.StartGameAsync(seed: 42).ConfigureAwait(true);
        await WaitFramesAsync(root, 3).ConfigureAwait(true);
        var screen = root.Application.Screen ?? throw new InvalidOperationException("GameplayScreen failed to mount for capture.");
        _ = root.Application.Session.AdvanceTurn();
        screen.RefreshFromSession();
        await WaitFramesAsync(root, 3).ConfigureAwait(true);
        await CaptureAsync(root.GetViewport(), outputPath).ConfigureAwait(true);
    }

    internal static async Task RunCaptureDirAsync(GameRoot root, string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var viewport = root.GetViewport();
        var options = new UiReadabilityOptions
        {
            RawKeyRegexPatterns = [LocalizationKeys.RawKeyPattern],
            ModalScopeNames = ["SettingsModal", "PauseMenuModal"]
        };
        var screens = new List<UiAuditScreenEntry>(3);

        await WaitFramesAsync(root, 4).ConfigureAwait(true);
        VerifyMainMenuMounted(root);
        var mainMenuPath = Path.Combine(outputDir, "01_main_menu.png");
        await CaptureAsync(viewport, mainMenuPath).ConfigureAwait(true);
        screens.Add(GodotUiReadabilityProbe.InspectScreen(
            root,
            viewport,
            screenId: "01_main_menu",
            imagePath: mainMenuPath,
            options: options,
            title: "Main Menu"));

        await root.OpenSettingsModalAsync().ConfigureAwait(true);
        await WaitFramesAsync(root, 3).ConfigureAwait(true);
        var settingsPath = Path.Combine(outputDir, "02_settings_modal.png");
        await CaptureAsync(viewport, settingsPath).ConfigureAwait(true);
        screens.Add(GodotUiReadabilityProbe.InspectScreen(
            root,
            viewport,
            screenId: "02_settings_modal",
            imagePath: settingsPath,
            options: options,
            title: "Settings Modal"));
        await root.CloseSettingsModalAsync(revertDraft: true).ConfigureAwait(true);
        await WaitFramesAsync(root, 2).ConfigureAwait(true);

        await root.Application.StartGameAsync(seed: 42).ConfigureAwait(true);
        await WaitFramesAsync(root, 3).ConfigureAwait(true);
        var screen = root.Application.Screen ?? throw new InvalidOperationException("GameplayScreen failed to mount for capture-dir.");
        _ = root.Application.Session.AdvanceTurn();
        screen.RefreshFromSession();
        await WaitFramesAsync(root, 3).ConfigureAwait(true);
        var gameplayPath = Path.Combine(outputDir, "03_gameplay.png");
        await CaptureAsync(viewport, gameplayPath).ConfigureAwait(true);
        screens.Add(GodotUiReadabilityProbe.InspectScreen(
            root,
            viewport,
            screenId: "03_gameplay",
            imagePath: gameplayPath,
            options: options,
            title: "Gameplay"));

        var resolution = (Vector2I)viewport.GetVisibleRect().Size;
        _ = GodotUiReadabilityProbe.WriteManifest(outputDir, resolution, screens);
    }

    private static void VerifyMainMenuMounted(GameRoot root)
    {
        if (root.SettingsModal.IsOpen || root.SettingsModal.Visible)
        {
            throw new InvalidOperationException("SettingsModal must be closed on MainMenu.");
        }

        if (root.PauseMenuModal.IsOpen || root.PauseMenuModal.Visible)
        {
            throw new InvalidOperationException("PauseMenuModal must be closed on MainMenu.");
        }

        if (root.FindChild("Title", true, false) is not Label title || string.IsNullOrWhiteSpace(title.Text))
        {
            throw new InvalidOperationException("MainMenu Title label failed to mount.");
        }
    }

    private static async Task VerifySettingsModalAsync(GameRoot root)
    {
        await root.OpenSettingsModalAsync().ConfigureAwait(true);
        await WaitFramesAsync(root, 2).ConfigureAwait(true);
        if (!root.SettingsModal.IsOpen)
        {
            throw new InvalidOperationException("SettingsModal failed to open.");
        }

        await root.CloseSettingsModalAsync(revertDraft: true).ConfigureAwait(true);
        await WaitFramesAsync(root, 2).ConfigureAwait(true);
        if (root.SettingsModal.IsOpen)
        {
            throw new InvalidOperationException("SettingsModal failed to close.");
        }
    }

    private static async Task VerifyAudioBusesAndCuesAsync(GameRoot root)
    {
        foreach (var bus in AudioBuses.All)
        {
            if (AudioServer.GetBusIndex(bus) < 0)
            {
                throw new InvalidOperationException($"Missing required audio bus: {bus}");
            }
        }

        var saved = root.Settings.CaptureDraft();
        root.Settings.SetBusVolumes(masterMuted: true, masterVol: 0f, musicVol: 0f, sfxVol: 0f, uiVol: 0f, ambientVol: 0f);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        foreach (var bus in AudioBuses.All)
        {
            var idx = AudioServer.GetBusIndex(bus);
            if (!AudioServer.IsBusMute(idx))
            {
                throw new InvalidOperationException($"Audio bus failed to mute: {bus}");
            }
        }

        root.Settings.SetBusVolumes(saved.MasterMuted, saved.MasterVolume, saved.BgmVolume, saved.SfxVolume, saved.UiVolume, saved.AmbientVolume);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        var masterIdx = AudioServer.GetBusIndex(AudioBuses.Master);
        if (AudioServer.IsBusMute(masterIdx) != saved.MasterMuted)
        {
            throw new InvalidOperationException("Audio Master bus mute state failed to restore.");
        }

        foreach (var cue in Enum.GetValues<UiCue>())
        {
            using var stream = GameAudioService.CreateCueStream(cue);
            if (stream.MixRate != GameAudioService.ProceduralSampleRate ||
                stream.Stereo ||
                stream.Data.Length == 0 ||
                stream.Format != AudioStreamWav.FormatEnum.Format16Bits)
            {
                throw new InvalidOperationException($"Procedural UI cue has invalid PCM16 format: {cue}");
            }
        }

        foreach (var channel in Enum.GetValues<AudioPreviewChannel>())
        {
            using var stream = GameAudioService.CreatePreviewStream(channel);
            if (stream.MixRate != GameAudioService.ProceduralSampleRate ||
                stream.Stereo ||
                stream.Data.Length == 0 ||
                stream.Format != AudioStreamWav.FormatEnum.Format16Bits)
            {
                throw new InvalidOperationException($"Procedural slider preview cue has invalid PCM16 format: {channel}");
            }
        }
    }

    private static async Task VerifyLocaleToggleAsync(GameRoot root)
    {
        var title = root.FindChild("Title", true, false) as Label
            ?? throw new InvalidOperationException("MainMenu Title missing before locale toggle.");

        GameText.SetLocale(GameText.DefaultLocale);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        var zhTitle = title.Text;

        GameText.SetLocale("en-US");
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        var enTitle = title.Text;
        if (string.Equals(zhTitle, enTitle, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Locale toggle zh_CN -> en-US did not update MainMenu Title ('{zhTitle}').");
        }

        GameText.SetLocale(GameText.DefaultLocale);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        if (!string.Equals(title.Text, zhTitle, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Locale toggle en -> zh_CN failed to restore Title (expected '{zhTitle}', got '{title.Text}').");
        }
    }

    private static async Task VerifyGameplayFlowAsync(GameRoot root)
    {
        await root.Application.StartGameAsync(seed: 42).ConfigureAwait(true);
        await WaitFramesAsync(root, 3).ConfigureAwait(true);

        var screen = root.Application.Screen ?? throw new InvalidOperationException("GameplayScreen failed to mount.");
        var session = root.Application.Session;
        if (!session.IsActive || session.Turn != 0)
        {
            throw new InvalidOperationException($"Unexpected initial session state: active={session.IsActive}, turn={session.Turn}.");
        }

        var advanceButton = screen.FindChild("AdvanceTurnButton", true, false) as Button
            ?? throw new InvalidOperationException("AdvanceTurnButton not found on GameplayScreen.");
        advanceButton.EmitSignal(BaseButton.SignalName.Pressed);
        advanceButton.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFramesAsync(root, 2).ConfigureAwait(true);

        if (session.Turn != 2 || session.Score <= 0)
        {
            throw new InvalidOperationException($"Expected Turn=2 and Score>0 after 2 advances, got Turn={session.Turn}, Score={session.Score}.");
        }

        var saved = await screen.SaveCheckpointAsync().ConfigureAwait(true);
        if (!saved)
        {
            throw new InvalidOperationException("Versioned checkpoint save failed during GameplayScreen smoke.");
        }

        var saveService = screen.SaveService ?? throw new InvalidOperationException("GameSaveService was not wired on GameplayScreen.");
        var loadedCheckpoint = await saveService.LoadCheckpointAsync().ConfigureAwait(true);
        if (loadedCheckpoint is null || loadedCheckpoint.Turn != session.Turn || loadedCheckpoint.Score != session.Score)
        {
            throw new InvalidOperationException("Reloaded GameRunCheckpoint did not match active session state.");
        }

        if (screen.ToastStack.Controller.ActiveMessages.Count == 0)
        {
            throw new InvalidOperationException("GodotToastStack did not enqueue a toast after saving checkpoint.");
        }

        await VerifyDebouncedAutosaveAsync(root, screen, advanceButton).ConfigureAwait(true);

        var infoButton = screen.FindChild("GameplayInfoButton", true, false) as Button
            ?? throw new InvalidOperationException("GameplayInfoButton not found on GameplayScreen.");
        screen.InfoPopover.ShowAnchoredTo(infoButton);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        if (!screen.InfoPopover.Visible)
        {
            throw new InvalidOperationException("GodotAnchoredPopover failed to become visible when anchored.");
        }

        screen.InfoPopover.Dismiss();
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        if (screen.InfoPopover.Visible)
        {
            throw new InvalidOperationException("GodotAnchoredPopover failed to dismiss cleanly.");
        }

        await root.OpenPauseMenuAsync().ConfigureAwait(true);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        if (!root.PauseMenuModal.IsOpen || !screen.IsPaused || screen.ProcessMode != Node.ProcessModeEnum.Disabled)
        {
            throw new InvalidOperationException("PauseMenuModal failed to open or pause GameplayScreen via GodotPauseHandler.");
        }

        await root.OpenSettingsModalAsync().ConfigureAwait(true);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        await root.CloseSettingsModalAsync(revertDraft: true).ConfigureAwait(true);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        if (!root.PauseMenuModal.IsOpen || !screen.IsPaused)
        {
            throw new InvalidOperationException("Closing SettingsModal from PauseMenuModal must keep gameplay paused.");
        }

        await root.ClosePauseMenuAsync().ConfigureAwait(true);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        if (root.PauseMenuModal.IsOpen || screen.IsPaused || screen.ProcessMode == Node.ProcessModeEnum.Disabled)
        {
            throw new InvalidOperationException("Closing PauseMenuModal failed to resume GameplayScreen.");
        }
    }

    private static async Task VerifyDebouncedAutosaveAsync(GameRoot root, GameplayScreen screen, Button advanceButton)
    {
        var session = root.Application.Session;
        var saveService = screen.SaveService ?? throw new InvalidOperationException("GameSaveService was not wired on GameplayScreen.");
        var toastCountBefore = screen.ToastStack.Controller.ActiveMessages.Count;

        advanceButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (!saveService.HasPendingAutosave)
        {
            throw new InvalidOperationException("Advancing a turn must mark the checkpoint dirty for debounced autosave.");
        }

        var earlyTick = await saveService.TickAutosaveAsync(1.0, screen.CreateCheckpointSnapshot).ConfigureAwait(true);
        if (earlyTick is not null || !saveService.HasPendingAutosave)
        {
            throw new InvalidOperationException("GuardedSaveWorkflow debounce flushed before idle/min-interval thresholds elapsed.");
        }

        var debouncedResult = await saveService.TickAutosaveAsync(3.1, screen.CreateCheckpointSnapshot).ConfigureAwait(true);
        if (debouncedResult is not { Succeeded: true } || saveService.HasPendingAutosave)
        {
            throw new InvalidOperationException("Debounced autosave did not flush once idle and min-interval thresholds elapsed.");
        }

        var reloadedAfterDebounce = await saveService.LoadCheckpointAsync().ConfigureAwait(true);
        if (reloadedAfterDebounce is null || reloadedAfterDebounce.Turn != session.Turn || reloadedAfterDebounce.Score != session.Score)
        {
            throw new InvalidOperationException("Reloaded checkpoint after debounced autosave did not match active session state.");
        }

        advanceButton.EmitSignal(BaseButton.SignalName.Pressed);
        var throttledTick = await saveService.TickAutosaveAsync(2.0, screen.CreateCheckpointSnapshot).ConfigureAwait(true);
        if (throttledTick is not null || !saveService.HasPendingAutosave)
        {
            throw new InvalidOperationException("GuardedSaveWorkflow debounce did not enforce MinIntervalSeconds between regular flushes.");
        }

        var flushedResult = await screen.FlushPendingAutosaveAsync().ConfigureAwait(true);
        if (flushedResult is not { Succeeded: true } || saveService.HasPendingAutosave)
        {
            throw new InvalidOperationException("High-priority checkpoint flush failed to bypass debounce thresholds.");
        }

        var reloadedAfterFlush = await saveService.LoadCheckpointAsync().ConfigureAwait(true);
        if (reloadedAfterFlush is null || reloadedAfterFlush.Turn != session.Turn || reloadedAfterFlush.Score != session.Score)
        {
            throw new InvalidOperationException("Reloaded checkpoint after high-priority flush did not match active session state.");
        }

        if (screen.ToastStack.Controller.ActiveMessages.Count != toastCountBefore)
        {
            throw new InvalidOperationException("Background debounced autosaves must remain silent without spamming toasts.");
        }
    }
}
