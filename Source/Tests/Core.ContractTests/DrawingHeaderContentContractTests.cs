using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Header/content regions, borrowed visuals, templates and the Ant Design card chrome.</summary>
[TestClass]
public sealed class DrawingHeaderContentContractTests
{
    private static T Part<T>(DrawingHeaderContentControl card, string name) where T : class, IDrawingElement => card.TemplateNameScope!.Get<T>(name);

    [TestMethod]
    public void RegionsFollowTheirDataAndAScalarHeaderKeepsItsVisual()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            var model = new Model();
            using var card = new DrawingHeaderContentControl { Width = 700, Content = "Body\nSecond line", HeaderExtra = "Extra", Footer = "Footer" };
            card.SetBinding(DrawingHeaderContentControl.HeaderProperty, new TypedBinding<Model, object?>(model, static value => value.Title, nameof(Model.Title)));
            host.Scene.Children.Add(card);
            host.Paint();
            var header = Part<DrawingHeaderContentPresenter>(card, "PART_HeaderPresenter");
            Assert.IsTrue(card.HasHeader && card.HasHeaderExtra && card.HasHeaderArea && card.HasFooter && !card.HasCover);
            Assert.AreEqual("Body\nSecond line", ((DrawingTextBlock)Part<DrawingContentPresenter>(card, "PART_ContentPresenter").PresentedContent!).Text);
            var text = (DrawingTextBlock)header.PresentedContent!;
            Assert.AreEqual(TextLayoutTrimming.CharacterEllipsis, text.Trimming);
            model.Title = "Updated";
            host.Paint();
            Assert.AreSame(text, header.PresentedContent);
            Assert.AreEqual("Updated", text.Text);

