#if MXUI_3D_GL
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
#elif MXUI_SKIA_GPU
namespace MicroSugar.Mxui.Rendering.Skia.Gpu;
#elif MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

// Snapshot only once per frame. Never assume GTK's presentation framebuffer is
// zero or leave our VAO, mask texture, blend mode or unpack state in GDK's context.
internal sealed unsafe class GlBorrowedState
{
    private readonly GlApi _gl;
    private readonly uint[] _capabilities;
    private readonly bool[] _enabled;
    private readonly int[] _viewport = new int[4], _scissor = new int[4];
    private readonly byte[] _colorMask = new byte[4];
    private readonly float[] _clearColor = new float[4];
    private readonly int[] _textures = new int[3], _samplers = new int[3];
    private readonly int[] _stencil = new int[14];
    private readonly int[] _polygon = new int[2];
    private readonly bool _coreProfile;
    private readonly int _readFramebuffer, _program, _vao, _buffer, _activeTexture, _renderbuffer, _unpack;
    private readonly int _unpackBuffer, _unpackRowLength, _unpackSkipRows, _unpackSkipPixels;
    private readonly int _srcRgb, _dstRgb, _srcAlpha, _dstAlpha, _equationRgb, _equationAlpha, _clearStencil;
    private readonly int _depthFunc;
    private readonly byte _depthMask;
    private readonly float _clearDepth;
    internal readonly uint Framebuffer;
    internal GlBorrowedState(GlApi gl)
    {
        _capabilities = gl.IsEs ? [0x0be2, 0x0b71, 0x0b90, 0x0c11, 0x0b44, 0x8c89] : [0x0be2, 0x0b71, 0x0b90, 0x0c11, 0x0b44, 0x8db9, 0x8c89, 0x0bf2];
        _depthFunc = gl.Integer(0x0b74); byte depthMask; gl.GetBooleanv(0x0b72, &depthMask); _depthMask = depthMask;
        float clearDepth; gl.GetFloatv(0x0b73, &clearDepth); _clearDepth = clearDepth;
        _gl = gl; Framebuffer = (uint)gl.Integer(0x8ca6); _readFramebuffer = gl.Integer(0x8caa);
        _program = gl.Integer(0x8b8d); _vao = gl.Integer(0x85b5); _buffer = gl.Integer(0x8894);
        _activeTexture = gl.Integer(0x84e0); _renderbuffer = gl.Integer(0x8ca7); _unpack = gl.Integer(0x0cf5);
        _unpackBuffer = gl.Integer(0x88ef); _unpackRowLength = gl.Integer(0x0cf2);
        _unpackSkipRows = gl.Integer(0x0cf3); _unpackSkipPixels = gl.Integer(0x0cf4);
        _enabled = _capabilities.Select(c => gl.IsEnabled(c) != 0).ToArray();
        fixed (int* p = _viewport) gl.GetIntegerv(0x0ba2, p);
        fixed (int* p = _scissor) gl.GetIntegerv(0x0c10, p);
        fixed (byte* p = _colorMask) gl.GetBooleanv(0x0c23, p);
        fixed (float* p = _clearColor) gl.GetFloatv(0x0c22, p);
        if (!gl.IsEs) { fixed (int* p = _polygon) gl.GetIntegerv(0x0b40, p); _coreProfile = (gl.Integer(0x9126) & 1) != 0; }
        for (var unit = 0; unit < 3; unit++)
        {
            gl.ActiveTexture((uint)(0x84c0 + unit)); _textures[unit] = gl.Integer(0x8069); _samplers[unit] = gl.Integer(0x8919);
        }
        gl.ActiveTexture((uint)_activeTexture);
        _srcRgb = gl.Integer(0x80c9); _dstRgb = gl.Integer(0x80c8); _srcAlpha = gl.Integer(0x80cb); _dstAlpha = gl.Integer(0x80ca);
        _equationRgb = gl.Integer(0x8009); _equationAlpha = gl.Integer(0x883d); _clearStencil = gl.Integer(0x0b91);
        uint[] names = [0x0b92, 0x0b97, 0x0b93, 0x0b98, 0x0b94, 0x0b95, 0x0b96,
            0x8800, 0x8ca3, 0x8ca4, 0x8ca5, 0x8801, 0x8802, 0x8803];
        for (var i = 0; i < names.Length; i++) _stencil[i] = gl.Integer(names[i]);
    }
    internal void Restore()
    {
        var gl = _gl; gl.DepthFunc((uint)_depthFunc); gl.DepthMask(_depthMask);
        if (gl.IsEs) gl.ClearDepthf(_clearDepth); else gl.ClearDepth(_clearDepth);
        gl.BindFramebuffer(0x8ca9, Framebuffer); gl.BindFramebuffer(0x8ca8, (uint)_readFramebuffer);
        gl.UseProgram((uint)_program); gl.BindVertexArray((uint)_vao); gl.BindBuffer(0x8892, (uint)_buffer);
        gl.BindRenderbuffer(0x8d41, (uint)_renderbuffer); gl.PixelStorei(0x0cf5, _unpack);
        gl.BindBuffer(0x88ec, (uint)_unpackBuffer); gl.PixelStorei(0x0cf2, _unpackRowLength);
        gl.PixelStorei(0x0cf3, _unpackSkipRows); gl.PixelStorei(0x0cf4, _unpackSkipPixels);
        for (var unit = 0; unit < 3; unit++)
        {
            gl.ActiveTexture((uint)(0x84c0 + unit)); gl.BindTexture(0x0de1, (uint)_textures[unit]); gl.BindSampler((uint)unit, (uint)_samplers[unit]);
        }
        gl.ActiveTexture((uint)_activeTexture);
        gl.Viewport(_viewport[0], _viewport[1], _viewport[2], _viewport[3]);
        gl.Scissor(_scissor[0], _scissor[1], _scissor[2], _scissor[3]);
        gl.ColorMask(_colorMask[0], _colorMask[1], _colorMask[2], _colorMask[3]);
        gl.ClearColor(_clearColor[0], _clearColor[1], _clearColor[2], _clearColor[3]); gl.ClearStencil(_clearStencil);
        if (!gl.IsEs) { if (_coreProfile) gl.PolygonMode(0x0408, (uint)_polygon[0]);
        else { gl.PolygonMode(0x0404, (uint)_polygon[0]); gl.PolygonMode(0x0405, (uint)_polygon[1]); } }
        gl.BlendFuncSeparate((uint)_srcRgb, (uint)_dstRgb, (uint)_srcAlpha, (uint)_dstAlpha);
        gl.BlendEquationSeparate((uint)_equationRgb, (uint)_equationAlpha);
        for (var face = 0; face < 2; face++)
        {
            var i = face * 7; var side = face == 0 ? 0x0404u : 0x0405u;
            gl.StencilFuncSeparate(side, (uint)_stencil[i], _stencil[i + 1], (uint)_stencil[i + 2]);
            gl.StencilMaskSeparate(side, (uint)_stencil[i + 3]); gl.StencilOpSeparate(side, (uint)_stencil[i + 4], (uint)_stencil[i + 5], (uint)_stencil[i + 6]);
        }
        for (var i = 0; i < _capabilities.Length; i++)
            if (_enabled[i]) gl.Enable(_capabilities[i]); else gl.Disable(_capabilities[i]);
    }
}
