using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using GFramework.Game.Abstractions.Input;
using GFramework.Game.Abstractions.Setting;
using GFramework.Game.Abstractions.Setting.Data;
using GFramework.Game.Input;
using GFramework.Godot.Generated;
using GFramework.Godot.Input;
using Godot;
using TemplateGame.Localization;
using TemplateGame.Presentation;

namespace TemplateGame.Settings;

/// <summary>
///     <see cref="GameSettingsService" /> 的快捷键默认映射、作用域应用器、默认值规整与脱敏诊断 JSON 序列化分支。
/// </summary>
internal sealed partial class GameSettingsService
{
    internal static readonly IReadOnlyList<RebindableActionSpec> DefaultRebindableActions =
    [
        new(InputActions.AdvanceTurn, static () => GameText.Tr(LocalizationKeys.L10n.SettingsKeybindAdvanceTurn), Key.Space),
        new(InputActions.QuickMute, static () => GameText.Tr(LocalizationKeys.L10n.SettingsKeybindQuickMute), Key.M),
        new(InputActions.ToggleFps, static () => GameText.Tr(LocalizationKeys.L10n.SettingsKeybindToggleFps), Key.F3)
    ];

    internal InputBindingStore CreateDraftBindingStore(IEnumerable<KeyValuePair<string, InputBindingDescriptor>> overrides)
    {
        var draft = new InputBindingStore(BuildDefaultBindingSnapshot(), _rebindOptions);
        var copy = new Dictionary<string, InputBindingDescriptor>(overrides, StringComparer.Ordinal);
        draft.ApplyOverrides(copy);
        return draft;
    }

    internal InputBindingDraft CreateInputBindingDraft(IEnumerable<KeyValuePair<string, InputBindingDescriptor>> overrides)
    {
        var defaults = BuildDefaultBindingSnapshot();
        var working = new InputBindingStore(defaults, _rebindOptions);
        working.ApplyOverrides(new Dictionary<string, InputBindingDescriptor>(overrides, StringComparer.Ordinal));
        return new InputBindingDraft(defaults, working.ExportSnapshot(), _rebindOptions);
    }

    internal string ExportSanitizedInputBindingsJson()
    {
        var allowed = _rebindableActions.Select(static spec => spec.ActionName).ToHashSet(StringComparer.Ordinal);
        IInputBindingStore store = (IInputBindingStore?)_liveInputStore ?? CreateDraftBindingStore(InputBindings.Overrides);
        return store.ExportSanitizedJson(indented: true, allowedActions: allowed);
    }

    internal string GetActionKeyLabel(string actionName)
    {
        if (InputBindings.Overrides.TryGetValue(actionName, out var bound))
        {
            return FormatBindingDescriptor(bound);
        }

        for (var i = 0; i < _rebindableActions.Count; i++)
        {
            if (string.Equals(_rebindableActions[i].ActionName, actionName, StringComparison.Ordinal))
            {
                return GodotKeyFormatting.FormatKey(_rebindableActions[i].DefaultKey);
            }
        }

        return string.Empty;
    }

    internal string ResolveActionDisplayName(string actionName)
    {
        for (var i = 0; i < _rebindableActions.Count; i++)
        {
            if (string.Equals(_rebindableActions[i].ActionName, actionName, StringComparison.Ordinal))
            {
                return _rebindableActions[i].ResolveLabel();
            }
        }

        return actionName;
    }

