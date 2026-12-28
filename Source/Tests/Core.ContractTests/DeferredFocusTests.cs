using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

[TestClass]
public sealed class DeferredFocusTests
{
    [TestMethod]
    public void ActivationPrecedesFocusAndRespectsRedirection()
    {
        var passed = new List<string>();
        Test("parts activate before input session; repeated focus reuses the instance", () =>
        {
            using var scene = new DrawingScene(null); using var owner = new SessionControl();
            var builds = 0; var activated = false;
            owner.Template = Template(_ => { builds++; return Root(); });
            owner.TemplateApplied += (_, _) => activated = true;
            owner.Session.Enter = _ => Check(owner.TemplateRoot is not null && activated, "Input session entered before activation.");
            scene.Children.Add(owner); owner.IsVisible = true;
            Check(scene.RestoreLogicalFocus(owner), "Focus rejected.");
            var root = owner.TemplateRoot;
            Check(scene.RestoreLogicalFocus(owner), "Repeated focus rejected.");
            Check(builds == 1 && owner.Session.Entries == 1 && ReferenceEquals(root, owner.TemplateRoot), "Instance/session rebuilt.");
        });
        Test("activation callback redirects focus and prevents stale input-session entry", () =>
        {
            using var scene = new DrawingScene(null); using var owner = new SessionControl();
            using var other = new DrawingButton { Theme = null };
            owner.Template = Template(_ => Root());
            owner.TemplateApplied += (_, _) => scene.RestoreLogicalFocus(other);
            scene.Children.Add(owner); scene.Children.Add(other); owner.IsVisible = true;
            Check(!scene.RestoreLogicalFocus(owner) && ReferenceEquals(scene.FocusedElement, other), "Newer focus request lost.");
            Check(owner.Session.Entries == 0, "Stale session entered.");
        });
        Test("factory failure keeps previous focus and permits retry", () =>
        {
            using var scene = new DrawingScene(null); using var owner = new SessionControl();
            using var other = new DrawingButton { Theme = null };
            var fail = true; var expected = new InvalidOperationException("factory failure");
            owner.Template = Template(_ => fail ? throw expected : Root());
            scene.Children.Add(other); scene.Children.Add(owner); owner.IsVisible = true;
            Check(scene.RestoreLogicalFocus(other), "Previous focus missing.");
            try { scene.RestoreLogicalFocus(owner); throw new Exception("Factory failure swallowed."); }
            catch (InvalidOperationException error) { Check(ReferenceEquals(error, expected), "Failure replaced."); }
            Check(ReferenceEquals(scene.FocusedElement, other) && owner.Session.Entries == 0, "Failure changed focus/session.");
            fail = false; Check(scene.RestoreLogicalFocus(owner) && owner.Session.Entries == 1, "Retry failed.");
        });
        Test("disposal during factory cleans the candidate and skips input session", () =>
        {
            using var scene = new DrawingScene(null); using var owner = new SessionControl();
            DrawingBorder? candidate = null;
            owner.Template = Template(_ => { owner.Dispose(); return candidate = Root(); });
            scene.Children.Add(owner); owner.IsVisible = true;
            Check(!scene.RestoreLogicalFocus(owner), "Disposed owner focused.");
            Check(candidate is { IsDisposed: true } && owner.Session.Entries == 0, "Candidate leaked/session entered.");
        });
        Test("activation can remove or disable the target without entering a session", () =>
        {
            foreach (var remove in new[] { true, false })
            {
                using var scene = new DrawingScene(null); using var owner = new SessionControl();
                owner.Template = Template(_ => Root()); scene.Children.Add(owner); owner.IsVisible = true;
                owner.TemplateApplied += (_, _) => { if (remove) scene.Children.Remove(owner); else owner.IsEnabled = false; };
                Check(!scene.RestoreLogicalFocus(owner) && owner.Session.Entries == 0, "Invalid target entered session.");
            }
        });
        Test("same-owner focus reentry does not recursively apply the factory", () =>
        {
            using var scene = new DrawingScene(null); using var owner = new SessionControl();
            var builds = 0;
            owner.Template = Template(_ => { builds++; scene.RestoreLogicalFocus(owner); return Root(); });
            scene.Children.Add(owner); owner.IsVisible = true;
            Check(!scene.RestoreLogicalFocus(owner) && owner.Session.Entries == 0 && builds == 1, "Recursive/stale focus accepted.");
            Check(scene.RestoreLogicalFocus(owner) && owner.Session.Entries == 1 && builds == 1, "Settled instance could not focus.");
        });
        Test("hidden targets never invoke the factory", () =>
        {
            using var scene = new DrawingScene(null); using var owner = new SessionControl();
            var builds = 0; owner.Template = Template(_ => { builds++; return Root(); }); scene.Children.Add(owner);
            Check(!scene.RestoreLogicalFocus(owner) && builds == 0, "Hidden target prepared/focused.");
        });
        Test("unrelated logical-only deferral keeps its previous focus behavior", () =>
        {
            using var scene = new DrawingScene(null); using var owner = new LogicalOnlyControl { IsVisible = true, Focusable = true, Theme = null };
            var builds = 0;
            owner.Template = new DrawingControlTemplate(_ => { builds++; return Root(); }); scene.Children.Add(owner);
            Check(scene.RestoreLogicalFocus(owner) && builds == 0, "Unrelated policy forced a factory.");
        });
        Assert.AreEqual(8, passed.Count);

        void Test(string name, Action action) { action(); passed.Add(name); }
    }
    private static void Check(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
    private static DrawingBorder Root() => new() { Theme = null, Width = 80, Height = 32 };
    private static DrawingControlTemplate Template(Func<IDrawingTemplatedControl, IDrawingElement> create)
        => new(create) { DeferUntilVisible = true };
    private sealed class LogicalOnlyControl : DrawingTemplatedControl
    { protected override bool DeferTemplateApplication => true; }
    private sealed class SessionControl : DrawingTemplatedControl, IDrawingInputSessionSource
    {
        internal readonly SessionProbe Session = new();
        public IDrawingInputSession InputSession => Session;
        internal SessionControl() { Theme = null; IsVisible = false; Focusable = true; }
    }
    private sealed class SessionProbe : IDrawingInputSession
    {
        internal int Entries;
        internal Action<IDrawingElement>? Enter;
        public KeyGesture ActivationGesture => new(Key.F9);
        public void EnterFocus(IDrawingElement target) { Entries++; Enter?.Invoke(target); }
        public bool TryActivate(KeyEventArgs args) => false;
        public void Cancel() { }
    }
}
