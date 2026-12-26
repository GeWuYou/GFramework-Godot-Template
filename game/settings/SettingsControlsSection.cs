using System.Globalization;
using GFramework.Game.Abstractions.Input;
using GFramework.Game.Input;
using GFramework.Godot.Input;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     快捷键重绑设置页签：基于 <see cref="InputBindingStore" /> 与 <see cref="GodotKeyFormatting" />
///     提供草稿隔离重绑、保留键防护、冲突自动互换提示、鼠标侧键与中文输入法物理键回退支持。
/// </summary>
internal sealed class SettingsControlsSection(
    GameSettingsService settings,
    Action<UiCue> playUiCue) : IGameSettingsSection
{
    private readonly Dictionary<string, (Label Label, Button Button)> _rows = new(StringComparer.Ordinal);
    private Dictionary<string, InputBindingDescriptor> _draftOverrides = new(StringComparer.Ordinal);
    private Action _markDirty = static () => { };
    private string? _listeningAction;

    private Label _headerTitle = null!;
    private Button _resetButton = null!;
    private Label _noticeLabel = null!;

    public string SectionId => "controls";
    public int Order => SettingsSectionOrders.Controls;
    public string ResolveTabTitle() => GameText.Tr("l10n.settings.tab_controls");
    internal bool IsListening => _listeningAction is not null;

    public Control BuildContent(Action markDirty)
    {
        _markDirty = markDirty;
        var page = SettingsRowFactory.CreatePageColumn();

        var header = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        header.AddThemeConstantOverride("separation", 12);

        _headerTitle = new Label
        {
            Name = "ControlsHeaderLabel",
            ThemeTypeVariation = "SectionLabel",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center
        };
        _resetButton = new Button
        {
            Name = "ResetKeybindsButton",
            ThemeTypeVariation = "CompactSecondaryButton",
            CustomMinimumSize = new Vector2(132f, 34f)
        };
        _resetButton.Pressed += OnResetKeybindsPressed;

        header.AddChild(_headerTitle);
        header.AddChild(_resetButton);
        page.AddChild(header);

        _noticeLabel = new Label
        {
            Name = "KeybindNoticeLabel",
            ThemeTypeVariation = "MutedLabel",
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        page.AddChild(_noticeLabel);
        page.AddChild(new HSeparator());

        BuildActionRows(page);
        return page;
    }

    public void SyncFromDraft(SettingsDraftSnapshot draft)
    {
        _listeningAction = null;
        _noticeLabel.Visible = false;
        _draftOverrides = new Dictionary<string, InputBindingDescriptor>(draft.KeybindOverrides, StringComparer.Ordinal);
        RefreshKeybindButtons();
    }

    public SettingsDraftSnapshot WriteToDraft(SettingsDraftSnapshot draft) => draft with
    {
        KeybindOverrides = new Dictionary<string, InputBindingDescriptor>(_draftOverrides, StringComparer.Ordinal)
    };

    public void RefreshLocalizedTexts()
    {
        _headerTitle.Text = GameText.Tr("l10n.settings.controls_header");
        _resetButton.Text = GameText.Tr("l10n.settings.controls_reset");
        RefreshKeybindButtons();
    }

    public bool HandleCancelInput()
    {
        if (_listeningAction is null)
        {
            return false;
        }

        _listeningAction = null;
        RefreshKeybindButtons();
        return true;
    }

    public void ResetTransientState()
    {
        if (_listeningAction is null)
        {
            return;
        }

        _listeningAction = null;
        RefreshKeybindButtons();
    }

    /// <summary>在处于监听状态时捕获下一次合法键盘按键或鼠标侧键并应用至草稿。</summary>
    internal bool TryHandleCaptureInput(InputEvent @event)
    {
        if (_listeningAction is null)
        {
            return false;
        }

        if (@event is InputEventMouseButton { Pressed: true } mouse)
        {
            if (mouse.ButtonIndex is MouseButton.Xbutton1 or MouseButton.Xbutton2)
            {
                var descriptor = new InputBindingDescriptor(
                    InputDeviceKind.KeyboardMouse,
                    InputBindingKind.MouseButton,
                    string.Create(CultureInfo.InvariantCulture, $"mouse:{(int)mouse.ButtonIndex}"),
                    GodotKeyFormatting.FormatMouseButton(mouse.ButtonIndex));
                ApplyRebindDescriptor(descriptor);
                return true;
            }

            return false;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } keyEvent)
        {
            return false;
        }

        var key = ResolveEffectiveKey(keyEvent);
        if (key == Key.Escape)
        {
            _listeningAction = null;
            RefreshKeybindButtons();
            playUiCue(UiCue.Back);
            return true;
        }

        if (GodotKeyFormatting.IsModifierKey(key) || GodotKeyFormatting.IsStandardSystemKey(key))
        {
            ShowNotice(GameText.Tr("l10n.settings.keybind_reserved"));
            return true;
        }

        ApplyRebindDescriptor(GodotInputBindingStore.LogicalKey(key));
        return true;
    }

    private void BuildActionRows(VBoxContainer parent)
    {
        foreach (var spec in settings.RebindableActions)
        {
            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 12);

            var label = new Label
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center
            };
            var actionName = spec.ActionName;
            var button = new Button
            {
                Name = $"Keybind_{actionName}",
                ThemeTypeVariation = "SecondaryButton",
                CustomMinimumSize = new Vector2(140f, 34f)
            };
            button.Pressed += () =>
            {
                _listeningAction = string.Equals(_listeningAction, actionName, StringComparison.Ordinal) ? null : actionName;
                RefreshKeybindButtons();
            };

            row.AddChild(label);
            row.AddChild(button);
            parent.AddChild(row);
            _rows[actionName] = (label, button);
        }
    }

    private void ApplyRebindDescriptor(InputBindingDescriptor descriptor)
    {
        var targetAction = _listeningAction!;
        var draftStore = settings.CreateDraftBindingStore(_draftOverrides);
        var result = draftStore.TrySetPrimaryBinding(targetAction, descriptor, swapIfTaken: true);
        _listeningAction = null;

        if (!result.Changed)
        {
            ShowNotice(GameText.Tr("l10n.settings.keybind_reserved"));
            RefreshKeybindButtons();
            return;
        }

        _draftOverrides = new Dictionary<string, InputBindingDescriptor>(draftStore.ExportOverrides(), StringComparer.Ordinal);
        _markDirty();
        playUiCue(UiCue.Click);

        if (result.SwappedActionName is not null)
        {
            var targetName = settings.ResolveActionDisplayName(targetAction);
            var swappedName = settings.ResolveActionDisplayName(result.SwappedActionName);
            var newLabel = GameSettingsService.FormatBindingDescriptor(descriptor);
            var swappedLabel = result.PreviousBinding is { } prev
                ? GameSettingsService.FormatBindingDescriptor(prev)
                : "-";
            ShowNotice(GameText.Fmt("l10n.settings.keybind_swapped", targetName, newLabel, swappedName, swappedLabel));
        }
        else
        {
            _noticeLabel.Visible = false;
        }

        RefreshKeybindButtons();
    }

    private void OnResetKeybindsPressed()
    {
        _listeningAction = null;
        _draftOverrides = new Dictionary<string, InputBindingDescriptor>(StringComparer.Ordinal);
        _markDirty();
        playUiCue(UiCue.Click);
        ShowNotice(GameText.Tr("l10n.settings.controls_reset_done"));
        RefreshKeybindButtons();
    }

    private void ShowNotice(string text)
    {
        _noticeLabel.Text = text;
        _noticeLabel.Visible = true;
    }

    private void RefreshKeybindButtons()
    {
        foreach (var spec in settings.RebindableActions)
        {
            if (!_rows.TryGetValue(spec.ActionName, out var pair))
            {
                continue;
            }

            pair.Label.Text = spec.ResolveLabel();
            if (string.Equals(_listeningAction, spec.ActionName, StringComparison.Ordinal))
            {
                pair.Button.Text = GameText.Tr("l10n.settings.controls_press_key");
                pair.Button.ThemeTypeVariation = "PrimaryButton";
            }
            else
            {
                var label = _draftOverrides.TryGetValue(spec.ActionName, out var bound)
                    ? GameSettingsService.FormatBindingDescriptor(bound)
                    : GodotKeyFormatting.FormatKey(spec.DefaultKey);
                pair.Button.Text = $"[{label}]";
                pair.Button.ThemeTypeVariation = "SecondaryButton";
            }
        }
    }

    private static Key ResolveEffectiveKey(InputEventKey keyEvent)
    {
        if (keyEvent.Keycode is not (Key.None or Key.Unknown))
        {
            return keyEvent.Keycode;
        }

        if (keyEvent.PhysicalKeycode is not (Key.None or Key.Unknown))
        {
            return keyEvent.PhysicalKeycode;
        }

        return keyEvent.KeyLabel;
    }
}
