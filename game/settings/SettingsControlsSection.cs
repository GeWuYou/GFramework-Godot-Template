using GFramework.Game.Abstractions.Input;
using GFramework.Game.Input;
using GFramework.Game.Setting;
using GFramework.Godot.Audio;
using GFramework.Godot.Generated;
using GFramework.Godot.UI.Settings;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     快捷键重绑设置页签：基于 <see cref="InputBindingDraft" /> 与 <see cref="GodotRebindRow" />
///     提供草稿隔离重绑、保留键防护、冲突自动互换提示、单项及全局恢复默认与键鼠/手柄输入捕获。
/// </summary>
internal sealed class SettingsControlsSection(
    GameSettingsService settings,
    GameAudioService audio) : IGameSettingsSection<SettingsDraftSnapshot>
{
    private readonly List<GodotRebindRow> _rebindRows = [];
    private SettingsDraftController<SettingsDraftSnapshot>? _draft;
    private InputBindingDraft _bindingDraft = null!;
    private string _builtLocale = string.Empty;
    private bool _syncing;

    private Label _headerTitle = null!;
    private Button _resetButton = null!;
    private Label _noticeLabel = null!;
    private VBoxContainer _rowsContainer = null!;

    public string SectionId => "controls";
    public int Order => SettingsSectionOrders.Controls;
    public string Title => GameText.Tr(LocalizationKeys.L10n.SettingsTabControls);
    internal bool IsListening => _rebindRows.Exists(static row => row.IsListening);

    public Control BuildContent(SettingsRowFactory rows, SettingsDraftController<SettingsDraftSnapshot> draft)
    {
        _draft = draft;
        _bindingDraft = settings.CreateInputBindingDraft(settings.InputBindings.Overrides);

        var page = SettingsSectionUiHelpers.CreatePageColumn();
        var header = new HBoxContainer { ThemeTypeVariation = ThemeVariations.HBoxStandard, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

        _headerTitle = rows.CreateSectionHeader(string.Empty);
        _headerTitle.Name = "ControlsHeaderLabel";
        _headerTitle.VerticalAlignment = VerticalAlignment.Center;

        _resetButton = new Button
        {
            Name = "ResetKeybindsButton",
            ThemeTypeVariation = ThemeVariations.CompactSecondaryButton,
            CustomMinimumSize = new Vector2(132f, 34f)
        };
        _resetButton.Pressed += OnResetKeybindsPressed;

        header.AddChild(_headerTitle);
        header.AddChild(_resetButton);
        page.AddChild(header);

        _noticeLabel = new Label
        {
            Name = "KeybindNoticeLabel",
            ThemeTypeVariation = ThemeVariations.MutedLabel,
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        page.AddChild(_noticeLabel);
        page.AddChild(new HSeparator());

        _rowsContainer = SettingsSectionUiHelpers.CreatePageColumn();
        _rowsContainer.Name = "KeybindRowsContainer";
        page.AddChild(_rowsContainer);

        RebuildRebindRows();
        return page;
    }

    public void SyncFromDraft(SettingsDraftSnapshot draft)
    {
        _syncing = true;
        try
        {
            _noticeLabel.Visible = false;
            _bindingDraft = settings.CreateInputBindingDraft(draft.KeybindOverrides);
            RebuildRebindRows();
        }
        finally
        {
            _syncing = false;
        }
    }

    public SettingsDraftSnapshot ResetSectionToDefaults(SettingsDraftSnapshot currentDraft, SettingsDraftSnapshot defaultDraft) =>
        currentDraft with
        {
            KeybindOverrides = new Dictionary<string, InputBindingDescriptor>(defaultDraft.KeybindOverrides, StringComparer.Ordinal)
        };

    private SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft) => draft with
    {
        KeybindOverrides = new Dictionary<string, InputBindingDescriptor>(_bindingDraft.ExportOverrides(), StringComparer.Ordinal)
    };

    public void RefreshLocalizedTexts()
    {
        _headerTitle.Text = GameText.Tr(LocalizationKeys.L10n.SettingsControlsHeader);
        _resetButton.Text = GameText.Tr(LocalizationKeys.L10n.SettingsControlsReset);
        if (!string.Equals(_builtLocale, GameText.CurrentLocale, StringComparison.Ordinal))
        {
            RebuildRebindRows();
        }
        else
        {
            RefreshAllRows();
        }
    }

    public bool HandleCancelInput()
    {
        var cancelled = false;
        for (var i = 0; i < _rebindRows.Count; i++)
        {
            if (_rebindRows[i].IsListening)
            {
                _rebindRows[i].CancelListening();
                cancelled = true;
            }
        }

        return cancelled;
    }

    public void ResetTransientState() => _ = HandleCancelInput();

    private void RebuildRebindRows()
    {
        _rebindRows.Clear();
        foreach (var child in _rowsContainer.GetChildren())
        {
            _rowsContainer.RemoveChild(child);
            child.QueueFree();
        }

        _builtLocale = GameText.CurrentLocale;
        var rowOptions = new GodotRebindRowOptions
        {
            ListeningPromptText = GameText.Tr(LocalizationKeys.L10n.SettingsControlsPressKey),
            ResetButtonText = GameText.Tr(LocalizationKeys.L10n.SettingsControlsReset),
            UnboundText = "-",
            PromptOnConflict = false,
            BindingDisplayFormatter = static desc => $"[{GameSettingsService.FormatBindingDescriptor(desc)}]"
        };

        foreach (var spec in settings.RebindableActions)
        {
            var row = new GodotRebindRow(spec.ActionName, spec.ResolveLabel(), _bindingDraft, rowOptions)
            {
                Name = $"KeybindRow_{spec.ActionName}"
            };
            row.RebindCommitted += (_, args) => OnRowRebindCommitted(row.ActionName, args.Result);
            row.Controller.StateChanged += (_, _) => OnRowStateChanged(row);
            _rowsContainer.AddChild(row);
            _rebindRows.Add(row);
        }

        GodotUiAudioBinder.AttachTree(_rowsContainer, audio);
    }

    private void OnRowRebindCommitted(string actionName, InputRebindResult result)
    {
        if (_syncing)
        {
            return;
        }

        NotifyDirty();
        audio.Play(UiCue.Click);
        if (result.SwappedActionName is not null && result.NewBinding is { } newBinding)
        {
            var targetName = settings.ResolveActionDisplayName(actionName);
            var swappedName = settings.ResolveActionDisplayName(result.SwappedActionName);
            var newLabel = GameSettingsService.FormatBindingDescriptor(newBinding);
            var swappedLabel = result.PreviousBinding is { } prev
                ? GameSettingsService.FormatBindingDescriptor(prev)
                : "-";
            ShowNotice(GameText.Fmt(LocalizationKeys.L10n.SettingsKeybindSwapped, targetName, newLabel, swappedName, swappedLabel));
        }
        else
        {
            _noticeLabel.Visible = false;
        }

        RefreshAllRows();
    }

    private void OnRowStateChanged(GodotRebindRow source)
    {
        if (_syncing)
        {
            return;
        }

        if (source.IsListening)
        {
            for (var i = 0; i < _rebindRows.Count; i++)
            {
                if (!ReferenceEquals(_rebindRows[i], source) && _rebindRows[i].IsListening)
                {
                    _rebindRows[i].CancelListening();
                }
            }

            return;
        }

        if (source.Controller.WasLastAttemptRejected)
        {
            ShowNotice(GameText.Tr(LocalizationKeys.L10n.SettingsKeybindReserved));
            return;
        }

        if (_bindingDraft.HasPendingChanges)
        {
            NotifyDirty();
            RefreshAllRows();
        }
    }

    private void OnResetKeybindsPressed()
    {
        _ = HandleCancelInput();
        _bindingDraft.ResetAll();
        NotifyDirty();
        audio.Play(UiCue.Click);
        ShowNotice(GameText.Tr(LocalizationKeys.L10n.SettingsControlsResetDone));
        RefreshAllRows();
    }

    private void NotifyDirty()
    {
        if (!_syncing && _draft is { HasActiveDraft: true })
        {
            _ = _draft.Update(WriteToDraft);
        }
    }

    private void RefreshAllRows()
    {
        for (var i = 0; i < _rebindRows.Count; i++)
        {
            _rebindRows[i].RefreshDisplay();
        }
    }

    private void ShowNotice(string text)
    {
        _noticeLabel.Text = text;
        _noticeLabel.Visible = true;
    }
}
