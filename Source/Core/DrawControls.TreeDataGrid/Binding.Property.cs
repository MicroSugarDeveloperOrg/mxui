using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;
public abstract partial class DrawingTreeDataGridBinding
{
    // Nonvisual columns use the same local binding ownership/validation as visual objects.
    private sealed class PropertyBinding(DrawingTreeDataGridBinding binding) : BindingBase
    {
        private BindableObject? _target;
        private BindableProperty? _property;
        private IDisposable? _observation;
        private bool _disposed, _updating, _pending;
        internal override void ValidateTarget(BindableObject target, BindableProperty property)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(PropertyBinding));
            property.ValidateOwner(target);
            if (property.IsReadOnly)
                throw new ArgumentException("The property is read only.", nameof(property));
            if (_target is not null && (!ReferenceEquals(_target, target) || !ReferenceEquals(_property, property)))
                throw new InvalidOperationException("The binding is already attached.");
        }

        internal override void Attach(BindableObject target, BindableProperty property)
        {
            ValidateTarget(target, property);
            if (_target is not null)
                return;
            _target = target;
            _property = property;
            try
            {
                _observation = binding.Observe(null, Update);
                if (binding.CanWrite)
                    target.BindableValueWriteCompleted += Written;
                Update();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Update()
        {
            if (_disposed)
                return;
            if (_updating)
            {
                _pending = true;
                return;
            }

            _updating = true;
            try
            {
                var passes = 0;
                do
                {
                    _pending = false;
                    if (++passes > 64)
                        throw new InvalidOperationException("The column binding keeps changing during notification.");
                    if (_target is not { } target || _property is not { } property)
                        return;
                    try
                    {
                        if (binding.IsSourceOnly)
                        {
                            if (!binding.TryWrite(null, target.GetValueWithoutAnimation(property), out var writeError))
                            {
                                if (!_disposed)
                                    target.SetValidationErrors(property, this, [new(writeError!, DataValidationErrorKind.Conversion)]);
                                continue;
                            }
                            target.ClearValidationErrors(property, this);
                            continue;
                        }

                        var value = binding.Read(null);
                        if (_disposed || !ReferenceEquals(_target, target))
                            return;
                        if (ReferenceEquals(value, UnsetValue))
                            target.ResetValueFromBinding(property, this);
                        else
                            target.SetValueFromBinding(property, value, this);
                        if (!_disposed)
                            target.ClearValidationErrors(property, this);
                    }
                    catch (Exception error)
                    {
                        if (!_disposed)
                            target.SetValidationErrors(property, this, [new(error.Message, DataValidationErrorKind.Conversion)]);
                    }
                }
                while (_pending && !_disposed);
            }
            finally
            {
                _updating = false;
            }
        }

        private void Written(BindableProperty property)
        {
            if (_updating || _disposed || !ReferenceEquals(property, _property) || _target is not { } target)
                return;
            _updating = true;
            try
            {
                if (!binding.TryWrite(null, target.GetValueWithoutAnimation(property), out var writeError))
                {
                    if (!_disposed)
                        target.SetValidationErrors(property, this, [new(writeError!, DataValidationErrorKind.SourceWrite)]);
                    return;
                }
                if (!_disposed)
                    target.ClearValidationErrors(property, this);
            }
            catch (Exception error)
            {
                if (!_disposed)
                    target.SetValidationErrors(property, this, [new(error.Message, DataValidationErrorKind.SourceWrite)]);
            }
            finally
            {
                _updating = false;
            }

            if (_pending)
                Update();
        }

        public override void Dispose()
        {
            if (_disposed)
                return;
            if (_property is { } property && _target?.ReleaseBinding(property, this) == true)
                return;
            _disposed = true;
            if (_target is { } target)
            {
                target.BindableValueWriteCompleted -= Written;
                if (_property is { } field)
                    target.ClearValidationErrors(field, this);
            }

            _observation?.Dispose();
            _observation = null;
            _target = null;
            _property = null;
        }
    }
}
