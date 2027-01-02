using System.Numerics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Core.ContractTests;

[TestClass]
public sealed partial class Render3DPhase7Tests
{
    [TestMethod]
    public void Scene3DD3D11EmbeddedFxcShadersMatchVerifiedHashesAndAbiConstants()
    {
        var abi = new[]
        {
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.FrameConstantBytes,
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.DrawConstantBytes,
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.InstanceStride
        };
        CollectionAssert.AreEqual(new[] { 480, 176, 80 }, abi);
        Assert.AreEqual(0, abi[0] % 16);
        Assert.AreEqual(0, abi[1] % 16);

        (byte[] Bytes, string ExpectedSha256)[] assets =
        [
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DMeshVertex, "5CAB068D49ABDE215673C83E8ADC7F43F51928D5B0412F3272C27C7458AC8FE3"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DMeshInstancedVertex, "BB291528CDFAAF264FC6E8DC37B9D8AF80C9FEC21CB8225142E8F9F4C6895DC8"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DMeshFragment, "61886F7F8B421CCAABB4E0840184382595ADB703EFE44C85C092AE05E2B92C9D"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DLinePointVertex, "7B65F509951D5156CD8461BD55219BFB7CA56571CCE0B1C408EDE2CCBC1F5B0D"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DLinePointFragment, "C01A14544563118641DBBF68AEB16880D8A7836A5E85C490C1E5ECD7F8C7A18A")
        ];

