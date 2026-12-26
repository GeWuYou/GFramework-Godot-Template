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

        var (exportIndex, previousWatermark) = _diagnostics.Watermark.ReserveNextExport();
        var entries = CaptureDiagnosticBundleEntries(previousWatermark.LastEngineLogByteOffset, out var currentLogOffset);
        var res = _diagnostics.ExportBundle("diag", entries, exportIndex, DateTime.UtcNow);
        if (res.Succeeded)
        {
            _ = _diagnostics.Watermark.Commit(exportIndex, DateTime.UtcNow, 0L, 0L, 0L, currentLogOffset);
        }

        var result = new SettingsDiagnosticsExportResult(res.Succeeded, res.FilePath, res.FileNameOrError);
        if (result.Succeeded && !IsSmokeMode)
        {
            DisplayServer.ClipboardSet(result.FilePath);
        }

        return result;
    }

    internal void ExportDiagnosticBundleAsync(Action<SettingsDiagnosticsExportResult> onCompleted)
    {
        if (_diagnostics is null || _performanceMonitor is null || Settings is null)
        {
            onCompleted(new SettingsDiagnosticsExportResult(false, string.Empty, "Diagnostics unavailable."));
            return;
        }

        var (exportIndex, previousWatermark) = _diagnostics.Watermark.ReserveNextExport();
        var currentLogOffset = previousWatermark.LastEngineLogByteOffset;
        _diagnostics.ExportBundleAsync(
            "diag",
            () => CaptureDiagnosticBundleEntries(previousWatermark.LastEngineLogByteOffset, out currentLogOffset),
            res =>
            {
                if (res.Succeeded)
                {
                    _ = _diagnostics.Watermark.Commit(exportIndex, DateTime.UtcNow, 0L, 0L, 0L, currentLogOffset);
                }

                var result = new SettingsDiagnosticsExportResult(
                    res.Succeeded,
                    res.FilePath,
                    res.FileNameOrError);
                if (result.Succeeded && !IsSmokeMode && IsInstanceValid(this))
                {
                    DisplayServer.ClipboardSet(result.FilePath);
                }

                onCompleted(result);
            },
            exportIndex,
            DateTime.UtcNow);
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

    private IReadOnlyList<DiagnosticBundleEntry> CaptureDiagnosticBundleEntries(
        long previousLogOffset,
        out long currentLogOffset)
    {
        var env = GodotDiagnosticEnvironmentCollector.CollectCurrent();
        var snapshot = _performanceMonitor!.CaptureSnapshotWithEngineGauges();
        var warnings = _performanceMonitor.GetBufferedWarningLines();
        var extra = new List<DiagnosticBundleEntry>
        {
            new("settings_sanitized.json", Settings.FormatSanitizedJson())
        };
        var entries = new List<DiagnosticBundleEntry>(
            GodotDiagnosticEnvironmentCollector.BuildBundleEntries(env, snapshot, warnings, extra));
        _diagnostics!.AppendEngineAndRecentSessionEntries(
            entries,
            _performanceMonitor,
            logsDirectoryOverride: null,
            previousLogByteOffset: previousLogOffset,
            out currentLogOffset,
            out _);
        return entries;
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
