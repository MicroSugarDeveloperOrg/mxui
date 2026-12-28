using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.ContractTests;

[TestClass]
public sealed class HarmonyOSPlacementTests
{
    private static OhosArkUINode Node(OhosArkUINode? parent, int left, int top, int width, int height, OhosArkUINodeType type = OhosArkUINodeType.Stack)
    {
        var node = new OhosArkUINode(type);
        parent?.AddChild(node);
        node.SetFrame(new Rect(left, top, width, height), left, top, width, height);
        return node;
    }

    // The system's web component lies above the tree and has to follow every node above its own.
    [TestMethod]
    public void PlacementFollowsAncestorsScrollingClipsVisibilityAndTheWindow()
    {
        HarmonyOSContext.ResetForTests();
        HarmonyOSContext.Windows.Register(new HarmonyOSWindow(5, density: 2), makePrimary: true);
        try
        {
            using var root = Node(null, 0, 20, 400, 800);
            var scroll = Node(root, 0, 100, 400, 300, OhosArkUINodeType.Scroll);
            var page = Node(scroll, 0, 0, 400, 1000);
            var web = Node(page, 20, 200, 200, 400);
            var changes = 0;
            void Changed() => changes++;
            web.PlacementChanged += Changed;
            void Check(Rect? bounds, Rect visible = default)
            {
                Assert.IsTrue(changes > 0, "The change was not reported.");
                changes = 0;
                Assert.AreEqual(bounds is not null, web.TryGetPlacement(out var actual, out var shown));
                Assert.AreEqual(bounds ?? default, actual);
                Assert.AreEqual(visible, shown);
            }

            root.WindowId = 5;
            Check(new Rect(10, 160, 100, 200), new Rect(10, 160, 100, 50));
            scroll.SetScrollOffsetPx(0, 300);
            Check(new Rect(10, 10, 100, 200), new Rect(10, 60, 100, 150));
            scroll.SetFrame(new Rect(0, 0, 400, 300), 0, 0, 400, 300);
            Check(new Rect(10, -40, 100, 200), new Rect(10, 10, 100, 150));
            scroll.SetScrollOffsetPx(0, 700);
            Check(new Rect(10, -240, 100, 200), new Rect(10, 10, 100, 0));
            scroll.SetScrollOffsetPx(0, 0);
            changes = 0;

            page.SetVisible(false);
            Check(null);
            page.SetVisible(true);
            Check(new Rect(10, 110, 100, 200), new Rect(10, 110, 100, 50));
            // A page that is kept for later leaves the tree with everything in it.
            root.RemoveChild(scroll);
            Check(null);
            root.InsertChild(scroll, 0);
            Check(new Rect(10, 110, 100, 200), new Rect(10, 110, 100, 50));
            root.ClearChildren();
            Check(null);

            root.AddChild(scroll);
            changes = 0;
            var other = Node(root, 0, 0, 10, 10);
            other.SetVisible(false);
            Assert.AreEqual(0, changes, "A neighbour does not move the node.");
            web.PlacementChanged -= Changed;
            scroll.SetVisible(false);
            Assert.AreEqual(0, changes);
        }
        finally { HarmonyOSContext.ResetForTests(); }
    }
}
