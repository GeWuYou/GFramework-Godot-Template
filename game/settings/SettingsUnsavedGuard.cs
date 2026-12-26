using GFramework.Godot.Audio;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     设置未保存改动三态确认守卫浮层（保存并关闭 / 放弃更改 / 继续编辑），采用纯 <see cref="Control" /> 实现以避免破坏全屏聚焦。
/// </summary>
internal sealed partial class SettingsUnsavedGuard : Control
{
    private PanelContainer _card = null!;
    private Label _titleLabel = null!;
    private Label _bodyLabel = null!;
    private Button _cancelButton = null!;
    private Button _discardButton = null!;
    private Button _saveButton = null!;

    private Action? _onSaveAndClose;
    private Action? _onDiscard;
    private Action? _onCancel;

    internal Button SaveButtonForTest => _saveButton;
    internal Button DiscardButtonForTest => _discardButton;
    internal Button CancelButtonForTest => _cancelButton;

    /// <inheritdoc />
    public override void _Ready()
    {
        Name = "SettingsUnsavedGuard";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var scrim = new ColorRect
        {
            Name = "UnsavedGuardScrim",
            Color = new Color(0.02f, 0.03f, 0.05f, 0.72f),
            MouseFilter = MouseFilterEnum.Stop
        };
        scrim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(scrim);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        _card = new PanelContainer
        {
            Name = "UnsavedGuardCard",
            ThemeTypeVariation = "PanelElevated",
            CustomMinimumSize = new Vector2(460f, 0f),
            MouseFilter = MouseFilterEnum.Stop
        };
        center.AddChild(_card);

        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 14);
        _card.AddChild(column);

        _titleLabel = new Label
        {
            Name = "UnsavedGuardTitle",
            ThemeTypeVariation = "SectionLabel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        column.AddChild(_titleLabel);

        _bodyLabel = new Label
        {
            Name = "UnsavedGuardBody",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        column.AddChild(_bodyLabel);

        var buttons = new HBoxContainer
        {
            Name = "UnsavedGuardButtons",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End
        };
        buttons.AddThemeConstantOverride("separation", 10);

        _cancelButton = CreateActionButton("UnsavedGuardCancelButton", "SecondaryButton", OnCancelPressed);
        _discardButton = CreateActionButton("UnsavedGuardDiscardButton", "DangerButton", OnDiscardPressed);
        _saveButton = CreateActionButton("UnsavedGuardSaveButton", "PrimaryButton", OnSavePressed);
        buttons.AddChild(_cancelButton);
        buttons.AddChild(_discardButton);
        buttons.AddChild(_saveButton);
        column.AddChild(buttons);

        RefreshLocalizedTexts();
    }

    /// <summary>展示未保存改动确认弹窗并绑定三个动作回调。</summary>
    internal void Open(Action onSaveAndClose, Action onDiscard, Action onCancel, GameAudioService? audio)
    {
        _onSaveAndClose = onSaveAndClose;
        _onDiscard = onDiscard;
        _onCancel = onCancel;
        RefreshLocalizedTexts();
        Visible = true;
        MoveToFront();
        if (audio is not null)
        {
            GodotUiAudioBinder.AttachTree(this, audio);
            audio.Play(UiCue.Click);
        }

        _ = GodotUiMotion.AnimatePopup(_card);
        _saveButton.GrabFocus();
    }

    /// <summary>静默收起确认弹窗。</summary>
    internal void Dismiss() => Visible = false;

    /// <summary>刷新多语言标题、说明与按钮文案。</summary>
    internal void RefreshLocalizedTexts()
    {
        if (!IsInsideTree())
        {
            return;
        }

        _titleLabel.Text = GameText.Tr("l10n.settings.unsaved_title");
        _bodyLabel.Text = GameText.Tr("l10n.settings.unsaved_body");
        _cancelButton.Text = GameText.Tr("l10n.settings.unsaved_keep_editing");
        _discardButton.Text = GameText.Tr("l10n.settings.unsaved_discard");
        _saveButton.Text = GameText.Tr("l10n.settings.unsaved_save_close");
    }

    private static Button CreateActionButton(string name, string variation, Action onPressed)
    {
        var button = new Button
        {
            Name = name,
            ThemeTypeVariation = variation,
            CustomMinimumSize = new Vector2(116f, 36f)
        };
        button.Pressed += onPressed;
        return button;
    }

    private void OnCancelPressed()
    {
        Visible = false;
        _onCancel?.Invoke();
    }

    private void OnDiscardPressed()
    {
        Visible = false;
        _onDiscard?.Invoke();
    }

    private void OnSavePressed()
    {
        Visible = false;
        _onSaveAndClose?.Invoke();
    }
}
