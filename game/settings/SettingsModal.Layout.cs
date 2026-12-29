using GFramework.Godot.Generated;
using GFramework.Godot.UI;
using Godot;
using TemplateGame.Audio;
using TemplateGame.Localization;

namespace TemplateGame.Settings;

/// <summary>
///     <see cref="SettingsModal" /> 的弹窗视觉骨架构建、分类页签挂载、本地化刷新与视口自适应尺寸约束分支。
/// </summary>
internal sealed partial class SettingsModal
{
    private void BuildUi()
    {
        _built = true;
        Name = "SettingsModal";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var center = new CenterContainer { Name = "SettingsCenter", MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        _card = new PanelContainer
        {
            Name = "SettingsCard",
            ThemeTypeVariation = "PanelElevated",
            CustomMinimumSize = IdealCardSize,
            MouseFilter = MouseFilterEnum.Stop
        };
        center.AddChild(_card);

        var root = new VBoxContainer
        {
            ThemeTypeVariation = "VBoxStandard",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _card.AddChild(root);

        _titleLabel = new Label
        {
            Name = "SettingsTitle",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "TitleLabel"
        };
        root.AddChild(_titleLabel);

        _tabBarRow = new HBoxContainer
        {
            Name = "SettingsTabBarRow",
            ThemeTypeVariation = "HBoxTight",
            Alignment = BoxContainer.AlignmentMode.Center
        };
        root.AddChild(_tabBarRow);

        _tabBodyPanel = new PanelContainer
        {
            Name = "SettingsTabBodyPanel",
            ThemeTypeVariation = "PanelRecessed",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddChild(_tabBodyPanel);

        BuildTabs();
        BuildFooter(root);
        BindViewportSizing();
    }

    private void BuildTabs()
    {
        _tabButtons.Clear();
        _tabPages.Clear();
        for (var i = 0; i < _sections.Count; i++)
        {
            var idx = i;
            var section = _sections[i];
            var tabButton = new Button
            {
                Name = $"SettingsTab_{section.SectionId}",
                ToggleMode = true,
                ThemeTypeVariation = "SegmentedButton",
                CustomMinimumSize = new Vector2(104f, 36f),
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            tabButton.Pressed += () => SelectTab(idx);
            _tabBarRow.AddChild(tabButton);
            _tabButtons.Add(tabButton);

            var page = WrapScrollPage(section.BuildContent(_rowFactory, OnSectionDirty), $"SettingsPage_{section.SectionId}");
            _tabBodyPanel.AddChild(page);
            _tabPages.Add(page);
        }
    }

    private void BuildFooter(VBoxContainer parent)
    {
        var row = new HBoxContainer
        {
            Name = "SettingsFooter",
            ThemeTypeVariation = "HBoxStandard",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        parent.AddChild(row);

        _resetAllButton = new Button
        {
            Name = "SettingsResetAllButton",
            ThemeTypeVariation = "SecondaryButton",
            CustomMinimumSize = new Vector2(138f, 38f)
        };
        _resetAllButton.Pressed += OnResetAllPressed;

        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };

        _closeButton = new Button
        {
            Name = "SettingsCloseButton",
            ThemeTypeVariation = "SecondaryButton",
            CustomMinimumSize = new Vector2(120f, 38f)
        };
        _closeButton.Pressed += OnCloseButtonPressed;

        _applyButton = new Button
        {
            Name = "SettingsSaveButton",
            ThemeTypeVariation = "PrimaryButton",
            CustomMinimumSize = new Vector2(128f, 38f)
        };
        _applyButton.Pressed += OnApplyPressed;

        row.AddChild(_resetAllButton);
        row.AddChild(spacer);
        row.AddChild(_closeButton);
        row.AddChild(_applyButton);
    }

    private static ScrollContainer WrapScrollPage(Control content, string name)
    {
        var scroll = new ScrollContainer
        {
            Name = name,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            ClipContents = true
        };
        var margin = new MarginContainer
        {
            ThemeTypeVariation = "SettingsPageMargin",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        margin.AddChild(content);
        scroll.AddChild(margin);
        return scroll;
    }

    private void BindViewportSizing()
    {
        Resized += ClampCardToViewport;
        _viewport = GetViewport();
        if (_viewport is not null)
        {
            _viewport.SizeChanged += ClampCardToViewport;
        }

        ClampCardToViewport();
    }

    private void ClampCardToViewport()
    {
        if (!_built || !IsInsideTree())
        {
            return;
        }

        var viewportSize = Size.X > 0f && Size.Y > 0f ? Size : GetViewportRect().Size;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
        {
            return;
        }

        var targetW = MathF.Min(IdealCardSize.X, MathF.Max(520f, viewportSize.X - ViewportMargin));
        var targetH = MathF.Min(IdealCardSize.Y, MathF.Max(420f, viewportSize.Y - ViewportMargin));
        _card.CustomMinimumSize = new Vector2(targetW, targetH);
        _tabBodyPanel.CustomMinimumSize = new Vector2(0f, MathF.Max(220f, targetH - 214f));
    }

    private void RefreshLocalizedTexts()
    {
        if (!_built)
        {
            return;
        }

        _titleLabel.Text = GameText.Tr(LocalizationKeys.L10n.CommonSettingsTitle);
        for (var i = 0; i < _sections.Count; i++)
        {
            _tabButtons[i].Text = _sections[i].ResolveTabTitle();
            _sections[i].RefreshLocalizedTexts();
        }

        _resetAllButton.Text = _confirmResetPending
            ? GameText.Tr(LocalizationKeys.L10n.SettingsResetAllConfirm)
            : GameText.Tr(LocalizationKeys.L10n.SettingsResetAll);
        _closeButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnClose);
        _applyButton.Text = GameText.Tr(LocalizationKeys.L10n.CommonBtnSave);
    }

    private GodotConfirmDialogOptions CreateUnsavedDialogOptions() => new()
    {
        MinWidth = 460f,
        MaxWidth = 560f,
        ConfirmDebounceMs = 300,
        PanelThemeTypeVariation = "PanelElevated",
        TitleThemeTypeVariation = "SectionLabel",
        MessageThemeTypeVariation = string.Empty,
        ConfirmButtonThemeTypeVariation = "PrimaryButton",
        SecondaryButtonThemeTypeVariation = "DangerButton",
        CancelButtonThemeTypeVariation = "SecondaryButton",
        AudioCuePlayer = _audio,
        OpenCueId = GameAudioService.UiClick,
        ConfirmCueId = GameAudioService.UiClick,
        CancelCueId = GameAudioService.UiBack
    };
}
