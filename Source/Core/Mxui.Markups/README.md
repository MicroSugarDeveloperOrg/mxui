# Mxui.Markups

Define extensions for compiled Mxui mxaml. An extension can return a value, a binding, or a provider for a bindable property.

```csharp
using MicroSugar.Mxui.Markups;

namespace MyApp;

public sealed class WelcomeExtension : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => "Welcome";
}
```

```xml
<DrawingTextBlock xmlns="http://www.microsugar.com/mxui"
                  xmlns:local="using:MyApp"
                  Text="{local:Welcome}" />
```

Depends on `Mxui.Core`. The Mxui compiler generates the extension calls at build time.
