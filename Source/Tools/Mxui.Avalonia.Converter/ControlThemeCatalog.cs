using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>
/// Emits standalone Scheme-A ControlThemes (&lt;ControlTheme&gt; + &lt;ControlTemplate&gt;) built strictly from
/// MicroSugar.Mxui.DrawControls primitives and presenters, with zero dependency on DrawControls.Styles.
/// </summary>
internal static class ControlThemeCatalog
{
    private static readonly XNamespace ResourcesNs = "urn:mxui:drawing-resources";
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    /// Generates a self-contained ResourceDictionary defining implicit ControlThemes for Mxui.DrawControls
    /// templated controls so any converted theme library operates standalone without DrawControls.Styles.
    /// </summary>
    public static XDocument CreateResourceDictionary()
    {
        const string xaml = """
<ResourceDictionary xmlns="urn:mxui:drawing-resources"
                    xmlns:d="using:MicroSugar.Mxui.DrawControls"
                    xmlns:m="using:MicroSugar.Mxui.Media"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <!-- Standalone lookless ControlThemes built strictly from Mxui.DrawControls (Scheme A). -->

  <ControlTemplate x:Key="LooklessPlainButtonTemplate" TargetType="{x:Type d:DrawingButton}">
    <d:DrawingContentPresenter Content="{TemplateBinding Content}"
                               ContentTemplate="{TemplateBinding ContentTemplate}"
                               Foreground="{TemplateBinding Foreground}"
                               Padding="{TemplateBinding Padding}"
                               HorizontalContentAlignment="Center"
                               VerticalContentAlignment="Center" />
  </ControlTemplate>

  <ControlTemplate x:Key="LooklessEditorTemplate" TargetType="{x:Type d:DrawingTextBox}">
    <d:DrawingTextBoxPresenter ClipToBounds="False" />
  </ControlTemplate>

  <ControlTemplate x:Key="ScrollBarDecreaseArrowTemplate" TargetType="{x:Type d:DrawingRepeatButton}">
    <d:DrawingScrollBarArrowPresenter IsDecrease="True" />
  </ControlTemplate>

  <ControlTemplate x:Key="ScrollBarIncreaseArrowTemplate" TargetType="{x:Type d:DrawingRepeatButton}">
    <d:DrawingScrollBarArrowPresenter />
  </ControlTemplate>

  <!-- DrawingContentControl / DrawingLabel / DrawingPopup / DrawingFlyout / DrawingToolTip -->
  <ControlTheme x:Key="{x:Type d:DrawingContentControl}" TargetType="{x:Type d:DrawingContentControl}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                   Background="{TemplateBinding Background}"
                                   Foreground="{TemplateBinding Foreground}"
                                   BorderBrush="{TemplateBinding BorderBrush}"
                                   BorderThickness="{TemplateBinding BorderThickness}"
                                   CornerRadius="{TemplateBinding CornerRadius}"
                                   Padding="{TemplateBinding Padding}"
                                   Content="{TemplateBinding Content}"
                                   ContentTemplate="{TemplateBinding ContentTemplate}"
                                   HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                   VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingLabel}" TargetType="{x:Type d:DrawingLabel}" BasedOn="{StaticResource {x:Type d:DrawingContentControl}}" />

  <ControlTheme x:Key="{x:Type d:DrawingPopup}" TargetType="{x:Type d:DrawingPopup}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="8" />
    <Setter Property="Padding" Value="8" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     Content="{TemplateBinding Content}"
                                     ContentTemplate="{TemplateBinding ContentTemplate}"
                                     Foreground="{TemplateBinding Foreground}"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingFlyout}" TargetType="{x:Type d:DrawingFlyout}" BasedOn="{StaticResource {x:Type d:DrawingPopup}}" />
  <ControlTheme x:Key="{x:Type d:DrawingToolTip}" TargetType="{x:Type d:DrawingToolTip}" BasedOn="{StaticResource {x:Type d:DrawingPopup}}">
    <Setter Property="Padding" Value="8,6" />
    <Setter Property="CornerRadius" Value="6" />
  </ControlTheme>

  <!-- DrawingButton family -->
  <ControlTheme x:Key="{x:Type d:DrawingButton}" TargetType="{x:Type d:DrawingButton}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="FocusIndicatorBrush" Value="#3B82F6" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Padding" Value="12,6" />
    <Setter Property="HorizontalContentAlignment" Value="Center" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid ClipToBounds="False">
          <d:DrawingBorder x:Name="PART_Container"
                           IsHitTestVisible="False"
                           Background="{TemplateBinding Background}"
                           BorderBrush="{TemplateBinding BorderBrush}"
                           BorderThickness="{TemplateBinding BorderThickness}"
                           CornerRadius="{TemplateBinding CornerRadius}"
                           Padding="{TemplateBinding Padding}">
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                       RecognizesAccessKey="True"
                                       Content="{TemplateBinding Content}"
                                       ContentTemplate="{TemplateBinding ContentTemplate}"
                                       Foreground="{TemplateBinding Foreground}"
                                       HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                       VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          </d:DrawingBorder>
          <d:DrawingFocusAdorner x:Name="PART_FocusAdorner"
                                 Opacity="0"
                                 Offset="2"
                                 BorderThickness="2"
                                 BorderBrush="{TemplateBinding FocusIndicatorBrush}"
                                 CornerRadius="{TemplateBinding CornerRadius}" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:focus-visible /template/ d|DrawingFocusAdorner#PART_FocusAdorner">
      <Setter Property="Opacity" Value="1" />
    </Style>
    <Style Selector="^:disabled">
      <Setter Property="Cursor" Value="No" />
      <Setter Property="Opacity" Value="0.5" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingToggleButton}" TargetType="{x:Type d:DrawingToggleButton}" BasedOn="{StaticResource {x:Type d:DrawingButton}}" />
  <ControlTheme x:Key="{x:Type d:DrawingRepeatButton}" TargetType="{x:Type d:DrawingRepeatButton}" BasedOn="{StaticResource {x:Type d:DrawingButton}}" />
  <ControlTheme x:Key="{x:Type d:DrawingDropDownButton}" TargetType="{x:Type d:DrawingDropDownButton}" BasedOn="{StaticResource {x:Type d:DrawingButton}}" />
  <ControlTheme x:Key="{x:Type d:DrawingHyperlinkButton}" TargetType="{x:Type d:DrawingHyperlinkButton}" BasedOn="{StaticResource {x:Type d:DrawingButton}}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="BorderBrush" Value="Transparent" />
    <Setter Property="BorderThickness" Value="0" />
    <Setter Property="Padding" Value="2,0" />
  </ControlTheme>
  <ControlTheme x:Key="{x:Type d:DrawingPaginationPageButton}" TargetType="{x:Type d:DrawingPaginationPageButton}" BasedOn="{StaticResource {x:Type d:DrawingButton}}">
    <Setter Property="MinWidth" Value="32" />
    <Setter Property="Height" Value="32" />
    <Setter Property="Padding" Value="6,0" />
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingSplitButton}" TargetType="{x:Type d:DrawingSplitButton}" BasedOn="{StaticResource {x:Type d:DrawingButton}}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid ColumnDefinitions="*,Auto" ClipToBounds="False">
          <d:DrawingBorder x:Name="PART_Container"
                           Background="{TemplateBinding Background}"
                           BorderBrush="{TemplateBinding BorderBrush}"
                           BorderThickness="{TemplateBinding BorderThickness}"
                           CornerRadius="{TemplateBinding CornerRadius}"
                           Padding="{TemplateBinding Padding}"
                           IsHitTestVisible="False">
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                       RecognizesAccessKey="True"
                                       Content="{TemplateBinding Content}"
                                       ContentTemplate="{TemplateBinding ContentTemplate}"
                                       Foreground="{TemplateBinding Foreground}"
                                       HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                       VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          </d:DrawingBorder>
          <d:DrawingButton x:Name="PART_SecondaryButton"
                           DrawingGrid.Column="1"
                           Theme="{x:Null}"
                           Template="{StaticResource LooklessPlainButtonTemplate}"
                           Width="28"
                           Padding="0"
                           Content="&#x25BE;"
                           Foreground="{TemplateBinding Foreground}" />
          <d:DrawingFocusAdorner x:Name="PART_FocusAdorner"
                                 DrawingGrid.ColumnSpan="2"
                                 Opacity="0"
                                 Offset="2"
                                 BorderThickness="2"
                                 BorderBrush="{TemplateBinding FocusIndicatorBrush}"
                                 CornerRadius="{TemplateBinding CornerRadius}" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingCheckBox / DrawingRadioButton / DrawingSwitch -->
  <ControlTheme x:Key="{x:Type d:DrawingCheckBox}" TargetType="{x:Type d:DrawingCheckBox}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="FocusIndicatorBrush" Value="#3B82F6" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="4" />
    <Setter Property="Height" Value="32" />
    <Setter Property="Padding" Value="0" />
    <Setter Property="HorizontalContentAlignment" Value="Left" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid ColumnDefinitions="24,*" IsHitTestVisible="False">
          <d:DrawingCheckIndicator x:Name="PART_Indicator"
                                   Width="16"
                                   Height="16"
                                   VerticalAlignment="Center"
                                   CornerRadius="{TemplateBinding CornerRadius}"
                                   IsRound="False"
                                   IsChecked="{TemplateBinding IsChecked}"
                                   Background="{TemplateBinding Background}"
                                   Foreground="White"
                                   BorderBrush="{TemplateBinding BorderBrush}"
                                   BorderThickness="{TemplateBinding BorderThickness}" />
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     DrawingGrid.Column="1"
                                     RecognizesAccessKey="True"
                                     Foreground="{TemplateBinding Foreground}"
                                     Padding="{TemplateBinding Padding}"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          <d:DrawingFocusAdorner x:Name="PART_FocusAdorner"
                                 Opacity="0"
                                 IsInset="True"
                                 Width="16"
                                 Height="16"
                                 HorizontalAlignment="Left"
                                 VerticalAlignment="Center"
                                 BorderThickness="1"
                                 BorderBrush="{TemplateBinding FocusIndicatorBrush}"
                                 CornerRadius="{TemplateBinding CornerRadius}" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:focus-visible /template/ d|DrawingFocusAdorner#PART_FocusAdorner">
      <Setter Property="Opacity" Value="1" />
    </Style>
    <Style Selector="^:disabled">
      <Setter Property="Cursor" Value="No" />
      <Setter Property="Opacity" Value="0.5" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingRadioButton}" TargetType="{x:Type d:DrawingRadioButton}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="FocusIndicatorBrush" Value="#3B82F6" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="8" />
    <Setter Property="Height" Value="32" />
    <Setter Property="HorizontalContentAlignment" Value="Left" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid ColumnDefinitions="24,*" IsHitTestVisible="False">
          <d:DrawingCheckIndicator x:Name="PART_Indicator"
                                   Width="16"
                                   Height="16"
                                   VerticalAlignment="Center"
                                   CornerRadius="8"
                                   IsRound="True"
                                   IsChecked="{TemplateBinding IsChecked}"
                                   Background="{TemplateBinding Background}"
                                   Foreground="{TemplateBinding BorderBrush}"
                                   BorderBrush="{TemplateBinding BorderBrush}"
                                   BorderThickness="{TemplateBinding BorderThickness}" />
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     DrawingGrid.Column="1"
                                     RecognizesAccessKey="True"
                                     Foreground="{TemplateBinding Foreground}"
                                     Padding="{TemplateBinding Padding}"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          <d:DrawingFocusAdorner x:Name="PART_FocusAdorner"
                                 Opacity="0"
                                 IsInset="True"
                                 Width="16"
                                 Height="16"
                                 HorizontalAlignment="Left"
                                 VerticalAlignment="Center"
                                 BorderThickness="1"
                                 BorderBrush="{TemplateBinding FocusIndicatorBrush}"
                                 CornerRadius="8" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:focus-visible /template/ d|DrawingFocusAdorner#PART_FocusAdorner">
      <Setter Property="Opacity" Value="1" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingSwitch}" TargetType="{x:Type d:DrawingSwitch}">
    <Setter Property="MinWidth" Value="44" />
    <Setter Property="Height" Value="22" />
    <Setter Property="CornerRadius" Value="11" />
    <Setter Property="Background" Value="#D4D4D8" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="FocusIndicatorBrush" Value="#3B82F6" />
    <Setter Property="HorizontalAlignment" Value="Left" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingDockPanel>
          <d:DrawingContentPresenter x:Name="PART_Content"
                                     d:DrawingDockPanel.Dock="Right"
                                     Content="{TemplateBinding Content}"
                                     ContentTemplate="{TemplateBinding ContentTemplate}"
                                     Foreground="{TemplateBinding Foreground}"
                                     Margin="8,0,0,0"
                                     VerticalContentAlignment="Center" />
          <d:DrawingGrid MinWidth="{TemplateBinding MinWidth}">
            <d:DrawingBorder x:Name="PART_Rail"
                             Background="{TemplateBinding Background}"
                             CornerRadius="{TemplateBinding CornerRadius}"
                             IsHitTestVisible="False" />
            <d:DrawingSwitchPresenter x:Name="PART_Switch"
                                      ThumbBrush="White"
                                      IsChecked="{TemplateBinding IsChecked}"
                                      CornerRadius="{TemplateBinding CornerRadius}" />
            <d:DrawingFocusAdorner x:Name="PART_FocusAdorner"
                                   Opacity="0"
                                   IsInset="False"
                                   Offset="2"
                                   BorderThickness="2"
                                   BorderBrush="{TemplateBinding FocusIndicatorBrush}"
                                   CornerRadius="{TemplateBinding CornerRadius}" />
          </d:DrawingGrid>
        </d:DrawingDockPanel>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:empty /template/ d|DrawingContentPresenter#PART_Content">
      <Setter Property="IsVisible" Value="False" />
    </Style>
    <Style Selector="^:focus-visible /template/ d|DrawingFocusAdorner#PART_FocusAdorner">
      <Setter Property="Opacity" Value="1" />
    </Style>
    <Style Selector="^:disabled">
      <Setter Property="Cursor" Value="No" />
      <Setter Property="Opacity" Value="0.5" />
    </Style>
  </ControlTheme>

  <!-- DrawingTextBox -->
  <ControlTheme x:Key="{x:Type d:DrawingTextBox}" TargetType="{x:Type d:DrawingTextBox}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="CaretBrush" Value="#18181B" />
    <Setter Property="SelectionBrush" Value="#3B82F6" />
    <Setter Property="PlaceholderBrush" Value="#A1A1AA" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Padding" Value="10,4" />
    <Setter Property="Height" Value="32" />
    <Setter Property="Cursor" Value="IBeam" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingGrid ColumnDefinitions="*,Auto,Auto" ColumnSpacing="4">
            <d:DrawingTextBoxPresenter x:Name="PART_TextPresenter" ClipToBounds="False" />
            <d:DrawingButton x:Name="PART_ClearButton"
                             DrawingGrid.Column="1"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             Width="16"
                             Height="16"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding PlaceholderBrush}"
                             Focusable="False"
                             Cursor="Hand"
                             IsVisible="False"
                             VerticalAlignment="Center"
                             Content="&#x00D7;" />
            <d:DrawingButton x:Name="PART_RevealButton"
                             DrawingGrid.Column="2"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             Width="16"
                             Height="16"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding PlaceholderBrush}"
                             Focusable="False"
                             Cursor="Hand"
                             IsVisible="False"
                             VerticalAlignment="Center"
                             Content="&#x25CF;" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:disabled">
      <Setter Property="Cursor" Value="No" />
    </Style>
  </ControlTheme>

  <!-- DrawingSlider / DrawingProgressBar / DrawingScrollBar -->
  <ControlTheme x:Key="{x:Type d:DrawingSlider}" TargetType="{x:Type d:DrawingSlider}">
    <Setter Property="Background" Value="#E4E4E7" />
    <Setter Property="Foreground" Value="#3B82F6" />
    <Setter Property="Height" Value="32" />
    <Setter Property="MinWidth" Value="120" />
    <Setter Property="CornerRadius" Value="4" />
    <Setter Property="IsMoveToPointEnabled" Value="True" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingRangePresenter x:Name="PART_Track"
                               Background="{TemplateBinding Background}"
                               Foreground="{TemplateBinding Foreground}"
                               ThumbBrush="{TemplateBinding Foreground}"
                               CornerRadius="{TemplateBinding CornerRadius}" />
      </ControlTemplate>
    </Setter>
    <Style Selector="^:vertical">
      <Setter Property="Width" Value="32" />
      <Setter Property="Height" Value="160" />
      <Setter Property="MinWidth" Value="0" />
    </Style>
    <Style Selector="^:disabled">
      <Setter Property="Cursor" Value="No" />
      <Setter Property="Opacity" Value="0.5" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingProgressBar}" TargetType="{x:Type d:DrawingProgressBar}">
    <Setter Property="Background" Value="#E4E4E7" />
    <Setter Property="Foreground" Value="#3B82F6" />
    <Setter Property="CornerRadius" Value="4" />
    <Setter Property="MinWidth" Value="120" />
    <Setter Property="Height" Value="8" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingRangePresenter x:Name="PART_Track"
                               Background="{TemplateBinding Background}"
                               Foreground="{TemplateBinding Foreground}"
                               CornerRadius="{TemplateBinding CornerRadius}" />
      </ControlTemplate>
    </Setter>
    <Style Selector="^:vertical">
      <Setter Property="Width" Value="8" />
      <Setter Property="Height" Value="160" />
      <Setter Property="MinWidth" Value="0" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingScrollBar}" TargetType="{x:Type d:DrawingScrollBar}">
    <Setter Property="AutoHide" Value="True" />
    <Setter Property="Height" Value="12" />
    <Setter Property="MinWidth" Value="80" />
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Foreground" Value="#A1A1AA" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingScrollBarPresenter x:Name="PART_Chrome" AutoHide="{TemplateBinding AutoHide}">
          <d:DrawingRepeatButton x:Name="PART_DecreaseButton"
                                 Theme="{x:Null}"
                                 Template="{StaticResource ScrollBarDecreaseArrowTemplate}"
                                 Width="Auto"
                                 Height="Auto"
                                 MinWidth="0"
                                 MinHeight="0"
                                 Padding="0"
                                 BorderThickness="0"
                                 Background="Transparent" />
          <d:DrawingRangePresenter x:Name="PART_Track"
                                 Background="{TemplateBinding Background}"
                                 ThumbBrush="{TemplateBinding Foreground}"
                                 ThumbThickness="4"
                                 CornerRadius="4" />
          <d:DrawingRepeatButton x:Name="PART_IncreaseButton"
                                 Theme="{x:Null}"
                                 Template="{StaticResource ScrollBarIncreaseArrowTemplate}"
                                 Width="Auto"
                                 Height="Auto"
                                 MinWidth="0"
                                 MinHeight="0"
                                 Padding="0"
                                 BorderThickness="0"
                                 Background="Transparent" />
        </d:DrawingScrollBarPresenter>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:vertical">
      <Setter Property="Width" Value="12" />
      <Setter Property="Height" Value="160" />
      <Setter Property="MinWidth" Value="0" />
    </Style>
    <Style Selector="^ /template/ d|DrawingScrollBarPresenter">
      <Setter Property="Opacity" Value="0" />
    </Style>
    <Style Selector="^ /template/ d|DrawingScrollBarPresenter:indicator">
      <Setter Property="Opacity" Value="1" />
    </Style>
    <Style Selector="^ /template/ d|DrawingScrollBarPresenter:expanded">
      <Setter Property="Opacity" Value="1" />
    </Style>
    <Style Selector="^ /template/ d|DrawingScrollBarPresenter:expanded &gt; d|DrawingRangePresenter#PART_Track">
      <Setter Property="ThumbThickness" Value="8" />
    </Style>
  </ControlTheme>

  <!-- DrawingThumb / DrawingSeparator / DrawingSpin / DrawingAvatar / DrawingBadge -->
  <ControlTheme x:Key="{x:Type d:DrawingThumb}" TargetType="{x:Type d:DrawingThumb}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder IsHitTestVisible="False"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingSeparator}" TargetType="{x:Type d:DrawingSeparator}">
    <Setter Property="Background" Value="#E4E4E7" />
    <Setter Property="Height" Value="1" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder IsHitTestVisible="False"
                         Background="{TemplateBinding Background}"
                         Height="{TemplateBinding Height}"
                         Margin="{TemplateBinding Margin}" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingSpin}" TargetType="{x:Type d:DrawingSpin}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid RowDefinitions="*,Auto,Auto">
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     Content="{TemplateBinding Content}"
                                     ContentTemplate="{TemplateBinding ContentTemplate}" />
          <d:DrawingSpinPresenter x:Name="PART_IndicatorPresenter"
                                  DrawingGrid.Row="1"
                                  HorizontalAlignment="Center"
                                  IsVisible="{TemplateBinding IsActive}" />
          <d:DrawingSpinPresenter x:Name="PART_DescriptionPresenter"
                                  DrawingGrid.Row="2"
                                  HorizontalAlignment="Center"
                                  IsVisible="{TemplateBinding IsActive}" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingAvatar}" TargetType="{x:Type d:DrawingAvatar}">
    <Setter Property="Background" Value="#A1A1AA" />
    <Setter Property="Foreground" Value="White" />
    <Setter Property="HorizontalAlignment" Value="Left" />
    <Setter Property="VerticalAlignment" Value="Center" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         ClipToBounds="True">
          <d:DrawingGrid>
            <d:DrawingAvatarImagePresenter x:Name="PART_ImagePresenter" IsHitTestVisible="False" />
            <d:DrawingViewbox Stretch="Uniform" StretchDirection="DownOnly">
              <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                         Content="{TemplateBinding Content}"
                                         ContentTemplate="{TemplateBinding ContentTemplate}"
                                         Foreground="{TemplateBinding Foreground}"
                                         HorizontalContentAlignment="Center"
                                         VerticalContentAlignment="Center" />
            </d:DrawingViewbox>
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingBadge}" TargetType="{x:Type d:DrawingBadge}">
    <Setter Property="Foreground" Value="White" />
    <Setter Property="Background" Value="#EF4444" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBadgePresenter>
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     Content="{TemplateBinding Content}"
                                     ContentTemplate="{TemplateBinding ContentTemplate}" />
          <d:DrawingBorder Background="{TemplateBinding Background}"
                           CornerRadius="10"
                           Padding="6,1"
                           IsVisible="{TemplateBinding IsIndicatorVisible}">
            <d:DrawingTextBlock Text="{TemplateBinding DisplayCount}"
                                Foreground="{TemplateBinding Foreground}"
                                FontSize="11"
                                HorizontalAlignment="Center"
                                VerticalAlignment="Center" />
          </d:DrawingBorder>
        </d:DrawingBadgePresenter>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingListBox / DrawingListBoxItem -->
  <ControlTheme x:Key="{x:Type d:DrawingListBox}" TargetType="{x:Type d:DrawingListBox}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}"
                         ClipToBounds="True">
          <d:DrawingListBoxPresenter x:Name="PART_ItemsPresenter" />
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingListBoxItem}" TargetType="{x:Type d:DrawingListBoxItem}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="Padding" Value="10,6" />
    <Setter Property="HorizontalContentAlignment" Value="Stretch" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                   Background="{TemplateBinding Background}"
                                   Foreground="{TemplateBinding Foreground}"
                                   BorderBrush="{TemplateBinding BorderBrush}"
                                   BorderThickness="{TemplateBinding BorderThickness}"
                                   CornerRadius="{TemplateBinding CornerRadius}"
                                   Padding="{TemplateBinding Padding}"
                                   HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                   VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
      </ControlTemplate>
    </Setter>
    <Style Selector="^:pointerover">
      <Setter Property="Background" Value="#F4F4F5" />
    </Style>
    <Style Selector="^:selected">
      <Setter Property="Background" Value="#EFF6FF" />
      <Setter Property="Foreground" Value="#2563EB" />
    </Style>
    <Style Selector="^:disabled">
      <Setter Property="Opacity" Value="0.5" />
    </Style>
  </ControlTheme>

  <!-- DrawingComboBox / DrawingAutoCompleteBox / DrawingTreeSelect / DrawingCascader / DrawingMultiSelect -->
  <ControlTheme x:Key="{x:Type d:DrawingComboBox}" TargetType="{x:Type d:DrawingComboBox}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Padding" Value="10,0" />
    <Setter Property="Height" Value="32" />
    <Setter Property="MinWidth" Value="120" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="HorizontalContentAlignment" Value="Left" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingGrid ColumnDefinitions="*,Auto,Auto" ColumnSpacing="4">
            <d:DrawingGrid>
              <d:DrawingDataContentPresenter x:Name="PART_SelectionBox"
                                             Foreground="{TemplateBinding Foreground}"
                                             IsHitTestVisible="False"
                                             VerticalContentAlignment="Center"
                                             ClipToBounds="True" />
              <d:DrawingTextBox x:Name="PART_EditableTextBox"
                                Theme="{x:Null}"
                                Template="{StaticResource LooklessEditorTemplate}"
                                IsVisible="{TemplateBinding IsEditable}"
                                Height="Auto"
                                Background="Transparent"
                                BorderThickness="0"
                                Padding="0"
                                CornerRadius="0"
                                Foreground="{TemplateBinding Foreground}" />
            </d:DrawingGrid>
            <d:DrawingButton x:Name="PART_ClearButton"
                             DrawingGrid.Column="1"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             Width="16"
                             Height="16"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding Foreground}"
                             Focusable="False"
                             IsVisible="False"
                             VerticalAlignment="Center"
                             Content="&#x00D7;" />
            <d:DrawingTextBlock DrawingGrid.Column="2"
                                Text="&#x25BE;"
                                Foreground="{TemplateBinding Foreground}"
                                VerticalAlignment="Center"
                                IsHitTestVisible="False" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingAutoCompleteBox}" TargetType="{x:Type d:DrawingAutoCompleteBox}" BasedOn="{StaticResource {x:Type d:DrawingComboBox}}" />

  <ControlTheme x:Key="{x:Type d:DrawingTreeSelect}" TargetType="{x:Type d:DrawingTreeSelect}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Height" Value="32" />
    <Setter Property="MinWidth" Value="160" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid ColumnDefinitions="*,Auto">
          <d:DrawingButton x:Name="PART_DropDownButton"
                           Focusable="False"
                           IsSemanticVisible="False"
                           Content="{TemplateBinding SelectionText}"
                           Background="{TemplateBinding Background}"
                           Foreground="{TemplateBinding Foreground}"
                           BorderBrush="{TemplateBinding BorderBrush}"
                           BorderThickness="{TemplateBinding BorderThickness}"
                           CornerRadius="{TemplateBinding CornerRadius}"
                           HorizontalAlignment="Stretch"
                           HorizontalContentAlignment="Left"
                           Padding="10,4" />
          <d:DrawingButton x:Name="PART_ClearButton"
                           DrawingGrid.Column="1"
                           Theme="{x:Null}"
                           Template="{StaticResource LooklessPlainButtonTemplate}"
                           Width="16"
                           Height="16"
                           Padding="0"
                           BorderThickness="0"
                           Background="Transparent"
                           Foreground="{TemplateBinding Foreground}"
                           Focusable="False"
                           IsVisible="False"
                           VerticalAlignment="Center"
                           Content="&#x00D7;" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingCascader}" TargetType="{x:Type d:DrawingCascader}" BasedOn="{StaticResource {x:Type d:DrawingTreeSelect}}" />

  <ControlTheme x:Key="{x:Type d:DrawingMultiSelect}" TargetType="{x:Type d:DrawingMultiSelect}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="MinWidth" Value="120" />
    <Setter Property="MinHeight" Value="32" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="8,4">
          <d:DrawingGrid ColumnDefinitions="*,Auto,Auto" ColumnSpacing="4">
            <d:DrawingMultiSelectPresenter x:Name="PART_SelectionPresenter" ClipToBounds="False">
              <d:DrawingTextBox x:Name="PART_EditableTextBox"
                                d:DrawingMultiSelectPresenter.Slot="Editor"
                                Theme="{x:Null}"
                                Template="{StaticResource LooklessEditorTemplate}"
                                IsVisible="{TemplateBinding IsSearchEnabled}"
                                MinWidth="40"
                                Background="Transparent"
                                BorderThickness="0"
                                Padding="0"
                                CornerRadius="0"
                                Foreground="{TemplateBinding Foreground}" />
            </d:DrawingMultiSelectPresenter>
            <d:DrawingButton x:Name="PART_ClearButton"
                             DrawingGrid.Column="1"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             Width="16"
                             Height="16"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding Foreground}"
                             Focusable="False"
                             IsVisible="False"
                             VerticalAlignment="Center"
                             Content="&#x00D7;" />
            <d:DrawingButton x:Name="PART_DropDownButton"
                             DrawingGrid.Column="2"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             Width="16"
                             Height="16"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding Foreground}"
                             Focusable="False"
                             VerticalAlignment="Center"
                             Content="&#x25BE;" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingNumericUpDown / DrawingDatePicker / DrawingDateRangePicker / DrawingTimePicker -->
  <ControlTheme x:Key="{x:Type d:DrawingNumericUpDown}" TargetType="{x:Type d:DrawingNumericUpDown}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Height" Value="32" />
    <Setter Property="MinWidth" Value="90" />
    <Setter Property="Padding" Value="8,0" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingGrid ColumnDefinitions="*,20">
            <d:DrawingTextBox x:Name="PART_TextBox"
                              Theme="{x:Null}"
                              Template="{StaticResource LooklessEditorTemplate}"
                              Height="Auto"
                              Padding="0"
                              BorderThickness="0"
                              Background="Transparent"
                              Foreground="{TemplateBinding Foreground}"
                              IsReadOnly="{TemplateBinding IsReadOnly}"
                              Placeholder="{TemplateBinding Placeholder}" />
            <d:DrawingGrid DrawingGrid.Column="1" RowDefinitions="*,*">
              <d:DrawingRepeatButton x:Name="PART_IncreaseButton"
                                     Focusable="False"
                                     IsEnabled="{TemplateBinding CanIncrease}"
                                     Padding="0"
                                     BorderThickness="0"
                                     Height="Auto"
                                     MinWidth="0"
                                     Content="&#x25B2;"
                                     FontSize="8" />
              <d:DrawingRepeatButton x:Name="PART_DecreaseButton"
                                     DrawingGrid.Row="1"
                                     Focusable="False"
                                     IsEnabled="{TemplateBinding CanDecrease}"
                                     Padding="0"
                                     BorderThickness="0"
                                     Height="Auto"
                                     MinWidth="0"
                                     Content="&#x25BC;"
                                     FontSize="8" />
            </d:DrawingGrid>
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingDatePicker}" TargetType="{x:Type d:DrawingDatePicker}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Height" Value="32" />
    <Setter Property="MinWidth" Value="160" />
    <Setter Property="Padding" Value="8,0" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingGrid ColumnDefinitions="*,Auto" ColumnSpacing="6">
            <d:DrawingTextBox x:Name="PART_TextBox"
                              Theme="{x:Null}"
                              Template="{StaticResource LooklessEditorTemplate}"
                              IsReadOnly="{TemplateBinding IsReadOnly}"
                              Foreground="{TemplateBinding Foreground}"
                              Placeholder="{TemplateBinding PlaceholderText}"
                              Padding="0"
                              BorderThickness="0"
                              Background="Transparent"
                              Height="Auto" />
            <d:DrawingButton x:Name="PART_DropDownButton"
                             DrawingGrid.Column="1"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             IsEnabled="{TemplateBinding CanOpenDropDown}"
                             Width="18"
                             Height="18"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding Foreground}"
                             Focusable="False"
                             Content="&#x25BE;" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingDateRangePicker}" TargetType="{x:Type d:DrawingDateRangePicker}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Height" Value="32" />
    <Setter Property="MinWidth" Value="220" />
    <Setter Property="Padding" Value="8,0" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingGrid ColumnDefinitions="*,Auto" ColumnSpacing="6">
            <d:DrawingTextBox x:Name="PART_TextBox"
                              Theme="{x:Null}"
                              Template="{StaticResource LooklessEditorTemplate}"
                              IsReadOnly="{TemplateBinding IsReadOnly}"
                              Foreground="{TemplateBinding Foreground}"
                              Placeholder="{TemplateBinding PlaceholderText}"
                              Padding="0"
                              BorderThickness="0"
                              Background="Transparent"
                              Height="Auto" />
            <d:DrawingButton x:Name="PART_DropDownButton"
                             DrawingGrid.Column="1"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             IsEnabled="{TemplateBinding CanOpenDropDown}"
                             Width="18"
                             Height="18"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding Foreground}"
                             Focusable="False"
                             Content="&#x25BE;" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTimePicker}" TargetType="{x:Type d:DrawingTimePicker}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Height" Value="32" />
    <Setter Property="MinWidth" Value="140" />
    <Setter Property="Padding" Value="8,0" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingGrid ColumnDefinitions="*,Auto" ColumnSpacing="6">
            <d:DrawingTextBox x:Name="PART_TextBox"
                              Theme="{x:Null}"
                              Template="{StaticResource LooklessEditorTemplate}"
                              IsReadOnly="{TemplateBinding IsReadOnly}"
                              Foreground="{TemplateBinding Foreground}"
                              Placeholder="{TemplateBinding PlaceholderText}"
                              Padding="0"
                              BorderThickness="0"
                              Background="Transparent"
                              Height="Auto" />
            <d:DrawingButton x:Name="PART_DropDownButton"
                             DrawingGrid.Column="1"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             IsEnabled="{TemplateBinding CanOpenDropDown}"
                             Width="18"
                             Height="18"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding Foreground}"
                             Focusable="False"
                             Content="&#x25BE;" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTimePickerPresenter}" TargetType="{x:Type d:DrawingTimePickerPresenter}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid RowDefinitions="Auto,Auto">
          <d:DrawingStack Orientation="Horizontal" Spacing="0">
            <d:DrawingListBox x:Name="PART_Hour" Width="56" Height="224" BorderThickness="0" CornerRadius="0" />
            <d:DrawingListBox x:Name="PART_Minute" Width="56" Height="224" BorderThickness="0" CornerRadius="0" />
            <d:DrawingListBox x:Name="PART_Second" Width="56" Height="224" BorderThickness="0" CornerRadius="0" IsVisible="{TemplateBinding UseSeconds}" />
            <d:DrawingListBox x:Name="PART_PeriodList" Width="56" Height="224" BorderThickness="0" CornerRadius="0" IsVisible="{TemplateBinding IsTwelveHourClock}" />
          </d:DrawingStack>
          <d:DrawingGrid DrawingGrid.Row="1" ColumnDefinitions="*,Auto" Margin="8">
            <d:DrawingButton x:Name="PART_NowButton" Content="Now" HorizontalAlignment="Left" />
            <d:DrawingButton x:Name="PART_AcceptButton" DrawingGrid.Column="1" Content="OK" IsEnabled="{TemplateBinding CanConfirm}" IsVisible="{TemplateBinding IsConfirmationRequired}" />
          </d:DrawingGrid>
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingCalendar / Calendar buttons -->
  <ControlTheme x:Key="{x:Type d:DrawingCalendarDayButton}" TargetType="{x:Type d:DrawingCalendarDayButton}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="CornerRadius" Value="4" />
    <Setter Property="Padding" Value="0" />
    <Setter Property="MinWidth" Value="0" />
    <Setter Property="Height" Value="Auto" />
    <Setter Property="HorizontalContentAlignment" Value="Center" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                   Background="{TemplateBinding Background}"
                                   Foreground="{TemplateBinding Foreground}"
                                   BorderBrush="{TemplateBinding BorderBrush}"
                                   BorderThickness="{TemplateBinding BorderThickness}"
                                   CornerRadius="{TemplateBinding CornerRadius}"
                                   Padding="{TemplateBinding Padding}"
                                   HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                   VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
      </ControlTemplate>
    </Setter>
    <Style Selector="^:outside">
      <Setter Property="Foreground" Value="#A1A1AA" />
    </Style>
    <Style Selector="^:selected">
      <Setter Property="Background" Value="#2563EB" />
      <Setter Property="Foreground" Value="White" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingCalendarPeriodButton}" TargetType="{x:Type d:DrawingCalendarPeriodButton}" BasedOn="{StaticResource {x:Type d:DrawingButton}}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="BorderThickness" Value="0" />
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingCalendar}" TargetType="{x:Type d:DrawingCalendar}">
    <Setter Property="Width" Value="280" />
    <Setter Property="Height" Value="304" />
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="CornerRadius" Value="8" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingGrid RowDefinitions="Auto,*,Auto">
            <d:DrawingGrid ColumnDefinitions="32,*,32" Height="40" Margin="8,0">
              <d:DrawingButton x:Name="PART_PreviousButton" Content="&#x2039;" Padding="0" MinWidth="0" BorderThickness="0" Background="Transparent" />
              <d:DrawingButton x:Name="PART_HeaderButton" DrawingGrid.Column="1" Content="{TemplateBinding MonthText}" Padding="0" MinWidth="0" BorderThickness="0" Background="Transparent" HorizontalContentAlignment="Center" />
              <d:DrawingButton x:Name="PART_NextButton" DrawingGrid.Column="2" Content="&#x203A;" Padding="0" MinWidth="0" BorderThickness="0" Background="Transparent" />
            </d:DrawingGrid>
            <d:DrawingCalendarPresenter x:Name="PART_Days" DrawingGrid.Row="1" />
            <d:DrawingGrid DrawingGrid.Row="2" ColumnDefinitions="*,Auto" Height="36" Margin="8,0" IsVisible="{TemplateBinding IsPickerFooterVisible}">
              <d:DrawingButton x:Name="PART_TodayButton" Content="Today" BorderThickness="0" Background="Transparent" HorizontalAlignment="Left" />
              <d:DrawingButton x:Name="PART_ConfirmButton" DrawingGrid.Column="1" Content="OK" IsVisible="{TemplateBinding IsConfirmButtonVisible}" />
            </d:DrawingGrid>
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingColor family -->
  <ControlTheme x:Key="{x:Type d:DrawingColorPreviewer}" TargetType="{x:Type d:DrawingColorPreviewer}">
    <Setter Property="MinWidth" Value="24" />
    <Setter Property="MinHeight" Value="24" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="4" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingColorPreviewPresenter />
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingColorSlider}" TargetType="{x:Type d:DrawingColorSlider}">
    <Setter Property="Height" Value="16" />
    <Setter Property="MinWidth" Value="120" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingRangePresenter x:Name="PART_Track"
                               Background="{TemplateBinding RampBrush}"
                               Foreground="Transparent"
                               ThumbBrush="White"
                               TrackThickness="8"
                               ThumbDiameter="12"
                               CornerRadius="4" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingColorGradientBar}" TargetType="{x:Type d:DrawingColorGradientBar}">
    <Setter Property="Height" Value="28" />
    <Setter Property="MinWidth" Value="120" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder IsHitTestVisible="False" BorderBrush="#D4D4D8" BorderThickness="1" CornerRadius="4" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingColorSpectrum}" TargetType="{x:Type d:DrawingColorSpectrum}">
    <Setter Property="MinWidth" Value="120" />
    <Setter Property="MinHeight" Value="100" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder ClipToBounds="True"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingColorSpectrumPresenter x:Name="PART_Spectrum" />
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingColorPicker}" TargetType="{x:Type d:DrawingColorPicker}">
    <Setter Property="Height" Value="32" />
    <Setter Property="MinWidth" Value="120" />
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="4">
          <d:DrawingGrid ColumnDefinitions="24,*,Auto" ColumnSpacing="6">
            <d:DrawingBorder Background="{TemplateBinding PreviewBrush}" CornerRadius="4" Width="22" Height="22" />
            <d:DrawingTextBox x:Name="PART_TextBox"
                              DrawingGrid.Column="1"
                              Theme="{x:Null}"
                              Template="{StaticResource LooklessEditorTemplate}"
                              Height="Auto"
                              Padding="0"
                              BorderThickness="0"
                              Background="Transparent"
                              Foreground="{TemplateBinding Foreground}" />
            <d:DrawingButton x:Name="PART_DropDownButton"
                             DrawingGrid.Column="2"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             IsEnabled="{TemplateBinding CanOpenDropDown}"
                             Width="20"
                             Height="20"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding Foreground}"
                             Focusable="False"
                             Content="&#x25BE;" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingColorView}" TargetType="{x:Type d:DrawingColorView}">
    <Setter Property="Width" Value="280" />
    <Setter Property="Padding" Value="12" />
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="CornerRadius" Value="8" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingStack Spacing="10">
            <d:DrawingColorGradientBar x:Name="PART_Gradient" IsVisible="{TemplateBinding IsGradient}" />
            <d:DrawingColorSpectrum x:Name="PART_Spectrum" Height="160" CornerRadius="6" />
            <d:DrawingColorSlider x:Name="PART_Hue" Component="Hue" />
            <d:DrawingColorSlider x:Name="PART_Alpha" Component="Alpha" />
            <d:DrawingTextBox x:Name="PART_TextBox" MinWidth="0" Padding="6,0" />
          </d:DrawingStack>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingTabControl / DrawingTabHeader -->
  <ControlTheme x:Key="{x:Type d:DrawingTabHeader}" TargetType="{x:Type d:DrawingTabHeader}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="Padding" Value="12,8" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingDockPanel>
            <d:DrawingButton x:Name="PART_CloseButton"
                             d:DrawingDockPanel.Dock="Right"
                             Theme="{x:Null}"
                             Template="{StaticResource LooklessPlainButtonTemplate}"
                             Width="20"
                             Height="20"
                             Padding="0"
                             BorderThickness="0"
                             Background="Transparent"
                             Foreground="{TemplateBinding Foreground}"
                             Content="&#x00D7;"
                             IsVisible="{TemplateBinding IsCloseButtonVisible}" />
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                       Foreground="{TemplateBinding Foreground}"
                                       Content="{TemplateBinding Content}"
                                       ContentTemplate="{TemplateBinding ContentTemplate}"
                                       HorizontalContentAlignment="Center"
                                       VerticalContentAlignment="Center" />
          </d:DrawingDockPanel>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:checked">
      <Setter Property="Foreground" Value="#2563EB" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTabControl}" TargetType="{x:Type d:DrawingTabControl}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingDisclosurePanel ExpandDirection="{TemplateBinding HeaderPlacement}">
          <d:DrawingGrid x:Name="PART_HeaderStrip">
            <d:DrawingTabStripPresenter x:Name="PART_TabStrip" Spacing="4" />
          </d:DrawingGrid>
          <d:DrawingContentPresenter x:Name="PART_SelectedContentHost"
                                     Content="{TemplateBinding SelectedContent}"
                                     ContentTemplate="{TemplateBinding SelectedContentTemplate}"
                                     Foreground="{TemplateBinding Foreground}"
                                     Background="{TemplateBinding Background}"
                                     Padding="{TemplateBinding Padding}"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
        </d:DrawingDisclosurePanel>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingExpander / DrawingHeaderContentControl / DrawingAlert / DrawingEmpty / DrawingResult / DrawingSkeleton -->
  <ControlTheme x:Key="{x:Type d:DrawingExpander}" TargetType="{x:Type d:DrawingExpander}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="8" />
    <Setter Property="Padding" Value="12" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Container"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         ClipToBounds="True">
          <d:DrawingDisclosurePanel ExpandDirection="{TemplateBinding ExpandDirection}">
            <d:DrawingBorder x:Name="PART_Header" Background="#F4F4F5" Padding="12,10">
              <d:DrawingContentPresenter Content="{TemplateBinding Header}"
                                         ContentTemplate="{TemplateBinding HeaderTemplate}"
                                         Foreground="{TemplateBinding Foreground}"
                                         VerticalContentAlignment="Center" />
            </d:DrawingBorder>
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                       IsVisible="{TemplateBinding IsExpanded}"
                                       Content="{TemplateBinding Content}"
                                       ContentTemplate="{TemplateBinding ContentTemplate}"
                                       Padding="{TemplateBinding Padding}"
                                       Foreground="{TemplateBinding Foreground}"
                                       Background="{TemplateBinding Background}"
                                       HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                       VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          </d:DrawingDisclosurePanel>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingHeaderContentControl}" TargetType="{x:Type d:DrawingHeaderContentControl}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="8" />
    <Setter Property="Padding" Value="16" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Card"
                         Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingHeaderContentLayout>
            <d:DrawingHeaderContentLayout d:DrawingHeaderContentLayout.Part="Header" IsVisible="{TemplateBinding HasHeaderArea}">
              <d:DrawingBorder x:Name="PART_Header" MinHeight="48" Padding="16,12">
                <d:DrawingDockPanel>
                  <d:DrawingHeaderContentPresenter x:Name="PART_HeaderExtraPresenter"
                                                   d:DrawingDockPanel.Dock="Right"
                                                   Foreground="{TemplateBinding Foreground}"
                                                   IsVisible="{TemplateBinding HasHeaderExtra}"
                                                   Margin="8,0,0,0"
                                                   VerticalContentAlignment="Center" />
                  <d:DrawingHeaderContentPresenter x:Name="PART_HeaderPresenter"
                                                   Foreground="{TemplateBinding Foreground}"
                                                   VerticalContentAlignment="Center" />
                </d:DrawingDockPanel>
              </d:DrawingBorder>
            </d:DrawingHeaderContentLayout>
            <d:DrawingHeaderContentPresenter x:Name="PART_CoverPresenter"
                                             d:DrawingHeaderContentLayout.Part="Cover"
                                             IsVisible="{TemplateBinding HasCover}" />
            <d:DrawingBorder d:DrawingHeaderContentLayout.Part="Content" Padding="{TemplateBinding Padding}">
              <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                         Foreground="{TemplateBinding Foreground}"
                                         HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                         VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
            </d:DrawingBorder>
            <d:DrawingHeaderContentLayout d:DrawingHeaderContentLayout.Part="Footer" IsVisible="{TemplateBinding HasFooter}">
              <d:DrawingHeaderContentPresenter x:Name="PART_FooterPresenter"
                                               Foreground="{TemplateBinding Foreground}"
                                               Padding="16,12"
                                               VerticalContentAlignment="Center" />
            </d:DrawingHeaderContentLayout>
          </d:DrawingHeaderContentLayout>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingAlert}" TargetType="{x:Type d:DrawingAlert}" BasedOn="{StaticResource {x:Type d:DrawingHeaderContentControl}}" />
  <ControlTheme x:Key="{x:Type d:DrawingEmpty}" TargetType="{x:Type d:DrawingEmpty}" BasedOn="{StaticResource {x:Type d:DrawingHeaderContentControl}}" />
  <ControlTheme x:Key="{x:Type d:DrawingResult}" TargetType="{x:Type d:DrawingResult}" BasedOn="{StaticResource {x:Type d:DrawingHeaderContentControl}}" />
  <ControlTheme x:Key="{x:Type d:DrawingSkeleton}" TargetType="{x:Type d:DrawingSkeleton}">
    <Setter Property="Background" Value="#F4F4F5" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder IsHitTestVisible="False"
                         Background="{TemplateBinding Background}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         MinHeight="20" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingBreadcrumb / DrawingBreadcrumbItem -->
  <ControlTheme x:Key="{x:Type d:DrawingBreadcrumbItem}" TargetType="{x:Type d:DrawingBreadcrumbItem}">
    <Setter Property="Foreground" Value="#71717A" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingStack Orientation="Horizontal" Spacing="6" Margin="0,0,6,0">
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     Foreground="{TemplateBinding Foreground}"
                                     ContentTemplate="{TemplateBinding ContentTemplate}"
                                     VerticalContentAlignment="Center" />
          <d:DrawingButton x:Name="PART_SecondaryButton"
                           IsVisible="{TemplateBinding HasMenu}"
                           Content="&#x25BE;"
                           Background="Transparent"
                           BorderThickness="0"
                           Padding="2,0"
                           Foreground="{TemplateBinding Foreground}" />
          <d:DrawingTextBlock Text="{TemplateBinding Separator}"
                              IsVisible="{TemplateBinding HasSeparator}"
                              Foreground="#A1A1AA"
                              IsHitTestVisible="False"
                              VerticalAlignment="Center" />
        </d:DrawingStack>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingDataGrid family -->
  <ControlTheme x:Key="{x:Type d:DrawingDataGrid}" TargetType="{x:Type d:DrawingDataGrid}">
    <Setter Property="Height" Value="320" />
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="HorizontalContentAlignment" Value="Left" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingGrid ColumnDefinitions="*,Auto" RowDefinitions="*,Auto">
            <d:DrawingDataGridPresenter x:Name="PART_DataGridPresenter" />
            <d:DrawingScrollBar x:Name="PART_VerticalScrollBar"
                                DrawingGrid.Column="1"
                                Orientation="Vertical"
                                Width="12"
                                Height="Auto"
                                MinHeight="0"
                                MinWidth="0"
                                VerticalAlignment="Stretch"
                                IsEnabled="{TemplateBinding CanScrollVertical}"
                                IsVisible="{TemplateBinding IsVerticalScrollBarVisible}" />
            <d:DrawingScrollBar x:Name="PART_HorizontalScrollBar"
                                DrawingGrid.Row="1"
                                Orientation="Horizontal"
                                Height="12"
                                Width="Auto"
                                MinWidth="0"
                                HorizontalAlignment="Stretch"
                                IsEnabled="{TemplateBinding CanScrollHorizontal}"
                                IsVisible="{TemplateBinding IsHorizontalScrollBarVisible}" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingDataGridRow}" TargetType="{x:Type d:DrawingDataGridRow}" BasedOn="{StaticResource {x:Type d:DrawingListBoxItem}}">
    <Setter Property="Padding" Value="0" />
    <Setter Property="HorizontalContentAlignment" Value="Stretch" />
    <Setter Property="VerticalContentAlignment" Value="Stretch" />
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingDataGridCell}" TargetType="{x:Type d:DrawingDataGridCell}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Padding" Value="8,0" />
    <Setter Property="BorderThickness" Value="0" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingDataGridCellPresenter x:Name="PART_ContentPresenter"
                                        Background="{TemplateBinding Background}"
                                        Foreground="{TemplateBinding Foreground}"
                                        BorderBrush="{TemplateBinding BorderBrush}"
                                        BorderThickness="{TemplateBinding BorderThickness}"
                                        CornerRadius="{TemplateBinding CornerRadius}"
                                        Padding="{TemplateBinding Padding}"
                                        HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                        VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingDataGridColumnHeader}" TargetType="{x:Type d:DrawingDataGridColumnHeader}">
    <Setter Property="Background" Value="#FAFAFA" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="Height" Value="Auto" />
    <Setter Property="MinWidth" Value="0" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid ColumnDefinitions="*,Auto,6" Background="{TemplateBinding Background}">
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter" Padding="8,0" HorizontalContentAlignment="Left" VerticalContentAlignment="Center" />
          <d:DrawingButton x:Name="PART_FilterButton" DrawingGrid.Column="1" Content="&#x25BD;" Width="24" Height="24" Padding="0" BorderThickness="0" Foreground="{TemplateBinding Foreground}" IsVisible="{TemplateBinding CanFilter}" />
          <d:DrawingThumb x:Name="PART_ResizeThumb" DrawingGrid.Column="2" IsVisible="{TemplateBinding CanResize}" Cursor="SizeLeftRight" Width="Auto" Height="Auto" Background="{TemplateBinding BorderBrush}" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingDataGridRowGroupHeader}" TargetType="{x:Type d:DrawingDataGridRowGroupHeader}" BasedOn="{StaticResource {x:Type d:DrawingButton}}" />

  <!-- DrawingTreeView / DrawingTreeViewRow -->
  <ControlTheme x:Key="{x:Type d:DrawingTreeView}" TargetType="{x:Type d:DrawingTreeView}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingTreeViewPresenter x:Name="PART_ItemsPresenter"
                                    Theme="{StaticResource {x:Type d:DrawingListBox}}"
                                    Background="{TemplateBinding Background}"
                                    BorderBrush="{TemplateBinding BorderBrush}"
                                    BorderThickness="{TemplateBinding BorderThickness}"
                                    CornerRadius="{TemplateBinding CornerRadius}" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTreeViewRow}" TargetType="{x:Type d:DrawingTreeViewRow}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}" Padding="{TemplateBinding Indent}">
          <d:DrawingGrid ColumnDefinitions="24,*" ColumnSpacing="4">
            <d:DrawingToggleButton x:Name="PART_Expand"
                                   IsSemanticVisible="False"
                                   IsTabStop="False"
                                   Content="+"
                                   Width="22"
                                   Height="24"
                                   Padding="0"
                                   IsVisible="{TemplateBinding HasChildren}"
                                   IsChecked="{TemplateBinding IsExpanded, Mode=TwoWay}" />
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                       DrawingGrid.Column="1"
                                       Foreground="{TemplateBinding Foreground}"
                                       HorizontalContentAlignment="Stretch"
                                       VerticalContentAlignment="Center" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:expanded /template/ d|DrawingToggleButton#PART_Expand">
      <Setter Property="Content" Value="-" />
    </Style>
  </ControlTheme>

  <!-- DrawingMenu / DrawingContextMenu / DrawingMenuItem -->
  <ControlTheme x:Key="{x:Type d:DrawingMenu}" TargetType="{x:Type d:DrawingMenu}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Padding" Value="4" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingMenuPresenter x:Name="PART_ItemsPresenter" />
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingContextMenu}" TargetType="{x:Type d:DrawingContextMenu}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="8" />
    <Setter Property="Padding" Value="4" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingMenuPresenter x:Name="PART_ItemsPresenter" />
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingMenuItem}" TargetType="{x:Type d:DrawingMenuItem}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="Padding" Value="10,6" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingGrid ColumnDefinitions="Auto,*,Auto,Auto" ColumnSpacing="8">
            <d:DrawingContentPresenter x:Name="PART_Icon"
                                       Content="{TemplateBinding Icon}"
                                       Foreground="{TemplateBinding Foreground}"
                                       VerticalContentAlignment="Center" />
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                       DrawingGrid.Column="1"
                                       Foreground="{TemplateBinding Foreground}"
                                       Content="{TemplateBinding Header}"
                                       ContentTemplate="{TemplateBinding HeaderTemplate}"
                                       RecognizesAccessKey="True"
                                       HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                       VerticalContentAlignment="Center" />
            <d:DrawingTextBlock x:Name="PART_Gesture"
                                DrawingGrid.Column="2"
                                Text="{TemplateBinding InputGesture}"
                                Foreground="#71717A"
                                VerticalAlignment="Center" />
            <d:DrawingTextBlock x:Name="PART_SubMenu"
                                DrawingGrid.Column="3"
                                Width="12"
                                Text="&#x203A;"
                                IsVisible="{TemplateBinding HasSubMenu}"
                                Foreground="{TemplateBinding Foreground}"
                                VerticalAlignment="Center" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:selected">
      <Setter Property="Background" Value="#F4F4F5" />
    </Style>
  </ControlTheme>

  <!-- DrawingSegmented / DrawingSegmentedItem / DrawingRadioGroup / DrawingRadioGroupItem -->
  <ControlTheme x:Key="{x:Type d:DrawingSegmented}" TargetType="{x:Type d:DrawingSegmented}">
    <Setter Property="Background" Value="#F4F4F5" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="HorizontalAlignment" Value="Left" />
    <Setter Property="VerticalAlignment" Value="Top" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="2">
          <d:DrawingSegmentedPresenter x:Name="PART_ItemsPresenter">
            <d:DrawingBorder x:Name="PART_SelectionIndicator"
                             d:DrawingSegmentedPresenter.IsSelectionIndicator="True"
                             ZIndex="-1"
                             Background="#FFFFFF"
                             CornerRadius="4"
                             IsHitTestVisible="False" />
          </d:DrawingSegmentedPresenter>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingSegmentedItem}" TargetType="{x:Type d:DrawingSegmentedItem}" BasedOn="{StaticResource {x:Type d:DrawingListBoxItem}}" />

  <ControlTheme x:Key="{x:Type d:DrawingRadioGroup}" TargetType="{x:Type d:DrawingRadioGroup}">
    <Setter Property="HorizontalAlignment" Value="Left" />
    <Setter Property="VerticalAlignment" Value="Top" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingRadioGroupPresenter x:Name="PART_ItemsPresenter" ClipToBounds="False" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingRadioGroupItem}" TargetType="{x:Type d:DrawingRadioGroupItem}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#D4D4D8" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="Height" Value="32" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid ColumnDefinitions="24,*" IsHitTestVisible="False">
          <d:DrawingCheckIndicator x:Name="PART_Indicator"
                                   Width="16"
                                   Height="16"
                                   VerticalAlignment="Center"
                                   HorizontalAlignment="Left"
                                   IsRound="True"
                                   CornerRadius="8"
                                   IsChecked="{TemplateBinding IsSelected}"
                                   Background="{TemplateBinding Background}"
                                   Foreground="White"
                                   BorderBrush="{TemplateBinding BorderBrush}"
                                   BorderThickness="{TemplateBinding BorderThickness}" />
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     DrawingGrid.Column="1"
                                     Foreground="{TemplateBinding Foreground}"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="Center" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingSteps / DrawingStepsItem / DrawingTimeline / DrawingTimelineItem -->
  <ControlTheme x:Key="{x:Type d:DrawingSteps}" TargetType="{x:Type d:DrawingSteps}">
    <Setter Property="VerticalAlignment" Value="Top" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingStepsPresenter x:Name="PART_ItemsPresenter" IsUniform="False" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingStepsItem}" TargetType="{x:Type d:DrawingStepsItem}">
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingStepLayout x:Name="PART_Layout"
                             Orientation="{TemplateBinding Orientation}"
                             TitlePlacement="{TemplateBinding TitlePlacement}"
                             IsLast="{TemplateBinding IsLast}">
          <d:DrawingBorder x:Name="PART_Indicator"
                           d:DrawingStepLayout.Part="Indicator"
                           Width="28"
                           Height="28"
                           CornerRadius="14"
                           BorderBrush="{TemplateBinding BorderBrush}"
                           BorderThickness="1"
                           Background="#F4F4F5">
            <d:DrawingTextBlock Text="{TemplateBinding NumberText}"
                                Foreground="{TemplateBinding Foreground}"
                                HorizontalAlignment="Center"
                                VerticalAlignment="Center" />
          </d:DrawingBorder>
          <d:DrawingStack x:Name="PART_Header" d:DrawingStepLayout.Part="Header" Orientation="Horizontal" Spacing="6">
            <d:DrawingTextBlock x:Name="PART_Title" Text="{TemplateBinding Title}" Foreground="{TemplateBinding Foreground}" FontSize="15" />
            <d:DrawingTextBlock Text="{TemplateBinding SubTitle}" IsVisible="{TemplateBinding HasSubTitle}" Foreground="#71717A" VerticalAlignment="Center" />
          </d:DrawingStack>
          <d:DrawingTextBlock x:Name="PART_Description" d:DrawingStepLayout.Part="Description" Text="{TemplateBinding Description}" IsVisible="{TemplateBinding HasDescription}" Foreground="#71717A" Wrapping="Wrap" />
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter" d:DrawingStepLayout.Part="Content" IsVisible="{TemplateBinding HasCustomContent}" Foreground="{TemplateBinding Foreground}" />
          <d:DrawingBorder x:Name="PART_Connector" d:DrawingStepLayout.Part="Connector" Background="#E4E4E7" />
        </d:DrawingStepLayout>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTimeline}" TargetType="{x:Type d:DrawingTimeline}">
    <Setter Property="VerticalAlignment" Value="Top" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingTimelinePresenter x:Name="PART_ItemsPresenter" />
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTimelineItem}" TargetType="{x:Type d:DrawingTimelineItem}">
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingTimelineLayout x:Name="PART_Layout"
                                 Orientation="{TemplateBinding Orientation}"
                                 Placement="{TemplateBinding Placement}"
                                 HasOppositeLane="{TemplateBinding HasOppositeLane}"
                                 TitleWidth="{TemplateBinding TitleWidth}"
                                 IsLast="{TemplateBinding IsLast}"
                                 Gap="4"
                                 ItemSpacing="16"
                                 RailThickness="2"
                                 RailInset="7">
          <d:DrawingBorder x:Name="PART_Rail" d:DrawingTimelineLayout.Part="Rail" Background="#E4E4E7" IsHitTestVisible="False" />
          <d:DrawingBorder x:Name="PART_Indicator" d:DrawingTimelineLayout.Part="Indicator" Width="12" Height="12" CornerRadius="6" BorderBrush="#2563EB" BorderThickness="2" Background="#FFFFFF" IsHitTestVisible="False" />
          <d:DrawingContentPresenter x:Name="PART_Title" d:DrawingTimelineLayout.Part="Title" IsVisible="{TemplateBinding HasTitle}" Content="{TemplateBinding Title}" Foreground="#71717A" />
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter" d:DrawingTimelineLayout.Part="Content" Foreground="{TemplateBinding Foreground}" />
        </d:DrawingTimelineLayout>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <!-- DrawingCarousel / DrawingPagination / DrawingOverlayPopup / DrawingDrawer / DrawingNotification / DrawingMessage / DrawingSoftKeyboard -->
  <ControlTheme x:Key="{x:Type d:DrawingCarousel}" TargetType="{x:Type d:DrawingCarousel}">
    <Setter Property="ClipToBounds" Value="True" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid>
          <d:DrawingCarouselViewport Effect="{TemplateBinding TransitionEffect}"
                                     Duration="{TemplateBinding TransitionDuration}"
                                     ClipToBounds="True"
                                     Background="{TemplateBinding Background}"
                                     CornerRadius="{TemplateBinding CornerRadius}">
            <d:DrawingCarouselPresenter x:Name="PART_ItemsPresenter" ClipToBounds="False" />
          </d:DrawingCarouselViewport>
          <d:DrawingCarouselNavigation x:Name="PART_Navigation" DotGap="4" DotOffset="2" ArrowOffset="0" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingPagination}" TargetType="{x:Type d:DrawingPagination}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingStack Orientation="Horizontal" Spacing="6">
          <d:DrawingTextBlock x:Name="PART_Summary" IsVisible="False" VerticalAlignment="Center" />
          <d:DrawingButton x:Name="PART_Previous" IsEnabled="{TemplateBinding CanGoPrevious}" Content="&#x2039;" MinWidth="32" Height="32" Padding="0" />
          <d:DrawingPaginationPresenter x:Name="PART_Pages" Orientation="Horizontal" Spacing="6" />
          <d:DrawingButton x:Name="PART_Next" IsEnabled="{TemplateBinding CanGoNext}" Content="&#x203A;" MinWidth="32" Height="32" Padding="0" />
          <d:DrawingComboBox x:Name="PART_PageSize" IsVisible="{TemplateBinding ShowSizeChanger}" Width="110" />
          <d:DrawingNumericUpDown x:Name="PART_Jump" IsVisible="{TemplateBinding ShowQuickJumper}" Minimum="1" Width="90" FormatString="0" />
          <d:DrawingButton x:Name="PART_Go" IsVisible="{TemplateBinding ShowQuickJumper}" Content="Go" />
        </d:DrawingStack>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingOverlayPopup}" TargetType="{x:Type d:DrawingOverlayPopup}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="10" />
    <Setter Property="Padding" Value="20" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}"
                         Padding="{TemplateBinding Padding}">
          <d:DrawingGrid RowDefinitions="Auto,*">
            <d:DrawingGrid ColumnDefinitions="*,Auto" Margin="0,0,0,12">
              <d:DrawingContentPresenter Content="{TemplateBinding Title}" ContentTemplate="{TemplateBinding TitleTemplate}" Foreground="{TemplateBinding Foreground}" VerticalContentAlignment="Center" />
              <d:DrawingButton x:Name="PART_CloseButton" DrawingGrid.Column="1" Content="&#x00D7;" Width="28" Height="28" Padding="0" BorderThickness="0" Background="Transparent" IsVisible="{TemplateBinding IsCloseButtonVisible}" />
            </d:DrawingGrid>
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter" DrawingGrid.Row="1" Content="{TemplateBinding Content}" ContentTemplate="{TemplateBinding ContentTemplate}" Foreground="{TemplateBinding Foreground}" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingDrawer}" TargetType="{x:Type d:DrawingDrawer}" BasedOn="{StaticResource {x:Type d:DrawingOverlayPopup}}" />
  <ControlTheme x:Key="{x:Type d:DrawingNotification}" TargetType="{x:Type d:DrawingNotification}" BasedOn="{StaticResource {x:Type d:DrawingOverlayPopup}}" />
  <ControlTheme x:Key="{x:Type d:DrawingMessage}" TargetType="{x:Type d:DrawingMessage}" BasedOn="{StaticResource {x:Type d:DrawingOverlayPopup}}" />

  <ControlTheme x:Key="{x:Type d:DrawingSoftKeyboard}" TargetType="{x:Type d:DrawingSoftKeyboard}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="8" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingSoftKeyboardViewportPresenter x:Name="PART_KeyboardPresenter" PresentationMode="Adaptive">
          <d:DrawingBorder Background="{TemplateBinding Background}"
                           BorderBrush="{TemplateBinding BorderBrush}"
                           BorderThickness="{TemplateBinding BorderThickness}"
                           CornerRadius="{TemplateBinding CornerRadius}"
                           Padding="8">
            <d:DrawingSoftKeyboardPresenter KeySpacing="6" />
          </d:DrawingBorder>
        </d:DrawingSoftKeyboardViewportPresenter>
      </ControlTemplate>
    </Setter>
    <Style Selector="^[IsOpen=False]">
      <Setter Property="IsVisible" Value="False" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingCalendarDatePicker}" TargetType="{x:Type d:DrawingCalendarDatePicker}" BasedOn="{StaticResource {x:Type d:DrawingDatePicker}}" />

  <ControlTheme x:Key="{x:Type d:DrawingToggleSplitButton}" TargetType="{x:Type d:DrawingToggleSplitButton}" BasedOn="{StaticResource {x:Type d:DrawingSplitButton}}">
    <Style Selector="^:checked">
      <Setter Property="BorderBrush" Value="#18181B" />
      <Setter Property="Foreground" Value="#18181B" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTabStrip}" TargetType="{x:Type d:DrawingTabStrip}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="ItemsPanel">
      <ItemsPanelTemplate>
        <d:DrawingStack Orientation="Horizontal" Spacing="24" />
      </ItemsPanelTemplate>
    </Setter>
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid>
          <d:DrawingBorder Background="{TemplateBinding Background}">
            <d:DrawingListBoxPresenter x:Name="PART_ItemsPresenter" />
          </d:DrawingBorder>
          <d:DrawingBorder x:Name="PART_Divider" Height="1" VerticalAlignment="Bottom" Background="{TemplateBinding BorderBrush}" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTabStripItem}" TargetType="{x:Type d:DrawingTabStripItem}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="Padding" Value="0,12" />
    <Setter Property="HorizontalContentAlignment" Value="Center" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid>
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     Background="{TemplateBinding Background}"
                                     Foreground="{TemplateBinding Foreground}"
                                     Padding="{TemplateBinding Padding}"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          <d:DrawingBorder x:Name="PART_InkBar" Height="2" VerticalAlignment="Bottom" Background="#18181B" IsVisible="False" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:selected /template/ d|DrawingBorder#PART_InkBar">
      <Setter Property="IsVisible" Value="True" />
    </Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingToolBar}" TargetType="{x:Type d:DrawingToolBar}">
    <Setter Property="Background" Value="#FFFFFF" />
    <Setter Property="BorderBrush" Value="#E4E4E7" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CornerRadius" Value="6" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingToolBarPresenter x:Name="PART_ItemsPresenter">
            <d:DrawingButton x:Name="PART_OverflowButton" Content="..." IsVisible="{TemplateBinding HasOverflowItems}" Width="{TemplateBinding OverflowButtonExtent}" Height="{TemplateBinding OverflowButtonExtent}" />
            <d:DrawingToolBarPresenter.OverflowPopup>
              <d:DrawingFlyout x:Name="PART_OverflowPopup" MinWidth="160" MaxWidth="320" MaxPopupHeight="320">
                <d:DrawingScrollViewer MaxHeight="320">
                  <d:DrawingScrollViewer.Content>
                    <d:DrawingToolBarOverflowPresenter x:Name="PART_OverflowPresenter" Spacing="8" />
                  </d:DrawingScrollViewer.Content>
                </d:DrawingScrollViewer>
              </d:DrawingFlyout>
            </d:DrawingToolBarPresenter.OverflowPopup>
          </d:DrawingToolBarPresenter>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingCommandBar}" TargetType="{x:Type d:DrawingCommandBar}" BasedOn="{StaticResource {x:Type d:DrawingToolBar}}">
    <Setter Property="Spacing" Value="4" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingDockPanel>
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter" d:DrawingDockPanel.Dock="Left" VerticalAlignment="Center" Margin="8,0"
                                       Content="{TemplateBinding Content}" ContentTemplate="{TemplateBinding ContentTemplate}" />
            <d:DrawingToolBarPresenter x:Name="PART_ItemsPresenter" HorizontalAlignment="Right">
              <d:DrawingButton x:Name="PART_OverflowButton" Content="..." IsVisible="{TemplateBinding IsOverflowButtonVisible}" Width="{TemplateBinding OverflowButtonExtent}" Height="{TemplateBinding OverflowButtonExtent}" />
              <d:DrawingToolBarPresenter.OverflowPopup>
                <d:DrawingFlyout x:Name="PART_OverflowPopup" MinWidth="160" MaxWidth="320" MaxPopupHeight="320">
                  <d:DrawingScrollViewer MaxHeight="320">
                    <d:DrawingScrollViewer.Content>
                      <d:DrawingToolBarOverflowPresenter x:Name="PART_OverflowPresenter" Spacing="4" />
                    </d:DrawingScrollViewer.Content>
                  </d:DrawingScrollViewer>
                </d:DrawingFlyout>
              </d:DrawingToolBarPresenter.OverflowPopup>
            </d:DrawingToolBarPresenter>
          </d:DrawingDockPanel>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingTransitionContentControl}" TargetType="{x:Type d:DrawingTransitionContentControl}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingGrid>
            <d:DrawingTransitionLayer x:Name="PART_OutgoingPresenter" />
            <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                       Padding="{TemplateBinding Padding}"
                                       HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                       VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          </d:DrawingGrid>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingNavigationView}" TargetType="{x:Type d:DrawingNavigationView}" BasedOn="{StaticResource {x:Type d:DrawingTransitionContentControl}}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder Background="{TemplateBinding Background}"
                         BorderBrush="{TemplateBinding BorderBrush}"
                         BorderThickness="{TemplateBinding BorderThickness}"
                         CornerRadius="{TemplateBinding CornerRadius}">
          <d:DrawingDockPanel>
            <d:DrawingBorder x:Name="PART_NavigationBar" d:DrawingDockPanel.Dock="Top" Height="48" Padding="8,0" IsVisible="{TemplateBinding HasNavigationBar}">
              <d:DrawingGrid>
                <d:DrawingBorder Height="1" VerticalAlignment="Bottom" Margin="-8,0" Background="#E4E4E7" />
                <d:DrawingStack Orientation="Horizontal" Spacing="8" VerticalAlignment="Center">
                  <d:DrawingButton x:Name="PART_BackButton" Content="&lt;" IsVisible="{TemplateBinding IsBackButtonVisible}" />
                  <d:DrawingContentPresenter x:Name="PART_HeaderPresenter" Content="{TemplateBinding CurrentHeader}" Foreground="#18181B" VerticalAlignment="Center" FontSize="16" FontWeight="SemiBold" />
                </d:DrawingStack>
              </d:DrawingGrid>
            </d:DrawingBorder>
            <d:DrawingGrid>
              <d:DrawingTransitionLayer x:Name="PART_OutgoingPresenter" />
              <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                         Padding="{TemplateBinding Padding}"
                                         HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                         VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
            </d:DrawingGrid>
          </d:DrawingDockPanel>
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingSplitView}" TargetType="{x:Type d:DrawingSplitView}">
    <Setter Property="PaneBackground" Value="#FFFFFF" />
    <Setter Property="Foreground" Value="#18181B" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingSplitViewPanel ClipToBounds="True">
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     Background="{TemplateBinding Background}"
                                     Padding="{TemplateBinding Padding}"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          <d:DrawingRectangle x:Name="PART_LightDismissLayer" d:DrawingSplitViewPanel.Role="DismissLayer" Fill="Transparent" />
          <d:DrawingBorder x:Name="PART_PaneRoot" d:DrawingSplitViewPanel.Role="Pane" Background="{TemplateBinding PaneBackground}" ClipToBounds="True">
            <d:DrawingContentPresenter x:Name="PART_PanePresenter" Content="{TemplateBinding Pane}" ContentTemplate="{TemplateBinding PaneTemplate}" />
          </d:DrawingBorder>
        </d:DrawingSplitViewPanel>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:closed:overlay /template/ d|DrawingBorder#PART_PaneRoot"><Setter Property="IsHitTestVisible" Value="False" /></Style>
    <Style Selector="^:closed:inline /template/ d|DrawingBorder#PART_PaneRoot"><Setter Property="IsHitTestVisible" Value="False" /></Style>
    <Style Selector="^:lightdismiss /template/ d|DrawingRectangle#PART_LightDismissLayer"><Setter Property="Fill" Value="#73000000" /></Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingRefreshVisualizer}" TargetType="{x:Type d:DrawingRefreshVisualizer}">
    <Setter Property="IsHitTestVisible" Value="False" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="PART_Root" Width="36" Height="36" CornerRadius="18" Background="#FFFFFF" BorderBrush="#E4E4E7" BorderThickness="1">
          <d:DrawingSpin x:Name="PART_Spin" IsSpinning="False" HorizontalAlignment="Center" VerticalAlignment="Center" />
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:idle"><Setter Property="Opacity" Value="0" /></Style>
    <Style Selector="^:peeking"><Setter Property="Opacity" Value="0.6" /></Style>
    <Style Selector="^:refreshing /template/ d|DrawingSpin#PART_Spin"><Setter Property="IsSpinning" Value="True" /></Style>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingRefreshContainer}" TargetType="{x:Type d:DrawingRefreshContainer}">
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingGrid ClipToBounds="True">
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     Background="{TemplateBinding Background}"
                                     Padding="{TemplateBinding Padding}"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          <d:DrawingRefreshVisualizer x:Name="PART_RefreshVisualizer" HorizontalAlignment="Center" VerticalAlignment="Top" Margin="0,8,0,0" />
        </d:DrawingGrid>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingPipsPager}" TargetType="{x:Type d:DrawingPipsPager}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingStack Orientation="{TemplateBinding Orientation}" Spacing="4">
          <d:DrawingButton x:Name="PART_PreviousButton" Content="&lt;" Padding="0" MinWidth="24" IsVisible="{TemplateBinding IsPreviousButtonVisible}" IsEnabled="{TemplateBinding CanGoPrevious}" />
          <d:DrawingListBox x:Name="PART_PipsPagerList" VerticalAlignment="Center">
            <d:DrawingListBox.ItemsPanel>
              <ItemsPanelTemplate>
                <d:DrawingStack Orientation="Horizontal" />
              </ItemsPanelTemplate>
            </d:DrawingListBox.ItemsPanel>
          </d:DrawingListBox>
          <d:DrawingButton x:Name="PART_NextButton" Content="&gt;" Padding="0" MinWidth="24" IsVisible="{TemplateBinding IsNextButtonVisible}" IsEnabled="{TemplateBinding CanGoNext}" />
        </d:DrawingStack>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingDataValidationErrors}" TargetType="{x:Type d:DrawingDataValidationErrors}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingStack Orientation="Vertical">
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     HorizontalContentAlignment="{TemplateBinding HorizontalContentAlignment}"
                                     VerticalContentAlignment="{TemplateBinding VerticalContentAlignment}" />
          <d:DrawingContentPresenter x:Name="PART_Errors"
                                     Content="{TemplateBinding DisplayErrors}"
                                     ContentTemplate="{TemplateBinding ErrorTemplate}"
                                     IsVisible="{TemplateBinding HasErrors}"
                                     Foreground="#DC2626"
                                     FontSize="12"
                                     Margin="0,2,0,0"
                                     IsHitTestVisible="False" />
        </d:DrawingStack>
      </ControlTemplate>
    </Setter>
  </ControlTheme>

  <ControlTheme x:Key="{x:Type d:DrawingWindowCaptionButtons}" TargetType="{x:Type d:DrawingWindowCaptionButtons}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingStack Orientation="Horizontal" IsVisible="{TemplateBinding IsAvailable}">
          <d:DrawingButton x:Name="PART_MinimizeButton" Content="-" Width="42" Padding="0" BorderThickness="0" Background="Transparent" IsVisible="{TemplateBinding IsMinimizeVisible}" Command="{Binding MinimizeCommand, RelativeSource={RelativeSource TemplatedParent}}" />
          <d:DrawingButton x:Name="PART_MaximizeButton" Content="&#x25A1;" Width="42" Padding="0" BorderThickness="0" Background="Transparent" IsVisible="{TemplateBinding IsMaximizeVisible}" Command="{Binding MaximizeRestoreCommand, RelativeSource={RelativeSource TemplatedParent}}" />
          <d:DrawingButton x:Name="PART_CloseButton" Content="&#x00D7;" Width="42" Padding="0" BorderThickness="0" Background="Transparent" IsVisible="{TemplateBinding IsCloseVisible}" Command="{Binding CloseCommand, RelativeSource={RelativeSource TemplatedParent}}" />
        </d:DrawingStack>
      </ControlTemplate>
    </Setter>
  </ControlTheme>
</ResourceDictionary>
""";
        return XDocument.Parse(xaml);
    }

