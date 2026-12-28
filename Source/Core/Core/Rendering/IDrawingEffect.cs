namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable, platform-independent description of one visual effect.</summary>
public interface IDrawingEffect { }

/// <summary>Immutable snapshot of effects in outer-to-inner application order.</summary>
public interface IDrawingEffectChain : IReadOnlyList<IDrawingEffect> { }
