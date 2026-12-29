using System.IO;
using System.IO.Compression;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GFramework.Core.Abstractions.Storage;
using GFramework.Game.Abstractions.Input;
using GFramework.Game.Abstractions.Setting;
using GFramework.Game.Abstractions.Setting.Data;
using GFramework.Game.Runtime;
using GFramework.Game.SourceGenerators.Abstractions;
using GFramework.Game.Storage;
using GFramework.Godot.Generated;
using GFramework.Godot.Input;
using Godot;
using TemplateGame.App;
using TemplateGame.Localization;
using TemplateGame.Presentation;
using TemplateGame.Settings;
using static GFramework.Godot.Acceptance.GodotAcceptance;
using JsonSerializer = GFramework.Game.Serializer.JsonSerializer;

namespace TemplateGame.Acceptance;

/// <summary>
///     设置兼容与稳定性自动化冒烟：覆盖旧版配置迁移、非几何修改幂等、快捷键草稿冲突互换与恢复、
///     损坏读盘保护、写盘失败拦截、源生成自定义扩展节往返、弹窗多页签高度稳定及诊断包（ZIP）导出校验。
/// </summary>
internal static partial class SettingsCompatibilitySmoke
{
    internal static async Task VerifyAsync(GameRoot root)
    {
        var serializer = new JsonSerializer(JsonTypeInfoResolver.Combine(
            GameSettingsJsonContext.Default,
            SmokeSettingsJsonContext.Default));
        var dispatcher = new SynchronizationContextGameDispatcher(
            SynchronizationContext.Current ?? throw new InvalidOperationException("Missing Godot synchronization context."));

        await VerifyLegacyCompatibilityAndCustomSectionAsync(serializer, dispatcher).ConfigureAwait(true);
        await VerifyKeybindRebindSwapAndResetAsync(serializer, dispatcher).ConfigureAwait(true);
        await VerifyNonGeometryIdempotencyAsync(serializer, dispatcher).ConfigureAwait(true);
        await VerifyReadAndSaveFailureGuardsAsync(serializer, dispatcher).ConfigureAwait(true);
        await VerifyModalTabsGuardAndDiagnosticsAsync(root).ConfigureAwait(true);
    }

