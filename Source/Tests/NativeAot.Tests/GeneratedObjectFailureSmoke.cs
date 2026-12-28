using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.AotSmoke;

public sealed class SmokeFailingPanel : DrawingPanel
{
    public static SmokeFailingPanel? LastCreated { get; set; }
    public static DrawingButton? BorrowedChild { get; set; }

    public SmokeFailingPanel()
    {
        LastCreated = this;
        if (BorrowedChild is not null) Children.Add(BorrowedChild);
    }

    public SmokeTrackedPanel? Item
    {
        get => null;
        set => throw new InvalidOperationException("Object property assignment failed.");
    }
}

public sealed class SmokeTrackedPanel : DrawingPanel
{
    public static List<SmokeTrackedPanel> Created { get; } = [];
    public static bool ThrowOnDispose { get; set; }

    public SmokeTrackedPanel() => Created.Add(this);

    protected override void OnDispose()
    {
        base.OnDispose();
        if (ThrowOnDispose) throw new InvalidOperationException("Generated element cleanup failed.");
    }
}
