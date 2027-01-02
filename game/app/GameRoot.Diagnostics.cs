using System.IO;
using GFramework.Core.Abstractions.Diagnostics;
using GFramework.Godot.Acceptance;
using GFramework.Godot.Diagnostics;
using GFramework.Godot.Generated;
using Godot;
using Microsoft.Extensions.Logging;
using TemplateGame.Settings;

namespace TemplateGame.App;

/// <summary>
///     <see cref="GameRoot" /> 的一站式诊断运行时（<see cref="GodotDiagnosticsRuntime" />）、性能监控与脱敏诊断包（ZIP）导出局部类。
/// </summary>
public partial class GameRoot
{
    private GodotDiagnosticsRootScope? _diagnosticsRoot;
    private GodotDiagnosticsRuntime? _diagnosticsRuntime;
    private GodotPerformanceMonitorNode? _performanceMonitor;

    private GodotDiagnosticsCoordinator? Diagnostics => _diagnosticsRuntime?.Coordinator;

    internal SettingsDiagnosticsExportResult ExportDiagnosticBundleNow()
    {
        if (Diagnostics is null || _performanceMonitor is null || Settings is null)
        {
            return new SettingsDiagnosticsExportResult(false, string.Empty, "Diagnostics unavailable.");
        }

        var res = ExportFailureBundle();
        return FinalizeDiagnosticExport(res);
    }

    internal void ExportDiagnosticBundleAsync(Action<SettingsDiagnosticsExportResult> onCompleted)
    {
        if (Diagnostics is null || _performanceMonitor is null || Settings is null)
        {
            onCompleted(new SettingsDiagnosticsExportResult(false, string.Empty, "Diagnostics unavailable."));
            return;
        }

        _ = RunDiagnosticBundleExportAsync(onCompleted);
    }

    /// <inheritdoc />
    protected override void OnHostFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (IsSmokeMode || _diagnosticsRuntime?.FailureOverlay is not { } overlay || !IsInstanceValid(overlay))
        {
            base.OnHostFailure(exception);
            return;
        }

        // GodotDiagnosticsRuntime.AttachHostLifecycle 已接管崩溃落盘与延迟弹窗展示，此处仅记录错误并阻止默认强退。
        GD.PushError(exception.ToString());
    }

    private GodotDiagnosticExportResult ExportFailureBundle() =>
        Diagnostics!.ExportBundleWithWatermark(
            "diag",
            CaptureCoreDiagnosticEntries(),
            _performanceMonitor);

    private async Task RunDiagnosticBundleExportAsync(Action<SettingsDiagnosticsExportResult> onCompleted)
    {
        try
        {
            var entries = CaptureCoreDiagnosticEntries();
            var res = await Diagnostics!.ExportBundleWithWatermarkAsync(
                "diag",
                entries,
                _performanceMonitor).ConfigureAwait(true);
            onCompleted(FinalizeDiagnosticExport(res));
        }
        catch (Exception ex)
        {
            onCompleted(new SettingsDiagnosticsExportResult(false, string.Empty, ex.Message));
        }
    }

    private SettingsDiagnosticsExportResult FinalizeDiagnosticExport(GodotDiagnosticExportResult res)
    {
        var result = new SettingsDiagnosticsExportResult(res.Succeeded, res.FilePath, res.FileNameOrError);
        if (result.Succeeded && !IsSmokeMode && IsInstanceValid(this))
        {
            DisplayServer.ClipboardSet(result.FilePath);
        }

        return result;
    }

    private void MountDiagnostics()
    {
        _diagnosticsRoot = RegisterOwnedDisposable(
            Acceptance.CreateDiagnosticsRoot(tempDirectoryPrefix: "template_game_diag_smoke"));
        _diagnosticsRuntime = RegisterOwnedDisposable(new GodotDiagnosticsRuntime(
            new GodotDiagnosticsRuntimeOptions
            {
                RootDirectory = _diagnosticsRoot.RootDirectory,
                AppVersion = GameVersion.Display,
                SkipEngineLogCollection = _diagnosticsRoot.IsIsolated,
                AttachGlobalCrashHandlers = true,
                MarkUnobservedTaskObserved = !IsSmokeMode,
                MarkCleanShutdownOnDispose = true,
                MinimumLogLevel =
#if DEBUG
                    LogLevel.Debug,
#else
                    LogLevel.Information,
#endif
                OverlayPanelThemeTypeVariation = ThemeVariations.PanelElevated,
                QuitHandler = ForceQuit
            }));
        _ = RegisterOwnedDisposable(_diagnosticsRuntime.AttachHostLifecycle(Lifecycle));

        var failureOverlay = new GodotFailureOverlay
        {
            Name = "FailureOverlay",
            Layer = 125,
            ExportHandler = ExportFailureBundle
        };
        _ = _diagnosticsRuntime.AttachFailureOverlay(this, failureOverlay);

        _performanceMonitor = new GodotPerformanceMonitorNode
        {
            Name = "PerformanceMonitorNode",
            SessionId = Diagnostics!.SessionId,
            EmitGodotWarnings = !IsSmokeMode,
            LogDirectoryPath = IsSmokeMode ? null : Path.Combine(_diagnosticsRoot.RootDirectory, "perf_logs")
        };
        AddChild(_performanceMonitor);
    }

    private void FlushDiagnosticsBeforeShutdown() => _performanceMonitor?.FlushLogWriter();

    private void SyncDiagnosticsMonitorFromSettings()
    {
        if (_performanceMonitor is null || !GodotObject.IsInstanceValid(_performanceMonitor) || Settings is null)
        {
            return;
        }

        _performanceMonitor.ConfigureMonitor(options =>
        {
            options.Enabled = Settings.Gameplay.PerfMonitoringEnabled;
            options.AutoLogWarnings = Settings.Gameplay.PerfAutoLogWarnings;
        });
    }

    private SettingsDiagnosticsActions CreateDiagnosticsUiActions() => new()
    {
        ExportBundle = ExportDiagnosticBundleNow,
        ExportBundleAsync = IsSmokeMode ? null : ExportDiagnosticBundleAsync,
        OpenExportFolder = IsSmokeMode ? null : OpenDiagnosticsFolder
    };

    private IReadOnlyList<DiagnosticBundleEntry> CaptureCoreDiagnosticEntries()
    {
        var env = GodotDiagnosticEnvironmentCollector.CollectCurrent();
        var snapshot = _performanceMonitor!.CaptureSnapshotWithEngineGauges();
        var warnings = _performanceMonitor.GetBufferedWarningLines();
        var extra = new List<DiagnosticBundleEntry>
        {
            new("settings_sanitized.json", Settings.FormatSanitizedJson()),
            new("input_bindings_sanitized.json", Settings.ExportSanitizedInputBindingsJson())
        };
        return GodotDiagnosticEnvironmentCollector.BuildBundleEntries(env, snapshot, warnings, extra);
    }

    private void OpenDiagnosticsFolder(string? filePath)
    {
        var overrideDir = string.IsNullOrWhiteSpace(filePath)
            ? null
            : Path.GetDirectoryName(filePath);
        _ = Diagnostics?.OpenExportFolder(overrideDir);
    }
}
