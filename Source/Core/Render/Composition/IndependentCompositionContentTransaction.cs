namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>One pixel replacement. Null density preserves the layer's current density.
/// Logical geometry, parentage, animation clocks and baselines are never replaced.</summary>
public sealed class IndependentCompositionContentUpdate
{
    public IIndependentCompositionLayer Layer { get; }
    public Action<IDrawingContext> Painter { get; }
    public Point? RasterScale { get; }
    public IndependentCompositionContentUpdate(IIndependentCompositionLayer layer, Action<IDrawingContext> painter, Point? rasterScale = null)
    {
        Layer = layer ?? throw new ArgumentNullException(nameof(layer)); Painter = painter ?? throw new ArgumentNullException(nameof(painter));
        if (rasterScale is { } scale && (!(scale.X >= .5 && scale.X <= 4) || !(scale.Y >= .5 && scale.Y <= 4)))
            throw new ArgumentOutOfRangeException(nameof(rasterScale), "Raster density must be within 0.5..4 of the host DPI.");
        RasterScale = rasterScale;
    }
}

/// <summary>Optional host-owned, all-or-none content/density publication. The complete batch
/// is prepared and validated before any visible mutation. Preparation failures retain prior
/// content; recoverable publication failures roll back, otherwise the backend retires its layers.
/// Implementations must not implement this by repeatedly calling single-layer UpdateContent.</summary>
public interface IRenderSurfaceIndependentCompositionContentFeature : IRenderSurfaceFeature
{
    void UpdateContents(IReadOnlyList<IndependentCompositionContentUpdate> updates);
}

/// <summary>Backend staging resource. Construction reserves and locks, Paint prepares pixels,
/// Publish/Revert only change presentation references, Complete transfers ownership after commit.
/// Dispose releases staging resources and unlocks on every path. No delegate is retained afterwards.</summary>
public sealed class PreparedCompositionContent(Action paint, Action validate, Action publish, Action revert, Action complete, Action release) : IDisposable
{
    private bool _disposed;
    public void Paint() => paint();
    public void Validate() => validate();
    public void Publish() => publish();
    public void Revert() => revert();
    public void Complete() => complete();
    public void Dispose() { if (!_disposed) { _disposed = true; release(); } }
}

/// <summary>Shared bounded staging protocol; the backend supplies its real commit boundary
/// (one mailbox revision, native compositor transaction or synchronous browser task).</summary>
public static class IndependentCompositionContentTransaction
{
    public static void Run<T>(IReadOnlyList<IndependentCompositionContentUpdate> updates,
        Func<IIndependentCompositionLayer, T> resolve,
        Func<T, IndependentCompositionContentUpdate, PreparedCompositionContent> prepare,
        Action<Action> commit, Action abort) where T : class
    {
        if (updates is null) throw new ArgumentNullException(nameof(updates));
        if (updates.Count is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(updates));
        var frozen = updates.ToArray(); var layers = new T[frozen.Length]; var seen = new HashSet<T>();
        // Resolve the entire batch, including duplicate aliases, before invoking any painter.
        for (var i = 0; i < frozen.Length; i++)
        {
            var update = frozen[i] ?? throw new ArgumentException("Null content update.", nameof(updates));
            layers[i] = resolve(update.Layer);
            if (layers[i] is null || !seen.Add(layers[i])) throw new ArgumentException("Foreign or duplicate content layer.", nameof(updates));
        }
        var staged = new List<PreparedCompositionContent>(); var touched = 0; Exception? failure = null;
        void Abort(Exception error)
        {
            try { abort(); } catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        }
        try
        {
            // Lock/reserve ALL participants before user painters can reenter.
            for (var i = 0; i < layers.Length; i++) staged.Add(prepare(layers[i], frozen[i]));
            foreach (var item in staged) item.Paint();
            foreach (var item in staged) item.Validate();
            void Revert()
            {
                var errors = new List<Exception>();
                for (var i = touched - 1; i >= 0; i--) try { staged[i].Revert(); } catch (Exception e) { errors.Add(e); }
                touched = 0;
                if (errors.Count != 0) throw new AggregateException("Content rollback failed.", errors);
            }
            try
            {
                commit(() =>
                {
                    try { foreach (var item in staged) { touched++; item.Publish(); } }
                    catch (Exception error)
                    {
                        try { Revert(); } catch (Exception rollback) { throw new AggregateException(error, rollback); }
                        throw;
                    }
                });
            }
            catch (Exception error)
            {
                try { if (touched != 0) commit(Revert); }
                catch (Exception rollback)
                { Abort(new AggregateException(error, rollback)); throw; }
                // An in-transaction rollback failure cannot leave partially visible resources.
                if (error is AggregateException) Abort(error);
                throw;
            }
            foreach (var item in staged) item.Complete();
        }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            var errors = new List<Exception>();
            foreach (var item in staged.AsEnumerable().Reverse()) try { item.Dispose(); } catch (Exception error) { errors.Add(error); }
            if (errors.Count != 0)
            { if (failure is not null) errors.Insert(0, failure); throw new AggregateException(errors); }
        }
    }
}
