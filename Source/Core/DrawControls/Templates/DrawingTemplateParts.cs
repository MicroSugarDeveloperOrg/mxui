namespace MicroSugar.Mxui.DrawControls;

/// <summary>Audited effective contracts. Dispatch is explicit and leaf-first, never reflective or a blind base merge.</summary>
internal static class DrawingTemplateParts
{
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTextBoxParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTextBoxPresenter>("PART_TextPresenter", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingScrollViewer>("PART_ScrollViewer"),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingContentControlParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingContentPresenter>("PART_ContentPresenter", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingAvatarParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingAvatarImagePresenter>("PART_ImagePresenter", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingCarouselParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingCarouselPresenter>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingComboBoxParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTextEditorPart>("PART_EditableTextBox", DrawingTemplatePartRequirement.Conditional, "IsEditable", static owner => ((DrawingComboBox)owner).IsEditable),
        DrawingTemplatePart.Create<IDrawingElement>("PART_SelectionBox", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingListBoxParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingListBoxPresenter>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingScrollViewer>("PART_ScrollViewer"),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTreeViewParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTreeViewPresenter, DrawingListBox>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTreeSelectParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingButton>("PART_DropDownButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingMenuParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingMenuPresenter>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingContextMenuParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingMenuPresenter>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingToolBarParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingToolBarPresenter>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingButton>("PART_OverflowButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingFlyout>("PART_OverflowPopup", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingBorrowedItemsPresenter>("PART_OverflowPresenter", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTabControlParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTabStripPresenter>("PART_TabStrip", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingContentPresenter>("PART_SelectedContentHost", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingCalendarParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingCalendarPresenter>("PART_Days", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingButton>("PART_PreviousButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_NextButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_HeaderButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_TodayButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_ConfirmButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingNumericUpDownParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTextEditorPart>("PART_TextBox", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingButton>("PART_IncreaseButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_DecreaseButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButtonSpinner>("PART_Spinner", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingPickerBaseParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTextEditorPart>("PART_TextBox", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingButton>("PART_DropDownButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingSplitButtonParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingButton>("PART_SecondaryButton", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingBorder>("PART_Container", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingContentPresenter>("PART_ContentPresenter", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingExpanderParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingElement>("PART_Header", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingElement>("PART_ExpandIcon", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingContentPresenter>("PART_ContentPresenter", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingSliderParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingRangePresenter>("PART_Track", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingScrollBarParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingRangePresenter>("PART_Track", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingRepeatButton>("PART_DecreaseButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingRepeatButton>("PART_IncreaseButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingDataGridParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingDataGridPresenter>("PART_DataGridPresenter", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingScrollBar>("PART_HorizontalScrollBar", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingScrollBar>("PART_VerticalScrollBar", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingDataGridColumnHeaderParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingThumb>("PART_ResizeThumb", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingContentPresenter>("PART_ContentPresenter", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_FilterButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingDataGridColumnFilterEditorParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingTextBlock>("PART_Title", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingComboBox>("PART_Operation", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingTextBox>("PART_Value", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingTextBox>("PART_UpperValue", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingTextBlock>("PART_Error", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_Apply", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_Clear", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_Cancel", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingPipsPagerParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingButton>("PART_PreviousButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_NextButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingListBox>("PART_PipsPagerList", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingPaginationParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingPaginationPresenter, DrawingStack>("PART_Pages", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<IDrawingButton>("PART_Previous", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingButton>("PART_Next", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingButton>("PART_Go", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingTextBlock>("PART_Summary", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingListBox>("PART_PageSize", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingNumericUpDown>("PART_Jump", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTimePickerPresenterParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingNumericUpDown, DrawingListBox>("PART_Hour", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingNumericUpDown, DrawingListBox>("PART_Minute", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingNumericUpDown, DrawingListBox>("PART_Second", DrawingTemplatePartRequirement.Conditional, "Owner.UseSeconds", static owner => ((DrawingTimePickerPresenter)owner).Owner?.UseSeconds == true),
        DrawingTemplatePart.Create<DrawingButton>("PART_AcceptButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingToggleButton>("PART_Period", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingListBox>("PART_PeriodList", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_NowButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingHeaderContentControlParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingContentPresenter>("PART_ContentPresenter", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingHeaderContentPresenter>("PART_HeaderPresenter", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingHeaderContentPresenter>("PART_HeaderExtraPresenter", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingHeaderContentPresenter>("PART_CoverPresenter", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingHeaderContentPresenter>("PART_FooterPresenter", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingImagePreviewParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingImagePreviewPresenter>("PART_Viewport", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingMultiSelectParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingMultiSelectPresenter>("PART_SelectionPresenter", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<IDrawingTextEditorPart>("PART_EditableTextBox", DrawingTemplatePartRequirement.Conditional, "IsSearchEnabled", static owner => ((DrawingMultiSelect)owner).IsSearchEnabled),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingOverlayMessageBoxParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingButton>("PART_OkButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_CancelButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_YesButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_NoButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingOverlayPopupParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingButton>("PART_CloseButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingSegmentedParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingSegmentedPresenter>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingSpinParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingSpinPresenter>("PART_IndicatorPresenter", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingSpinPresenter>("PART_DescriptionPresenter", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingStepsParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingStepsPresenter>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTextMagnifierParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTextMagnifierPresenter>("PART_MagnifierPresenter", DrawingTemplatePartRequirement.Required),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTextSelectionToolbarParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingButton>("PART_CopyButton", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingButton>("PART_SelectAllButton", DrawingTemplatePartRequirement.Required),
        DrawingTemplatePart.Create<DrawingButton>("PART_CutButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_PasteButton", DrawingTemplatePartRequirement.Optional),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTimelineParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTimelinePresenter>("PART_ItemsPresenter", DrawingTemplatePartRequirement.Required),
    });
    private static readonly IReadOnlyList<DrawingTemplatePart> DrawingTransitionContentControlParts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTransitionLayer>("PART_OutgoingPresenter", DrawingTemplatePartRequirement.Optional),
    });
    internal static IReadOnlyList<DrawingTemplatePart> For(DrawingTemplatedControl control) => control switch
    {
        DrawingTabHeader => Array.AsReadOnly(new[] {
            DrawingTemplatePart.Create<DrawingContentPresenter>("PART_ContentPresenter", DrawingTemplatePartRequirement.Optional),
            DrawingTemplatePart.Create<DrawingButton>("PART_CloseButton", DrawingTemplatePartRequirement.Optional) }),
        DrawingHeaderContentControl => DrawingHeaderContentControlParts,
        DrawingImagePreview => DrawingImagePreviewParts,
        DrawingMultiSelect => DrawingMultiSelectParts,
        DrawingOverlayMessageBox => DrawingOverlayMessageBoxParts,
        DrawingOverlayPopup => DrawingOverlayPopupParts,
        DrawingSegmented => DrawingSegmentedParts,
        DrawingSoftKeyboard => Array.AsReadOnly(new[] { DrawingTemplatePart.Create<IDrawingSoftKeyboardPresenter>("PART_KeyboardPresenter", DrawingTemplatePartRequirement.Required) }),
        DrawingSpin => DrawingSpinParts,
        DrawingSteps => DrawingStepsParts,
        DrawingTextMagnifier => DrawingTextMagnifierParts,
        DrawingTextSelectionToolbar => DrawingTextSelectionToolbarParts,
        DrawingTimeline => DrawingTimelineParts,
        DrawingTransitionContentControl => DrawingTransitionContentControlParts,
        DrawingTag => Array.Empty<DrawingTemplatePart>(),
        DrawingTextBox => DrawingTextBoxParts,
        DrawingComboBox => DrawingComboBoxParts,
        DrawingTreeView => DrawingTreeViewParts,
        DrawingTreeSelect => DrawingTreeSelectParts,
        DrawingMenu => DrawingMenuParts,
        DrawingContextMenu => DrawingContextMenuParts,
        DrawingToolBar => DrawingToolBarParts,
        DrawingTabControl => DrawingTabControlParts,
        DrawingCalendar => DrawingCalendarParts,
        DrawingNumericUpDown => DrawingNumericUpDownParts,
        DrawingPickerBase => DrawingPickerBaseParts,
        DrawingSplitButton => DrawingSplitButtonParts,
        DrawingExpander => DrawingExpanderParts,
        DrawingScrollBar => DrawingScrollBarParts,
        DrawingSlider => DrawingSliderParts,
        DrawingDataGrid => DrawingDataGridParts,
        DrawingDataGridColumnHeader => DrawingDataGridColumnHeaderParts,
        DrawingDataGridColumnFilterEditor => DrawingDataGridColumnFilterEditorParts,
        DrawingPagination => DrawingPaginationParts,
        DrawingPipsPager => DrawingPipsPagerParts,
        DrawingTimePickerPresenter => DrawingTimePickerPresenterParts,
        DrawingAvatar => DrawingAvatarParts,
        DrawingCarousel => DrawingCarouselParts,
        DrawingContentControl => DrawingContentControlParts,
        DrawingListBox => DrawingListBoxParts,
        _ => Array.Empty<DrawingTemplatePart>()
    };
}
