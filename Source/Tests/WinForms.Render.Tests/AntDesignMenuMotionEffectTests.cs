using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void AutoSizedScrollViewportPropagatesIntrinsicContentChangesAfterFiniteArrange()
    {
        using var f = new InputRasterFixture();
        var root = new DrawingGrid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
        var content = new DrawingBorder { Width = 240, Height = 120 };
        var viewport = new DrawingScrollViewer { Content = content };
        root.Children.Add(viewport); f.Scene.Content = root; f.Paint();
        Assert.AreEqual(240d, viewport.LayoutRect.Width);
        content.Width = 80; f.Paint(); Assert.AreEqual(80d, viewport.LayoutRect.Width);
        content.Width = 256; f.Paint(); Assert.AreEqual(256d, viewport.LayoutRect.Width);
    }

    [TestMethod]
    public void InlineMenuCollapseAnimatesWidthTextAndIconsAndRetargetsWithoutLosingState()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline, IsNavigationEnabled = true, SelectedKey = "leaf", HorizontalAlignment = HorizontalAlignment.Left };
        var group = new DrawingMenuItem { Header = "分组", IsGroupHeader = true };
        var branch = new DrawingMenuItem { Header = "工作空间", Icon = "+", IsExpanded = true };
        var leaf = new DrawingMenuItem { Header = "分析", Key = "leaf" }; branch.Items.Add(leaf); group.Items.Add(branch); menu.Items.Add(group);
        var plain = new DrawingMenuItem { Header = "纯文字" }; menu.Items.Add(plain);
        f.Scene.Content = menu; f.Paint();
        var layout = branch.TemplateNameScope!.Get<AntDesignMenuItemLayout>("PART_Layout");
        var label = branch.TemplateNameScope.Get<DrawingContentPresenter>("PART_ContentPresenter");
        var icon = branch.TemplateNameScope.Get<DrawingContentPresenter>("PART_Icon");
        var expandedIconX = icon.LayoutRect.X;
        var plainLabel = plain.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        var plainX = plainLabel.LayoutRect.X;
        menu.IsInlineCollapsed = true; f.Paint();
        Assert.IsTrue(menu.Width is > 80 and < 256);
        Assert.IsTrue(layout.CollapseProgress is > 0 and < 1); Assert.IsTrue(layout.IsCollapseAnimating);
        Assert.IsTrue(label.Opacity is > 0 and < 1); Assert.IsTrue(label.LayoutRect.Width > 0);
        Assert.IsTrue(icon.LayoutRect.X != expandedIconX);
        var plainProgress = plain.TemplateNameScope.Get<AntDesignMenuItemLayout>("PART_Layout").CollapseProgress;
        Assert.AreEqual(plainX + 8 * plainProgress, plainLabel.LayoutRect.X, .01, "A fallback glyph must not shift the expanded text slot.");
        Assert.AreSame(menu, branch.NavigationMenu); Assert.IsFalse(leaf.IsInputEnabled);
        var progress = layout.CollapseProgress; var width = menu.Width;
        menu.IsInlineCollapsed = false;
        Assert.AreEqual(progress, layout.CollapseProgress, .0001); Assert.AreEqual(width, menu.Width, .0001);
        f.Paint(); Assert.IsTrue(layout.CollapseProgress < progress); Assert.IsTrue(menu.Width > width);
        for (var i = 0; i < 16; i++) f.Paint();
        Assert.AreEqual(256d, menu.Width); Assert.AreEqual(0d, layout.CollapseProgress); Assert.AreEqual(1d, label.Opacity);
        Assert.AreEqual("leaf", menu.SelectedKey); Assert.IsTrue(branch.IsExpanded); Assert.IsNotNull(leaf.VisualParent);
        menu.IsInlineCollapsed = true; f.Paint(); f.Scene.AnimationsEnabled = false; f.Paint();
        Assert.AreEqual(80d, menu.Width); Assert.AreEqual(1d, layout.CollapseProgress); Assert.IsFalse(layout.IsCollapseAnimating);
        Assert.AreEqual(0d, label.LayoutRect.Width); Assert.AreEqual((layout.LayoutRect.Width - icon.LayoutRect.Width) / 2, icon.LayoutRect.X, .01);
        Assert.IsNull(leaf.VisualParent); Assert.IsNull(group.VisualParent);
        f.Scene.AnimationsEnabled = true; f.Scene.IsReducedMotionPreferred = true; menu.IsInlineCollapsed = false; f.Paint();
        Assert.AreEqual(256d, menu.Width); Assert.IsFalse(layout.IsCollapseAnimating);
        f.Scene.IsReducedMotionPreferred = false; menu.IsInlineCollapsed = true; f.Paint();
        f.Scene.Content = null; Assert.IsFalse(layout.IsCollapseAnimating); Assert.IsFalse(menu.IsDisposed);
        f.Scene.Content = menu; f.Paint(); Assert.AreEqual(1d, layout.CollapseProgress);
        menu.IsInlineCollapsed = false; f.Paint();
        var oldRoot = menu.TemplateRoot!;
        menu.Theme = null; menu.Template = new DrawingControlTemplate(_ => new DrawingMenuPresenter(), c => c.RegisterName("PART_ItemsPresenter", c.Root)); f.Paint();
        Assert.IsTrue(oldRoot.IsDisposed); Assert.IsFalse(layout.IsCollapseAnimating); Assert.IsFalse(branch.IsDisposed);
    }

    [TestMethod]
    public void InlineMenuCanOpenItsPopupDuringCollapseAndRestoreInlineChildren()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        var menu = new DrawingMenu { Mode = DrawingMenuMode.Inline };
        var branch = new DrawingMenuItem { Header = "分支", Icon = "+", IsExpanded = true };
        var leaf = new DrawingMenuItem { Header = "子项" }; branch.Items.Add(leaf); menu.Items.Add(branch);
        f.Scene.Content = menu; f.Paint(); menu.IsInlineCollapsed = true; f.Paint();
        branch.IsSubMenuOpen = true; f.Paint();
        Assert.IsTrue(leaf.IsInputEnabled); Assert.IsTrue(leaf.Focusable); Assert.IsTrue(leaf.IsSemanticVisible);
        Assert.IsNotNull(leaf.VisualParent);
        menu.IsInlineCollapsed = false; for (var i = 0; i < 16; i++) f.Paint();
        Assert.IsFalse(branch.IsSubMenuOpen);
        Assert.AreSame(menu.TemplateNameScope!.Get<AntDesignMenuPresenter>("PART_ItemsPresenter"), leaf.VisualParent);
        Assert.IsTrue(leaf.IsInputEnabled); Assert.AreEqual(1d, ((DrawingElement)leaf.TemplateRoot!).Opacity);
    }

    [TestMethod]
    public void GallerySidebarColumnFollowsTheAnimatedMenuWidth()
    {
        var app = new GallerySampleApp(); using var f = new InputRasterFixture();
        f.Scene.Resources.MergedDictionaries.Add(app.Resources); using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel(); vm.SelectedKey = "button";
        var shell = new GalleryShell(); shell.Attach(vm); f.Scene.Content = shell; f.Paint();
        f.Scene.IsReducedMotionPreferred = false;
        var menu = SelectWalk(shell).OfType<DrawingMenu>().Single();
        var before = DrawingSemanticTree.GetBounds(f.Scene, shell.PageHost)!.Value.X;
        vm.IsNavigationCollapsed = true; f.Paint();
        var during = DrawingSemanticTree.GetBounds(f.Scene, shell.PageHost)!.Value.X;
        Assert.IsTrue(menu.Width is > 80 and < 240, $"width={menu.Width}; before={before}; during={during}");
        Assert.IsTrue(during < before, $"width={menu.Width}; before={before}; during={during}");
        for (var i = 0; i < 16; i++) f.Paint();
        var after = DrawingSemanticTree.GetBounds(f.Scene, shell.PageHost)!.Value.X;
        Assert.IsTrue(after < during, $"width={menu.Width}; before={before}; during={during}; after={after}"); Assert.AreEqual(80d, menu.Width);
        Assert.AreEqual("button", vm.SelectedKey);
    }

    [TestMethod]
    public void EffectsGalleryUsesNormalBindingsAndMeasuresRealShadowFrames()
    {
        var app = new GallerySampleApp(); using var f = new InputRasterFixture();
        f.Scene.Resources.MergedDictionaries.Add(app.Resources); using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel(); vm.SelectedKey = GalleryPageKeys.Effects;
        var shell = new GalleryShell(); shell.Attach(vm);
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        f.Scene.Content = shell; f.Paint();
        Console.WriteLine($"Effects Gallery first frame {timer.Elapsed.TotalMilliseconds:F2} ms, allocated {(GC.GetAllocatedBytesForCurrentThread() - allocated) / 1048576d:F2} MiB");
        var wall = SelectWalk(shell.PageHost).OfType<DrawingItemsControl>().Single();
        Assert.AreEqual(12, wall.ItemContainers.Count);
        var boxBorders = SelectWalk(shell.PageHost).OfType<DrawingBorder>()
            .Where(b => b.BoxShadow.Count > 0 && !b.StyleClasses.Contains("css-shadow-motion")).ToArray();
        Assert.AreEqual(5, boxBorders.Length);
        Assert.IsTrue(f.EffectStatistics.Captures > 0); Assert.IsTrue(f.EffectStatistics.CacheMisses > 0);
        var glowLabel = SelectWalk(shell.PageHost).OfType<DrawingTextBlock>().Single(t => t.Text == "主题色光晕");
        DrawingBorder? glow = null;
        for (var node = glowLabel.VisualParent; node is not null; node = node.VisualParent)
            if (node is DrawingBorder { Effects.Count: > 0 } border) { glow = border; break; }
        Assert.IsNotNull(glow);
        var glowBounds = DrawingSemanticTree.GetBounds(f.Scene, glow)!.Value;
        var outside = f.Bitmap.GetPixel((int)Math.Round((glowBounds.Left - 5) * 1.25), (int)Math.Round((glowBounds.Top + glowBounds.Height / 2) * 1.25));
        Assert.IsTrue(outside.B > outside.R + 5, "The glow must paint outside its source border rather than being clipped away.");
        var times = new List<double>(); var before = f.EffectStatistics;
        for (var i = 0; i < 8; i++) { timer.Restart(); f.Paint(); times.Add(timer.Elapsed.TotalMilliseconds); }
        var unchanged = f.EffectStatistics;
        Console.WriteLine($"Effects unchanged median {times.OrderBy(n => n).ElementAt(4):F2} ms; captures {unchanged.Captures - before.Captures}, cache hits {unchanged.CacheHits - before.CacheHits}, filter misses {unchanged.CacheMisses - before.CacheMisses}");
        Assert.AreEqual(before.CacheMisses, unchanged.CacheMisses, "Unchanged frames must reuse existing filters.");
        Assert.AreEqual(before.Captures, unchanged.Captures, "Unchanged GDI effect subtrees must also skip pixel readback.");
        var toggle = SelectWalk(shell.PageHost).OfType<DrawingSwitch>().Single(s => s.AutomationName == "启用效果"); f.Click(toggle); f.Paint();
        Assert.IsTrue(boxBorders.All(b => b.BoxShadow.Count == 0), "The ordinary effect binding also disables every box shadow.");
        before = f.EffectStatistics; times.Clear();
        for (var i = 0; i < 8; i++) { timer.Restart(); f.Paint(); times.Add(timer.Elapsed.TotalMilliseconds); }
        Console.WriteLine($"Effects disabled median {times.OrderBy(n => n).ElementAt(4):F2} ms, captures {f.EffectStatistics.Captures - before.Captures}");
        Assert.AreEqual(before.Captures, f.EffectStatistics.Captures);
        f.Click(toggle); f.Paint();
        var inputs = SelectWalk(shell.PageHost).OfType<DrawingNumericUpDown>().ToArray();
        inputs.Single(n => n.AutomationName == "模糊 σ").Value = 8;
        inputs.Single(n => n.AutomationName == "卡片数量").Value = 48; f.Paint();
        Assert.AreEqual(48, wall.ItemContainers.Count);
        var tile = (DrawingBorder)wall.ItemContainers[0].TemplateRoot!;
        Assert.AreEqual(8d, ((DrawingDropShadowEffect)tile.Effects[0]).Sigma);
        f.Click(toggle); f.Paint();
        Assert.AreEqual(false, toggle.IsChecked); Assert.IsTrue(wall.ItemContainers.All(c => ((DrawingElement)c.TemplateRoot!).Effects.Count == 0));
        inputs.Single(n => n.AutomationName == "扩散 spread").Value = 9;
        SelectWalk(shell.PageHost).OfType<DrawingSwitch>().Single(s => s.AutomationName == "内阴影").IsChecked = false;
        f.Click(toggle); f.Paint();
        var preview = boxBorders.Single(b => SelectWalk(b).OfType<DrawingTextBlock>().Any(t => t.Text == "参数预览 · blur = 2σ"));
        Assert.AreEqual(9d, preview.BoxShadow[0].SpreadRadius); Assert.IsFalse(preview.BoxShadow[0].IsInset);
        f.Click(toggle); f.Paint();
        var update = SelectWalk(shell.PageHost).OfType<DrawingButton>().Single(b => Equals(b.Content, "更新全部卡片内容"));
        before = f.EffectStatistics; timer.Restart(); f.Click(update); f.Paint();
        Console.WriteLine($"Effects 48-card content update {timer.Elapsed.TotalMilliseconds:F2} ms, filter misses {f.EffectStatistics.CacheMisses - before.CacheMisses}");
        Assert.IsTrue(SelectWalk(tile).OfType<DrawingTextBlock>().Any(t => t.Text == "Card 1 · 更新 1"));
        inputs.Single(n => n.AutomationName == "卡片数量").Value = 96; f.Paint(); Assert.AreEqual(96, wall.ItemContainers.Count);
        vm.SelectedKey = "button"; f.Paint();
        Assert.IsFalse(SelectWalk(shell.PageHost).OfType<DrawingItemsControl>().Any());
    }
}
