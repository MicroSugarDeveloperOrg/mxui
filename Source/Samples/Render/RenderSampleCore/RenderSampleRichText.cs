using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>One shared rich-text example for every software and GPU gallery.</summary>
internal sealed class RenderSampleRichText : DrawingStack
{
    internal RenderSampleRichText(bool editable)
    {
        Spacing = 10;
        var document = new RichTextDocument(new[] {
            new RichTextRun("富文本 / ", new(new FontDescriptor(fontSize: 26), Colors.Blue)),
            new RichTextRun("Typography\n", new(new FontDescriptor(fontSize: 20, weight: FontWeight.Bold), Colors.Red)),
            new RichTextRun("同一段落中使用混合字体、字号和颜色。 typography supports explicit dictionary hyphenation and justified paragraphs.\n"),
            new RichTextRun("שלום 123 (abc) / مرحبا سلام / e\u0301 😀") });
        var options = new TextParagraphOptions(Justify: true,
            BreakProvider: new DictionaryTextLineBreakProvider(new[] { ("en", "typography", (IReadOnlyList<int>)new[] { 3, 6 }) }));
        if (!editable)
        {
            Children.Add(new DrawingTextBlock { IsSelectable = true, RichText = document, Wrapping = TextLayoutWrapping.Wrap,
                Language = "en", ParagraphOptions = options });
            Children.Add(new DrawingTextBlock { IsSelectable = true, Text = "富文本截断：LTR 右端 / RTL 左端；保留混合字号与颜色。" });
            Children.Add(new DrawingTextBlock { IsSelectable = true, Width = 320, MaxLines = 1, Wrapping = TextLayoutWrapping.Wrap,
                Trimming = TextLayoutTrimming.CharacterEllipsis, RichText = new RichTextDocument(new[] {
                    new RichTextRun("Mixed fonts / ", new(new FontDescriptor(fontSize: 24), Colors.Blue)),
                    new RichTextRun("character ellipsis e\u0301 😀 and more text", new(new FontDescriptor(fontSize: 18), Colors.Red)) }) });
            Children.Add(new DrawingTextBlock { IsSelectable = true, Width = 320, Trimming = TextLayoutTrimming.WordEllipsis,
                RichText = new RichTextDocument(new[] {
                    new RichTextRun("שלום ", new(new FontDescriptor(fontSize: 24), Colors.Blue)),
                    new RichTextRun("\u2066abc 123\u2069 עוד מילים / RTL word ellipsis", new(new FontDescriptor(fontSize: 18), Colors.Red)) }) });
            var inline = new InlineBadge();
            var paragraphs = ParagraphExample(inline);
            Children.Add(new DrawingTextBlock { Text = "自定义富文本段落：两端对齐、词典断词和 RTL" });
            Children.Add(new DrawingSelectableTextBlock { RichText = paragraphs, Width = 163, TextStyle = new FontDescriptor("Arial", 18),
                Language = "en", Wrapping = TextLayoutWrapping.Wrap, ParagraphOptions = options });
            Children.Add(new DrawingTextBlock { Text = "小型大写与字宽合成" });
            Children.Add(new DrawingSelectableTextBlock { RichText = new RichTextDocument(new[]
            {
                new RichTextRun("Small Caps", new(new FontDescriptor("Arial", 22)) { FontVariant = TextRunFontVariant.SmallCaps }),
                new RichTextRun(" / condensed width", new(new FontDescriptor("Arial", 22), Colors.Blue) { HorizontalScale = .7 })
            }) });
            var typographyBlock = new DrawingSelectableTextBlock
            {
                TextStyle = new FontDescriptor("Cambria", 22).WithTypography(FontStretch.SemiCondensed, 1, FontFeatureCollection.Parse("liga=0")),
                RichText = new RichTextDocument(new[]
                {
                    new RichTextRun("office affinity "),
                    new RichTextRun("explicit run", new(new FontDescriptor("Cambria", 22)
                        .WithTypography(FontStretch.Normal, 0, FontFeatureCollection.Parse("liga=1"))))
                })
            };
            DrawingAutomation.SetName(typographyBlock, "富文本字体特性");
            Children.Add(typographyBlock);
            var gradientBlock = new DrawingSelectableTextBlock
            {
                Foreground = new LinearGradientBrush(Colors.Blue, Colors.Red),
                RichText = new RichTextDocument(new[]
                {
                    new RichTextRun("Gradient foreground "),
                    new RichTextRun(" / 实色片段", new(Color: Colors.Green))
                })
            };
            DrawingAutomation.SetName(gradientBlock, "渐变富文本");
            Children.Add(gradientBlock);
            var mixed = new RichTextDocument(new[]
            {
                new RichTextRun("Alpha ", new(new FontDescriptor(fontSize: 22), Colors.Blue)),
                new RichTextRun("\uFFFC", new(Color: Colors.Blue), inline),
                new RichTextRun(" Omega wraps at its measured line width.\nSecond paragraph for selection.")
            });
            Children.Add(new DrawingTextBlock { Text = "可选富文本和自绘行内对象" });
            Children.Add(new DrawingSelectableTextBlock { RichText = mixed, Width = 250, Wrapping = TextLayoutWrapping.Wrap });
            Children.Add(new DrawingTextBlock { Text = "同一富文本的单行省略" });
            Children.Add(new DrawingSelectableTextBlock { RichText = mixed, Width = 210, MaxLines = 1,
                Wrapping = TextLayoutWrapping.Wrap, Trimming = TextLayoutTrimming.CharacterEllipsis });

            Children.Add(new DrawingTextBlock { Text = "可交互行内控件" });
            var feedback = new DrawingTextBlock { Text = "可选择正文，也可使用行内控件。" };
            var button = new DrawingButton { Content = "行内按钮", Width = 88, Height = 30 };
            button.Click += (_, _) => feedback.Text = "行内按钮已执行";
            var link = new DrawingHyperlinkButton { Content = "行内链接", Width = 86, Height = 30 };
            link.Click += (_, _) => feedback.Text = "行内链接已执行";
            var input = new DrawingTextBox { Text = "slot", AutomationName = "行内输入", Width = 110, Height = 30 };
            var flow = new DrawingSelectableTextBlock { Width = 365, FontSize = 18, Wrapping = TextLayoutWrapping.Wrap };
            flow.Inlines.Add(new DrawingRun("Open "));
            flow.Inlines.Add(new DrawingInlineUIContainer(button));
            flow.Inlines.Add(new DrawingRun(" then "));
            flow.Inlines.Add(new DrawingInlineUIContainer(link));
            flow.Inlines.Add(new DrawingRun(". Edit "));
            flow.Inlines.Add(new DrawingInlineUIContainer(input));
            flow.Inlines.Add(new DrawingRun(" after text.\nContinue selecting here."));
            Children.Add(flow);
            Children.Add(feedback);
            AddNestedTemplateExample();
            return;
        }
        Children.Add(new DrawingTextBlock { Text = "选择文字后应用格式；空选区设置后续输入格式。支持 IME、视觉导航与格式撤销；Ctrl/Cmd+C/X/V 使用系统多格式剪贴板，保留文字、字体和颜色。先选择，再 Alt＋拖动可复制到另一窗口；触屏长按已有选择拖出，Esc 取消。", Wrapping = TextLayoutWrapping.Wrap });
        var editor = new DrawingTextBox { RichText = document, AcceptsReturn = true, AutomationName = "富文本编辑示例",
            Wrapping = TextLayoutWrapping.Wrap, Height = 230, Language = "en" };
        Children.Add(editor);
        void Action(string caption, Action action)
        {
            var button = new DrawingButton { Content = caption, Height = 40 };
            button.Click += (_, _) => { action(); editor.Focus(); };
            Children.Add(button);
        }
        Action("选区：蓝色 / 22px / 粗体", () => editor.ApplySelectionStyle(new(new FontDescriptor(fontSize: 22, weight: FontWeight.Bold), Colors.Blue)));
        Action("选区：恢复默认格式", () => editor.ApplySelectionStyle(new()));
        var clipboardStatus = new DrawingTextBlock { Wrapping = TextLayoutWrapping.Wrap };
        var clipboardRequest = 0;
        void ClipboardAction(string caption, string success, string failure, Func<Task<bool>> execute)
        {
            var button = new DrawingButton { Content = caption, Height = 40 };
            button.Click += async (_, _) =>
            {
                var request = ++clipboardRequest;
                editor.Focus();
                var accepted = await execute();
                if (!IsDisposed && request == clipboardRequest)
                    clipboardStatus.Text = accepted ? success : failure;
            };
            Children.Add(button);
        }
        ClipboardAction("复制（保留格式）", "已复制选区。", "复制未完成。请检查剪贴板权限或使用浏览器复制命令。", editor.CopyAsync);
        ClipboardAction("剪切（保留格式）", "已剪切选区。", "剪切未完成。原文已保留。", editor.CutAsync);
        ClipboardAction("粘贴（HTML / RTF / Mxui）", "已粘贴剪贴板内容。", "粘贴未完成。请检查剪贴板权限或使用浏览器粘贴命令。", editor.PasteAsync);
        Children.Add(clipboardStatus);
        Action("Undo（包括格式）", () => editor.Undo());
        Action("Redo（包括格式）", () => editor.Redo());
        Action("切换自定义段落排版", () => editor.ParagraphOptions = editor.ParagraphOptions is null ? options : null);
        Action("载入可编辑段落示例", () =>
        {
            editor.Width = 181;
            editor.TextStyle = new FontDescriptor("Arial", 18);
            editor.ParagraphOptions = options;
            editor.RichText = ParagraphExample(new InlineBadge(), showCaps: true);
        });
        Action("载入字宽与 OpenType 示例", () =>
        {
            editor.Width = 350;
            editor.ParagraphOptions = null;
            editor.TextStyle = new FontDescriptor("Cambria", 24).WithTypography(
                FontStretch.Normal, 0, FontFeatureCollection.Parse("kern=0"));
            var font = new FontDescriptor("Cambria", 24).WithTypography(
                FontStretch.Condensed, .5, FontFeatureCollection.Parse("liga=0, tnum"));
            editor.RichText = new RichTextDocument(new[]
            {
                new RichTextRun("Start "),
                new RichTextRun("office fit", new(font, Colors.Blue) { HorizontalScale = .65 }),
                new RichTextRun(" / "),
                new RichTextRun("123 wide", new(font, Colors.Red) { HorizontalScale = 1.45 }),
                new RichTextRun("\nSecond line\nשלום "),
                new RichTextRun("office fit", new(font, Colors.Blue) { HorizontalScale = .65 }),
                new RichTextRun(" עולם")
            });
        });
        Action("载入缩放换行示例", () =>
        {
            var font = new FontDescriptor("Segoe UI", 20);
            editor.Width = 230;
            editor.TextStyle = font;
            editor.ParagraphOptions = null;
            editor.RichText = new RichTextDocument(new[]
            {
                new RichTextRun("PneumonoultramicroscopicsilicovolcanoconiosisCafe\u0301Cafe👩🏽‍💻🇯🇵Extraordinaryword",
                    new(font, Colors.Blue) { HorizontalScale = 1.3 }),
                new RichTextRun("\n"),
                new RichTextRun("中文自动换行要保留（括号）和标点。日本語では「括弧」と長い文章を折り返す。한국어문장도공백없이줄바꿈됩니다。",
                    new(font, Colors.Red) { HorizontalScale = .8 }),
                new RichTextRun("\n"),
                new RichTextRun("שָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָם",
                    new(font) { HorizontalScale = 1.25 })
            });
        });
        Action("载入跨片段换行示例", () =>
        {
            var body = new FontDescriptor("Segoe UI", 20);
            var emphasis = body.WithFontSize(15).WithWeight(FontWeight.Bold);
            editor.Width = 230;
            editor.TextStyle = body;
            editor.ParagraphOptions = null;
            editor.RichText = new RichTextDocument(new[]
            {
                new RichTextRun("PneumonoultramicroscopicsilicovolcanoconiosisCafe\u0301Cafe👩🏽‍💻🇯🇵Extraordinaryword",
                    new(body, Colors.Blue) { HorizontalScale = 1.3 }),
                new RichTextRun(" 尾注", new(emphasis, Colors.Green)),
                new RichTextRun("次", new(emphasis, Colors.Red) { HorizontalScale = .85 }),
                new RichTextRun("\n"),
                new RichTextRun("中文自动换行要保留（括号）和标点。日本語では「括弧」と長い文章を折り返す。한국어문장도공백없이줄바꿈됩니다。",
                    new(body, Colors.Red) { HorizontalScale = .8 }),
                new RichTextRun("續文日本語한국어混合続き文字偏移验收", new(emphasis, Colors.Blue)),
                new RichTextRun("\n"),
                new RichTextRun("שָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹם",
                    new(body) { HorizontalScale = 1.25 }),
                new RichTextRun(" סוֹף", new(emphasis, Colors.Green))
            });
        });
        Action("载入相邻缩放换行示例", () =>
        {
            var body = new FontDescriptor("Segoe UI", 20);
            var continuation = body.WithFontSize(17).WithWeight(FontWeight.Bold);
            editor.Width = 230;
            editor.TextStyle = body;
            editor.ParagraphOptions = null;
            editor.RichText = new RichTextDocument(new[]
            {
                new RichTextRun("中文自动换行要保留（括号）和标点。日本語では「括弧」と長い文章を折り返す。한국어도공백없이줄바꿈",
                    new(body, Colors.Blue) { HorizontalScale = .8 }),
                new RichTextRun("後続A\u0301👩🏽‍💻（中文標點）と日本語の「括弧」を確認します。한국어이어쓰기도계속됩니다。再檢查末行。",
                    new(continuation, Colors.Red) { HorizontalScale = 1.2 }),
                new RichTextRun("\n"),
                new RichTextRun("שָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹםעוֹלָםשָׁלוֹם",
                    new(body, Colors.Blue) { HorizontalScale = 1.25 }),
                new RichTextRun("אָב\u200Bגדהווזחט\u200Bשָׁלוֹםעוֹלָם\u200Bשָׁלוֹםעוֹלָם\u200Bשָׁלוֹםעוֹלָם",
                    new(continuation, Colors.Green) { HorizontalScale = 1.1 })
            });
        });
        Action("载入标点回溯示例", () =>
        {
            var body = new FontDescriptor("Segoe UI", 20);
            var emphasis = body.WithWeight(FontWeight.Bold);
            editor.Width = 230;
            editor.TextStyle = body;
            editor.ParagraphOptions = null;
            editor.RichText = new RichTextDocument(new[]
            {
                new RichTextRun("甲乙丙丁戊己庚辛壬癸（", new(body, Colors.Blue) { HorizontalScale = .8 }),
                new RichTextRun("「日本語」と한국어）继续换行。", new(emphasis, Colors.Red) { HorizontalScale = 1.6 }),
                new RichTextRun("\n"),
                new RichTextRun("甲乙丙丁戊己庚辛壬癸カ\u3099", new(body, Colors.Blue) { HorizontalScale = .8 }),
                new RichTextRun("）。中文、日本語、한국어在样式边界继续。", new(emphasis, Colors.Green) { HorizontalScale = 1.6 }),
                new RichTextRun("\n"),
                new RichTextRun("מממממממממממאָב", new(body, Colors.Blue) { HorizontalScale = 1.25 }),
                new RichTextRun("）。שָׁלוֹםעוֹלָם", new(emphasis, Colors.Red) { HorizontalScale = 1.6 })
            });
        });
        Action("载入行内自绘示例", () => editor.RichText = new RichTextDocument(new[]
        {
            new RichTextRun("Alpha "),
            new RichTextRun("\uFFFC", new(Color: Colors.Blue), new InlineBadge()),
            new RichTextRun(" Omega\n第二行 / Second line")
        }));
    }

