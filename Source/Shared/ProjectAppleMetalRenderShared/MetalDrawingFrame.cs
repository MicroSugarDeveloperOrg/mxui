using Metal;

namespace MicroSugar.Mxui.Rendering.Metal;

internal sealed unsafe class MetalDrawingFrame : IDisposable
{
    private readonly MetalDrawingBackend _device;
    internal readonly MetalSubmissionSlots.Lease Lease;
    internal IMTLCommandBuffer Command { get; private set; }
    internal readonly IMTLDrawable? Drawable;
    internal IMTLTexture? Output { get => _device.CompositionOutput; set => _device.CompositionOutput = value; }
    internal bool Replay;
    internal readonly HashSet<MetalDrawingBackend.Texture> Used = new(), Retired = new();
    internal bool Completed;
    internal readonly MetalFramePublication Publication = new();
    private bool _submitted, _disposed;
    private int _bufferIndex;
    private IMTLRenderCommandEncoder? _batchEncoder;
    private MetalDrawingBackend.Target? _batchTarget;
    private MTLRenderPassDescriptor? _renderPass;
    private MTLRenderPassColorAttachmentDescriptor? _colorAttachment;
    private MTLRenderPassStencilAttachmentDescriptor? _stencilAttachment;
    private readonly MetalFrameObservers _publicationCallbacks = new();
    internal void ObserveSubmission(Action<bool> observer) => _publicationCallbacks.Add(observer);
    private void NotifyPublication(bool submitted) => _publicationCallbacks.Resolve(submitted);
    internal MetalDrawingFrame(MetalDrawingBackend device, MetalSubmissionSlots.Lease lease, IMTLDrawable? drawable)
    {
        _device = device; Lease = lease; Drawable = drawable;
        Command = device.Queue.CommandBuffer() ?? throw new InvalidOperationException("Metal command buffer unavailable.");
    }
    internal IMTLBuffer Upload(float[] data, int count)
    {
        var slot = _device.Buffers[Lease.Index];
        var entries = slot.Entries;
        var bytes = checked((nuint)(count * sizeof(float)));
        var index = _bufferIndex++;
        var capacity = index < entries.Count ? entries[index].Capacity : 0;
        if (capacity < bytes)
        {
            var delta = (long)(bytes - capacity);
            if (slot.Bytes + delta > 16 * 1024 * 1024)
                throw new InvalidOperationException("Metal per-slot vertex buffer budget exceeded.");
            var replacement = _device.Device.CreateBuffer(bytes, MTLResourceOptions.StorageModeShared)
                ?? throw new InvalidOperationException("Metal vertex allocation failed.");
            if (index == entries.Count)
                entries.Add((replacement, bytes));
            else
            {
                entries[index].Buffer.Dispose();
                entries[index] = (replacement, bytes);
            }
            slot.Bytes += delta;
        }
        // The slot is leased until completion, so these writes never race the GPU.
        var buffer = entries[index].Buffer;
        System.Runtime.InteropServices.Marshal.Copy(data, 0, buffer.Contents, count); return buffer;
    }
    internal IMTLRenderCommandEncoder BatchEncoder(MetalDrawingBackend.Target? target, bool clearStencil = false)
    {
        if (!clearStencil && _batchEncoder is not null && ReferenceEquals(_batchTarget, target))
            return _batchEncoder;
        var encoder = Encoder(target, clearStencil: clearStencil);
        _batchTarget = target;
        return _batchEncoder = encoder;
    }

    private void EndBatch()
    {
        if (_batchEncoder is not { } encoder) return;
        _batchEncoder = null;
        _batchTarget = null;
        using (encoder) encoder.EndEncoding();
    }

    internal IMTLCommandBuffer PrepareExternalEncoding()
    {
        // An encoder for the same command buffer can only start after the drawing batch has ended.
        EndBatch();
        return Command;
    }

    // Only arbitrary CPU pixel effects need this barrier. Keep the drawable, submission lease
    // and resources alive until the final command publishes the frame.
    internal void FinishReadback()
    {
        EndBatch();
        var previous = Command;
        Command = _device.Queue.CommandBuffer() ?? throw new InvalidOperationException("Metal continuation unavailable.");
        using (previous)
        {
            previous.Commit();
            previous.WaitUntilCompleted();
            if (previous.Status != MTLCommandBufferStatus.Completed)
                throw new InvalidOperationException(previous.Error?.LocalizedDescription ?? "Metal effect readback failed.");
        }
    }

    internal IMTLRenderCommandEncoder Encoder(MetalDrawingBackend.Target? target, bool clear = false, bool clearStencil = false)
    {
        // A different target, attachment clear or offscreen filter starts a new pass.
        EndBatch();
        if (_renderPass is null)
        {
            _renderPass = new MTLRenderPassDescriptor();
            _colorAttachment = _renderPass.ColorAttachments[0];
            _stencilAttachment = _renderPass.StencilAttachment
                ?? throw new InvalidOperationException("Metal stencil attachment unavailable.");
            _colorAttachment.StoreAction = MTLStoreAction.Store;
            _colorAttachment.ClearColor = new MTLClearColor(0, 0, 0, 0);
            _stencilAttachment.ClearStencil = 0;
        }
        var color = _colorAttachment!;
        var stencil = _stencilAttachment!;
        if (target is null) color.Texture = Output ?? ((CoreAnimation.ICAMetalDrawable)Drawable!).Texture;
        else { color.Texture = target.Texture.Native; Used.Add(target.Texture); }
        color.LoadAction = clear ? MTLLoadAction.Clear : MTLLoadAction.Load;
        stencil.Texture = target?.Texture.Stencil;
        stencil.LoadAction = target is null ? MTLLoadAction.DontCare :
            clear || clearStencil ? MTLLoadAction.Clear : MTLLoadAction.Load;
        stencil.StoreAction = target is null ? MTLStoreAction.DontCare : MTLStoreAction.Store;
        return Command.CreateRenderCommandEncoder(_renderPass) ?? throw new InvalidOperationException("Metal render encoder unavailable.");
    }
    internal void Use(MetalDrawingBackend.Texture texture) => Used.Add(texture);
    internal void Uniforms(IMTLRenderCommandEncoder encoder, ReadOnlySpan<float> values, bool vertex = true, bool fragment = true)
    {
        fixed (float* p = values)
        {
            if (vertex) encoder.SetVertexBytes((nint)p, (nuint)(values.Length * sizeof(float)), 1);
            if (fragment) encoder.SetFragmentBytes((nint)p, (nuint)(values.Length * sizeof(float)), 1);
        }
    }
    internal void Commit()
    {
        if (!Publication.CanSubmit) return;
        try { EndBatch(); _device.Submit(this); Publication.Submitted(); _submitted = true; }
        finally{NotifyPublication(_submitted);}
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        try
        {
            if (!_submitted)
            {
                try { EndBatch(); }
                finally
                {
                    try { _device.Discard(this); }
                    finally { NotifyPublication(false); }
                }
            }
        }
        finally
        {
            // Native publication observers can fail; still release every frame
            // wrapper and detach the frame from its owner.
            try
            {
                using var pass = _renderPass;
                using var color = _colorAttachment;
                using var stencil = _stencilAttachment;
                Command.Dispose();
            }
            finally
            {
                try { Drawable?.Dispose(); }
                finally { Output = null; _device.Frame = null; _device.DrainGpuInterop(); }
            }
        }
    }
}
