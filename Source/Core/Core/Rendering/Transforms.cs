using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Bindable transform object; shared with native mappings. Angles on objects use degrees.</summary>
public abstract class Transform : BindableObject
{
    public abstract DrawingTransform Value { get; }
    /// <summary>True when the transform has perspective or out-of-plane rotation (see <see cref="ProjectiveValue"/>); the
    /// affine <see cref="Value"/> then excludes that part.</summary>
    public virtual bool IsProjective => false;
    /// <summary>The full transform as a planar homography (equals <see cref="Value"/> when not projective).</summary>
    public virtual DrawingProjectiveTransform ProjectiveValue => DrawingProjectiveTransform.FromAffine(Value);
    public event EventHandler? Changed;
    protected void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); RaiseChanged(); }
    protected static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) <= 1e8;
}

public sealed class TranslateTransform : Transform
{
    public static readonly BindableProperty<TranslateTransform, double> XProperty = BindableProperty<TranslateTransform, double>.Create(nameof(X), 0, validateValue: static (_, v) => Finite(v));
    public static readonly BindableProperty<TranslateTransform, double> YProperty = BindableProperty<TranslateTransform, double>.Create(nameof(Y), 0, validateValue: static (_, v) => Finite(v));
    public double X { get => GetValue(XProperty); set => SetValue(XProperty, value); }
    public double Y { get => GetValue(YProperty); set => SetValue(YProperty, value); }
    public override DrawingTransform Value => DrawingTransform.Translation(X, Y);
}

public sealed class ScaleTransform : Transform
{
    public static readonly BindableProperty<ScaleTransform, double> ScaleXProperty = BindableProperty<ScaleTransform, double>.Create(nameof(ScaleX), 1, validateValue: static (_, v) => Finite(v) && Math.Abs(v) >= 1e-8);
    public static readonly BindableProperty<ScaleTransform, double> ScaleYProperty = BindableProperty<ScaleTransform, double>.Create(nameof(ScaleY), 1, validateValue: static (_, v) => Finite(v) && Math.Abs(v) >= 1e-8);
    public double ScaleX { get => GetValue(ScaleXProperty); set => SetValue(ScaleXProperty, value); }
    public double ScaleY { get => GetValue(ScaleYProperty); set => SetValue(ScaleYProperty, value); }
    public override DrawingTransform Value => DrawingTransform.Scaling(ScaleX, ScaleY);
}

public sealed class RotateTransform : Transform
{
    public static readonly BindableProperty<RotateTransform, double> AngleProperty = BindableProperty<RotateTransform, double>.Create(nameof(Angle), 0, validateValue: static (_, v) => Finite(v));
    public static readonly BindableProperty<RotateTransform, double> CenterXProperty = BindableProperty<RotateTransform, double>.Create(nameof(CenterX), 0, validateValue: static (_, v) => Finite(v));
    public static readonly BindableProperty<RotateTransform, double> CenterYProperty = BindableProperty<RotateTransform, double>.Create(nameof(CenterY), 0, validateValue: static (_, v) => Finite(v));
    public double Angle { get => GetValue(AngleProperty); set => SetValue(AngleProperty, value); }
    /// <summary>Rotation center in the element's local units (added to any RenderTransformOrigin).</summary>
    public double CenterX { get => GetValue(CenterXProperty); set => SetValue(CenterXProperty, value); }
    public double CenterY { get => GetValue(CenterYProperty); set => SetValue(CenterYProperty, value); }
    public override DrawingTransform Value
    {
        get
        {
            var rotation = DrawingTransform.Rotation(Angle * Math.PI / 180);
            return CenterX == 0 && CenterY == 0 ? rotation
                : DrawingTransform.Translation(CenterX, CenterY).Concat(rotation).Concat(DrawingTransform.Translation(-CenterX, -CenterY));
        }
    }
}