    public static XDocument CreateResourcesIndex(string name)
    {
        var xaml = $$"""
<ResourceDictionary xmlns="{{ResourcesNs.NamespaceName}}"
                    xmlns:x="{{XamlNs.NamespaceName}}">
  <!-- Standalone lookless resources for {{name}} (ControlThemes + Tokens, Scheme A). -->
  <ResourceDictionary.MergedDictionaries>
    <ResourceInclude Source="Themes/ControlThemes.mxaml" />
    <ResourceInclude Source="{{name}}Tokens.mxaml" />
  </ResourceDictionary.MergedDictionaries>
</ResourceDictionary>
""";
        return XDocument.Parse(xaml);
    }

    public static string CreateThemeClass(string rootNamespace, string name) => $$"""
using MicroSugar.Mxui.DrawControls;

namespace {{rootNamespace}};

/// <summary>
/// Standalone Scheme-A lookless theme package for {{name}} (zero dependency on Mxui.DrawControls.Styles).
/// </summary>
public sealed class {{name}}Theme : IDrawingPassiveLayoutStyle
{
    public DrawingResourceDictionary Resources { get; } = {{name}}Resources.Create();

    public IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0)
    {
        if (root is null) throw new ArgumentNullException(nameof(root));
        if (root.IsDisposed) throw new ObjectDisposedException(nameof(root));
        var styles = new DrawingStyles();
        styles.Resources.MergedDictionaries.Add(Resources);
        styles.Add({{name}}StylesSheet.Create());
        return styles.Attach(root, applicationScope, scopeDepth);
    }
}
""";
}
