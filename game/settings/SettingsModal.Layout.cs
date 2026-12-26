using Godot;

namespace TemplateGame.Settings;

/// <summary>
///     <see cref="SettingsModal" /> 的弹窗视觉骨架构建、分类页签挂载与视口自适应尺寸约束分支。
/// </summary>
internal sealed partial class SettingsModal
{
    private void BuildUi()
    {
        _built = true;
        Name = "SettingsModal";
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var dimmer = new ColorRect
        {
            Name = "SettingsDimmer",
            Color = new Color(0.02f, 0.03f, 0.05f, 0.78f),
            MouseFilter = MouseFilterEnum.Stop
        };
        dimmer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dimmer);

        var center = new CenterContainer { Name = "SettingsCenter", MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        _card = new PanelContainer
        {
            Name = "SettingsCard",
            ThemeTypeVariation = "PanelElevated",
            CustomMinimumSize = IdealCardSize
        };
        center.AddChild(_card);

        var root = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 12);
        _card.AddChild(root);

        _titleLabel = new Label
        {
            Name = "SettingsTitle",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "TitleLabel"
        };
        root.AddChild(_titleLabel);

        _tabBarRow = new HBoxContainer { Name = "SettingsTabBarRow", Alignment = BoxContainer.AlignmentMode.Center };
        _tabBarRow.AddThemeConstantOverride("separation", 8);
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

        _unsavedGuard = new SettingsUnsavedGuard();
        AddChild(_unsavedGuard);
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

            var page = WrapScrollPage(section.BuildContent(OnSectionDirty), $"SettingsPage_{section.SectionId}");
            _tabBodyPanel.AddChild(page);
            _tabPages.Add(page);
        }
    }

    private void BuildFooter(VBoxContainer parent)
    {
        var row = new HBoxContainer { Name = "SettingsFooter", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 12);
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
        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_right", 20);
        margin.AddThemeConstantOverride("margin_bottom", 16);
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
}
