using System.Numerics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class MeshPickingExtensionTests
{
    private static readonly float[] Vertices = [-1, -1, .5f, 0, 0, 1, 1, 1, 1, 1, 0, 0, 1, -1, .5f, 0, 0, 1, 1, 1, 1, 1, 1, 0, 0, 1, .5f, 0, 0, 1, 1, 1, 1, 1, .5f, 1];
    private static readonly uint[] Indices = [0, 1, 2];
}
