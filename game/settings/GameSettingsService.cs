using GFramework.Core.Abstractions.Serializer;
using GFramework.Core.Abstractions.Storage;
using GFramework.Game.Abstractions.Input;
using GFramework.Game.Abstractions.Runtime;
using GFramework.Game.Abstractions.Setting;
using GFramework.Game.Abstractions.Setting.Data;
using GFramework.Game.Data;
using GFramework.Game.Input;
using GFramework.Game.Setting;
using GFramework.Godot.Input;
using GFramework.Godot.Setting;
using GFramework.Godot.Setting.Data;
using Godot;
using TemplateGame.Localization;
using TemplateGame.Presentation;

namespace TemplateGame.Settings;

/// <summary>
///     统一系统设置服务：基于 <see cref="GodotSettings" />、<see cref="SettingsSystem" /> 与
///     <see cref="GodotSettingsRuntime" /> 在单一 <c>user://settings.json</c> 中协调显示、五总线音频、无障碍、
///     快捷键重绑、语言、诊断偏好及派生游戏自定义设置节。
/// </summary>
internal sealed partial class GameSettingsService
{
    internal const string SettingsPath = "user://settings.json";

    internal static readonly AudioBusMap AudioBuses = new()
    {
        Master = "Master", MasterBaseDb = 0f,
        Bgm = "Music", BgmBaseDb = -4f,
        Ambient = "Ambient", AmbientBaseDb = -8f,
        Sfx = "SFX", SfxBaseDb = 0f,
        Ui = "UI", UiBaseDb = -2f,
        MuteBusWhenSilent = true, SilentDb = -72f, SilenceLinearThreshold = 0.001f
    };

    private ISettingsModel? _model;
    private SettingsSystem? _system;
    private GodotSettingsRuntime? _runtime;
    private GodotGraphicsSettings? _graphicsApplicator;
    private GodotInputBindingStore? _liveInputStore;
    private InputRebindOptions _rebindOptions = new();
    private IReadOnlyList<RebindableActionSpec> _rebindableActions = DefaultRebindableActions;
    private bool _skipWrites;
    private bool _hasSessionOnlyChanges;
    private bool _lastSaveFailed;

    internal AudioSettings Audio => RequireModel().GetData<AudioSettings>();
    internal GraphicsSettings Graphics => RequireModel().GetData<GraphicsSettings>();
    internal AccessibilitySettings Accessibility => RequireModel().GetData<AccessibilitySettings>();
    internal InputBindingsSettings InputBindings => RequireModel().GetData<InputBindingsSettings>();
    internal GameplayPreferenceSettings Gameplay => RequireModel().GetData<GameplayPreferenceSettings>();
    internal IReadOnlyList<RebindableActionSpec> RebindableActions => _rebindableActions;
    internal int GeometryApplyCount => _graphicsApplicator?.GeometryApplyCount ?? 0;
    internal bool IsReadFallbackActive => _skipWrites;
    internal bool HasUnsavedSessionChanges => _hasSessionOnlyChanges || _lastSaveFailed;

    internal event Action? SettingsChanged;
    internal Action<string> ReportWarning { private get; init; } = static msg => GD.PushWarning(msg);

    internal async Task LoadAsync(
        IStorage storage,
        IRuntimeTypeSerializer serializer,
        IGameDispatcher dispatcher,
        Window? window,
        bool skipWindowGeometry,
        IReadOnlyList<RebindableActionSpec>? rebindableActions = null,
        IReadOnlyCollection<InputBindingDescriptor>? extraReservedBindings = null,
        Action<ISettingsModel, DefaultSettingsLocationProvider>? configureCustomSections = null)
    {
        if (_runtime is null)
        {
            InitializeModel(
                storage,
                serializer,
                dispatcher,
                window,
                skipWindowGeometry,
                rebindableActions,
                extraReservedBindings,
                configureCustomSections);
        }

        await _runtime!.InitializeAsync().ConfigureAwait(true);
        GameText.SetLocale(Gameplay.Language);
        SettingsChanged?.Invoke();
    }

    internal T GetCustomData<T>() where T : class, ISettingsData, new() => RequireModel().GetData<T>();

