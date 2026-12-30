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
using GeneratedAudioBuses = GFramework.Godot.Generated.AudioBuses;

namespace TemplateGame.Settings;

/// <summary>
///     统一系统设置服务：基于 <see cref="GodotSettings" />、<see cref="SettingsModel{TRepository}" /> 与
///     <see cref="SettingsSystem" /> 在单一 <c>user://settings.json</c> 中协调显示、五总线音频、无障碍、
///     快捷键重绑、语言、诊断偏好及派生游戏自定义设置节。
/// </summary>
internal sealed partial class GameSettingsService
{
    internal const string SettingsPath = "user://settings.json";

    internal static readonly AudioBusMap AudioBuses = new()
    {
        Master = GeneratedAudioBuses.Master, MasterBaseDb = 0f,
        Bgm = GeneratedAudioBuses.Music, BgmBaseDb = -4f,
        Ambient = GeneratedAudioBuses.Ambient, AmbientBaseDb = -8f,
        Sfx = GeneratedAudioBuses.SFX, SfxBaseDb = 0f,
        Ui = GeneratedAudioBuses.UI, UiBaseDb = -2f,
        MuteBusWhenSilent = true, SilentDb = -72f, SilenceLinearThreshold = 0.001f
    };

    private SettingsModel<UnifiedSettingsDataRepository>? _model;
    private SettingsSystem? _system;
    private GodotGraphicsSettings? _graphicsApplicator;
    private GodotInputBindingStore? _liveInputStore;
    private InputRebindOptions _rebindOptions = new();
    private IReadOnlyList<RebindableActionSpec> _rebindableActions = DefaultRebindableActions;
    private bool _loaded;
    private bool _lastSaveFailed;

    internal AudioSettings Audio => RequireModel().GetData<AudioSettings>();
    internal GraphicsSettings Graphics => RequireModel().GetData<GraphicsSettings>();
    internal AccessibilitySettings Accessibility => RequireModel().GetData<AccessibilitySettings>();
    internal InputBindingsSettings InputBindings => RequireModel().GetData<InputBindingsSettings>();
    internal GameplayPreferenceSettings Gameplay => RequireModel().GetData<GameplayPreferenceSettings>();
    internal IReadOnlyList<RebindableActionSpec> RebindableActions => _rebindableActions;
    internal int GeometryApplyCount => _graphicsApplicator?.GeometryApplyCount ?? 0;
    internal bool IsReadFallbackActive => _model?.IsWriteProtected == true;
    internal bool HasUnsavedSessionChanges => _model?.HasSessionOnlyChanges == true || _lastSaveFailed;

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
        if (_model is null)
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

        if (!_loaded)
        {
            await LoadDocumentAsync(CancellationToken.None).ConfigureAwait(true);
            _loaded = true;
        }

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
        if (_model?.IsAcceptingChanges != true)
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
        if (_model?.IsAcceptingChanges != true)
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
        if (_model?.IsAcceptingChanges != true)
        {
            return;
        }

        PreviewAudio(masterMuted, masterVol, musicVol, sfxVol, uiVol, ambientVol ?? musicVol);
        _ = PersistAndNotifyAsync();
    }

    internal void SetLanguage(string locale)
    {
        if (_model?.IsAcceptingChanges != true)
        {
            return;
        }

        Gameplay.Language = GameText.NormalizeLocale(locale);
        GameText.SetLocale(Gameplay.Language);
        _ = PersistAndNotifyAsync();
    }

    internal void ToggleMasterMuted()
    {
        if (_model?.IsAcceptingChanges != true)
        {
            return;
        }

        Audio.MasterMuted = !Audio.MasterMuted;
        _ = _system?.ApplyAsync<GodotAudioSettings>();
        _ = PersistAndNotifyAsync();
    }

    internal void ToggleFpsCounter()
    {
        if (_model?.IsAcceptingChanges != true)
        {
            return;
        }

        Gameplay.ShowFpsCounter = !Gameplay.ShowFpsCounter;
        _ = PersistAndNotifyAsync();
    }

    internal void SetApplicationFocused(bool focused) =>
        _model?.GetApplicator<GodotAudioSettings>()?.SetWindowFocused(focused);

    internal Task FlushAsync() => _model?.FlushAsync() ?? Task.CompletedTask;

    internal async Task<bool> ConfirmShutdownAsync(Func<Task<bool>>? askAllowUnsavedExit = null)
    {
        if (_model is null)
        {
            return true;
        }

        try
        {
            await _model.FlushAsync().ConfigureAwait(true);
            if (!HasUnsavedSessionChanges)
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
        if (_model is null)
        {
            return;
        }

        if (discardPendingOnFailure)
        {
            _model.DiscardPending();
        }
        else
        {
            var flushResult = await _model.FlushOnShutdownAsync(maxAttempts: 2).ConfigureAwait(true);
            if (!flushResult.Succeeded && flushResult.LastError is not null)
            {
                _lastSaveFailed = true;
                ReportWarning($"Failed to flush settings on close: {flushResult.LastError.Message}");
            }
        }

        await _model.DisposeAsync().ConfigureAwait(true);
        _model = null;
        _system = null;
        _loaded = false;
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

        var model = GodotSettings.CreateModelWithOptions(
            storage,
            serializer,
            SettingsPath,
            dispatcher,
            new GodotSettingsOptions
            {
                Locations = locationProvider,
                Audio = AudioBuses,
                Graphics = graphicsOptions,
                AccessibilityCallback = OnAccessibilityApplied,
                LatchReadOnlyOnCorruptLoad = true,
                ProtectExistingFileOnLoadFailure = true,
                ConfigureModel = configured =>
                {
                    configured.RegisterApplicator(new ScopedInputBindingsApplicator(configured, this));
                    configured.RegisterApplicator(new GameplayPreferenceSettingsApplicator(configured));
                    configureCustomSections?.Invoke(configured, locationProvider);
                }
            });
        _graphicsApplicator = model.GetApplicator<GodotGraphicsSettings>();

        ApplyDefaults(model);
        _lastSaveFailed = false;
        _model = model;
        _system = new SettingsSystem(model, dispatcher: dispatcher);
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
        await model.InitializeAsync(cancellationToken).ConfigureAwait(true);
        if (model.IsWriteProtected)
        {
            ApplyDefaults(model);
            ReportWarning(
                $"Unable to read settings file; falling back to defaults: {model.LastLoadFailure?.Message ?? "corrupt settings"}");
        }

        SanitizeLoadedModel(model);
        await RequireSystem().ApplyAllAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task PersistAndNotifyAsync()
    {
        if (_model?.IsAcceptingChanges == true)
        {
            try
            {
                await _model.RequestSaveAsync().ConfigureAwait(true);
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

    private SettingsModel<UnifiedSettingsDataRepository> RequireModel() =>
        _model ?? throw new InvalidOperationException("GameSettingsService has not been initialized.");

    private SettingsSystem RequireSystem() =>
        _system ?? throw new InvalidOperationException("GameSettingsService has not been initialized.");
}
