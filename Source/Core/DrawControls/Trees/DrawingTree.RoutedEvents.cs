using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

public static partial class DrawingTree
{
    private sealed class RoutedHandler
    {
        internal DrawingRoutedEvent Event = null!;
        internal Type? ClassType;
        internal Action<IDrawingElement, DrawingRoutedEventArgs> Invoke = null!;
        internal bool HandledEventsToo;
        internal DrawingRoutingStrategy Routes = DefaultRoutes;
        internal bool Leading;
        internal long Order;
    }

    private sealed class RoutedHandlerList
    {
        internal readonly List<RoutedHandler> Handlers = new();
    }

    private sealed class RoutedHandlerRegistration : IDisposable
    {
        private List<RoutedHandler>? _handlers;
        private RoutedHandler? _handler;

        internal RoutedHandlerRegistration(List<RoutedHandler> handlers, RoutedHandler handler)
        {
            _handlers = handlers;
            _handler = handler;
            if ((handler.Routes & DrawingRoutingStrategy.Tunnel) != 0) CountTunnel(handler.Event, 1);
        }

        public void Dispose()
        {
            if (_handlers is null || _handler is null) return;
            if (_handlers.Remove(_handler) && (_handler.Routes & DrawingRoutingStrategy.Tunnel) != 0) CountTunnel(_handler.Event, -1);
            _handlers = null;
            _handler = null;
        }
    }

    /// <summary>Handlers listen to Direct and Bubble unless they ask for Tunnel (Avalonia's default).</summary>
    public const DrawingRoutingStrategy DefaultRoutes = DrawingRoutingStrategy.Direct | DrawingRoutingStrategy.Bubble;
    private static readonly ConditionalWeakTable<IDrawingElement, RoutedHandlerList> RoutedHandlers = new();
    // Tunnel phases are skipped while no handler listens to them: pointer moves stay a single bubble walk.
    private static readonly Dictionary<DrawingRoutedEvent, int> TunnelListeners = new();
    private static void CountTunnel(DrawingRoutedEvent routedEvent, int delta)
    {
        lock (TunnelListeners)
        {
            TunnelListeners.TryGetValue(routedEvent, out var count);
            count += delta;
            if (count <= 0) TunnelListeners.Remove(routedEvent); else TunnelListeners[routedEvent] = count;
        }
    }
    private static bool HasTunnelListeners(DrawingRoutedEvent routedEvent) { lock (TunnelListeners) return TunnelListeners.ContainsKey(routedEvent); }
    private static readonly Dictionary<DrawingRoutedEvent, List<RoutedHandler>> ClassHandlers = new();
    private static long _nextClassHandlerOrder;

    public static IDisposable AddHandler<TArgs>(IDrawingElement element, DrawingRoutedEvent<TArgs> routedEvent,
        EventHandler<TArgs> handler, bool handledEventsToo = false) where TArgs : DrawingRoutedEventArgs
        => AddHandler(element, routedEvent, handler, DefaultRoutes, handledEventsToo);

    /// <summary>Adds a handler for the given phases (for example <see cref="DrawingRoutingStrategy.Tunnel"/> to see an input
    /// before the elements under the root, Avalonia-style).</summary>
    public static IDisposable AddHandler<TArgs>(IDrawingElement element, DrawingRoutedEvent<TArgs> routedEvent,
        EventHandler<TArgs> handler, DrawingRoutingStrategy routes, bool handledEventsToo = false) where TArgs : DrawingRoutedEventArgs
    {
        ValidateRoutes(routes);
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (routedEvent is null) throw new ArgumentNullException(nameof(routedEvent));
        if (handler is null) throw new ArgumentNullException(nameof(handler));
        if (element.IsDisposed) throw new ObjectDisposedException(nameof(element));
        var entry = new RoutedHandler
        {
            Event = routedEvent,
            Invoke = (sender, args) => handler(sender, (TArgs)args),
            HandledEventsToo = handledEventsToo,
            Routes = routes
        };
        var handlers = RoutedHandlers.GetOrCreateValue(element).Handlers;
        handlers.Add(entry);
        return new RoutedHandlerRegistration(handlers, entry);
    }

    /// <summary>Register a class handler; dispose the token when its owner stops using it.</summary>
    public static IDisposable RegisterClassHandler<TElement, TArgs>(DrawingRoutedEvent<TArgs> routedEvent,
        Action<TElement, TArgs> handler, bool handledEventsToo = false)
        where TElement : IDrawingElement where TArgs : DrawingRoutedEventArgs
        => RegisterClassHandler(routedEvent, handler, DefaultRoutes, handledEventsToo);

