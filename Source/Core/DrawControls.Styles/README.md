# DrawControls.Styles

Badge and BadgeRibbon add count/overflow, dot, small, status, colorful and ribbon appearances.
Their reusable layout is `DrawingBadgePresenter` in **DrawControls**, and data contracts are
`IDrawingBadge` / `IDrawingBadgeRibbon` in **Core**. Third-party template-only libraries can use these
without referencing Ant Design, or implement their own layout against the interfaces.
`AntDesignBadgeIndicator` supplies only this theme's pulse/fold visuals.

The basic input batch adds Switch, RepeatButton, Thumb, ScrollBar, NumericUpDown, Calendar,
DatePicker/CalendarDatePicker and TimePicker dictionaries, plus CalendarDayButton and TimePickerPresenter parts.
Every interactive control remains lookless without this optional library. All appearances use Brush tokens,
inline ControlTemplates and local Light/Dark state styles. BasedOn dictionaries explicitly include their base
theme dependencies so standalone resource factories work as well as AntDesignResources.
Picker body templates are attached only on first open and retained thereafter; they share the original Scene/Surface.
Calendar day cells have a dedicated single-content-presenter XAML template rather than inheriting the general Button's
left/right slots and class/part rules. Selected, outside-month, today, hover, pressed, disabled, focus and local-theme
appearances remain Brush/resource-driven; applications can still replace the cell template or theme.
See [supported behavior and parts](../DrawControls/README.md#基础输入日期时间与布局控件2026-10-05).

The menu batch adds `DrawingMenu.mxaml`, `DrawingMenuItem.mxaml`, `DrawingContextMenu.mxaml`, `DrawingSeparator.mxaml`, and `DrawingLabel.mxaml`. Each is a control-named ResourceDictionary with inline templates/state styles and shared Brush tokens. MenuFlyout reuses the ContextMenu theme; check/radio markers use the existing vector indicator. Menu templates lend user/source nodes visual positions without taking their ownership. See [menu scope and parts](../DrawControls/README.md#菜单命令与标签).

The second component batch adds `DrawingComboBox.mxaml`, `DrawingExpander.mxaml`, `DrawingSlider.mxaml`, `DrawingProgressBar.mxaml`, and `DrawingTabControl.mxaml`, plus the Popup and generated TabHeader themes. All are merged by `AntDesignResources`; Native and optional Skia use the same Brush-valued templates and local Light/Dark tokens.

The overlay/tree batch adds `DrawingFlyout.mxaml`, `DrawingToolTip.mxaml`, `DrawingTreeView.mxaml`, and `DrawingTreeViewRow.mxaml`. Decorator and Adorner are structural building blocks, not additional implicit chrome.

This optional assembly supplies the default Ant Design-inspired appearance for lookless drawing controls. `DrawControls` itself does not reference this project and does not paint `DrawingButton`, `DrawingTextBox`, or `DrawingContentControl` without a template.

Button outline waves and input focus halos are template-owned `AntDesignInteractionBorder` visuals. Scene-local Drawer, Notification and OverlayMessageBox themes use `AntDesignOverlayBorder` for optional entry motion. Replacing a template removes its animation and subscriptions; reduced motion and local transform values are respected.

Install the appearance on a scene or a smaller subtree with `AntDesignStyles.Attach(root)` and dispose the returned lease when it is no longer needed. `CreateResources()` is available when an application wants to compose the theme resources itself.

Each control's appearance is authored in a single control-named resource dictionary, such as `DrawingButton.mxaml`, `DrawingTextBox.mxaml`, or `DrawingContentControl.mxaml`. The type-keyed `ControlTheme` contains default setters, state styles, and an inline `ControlTemplate` where required. These dictionaries compile into static `Drawing*Resources` factories. `AntDesignResources.mxaml` merges all control dictionaries and supplies Light/Dark brush tokens; `AntDesignStyles.cs` only installs and removes them. Local resources such as `antd.primary` can override a token for one subtree. Applications can replace the type-keyed control theme or a control's `Template` without changing `DrawControls`.

Existing `AntDesign*Theme.Create()` and `AntDesign*Template.Create()` C# entry points remain compatibility wrappers over these dictionaries. There are no separate per-control Theme/Template XAML files or duplicate appearance definitions. External resource includes must use the new control-named paths; old theme/template asset paths are no longer exported.

The content-control template presents borrowed content inside a padded, bordered surface. `Padding`, `Background`, `BorderBrush`, `BorderThickness`, and `CornerRadius` remain styleable on the owner and flow to the presenter through `TemplateBinding`. The owner retains logical content ownership and never paints chrome directly.

`DrawingDataGrid.mxaml`, `DrawingDataGridRow.mxaml`, `DrawingDataGridCell.mxaml`, and `DrawingDataGridColumnHeader.mxaml` provide the table appearance. Cells use an optional lightweight `DrawingDataGridCellPresenter` for direct shaped text; DataTemplate content and DrawingTextBox editors retain the ordinary borrowed-content path. Row selection/hover, current/editing/error cells, disabled state, resize thumbs and local Light/Dark brush resources are authored in XAML. No behavior library dependency on this appearance assembly is introduced.
