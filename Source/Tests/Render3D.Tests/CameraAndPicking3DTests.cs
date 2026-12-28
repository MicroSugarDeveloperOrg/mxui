using System.Numerics;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class CameraAndPicking3DTests
{
    [TestMethod]
    public void OrthographicRaysStayParallelAndProjectionUsesZeroToOneDepth()
    {
        var c = new Camera3D(new(0, 0, 3), Vector3.Zero, Vector3.UnitY, projection: CameraProjection.Orthographic, orthographicHeight: 4);
        var a = c.GetRay(new(0, 0), new(200, 100));
        var b = c.GetRay(new(200, 100), new(200, 100));
        Assert.IsTrue(Vector3.Distance(a.Direction, b.Direction) < 1e-5);
        Assert.IsTrue(Vector3.Distance(a.Origin, b.Origin) > 1);
        foreach (var z in new[]
        {
            c.NearPlane,
            c.FarPlane
        }

        )
        {
            var p = Vector4.Transform(new Vector4(0, 0, 3 - z, 1), c.ViewProjection(1));
            Assert.AreEqual(z == c.NearPlane ? 0 : 1, p.Z / p.W, 1e-4);
        }
    }

    [TestMethod]
    public void OrbitPanZoomAndFitKeepBoundsInsideBothProjections()
    {
        var control = new OrbitCamera3D();
        var model = Mesh3DContent.CreateCube(Matrix4x4.CreateScale(2, 1, 3) * Matrix4x4.CreateTranslation(4, -2, 1));
        Assert.IsTrue(ModelGeometry3D.TryGetBounds(model, out var bounds));
        foreach (var projection in new[]
        {
            CameraProjection.Perspective,
            CameraProjection.Orthographic
        }

        )
        {
            control.SetProjection(projection);
            control.Orbit(.4f, .2f);
            control.Fit(bounds, .6f);
            var c = control.Camera;
            Assert.IsTrue(Vector3.Distance(c.Target, bounds.Center) < 1e-5);
            foreach (var x in new[]
            {
                bounds.Minimum.X,
                bounds.Maximum.X
            }

            )
                foreach (var y in new[]
                {
                    bounds.Minimum.Y,
                    bounds.Maximum.Y
                }

                )
                    foreach (var z in new[]
                    {
                        bounds.Minimum.Z,
                        bounds.Maximum.Z
                    }

                    )
                    {
                        var p = Vector4.Transform(new Vector4(x, y, z, 1), c.ViewProjection(.6f));
                        Assert.IsTrue(Math.Abs(p.X / p.W) < 1 && Math.Abs(p.Y / p.W) < 1 && p.Z / p.W >= 0 && p.Z / p.W <= 1);
                    }

            control.Pan(10, 5, 100);
            Assert.AreNotEqual(c.Target, control.Camera.Target);
            control.Zoom(1.2f);
            Assert.IsTrue(projection == CameraProjection.Orthographic ? control.Camera.OrthographicHeight < c.OrthographicHeight : Vector3.Distance(control.Camera.Position, control.Camera.Target) < Vector3.Distance(c.Position, c.Target));
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => control.Zoom(0));
    }

    [TestMethod]
    public void MeshPickReturnsNearestTransformedTriangleNormalBarycentricAndUv()
    {
        var far = Mesh3DContent.CreateCube(Matrix4x4.CreateTranslation(0, 0, -2));
        var near = Mesh3DContent.CreateCube(Matrix4x4.CreateScale(2, .5f, 1) * Matrix4x4.CreateTranslation(0, 0, 1));
        var scene = new Scene3DContent(new[] { far, near });
        Assert.IsTrue(ModelGeometry3D.TryPick(scene, new Ray3D(new(0, 0, 4), new(0, 0, -2)), out var hit));
        Assert.AreEqual(1, hit!.ObjectIndex);
        Assert.AreSame(near, hit.Mesh);
        Assert.AreEqual(1.5f, hit.Position.Z, 1e-5);
        Assert.AreEqual(2.5f, hit.Distance, 1e-5);
        Assert.AreEqual(1f, hit.Barycentric.X + hit.Barycentric.Y + hit.Barycentric.Z, 1e-5);
        Assert.AreEqual(1f, hit.Normal.Length(), 1e-5);
        Assert.IsTrue(hit.TextureCoordinate.X >= 0 && hit.TextureCoordinate.X <= 1);
        Assert.IsFalse(ModelGeometry3D.TryPick(scene, new(new(20, 0, 4), -Vector3.UnitZ), out _));
    }
}
