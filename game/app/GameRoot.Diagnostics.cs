using System.IO;
using GFramework.Core.Abstractions.Diagnostics;
using GFramework.Godot.Diagnostics;
using Godot;
using TemplateGame.Settings;

namespace TemplateGame.App;

/// <summary>
///     <see cref="GameRoot" /> 的运行时性能监控、诊断协调器与脱敏诊断包（ZIP）导出局部类。
/// </summary>
public partial class GameRoot
{
    private GodotDiagnosticsCoordinator? _diagnostics;
    private GodotPerformanceMonitorNode? _performanceMonitor;
    private string? _smokeDiagnosticsRoot;

    internal SettingsDiagnosticsExportResult ExportDiagnosticBundleNow()
    {
        if (_diagnostics is null || _performanceMonitor is null || Settings is null)
        {
            return new SettingsDiagnosticsExportResult(false, string.Empty, "Diagnostics unavailable.");
        }

        var res = _diagnostics.ExportBundleWithWatermark(
            "diag",
            CaptureCoreDiagnosticEntries(),
            _performanceMonitor);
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
        var diagRoot = ResolveDiagnosticsRootPath();
        _diagnostics = new GodotDiagnosticsCoordinator(
            diagRoot,
            GameVersion.Display,
            skipEngineLogCollection: IsSmokeMode);

        _performanceMonitor = new GodotPerformanceMonitorNode
        {
            Name = "PerformanceMonitorNode",
            SessionId = _diagnostics.SessionId,
            EmitGodotWarnings = !IsSmokeMode,
            LogDirectoryPath = IsSmokeMode ? null : Path.Combine(diagRoot, "perf_logs")
        };
        AddChild(_performanceMonitor);
    }

    private void ShutdownDiagnostics(bool cleanShutdown)
    {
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

    private string ResolveDiagnosticsRootPath()
    {
        if (!IsSmokeMode)
        {
            return ProjectSettings.GlobalizePath("user://");
        }

        _smokeDiagnosticsRoot ??= Path.Combine(
            Path.GetTempPath(),
            $"template_game_diag_smoke_{System.Environment.ProcessId}");
        return _smokeDiagnosticsRoot;
    }

    private static void OpenDiagnosticsFolder(string? filePath)
    {
        var dir = string.IsNullOrWhiteSpace(filePath)
            ? Path.Combine(ProjectSettings.GlobalizePath("user://"), "diagnostic_bundles")
            : Path.GetDirectoryName(filePath);
        if (string.IsNullOrWhiteSpace(dir))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Failed to create diagnostics export directory '{dir}': {ex.Message}");
            return;
        }

        OS.ShellOpen(dir);
    }
}