    /// <summary>A class handler that runs on every element before its other class and instance handlers (input bindings).</summary>
    internal static IDisposable RegisterLeadingClassHandler<TArgs>(DrawingRoutedEvent<TArgs> routedEvent,
        Action<IDrawingElement, TArgs> handler, DrawingRoutingStrategy routes) where TArgs : DrawingRoutedEventArgs
    {
        ValidateRoutes(routes);
        var entry = new RoutedHandler { Event = routedEvent, ClassType = typeof(IDrawingElement), Invoke = (sender, args) => handler(sender, (TArgs)args),
            Routes = routes, Leading = true, Order = ++_nextClassHandlerOrder };
        if (!ClassHandlers.TryGetValue(routedEvent, out var handlers)) ClassHandlers.Add(routedEvent, handlers = new List<RoutedHandler>());
        handlers.Add(entry);
        return new RoutedHandlerRegistration(handlers, entry);
    }

    /// <summary>Register a class handler for the given phases; dispose the token when its owner stops using it.</summary>
    public static IDisposable RegisterClassHandler<TElement, TArgs>(DrawingRoutedEvent<TArgs> routedEvent,
        Action<TElement, TArgs> handler, DrawingRoutingStrategy routes, bool handledEventsToo = false)
        where TElement : IDrawingElement where TArgs : DrawingRoutedEventArgs
    {
        ValidateRoutes(routes);
        if (routedEvent is null) throw new ArgumentNullException(nameof(routedEvent));
        if (handler is null) throw new ArgumentNullException(nameof(handler));
        var entry = new RoutedHandler
        {
            Event = routedEvent,
            ClassType = typeof(TElement),
            Invoke = (sender, args) => handler((TElement)sender, (TArgs)args),
            HandledEventsToo = handledEventsToo,
            Routes = routes,
            Order = ++_nextClassHandlerOrder
        };
        if (!ClassHandlers.TryGetValue(routedEvent, out var handlers))
            ClassHandlers.Add(routedEvent, handlers = new List<RoutedHandler>());
        handlers.Add(entry);
        return new RoutedHandlerRegistration(handlers, entry);
    }

    private static void ValidateRoutes(DrawingRoutingStrategy routes)
    {
        if (routes == 0 || (routes & ~(DrawingRoutingStrategy.Direct | DrawingRoutingStrategy.Tunnel | DrawingRoutingStrategy.Bubble)) != 0)
            throw new ArgumentOutOfRangeException(nameof(routes));
    }

    /// <summary>Route through a snapshot of visual ancestry. A changed edge stops the old route. A Tunnel | Bubble event
    /// tunnels from the root to <paramref name="origin"/>, then bubbles back with the same arguments.</summary>
    public static void RaiseEvent<TArgs>(IDrawingElement origin, DrawingRoutedEvent<TArgs> routedEvent, TArgs args)
        where TArgs : DrawingRoutedEventArgs
        => RaiseEvent(origin, routedEvent, args, routedEvent?.Strategy ?? DrawingRoutingStrategy.Direct);

