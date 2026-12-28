using System.Numerics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
[DoNotParallelize]
public sealed class GraphicsDeviceTests
{
    [TestMethod]
    public void BorrowedTextureBelongsOnlyToItsDeviceAndRejectsOtherThreads()
    {
        using var device = new Direct3D11Device();
        using var other = new Direct3D11Device();
        using var surface = device.CreateGpuSurface(8,8);
        Assert.IsTrue(surface.TryBeginWrite(out var write));
        using (write)
        {
            var texture = write!.GetResource<Direct3D11Texture>();
            Assert.IsTrue(texture.BelongsTo(device));
            Assert.IsFalse(texture.BelongsTo(other));
            int calls = 0;
            device.WithDevice((d,c) => texture.WithTexture(t =>
            {
                Assert.IsTrue(d != 0 && c != 0 && t != 0);
                calls++;
            }));
            Assert.AreEqual(1, calls);
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { texture.WithTexture(_ => calls++); }
                catch (Exception ex) { failure = ex; }
            });
            thread.Start();
            thread.Join();
            Assert.IsInstanceOfType<InvalidOperationException>(failure);
            Assert.AreEqual(1, calls);
        }
    }

    [TestMethod]
    public void AdapterDescriptionUsesNativeLuidAlignment()
    {
        var luidOffset = 272 + 3 * IntPtr.Size;
        Assert.AreEqual(luidOffset, System.Runtime.InteropServices.Marshal.OffsetOf<Direct3D11Adapters.AdapterDesc>(nameof(Direct3D11Adapters.AdapterDesc.LuidLow)).ToInt32());
        Assert.AreEqual(luidOffset + 4, System.Runtime.InteropServices.Marshal.OffsetOf<Direct3D11Adapters.AdapterDesc>(nameof(Direct3D11Adapters.AdapterDesc.LuidHigh)).ToInt32());
        Assert.AreEqual(luidOffset + 8, System.Runtime.InteropServices.Marshal.OffsetOf<Direct3D11Adapters.AdapterDesc>(nameof(Direct3D11Adapters.AdapterDesc.Flags)).ToInt32());
        Assert.AreEqual(IntPtr.Size == 4 ? 296 : 312, System.Runtime.InteropServices.Marshal.SizeOf<Direct3D11Adapters.AdapterDesc>());
    }

    [TestMethod]
    public void DeviceIdentityMatchesEnumeratedAndSelectedHardwareAdapter()
    {
        using var device = new Direct3D11Device();
        var identity = device.AdapterIdentity;
        Assert.IsTrue(Direct3D11Adapters.Enumerate().Any(adapter => adapter.Identity.Equals(identity)));
        using var selected = new Direct3D11Device(identity);
        Assert.AreEqual(identity, selected.AdapterIdentity);
    }

    [TestMethod]
    public void Gpu2DWorksWithoutAny3DAssemblyAndImportsSameDevicePixels()
    {
        Assert.IsFalse(typeof(Direct3D11Device).Assembly.GetReferencedAssemblies().Any(a => a.Name!.Contains("Render3D") || a.Name.Contains("Render.Shaders")));
        Assert.IsFalse(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name!.StartsWith("Mxui.Render3D", StringComparison.Ordinal)));
        using var device = new Direct3D11Device(); using var context = new Direct2DTextureContext(device);
        using var source = device.CreateGpuSurface(32, 32); using var output = device.CreateGpuSurface(32, 32);
        Assert.IsTrue(source.TryBeginWrite(out var first));
        using (first)
        using (var target = context.CreateTarget(first!))
        {
            using (var drawing = context.BeginDraw(target, first!))
            { drawing.Clear(new(0, 0, 1, 1)); drawing.FillRectangle(new Rect(8, 8, 16, 16), new(1, 0, 0, 1)); }
            first!.Publish();
        }
        Assert.IsTrue(source.TryAcquireRead(out var sourceRead));
        Direct2DTextureContext.SourceImage image;
        using (sourceRead) image = context.CreateSourceImage(sourceRead!);
        using var cachedImage = image;
        Assert.IsTrue(output.TryBeginWrite(out var second));
        using (second)
        using (var target = context.CreateTarget(second!))
        {
            using (var drawing = context.BeginDraw(target, second!))
            { drawing.Clear(Vector4.Zero); Assert.IsTrue(drawing.DrawGpuSurface(source, new Rect(0, 0, 32, 32), cachedImage)); Assert.IsFalse(source.TryBeginWrite(out _), "Retain reads through D2D EndDraw."); }
            second!.Publish();
        }
        var pixels = GpuPixelProbe.Read(device, output);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, pixels.Take(4).ToArray());
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, pixels.Skip((16 * 32 + 16) * 4).Take(4).ToArray());
        Assert.AreEqual(32L * 32 * 4 * 2, device.AllocatedSurfaceBytes);
        using var other = new Direct3D11Device(); Assert.IsFalse(other.CanImport(source.Descriptor));
        var descriptor = source.Descriptor;
        var differentQueue = new GpuSurfaceDescriptor(descriptor.Backend, descriptor.DeviceId, descriptor.Generation, 32, 32,
            descriptor.Format, descriptor.AlphaMode, descriptor.ColorSpace, descriptor.Origin, 1, 1, Guid.NewGuid());
        Assert.IsFalse(device.CanImport(differentQueue));
        device.InvalidateSurfaces(); Assert.IsFalse(source.IsValid); Assert.IsFalse(device.CanImport(descriptor));
        Assert.AreEqual(0, device.AllocatedSurfaceBytes);
    }
    [TestMethod]
    public void GenerationDisposalAndBudgetRespectActiveScopes()
    {
        using var device = new Direct3D11Device(64);
        var lease = device.CreateGpuSurface(4, 4); Assert.ThrowsExactly<InvalidOperationException>(() => device.CreateGpuSurface(1, 1));
        Assert.IsTrue(lease.TryBeginWrite(out var writing));
        lease.Dispose(); Assert.AreEqual(64L, device.AllocatedSurfaceBytes); Assert.IsFalse(lease.IsValid);
        writing!.Dispose(); Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
        using var next = device.CreateGpuSurface(4, 4);
        Assert.IsTrue(next.TryBeginWrite(out var nextWrite)); nextWrite!.Publish(); nextWrite.Dispose();
        Assert.IsTrue(next.TryAcquireRead(out var reading)); device.Dispose(); Assert.IsFalse(next.IsValid);
        reading!.Dispose(); Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
    }
    [TestMethod]
    public void NativeTimelineSignalsWaitsAndRejectsStaleOrForeignTokens()
    {
        using var device=new Direct3D11Device();using var a=device.CreateQueueFence();using var b=device.CreateQueueFence();
        var point=a.Signal();Assert.IsTrue(b.CanWait(point));b.EnqueueWait(point);var consumed=b.Signal();a.EnqueueWait(consumed);
        var timeout=System.Diagnostics.Stopwatch.StartNew();while(!b.IsComplete(consumed)&&timeout.ElapsedMilliseconds<5000)Thread.Yield();
        Assert.IsTrue(b.IsComplete(consumed),"Hardware fence failed to complete.");
        using var foreignDevice=new Direct3D11Device();using var foreign=foreignDevice.CreateQueueFence();Assert.IsFalse(foreign.CanWait(point));
        b.Dispose();Assert.IsFalse(b.CanWait(point));
        device.InvalidateSurfaces();Assert.ThrowsExactly<InvalidOperationException>(()=>a.Signal());
    }
    [TestMethod]
    public void LegacyDescriptorConstructorKeepsItsSingleQueueIdentity()
    {
        var id = Guid.NewGuid(); var descriptor = new GpuSurfaceDescriptor(GpuBackend.Metal, id, 3, 10, 10);
        Assert.AreEqual(id, descriptor.QueueId); Assert.IsTrue(new GraphicsDeviceIdentity(GpuBackend.Metal, id, id, 3).Owns(descriptor));
        Assert.IsFalse(new GraphicsDeviceIdentity(GpuBackend.Metal, id, id, 4).Owns(descriptor));
        Assert.ThrowsExactly<ArgumentException>(() => new GraphicsDeviceIdentity(GpuBackend.Metal, id, Guid.Empty, 3));
    }
    [TestMethod]
    public void HwndPresenterResizesAndStretchesCappedTextureWithout3D()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new Forms.Form { ShowInTaskbar = false, StartPosition = Forms.FormStartPosition.Manual, Location = new(-32000, -32000), ClientSize = new(320, 240) };
                using var device = new Direct3D11Device(); using var context = new Direct2DTextureContext(device);
                form.Show(); Forms.Application.DoEvents();
                using var presenter = new Direct3D11SwapChain(device, form.Handle, 32, 32);
                foreach (var size in new[] { (32, 32), (64, 48), (32, 32) })
                {
                    using var lease = device.CreateGpuSurface(size.Item1, size.Item2);
                    Assert.IsTrue(lease.TryBeginWrite(out var writing));
                    using (writing)
                    using (var target = context.CreateTarget(writing!))
                    { using (var draw = context.BeginDraw(target, writing!)) draw.Clear(new(0, 1, 0, 1)); writing!.Publish(); }
                    presenter.Resize(size.Item1, size.Item2); presenter.TryPresent(lease); // Offscreen HWND may be occluded.
                    device.CheckDeviceStatus();
                }
                form.Hide();
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)));
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
