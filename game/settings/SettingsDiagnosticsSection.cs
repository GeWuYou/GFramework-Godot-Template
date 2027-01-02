using GFramework.Game.Setting;
using GFramework.Godot.Generated;
using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     诊断与日志导出设置页签：低开销性能监控开关、自动告警日志开关与一键脱敏诊断包（ZIP）导出卡片。
/// </summary>
internal sealed class SettingsDiagnosticsSection : IGameSettingsSection<SettingsDraftSnapshot>
{
    private SettingsDiagnosticsActions? _actions;
    private SettingsDiagnosticsExportResult? _lastResult;
    private string? _lastExportedPath;
    private SettingsDraftController<SettingsDraftSnapshot>? _draft;
    private bool _syncing;
    private bool _exportInFlight;

    private Label _monitoringHeader = null!;
    private HBoxContainer _perfMonitoringRow = null!;
    private Label _perfMonitoringLabel = null!;
    private CheckButton _perfMonitoringToggle = null!;
    private HBoxContainer _perfAutoWarnRow = null!;
    private Label _perfAutoWarnLabel = null!;
    private CheckButton _perfAutoWarnToggle = null!;
    private Label _exportCardTitle = null!;
    private Label _exportCardDesc = null!;
    private Button _exportBundleButton = null!;
    private Button _openDirButton = null!;
    private Label _exportStatusLabel = null!;

    public string SectionId => "diagnostics";
    public int Order => SettingsSectionOrders.Advanced;
    public string Title => GameText.Tr(LocalizationKeys.L10n.SettingsTabDiagnostics);

    internal void SetActions(SettingsDiagnosticsActions? actions)
    {
        _actions = actions;
        UpdateActionStates();
    }

    public Control BuildContent(SettingsRowFactory rows, SettingsDraftController<SettingsDraftSnapshot> draft)
    {
        _draft = draft;
        var box = SettingsSectionUiHelpers.CreatePageColumn();

        _monitoringHeader = rows.CreateSectionHeader(string.Empty);
        _monitoringHeader.Name = "DiagnosticsMonitoringHeader";
        box.AddChild(_monitoringHeader);

        (_perfMonitoringRow, _perfMonitoringLabel, _perfMonitoringToggle) = rows.CreateToggleRow(string.Empty, initialValue: true, _ =>
        {
            UpdateChildStates();
            NotifyDirty();
        });
        _perfMonitoringToggle.Name = "PerfMonitoringToggle";
        box.AddChild(_perfMonitoringRow);

        (_perfAutoWarnRow, _perfAutoWarnLabel, _perfAutoWarnToggle) = rows.CreateToggleRow(string.Empty, initialValue: true, _ => NotifyDirty());
        _perfAutoWarnToggle.Name = "PerfAutoLogWarningsToggle";
        box.AddChild(_perfAutoWarnRow);

        box.AddChild(new HSeparator());
        box.AddChild(BuildExportCard());
        UpdateChildStates();
        UpdateActionStates();
        return box;
    }

    public void SyncFromDraft(SettingsDraftSnapshot draft)
    {
        _syncing = true;
        try
        {
            _perfMonitoringToggle.ButtonPressed = draft.PerfMonitoringEnabled;
            _perfAutoWarnToggle.ButtonPressed = draft.PerfAutoLogWarnings;
            UpdateChildStates();
            UpdateActionStates();
        }
        finally
        {
            _syncing = false;
        }
    }

    public bool HandleCancelInput() => false;

    public SettingsDraftSnapshot ResetSectionToDefaults(SettingsDraftSnapshot currentDraft, SettingsDraftSnapshot defaultDraft) =>
        currentDraft with
        {
            PerfMonitoringEnabled = defaultDraft.PerfMonitoringEnabled,
            PerfAutoLogWarnings = defaultDraft.PerfAutoLogWarnings
        };

