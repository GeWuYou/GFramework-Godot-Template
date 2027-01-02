using System.IO;
using GFramework.Core.Abstractions.Diagnostics;
using GFramework.Godot.Acceptance;
using GFramework.Godot.Diagnostics;
using Godot;
using TemplateGame.Settings;

namespace TemplateGame.App;

/// <summary>
///     <see cref="GameRoot" /> 的运行时性能监控、诊断协调器、全局崩溃捕获与脱敏诊断包（ZIP）导出局部类。
/// </summary>
public partial class GameRoot
{
    private GodotDiagnosticsRootScope? _diagnosticsRoot;
    private GodotDiagnosticsCoordinator? _diagnostics;
    private IDisposable? _crashHandlers;
    private GodotFailureOverlay? _failureOverlay;
    private GodotPerformanceMonitorNode? _performanceMonitor;

    internal SettingsDiagnosticsExportResult ExportDiagnosticBundleNow()
    {
        if (_diagnostics is null || _performanceMonitor is null || Settings is null)
        {
            return new SettingsDiagnosticsExportResult(false, string.Empty, "Diagnostics unavailable.");
        }

        var res = ExportFailureBundle();
        return FinalizeDiagnosticExport(res);
    }

    internal void ExportDiagnosticBundleAsync(Action<SettingsDiagnosticsExportResult> onCompleted)
    {
        if (_diagnostics is null || _performanceMonitor is null || Settings is null)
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
        if (IsSmokeMode || _failureOverlay is null || !IsInstanceValid(_failureOverlay))
        {
            base.OnHostFailure(exception);
            return;
        }

        GD.PushError(exception.ToString());
        _failureOverlay.ShowFailure(exception, "HostFailure");
    }

    private GodotDiagnosticExportResult ExportFailureBundle() =>
        _diagnostics!.ExportBundleWithWatermark(
            "diag",
            CaptureCoreDiagnosticEntries(),
            _performanceMonitor);

    private async Task RunDiagnosticBundleExportAsync(Action<SettingsDiagnosticsExportResult> onCompleted)
    {
        try
        {
            var entries = CaptureCoreDiagnosticEntries();
            var res = await _diagnostics!.ExportBundleWithWatermarkAsync(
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
        _diagnosticsRoot = Acceptance.CreateDiagnosticsRoot(tempDirectoryPrefix: "template_game_diag_smoke");
        _diagnostics = _diagnosticsRoot.CreateCoordinator(GameVersion.Display);
        _crashHandlers = _diagnostics.AttachGlobalCrashHandlers(
            onUnhandledException: HandleObservedCrash,
            markUnobservedTaskObserved: !IsSmokeMode);

        _failureOverlay = new GodotFailureOverlay
        {
            Name = "FailureOverlay",
            Layer = 125,
            Coordinator = _diagnostics,
            ExportHandler = ExportFailureBundle,
            QuitHandler = ForceQuit
        };
        AddChild(_failureOverlay);

        _performanceMonitor = new GodotPerformanceMonitorNode
        {
            Name = "PerformanceMonitorNode",
            SessionId = _diagnostics.SessionId,
            EmitGodotWarnings = !IsSmokeMode,
            LogDirectoryPath = IsSmokeMode ? null : Path.Combine(_diagnosticsRoot.RootDirectory, "perf_logs")
        };
        AddChild(_performanceMonitor);
    }

    private void HandleObservedCrash(Exception exception, string source)
    {
        if (IsSmokeMode || !IsInstanceValid(this))
        {
            return;
        }

        Callable.From(() => ShowFailureOverlay(exception, source)).CallDeferred();
    }

    private void ShowFailureOverlay(Exception exception, string source)
    {
        if (_failureOverlay is not null && IsInstanceValid(_failureOverlay) && !_failureOverlay.IsShowing)
        {
            _failureOverlay.ShowFailure(exception, source);
        }
    }

    private void ShutdownDiagnostics(bool cleanShutdown)
    {
        _crashHandlers?.Dispose();
        _crashHandlers = null;
        _performanceMonitor?.FlushLogWriter();
        if (_diagnostics is not null)
        {
            if (cleanShutdown)
            {
                _diagnostics.MarkCleanShutdown();
            }

            _diagnostics.Dispose();
            _diagnostics = null;
        }

        _diagnosticsRoot?.Dispose();
        _diagnosticsRoot = null;
    }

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
        _ = _diagnostics?.OpenExportFolder(overrideDir);
    }
}