    private static async Task VerifyLegacyCompatibilityAndCustomSectionAsync(
        JsonSerializer serializer,
        SynchronizationContextGameDispatcher dispatcher)
    {
        var storage = new InMemoryStorage(serializer);
        const string legacyJson = """
            {"Version":1,"Sections":{"gameplay_preference":"{\"Version\":1,\"Language\":\"en\",\"ShowFpsCounter\":true,\"DeprecatedRemovedField\":999}"}}
            """;
        await storage.WriteSnapshotAsync(
            GameSettingsService.SettingsPath,
            new StorageSnapshot(System.Text.Encoding.UTF8.GetBytes(legacyJson))).ConfigureAwait(true);

        var settings = new GameSettingsService();
        try
        {
            await settings.LoadAsync(
                storage,
                serializer,
                dispatcher,
                window: null,
                skipWindowGeometry: true,
                configureCustomSections: static (model, locations) =>
                {
                    locations.Register<SmokeCustomSectionSettings>("smoke_custom");
                    model.RegisterApplicator(new SmokeCustomSectionApplicator(model));
                }).ConfigureAwait(true);

            if (!string.Equals(settings.Gameplay.Language, GameText.EnglishLocale, StringComparison.Ordinal) ||
                !settings.Gameplay.ShowFpsCounter ||
                !settings.Gameplay.AutoPauseOnFocusLoss ||
                !settings.Gameplay.PerfMonitoringEnabled ||
                !settings.Audio.MuteWhenUnfocused ||
                settings.Accessibility.TextScaleIndex != 0)
            {
                throw new InvalidOperationException("Legacy settings migration did not preserve known fields or apply safe defaults.");
            }

            settings.GetCustomData<SmokeCustomSectionSettings>().CustomFlag = true;
            var draft = settings.CaptureDraft() with { Language = GameText.DefaultLocale };
            await settings.ApplyDraftAsync(draft).ConfigureAwait(true);
        }
        finally
        {
            await settings.CloseAsync().ConfigureAwait(true);
        }

        var reloaded = new GameSettingsService();
        try
        {
            await reloaded.LoadAsync(
                storage,
                serializer,
                dispatcher,
                window: null,
                skipWindowGeometry: true,
                configureCustomSections: static (model, locations) =>
                {
                    locations.Register<SmokeCustomSectionSettings>("smoke_custom");
                    model.RegisterApplicator(new SmokeCustomSectionApplicator(model));
                }).ConfigureAwait(true);

            if (!reloaded.GetCustomData<SmokeCustomSectionSettings>().CustomFlag ||
                !string.Equals(reloaded.Gameplay.Language, GameText.DefaultLocale, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Custom settings section or updated locale did not persist across reload.");
            }
        }
        finally
        {
            await reloaded.CloseAsync().ConfigureAwait(true);
        }
    }

    private static async Task VerifyKeybindRebindSwapAndResetAsync(
        JsonSerializer serializer,
        SynchronizationContextGameDispatcher dispatcher)
    {
        var uiAcceptBefore = InputMap.ActionGetEvents("ui_accept").Count;
        var storage = new InMemoryStorage(serializer);
        var settings = new GameSettingsService();
        try
        {
            await settings.LoadAsync(storage, serializer, dispatcher, window: null, skipWindowGeometry: true).ConfigureAwait(true);

            var draftStore = settings.CreateDraftBindingStore(settings.InputBindings.Overrides);
            var reserved = draftStore.TrySetPrimaryBinding(
                InputActions.AdvanceTurn,
                GodotInputBindingStore.LogicalKey(Key.Escape),
                swapIfTaken: true);
            if (reserved.Changed)
            {
                throw new InvalidOperationException("Reserved key Escape must be rejected by keybind store.");
            }

            var swapped = draftStore.TrySetPrimaryBinding(
                InputActions.AdvanceTurn,
                GodotInputBindingStore.LogicalKey(Key.M),
                swapIfTaken: true);
            if (!swapped.Changed || !string.Equals(swapped.SwappedActionName, InputActions.QuickMute, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Rebinding AdvanceTurn to M must swap QuickMute cleanly.");
            }

            var draft = settings.CaptureDraft() with
            {
                KeybindOverrides = new Dictionary<string, InputBindingDescriptor>(draftStore.ExportOverrides(), StringComparer.Ordinal)
            };
            await settings.ApplyDraftAsync(draft).ConfigureAwait(true);

            if (!string.Equals(settings.GetActionKeyLabel(InputActions.AdvanceTurn), "M", StringComparison.Ordinal) ||
                !string.Equals(settings.GetActionKeyLabel(InputActions.QuickMute), "Space", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Swapped keybind labels did not apply as expected.");
            }
        }
        finally
        {
            await settings.CloseAsync().ConfigureAwait(true);
        }

        var reloaded = new GameSettingsService();
        try
        {
            await reloaded.LoadAsync(storage, serializer, dispatcher, window: null, skipWindowGeometry: true).ConfigureAwait(true);
            if (!string.Equals(reloaded.GetActionKeyLabel(InputActions.AdvanceTurn), "M", StringComparison.Ordinal) ||
                !string.Equals(reloaded.GetActionKeyLabel(InputActions.QuickMute), "Space", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Swapped keybinds did not persist across reload.");
            }

            await reloaded.ResetAllToDefaultsAsync().ConfigureAwait(true);
            if (!string.Equals(reloaded.GetActionKeyLabel(InputActions.AdvanceTurn), "Space", StringComparison.Ordinal) ||
                !string.Equals(reloaded.GetActionKeyLabel(InputActions.QuickMute), "M", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("ResetAllToDefaultsAsync failed to restore default keybinds.");
            }
        }
        finally
        {
            await reloaded.CloseAsync().ConfigureAwait(true);
        }

        if (InputMap.ActionGetEvents("ui_accept").Count != uiAcceptBefore)
        {
            throw new InvalidOperationException("Keybind rebinding mutated unrelated engine ui_accept action.");
        }
    }

    private static async Task VerifyNonGeometryIdempotencyAsync(
        JsonSerializer serializer,
        SynchronizationContextGameDispatcher dispatcher)
    {
        var storage = new InMemoryStorage(serializer);
        var settings = new GameSettingsService();
        var originalPreset = UiTypography.CurrentPreset;
        try
        {
            await settings.LoadAsync(storage, serializer, dispatcher, window: null, skipWindowGeometry: true).ConfigureAwait(true);
            var geomBefore = settings.GeometryApplyCount;
            var draft = settings.CaptureDraft() with
            {
                VSync = false,
                MaxFps = 120,
                UiScale = 1.15f,
                TextScaleIndex = (int)UiTextSizePreset.Large,
                ShowFpsCounter = true,
                AmbientVolume = 0.55f,
                ReducedMotion = true,
                ScreenShakeScale = 0.5f,
                PerfAutoLogWarnings = false
            };
            await settings.ApplyDraftAsync(draft).ConfigureAwait(true);

            if (settings.GeometryApplyCount != geomBefore)
            {
                throw new InvalidOperationException($"Non-geometry edit triggered window geometry apply ({geomBefore} -> {settings.GeometryApplyCount}).");
            }

            if (settings.Graphics.MaxFps != 120 ||
                !Mathf.IsEqualApprox(settings.Audio.AmbientVolume, 0.55f) ||
                !settings.Accessibility.ReducedMotion ||
                UiTypography.CurrentPreset != UiTextSizePreset.Large)
            {
                throw new InvalidOperationException("Non-geometry draft fields did not apply cleanly.");
            }

            settings.SetApplicationFocused(false);
            settings.SetApplicationFocused(true);
        }
        finally
        {
            await settings.CloseAsync().ConfigureAwait(true);
            UiTypography.SetPreset(originalPreset);
        }
    }

    private static async Task VerifyReadAndSaveFailureGuardsAsync(
        JsonSerializer serializer,
        SynchronizationContextGameDispatcher dispatcher)
    {
        var corruptStorage = new InMemoryStorage(serializer);
        var originalSnapshot = new StorageSnapshot("{"u8.ToArray());
        await corruptStorage.WriteSnapshotAsync(GameSettingsService.SettingsPath, originalSnapshot).ConfigureAwait(true);

        var readWarnings = new List<string>();
        var broken = new GameSettingsService { ReportWarning = readWarnings.Add };
        try
        {
            await broken.LoadAsync(corruptStorage, serializer, dispatcher, window: null, skipWindowGeometry: true).ConfigureAwait(true);
            await broken.ApplyDraftAsync(broken.CaptureDraft() with { MasterVolume = 0.6f }).ConfigureAwait(true);
            if (await broken.ConfirmShutdownAsync(() => Task.FromResult(false)).ConfigureAwait(true))
            {
                throw new InvalidOperationException("Unpersisted fallback settings must not silently pass shutdown guard.");
            }
        }
        finally
        {
            await broken.CloseAsync(discardPendingOnFailure: true).ConfigureAwait(true);
        }

        if (readWarnings.Count == 0 ||
            (await corruptStorage.ReadSnapshotAsync(GameSettingsService.SettingsPath).ConfigureAwait(true)).Fingerprint != originalSnapshot.Fingerprint)
        {
            throw new InvalidOperationException("Corrupt settings file must be reported and preserved intact.");
        }

        var failingStorage = new FailingWriteStorage(new InMemoryStorage(serializer));
        var saveWarnings = new List<string>();
        var failing = new GameSettingsService { ReportWarning = saveWarnings.Add };
        try
        {
            await failing.LoadAsync(failingStorage, serializer, dispatcher, window: null, skipWindowGeometry: true).ConfigureAwait(true);
            await failing.ApplyDraftAsync(failing.CaptureDraft() with { MasterVolume = 0.5f }).ConfigureAwait(true);
            if (saveWarnings.Count == 0 ||
                await failing.ConfirmShutdownAsync(() => Task.FromResult(false)).ConfigureAwait(true) ||
                !await failing.ConfirmShutdownAsync(() => Task.FromResult(true)).ConfigureAwait(true))
            {
                throw new InvalidOperationException("Save failure must warn and require explicit confirmation on shutdown.");
            }
        }
        finally
        {
            await failing.CloseAsync(discardPendingOnFailure: true).ConfigureAwait(true);
        }
    }

    private static async Task VerifyModalTabsGuardAndDiagnosticsAsync(GameRoot root)
    {
        await root.OpenSettingsModalAsync().ConfigureAwait(true);
        await WaitFramesAsync(root, 2).ConfigureAwait(true);
        var modal = root.SettingsModal;
        if (modal.TabCount < 5)
        {
            throw new InvalidOperationException($"Expected >= 5 settings tabs, got {modal.TabCount}.");
        }

        var baselineHeight = modal.CardForTest.Size.Y;
        for (var i = 0; i < modal.TabCount; i++)
        {
            modal.SelectTab(i);
            await WaitFramesAsync(root, 1).ConfigureAwait(true);
            if (MathF.Abs(modal.CardForTest.Size.Y - baselineHeight) > 1.5f)
            {
                throw new InvalidOperationException($"Settings card height jumped on tab {i}: {baselineHeight:0.0} -> {modal.CardForTest.Size.Y:0.0}.");
            }
        }

        modal.SelectTab(0);
        var vsync = modal.FindChild("VSyncToggle", true, false) as CheckButton
            ?? throw new InvalidOperationException("VSyncToggle CheckButton missing in Display tab.");
        vsync.ButtonPressed = !vsync.ButtonPressed;
        await WaitFramesAsync(root, 1).ConfigureAwait(true);
        if (!modal.HasUnsavedChanges || modal.ApplyButtonForTest.Disabled)
        {
            throw new InvalidOperationException("Toggling VSyncToggle must mark draft dirty and enable Save button.");
        }

        await root.CloseSettingsModalAsync(revertDraft: true).ConfigureAwait(true);
        await WaitFramesAsync(root, 1).ConfigureAwait(true);

        var bundle = root.ExportDiagnosticBundleNow();
        if (!bundle.Succeeded || !File.Exists(bundle.FilePath) || new FileInfo(bundle.FilePath).Length == 0)
        {
            throw new InvalidOperationException($"Diagnostic bundle export failed: {bundle.Message}");
        }

        using var zip = ZipFile.OpenRead(bundle.FilePath);
        string[] requiredEntries =
        [
            "summary.txt",
            "performance_snapshot.json",
            "perf_warnings.log",
            "settings_sanitized.json",
            "input_bindings_sanitized.json"
        ];
        foreach (var entryName in requiredEntries)
        {
            if (zip.GetEntry(entryName) is null)
            {
                throw new InvalidOperationException($"Diagnostic bundle missing required entry '{entryName}'.");
            }
        }
    }

    [GenerateSettingsData]
    public sealed partial class SmokeCustomSectionSettings : ISettingsData
    {
        public bool CustomFlag { get; set; }
    }

    private sealed class SmokeCustomSectionApplicator(ISettingsModel model) : IResetApplyAbleSettings
    {
        public ISettingsData Data { get; } = model.GetData<SmokeCustomSectionSettings>();
        public Type DataType { get; } = typeof(SmokeCustomSectionSettings);
        public Task ApplyAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Reset() => model.GetData<SmokeCustomSectionSettings>().Reset();
    }

    [JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
    [JsonSerializable(typeof(SmokeCustomSectionSettings))]
    private sealed partial class SmokeSettingsJsonContext : JsonSerializerContext;

    private sealed class FailingWriteStorage(IStorage inner) : IStorage
    {
        public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default) => inner.ExistsAsync(key, cancellationToken);
        public Task<T> ReadAsync<T>(string key, CancellationToken cancellationToken = default) => inner.ReadAsync<T>(key, cancellationToken);
        public Task WriteAsync<T>(string key, T value, CancellationToken cancellationToken = default) => throw new IOException("Simulated write failure.");
        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) => inner.DeleteAsync(key, cancellationToken);
        public Task<IReadOnlyList<string>> ListDirectoriesAsync(string path = "", CancellationToken cancellationToken = default) => inner.ListDirectoriesAsync(path, cancellationToken);
        public Task<IReadOnlyList<string>> ListFilesAsync(string path = "", CancellationToken cancellationToken = default) => inner.ListFilesAsync(path, cancellationToken);
        public Task<bool> DirectoryExistsAsync(string path, CancellationToken cancellationToken = default) => inner.DirectoryExistsAsync(path, cancellationToken);
        public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default) => inner.CreateDirectoryAsync(path, cancellationToken);
        public Task<StorageSnapshot> ReadSnapshotAsync(string key, CancellationToken cancellationToken = default) => inner.ReadSnapshotAsync(key, cancellationToken);
        public Task WriteSnapshotAsync(string key, StorageSnapshot snapshot, CancellationToken cancellationToken = default) => throw new IOException("Simulated write failure.");
        public Task<bool> TryCreateSnapshotAsync(string key, StorageSnapshot snapshot, CancellationToken cancellationToken = default) => throw new IOException("Simulated write failure.");
    }
}
