using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataContextBindingContractTests
{
    private sealed class Source : INotifyPropertyChanged
    {
        private string? _caption;
        private Profile? _profile;
        public string? Caption
        {
            get => _caption;
            set { _caption = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Caption))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
        public Profile? Profile
        {
            get => _profile;
            set { _profile = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Profile))); }
        }
    }

    private sealed class Profile : INotifyPropertyChanged
    {
        private string? _caption;
        public string? Caption
        {
            get => _caption;
            set { _caption = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Caption))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private sealed class ThrowingSource : INotifyPropertyChanged
    {
        private PropertyChangedEventHandler? _changed;
        public int Subscribers { get; private set; }
        public string Caption => throw new InvalidOperationException("getter failed");
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { _changed += value; Subscribers++; }
            remove { _changed -= value; Subscribers--; }
        }
    }

    // as in WPF, StringFormat formats source values only; FallbackValue and TargetNullValue are shown as given
    // ({Binding T, StringFormat='{0:0.0} °C', TargetNullValue=N/A} shows "N/A", not "N/A °C").
    private sealed class FlagsPanel : DrawingPanel
    {
        internal static readonly BindableProperty<FlagsPanel, FileAccess?> AccessProperty =
            BindableProperty<FlagsPanel, FileAccess?>.Create("Access", null);
    }

    [TestMethod]
    public void BoxedTextSupportsNullableFlagsAndBoolean()
    {
        using var panel = new FlagsPanel { DataContext = new object() };
        panel.SetDataContextBinding(FlagsPanel.AccessProperty,
            new DrawingBindingPathSegment(typeof(object), static _ => "read, WRITE", "Access"));
        Assert.AreEqual(FileAccess.ReadWrite, panel.GetValue(FlagsPanel.AccessProperty));
        panel.SetDataContextBinding(DrawingElement.IsVisibleProperty,
            new DrawingBindingPathSegment(typeof(object), static _ => "false", "Visible"));
        Assert.IsFalse(panel.IsVisible);
    }

    [TestMethod]
    public void BoxedStringConvertsOnlyWithoutAnExplicitConverter()
    {
        using var button = new DrawingButton { DataContext = new object() };
        var value = new DrawingBindingPathSegment(typeof(object), static _ => "riGHT", "Value");
        button.SetDataContextBinding(DrawingElement.HorizontalAlignmentProperty, value);
        Assert.AreEqual(HorizontalAlignment.Right, button.HorizontalAlignment);
        button.SetDataContextBinding(DrawingElement.WidthProperty,
            new DrawingBindingPathSegment(typeof(object), static _ => "12.5", "Width"));
        Assert.AreEqual(12.5, button.Width);
        button.SetDataContextBinding(DrawingElement.WidthProperty,
            new DrawingBindingValueOptions(true, 5d, false, null), value);
        Assert.AreEqual(5d, button.Width);
        button.SetDataContextBinding(DrawingElement.WidthProperty,
            new DrawingBindingValueOptions(true, 7d, false, null, new DrawingBindingValueConverter(_ => "24")), value);
        Assert.AreEqual(7d, button.Width);
    }

    [TestMethod]
    public void StringFormatFormatsSourceValuesButNotFallbackOrTargetNullValues()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        button.SetDataContextBinding(DrawingButton.ContentProperty,
            new DrawingBindingValueOptions(true, "Missing", true, "Empty", stringFormat: "[{0}]"),
            new DrawingBindingPathSegment(typeof(Source), static source => ((Source)source).Caption,
                nameof(Source.Caption)));
        Assert.AreEqual("Missing", button.Content);
        var model = new Source();
        panel.DataContext = model;
        Assert.AreEqual("Empty", button.Content);
        model.Caption = "Ready";
        Assert.AreEqual("[Ready]", button.Content);
        model.Caption = null;
        Assert.AreEqual("Empty", button.Content);
        button.ClearBinding(DrawingButton.ContentProperty);
        model.Caption = "Stale";
        Assert.AreNotEqual("[Stale]", button.Content);

        // A resource-backed TargetNullValue (as {loc:Loc} produces) is not formatted either, and follows the resource.
        model.Caption = null;
        using var text = new DrawingTextBlock();
        panel.Resources["na"] = "No reading";
        panel.Children.Add(text);
        text.SetDataContextBinding(DrawingTextBlock.TextProperty,
            new DrawingBindingValueOptions(false, null, true, new DrawingBindingDynamicResource("na", typeof(string)), stringFormat: "{0} °C"),
            new DrawingBindingPathSegment(typeof(Source), static source => ((Source)source).Caption, nameof(Source.Caption)));
        Assert.AreEqual("No reading", text.Text);
        panel.Resources["na"] = "无读数";
        Assert.AreEqual("无读数", text.Text);
        model.Caption = "21.5";
        Assert.AreEqual("21.5 °C", text.Text);
    }

    [TestMethod]
    public void StringFormatAppliesAfterSourceBindingConversion()
    {
        using var button = new DrawingButton { Width = 3 };
        button.SetSourceBinding(DrawingButton.ContentProperty, DrawingSourceReference.Self,
            static element => ((DrawingButton)element).Width, nameof(DrawingElement.Width),
            new DrawingBindingValueOptions(false, null, false, null,
                new DrawingBindingValueConverter(static value =>
                    ((double)value!).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                stringFormat: "Width={0}"));
        Assert.AreEqual("Width=3", button.Content);
        button.Width = 12;
        Assert.AreEqual("Width=12", button.Content);
        button.ClearBinding(DrawingButton.ContentProperty);
        button.Width = 20;
        Assert.AreNotEqual("Width=20", button.Content);
    }

    [TestMethod]
    public void InvalidRuntimeStringFormatIsRejectedBeforeBindingAttachment()
    {
        Assert.ThrowsExactly<FormatException>(() =>
            new DrawingBindingValueOptions(false, null, false, null, stringFormat: "{1}"));
        using var button = new DrawingButton();
        var options = new DrawingBindingValueOptions(false, null, false, null, stringFormat: "{0}");
        Assert.ThrowsExactly<ArgumentException>(() => button.SetDataContextBinding(
            DrawingElement.WidthProperty, options,
            new DrawingBindingPathSegment(typeof(Source), static source => ((Source)source).Caption,
                nameof(Source.Caption))));
        Assert.ThrowsExactly<ArgumentException>(() => button.SetSourceBinding(
            DrawingElement.WidthProperty, DrawingSourceReference.Self,
            static element => ((DrawingButton)element).Width, nameof(DrawingElement.Width), options));
        Assert.AreEqual(ValueSource.Default, button.GetValueSource(DrawingElement.WidthProperty));
    }

    [TestMethod]
    public void StaticBindingOptionResourceChecksLookupAndRuntimeType()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        panel.Resources.Add("message", "Missing");
        Assert.AreEqual("Missing", DrawingBindingResource.ResolveStatic(button, "message", typeof(string)));
        Assert.ThrowsExactly<KeyNotFoundException>(() =>
            DrawingBindingResource.ResolveStatic(button, "absent", typeof(string)));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingBindingResource.ResolveStatic(button, "message", typeof(double)));
        panel.Resources["message"] = "Changed";
        Assert.AreEqual("Changed", DrawingBindingResource.ResolveStatic(button, "message", typeof(string)));
    }

    [TestMethod]
    public void TracksInheritedDataContextReplacementAndSourceNotifications()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        button.SetStyleValue(DrawingButton.ContentProperty, "Style");
        panel.Children.Add(button);
        button.SetDataContextBinding(DrawingButton.ContentProperty, typeof(Source),
            static source => ((Source)source).Caption, nameof(Source.Caption));
        Assert.AreEqual("Style", button.Content);
        var first = new Source { Caption = "First" };
        panel.DataContext = first;
        Assert.AreEqual("First", button.Content);
        Assert.AreEqual(ValueSource.Binding, button.GetValueSource(DrawingButton.ContentProperty));
        first.Caption = "Updated";
        Assert.AreEqual("Updated", button.Content);
        var second = new Source { Caption = "Second" };
        panel.DataContext = second;
        Assert.AreEqual("Second", button.Content);
        first.Caption = "Stale";
        Assert.AreEqual("Second", button.Content);
        panel.DataContext = new object();
        Assert.AreEqual("Style", button.Content);
        panel.DataContext = second;
        Assert.AreEqual("Second", button.Content);
        button.ClearBinding(DrawingButton.ContentProperty);
        Assert.AreEqual("Style", button.Content);
        second.Caption = "After detach";
        Assert.AreEqual("Style", button.Content);
    }

    [TestMethod]
    public void MultiSegmentPathRebindsAfterIntermediateReplacement()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        button.SetStyleValue(DrawingButton.ContentProperty, "Style");
        button.SetDataContextBinding(DrawingButton.ContentProperty,
            new DrawingBindingPathSegment(typeof(Source), static source => ((Source)source).Profile, nameof(Source.Profile)),
            new DrawingBindingPathSegment(typeof(Profile), static source => ((Profile)source).Caption, nameof(Profile.Caption)));
        var firstProfile = new Profile { Caption = "First" };
        var model = new Source { Profile = firstProfile };
        panel.DataContext = model;
        Assert.AreEqual("First", button.Content);
        firstProfile.Caption = "Changed";
        Assert.AreEqual("Changed", button.Content);
        var secondProfile = new Profile { Caption = "Second" };
        model.Profile = secondProfile;
        Assert.AreEqual("Second", button.Content);
        firstProfile.Caption = "Stale";
        Assert.AreEqual("Second", button.Content);
        model.Profile = null;
        Assert.AreEqual("Style", button.Content);
        model.Profile = secondProfile;
        Assert.AreEqual("Second", button.Content);
        panel.DataContext = new Source { Profile = new Profile { Caption = "New model" } };
        secondProfile.Caption = "Stale again";
        Assert.AreEqual("New model", button.Content);
        button.ClearBinding(DrawingButton.ContentProperty);
        Assert.AreEqual("Style", button.Content);
    }

    [TestMethod]
    public void FallbackAndTargetNullDistinguishMissingPathFromNullLeaf()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        button.SetStyleValue(DrawingButton.ContentProperty, "Style");
        button.SetDataContextBinding(DrawingButton.ContentProperty,
            new DrawingBindingValueOptions(true, "Missing", true, "Empty"),
            new DrawingBindingPathSegment(typeof(Source), static source => ((Source)source).Profile, nameof(Source.Profile)),
            new DrawingBindingPathSegment(typeof(Profile), static source => ((Profile)source).Caption, nameof(Profile.Caption)));
        Assert.AreEqual("Missing", button.Content);
        var model = new Source();
        panel.DataContext = model;
        Assert.AreEqual("Missing", button.Content);
        var profile = new Profile();
        model.Profile = profile;
        Assert.AreEqual("Empty", button.Content);
        profile.Caption = "Ready";
        Assert.AreEqual("Ready", button.Content);
        model.Profile = null;
        Assert.AreEqual("Missing", button.Content);
        button.ClearBinding(DrawingButton.ContentProperty);
        Assert.AreEqual("Style", button.Content);
    }

    [TestMethod]
    public void DynamicOptionResourcesFollowScopeAndStopAfterBindingRemoval()
    {
        using var firstScope = new DrawingPanel();
        using var secondScope = new DrawingPanel();
        using var button = new DrawingButton();
        button.SetStyleValue(DrawingButton.ContentProperty, "Style");
        firstScope.Resources["missing"] = "First missing";
        firstScope.Resources["empty"] = "First empty";
        secondScope.Resources["missing"] = "Second missing";
        secondScope.Resources["empty"] = "Second empty";
        firstScope.Children.Add(button);
        button.SetDataContextBinding(DrawingButton.ContentProperty,
            new DrawingBindingValueOptions(true, new DrawingBindingDynamicResource("missing", typeof(string)),
                true, new DrawingBindingDynamicResource("empty", typeof(string))),
            new DrawingBindingPathSegment(typeof(Source), static source => ((Source)source).Caption, nameof(Source.Caption)));
        Assert.AreEqual("First missing", button.Content);
        firstScope.Resources["missing"] = "Updated missing";
        Assert.AreEqual("Updated missing", button.Content);
        firstScope.DataContext = new Source();
        Assert.AreEqual("First empty", button.Content);
        firstScope.Resources["empty"] = "Updated empty";
        Assert.AreEqual("Updated empty", button.Content);
        firstScope.Resources.Remove("empty");
        Assert.AreEqual("Style", button.Content);
        firstScope.DataContext = null;
        firstScope.Resources.Remove("missing");
        Assert.AreEqual("Style", button.Content);
        firstScope.Children.Remove(button);
        secondScope.Children.Add(button);
        Assert.AreEqual("Second missing", button.Content);
        Assert.ThrowsExactly<InvalidOperationException>(() => secondScope.Resources["missing"] = 5d);
        secondScope.Resources["missing"] = "Restored";
        Assert.AreEqual("Restored", button.Content);
        button.ClearBinding(DrawingButton.ContentProperty);
        Assert.AreEqual("Style", button.Content);
        secondScope.Resources["missing"] = "After removal";
        Assert.AreEqual("Style", button.Content);
    }

    [TestMethod]
    public void GetterFailureReleasesObserverSubscriptions()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        var source = new ThrowingSource();
        panel.DataContext = source;
        panel.Children.Add(button);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            button.SetDataContextBinding(DrawingButton.ContentProperty, typeof(ThrowingSource),
                static value => ((ThrowingSource)value).Caption, nameof(ThrowingSource.Caption)));
        Assert.AreEqual(0, source.Subscribers);
        Assert.AreEqual(ValueSource.Default, button.GetValueSource(DrawingButton.ContentProperty));
    }

    [TestMethod]
    public void ConverterRunsOnlyForResolvedPathBeforeTargetNullSubstitution()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        var calls = 0;
        button.SetDataContextBinding(DrawingElement.WidthProperty,
            new DrawingBindingValueOptions(true, 5d, true, 0d,
                new DrawingBindingValueConverter(value =>
                {
                    calls++;
                    return value is string text ? (double)text.Length : null;
                })),
            new DrawingBindingPathSegment(typeof(Source), static source => ((Source)source).Profile, nameof(Source.Profile)),
            new DrawingBindingPathSegment(typeof(Profile), static source => ((Profile)source).Caption, nameof(Profile.Caption)));
        Assert.AreEqual(5d, button.Width);
        Assert.AreEqual(0, calls);
        var profile = new Profile();
        panel.DataContext = new Source { Profile = profile };
        Assert.AreEqual(0d, button.Width);
        Assert.AreEqual(1, calls);
        profile.Caption = "Hello";
        Assert.AreEqual(5d, button.Width);
        Assert.AreEqual(2, calls);
        panel.DataContext = null;
        Assert.AreEqual(5d, button.Width);
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public void DynamicConverterParameterReevaluatesAndWithdrawsOnMissingResource()
    {
        using var firstScope = new DrawingPanel();
        using var secondScope = new DrawingPanel();
        using var button = new DrawingButton();
        button.SetStyleValue(DrawingElement.WidthProperty, 9d);
        button.DataContext = new Source { Caption = "abc" };
        firstScope.Children.Add(button);
        var calls = 0;
        button.SetDataContextBinding(DrawingElement.WidthProperty,
            new DrawingBindingValueOptions(false, null, false, null,
                new DrawingBindingValueConverter((value, parameter) =>
                { calls++; return (double)((string)value!).Length + (double)parameter!; }),
                true, new DrawingBindingDynamicResource("offset", typeof(double))),
            new DrawingBindingPathSegment(typeof(Source), static source => ((Source)source).Caption, nameof(Source.Caption)));
        Assert.AreEqual(9d, button.Width);
        Assert.AreEqual(0, calls);
        firstScope.Resources["offset"] = 2d;
        Assert.AreEqual(5d, button.Width);
        Assert.AreEqual(1, calls);
        firstScope.Resources["offset"] = 4d;
        Assert.AreEqual(7d, button.Width);
        firstScope.Resources.Remove("offset");
        Assert.AreEqual(9d, button.Width);
        firstScope.Children.Remove(button);
        secondScope.Resources["offset"] = 1d;
        secondScope.Children.Add(button);
        Assert.AreEqual(4d, button.Width);
        firstScope.Resources["offset"] = 100d;
        Assert.AreEqual(4d, button.Width);
        button.ClearBinding(DrawingElement.WidthProperty);
        secondScope.Resources["offset"] = 8d;
        Assert.AreEqual(9d, button.Width);
    }
}