    private SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft) => draft with
    {
        PerfMonitoringEnabled = _perfMonitoringToggle.ButtonPressed,
        PerfAutoLogWarnings = _perfAutoWarnToggle.ButtonPressed
    };

    private void NotifyDirty()
    {
        if (!_syncing && _draft is { HasActiveDraft: true })
        {
            _ = _draft.Update(WriteToDraft);
        }
    }

    public void RefreshLocalizedTexts()
    {
        _monitoringHeader.Text = GameText.Tr(LocalizationKeys.L10n.SettingsSectionDiagnostics);
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _perfMonitoringRow, _perfMonitoringLabel, _perfMonitoringToggle,
            GameText.Tr(LocalizationKeys.L10n.SettingsPerfMonitoring), GameText.Tr(LocalizationKeys.L10n.SettingsTipPerfMonitoring));
        SettingsSectionUiHelpers.SetRowTextAndTooltip(
            _perfAutoWarnRow, _perfAutoWarnLabel, _perfAutoWarnToggle,
            GameText.Tr(LocalizationKeys.L10n.SettingsPerfAutoWarn));

        _exportCardTitle.Text = GameText.Tr(LocalizationKeys.L10n.SettingsDiagExportTitle);
        _exportCardDesc.Text = GameText.Tr(LocalizationKeys.L10n.SettingsDiagExportDesc);
        _exportBundleButton.Text = GameText.Tr(LocalizationKeys.L10n.SettingsDiagExportBtn);
        _openDirButton.Text = GameText.Tr(LocalizationKeys.L10n.SettingsDiagOpenFolder);
        RefreshExportStatus();
    }

    private PanelContainer BuildExportCard()
    {
        var card = new PanelContainer
        {
            Name = "DiagnosticsExportCard",
            ThemeTypeVariation = ThemeVariations.PanelRecessed,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };

        var stack = new VBoxContainer { ThemeTypeVariation = ThemeVariations.VBoxCompact, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        card.AddChild(stack);

        _exportCardTitle = new Label
        {
            Name = "DiagCardTitleLabel",
            ThemeTypeVariation = ThemeVariations.SectionLabel,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _exportCardDesc = new Label
        {
            Name = "DiagCardDescLabel",
            ThemeTypeVariation = ThemeVariations.MutedLabel,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        stack.AddChild(_exportCardTitle);
        stack.AddChild(_exportCardDesc);

        var row = new HBoxContainer { ThemeTypeVariation = ThemeVariations.HBoxCompact, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

        _exportBundleButton = new Button
        {
            Name = "ExportDiagnosticBundleButton",
            ThemeTypeVariation = ThemeVariations.PrimaryButton,
            CustomMinimumSize = new Vector2(168f, 36f)
        };
        _exportBundleButton.Pressed += OnExportPressed;

        _openDirButton = new Button
        {
            Name = "OpenExportDirButton",
            ThemeTypeVariation = ThemeVariations.CompactSecondaryButton,
            CustomMinimumSize = new Vector2(132f, 36f)
        };
        _openDirButton.Pressed += OnOpenFolderPressed;

        row.AddChild(_exportBundleButton);
        row.AddChild(_openDirButton);
        stack.AddChild(row);

        _exportStatusLabel = new Label
        {
            Name = "ExportStatusLabel",
            ThemeTypeVariation = ThemeVariations.MutedLabel,
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        stack.AddChild(_exportStatusLabel);
        return card;
    }

    private void OnExportPressed()
    {
        if (_actions is null || _exportInFlight)
        {
            return;
        }

        if (_actions.ExportBundleAsync is { } exportAsync)
        {
            _exportInFlight = true;
            UpdateActionStates();
            exportAsync(result =>
            {
                _exportInFlight = false;
                HandleExportResult(result);
            });
            return;
        }

        if (_actions.ExportBundle is { } exportSync)
        {
            HandleExportResult(exportSync());
        }
    }

    private void OnOpenFolderPressed() =>
        _actions?.OpenExportFolder?.Invoke(_lastExportedPath ?? string.Empty);

    private void HandleExportResult(SettingsDiagnosticsExportResult result)
    {
        _lastResult = result;
        if (result.Succeeded)
        {
            _lastExportedPath = result.FilePath;
        }

        RefreshExportStatus();
        UpdateActionStates();
    }

    private void UpdateChildStates()
    {
        if (_perfAutoWarnToggle is not null)
        {
            _perfAutoWarnToggle.Disabled = !_perfMonitoringToggle.ButtonPressed;
        }
    }

    private void UpdateActionStates()
    {
        if (_exportBundleButton is not null)
        {
            _exportBundleButton.Disabled = _exportInFlight || (_actions?.ExportBundle is null && _actions?.ExportBundleAsync is null);
        }

        if (_openDirButton is not null)
        {
            _openDirButton.Disabled = _actions?.OpenExportFolder is null;
        }
    }

    private void RefreshExportStatus()
    {
        if (_exportStatusLabel is null)
        {
            return;
        }

        if (_lastResult is not { } result)
        {
            _exportStatusLabel.Visible = false;
            _exportStatusLabel.Text = string.Empty;
            _exportStatusLabel.TooltipText = string.Empty;
            return;
        }

        _exportStatusLabel.Visible = true;
        _exportStatusLabel.Text = result.Succeeded
            ? GameText.Fmt(LocalizationKeys.L10n.SettingsDiagExportOk, result.Message)
            : GameText.Fmt(LocalizationKeys.L10n.SettingsDiagExportFail, result.Message);
        _exportStatusLabel.TooltipText = result.Succeeded ? result.FilePath : result.Message;
    }
}