        foreach (var (bytes, expected) in assets)
        {
            Assert.IsTrue(bytes.Length >= 32, "Expected compiled DXBC container.");
            Assert.AreEqual((byte)'D', bytes[0]);
            Assert.AreEqual((byte)'X', bytes[1]);
            Assert.AreEqual((byte)'B', bytes[2]);
            Assert.AreEqual((byte)'C', bytes[3]);
            var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            Assert.AreEqual(expected, actual);
        }
    }

    [TestMethod]
    public void Scene3DD3D11Phase7ShadowAndNormalMapShadersMatchVerifiedHashesAndAbiConstants()
    {
        // Scene3D.Phase7.hlsl cbuffers: frame = Phase 5 + shadowViewProjection (64) + shadowParams (16);
        // draw = Phase 5 + normalParams (16). Both stay 16-byte aligned for D3D11 constant buffers.
        CollectionAssert.AreEqual(new[] { 560, 192 }, new[]
        {
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DPhase7FrameConstantBytes,
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DPhase7DrawConstantBytes
        });

        // fxc.exe 10.0.26100.9457 /WX /O3, two independent compiles byte-identical.
        (byte[] Bytes, string ExpectedSha256)[] assets =
        [
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DPhase7MeshVertex, "0B21835C26CA338B047DFBF134A1F231D350A6528EDDEF677A33F928356FBE81"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DPhase7MeshInstancedVertex, "AA3EF37B224BFB51FF65D9521CD178D4CA9C6B4B1E8AB5B6DB2E5C1C8AF626BD"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DPhase7MeshFragment, "373C44CA83F5CE5D9D39EBDAD26323BF93843B17E696FAC7549AFDFF0C7BEF31"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DPhase7ShadowFragment, "F9A43EA99DE01B94E2078A1126D15D7A80E9500320E7DE8A6A52D5F9875D461C"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DPhase7LinePointVertex, "EE04F8D430F112AF87A5416417CF10E43374465742B73A8E813E319986C80499"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.Direct3DPhase7LinePointFragment, "9B887736D72E35728445D7F102388D479D0212DC588EF135702A60815FECDD72")
        ];

        foreach (var (bytes, expected) in assets)
        {
            Assert.IsTrue(bytes.Length >= 32, "Expected compiled DXBC container.");
            CollectionAssert.AreEqual("DXBC"u8.ToArray(), bytes.Take(4).ToArray());
            Assert.AreEqual(expected, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        }
    }

    [TestMethod]
    public void Scene3DVulkanEmbeddedSpvShadersMatchVerifiedHashesAndSpirvHeader()
    {
        var abi = new[]
        {
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.VulkanMeshFrameUniformBytes,
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.VulkanMeshDrawUniformBytes,
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.VulkanLineFrameUniformBytes,
            MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.VulkanLineDrawUniformBytes
        };
        CollectionAssert.AreEqual(new[] { 560, 192, 480, 176 }, abi);
        foreach (var size in abi) Assert.AreEqual(0, size % 16);

        (byte[] Bytes, string ExpectedSha256)[] assets =
        [
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.VulkanMeshVertex, "7859F561A60A452ACF325FB586CF178F4CA57D74EEE96F556B902F2E407AD00A"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.VulkanMeshFragment, "20DACF82672E67318395AFBC180077406A98E7BB5038E507C8EDCC911E560308"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.VulkanLinePointVertex, "E6E535BC793538106429F4393B87315A589A3D477F38FC027C85504569E61D04"),
            (MicroSugar.Mxui.Rendering.Shaders.Scene3DShaders.VulkanLinePointFragment, "ECDAC33D554ED4366F3B0E4F6D3819D7B528D94F8D5CD593DC468CBAA6B4BEC8")
        ];

        foreach (var (bytes, expected) in assets)
        {
            Assert.IsTrue(bytes.Length >= 20, "Expected compiled SPIR-V module.");
            Assert.AreEqual(0, bytes.Length % 4, "SPIR-V binary length must be 32-bit word aligned.");
            Assert.AreEqual(0x07230203u, BitConverter.ToUInt32(bytes, 0), "Expected SPIR-V magic header 0x07230203.");
            var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            Assert.AreEqual(expected, actual);
        }
    }

    [TestMethod]
    public void WorkstationToolbarWrapPanelKeepsAllButtonsWithinFoldableViewportWidth()
    {
        MicroSugar.Mxui.ContractTests.TestAppContext.EnsureInitialized();
        using var wrap = new DrawingWrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 4, Margin = new Thickness(8, 6, 8, 2) };
        string[] labels = ["Iso", "Front", "Top", "Right", "Fit", "Ortho/Persp", "Pause/Run", "Section Cut", "Thermal", "X-Ray", "Shadows"];
        var buttons = new List<DrawingButton>(labels.Length);
        foreach (var text in labels)
        {
            var btn = new DrawingButton { Content = text, Width = 84, Height = 32 };
            buttons.Add(btn);
            wrap.Children.Add(btn);
        }

        // Pixel Fold unfolded logical width (~852 DIP): 11 * 84 + 10 * 6 + 16 = 1000 > 852, so trailing buttons must wrap.
        const double foldableWidth = 852;
        wrap.Measure(foldableWidth, double.PositiveInfinity);
        wrap.Arrange(new Rect(0, 0, foldableWidth, wrap.DesiredSize.Height));
        Assert.IsTrue(wrap.DesiredSize.Height > 40, $"Expected toolbar to wrap onto 2+ rows at {foldableWidth} DIP (height={wrap.DesiredSize.Height}).");
        foreach (var btn in buttons)
        {
            Assert.IsTrue(btn.LayoutRect.Width >= 84, $"Button '{btn.Content}' width collapsed.");
            Assert.IsTrue(btn.LayoutRect.Right <= foldableWidth - 8 + 1e-6, $"Button '{btn.Content}' overflowed right edge ({btn.LayoutRect.Right} > {foldableWidth - 8}).");
        }

        // Wide desktop width (1120 DIP): all 11 buttons stay on a single row.
        const double desktopWidth = 1120;
        wrap.Measure(desktopWidth, double.PositiveInfinity);
        wrap.Arrange(new Rect(0, 0, desktopWidth, wrap.DesiredSize.Height));
        Assert.IsTrue(wrap.DesiredSize.Height <= 44, $"Expected single row at {desktopWidth} DIP (height={wrap.DesiredSize.Height}).");
    }
}
