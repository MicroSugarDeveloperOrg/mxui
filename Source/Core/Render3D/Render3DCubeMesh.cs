namespace MicroSugar.Mxui.Rendering.ThreeD;
/// <summary>Shared diagnostic geometry. Packed position/color float triples, 36 vertices.</summary>
public static class Render3DCubeMesh
{
    public static float[] CreateVertices()
    {
        float[][] positions = [[-.5f,-.5f,.5f, .5f,-.5f,.5f, .5f,.5f,.5f, -.5f,.5f,.5f], [.5f,-.5f,-.5f, -.5f,-.5f,-.5f, -.5f,.5f,-.5f, .5f,.5f,-.5f], [.5f,-.5f,.5f, .5f,-.5f,-.5f, .5f,.5f,-.5f, .5f,.5f,.5f], [-.5f,-.5f,-.5f, -.5f,-.5f,.5f, -.5f,.5f,.5f, -.5f,.5f,-.5f], [-.5f,.5f,.5f, .5f,.5f,.5f, .5f,.5f,-.5f, -.5f,.5f,-.5f], [-.5f,-.5f,-.5f, .5f,-.5f,-.5f, .5f,-.5f,.5f, -.5f,-.5f,.5f]];
        float[][] colors = [[.1f,.47f,1], [1,.2f,.2f], [.2f,.8f,.3f], [1,.7f,.1f], [.6f,.3f,1], [.1f,.8f,.9f]];
        var mesh = new float[36 * 6]; int index = 0;
        for (var face = 0; face < 6; face++) foreach (var vertex in new[] { 0, 1, 2, 0, 2, 3 })
        { Array.Copy(positions[face], vertex * 3, mesh, index, 3); Array.Copy(colors[face], 0, mesh, index + 3, 3); index += 6; }
        return mesh;
    }
}