using System.Text;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class DataTransferTests
{
    private sealed class InlineDispatcher : MxuiDispatcherBase
    { public override bool IsInvokeRequired => false; protected override void Post(Action action) => action(); }
    private class Clipboard : ITextClipboard, IClipboardDataProvider
    {
        public bool IsTextSupported => true;
        public DataTransferPackage Data = DataTransferPackage.Empty;
        public bool Accept = true;
        public TaskCompletionSource<DataTransferPackage?>? Pending;
        public Task<bool> SetTextAsync(string? text) { Data = DataTransferPackage.Empty.WithText(text); return Task.FromResult(Accept); }
        public Task<string?> GetTextAsync() => Task.FromResult(Data.GetText());
        public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken token = default) { if (Accept) Data = data; return Task.FromResult(Accept); }
        public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken token = default) => Pending?.Task ?? Task.FromResult<DataTransferPackage?>(Data.Select(formats));
    }
    private sealed class Provider : Clipboard, IClipboardProvider
    {
        public bool IsSupported => true;
        public bool IsImageSupported => false;
        public bool IsChangedNotificationSupported => false;
        public Task<bool> SetImageAsync(ClipboardImage image) => Task.FromResult(false);
        public Task<ClipboardImage?> GetImageAsync() => Task.FromResult<ClipboardImage?>(null);
        public void StartWatching() { }
        public void StopWatching() { }
        public event EventHandler? Changed { add { } remove { } }
    }
    [TestMethod]
    public void ApplicationFacadeRelaysTheWholePackageAndCancellationWithoutASecondClipboard()
    {
        var service = new ClipboardService(); var provider = new Provider(); service.Attach(provider);
        var data = DataTransferPackage.Empty.WithText("a").WithBytes("application/x-custom", new byte[] { 0, 254 });
        Assert.IsTrue(service.SetDataAsync(data).GetAwaiter().GetResult()); Assert.AreSame(data, provider.Data);
        var read = service.GetDataAsync(new[] { "application/x-custom" }).GetAwaiter().GetResult()!;
        Assert.AreEqual(1, read.Formats.Count); CollectionAssert.AreEqual(new byte[] { 0, 254 }, read.GetBytes("application/x-custom")!);
        Assert.IsTrue(service.GetCapabilities().HasFlag(ClipboardCapabilities.WriteData));
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => service.SetDataAsync(data, cancel.Token));
        service.Attach(null); Assert.IsNull(service.GetDataAsync(data.Formats).GetAwaiter().GetResult());
    }
    [TestMethod]
    public void PackageOwnsBytesCanonicalizesMimeAndKeepsAllRepresentations()
    {
        var bytes = new byte[] { 0, 255, 7 }; var data = DataTransferPackage.Empty.WithText("plain").WithText("<b>plain</b>", DataTransferPackage.Html).WithBytes("Application/X-Test", bytes);
        bytes[0] = 99; var output = data.GetBytes("application/x-test")!; output[1] = 1;
        CollectionAssert.AreEqual(new byte[] { 0, 255, 7 }, data.GetBytes("application/x-test")!);
        Assert.AreEqual(3, data.Formats.Count); Assert.AreEqual("plain", data.GetText());
        Assert.IsNull(DataTransferPackage.Empty.GetText()); Assert.AreEqual(2, data.WithBytes("application/x-test", null).Formats.Count);
    }
    [TestMethod, DataRow("bad"), DataRow("text/plain; charset=utf-8"), DataRow("x/y\r\nInjected"), DataRow("x//y")]
    public void MimeValidationRejectsAmbiguousOrInjectedFormats(string format) => Assert.ThrowsExactly<ArgumentException>(() => DataTransferPackage.Empty.WithText("x", format));
    [TestMethod]
    public void PackageRejectsDuplicateFormatsAndOversizedPayloads()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DataTransferPackage(new[] { new KeyValuePair<string, byte[]>("text/plain", new byte[1]), new("TEXT/PLAIN", new byte[1]) }));
        Assert.ThrowsExactly<ArgumentException>(() => DataTransferPackage.Empty.WithBytes("application/x-test", new byte[DataTransferPackage.MaximumBytes + 1]));
    }
    [TestMethod]
    public void SurfaceDropKeepsExplicitLegacyTextBesideCustomRepresentations()
    {
        TestAppContext.EnsureInitialized();
        using var root = new Panel(); using var target = new Panel(); root.Children.Add(target);
        root.Arrange(new(0, 0, 300, 100)); target.Arrange(new(0, 0, 300, 100));
        DragData? dropped = null; target.EnableDropTarget().Drop += (_, args) => { dropped = args.Data; args.Effect = DragEffect.Copy; };
        var data = DataTransferPackage.Empty.WithBytes("application/x-test", new byte[] { 17 });
        Assert.AreEqual(DragEffect.Copy, DragDrop.RouteSurfaceDrop(root, 10, 10, "legacy", null, data));
        Assert.AreEqual("legacy", dropped!.Text); CollectionAssert.AreEqual(new byte[] { 17 }, dropped.Data.GetBytes("application/x-test")!);
    }
    [TestMethod]
    public void CfHtmlOffsetsUseUtf8AndRejectBrokenOffsets()
    {
        const string html = "<b>中文 😀</b>"; var native = WindowsHtmlClipboard.Encode(html);
        Assert.AreEqual(html, WindowsHtmlClipboard.Decode(native));
        Assert.ThrowsExactly<FormatException>(() => WindowsHtmlClipboard.Decode("Version:1.0\r\nStartFragment:900\r\nEndFragment:999\r\n"));
    }
    [TestMethod]
    public void RichPrivateFormatPreservesStyleAlphaAndEmbeddedFontCandidates()
    {
        var family = FontFamily.Embedded("brand").WithFallback(new(FontFamilySourceKind.Installed, "Arial"));
        var source = new RichTextDocument(new[] { new RichTextRun("abc", new(FontDescriptor.ForFamily(family, 22, FontWeight.Bold), new Color(120, 1, 2, 3))) });
        var result = RichTextTransfer.Import(RichTextTransfer.Export(source))!;
        Assert.AreEqual(source.Text, result.Text); Assert.AreEqual(source.Runs[0].Style, result.Runs[0].Style);
    }
    private sealed class InlineInk() : TextInlineObject(new Size(20, 12), 8)
    {
        public override void Draw(IDrawingContext context, Point origin, Color foreground) { }
    }

    [TestMethod]
    public void InlineClipboardRequiresTheOriginalFragmentAndSupportsRichAndHtmlFormats()
    {
        var atom = new InlineInk();
        var source = new RichTextDocument(new[] { new RichTextRun("A"), new RichTextRun("\uFFFC", null, atom), new RichTextRun("B") });
        var package = RichTextTransfer.Export(source);
        foreach (var format in new[] { RichTextTransfer.Format, DataTransferPackage.Html })
            Assert.AreSame(atom, RichTextTransfer.Import(package.Select(new[] { format }))!.Runs[1].InlineObject);

        var plain = package.Select(new[] { DataTransferPackage.Text });
        Assert.AreEqual("A\uFFFCB", RichTextTransfer.Import(plain)!.Text);
        Assert.IsTrue(RichTextTransfer.Import(plain)!.Runs.All(run => run.InlineObject is null));
        var html = package.GetText(DataTransferPackage.Html)!;
        Assert.IsTrue(RichTextTransfer.FromHtml(html.Replace(">A<", ">C<")).Runs.All(run => run.InlineObject is null));
        Assert.IsTrue(RichTextTransfer.FromHtml(RichTextTransfer.ToHtml(source)).Runs.All(run => run.InlineObject is null));
    }

    [TestMethod]
    public void EditingOneOfTwoAdjacentObjectsPreservesTheOtherThroughUndoAndRedo()
    {
        var first = new InlineInk();
        var second = new InlineInk();
        using var box = new DrawingTextBox
        {
            RichText = new RichTextDocument(new[] { new RichTextRun("\uFFFC", null, first), new RichTextRun("\uFFFC", null, second) })
        };
        Assert.IsTrue(box.ReplaceSemanticTextRange(0, 1, string.Empty));
        Assert.AreSame(second, box.RichText!.Runs.Single().InlineObject);
        Assert.IsTrue(box.Undo());
        Assert.AreSame(first, box.RichText!.Runs[0].InlineObject);
        Assert.AreSame(second, box.RichText.Runs[1].InlineObject);
        Assert.IsTrue(box.Redo());
        Assert.AreSame(second, box.RichText!.Runs.Single().InlineObject);
    }

    [TestMethod]
    public void HtmlAndRtfRoundTripsRetainTextAndSupportedFormatting()
    {
        var source = Sample(); var package = RichTextTransfer.Export(source);
        foreach (var format in new[] { DataTransferPackage.Html, DataTransferPackage.Rtf })
        {
            var result = RichTextTransfer.Import(package.Select(new[] { format }))!;
            Assert.IsNotNull(result, format); Assert.AreEqual(source.Text, result.Text, format);
            Assert.AreEqual(FontWeight.Bold, result.StyleAt(0).Font!.Weight, format);
            Assert.AreEqual(FontStyle.Italic, result.StyleAt(0).Font!.Style, format);
            Assert.AreEqual(20d, result.StyleAt(0).Font!.FontSize, .01, format);
            Assert.AreEqual((byte)250, result.StyleAt(0).Color!.Value.B, format);
        }
    }
    [TestMethod]
    public void RichClipboardKeepsHorizontalSynthesisAndExplicitTypography()
    {
        var features = new FontFeatureCollection(new[] { new FontFeature("liga", 0), new FontFeature("ss01", 3), new FontFeature("x\";\\") });
        var font = new FontDescriptor("Cambria", 24).WithTypography(FontStretch.SemiCondensed, .5, features);
        var style = new TextRunStyle(font, Colors.Blue) { HorizontalScale = .65 };
        var source = new RichTextDocument(new[] { new RichTextRun("office e\u0301\n", style), new RichTextRun("plain") });
        var result = RichTextTransfer.Export(source);
        foreach (var format in new[] { RichTextTransfer.Format, DataTransferPackage.Html })
        {
            var restored = RichTextTransfer.Import(result.Select(new[] { format }))!;
            Assert.AreEqual(source.Text, restored.Text, format);
            Assert.AreEqual(style, restored.StyleAt(0), format);
            Assert.AreEqual(1d, restored.StyleAt(source.Text.Length - 1).HorizontalScale, format);
        }

        // A native HTML clipboard can keep only classic font-family and weight
        // while removing the CSS for the exact width and OpenType settings.
        var htmlOnly = RichTextTransfer.ToClipboardHtml(source)
            .Replace("transform:scaleX(0.65);", "").Replace("font-stretch:87.5%;", "").Replace("letter-spacing:0.5px;", "")
            .Replace("font-feature-settings:" + System.Net.WebUtility.HtmlEncode(features.ToCss()) + ";", "");
        Assert.AreEqual(style, RichTextTransfer.FromHtml(htmlOnly).StyleAt(0));

        var html = RichTextTransfer.FromHtml("<span style='transform:scaleX(100);font-feature-settings:garbage'>safe</span>");
        Assert.AreEqual(1d, html.StyleAt(0).HorizontalScale);
        Assert.IsNull(html.StyleAt(0).Font);
    }

    [TestMethod]
    public void BrowserHtmlClipboardKeepsTheSelectedFragmentAndItsExplicitLineBreak()
    {
        const string html = "<html><body>\n<!--StartFragment--><div style=\"white-space:pre-wrap\">" +
            "<span style=\"font-size:22px;font-weight:700;color:#0000FFFF\">富文<br></span></div><!--EndFragment-->\n</body>\n</html>";
        var result = RichTextTransfer.FromHtml(html);
        Assert.AreEqual("富文\n", result.Text);
        Assert.AreEqual(22d, result.Runs[0].Style.Font?.FontSize);
        Assert.AreEqual(FontWeight.Bold, result.Runs[0].Style.Font?.Weight);
        Assert.AreEqual(Colors.Blue, result.Runs[0].Style.Color);
    }

    [TestMethod]
    public void HtmlNeverLoadsActiveContentAndMalformedPrivateDataCanUseExplicitPlainAlternative()
    {
        var doc = RichTextTransfer.FromHtml("<p>A<script>alert(1)</script><img src='https://host/secret'><b>B</b></p><p>C</p>");
        Assert.AreEqual("AB\nC", doc.Text);
        var package = DataTransferPackage.Empty.WithText("safe").WithText("<!DOCTYPE rich [<!ENTITY x SYSTEM 'file:///secret'>]><rich version='1'>&x;</rich>", RichTextTransfer.Format);
        Assert.AreEqual("safe", RichTextTransfer.Import(package)!.Text);
        Assert.IsNull(RichTextTransfer.Import(DataTransferPackage.Empty.WithText("{\\rtf1{", DataTransferPackage.Rtf)));
    }
    [TestMethod]
    public void RtfIgnoresObjectDestinationsAndDecodesEscapedBracesUnicodeAndFallback()
    {
        var result = RichTextTransfer.FromRtf(@"{\rtf1\uc1 A\{B\}\u20013?{\object hidden}{\*\unknown hidden}C}");
        Assert.AreEqual("A{B}中C", result.Text);
    }
    [TestMethod]
    public void HtmlUsesCssAlphaOrderAndPrivateDataPreservesXmlControlCharacters()
    {
        foreach (var color in new[] { "#1238", "#11223388", "rgba(17,34,51,0.5333333333333333)" })
        {
            var document = RichTextTransfer.FromHtml($"<span style='color:{color};font-weight:bold'>A</span>B");
            Assert.AreEqual(new Color(136, 17, 34, 51), document.StyleAt(0).Color);
            Assert.AreEqual(FontWeight.Bold, document.StyleAt(0).Font!.Weight);
            Assert.IsNull(document.StyleAt(1).Color);
        }
        var source = RichTextDocument.FromText("a\0b\u0001c");
        Assert.AreEqual(source.Text, RichTextTransfer.Import(RichTextTransfer.Export(source).Select(new[] { RichTextTransfer.Format }))!.Text);
        var data = DataTransferPackage.Empty.WithText("中文").WithText(@"{\rtf1\ansi\ansicpg936 \'d6\'d0}", DataTransferPackage.Rtf);
        Assert.AreEqual("中文", RichTextTransfer.Import(data)!.Text);
    }
    [TestMethod]
    public void RichPasteHonorsDocumentBudgetAndRejectedCutDoesNotDeleteAnything()
    {
        var clipboard = new Clipboard { Accept = false }; using var scene = new DrawingScene { TextClipboard = clipboard, TextClipboardDispatcher = new InlineDispatcher() };
        using var box = new DrawingTextBox { RichText = RichTextDocument.FromText("old") };
        scene.Children.Add(box); scene.Arrange(new(0, 0, 400, 100)); scene.OnGotFocus(EventArgs.Empty); box.Focus(); box.Selection = new(0, 3);
        Assert.IsFalse(box.CutAsync().GetAwaiter().GetResult()); Assert.AreEqual("old", box.Text);
        var input = RichTextTransfer.Export(RichTextDocument.FromText("😀abcd", new(Color: Colors.Blue)));
        Assert.IsTrue(box.InsertTransferData(input)); Assert.AreEqual("😀abcd", box.Text); Assert.AreEqual(Colors.Blue, box.RichText!.StyleAt(0).Color);
        Assert.IsTrue(box.Undo()); Assert.AreEqual("old", box.Text);
        box.RichText = RichTextDocument.FromText(new string('a', RichTextDocument.MaximumTextLength));
        box.Selection = new(box.Text.Length, 0); var original = box.RichText;
        Assert.IsFalse(box.InsertTransferData(input)); Assert.AreSame(original, box.RichText); Assert.AreEqual(original.Text, box.Text);
    }
    [TestMethod]
    public void RichPasteCutAndUndoKeepOneCoherentSnapshotAndPasswordCopyIsDenied()
    {
        var clipboard = new Clipboard { Data = RichTextTransfer.Export(Sample()) };
        using var scene = new DrawingScene { TextClipboard = clipboard, TextClipboardDispatcher = new InlineDispatcher() };
        using var box = new DrawingTextBox { RichText = RichTextDocument.FromText("base"), AcceptsReturn = true };
        scene.Children.Add(box); scene.Arrange(new(0, 0, 400, 200)); box.Arrange(new(0, 0, 400, 200)); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(box.Focus()); box.Selection = new(0, 4);
        Assert.IsTrue(box.PasteAsync().GetAwaiter().GetResult()); Assert.AreEqual(Sample().Text, box.Text); Assert.AreEqual(FontWeight.Bold, box.RichText!.StyleAt(0).Font!.Weight);
        Assert.IsTrue(box.Undo()); Assert.AreEqual("base", box.Text); Assert.IsTrue(box.Redo());
        box.Selection = new(0, box.Text.Length); Assert.IsTrue(box.CopyAsync().GetAwaiter().GetResult()); Assert.IsTrue(clipboard.Data.Contains(DataTransferPackage.Rtf));
        Assert.IsTrue(box.CutAsync().GetAwaiter().GetResult()); Assert.AreEqual("", box.Text); Assert.IsTrue(box.Undo()); Assert.AreEqual(Sample().Text, box.Text);
        using var password = new DrawingTextBox { IsPassword = true, Text = "secret" }; scene.Children.Add(password); password.Focus(); password.Selection = new(0, 6);
        Assert.IsFalse(password.CopyAsync().GetAwaiter().GetResult()); clipboard.Data = DataTransferPackage.Empty.WithText("new"); Assert.IsTrue(password.PasteAsync().GetAwaiter().GetResult()); Assert.AreEqual("new", password.Text);
    }
    [TestMethod]
    public void StaleAsyncPasteDoesNotOverwriteChangedSelection()
    {
        var clipboard = new Clipboard { Pending = new() }; using var scene = new DrawingScene { TextClipboard = clipboard, TextClipboardDispatcher = new InlineDispatcher() };
        using var box = new DrawingTextBox { RichText = RichTextDocument.FromText("abc") }; scene.Children.Add(box); scene.Arrange(new(0, 0, 400, 100)); box.Arrange(new(0, 0, 400, 100)); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(box.Focus());
        var task = box.PasteAsync(); box.Selection = new(0, 1); clipboard.Pending.SetResult(RichTextTransfer.Export(Sample()));
        Assert.IsFalse(task.GetAwaiter().GetResult()); Assert.AreEqual("abc", box.Text);
    }
    [TestMethod]
    public void NativeDropPayloadHasNoClrObjectDependencyAndRichDropUsesExistingEditorTransaction()
    {
        var data = RichTextTransfer.Export(Sample()); var drag = new DragData { Data = data };
        Assert.AreEqual(Sample().Text, drag.Text); Assert.IsFalse(drag.IsEmpty); Assert.IsTrue(new DragData { Text = "" }.IsEmpty);
        using var scene = new DrawingScene(); using var box = new DrawingTextBox { Width = 400, Height = 200, RichText = RichTextDocument.FromText(""), AcceptsReturn = true };
        scene.Children.Add(box); scene.Arrange(new(0, 0, 400, 200)); box.Arrange(new(0, 0, 400, 200)); scene.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(box, scene.HitTest(new(10, 10)), "drop hit");
        Assert.IsTrue(scene.CanDropData(data, new(10, 10)), "accept"); Assert.IsTrue(scene.DropData(data, new(10, 10)), "drop"); Assert.AreEqual(Sample().Text, box.Text);
        box.IsReadOnly = true; Assert.IsFalse(scene.CanDropData(data, new(10, 10)));
    }
    [TestMethod]
    public void SingleLineRichPasteRemovesLineBreaksWithoutDiscardingRunFormatting()
    {
        using var box = new DrawingTextBox { RichText = RichTextDocument.FromText("") };
        var source = new RichTextDocument(new[] { new RichTextRun("A\n", new(Color: Colors.Blue)), new RichTextRun("B", new(Color: Colors.Red)) });
        Assert.IsTrue(box.InsertTransferData(RichTextTransfer.Export(source)));
        Assert.AreEqual("AB", box.Text); Assert.AreEqual(Colors.Blue, box.RichText!.StyleAt(0).Color); Assert.AreEqual(Colors.Red, box.RichText.StyleAt(1).Color);
    }
    [TestMethod]
    public void SceneCopyDragUsesSelectionSnapshotAndCancelsWithoutEditingOnEscapeOrFocusLoss()
    {
        using var scene = new DrawingScene { SelectionDragModifiers = ModifierKeys.Alt };
        using var source = new DrawingTextBox { Width = 200, Height = 100, RichText = RichTextDocument.FromText("copy", new(Color: Colors.Blue)) };
        using var target = new DrawingTextBox { Width = 200, Height = 100, RichText = RichTextDocument.FromText("") };
        using var canvas = new DrawingCanvas { Width = 450, Height = 100 }; canvas.Children.Add(source); canvas.Children.Add(target); DrawingCanvas.SetLeft(target, 220);
        scene.Children.Add(canvas); scene.Measure(450, 100); scene.Arrange(new(0, 0, 450, 100));
        canvas.Measure(450, 100); canvas.Arrange(new(0, 0, 450, 100));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(source.Focus()); source.Selection = new(0, 4);
        Assert.AreSame(target, scene.HitTest(new(250, 10)));
        PointerEventArgs Pointer(PointerPhase phase, double x) => new(phase, PointerDeviceType.Mouse) { X = x, Y = 10, Button = MouseButton.Left, PointerId = 7, Modifiers = ModifierKeys.Alt };
        var press = Pointer(PointerPhase.Pressed, 10); scene.OnPointerPressed(press); Assert.IsTrue(press.Handled); Assert.AreEqual(1, scene.CaptureCount);
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 250)); scene.OnPointerReleased(Pointer(PointerPhase.Released, 250));
        Assert.AreEqual("copy", target.Text); Assert.AreEqual("copy", source.Text); Assert.AreEqual(Colors.Blue, target.RichText!.StyleAt(0).Color); Assert.AreEqual(0, scene.CaptureCount);
        source.Focus(); source.Selection = new(0, 4); scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 10)); scene.OnKeyDown(new(Key.Escape));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 250)); Assert.AreEqual("copy", target.Text); Assert.AreEqual(0, scene.CaptureCount);
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 10)); scene.OnLostFocus(EventArgs.Empty);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 250)); Assert.AreEqual("copy", target.Text); Assert.AreEqual(0, scene.CaptureCount);
    }
}
