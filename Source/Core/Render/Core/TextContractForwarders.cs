using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Rendering;

// Text request metadata now lives in Core so drawing-control contracts can expose it
// without a Core -> Render dependency. Preserve unchanged Render type identities.
// DrawingTextStyle and its enums were renamed to the shared Typography contract;
// type forwarding cannot preserve a renamed type's identity.
[assembly: TypeForwardedTo(typeof(TextLayoutRequest))]
[assembly: TypeForwardedTo(typeof(TextLayoutWrapping))]
[assembly: TypeForwardedTo(typeof(TextLayoutAlignment))]
[assembly: TypeForwardedTo(typeof(TextLayoutTrimming))]
[assembly: TypeForwardedTo(typeof(TextLayoutDirection))]
