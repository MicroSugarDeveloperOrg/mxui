using System;
using System.Collections.Generic;
using System.Threading;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Native symbols and page state for native content inside drawing XAML
/// (DrawingNativeViewHost). The driver enters the
/// symbols once per document; a DrawingUserControl page enters the page state, which collects
/// x:Name members declared inside native content so they become page properties.</summary>
internal static class NativeXamlFragmentScope
{
    internal sealed class PageState
    {
        internal readonly List<(string Name, string Type)> Named = new();
    }

    private static readonly AsyncLocal<IReadOnlyDictionary<string, NativeXamlObjectSymbol>?> Objects = new();
    private static readonly AsyncLocal<PageState?> Page = new();

    internal static IReadOnlyDictionary<string, NativeXamlObjectSymbol>? NativeObjects => Objects.Value;
    internal static PageState? CurrentPage => Page.Value;

    internal static IDisposable EnterSymbols(IReadOnlyDictionary<string, NativeXamlObjectSymbol>? nativeObjects)
    {
        var previous = Objects.Value;
        Objects.Value = nativeObjects;
        return new Restore(() => Objects.Value = previous);
    }

    /// <summary>Only generated DrawingUserControl pages have an instance (`this`) that can own
    /// native members; other drawing factories are static and reject native content.</summary>
    internal static IDisposable EnterPage(bool isPage)
    {
        var previous = Page.Value;
        Page.Value = isPage ? new PageState() : null;
        return new Restore(() => Page.Value = previous);
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        private bool _done;
        public void Dispose() { if (_done) return; _done = true; restore(); }
    }
}