    internal SettingsDraftSnapshot CaptureDraft() => new()
    {
        Language = Gameplay.Language,
        WindowMode = Graphics.WindowMode,
        ResolutionWidth = Graphics.ResolutionWidth,
        ResolutionHeight = Graphics.ResolutionHeight,
        VSync = Graphics.VSync ?? true,
        MaxFps = SettingsDraftSnapshot.NormalizeMaxFps(Graphics.MaxFps ?? 0),
        UiScale = SettingsDraftSnapshot.ClampUiScale(Accessibility.UiScale),
        TextScaleIndex = (int)UiTypography.NormalizePresetIndex(Accessibility.TextScaleIndex),
        ShowFpsCounter = Gameplay.ShowFpsCounter,
        MasterMuted = Audio.MasterMuted,
        MasterVolume = Audio.MasterVolume,
        BgmVolume = Audio.BgmVolume,
        AmbientVolume = Audio.AmbientVolume,
        SfxVolume = Audio.SfxVolume,
        UiVolume = Audio.UiVolume,
        MuteWhenUnfocused = Audio.MuteWhenUnfocused,
        ReducedMotion = Accessibility.ReducedMotion,
        ReducedFlash = Accessibility.ReducedFlash,
        ScreenShakeScale = Accessibility.ScreenShakeScale,
        HighContrast = Accessibility.HighContrast,
        ShowDamageNumbers = Accessibility.ShowDamageNumbers,
        EnableTypewriterText = Accessibility.EnableTypewriterText,
        AutoPauseOnFocusLoss = Gameplay.AutoPauseOnFocusLoss,
        KeybindOverrides = new Dictionary<string, InputBindingDescriptor>(InputBindings.Overrides, StringComparer.Ordinal),
        PerfMonitoringEnabled = Gameplay.PerfMonitoringEnabled,
        PerfAutoLogWarnings = Gameplay.PerfAutoLogWarnings
    };

    internal async Task ApplyDraftAsync(SettingsDraftSnapshot draft, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        var clamped = draft.DeepCopy().Clamp();
        var windowGeometryChanged = ApplyDraftToModel(clamped);
        await ApplyApplicatorsAsync(windowGeometryChanged, cancellationToken).ConfigureAwait(true);
        await PersistAndNotifyAsync().ConfigureAwait(true);
    }

    internal void ApplyAndSave(SettingsDraftSnapshot draft) => _ = ApplyDraftAsync(draft);

