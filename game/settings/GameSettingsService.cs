using GFramework.Core.Abstractions.Serializer;
using GFramework.Core.Abstractions.Storage;
using GFramework.Game.Abstractions.Runtime;
using GFramework.Game.Abstractions.Setting;
using GFramework.Game.Abstractions.Setting.Data;
using GFramework.Game.Setting;
using GFramework.Godot.Setting;
using GFramework.Godot.Setting.Data;
using Godot;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     统一系统设置服务：基于 <see cref="GodotSettings" />、<see cref="SettingsSystem" /> 与
///     <see cref="GodotSettingsRuntime" /> 在单一 <c>user://settings.json</c> 中协调音频、垂直同步、语言与帧率角标设置。
/// </summary>
internal sealed class GameSettingsService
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
    private bool _skipWrites;

    internal AudioSettings Audio => RequireModel().GetData<AudioSettings>();
    internal GraphicsSettings Graphics => RequireModel().GetData<GraphicsSettings>();
    internal GameplayPreferenceSettings Gameplay => RequireModel().GetData<GameplayPreferenceSettings>();

    internal event Action? SettingsChanged;
    internal Action<string> ReportWarning { private get; init; } = static msg => GD.PushWarning(msg);

    internal async Task LoadAsync(
        IStorage storage,
        IRuntimeTypeSerializer serializer,
        IGameDispatcher dispatcher,
        Window? window,
        bool skipWindowGeometry)
    {
        if (_runtime is null)
        {
            var graphics = new GodotGraphicsSettingsOptions
            {
                TargetWindow = window,
                SkipWindowGeometry = skipWindowGeometry,
                ClampWindowSizeToUsableRect = true
            };
            _model = GodotSettings.CreateModel(storage, serializer, SettingsPath, dispatcher, audio: AudioBuses, graphics: graphics);
            _model.RegisterApplicator(new GameplayPreferenceSettingsApplicator(_model));
            ApplyDefaults(_model);
            _system = new SettingsSystem(_model, dispatcher: dispatcher);
            _runtime = new GodotSettingsRuntime(LoadDocumentAsync, SaveDocumentAsync);
        }

        await _runtime.InitializeAsync().ConfigureAwait(true);
        GameText.SetLocale(Gameplay.Language);
        SettingsChanged?.Invoke();
    }

    internal SettingsModalDraft CaptureDraft() => new()
    {
        VSync = Graphics.VSync ?? true,
        MasterMuted = Audio.MasterMuted,
        MasterVolume = Audio.MasterVolume,
        BgmVolume = Audio.BgmVolume,
        SfxVolume = Audio.SfxVolume,
        UiVolume = Audio.UiVolume,
        Language = Gameplay.Language,
        ShowFpsCounter = Gameplay.ShowFpsCounter
    };

    internal void ApplyAndSave(SettingsModalDraft draft)
    {
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        var clamped = draft.Clone().Clamp();
        Graphics.VSync = clamped.VSync;
        Audio.MasterMuted = clamped.MasterMuted;
        Audio.MasterVolume = clamped.MasterVolume;
        Audio.BgmVolume = clamped.BgmVolume;
        Audio.AmbientVolume = clamped.BgmVolume;
        Audio.SfxVolume = clamped.SfxVolume;
        Audio.UiVolume = clamped.UiVolume;
        Gameplay.Language = clamped.Language;
        Gameplay.ShowFpsCounter = clamped.ShowFpsCounter;
        GameText.SetLocale(Gameplay.Language);
        if (_system is not null)
        {
            _ = _system.ApplyAllAsync();
        }

        _ = RequestSaveAsync();
        SettingsChanged?.Invoke();
    }

    internal void PreviewAudio(bool masterMuted, float masterVol, float bgmVol, float sfxVol, float uiVol)
    {
        if (_model is null)
        {
            return;
        }

        Audio.MasterMuted = masterMuted;
        Audio.MasterVolume = ClampLinear(masterVol, 1.0f);
        Audio.BgmVolume = ClampLinear(bgmVol, 0.85f);
        Audio.AmbientVolume = Audio.BgmVolume;
        Audio.SfxVolume = ClampLinear(sfxVol, 0.90f);
        Audio.UiVolume = ClampLinear(uiVol, 1.0f);
        if (_system is not null)
        {
            _ = _system.ApplyAsync<GodotAudioSettings>();
        }
    }

    internal void SetBusVolumes(bool masterMuted, float masterVol, float musicVol, float sfxVol, float uiVol)
    {
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        PreviewAudio(masterMuted, masterVol, musicVol, sfxVol, uiVol);
        _ = RequestSaveAsync();
        SettingsChanged?.Invoke();
    }

    internal void SetLanguage(string locale)
    {
        if (_runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        Gameplay.Language = GameText.NormalizeLocale(locale);
        GameText.SetLocale(Gameplay.Language);
        _ = RequestSaveAsync();
        SettingsChanged?.Invoke();
    }

    internal void SetApplicationFocused(bool focused) =>
        _model?.GetApplicator<GodotAudioSettings>()?.SetWindowFocused(focused);

    internal Task FlushAsync() => _runtime?.FlushAsync() ?? Task.CompletedTask;

    internal async ValueTask CloseAsync()
    {
        if (_runtime is not null)
        {
            await _runtime.DisposeAsync().ConfigureAwait(true);
            _runtime = null;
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
        }
    }

    private async Task RequestSaveAsync()
    {
        if (_skipWrites || _runtime?.IsAcceptingChanges != true)
        {
            return;
        }

        try
        {
            await _runtime.RequestSaveAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            ReportWarning($"Failed to save settings: {ex.Message}");
        }
    }

    private static void ApplyDefaults(ISettingsModel model)
    {
        var audio = model.GetData<AudioSettings>();
        audio.MasterVolume = 1.0f;
        audio.BgmVolume = 0.85f;
        audio.AmbientVolume = 0.85f;
        audio.SfxVolume = 0.90f;
        audio.UiVolume = 1.0f;
        audio.MasterMuted = false;

        var graphics = model.GetData<GraphicsSettings>();
        graphics.WindowMode = WindowDisplayMode.Windowed;
        graphics.ResolutionWidth = 1280;
        graphics.ResolutionHeight = 720;
        graphics.VSync = true;
        graphics.MaxFps = 0;
        model.GetData<GameplayPreferenceSettings>().Reset();
    }

    private static void SanitizeLoadedModel(ISettingsModel model)
    {
        var audio = model.GetData<AudioSettings>();
        audio.MasterVolume = ClampLinear(audio.MasterVolume, 1.0f);
        audio.BgmVolume = ClampLinear(audio.BgmVolume, 0.85f);
        audio.AmbientVolume = ClampLinear(audio.AmbientVolume, audio.BgmVolume);
        audio.SfxVolume = ClampLinear(audio.SfxVolume, 0.90f);
        audio.UiVolume = ClampLinear(audio.UiVolume, 1.0f);
        var graphics = model.GetData<GraphicsSettings>();
        graphics.ResolutionWidth = Math.Clamp(graphics.ResolutionWidth, 960, 3840);
        graphics.ResolutionHeight = Math.Clamp(graphics.ResolutionHeight, 540, 2160);
        graphics.VSync ??= true;
        model.GetData<GameplayPreferenceSettings>().Clamp();
    }

    private static float ClampLinear(float value, float fallback) =>
        float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : fallback;

    private ISettingsModel RequireModel() =>
        _model ?? throw new InvalidOperationException("GameSettingsService has not been initialized.");

    private SettingsSystem RequireSystem() =>
        _system ?? throw new InvalidOperationException("GameSettingsService has not been initialized.");
}