    /// <summary>Raises only <paramref name="phases"/> of the event (a subset of its strategy), for hosts that run their
    /// own default behaviour between the tunnel and bubble phases. Each phase needs fresh arguments.</summary>
    public static void RaiseEvent<TArgs>(IDrawingElement origin, DrawingRoutedEvent<TArgs> routedEvent, TArgs args, DrawingRoutingStrategy phases)
        where TArgs : DrawingRoutedEventArgs
    {
        if (origin is null) throw new ArgumentNullException(nameof(origin));
        if (routedEvent is null) throw new ArgumentNullException(nameof(routedEvent));
        if (args is null) throw new ArgumentNullException(nameof(args));
        if (origin.IsDisposed) throw new ObjectDisposedException(nameof(origin));
        if (!routedEvent.OwnerType.IsInstanceOfType(origin))
            throw new ArgumentException("The event owner type does not match the source element.", nameof(origin));
        if (phases == 0 || (phases & ~routedEvent.Strategy) != 0) throw new ArgumentOutOfRangeException(nameof(phases));

        var routed = routedEvent.Strategy != DrawingRoutingStrategy.Direct;
        var route = new List<IDrawingElement> { origin };
        if (routed)
            for (var parent = origin.VisualParent; parent is not null; parent = parent.VisualParent)
                route.Add(parent);
        var versions = route.Select(GetVisualVersion).ToArray();
        var observers = DrawingDiagnostics.Observers;
        var trace = observers is null ? null : new List<(IDrawingElement Current, bool Handled)>();
        bool RouteIsCurrent()
        {
            for (var index = 0; index < route.Count; index++)
                if (route[index].IsDisposed || GetVisualVersion(route[index]) != versions[index] ||
                    (routed && !ReferenceEquals(route[index].VisualParent,
                        index + 1 < route.Count ? route[index + 1] : null))) return false;
            return true;
        }
        args.BeginRaise(routedEvent, origin);
        var batch = new DrawingNotificationBatch();
        if ((phases & DrawingRoutingStrategy.Direct) != 0)
        {
            args.SetRoute(DrawingRoutingStrategy.Direct);
            if (RouteIsCurrent()) DispatchNode(origin, routedEvent, args, batch, trace);
        }
        if ((phases & DrawingRoutingStrategy.Tunnel) != 0 && (routedEvent.Strategy != (DrawingRoutingStrategy.Tunnel | DrawingRoutingStrategy.Bubble) || HasTunnelListeners(routedEvent)))
        {
            args.SetRoute(DrawingRoutingStrategy.Tunnel);
            for (var index = route.Count - 1; index >= 0; index--)
            {
                if (!RouteIsCurrent()) break;
                DispatchNode(route[index], routedEvent, args, batch, trace);
            }
        }
        if ((phases & DrawingRoutingStrategy.Bubble) != 0)
        {
            args.SetRoute(DrawingRoutingStrategy.Bubble);
            for (var index = 0; index < route.Count; index++)
            {
                if (!RouteIsCurrent()) break;
                DispatchNode(route[index], routedEvent, args, batch, trace);
            }
        }
        if (trace is not null)
            foreach (var step in trace)
            {
                var delivery = new DrawingRoutedEventDelivery(routedEvent, origin, step.Current, step.Handled);
                foreach (Action<DrawingRoutedEventDelivery> observer in observers!.GetInvocationList())
                    try { observer(delivery); }
                    catch { /* Diagnostics must not change routing or mask handler failures. */ }
            }
        batch.ThrowIfAny();
    }

    private static void DispatchNode<TArgs>(IDrawingElement element, DrawingRoutedEvent<TArgs> routedEvent,
        TArgs args, DrawingNotificationBatch batch,
        List<(IDrawingElement Current, bool Handled)>? trace) where TArgs : DrawingRoutedEventArgs
    {
        args.SetCurrentSource(element);
        if (ClassHandlers.TryGetValue(routedEvent, out var classHandlers))
        {
            var snapshot = classHandlers.Where(entry => Listens(entry, routedEvent, args) && entry.ClassType!.IsInstanceOfType(element))
                .OrderBy(entry => entry.Leading ? -1 : ClassHandlerDistance(element.GetType(), entry.ClassType!))
                .ThenBy(entry => entry.Order).ToArray();
            foreach (var entry in snapshot)
                if (!args.Handled || entry.HandledEventsToo) batch.Run(() => entry.Invoke(element, args));
        }
        if (RoutedHandlers.TryGetValue(element, out var holder))
            foreach (var entry in holder.Handlers.Where(entry => ReferenceEquals(entry.Event, routedEvent) && Listens(entry, routedEvent, args)).ToArray())
                if (!args.Handled || entry.HandledEventsToo) batch.Run(() => entry.Invoke(element, args));
        trace?.Add((element, args.Handled));
    }

    /// <summary>Phases only select handlers of a Tunnel | Bubble event; a single-strategy event reaches all its handlers.</summary>
    private static bool Listens(RoutedHandler entry, DrawingRoutedEvent routedEvent, DrawingRoutedEventArgs args)
        => routedEvent.Strategy != (DrawingRoutingStrategy.Tunnel | DrawingRoutingStrategy.Bubble) || (entry.Routes & args.Route) != 0;

    private static int ClassHandlerDistance(Type actual, Type declared)
    {
        var distance = 0;
        for (var current = actual; current is not null; current = current.BaseType, distance++)
            if (current == declared) return distance;
        return int.MaxValue; // Interface handlers follow concrete class handlers.
    }
}