    internal async Task ResetAllToDefaultsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        var model = RequireModel();
        model.ResetAll();
        ApplyDefaults(model);
        _graphicsApplicator?.InvalidateGeometryCache();
        await RequireSystem().ApplyAllAsync(cancellationToken).ConfigureAwait(true);
        await PersistAndNotifyAsync().ConfigureAwait(true);
    }

    internal void PreviewAudio(bool masterMuted, float masterVol, float bgmVol, float sfxVol, float uiVol, float? ambientVol = null)
    {
        if (_model is null)
        {
            return;
        }

        Audio.MasterMuted = masterMuted;
        Audio.MasterVolume = SettingsDraftSnapshot.ClampLinear(masterVol, 1.0f);
        Audio.BgmVolume = SettingsDraftSnapshot.ClampLinear(bgmVol, 0.85f);
        Audio.AmbientVolume = SettingsDraftSnapshot.ClampLinear(ambientVol ?? Audio.AmbientVolume, 0.85f);
        Audio.SfxVolume = SettingsDraftSnapshot.ClampLinear(sfxVol, 0.90f);
        Audio.UiVolume = SettingsDraftSnapshot.ClampLinear(uiVol, 1.0f);
        if (_system is not null)
        {
            _ = _system.ApplyAsync<GodotAudioSettings>();
        }
    }

    internal void SetBusVolumes(bool masterMuted, float masterVol, float musicVol, float sfxVol, float uiVol, float? ambientVol = null)
    {
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        PreviewAudio(masterMuted, masterVol, musicVol, sfxVol, uiVol, ambientVol ?? musicVol);
        _ = PersistAndNotifyAsync();
    }

    internal void SetLanguage(string locale)
    {
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        Gameplay.Language = GameText.NormalizeLocale(locale);
        GameText.SetLocale(Gameplay.Language);
        _ = PersistAndNotifyAsync();
    }

    internal void ToggleMasterMuted()
    {
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        Audio.MasterMuted = !Audio.MasterMuted;
        _ = _system?.ApplyAsync<GodotAudioSettings>();
        _ = PersistAndNotifyAsync();
    }

    internal void ToggleFpsCounter()
    {
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        Gameplay.ShowFpsCounter = !Gameplay.ShowFpsCounter;
        _ = PersistAndNotifyAsync();
    }

    internal void SetApplicationFocused(bool focused) =>
        _model?.GetApplicator<GodotAudioSettings>()?.SetWindowFocused(focused);

    internal Task FlushAsync() => _runtime?.FlushAsync() ?? Task.CompletedTask;

    internal async Task<bool> ConfirmShutdownAsync(Func<Task<bool>>? askAllowUnsavedExit = null)
    {
        if (_runtime is null)
        {
            return true;
        }

        try
        {
            await _runtime.FlushAsync().ConfigureAwait(true);
            if (!_hasSessionOnlyChanges && !_lastSaveFailed)
            {
                return true;
            }
        }
        catch (Exception ex)
        {
            _lastSaveFailed = true;
            ReportWarning($"Could not flush settings during shutdown: {ex.Message}");
        }

        return askAllowUnsavedExit is null || await askAllowUnsavedExit().ConfigureAwait(true);
    }

    internal async ValueTask CloseAsync(bool discardPendingOnFailure = false)
    {
        if (_runtime is null)
        {
            return;
        }

        if (discardPendingOnFailure)
        {
            _runtime.DiscardPending();
        }

        await _runtime.DisposeAsync().ConfigureAwait(true);
        _runtime = null;
    }

    private void InitializeModel(
        IStorage storage,
        IRuntimeTypeSerializer serializer,
        IGameDispatcher dispatcher,
        Window? window,
        bool skipWindowGeometry,
        IReadOnlyList<RebindableActionSpec>? rebindableActions,
        IReadOnlyCollection<InputBindingDescriptor>? extraReservedBindings,
        Action<ISettingsModel, DefaultSettingsLocationProvider>? configureCustomSections)
    {
        _rebindableActions = rebindableActions is { Count: > 0 } ? rebindableActions : DefaultRebindableActions;
        _rebindOptions = BuildRebindOptions(_rebindableActions, extraReservedBindings);
        _liveInputStore = new GodotInputBindingStore(_rebindOptions);

        var locationProvider = new DefaultSettingsLocationProvider();
        var graphicsOptions = new GodotGraphicsSettingsOptions
        {
            TargetWindow = window,
            SkipWindowGeometry = skipWindowGeometry,
            ApplyScaleWhenSkippingGeometry = false,
            ClampWindowSizeToUsableRect = true,
            ResolveContentScaleFactor = (_, _) => SettingsDraftSnapshot.ClampUiScale(Accessibility.UiScale)
        };

        var model = GodotSettings.CreateModel(
            storage,
            serializer,
            SettingsPath,
            dispatcher,
            locations: locationProvider,
            audio: AudioBuses,
            graphics: graphicsOptions);
        _graphicsApplicator = model.GetApplicator<GodotGraphicsSettings>();
        model.RegisterApplicator(new GodotAccessibilitySettings(model, OnAccessibilityApplied));
        model.RegisterApplicator(new ScopedInputBindingsApplicator(model, this));
        model.RegisterApplicator(new GameplayPreferenceSettingsApplicator(model));
        configureCustomSections?.Invoke(model, locationProvider);

        ApplyDefaults(model);
        _model = model;
        _system = new SettingsSystem(model, dispatcher: dispatcher);
        _runtime = new GodotSettingsRuntime(LoadDocumentAsync, SaveDocumentAsync);
    }

    private bool ApplyDraftToModel(SettingsDraftSnapshot clamped)
    {
        var geometryChanged =
            Graphics.WindowMode != clamped.WindowMode ||
            Graphics.ResolutionWidth != clamped.ResolutionWidth ||
            Graphics.ResolutionHeight != clamped.ResolutionHeight;

        Graphics.WindowMode = clamped.WindowMode;
        Graphics.ResolutionWidth = clamped.ResolutionWidth;
        Graphics.ResolutionHeight = clamped.ResolutionHeight;
        Graphics.VSync = clamped.VSync;
        Graphics.MaxFps = clamped.MaxFps;

        Audio.MasterMuted = clamped.MasterMuted;
        Audio.MasterVolume = clamped.MasterVolume;
        Audio.BgmVolume = clamped.BgmVolume;
        Audio.AmbientVolume = clamped.AmbientVolume;
        Audio.SfxVolume = clamped.SfxVolume;
        Audio.UiVolume = clamped.UiVolume;
        Audio.MuteWhenUnfocused = clamped.MuteWhenUnfocused;

        Accessibility.ReducedMotion = clamped.ReducedMotion;
        Accessibility.ReducedFlash = clamped.ReducedFlash;
        Accessibility.ScreenShakeScale = clamped.ScreenShakeScale;
        Accessibility.UiScale = clamped.UiScale;
        Accessibility.HighContrast = clamped.HighContrast;
        Accessibility.TextScaleIndex = clamped.TextScaleIndex;
        Accessibility.ShowDamageNumbers = clamped.ShowDamageNumbers;
        Accessibility.EnableTypewriterText = clamped.EnableTypewriterText;

        InputBindings.Overrides.Clear();
        foreach (var pair in clamped.KeybindOverrides)
        {
            InputBindings.Overrides[pair.Key] = pair.Value;
        }

        Gameplay.Language = clamped.Language;
        Gameplay.ShowFpsCounter = clamped.ShowFpsCounter;
        Gameplay.AutoPauseOnFocusLoss = clamped.AutoPauseOnFocusLoss;
        Gameplay.PerfMonitoringEnabled = clamped.PerfMonitoringEnabled;
        Gameplay.PerfAutoLogWarnings = clamped.PerfAutoLogWarnings;
        return geometryChanged;
    }

    private async Task ApplyApplicatorsAsync(bool windowGeometryChanged, CancellationToken cancellationToken)
    {
        var system = RequireSystem();
        await system.ApplyAsync<GodotAudioSettings>(cancellationToken).ConfigureAwait(true);
        await system.ApplyAsync<GodotAccessibilitySettings>(cancellationToken).ConfigureAwait(true);
        await system.ApplyAsync<ScopedInputBindingsApplicator>(cancellationToken).ConfigureAwait(true);
        await system.ApplyAsync<GameplayPreferenceSettingsApplicator>(cancellationToken).ConfigureAwait(true);

        if (windowGeometryChanged)
        {
            await system.ApplyAsync<GodotGraphicsSettings>(cancellationToken).ConfigureAwait(true);
        }
        else
        {
            _graphicsApplicator?.ApplyNonGeometry();
        }
    }

    private async Task LoadDocumentAsync(CancellationToken cancellationToken)
    {
        var model = RequireModel();
        try
        {
            await model.InitializeAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _skipWrites = true;
            ApplyDefaults(model);
            ReportWarning($"Unable to read settings file; falling back to defaults: {ex.Message}");
        }

        SanitizeLoadedModel(model);
        await RequireSystem().ApplyAllAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task SaveDocumentAsync()
    {
        if (!_skipWrites && _system is not null)
        {
            await _system.SaveAllAsync().ConfigureAwait(true);
            _lastSaveFailed = false;
        }
    }

    private async Task PersistAndNotifyAsync()
    {
        if (_skipWrites)
        {
            _hasSessionOnlyChanges = true;
        }
        else if (_runtime?.IsAcceptingChanges == true)
        {
            try
            {
                await _runtime.RequestSaveAsync().ConfigureAwait(true);
                _lastSaveFailed = false;
            }
            catch (Exception ex)
            {
                _lastSaveFailed = true;
                ReportWarning($"Failed to save settings: {ex.Message}");
            }
        }

        SettingsChanged?.Invoke();
    }

    private static void OnAccessibilityApplied(AccessibilitySettings data) =>
        UiTypography.SetPresetIndex(data.TextScaleIndex);

    private ISettingsModel RequireModel() =>
        _model ?? throw new InvalidOperationException("GameSettingsService has not been initialized.");

    private SettingsSystem RequireSystem() =>
        _system ?? throw new InvalidOperationException("GameSettingsService has not been initialized.");
}