    private void AddNestedTemplateExample()
    {
        var initial = new RichTextDocument(new[]
        {
            new RichTextRun("Nested rich editor\n", new(new FontDescriptor(fontSize: 20), Colors.Blue)),
            new RichTextRun(string.Join("\n", Enumerable.Range(1, 24).Select(line => $"第 {line:D2} 行 · Template viewport")))
        });
        var model = new TemplateParagraphModel(initial);
        DrawingControlTemplate CreateTemplate(bool useGrid) => new(_ =>
        {
            var editor = new DrawingTextBox
            {
                AutomationName = "模板滚动富文本", Width = 334, Height = 108, AcceptsReturn = true,
                Wrapping = TextLayoutWrapping.Wrap, Template = RenderSampleScrollingTextAreaTemplate.Create()
            };
            editor.SetBinding(DrawingTextBox.RichTextProperty, new TypedBinding<TemplateParagraphModel, RichTextDocument?>(
                model, static source => source.Document, nameof(TemplateParagraphModel.Document),
                BindingMode.TwoWay, static (source, value) => source.Document = value));
            var picker = new DrawingComboBox { Width = 152, Height = 34, AutomationName = "模板富文本选择器",
                ItemsSource = new[] { "正文", "标题", "引用" }, SelectedIndex = 0 };
            var wrap = new DrawingWrapPanel { ItemSpacing = 8, LineSpacing = 6, Children = { editor, picker } };
            return useGrid ? new DrawingGrid { Children = { wrap } } : new DrawingStack { Children = { wrap } };
        }, context =>
        {
            var wrap = (DrawingWrapPanel)((IDrawingContainer)context.Root).Children[0];
            context.RegisterName("PART_ParagraphEditor", wrap.Children[0]);
            context.RegisterName("PART_ParagraphPicker", wrap.Children[1]);
        });
        var grid = CreateTemplate(useGrid: true);
        var stack = CreateTemplate(useGrid: false);
        var host = new DrawingContentControl { Width = 460, Template = grid };
        var swap = new DrawingButton { Content = "切换滚动富文本模板", Focusable = false, Height = 34 };
        swap.Click += (_, _) => host.Template = ReferenceEquals(host.Template, grid) ? stack : grid;
        Children.Add(new DrawingTextBlock { Text = "嵌套模板中的滚动富文本" });
        Children.Add(host);
        Children.Add(swap);
    }