public sealed class SkewTransform : Transform
{
    public static readonly BindableProperty<SkewTransform, double> AngleXProperty = BindableProperty<SkewTransform, double>.Create(nameof(AngleX), 0, validateValue: static (o, v) => Valid(v, o.AngleY));
    public static readonly BindableProperty<SkewTransform, double> AngleYProperty = BindableProperty<SkewTransform, double>.Create(nameof(AngleY), 0, validateValue: static (o, v) => Valid(o.AngleX, v));
    private static bool Valid(double x, double y)
    { if (!Finite(x) || !Finite(y) || Math.Abs(x) >= 89 || Math.Abs(y) >= 89) return false; return Math.Abs(1 - Math.Tan(x * Math.PI / 180) * Math.Tan(y * Math.PI / 180)) >= 1e-8; }
    public double AngleX { get => GetValue(AngleXProperty); set => SetValue(AngleXProperty, value); }
    public double AngleY { get => GetValue(AngleYProperty); set => SetValue(AngleYProperty, value); }
    public override DrawingTransform Value => DrawingTransform.Skew(AngleX * Math.PI / 180, AngleY * Math.PI / 180);
}

public sealed class MatrixTransform : Transform
{
    public static readonly BindableProperty<MatrixTransform, DrawingTransform> MatrixProperty = BindableProperty<MatrixTransform, DrawingTransform>.Create(nameof(Matrix), DrawingTransform.Identity,
        validateValue: static (_, v) => Valid(v));
    private static bool Valid(DrawingTransform value) { try { value.Inverse(); return true; } catch (ArgumentOutOfRangeException) { return false; } }
    public DrawingTransform Matrix { get => GetValue(MatrixProperty); set => SetValue(MatrixProperty, value); }
    public override DrawingTransform Value => Matrix;
}

/// <summary>Ordered, live collection; cycles and duplicate ownership within a group are rejected.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Children))]
public sealed class TransformGroup : Transform
{
    public TransformCollection Children { get; }
    public TransformGroup() => Children = new(this);
    public override DrawingTransform Value
    { get { var value = DrawingTransform.Identity; foreach (var child in Children) value = value.Concat(child.Value); return value; } }
    public override bool IsProjective { get { foreach (var child in Children) if (child.IsProjective) return true; return false; } }
    public override DrawingProjectiveTransform ProjectiveValue
    { get { var value = DrawingProjectiveTransform.Identity; foreach (var child in Children) value = value.Concat(child.ProjectiveValue); return value; } }
    internal void ChildChanged(object? sender, EventArgs e) => RaiseChanged();
    internal bool Contains(Transform target)
    { foreach (var child in Children) if (ReferenceEquals(child, target) || child is TransformGroup group && group.Contains(target)) return true; return false; }
}

public sealed class TransformCollection : System.Collections.ObjectModel.Collection<Transform>
{
    private readonly TransformGroup _owner;
    internal TransformCollection(TransformGroup owner) => _owner = owner;
    private void Validate(Transform value, int replacing = -1, int inserting = -1)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        if (ReferenceEquals(value, _owner) || value is TransformGroup group && group.Contains(_owner)) throw new InvalidOperationException("Transform groups cannot form a cycle.");
        if (Count >= 256 && replacing < 0) throw new InvalidOperationException("Transform group budget exceeded.");
        for (var i = 0; i < Count; i++) if (i != replacing && ReferenceEquals(this[i], value)) throw new InvalidOperationException("Duplicate transform.");
        var result = DrawingTransform.Identity;
        for (var i = 0; i < Count; i++)
        {
            if (i == inserting) result = result.Concat(value.Value);
            result = result.Concat(i == replacing ? value.Value : this[i].Value);
        }
        if (replacing < 0 && inserting == Count) result = result.Concat(value.Value);
        result.Inverse();
    }
    protected override void InsertItem(int index, Transform item)
    { Validate(item, inserting: index); base.InsertItem(index, item); item.Changed += _owner.ChildChanged; _owner.ChildChanged(this, EventArgs.Empty); }
    protected override void SetItem(int index, Transform item)
    { Validate(item, index); this[index].Changed -= _owner.ChildChanged; base.SetItem(index, item); item.Changed += _owner.ChildChanged; _owner.ChildChanged(this, EventArgs.Empty); }
    protected override void RemoveItem(int index)
    { this[index].Changed -= _owner.ChildChanged; base.RemoveItem(index); _owner.ChildChanged(this, EventArgs.Empty); }
    protected override void ClearItems()
    { foreach (var item in this) item.Changed -= _owner.ChildChanged; base.ClearItems(); _owner.ChildChanged(this, EventArgs.Empty); }
}