            card.FlowDirection = DrawingFlowDirection.RightToLeft;
            host.Paint();
            Assert.IsTrue(Part<DrawingHeaderContentPresenter>(card, "PART_HeaderExtraPresenter").LayoutRect.X < header.LayoutRect.X);
            card.Header = null;
            host.Paint();
            Assert.IsTrue(!card.HasHeader && card.HasHeaderArea, "The extra region alone keeps the header area.");
            card.HeaderExtra = null;
            host.Paint();
            Assert.IsFalse(card.HasHeaderArea);
        });
    }

    [TestMethod]
    public void CardSizeAndVariantComeFromTheThemeAndLocalPaddingWins()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            using var card = new DrawingHeaderContentControl { Width = 700, Header = "Title", Content = "Body" };
            host.Scene.Children.Add(card);
            CardAssist.SetSize(card, CardSize.Small);
            host.Paint();
            Assert.AreEqual(new Thickness(12), card.Padding);
            Assert.AreEqual(38, Part<DrawingBorder>(card, "PART_Header").MinHeight);
            Assert.AreEqual(14, Part<DrawingHeaderContentPresenter>(card, "PART_HeaderPresenter").FontSize);
            card.Padding = new Thickness(7);
            CardAssist.SetSize(card, CardSize.Medium);
            host.Paint();
            Assert.AreEqual(new Thickness(7), card.Padding);
            CardAssist.SetVariant(card, CardVariant.Borderless);
            host.Paint();
            Assert.AreEqual(new Thickness(0), card.BorderThickness);
            CardAssist.SetVariant(card, CardVariant.Outlined);
            CardAssist.SetIsInner(card, true);
            host.Paint();
            Assert.IsNotNull(Part<DrawingBorder>(card, "PART_Header").Background);
        });
    }

    [TestMethod]
    public void BorrowedVisualsSurviveTemplateReplacementAndDetachWhenReplaced()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            using var header = new DrawingTextBlock { Text = "Header" };
            using var body = new DrawingTextBlock { Text = "Body" };
            using var footer = new DrawingButton { Content = "Footer", Height = 28 };
            var cover = new DrawingBorder { Width = 200, Height = 40 };
            using var card = new DrawingHeaderContentControl { Width = 700, Header = header, Cover = cover, Footer = footer, Content = body };
            host.Scene.Children.Add(card);
            host.Paint();
            var oldHeader = Part<DrawingHeaderContentPresenter>(card, "PART_HeaderPresenter");
            var oldBody = Part<DrawingContentPresenter>(card, "PART_ContentPresenter");
            Assert.AreSame(card, header.LogicalParent);
            Assert.AreSame(header, oldHeader.PresentedContent);
            Assert.AreSame(body, oldBody.PresentedContent);
            card.HeaderExtra = header;
            Assert.IsNull(card.HeaderExtra, "A visual cannot occupy two regions.");

            card.Template = new DrawingControlTemplate(_ =>
            {
                var layout = new DrawingStack();
                layout.Children.Add(new DrawingHeaderContentPresenter());
                layout.Children.Add(new DrawingContentPresenter());
                layout.Children.Add(new DrawingHeaderContentPresenter());
                layout.Children.Add(new DrawingHeaderContentPresenter());
                return layout;
            }, context =>
            {
                var children = ((DrawingStack)context.Root).Children;
                context.RegisterName("PART_HeaderPresenter", children[0]);
                context.RegisterName("PART_ContentPresenter", children[1]);
                context.PresentContent((DrawingContentPresenter)children[1]);
                context.RegisterName("PART_CoverPresenter", children[2]);
                context.RegisterName("PART_FooterPresenter", children[3]);
            });
            host.Paint();
            Assert.IsTrue(oldHeader.IsDisposed && oldBody.IsDisposed);
            Assert.IsFalse(header.IsDisposed || body.IsDisposed || cover.IsDisposed || footer.IsDisposed);
            Assert.AreSame(header, Part<DrawingHeaderContentPresenter>(card, "PART_HeaderPresenter").PresentedContent);

            card.Header = "Replacement";
            Assert.IsTrue(header.LogicalParent is null && header.VisualParent is null && !header.IsDisposed);
            cover.Dispose();
            Assert.IsTrue(card.Cover is null && !card.HasCover, "A region forgets a visual that its owner disposed.");
            card.Footer = null;
            Assert.IsTrue(footer.LogicalParent is null && !footer.IsDisposed);
        });
    }

    [TestMethod]
    public void RegionTemplatesReceiveTheModelAndTheirButtonsRespectCanExecute()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            var model = new Model();
            using var card = new DrawingHeaderContentControl
            {
                Width = 700, Header = model, Content = model,
                HeaderTemplate = new DrawingDataTemplate(data =>
                {
                    var text = new DrawingTextBlock();
                    text.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<Model, string>((Model)data!, static value => value.Title, nameof(Model.Title)));
                    return text;
                }),
                ContentTemplate = new DrawingDataTemplate(data => new DrawingButton { Content = "Action", Command = ((Model)data!).Open, Width = 100, Height = 30 }),
            };
            host.Scene.Children.Add(card);
            host.Paint();
            var header = (DrawingTextBlock)Part<DrawingHeaderContentPresenter>(card, "PART_HeaderPresenter").PresentedContent!;
            Assert.AreSame(model, header.DataContext);
            model.Title = "Changed";
            Assert.AreEqual("Changed", header.Text);
            var action = (DrawingButton)Part<DrawingContentPresenter>(card, "PART_ContentPresenter").PresentedContent!;
            host.Click(action);
            Assert.AreEqual(1, model.Open.Runs);
            model.Open.Allow(false);
            host.Click(action);
            Assert.AreEqual(1, model.Open.Runs);
        });
    }

    [TestMethod]
    public void LoadingAndHoverMotionFollowEveryMotionGate()
    {
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var host = new ThemedSceneHarness(drawing);
            using var card = new DrawingHeaderContentControl { Width = 700, Margin = new Thickness(24), Header = "Title", Content = "Body" };
            CardAssist.SetIsLoading(card, true);
            host.Scene.Children.Add(card);
            host.Paint();
            var loading = Part<AntDesignCardSkeleton>(card, "PART_Loading");
            Assert.IsTrue(loading.IsVisible && loading.IsAnimating);
            Assert.IsFalse(Part<DrawingContentPresenter>(card, "PART_ContentPresenter").IsVisible);
            host.App.DrawingAnimationsEnabled = false;
            host.Paint();
            Assert.IsFalse(loading.IsAnimating, "Application gate.");
            host.App.DrawingAnimationsEnabled = true;
            host.Paint();
            Assert.IsTrue(loading.IsAnimating);
            host.Scene.IsReducedMotionPreferred = true;
            host.Paint();
            Assert.IsFalse(loading.IsAnimating, "Reduced motion.");
            host.Scene.IsReducedMotionPreferred = false;
            card.IsVisible = false;
            host.Paint();
            Assert.IsFalse(loading.IsAnimating, "Hidden card.");
            card.IsVisible = true;
            host.Paint();
            Assert.IsTrue(loading.IsAnimating);

            CardAssist.SetIsLoading(card, false);
            CardAssist.SetIsHoverable(card, true);
            host.Paint();
            var chrome = Part<AntDesignCardBorder>(card, "PART_Card");
            host.Move(ThemedSceneHarness.Center(card));
            host.Paint();
            host.Paint(100);
            Assert.IsTrue(chrome.ShadowAmount is > 0 and < 1, $"Shadow {chrome.ShadowAmount}");
            host.App.DrawingAnimationsEnabled = false;
            host.Paint();
            Assert.AreEqual(1, chrome.ShadowAmount, "Disabling motion completes a finite transition.");
            host.Move(new Point(1090, 990));
            host.Paint();
            Assert.AreEqual(chrome.BaseShadow, chrome.ShadowAmount);

            card.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root));
            host.Paint();
            Assert.IsTrue(chrome.IsDisposed && loading.IsDisposed && !loading.IsAnimating);
        });
    }

    [TestMethod]
    public void ThirdPartyPresentersAndThemesNeedNoAntDesign()
    {
        using var scene = new DrawingScene(null);
        var presenter = new Presenter();
        using var card = new DrawingHeaderContentControl { Header = "Third party", Content = "Body" };
        card.Template = new DrawingControlTemplate(_ => presenter, context => context.RegisterName("PART_HeaderPresenter", context.Root));
        scene.Children.Add(card);
        card.Measure(600, 300);
        card.Arrange(new Rect(0, 0, 600, 300));
        var region = presenter.Context!;
        Assert.IsTrue(region.IsActive);
        Assert.AreEqual("Third party", region.Content);
        card.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root));
        card.Measure(600, 300);
        Assert.IsFalse(region.IsActive, "A retired presenter loses its region.");
        Assert.IsFalse(typeof(DrawingHeaderContentControl).Assembly.GetReferencedAssemblies().Any(value => value.Name!.EndsWith(".Styles", StringComparison.Ordinal)));
    }

    private sealed class Presenter : DrawingPanel, IDrawingHeaderContentPresenter
    {
        internal IDrawingHeaderContentPresentationContext? Context { get; private set; }
        public IDisposable Attach(IDrawingHeaderContentPresentationContext context) { Context = context; return new Lease(this); }
        public void Synchronize() { }
        public void Clear() { }
        private sealed class Lease(Presenter owner) : IDisposable { public void Dispose() => owner.Context = null; }
    }

    private sealed class Model : INotifyPropertyChanged
    {
        private string _title = "Bound title";
        public string Title { get => _title; set { _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
        internal OpenCommand Open { get; } = new();
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private sealed class OpenCommand : ICommand
    {
        private bool _allowed = true;
        internal int Runs { get; private set; }
        internal void Allow(bool value) { _allowed = value; CanExecuteChanged?.Invoke(this, EventArgs.Empty); }
        public bool CanExecute(object? parameter) => _allowed;
        public void Execute(object? parameter) => Runs++;
        public event EventHandler? CanExecuteChanged;
    }
}