    internal static string FormatBindingDescriptor(InputBindingDescriptor descriptor)
    {
        if (GodotInputBindingStore.TryGetLogicalKey(descriptor, out var key))
        {
            return GodotKeyFormatting.FormatKey(key);
        }

        if (descriptor.BindingKind == InputBindingKind.MouseButton &&
            descriptor.Code.StartsWith("mouse:", StringComparison.Ordinal) &&
            int.TryParse(descriptor.Code.AsSpan(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rawBtn))
        {
            return GodotKeyFormatting.FormatMouseButton((MouseButton)rawBtn);
        }

        return descriptor.DisplayName;
    }

    internal string FormatSanitizedJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("language", Gameplay.Language);
            writer.WriteString("windowMode", Graphics.WindowMode.ToString());
            writer.WriteNumber("resolutionWidth", Graphics.ResolutionWidth);
            writer.WriteNumber("resolutionHeight", Graphics.ResolutionHeight);
            writer.WriteBoolean("vsync", Graphics.VSync ?? true);
            writer.WriteNumber("maxFps", Graphics.MaxFps ?? 0);
            writer.WriteNumber("uiScale", Accessibility.UiScale);
            writer.WriteNumber("textScaleIndex", Accessibility.TextScaleIndex);
            writer.WriteBoolean("showFpsCounter", Gameplay.ShowFpsCounter);
            writer.WriteBoolean("masterMuted", Audio.MasterMuted);
            writer.WriteBoolean("muteWhenUnfocused", Audio.MuteWhenUnfocused);
            writer.WriteBoolean("reducedMotion", Accessibility.ReducedMotion);
            writer.WriteBoolean("reducedFlash", Accessibility.ReducedFlash);
            writer.WriteNumber("screenShakeScale", Accessibility.ScreenShakeScale);
            writer.WriteBoolean("highContrast", Accessibility.HighContrast);
            writer.WriteBoolean("autoPauseOnFocusLoss", Gameplay.AutoPauseOnFocusLoss);
            writer.WriteBoolean("perfMonitoringEnabled", Gameplay.PerfMonitoringEnabled);
            writer.WriteNumber("customKeybindCount", InputBindings.Overrides.Count);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private void ApplyKeybindOverridesToEngine(IEnumerable<KeyValuePair<string, InputBindingDescriptor>> overrides)
    {
        var draftStore = CreateDraftBindingStore(overrides);
        _liveInputStore?.MergeSnapshot(draftStore.ExportSnapshot());
    }

    private InputBindingSnapshot BuildDefaultBindingSnapshot()
    {
        var actions = new InputActionBinding[_rebindableActions.Count];
        for (var i = 0; i < _rebindableActions.Count; i++)
        {
            var spec = _rebindableActions[i];
            actions[i] = new InputActionBinding(spec.ActionName, [GodotInputBindingStore.LogicalKey(spec.DefaultKey)]);
        }

        return new InputBindingSnapshot(actions);
    }

    private static InputRebindOptions BuildRebindOptions(
        IReadOnlyList<RebindableActionSpec> actions,
        IReadOnlyCollection<InputBindingDescriptor>? extraReserved)
    {
        var allowed = actions.Select(static spec => spec.ActionName).ToHashSet(StringComparer.Ordinal);
        var reserved = new HashSet<InputBindingDescriptor>
        {
            GodotInputBindingStore.LogicalKey(Key.Escape)
        };
        if (extraReserved is not null)
        {
            foreach (var item in extraReserved)
            {
                reserved.Add(item);
            }
        }

        return new InputRebindOptions
        {
            AllowedActions = allowed,
            SingleBindingPerAction = true,
            ReservedBindings = reserved
        };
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
        audio.MuteWhenUnfocused = true;

        var graphics = model.GetData<GraphicsSettings>();
        graphics.WindowMode = SettingsDraftSnapshot.DefaultWindowMode;
        graphics.ResolutionWidth = SettingsDraftSnapshot.DefaultResolutionWidth;
        graphics.ResolutionHeight = SettingsDraftSnapshot.DefaultResolutionHeight;
        graphics.VSync = true;
        graphics.MaxFps = 0;

        model.GetData<AccessibilitySettings>().Reset();
        model.GetData<InputBindingsSettings>().Reset();
        model.GetData<GameplayPreferenceSettings>().Reset();
    }

    private static void SanitizeLoadedModel(ISettingsModel model)
    {
        var audio = model.GetData<AudioSettings>();
        audio.MasterVolume = SettingsDraftSnapshot.ClampLinear(audio.MasterVolume, 1.0f);
        audio.BgmVolume = SettingsDraftSnapshot.ClampLinear(audio.BgmVolume, 0.85f);
        audio.AmbientVolume = SettingsDraftSnapshot.ClampLinear(audio.AmbientVolume, audio.BgmVolume);
        audio.SfxVolume = SettingsDraftSnapshot.ClampLinear(audio.SfxVolume, 0.90f);
        audio.UiVolume = SettingsDraftSnapshot.ClampLinear(audio.UiVolume, 1.0f);

        var graphics = model.GetData<GraphicsSettings>();
        var res = SettingsDraftSnapshot.ClampResolution(graphics.ResolutionWidth, graphics.ResolutionHeight);
        graphics.ResolutionWidth = res.X;
        graphics.ResolutionHeight = res.Y;
        graphics.VSync ??= true;
        graphics.MaxFps = SettingsDraftSnapshot.NormalizeMaxFps(graphics.MaxFps ?? 0);

        var accessibility = model.GetData<AccessibilitySettings>();
        accessibility.UiScale = SettingsDraftSnapshot.ClampUiScale(accessibility.UiScale);
        accessibility.TextScaleIndex = (int)UiTypography.NormalizePresetIndex(accessibility.TextScaleIndex);
        model.GetData<GameplayPreferenceSettings>().Clamp();
    }

    private sealed class ScopedInputBindingsApplicator(ISettingsModel model, GameSettingsService owner)
        : IResetApplyAbleSettings
    {
        public ISettingsData Data { get; } = model.GetData<InputBindingsSettings>();
        public Type DataType { get; } = typeof(InputBindingsSettings);

        public Task ApplyAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var data = model.GetData<InputBindingsSettings>();
            owner.ApplyKeybindOverridesToEngine(data.Overrides);
            return Task.CompletedTask;
        }

        public void Reset() => model.GetData<InputBindingsSettings>().Reset();
    }
}