    private sealed class TemplateParagraphModel(RichTextDocument document) : INotifyPropertyChanged
    {
        private RichTextDocument? _document = document;
        public RichTextDocument? Document
        {
            get => _document;
            set
            {
                if (ReferenceEquals(_document, value)) return;
                _document = value;
                PropertyChanged?.Invoke(this, new(nameof(Document)));
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static RichTextDocument ParagraphExample(InlineBadge inline, bool showCaps = false) => new(new[]
    {
        new RichTextRun("Lead "),
        new RichTextRun("\uFFFC", new(Color: Colors.Blue), inline),
        new RichTextRun(" beta typography reads across the first paragraph.\nשלום אבג "),
        new RichTextRun("\uFFFC", new(Color: Colors.Red), inline),
        new RichTextRun(" \u2066abc 123\u2069 עולם מהיר טקסט קצר כאן.", new()
        {
            FontVariant = showCaps ? TextRunFontVariant.SmallCaps : TextRunFontVariant.Normal
        })
    });

    private sealed class InlineBadge() : TextInlineObject(new Size(29, 23), 17)
    {
        public override void Draw(IDrawingContext context, Point origin, Color foreground)
        {
            context.FillRectangle(new Rect(origin.X, origin.Y, 29, 23), foreground);
            context.FillRectangle(new Rect(origin.X + 7, origin.Y + 6, 15, 3), Colors.White);
            context.FillRectangle(new Rect(origin.X + 7, origin.Y + 13, 10, 3), Colors.White);
        }
    }
}
