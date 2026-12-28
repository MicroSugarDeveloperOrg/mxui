using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering;

// Shared by the element's resource-generation callbacks and the backend stores. Registrations never root an element.
internal static class DrawingCachedLayerLifetime
{
    private static readonly ConditionalWeakTable<IDrawingElement, Lifetime> Owners = new();

    internal static IDisposable Register(IDrawingElement owner, Action release)
        => Owners.GetValue(owner, static element => new Lifetime(element)).Add(release);

    internal static void Release(IDrawingElement owner)
    {
        if (Owners.TryGetValue(owner, out var lifetime)) lifetime.Release();
    }

    internal sealed class Lifetime
    {
        private readonly WeakReference<IDrawingElement> _owner;
        private readonly List<Registration> _registrations = new();
        private bool _ended;
        internal Lifetime(IDrawingElement owner)
        {
            _owner = new(owner);
            owner.Unloaded += Ended;
            owner.Disposed += Ended;
        }
        internal Registration Add(Action release)
        {
            var registration = new Registration(this, release);
            _registrations.Add(registration);
            return registration;
        }
        private void Ended(object? sender, EventArgs args) => Release();
        private void Detach()
        {
            if (!_owner.TryGetTarget(out var owner)) return;
            owner.Unloaded -= Ended;
            owner.Disposed -= Ended;
            if (Owners.TryGetValue(owner, out var current) && ReferenceEquals(current, this)) Owners.Remove(owner);
        }
        internal void Remove(Registration registration)
        {
            _registrations.Remove(registration);
            if (_registrations.Count == 0) { _ended = true; Detach(); }
        }
        internal void Release()
        {
            if (_ended) return;
            _ended = true;
            Detach();
            var registrations = _registrations.ToArray();
            _registrations.Clear();
            List<Exception>? errors = null;
            foreach (var registration in registrations)
                try { registration.Release(); }
                catch (Exception error) { (errors ??= new()).Add(error); }
            if (errors is not null) throw new AggregateException(errors);
        }
    }
    internal sealed class Registration(Lifetime lifetime, Action release) : IDisposable
    {
        private Action? _release = release;
        public void Dispose() { if (_release is null) return; _release = null; lifetime.Remove(this); }
        internal void Release() { var callback = _release; _release = null; callback?.Invoke(); }
    }
}
