# Drawing build-time compiler (initial slice)

## Default MXAML / MXCSS items

Referencing the compiler package imports its build props/targets automatically. Files under the project are collected as `MxuiXaml` / `MxuiCss`, respecting SDK excludes and build-output directories. Repository projects receive the early props from `Directory.Build.props` and retain their existing compiler targets import. No per-file configuration is required for ordinary pages, templates or styles.

`Views/Editor.mxaml` generates an `Editor` factory under `$(RootNamespace).Views`; `Views/Editor.mxcss` generates `EditorStyles`. A code-behind page's root `x:Class` supplies its namespace and class, independent of its physical filename. Explicit metadata always wins. `OutputFile` defaults to `$(IntermediateOutputPath)Mxui/<relative-source-path>.g.cs`, preserving the extension and folders to avoid XAML/CSS or same-filename collisions. Linked sources use their virtual `Link` path; unlinked external sources receive a stable separate path. Unsupported filename characters are normalized to underscores; ambiguous generated class names fail with a build diagnostic.

```xml
<ItemGroup>
  <MxuiCss Update="Views/Editor.mxcss" ClassName="EditorStyles" />
  <MxuiXaml Remove="Includes/**/*.mxaml" />
</ItemGroup>
```

Removed factory inputs can still be read through includes. Files explicitly declared as `MxuiResource` or a page's `PageCss` keep that role instead of generating another standalone factory; an explicit `MxuiXaml` / `MxuiCss Include` can opt into both roles. `PageCss` remains explicit; a same-name CSS file is not silently attached to a page. Use `EnableDefaultMxuiItems=false` to opt out of automatic collection, or the SDK's `EnableDefaultItems=false`; explicit `Include` entries remain supported and receive missing metadata defaults. Existing complete `Include` entries take precedence over implicit items without duplicate compilation.

For a source consumer outside this repository, import `Build/Mxui.Drawing.Style.props` **before** its project item groups and `Build/Mxui.Drawing.Style.targets` afterwards. This ordering gives `Update` / `Remove` their normal MSBuild meaning. Historical targets-only imports still discover files and honor explicit includes; import the props early when using overrides/removals. The NuGet package handles both imports automatically.

These are build-only conventions. They do not add runtime parsing, renderer selection or application dependencies. The current watch tool and VS 0.1.16 discover added/deleted/renamed markup in active project roots, new subdirectories and watched external directories. Metadata-only `PrepareMxuiHotReload` refreshes sources, type discovery and batch manifests with project-reference builds disabled; ordinary saves retain the warm session. Deleted generated types require restarting F5, as existing CLR objects cannot be unloaded. Project-reference/framework/configuration changes still require a fresh session. See `docs/hot-reload.md` for explicit Include, Compile membership and debugger boundaries.

## Source generators and MVVM

MXAML discovery runs the project's declared Roslyn source generators before resolving
bindings. It receives the actual Analyzer, AdditionalFiles and EditorConfigFiles inputs,
including global/per-file analyzer options, generated global usings and the project's
language version, assembly name, nullable context, output kind and unsafe setting.
Those inputs also participate in incremental MXAML generation. Runtime bindings remain
statically typed; applications do not load Roslyn or scan ViewModel members.

CommunityToolkit.Mvvm 8.4.2 is verified with ObservableProperty fields/partial properties,
RelayCommand, command parameters, AsyncRelayCommand and CanExecute notifications.
The framework libraries do not require a Toolkit runtime dependency. Independent
generator tests cover additional-file/config changes without stale generated files.
Ordinary generators still cannot arbitrarily consume one another's normal output in
the same pass; existing MXAML type-visibility rules and SDK/Roslyn compatibility apply.

## Type discovery

Repository builds place the compiler and its SDK Roslyn runtime in
`Binary/tools/Mxui.Drawing.Css.Compiler/<Configuration>/<NETCoreSdkVersion>/net10.0/`.
Build targets consume the compiler project's `TargetPath`; do not hard-code its old
`Binary/library` location. Individual library/test outputs may contain a different Roslyn
version and are not a safe runtime directory for this executable. Explicit output
overrides and the NuGet `tools/net10.0/any` package layout remain supported.

For the reported Roslyn 5.12/5.3 mismatch, rebuild consumers normally so the build
target uses this private executable; do not repair the shared library directory by
copying individual Roslyn DLLs. The accompanying `MXUIL1003` messages come from
the IDE language catalog and require a separate catalog/extension check. Android
`MSB4181` is a wrapper failure and still needs its underlying build diagnostic;
these messages are not proof that the Roslyn runtime is their only cause.

`DrawingBorder.BoxShadow` / CSS `box-shadow` accepts comma-separated outer/inset
shadows with offsets, CSS blur radius, signed spread and optional color/currentColor.
XAML literals compile to the same immutable `DrawingBoxShadowCollection`; there is
no runtime CSS parser. This is distinct from the subtree `Effects` filter chain.

XAML types are now discovered at build time from project C# sources and resolved
reference metadata. Ordinary control libraries need no symbol file. Use `using:`
or assembly `XmlnsDefinition` mappings, and `x:DataType` for strongly typed
DataContext paths. Public static converter methods and resource factories are
discovered too. Explicit symbols remain optional compatibility/override metadata.
Single-child containers declare `[ContentProperty(nameof(Content))]` (or another public
child member) so inheritance from a panel does not accidentally route implicit XAML into
`Children`. Discovery emits `clrContent: true` for writable drawing-element slots without
a bindable field. Object trees and control templates then use static CLR assignments,
including explicit content, null and static object resources; template descendants keep
their name scope and owner bindings. This metadata does not enable bindings or dynamic
resources on a CLR-only property. `DrawingScrollViewer` uses this contract for its Content;
its separate Items property remains explicit and mutually exclusive with Content.

Roslyn is a build-tool dependency only; generated applications do not load it or
scan assemblies at runtime. See `docs/drawing-xaml-type-discovery.md` for supported
types, converter conventions, CSS typed/null variables and remaining boundaries.

Application XAML now generates `InitializeModule()` for a partial `MxuiApplication` class.
`Application.Resources` accepts a ResourceDictionary and project-file ResourceIncludes;
`Application.Styles` accepts registered theme packages, inline styles and StyleIncludes.
Included CSS is optional and uses the same style runtime.

CSS preserves web declaration habits, including independently cascading background longhands.
Those components are compiler/runtime adapter state, not parallel public control properties.
Client code keeps its existing brush-valued properties (`Background`, `Foreground`,
`BorderBrush`) and the general Core brushes. `DrawingLayoutBrush` is an optional
specialized paint for placement/area options, not a replacement base type.
Its immutable `DrawingBrushOptions` is shared with the CSS adapter; MXAML accepts
either direct option attributes or a nested `.Options` object, but not both.
The native option default origin is border-box; CSS explicitly retains padding-box.
MXAML supports the same Brush object under each brush-valued property;
relative layout expressions remain on Width/Height/Margin/Padding/CornerRadius. No CSS sheet
or runtime parser is required for those client declarations.

Background position/size lists support standard CSS keyframes and transitions
(including `all` and `background`). Lists repeat to their least common multiple;
incompatible auto/keyword size pairs make the entire property discrete in keyframes
and are not started by ordinary transitions. Relative coefficients remain live.
Authored lists keep their 16-item limit, computed lists have a 240-item budget;
an over-budget interrupted pair uses the same incompatible-value rules.

The tool compiles `.mxcss` styles and `.mxaml` styles or object trees into static C#
factories. CSS and XAML styles emit the same existing `DrawingStyleSheet` IR. All
frontends use built-in standard metadata plus optional explicit type/property extensions; the application does not parse CSS/XAML
or scan assemblies at runtime. `urn:mxui:drawing-theme` also generates an immutable
`DrawingControlTheme` factory with direct Setter and Style children. Its optional
`TemplateFactory` and `BasedOnFactory` attributes name fully qualified static
factory methods.

`urn:mxui:drawing-resources` accepts a standalone `<ResourceDictionary>` with
keyed drawing Brush/Color and scalar resources, registered `FactoryResource`
entries, and nested `<ThemeDictionary Variant="light">` or `Variant="dark"` entries. It generates
a `DrawingResourceDictionary Create()` factory; it does not parse XML at runtime.
The variant name is case-sensitive and should match the application's
`DrawingThemeVariants` values. `DrawControls.Styles/AntDesignResources.mxaml` is
the default-theme example.

Framework property transitions use `Transitions` with `DoubleTransition`, `BrushTransition`,
`IntegerTransition`, `ThicknessTransition`, `CornerRadiusTransition`, or the Mxui-specific
`DrawingTransformTransition`. Element property objects and Style/ControlTheme Setter
values compile to direct property fields. Duration/Delay use TimeSpan; supported easing
names include LinearEasing and QuadraticEaseIn/Out/InOut. Keyed collections work in resources;
CSS can reference them with `transitions: resource(SharedMotion)`.
Drawing pages and ordinary drawing elements can declare local `.Styles`, without CSS.

Styles can also declare bounded keyframe animations. CSS uses, for example,
`animation-opacity: keyframes(100ms, 0%=1, 50%=0.5, 100%=1);` inside a rule.
XAML Style uses `<Animation Property="opacity" Duration="100ms">` with ordered
`<Keyframe Position="0%" Value="1" />` children. Optional delay, finite repeat,
reverse, and easing parameters are supported; registered Double/Opacity, Color,
and Transform properties generate the same strongly typed style IR. This is not
browser `@keyframes` syntax.

Standard CSS motion declarations are also compiled to static typed IR: `@keyframes`,
`animation` and its eight longhands, plus `transition`, `transition-property`,
`transition-duration`, `transition-delay`, `transition-timing-function`, and `transition-behavior`.
Longhands cascade independently; shorthands reset their constituent longhands in source order.
CSS names, pause/resume, zero/fractional iteration counts, negative delays, implicit endpoints,
duplicate cues/names and animation lists retain CSS playback semantics.
CSS easing keywords use their standard Bézier curves; `steps` supports all jump positions.
Existing C# timelines and compact `animation-opacity: keyframes(...)` retain their API conventions.
For example:

```css
DrawingBorder.card {
    transition: opacity 250ms ease, box-shadow 350ms ease;
    box-shadow: 0 2px 4px #00000040;
}
DrawingBorder.card:pointerover { box-shadow: 0 10px 20px 4px #1677ff60; }
@keyframes pulse { from { opacity: .35; } to { opacity: 1; } }
DrawingBorder.pulse { animation: pulse 2s ease-in-out infinite alternate both; }
DrawingBorder.pulse:pointerover { animation-play-state: paused; }
```

Scheduling, policy gates and unload cleanup belong to the framework. Applications do not
start timers or dispose playback for these declarations. Proven simple finite CSS opacity
animations keep the existing opt-in native dispatch; richer programs use the shared scene clock
when the selected animation policy permits it. `IndependentRequired` retains its explicit rejection
semantics instead of silently acquiring shared playback for contextual origin tracks.
This is a drawing CSS adapter, not a complete browser engine.

CSS `translate`/`translateX`/`translateY` and `box-shadow` also accept `em`, `rem`
and affine `calc()` length expressions. Translation percentages use the element's own
width/height; shadows reject percentages. The compiler emits immutable typed coefficients,
not CSS strings to parse at runtime. `@keyframes` and `transition` retain these expressions
while interpolating, including scalar sizes, Thickness and elliptical CornerRadius.
Current fonts and reference boxes are resolved at the existing animation phase; animated
font size is published before em consumers in that frame. Local values/bindings keep their
priority, and normal style withdrawal/unload removes subscriptions and animation providers.

`background-position`, `background-size` and `background-repeat` now cascade independently,
including layer-list cycling and shorthand resets. Positioned gradient tiles resolve their own
geometry, and decoded image resources retain intrinsic ratios. `transform-origin` accepts
font-relative/calc/percentage coordinates and participates in CSS transitions and keyframes.
These remain build-time typed declarations; application code does not parse CSS or manage playback.
Size math also accepts `min()` / `max()` / `clamp()`, `var()` inside calculations, and
scene-relative `vw` / `vh`. Background position axes cascade and animate independently.
Color keyframes resolve `currentColor`, variables and resources at their existing timeline
phase. `transition-behavior: allow-discrete` opts incompatible values into a midpoint switch;
the default `normal` remains immediate. These additions use typed build-time IR, retaining
local/binding priority, automatic context invalidation and the ordinary C# / MXAML APIs.

Object-tree and template Resources may contain a registered, non-drawing shared
factory resource. Add a `resourceFactories` symbol with `type` and fully qualified
static `factory`, then use `<FactoryResource x:Key="{x:Type DrawingButton}"
Factory="Alias" />` in the drawing XML namespace. String keys are also accepted.
The generated call is type-checked by C#; the value is borrowed, never disposed by
the generated tree. Entries are removed on generated-node or template withdrawal.

The XAML frontends accept `{x:Null}` on explicitly nullable properties and
single drawing-object slots. Set `"nullable": true` in the symbols JSON for
`properties`, `attachedProperties` or `objectProperties`. For a Content-mode
object with `contentProperty`, use `"contentNullable": true`. Flags default to
false. Binding sources use `"nullable": true` for nullable TwoWay/OneWayToSource
write accessors. Converter parameters use `parameterKind` and
`"parameterNullable": true`.

In addition to scalar kinds, `DrawingCssCompiler.IsNullableKind` accepts
FontWeight, FontStyle, Color, Thickness, CornerRadius, GridLength, Transform,
RelativePoint, Point, Size, Brush, ImageSource, DataTemplate, ItemsPanelTemplate,
Object, Transitions, Command, TransformSource and CacheMode. Transform maps to
the DrawingTransform value type. FontFamily and Effects remain unsupported for
nullable declarations. The scalar binding and converter rules are unchanged.
These declarations
must match the actual runtime properties and converter signatures. An
explicit null retains the assignment's Local, Template, or Style priority; clearing
or withdrawing that assignment reveals the next value. On string scalar values,
the XAML `{}` escape prefix
turns the remainder into literal text: `{}{Binding Caption}` displays
`{Binding Caption}`. The same literal rules apply to XAML style setters, object
factories, template visuals, owned objects, blueprint clones, and Binding option
values. They do not add null items to object collections or change CSS syntax.

Built-in string nullability follows the runtime owner: DrawingTextBlock.Text is
nullable, DrawingTextBox.Text is not (use an empty string to clear the editor).
Button.Content, TextBox.Placeholder, Button/TextBox.AutomationName and
ImageView.AlternativeText accept null. For same-name scalar properties, an optional
`ownerNullable` Boolean map overrides `nullable` per registered `owners` entry;
unlisted owners retain the property-level default. Exported indexes normalize and
merge this metadata, rejecting conflicting declarations for the same owner.

Built-in Brush properties and DrawingImageView.Source accept `{x:Null}` and CSS
`null`, including owner-aware foreground and legacy brush aliases. Null keeps its
value contribution; transparent remains a Brush; clearing/withdrawal removes the
contribution. FontFamily, Effects and
RenderTransform keep their existing non-null contracts.

`{x:Static Values.Caption}` reads an explicitly registered static field or property
without reflection. Register its alias under `staticMembers` in the symbols JSON,
for example `"Values.Caption": { "type": "global::App.Values", "member": "Caption",
"kind": "String" }`. Only String, Double, and Boolean scalar targets are supported;
the registered kind must match the target. It works in XAML setters, object and
template properties, primitive resources, scalar collections, blueprint clones,
and Binding fallback/null/converter-parameter options. Static values are evaluated
when the generated assignment runs (style creation, object factory creation, or
template instance initialization); they do not subscribe to later
member changes. Template scalar resources capture a static value once per template
instance, so blueprint `{StaticResource}` clones use that captured value. Unknown or
incompatible aliases fail at build time; C# compilation verifies the referenced
member's existence, static accessibility, and actual type. CSS syntax is unchanged.

The first control-template slice uses `urn:mxui:drawing-template` and generates a
static `DrawingControlTemplate` factory:

```xml
<ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 TargetType="DrawingContentControl">
  <d:DrawingPanel x:Name="templateRoot">
    <d:DrawingButton x:Name="part" content="Save" width="{TemplateBinding width}" />
    <d:DrawingContentPresenter />
  </d:DrawingPanel>
</ControlTemplate>
```

`TargetType` and every node/property must be in the explicit object/property symbol
tables. The template has exactly one root; child nodes require a `Children` content
mode. Literal scalar attributes and scalar `Element.property` property elements
become `DrawingTemplateContext.Set` (Template priority); `{TemplateBinding property}`
becomes `DrawingTemplateContext.Bind`. `Converter` and `ConverterParameter` use the
same generated conversion contract as Binding, including `{StaticResource ...}`
converter instances. OneWay is the default; explicit TwoWay is a Mxui extension
and requires reverse conversion. Only committed local input is written back:
styles and animations never update the owner. After an accepted input write,
the temporary local slot is cleared so later owner changes remain visible.
Explicitly registered attached properties
are accepted as attributes or scalar `Owner.Property` elements on allowed targets.
Scalar `{Binding Path}` uses the same explicit `bindingSources` symbols and typed
accessors as object-tree XAML, but contributes through `DrawingTemplateContext` at
Template priority. Its source subscriptions and contribution are removed when the
template instance is replaced; local values remain stronger.
`x:Name` is registered per template instance, and at most one
`DrawingContentPresenter` may appear on a `Content`-mode target. Each application
creates fresh nodes; the generated factory checks the target type. The runtime
performs template replacement and lease cleanup. `<Element.Resources>` accepts
keyed `x:String`, `x:Double`, and `x:Boolean` values. Scalar `{StaticResource key}`
looks up resources only within the generated template tree and contributes at
Template priority; an inner declaration shadows an outer one. Template instance
resources are removed on replacement. Scalar `{DynamicResource key}` contributes at
Template priority, also accepts runtime ancestor resources, and follows dictionary
changes and reparenting; a key declared in the template is type-checked at build
time. A registered drawing object may also be
declared with `x:Key` and consumed once by an explicit `<Element.Content>` property
element through `{StaticResource key}`; an inline object is accepted in the same
position. The template context owns these generated objects, withdraws Content
before disposing them, and leaves unrelated borrowed content untouched. An owned
object may have nested children when its symbol declares `Children` content, or
one implicit/explicit nested object when it declares `Content` and a property
field. Every
generated descendant is registered before attachment and disposed in reverse order
on replacement or initialization failure. Owned objects accept literal scalar
attributes and `<Element.property>` elements, single Content, registered collection
and object-property elements;
nested Resources declarations and Binding on ordinary owned objects are not supported;
unsupported syntax fails during compilation.
In a template Resources section, an object with `x:Shared="False"` is instead a
compile-time blueprint. Each object-valued `{StaticResource key}` use in Content,
an object property, or an object collection constructs and registers a fresh
template-owned object subtree. No object instance is added to the runtime
`Resources` dictionary for that key. A blueprint's scalar attributes and
`<Element.property>value</Element.property>` elements, including those on nested
inline drawing objects, share the same literal and markup rules. They may use
`{StaticResource key}` when the
key names a compatible string, double, or boolean resource already visible at
the blueprint's declaration. The compiler embeds that scalar value in each
clone; later declarations and resources shadowing the key at a use site do not
change it. Blueprint scalar values may instead use `{DynamicResource key}`:
each clone installs its own local-priority binding before attachment, then
resolves against its runtime scope and tracks resource changes or reparenting.
A key not declared at compile time may be supplied by an ancestor later; a
declared key must have a compatible scalar kind. Template withdrawal disposes
the cloned nodes and their bindings. A blueprint scalar value may also use
`{Binding Path}` when `Path` is a registered strong-typed binding source. Each
clone installs its own local-priority DataContext binding before attachment and
then inherits its actual host's DataContext. `FallbackValue` and
`TargetNullValue` accept typed literals, declaration-scope scalar
`{StaticResource key}` values, or runtime-scoped `{DynamicResource key}` values.
Static options are embedded before attachment; dynamic options resolve and track
the clone's actual scope after attachment. A registered typed `Converter` and
its optional typed `ConverterParameter` also work in blueprints. Parameter literals
and declaration-scope scalar `{StaticResource key}` values are embedded in each
clone; `{DynamicResource key}` follows each clone's actual runtime scope and
re-runs conversion when the resource changes. The generated path uses no reflection.
Object-valued Content, object properties, and object collections
inside a blueprint may likewise reference a previously declared
`x:Shared="False"` blueprint. Each reference recursively constructs a fresh,
template-owned subtree using the referenced blueprint's declaration scope.
`x:Name` on a blueprint or its inline descendants is registered in a separate
name scope for each clone. Names must be unique within that clone, but may repeat
in other clones or the enclosing template scope. A recursively referenced
blueprint starts its own nested name scope; disposing the clone removes its
registrations. Template-level `FindName` does not search clone-local names.
`{Binding content, ElementName=source}` can bind a registered scalar drawing
property to an `x:Name` in the same generated object tree, template visual tree,
or blueprint clone, including a forward-declared name. A nested source path such
as `{Binding Content.Width, ElementName=source}` requires an explicit
`bindingSources` entry with `kind` and a `segments` array; its first `type` must
exactly match the named drawing object's registered `type`. Each segment's
`property` must match the corresponding path component. Generated accessors
track intermediate replacement and leaf notifications without member reflection.
`FallbackValue`, `TargetNullValue`, registered `Converter`, and typed
`ConverterParameter` share the DataContext binding rules, including static and
dynamic scalar resources. Object-tree bindings use local priority; template
visual bindings use template priority; blueprint bindings use local priority
within each clone. Static blueprint options use the declaration scope, while
dynamic options follow the clone's runtime resource scope. `ElementName` cannot
cross into an enclosing template or a recursively referenced blueprint's name
scope. `RelativeSource=Self` and `RelativeSource=Ancestor,
AncestorType=DrawingPanel, AncestorLevel=2` use the same typed source rules;
`AncestorLevel` defaults to 1 and `AncestorType` names a registered drawing
object symbol. `RelativeSource=TemplatedParent` is available in template visuals
and blueprint clones, including descendants of the template root. It is rejected
in ordinary object trees, where the template target type is unknown. A Binding
cannot combine `ElementName` with `RelativeSource`. The standard nested form
`RelativeSource={RelativeSource FindAncestor, AncestorType={x:Type d:DrawingPanel}, AncestorLevel=2, Tree=Visual}`
is supported. FindAncestor defaults to the visual tree; Tree=Logical is explicit.
The older flat `RelativeSource=Ancestor` syntax retains logical-tree behavior.
Implicit reflection fallback remains unsupported.

Public parameterless implementations of the common
`MicroSugar.Mxui.Data.IValueConverter` interface can be declared as resources,
for example `<data:InverseBooleanConverter x:Key="inverse" />` with
`xmlns:data="using:MicroSugar.Mxui.Data"`, then consumed with
`Converter={StaticResource inverse}`. Discovery emits a typed constructor and
direct interface calls, never Activator/member reflection. Native and drawing
bindings share this interface. Literal parameters follow the ordinary XAML
string convention; StaticResource parameters preserve the resource object's type,
and DynamicResource parameters re-evaluate when the scoped value changes.
Converter calls use InvariantCulture, consistent with generated drawing bindings.
Converters own their ConvertBack contract; a one-way implementation may reject
reverse conversion. Resource property initializers, DynamicResource converter
replacement, and arbitrary CLR resource graphs are not implied by this support.
Reusable object blueprints may use resource converters. Static converter objects,
parameters and fallback values are captured in the declaration scope, shared by
its clones, and validated against the generated expected type. Dynamic parameters
continue to resolve in each clone's current drawing scope. Forward drawing-object
references and arbitrary CLR object graphs are not enabled by this capture.

Resource keys use one build-time grammar across attributes, template values,
Style setters, binding options, grid definitions and nested markup parameters:
strings, `{x:Type d:DrawingButton}` and `{x:Static app:Palette.CaptionKey}` emit
direct values. Type-key discovery does not register arbitrary types as controls.
Static lookups retain the captured value; dynamic references retain subscriptions.
The drawing scope must be established before a static lookup. This does not yet
provide deferred lookup across a page that has not been attached to its host.

### Data templates, implicit scopes and items-panel templates

Standard `DataTemplate` and `ItemsPanelTemplate` declarations are compiled to
static, delegate-backed factories, not parsed at runtime. They may be standalone
assets, keyed resources, inline control property values, or inline Style/ControlTheme
Setter values (with optional `Setter.Value`). `DataTemplate.Content` is accepted
as a wrapper for the single drawing root. `DataType`/`x:DataType` provides Roslyn's
typed binding context; prefixed types and `x:Type` work without symbol files.

```xml
<DrawingItemsControl ItemTemplate="{StaticResource CaptionTemplate}">
  <DrawingItemsControl.ItemsPanel>
    <ItemsPanelTemplate>
      <DrawingStack Orientation="Horizontal" Spacing="8" />
    </ItemsPanelTemplate>
  </DrawingItemsControl.ItemsPanel>
</DrawingItemsControl>
```

Each invocation constructs fresh elements and a private generated name scope,
and sets DataContext before initializing bindings. A shared template resource is
not a shared visual instance. Its resource dictionary is borrowed; root-local
resources remain stronger. Inline and keyed templates declared on an element
borrow its declaration dictionaries and ancestors when invoked. A consuming
element's same-named resource does not override a declaration's StaticResource.
Static values remain snapshots; dynamic references observe borrowed dictionary
updates and declaration reparenting. Disposing the generated tree releases only
the aggregate dictionary/subscriptions, not borrowed dictionaries or values.

`Application.DataTemplates`, native container `.DataTemplates`, and drawing
element `.DataTemplates` accept ordered, unkeyed DataTemplate declarations.
Explicit typed `ItemTemplate`/`ContentTemplate` wins when `Match` accepts the data;
legacy untyped factories remain unconditional. Otherwise selection uses the
nearest logical drawing host (template parts bridge through TemplatedParent),
then the scene's nearest native page scopes, then its assigned application.
The first matching declaration wins; there is no most-specific-type sorting.
Interface and base-class DataType declarations accept derived implementations.
Collection updates and reparenting refresh presenters and realized items; no
match uses the existing text fallback, and null presenter content stays empty.

```xml
<DrawingStack.DataTemplates>
  <DataTemplate DataType="sample:FeaturedCaption">
    <DrawingTextBlock Text="{Binding Text}" />
  </DataTemplate>
  <DataTemplate DataType="sample:ICaption">
    <DrawingTextBlock Text="{Binding Text}" />
  </DataTemplate>
</DrawingStack.DataTemplates>
```

Native `View` does not implement `IDrawingDataTemplateHost`; its DataTemplates
property forwards declarations to DrawingStyleScope, which is bridged into the
DrawingScene. Native controls do not gain drawing appearance/templates or drawing
parents. Application and drawing elements are actual template scope hosts.
All declarations still generate direct static factories; custom CLR resource
graphs, DataTemplateInclude and complete forward/deferred resource semantics
are not opened by this feature.

An items-panel factory must return a fresh, detached, empty container using a
`DrawingElementCollection`. `DrawingItemsControl` owns the generated panel and
keeps item containers as its logical children; panel switching moves existing
visual containers without recreating their content. Observable collection moves
retain logical order. `DrawingListBox.ItemsPanel` supports the same resource,
inline and Style/ControlTheme Setter factory syntax. Ant Design's default ListBox
declares a DrawingVirtualizingStackPanel in XAML rather than hard-coding its panel.

`IDrawingVirtualizingPanel` supplies total vertical extent, a bounded contiguous
source-index range and content-space item bounds from DrawingItemsLayoutContext.
The items owner retains generation, logical ownership, measurement/arrangement
and recycling. DrawingVirtualizingStackPanel uses fixed, indexed or sparse extents;
Spacing participates in visibility, scrolling and ScrollIntoView. LayoutChanged
refreshes the geometry and subscriptions detach when the panel is replaced.
Ordinary panels realize all items and measure real content instead of applying
the virtual row-height estimate; this can be expensive for large sources.
Plain DrawingItemsControl does not provide a virtual viewport and rejects a
virtualizing panel explicitly. Geometry is currently vertical and contiguous;
horizontal scrolling, disjoint realization and automatic variable-height
estimation are not implied.

Roslyn also discovers the typed paths/converters of named and relative drawing
bindings. Style Setter sources support Self, TemplatedParent, ElementName and
typed ancestors, including intermediate paths, at their original style priority.
Names must be declared in the current page or the style owner's single inline
template, never an unrelated or enclosing template. An included Styles file
cannot assume arbitrary names belonging to its future consumers. Style bindings
remain OneWay/OneTime. Include compilation retains discovery's scoped aliases and
original diagnostics instead of reopening an unnormalized binding expression.
Ordinary shared object resources, forward references, and other markup inside a
blueprint remain unsupported. A blueprint may also contain
`{BorrowedObject key}` in Content, object properties, or object collections. Its
strongly typed provider runs once for each clone, not once for the whole template
application. The returned object stays caller-owned; the provider must return a
separate attachable object for each clone when the blueprint is used repeatedly.
Omitting `x:Shared` (or specifying `True`) creates one stable object in the
runtime resource dictionary. Runtime lookups may return that same object
repeatedly, but generated markup may attach it only once because a drawing
element cannot have multiple parents. Use `False` when each attachment needs
its own instance; invalid values and a second attachment fail at compilation.
Each recursively constructed node is registered before
attachment, so a failed initializer releases completed and partial clones
without taking ownership of borrowed descendants.
For a `Children`-mode drawing object, `<Element.Children>` may wrap its drawing
children instead of implicit child markup. The two forms cannot be mixed or
duplicated. Both use the same `Children.Add` path: removing a child from a
collection only detaches it, while template-generated object values remain
owned by the template context until withdrawal. Visual nodes already in the
factory-returned tree remain template-owned even if later moved out of
`Children`. Nodes added during initialization must call
`context.OwnGeneratedElement(node)` while detached to transfer ownership;
unregistered additions are borrowed and detached without disposal. Registered
collections accept scalar entries or explicitly mapped drawing-object entries.
Generated object items belong to the generated root or template instance,
including their initial subtrees; items added later by application code remain
borrowed. Removing or moving a generated item does not transfer its ownership.

The caller supplies fully qualified C# names for each drawing type and static
property field. For example, map `DrawingButton` to
`global::MicroSugar.Mxui.DrawControls.DrawingButton`, and `content` to
`global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty` with kind
`String`. Unknown symbols fail at build time.

Selectors support comma-separated lists, a registered type (or `*`), `#id`,
`.class`, `:state`, `:template`, whitespace descendants, and `>` direct children.
Each list arm has its own specificity. A state emits `StyleTrigger` priority;
`:template` matches an instantiated template descendant but is not a state.
Matching follows `StyleParent`, including template-root `TemplatedParent` fallback,
and stays within the attached scope. CSS setters accept quoted strings, booleans,
finite numbers, fixed units and constant `calc()`, plus registered `Color`/`Brush`
properties with CSS hex, all CSS named colors, modern/legacy `rgb()` and `hsl()`,
`hwb()`, `lab()`/`lch()`, `oklab()`/`oklch()` and predefined `color()` spaces.
These become sRGB8 constants; wide-gamut input uses Local MINDE gamut mapping.
`currentColor` in setters/custom properties remains a per-target value stream.
CSS alpha-last hex and existing XAML alpha-first hex stay distinct.
A leading `:root` block supplies
defaults; rules may declare `--name` values or whole-value `var()` and
`resource(key)` references. Variables cascade across sheets and inherit computed
values along `StyleParent`; `:root` references remain dynamic so local and
cross-sheet overrides are visible. A color variable consumed by a Brush property
becomes a `SolidColorBrush`. Resource-valued variables resolve at their declaring
node, while a `var()` resource fallback resolves at the consumer. Missing values
withdraw contributions, invalid types throw, and detaching releases subscriptions.
CSS comments, quoted punctuation and nested fallback parentheses preserve source
locations; invalid values, selectors and expressions report build-time diagnostics.
XAML Style `{DynamicResource key}` shares the style-resource IR. Context-dependent
units, runtime expressions and custom conversions are deliberately unsupported.
See `docs/drawing-css-design.md` for exact grammar, conversion constants and
non-goals.
The same registered `Color`/`Brush` properties accept direct color literals in
XAML Style setters and emit the same Style IR; XAML resource declarations and
Binding paths remain limited to their documented scalar kinds.

The style XAML namespace accepts a style sheet:

```xml
<StyleSheet xmlns="urn:mxui:drawing-style">
  <Style Selector="DrawingButton.primary:pressed">
    <Setter Property="content" Value="Pressed" />
  </Style>
</StyleSheet>
```

Only `StyleSheet`, `Style`, and `Setter` in that namespace are recognized. Attributes
and elements outside this schema are rejected; DTDs are prohibited. XAML string
values are raw XML attribute text, whereas CSS string values must be quoted. This
schema is an intentionally small build-time input format.

The object-tree XAML namespace accepts registered elements, registered local-value
attributes, and nested drawing children:

```xml
<DrawingPanel xmlns="urn:mxui:drawing"
              xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              width="200" x:Name="root">
  <DrawingPanel.Resources>
    <x:Include Source="Includes/SharedResources.mxaml" />
  </DrawingPanel.Resources>
  <DrawingButton width="{StaticResource buttonWidth}" Smoke.Tag="7" x:Name="action">
    <DrawingButton.content>Go</DrawingButton.content>
  </DrawingButton>
  <DrawingContentControl>
    <DrawingContentControl.Content>
      <DrawingButton content="Nested" />
    </DrawingContentControl.Content>
  </DrawingContentControl>
  <DrawingContentControl>
    <DrawingContentControl.Content>{StaticResource resourceButton}</DrawingContentControl.Content>
  </DrawingContentControl>
</DrawingPanel>
```

`Includes/SharedResources.mxaml` may contain one element or a fragment:

```xml
<x:Fragment xmlns="urn:mxui:drawing"
            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <x:Double x:Key="buttonWidth">31</x:Double>
  <DrawingButton x:Key="resourceButton" content="From resource" />
</x:Fragment>
```

`x:Include` is expanded only at build time, in object trees or style sheets. Its
`Source` must be a relative `.mxaml` file inside the main source file's directory
tree; nested includes are allowed, cycles and escaping paths are errors. The
repository-local MSBuild target conservatively tracks all `.mxaml` files under the
project directory as incremental inputs. Projects linking sources from outside that
directory must add those include files as `DrawingStyleIncludeInput` items explicitly.

Each object symbol explicitly declares its CLR type, allowed property names, and
content mode: `None`, `Children` (collection), or `Content` (one drawing child).
The generated factory directly calls constructors, `SetValue`, `Children.Add`, or
`Content =`; it does not discover members at runtime. `Content` here means an
`IDrawingElement` child, not a string attribute such as `DrawingButton.content`.
It registers each constructed drawing element immediately. If construction,
attachment, assignment, or deferred initialization fails, the factory disposes
registered elements in reverse creation order; disposal failures are aggregated
with the original error. It does not dispose runtime children that a generated
container merely borrowed.
Scalar property elements (`Element.property`) and attached property attributes or
elements (`Owner.Property`) use the same local `SetValue` path. Attached properties
must have an explicit symbol and target-element allowlist; the referenced field must
be a writable `CreateAttached` property valid for that target. An ordinary property
cannot be assigned twice across attribute and element forms. Property-element text
is trimmed. `<Element.Resources>` accepts keyed `x:String`, `x:Double`, and
`x:Boolean` values. `{StaticResource key}` works in ordinary and attached scalar
properties. Keys are resolved at build time against resources declared in this
generated tree; the generated lookup runs after parent/child links are established,
so inner dictionaries shadow outer ones. The value kind must match the target
property kind. Scalar `{DynamicResource key}` may also resolve a resource supplied
later by a runtime ancestor; generated bindings subscribe to resource changes and
re-resolve after reparenting. A key declared in the generated tree is checked for
value-kind compatibility at build time. Object-tree scalar `{Binding Property}` or
`{Binding Profile.Caption}` requires an explicit `bindingSources` entry. The
equivalent named form is `{Binding Path=Profile.Caption}`; `Path=` can appear
before or after other Binding options, including `ElementName` and
`RelativeSource`. A path must be present exactly once, either positional or
named, and each dot-separated segment must be a valid identifier. Missing,
empty, duplicate, mixed positional/named, or malformed paths fail at the
source property position. A single step uses `type`, `property`, and `kind`;
a multi-step path uses `segments` (each
with `type` and `property`) plus final `kind`. Generated code directly reads each
CLR member and statically checks intermediate and final value types. The OneWay
binding tracks inherited `DataContext`, intermediate replacement, and
`INotifyPropertyChanged` without member reflection. Literal options may be written
as `{Binding Profile.Caption, FallbackValue=Missing, TargetNullValue=Empty}`:
FallbackValue applies to an unresolved path, while TargetNullValue applies to a
resolved null leaf. Options are compiled using the target scalar kind. Conversion
via `{Binding Profile.Caption, Converter=TextLength}` is supported when
`bindingConverters` registers a static method's type/name and source/target kinds.
For a two-argument method, add `parameterKind` (`String`, `Double`, or `Boolean`)
to that converter's manifest entry and write
`{Binding Profile.Caption, Converter=TextLength, ConverterParameter=2}`.
The parameter is a literal of the declared kind or a scalar resource reference:
`ConverterParameter={StaticResource offset}` resolves once at binding setup,
while `ConverterParameter={DynamicResource offset}` re-runs conversion as the
resource or scope changes. If the dynamic parameter is missing, the binding
withdraws its contribution until the resource appears. Declared resource kinds
and parameter presence are checked by the XAML compiler; wrong runtime types
throw. Duplicate or unexpected parameters are rejected. The generated C#
call checks the method signature during project compilation. The generated call
is statically typed; unresolved paths bypass conversion, and
TargetNullValue applies after conversion. Option values containing commas can
be enclosed in single or double quotes, for example
`FallbackValue='Missing, item'`; backslash can escape a quote or backslash
inside a quoted value. `FallbackValue={StaticResource missing}` and
`TargetNullValue={StaticResource empty}` resolve registered scalar resources
once when the generated tree is linked. An undeclared or wrong-kind key fails
at compile time; a missing or wrong-type resource at runtime throws during
binding setup. Resource changes after setup do not update these static options.
`FallbackValue={DynamicResource missing}` and
`TargetNullValue={DynamicResource empty}` instead follow resource updates and
scope changes; a missing resource withdraws that binding contribution, while a
wrong runtime scalar type throws. Declared keys are checked against the target
kind at compile time, and subscriptions are released with the binding or
template. `Mode=OneWay` may be specified explicitly; omitted mode is OneWay.
`Source={StaticResource vm}` or `Source={DynamicResource vm}` selects a borrowed
object from the drawing resource scope instead of DataContext; its type is
checked against the first registered `bindingSources` path segment at runtime.
Static Source captures the first available object, even if it arrives after
attachment. Dynamic Source follows scope, replacement and reparenting. Missing
sources use FallbackValue or withdraw the contribution; wrong runtime types
throw. Source cannot be combined with ElementName or RelativeSource, and the
binding never owns or disposes the resource object.
`Mode=TwoWay` generates a statically typed setter for the final CLR path member
or the registered drawing source property. Target edits write to the currently
resolved source after the target setter completes; source notifications still
refresh the target, without a writeback loop. A disconnected path does not
write. Template targets retain their normal local-over-template priority, so
clearing a local edit reveals the updated template contribution. The source
member must be writable and type-compatible (checked by generated C# build).
`Mode=OneWayToSource` reserves the target's current value, writes it on source
attachment/path replacement and subsequent target edits, and never reads or
subscribes to the source leaf. It does not install a template value.
Both source-writing modes accept a Converter only when its manifest entry also
declares `convertBack` (a static reverse method on the same registered type).
For example, a `String` to `Double` converter's reverse method accepts the
`Double` target value and returns the `String` source value; a declared
`parameterKind` is passed to both directions. Generated C# verifies signatures.
A missing dynamic ConverterParameter skips writeback until it resolves.
`StringFormat` remains unsupported for source-writing modes because it has no
reverse formatting contract. `Mode=OneTime` may show FallbackValue while its
source path is unresolved, but keeps observing until the first fully resolved
and evaluable path (including required dynamic options), then freezes that value
and releases subscriptions. This also covers
object factories and non-shared template clones attached after creation.
Other nonliteral option values are not supported. For a String target, `StringFormat='Item: {0}'`
formats the final fallback, null-substituted, or converted value using the
invariant culture. Quote the format if it contains a comma. The format is a
literal, is validated against one argument at compile time, and is not a
resource expression; duplicate formats or a non-String target are rejected.
XAML validation failures report the source file and original line/column.
Property failures include the element, property and value; resource entries and
element/template structure failures identify the failing node. For nested
`x:Include`, these diagnostics point to the included file rather than to the
expanded document. Invalid Include directives point to the directive; malformed
included XML points to the included file. Style XAML selectors and setters use
the same original-file location behavior.
Compiler diagnostics start with a stable code: `MXUI1001` syntax, `MXUI1002`
selector, `MXUI1003` property/value, `MXUI1004` resource, `MXUI1005` binding,
`MXUI1006` include, `MXUI1007` template structure, or `MXUI1099` command-line
configuration. CSS errors also report source path (when supplied), line,
column, and offset. XAML errors retain the original file and line/column,
including through nested includes.
The executable emits failures in MSBuild's clickable form,
`path(line,column): error MXUI1003: message`. Configuration errors without a
source location use `error MXUI1099: message`. A successful invocation writes
the generated file and emits no diagnostic.
The repository tests also import `Build/Mxui.Drawing.Style.targets` into a
minimal MSBuild project to verify error propagation, unchanged-input skipping,
and regeneration when symbol or project XAML inputs change.
Unknown markup extensions and free text control content are rejected. Public custom
MarkupExtension types are supported through the optional Mxui.Markups library (see below). Drawing
Styles/Resources scopes and mixed page initialization are supported by the current
frontends; Native views do not become Drawing-styleable controls.
One object-valued exception is supported:
`<Element.Content>` on a `Content`-mode object may contain one inline drawing object or a
`{StaticResource key}` reference to a registered drawing object. A keyed object
resource is owned by the generated root, may be consumed only once within generated
XAML, and is removed and disposed when that root is disposed. Content controls borrow
the instance; ordinary inline children retain their existing borrowed lifetime.
Other object-valued properties and reusable object-resource templates are not yet
supported.
`x:Name` accepts unique ASCII C#-style identifiers. Generated code creates one
`DrawingNameScope` on the root, registers named nodes after constructing the tree,
and unregisters them when the root is disposed. Borrowed child nodes remain alive.
Other `x:` directives are rejected.

The executable accepts five positional arguments. `.mxcss` selects CSS; `.mxaml`
selects the style or object-tree frontend by root XML namespace:

```text
drawing-style-compiler input.mxcss|input.mxaml symbols.json output.g.cs Namespace FactoryClass
```

`symbols.json` has `types` (style name to fully qualified CLR type), `properties`
(style name to `{ "field": "fully.qualified.StaticPropertyField", "kind": "String|Double|Boolean" }`),
and optional `objects` (element name to `{ "type": "fully.qualified.ClrType", "content": "None|Children|Content", "properties": ["allowedName"] }`).
An object may declare `"collections": { "StyleClasses": { "member": "StyleClasses", "kind": "String" } }`.
`<Element.StyleClasses>` then accepts only matching `x:String` entries and generates
direct `element.StyleClasses.Add(value)` calls. `Double` and `Boolean` collections
use `x:Double` and `x:Boolean` respectively. Entries are local to the generated
instance; collection members must expose a compatible `Add` method, checked by
the generated C# build. Duplicate sections, attributes, mixed text, and wrong
entry kinds are rejected at XAML compilation.
Use `"kind": "Object"` for drawing-object entries. For example,
`"Decorations": { "member": "Children", "kind": "Object" }` maps
`<Host.Decorations><DrawingButton /></Host.Decorations>` to a typed
`host.Children.Add(button)` call. The root records these generated items and
their initial descendants for disposal; templates register each item with the
template context before adding it. `x:Key` attributes on inline entries are
not accepted as XAML collection entries. A collection property element may
interleave inline drawing objects with `{StaticResource key}` and
`{BorrowedObject key}` expressions; multiple expressions can be separated by
whitespace. Items are attached in their XAML order. Static references require
previously declared drawing-object resources: ordinary resources may be attached
once and retain their existing owner, though runtime lookup can repeat; template `x:Shared="False"` blueprints
create a new template-owned clone for each use. Inline objects are owned by the
generated root or template instance, while borrowed items remain caller-owned. Object
tree factories record generated ownership before attaching the ordered items;
failure rolls back generated objects, detaches borrowed items they attached,
and leaves any already-attached caller item with its original owner. Invalid
collection expressions and unresolved resource items report the collection
property element's XAML location, including within nested objects.
For a single drawing-object CLR property, register
`"objectProperties": { "Items": { "member": "Items" } }` on its object symbol.
`<DrawingScrollViewer.Items><DrawingVirtualizingItemsControl /></DrawingScrollViewer.Items>`
generates a direct typed assignment. The property element accepts exactly one
inline drawing object or one `{StaticResource key}` reference; the latter uses
the same previously declared, single-use object resource rules as object
collections. Generated inline values are owned by the object-tree root or
template context; the CLR property itself may borrow them. Runtime-assigned
values remain borrowed. C# compilation checks member and value compatibility.
Object-tree factories can also borrow caller-owned objects. Register a top-level
`"borrowedObjects": { "externalItems": { "type": "global::...DrawingVirtualizingItemsControl" } }`
symbol and write `<DrawingScrollViewer.Items>{BorrowedObject externalItems}</DrawingScrollViewer.Items>`.
Only referenced symbols become strongly typed `Create(...)` parameters; the
generated factory checks for null and generates direct assignment. An object
collection property element accepts the same expression among inline and
resource items and generates `Add` in declaration order. Each borrowed key may
be used once per factory. Borrowed attachments
occur after generated-object ownership is recorded, so borrowed descendants
are never captured by that ownership snapshot. The caller retains disposal
responsibility; the target still enforces its normal parent/attachment rules.
In template XAML the same expression creates a strongly typed
`Create(Func<TargetType, BorrowedType> provide_key)` parameter. The provider
is called for each template application with that instance's owner, so a
shared template need not share its borrowed visual objects. The template
context does not own provider results; replacement or failed initialization
detaches them without disposal. The caller must keep track of and eventually
dispose those results. Providers returning an already attached object still
fail the target's normal attachment check. Template visual nodes and inline
template-owned objects also accept one `{BorrowedObject key}` in an explicit
`<Element.Content>` property element. Visual Content uses Template priority;
inline owned Content uses local assignment after the owned object is registered.
Both detach borrowed content on replacement or failed initialization. Reusable
`x:Shared="False"` blueprints request borrowed references per clone.
An object with `content: "Content"` must also declare
`"contentProperty": "fully.qualified.StaticContentPropertyField"` to support
object-valued `StaticResource` assignment.
It may also declare `"contentPropertyName": "Child"` to direct implicit child
elements and `<Host.Child>` property elements to a differently named single
content property. A nondefault name requires `contentProperty`: generated code
uses the registered field for `SetValue` or `SetStaticResource` and never
looks up a CLR member by reflection. Omitting the name preserves the existing
`Content` behavior. In templates, an implicit content child is currently
limited to one registered drawing object (optionally with `Children` or `Content` descendants);
the template instance owns every generated node and removes the contribution on
replacement. The host's registered
property remains responsible for logical attachment and borrowing semantics.
Object entries may use an expanded XML name as the key, for example
`"{urn:example:drawing}FancyButton"`. This explicitly maps
`<c:FancyButton xmlns:c="urn:example:drawing" />` to its registered CLR type;
the built-in `urn:mxui:drawing` namespace still accepts short keys such as
`"DrawingButton"`. Object-tree roots, children, leaf resources and template
visual nodes use the same lookup. Template `TargetType` can use an in-scope
prefix such as `c:FancyButton`. Property elements use their owning element's
XML namespace. `xmlns:prefix="using:Some.Clr.Namespace"` resolves only a type whose
fully-qualified CLR name matches a discovered or explicitly registered object/native type.
For a compiled control/template library, declare
`[assembly: MicroSugar.Mxui.Markup.XmlnsDefinition("urn:example:controls", "Example.Controls")]`
and list its DLL in the symbol manifest's `xmlnsAssemblies` array (paths are relative
to the manifest). The compiler reads assembly metadata at build time and expands
authorized symbols. Normal project builds also discover source/reference assembly
XmlnsDefinition attributes automatically. Explicit `xmlnsDefinitions` entries with
`xmlNamespace` and `clrNamespace` remain supported as compatibility overrides.
An unregistered namespace or type never falls back to a matching local name,
and there is no runtime CLR-namespace lookup or reflection fallback.

Mixed Window/UserControl XAML now requires an explicit native `DrawingContentView`
containing exactly one drawing `DrawingScene`. The native symbol uses content mode
`DrawingContent`; the compiler passes the scene to the view constructor. A single
scene child is arranged into the scene bounds when those bounds change. Directly
placing a `DrawingScene` in a native container is rejected.
For attached properties, add `attachedProperties` entries of the form
`"Owner.Property": { "field": "fully.qualified.StaticPropertyField", "kind": "String|Double|Boolean", "targets": ["DrawingButton"] }`.
`Source/Tests/NativeAot.Tests/GeneratedCssStyleSmoke.symbols.json` is an example.

Import `Build/Mxui.Drawing.Style.targets`; use `MxuiXaml` for `.mxaml` files and
`MxuiCss` for `.mxcss` files:

```xml
<ItemGroup>
  <MxuiCss Include="Styles/Button.mxcss">
    <Symbols>$(MSBuildThisFileDirectory)Styles/symbols.json</Symbols>
    <OutputFile>$(IntermediateOutputPath)ButtonStyles.g.cs</OutputFile>
    <Namespace>MyApp.Styles</Namespace>
    <ClassName>ButtonStyles</ClassName>
  </MxuiCss>
  <MxuiXaml Include="Styles/Pressed.mxaml">
    <Symbols>$(MSBuildThisFileDirectory)Styles/symbols.json</Symbols>
    <OutputFile>$(IntermediateOutputPath)PressedStyles.g.cs</OutputFile>
    <Namespace>MyApp.Styles</Namespace>
    <ClassName>PressedStyles</ClassName>
  </MxuiXaml>
  <MxuiXaml Include="Views/Main.mxaml">
    <Symbols>$(MSBuildThisFileDirectory)Styles/symbols.json</Symbols>
    <OutputFile>$(IntermediateOutputPath)MainView.g.cs</OutputFile>
    <Namespace>MyApp.Views</Namespace>
    <ClassName>MainView</ClassName>
    <!-- Optional for Window/UserControl/DrawingUserControl pages: -->
    <PageCss>$(MSBuildThisFileDirectory)Views/Main.mxcss</PageCss>
  </MxuiXaml>
</ItemGroup>
<Import Project="../../Build/Mxui.Drawing.Style.targets" />
```

`OutputFile`, `Namespace`, and `ClassName` are required. `Symbols` and `PageCss` are optional,
and `OutputFile` values must be unique;
configuration errors use `MXUI1099` even when generated outputs are up to date.
The target generates source before `CoreCompile` and includes it in `Compile`. Existing
Legacy `DrawingStyleSource` items and `DrawingCss` items through
`Build/Mxui.Drawing.Css.targets` remain accepted for compatibility. New
registrations should use `MxuiXaml` or `MxuiCss` according to file type.

Standard controls/properties are supplied by the build-only `BuiltInCompilerMetadata` catalog.
Symbols files extend it by table/key (whole-entry replacement); `useBuiltInSymbols: false`
opts into an isolated explicit catalog. The CLI accepts `-` or an empty symbol argument
for defaults. Same-named Foreground/Text/Padding fields resolve by object/selector/theme
owner, including TemplateBinding and source bindings. Selector lists compile per owner.
Class-only selectors need an explicit type or a legacy unambiguous alias for these fields.
Custom owner fields may be declared in a property entry's `owners` object. This is not
the compatibility metadata path. Current builds also discover source/reference
types and opted-in CLR values automatically; unsupported object graphs remain rejected.

Libraries export symbol fragments with `MxuiCompilerMetadata` to a versioned
`.mxuimetadata.json` (`MxuiCompilerMetadataIndexOutput` overrides its location).
Consumers explicitly register `MxuiCompilerMetadataIndex`; library indexes precede
local Symbols overrides. Conflicting library entries need an explicit local override;
compatible property owner maps compose. Duplicate assembly identities and unsupported
index versions fail at build time. Library indexes cannot carry useBuiltInSymbols or
xmlnsAssemblies. CLI argument eight supplies metadata index paths; `--metadata-index`
exports fragments. Old five/seven-argument invocations remain valid. Indexes are build
inputs, not runtime reflection registries.

Page XAML generates a partial class with `InitializeModule()` instead of a constructor.
Native Window/UserControl pages also accept Resources, Styles and RequestedThemeVariant.
Their scopes reach hosted DrawingScenes without styling native controls or joining control trees.
Application/native-page dictionaries, ResourceInclude and standalone ResourceDictionary assets
accept inline ControlTheme/ControlTemplate, StaticResource BasedOn and shared template references.
Merged dictionaries are constructed first; referenced resources must already exist (no forward references).
DrawingScene/DrawingUserControl and hosted scenes accept inline themes/templates as well as existing
registered FactoryResource entries. ControlTheme.Resources compiles into private, live resource dictionaries,
including BasedOn fallback; standalone theme assets preserve Create() and offer Create(resources).
Object-tree resource properties accept direct entries or one ResourceDictionary, including merged ResourceInclude
and inline dictionaries. ResourceDictionary.ThemeDictionaries supports keyed Light/Dark/Default/named dictionaries,
including themes/templates; Default supplies missing-key fallback. Generated dictionary leases roll back page
initialization failures and withdraw on owner disposal. Compile/CompilePage can take sourcePath/readSource for
file-relative includes. ResourceInclude/StyleInclude support `mxuires://Assembly/Path.mxaml`
(StyleInclude also supports `.mxcss`). Export source assets with `MxuiResource`, optionally
set `MxuiResourceIndexOutput`, and explicitly reference the resulting `.mxuiassets.json`
with `MxuiResourceIndex`. Indexes contain sources, not runtime loaders; generated factories
remain AOT-safe. Nested imports resolve inside the exporting assembly; `/` uses its asset
root. Unavailable assets, cycles and traversal fail at build time. Export writes only changed
indexes, which are tracked as compiler inputs. Indexes do not replace consumer type/factory
symbols.
The code-behind constructor calls `InitializeModule()`; a page's optional `PageCss`
is compiled into a scoped, statically generated stylesheet in the same output file.
Native pages scope it to their DrawingScene instances; DrawingUserControl scopes it
to itself. The generated page owns and disposes its stylesheet lease.

The consuming project does not reference the compiler assembly; only generated C#
and DrawControls enter the runtime/NativeAOT graph. `DrawingStyleCompilerCommand`
can be overridden with a prebuilt compiler command when the build environment cannot
restore the tool project. Multiple sources are processed independently: editing one
source regenerates only its output, while shared symbols, project XAML, or a
compiler input change regenerates affected batches. The repository target tracks
compiler sources and its project file; the packaged target tracks the compiler DLL.

The compiler project can also be packed locally with `dotnet pack`. Its package
contains a `buildTransitive` target and the build-time executable under
`tools/net10.0/any`; it has no `lib` assembly. A consuming project can reference
`MicroSugar.Mxui.Drawing.Style.Compiler` as a private build dependency and use the
same `MxuiXaml` and `MxuiCss` items without an explicit targets import:

```xml
<PackageReference Include="MicroSugar.Mxui.Drawing.Style.Compiler" Version="0.1.0-preview" PrivateAssets="all" />
```

The repository tests both direct extraction and an independent SDK consumer
that restores from a local NuGet feed, automatically imports the target, and
builds generated C#. The compiler DLL is absent from the consumer output.
CI is configured to run package contracts on Linux, Windows, and macOS and to
publish and execute the NativeAOT smoke on Windows. Hosted CI results for the
new gate are not yet verified; public-feed publishing is not configured. This preview requires a .NET 10 build host and a separately referenced
compatible DrawControls runtime; it does not include one in the package.

## Library indexes and project references

The repository's `Build/Mxui.Drawing.Style.targets` exports `MxuiResource` and
`MxuiCompilerMetadata` items and automatically collects resource/metadata indexes
through participating `ProjectReference` projects. Libraries return their actual
paths; consumers need not copy symbols or guess output directories. Explicit
`MxuiResourceIndex` / `MxuiCompilerMetadataIndex` registration remains supported.
`MxuiAutoCollectIndexes=false` disables automatic collection for a project, and
`MxuiImportIndexes=false` excludes an individual reference. Tool references with
`ReferenceOutputAssembly=false` are skipped unless explicitly enabled with
`MxuiImportIndexes=true`. Non-participating projects do not relay indexes.

Third-party authors can use source/reference type discovery and Core markup
attributes without hand-written symbols; explicit metadata remains an override.
This repository protocol
does not add NuGet library index distribution or runtime reflection.

## Typed layout declarations

Additional kinds are `Integer` (Int32), `Orientation`, `ImageStretch`,
`ImageSampling`, `TextLayoutWrapping`, `TextLayoutAlignment`, `TextLayoutTrimming`
and `TextLayoutDirection`. The builtin catalogue covers drawing StackPanel orientation,
ZIndex, image stretch/sampling/decode sizes, text layout enums and
DrawingGrid.Row/Column/RowSpan/ColumnSpan; native StackPanel uses the same Orientation.
Attached attributes accept valid `using:`/mapped namespace prefixes and work in
mixed pages and templates. CSS attached setters use grid-row, grid-column,
grid-row-span and grid-column-span.

Enums accept named members or kebab-case, not numeric casts or flags. Integer
literals reject fractions, exponents, overflow and calc. Bare CSS custom-property
numbers remain doubles for compatibility: use `integer(2)` or a typed enum function
such as `orientation(horizontal)` / `text-layout-alignment(center)` for variables.
Resources accept x:Int32 and drawing-namespace enum elements; bindings and static
converters generate typed accessors. Opted-in third-party enums use XamlValue
discovery.

DrawingTextBlock additionally exposes MaxLines (Integer?), LineHeight (Double?)
and Language (String?) without application symbols. XAML accepts literals,
`{x:Null}`, typed resources and binding fallbacks. CSS accepts `max-lines: 2`,
`line-height: 24`, and explicit `null` on nullable declarations; quoted `"null"`
remains a string. Bare null CSS variables/fallbacks are supported; standalone null
scalar resources are not.

Grid track-definition markup is now supported.
Grid and DrawingGrid share Core GridLength/RowDefinition/ColumnDefinition values.
Use `RowDefinitions="Auto,32,*"`, `ColumnDefinitions="120,2*"`, or property-element
collections with Height/Width and Min/Max attributes. Track elements accept the Core
`using:` namespace or an explicit XmlnsDefinition mapping. Templates and mixed pages
emit static constructors and collection additions, not visual children or runtime
XAML parsing. Native Grid.Row/Column/RowSpan/ColumnSpan also work on native children
and DrawingContentView; they do not introduce native CSS styling.

The GridLength metadata kind accepts Auto, non-negative pixels and positive Star
weights. Dynamic track bindings/resources and collection replacement now have
their own bounded contract.

## Third-party CLR value contracts

Core `XamlValueAttribute("library-value", "Parse")` opts public non-generic
top-level types into static value construction. The compiler validates a public
static `T Parse(string)` signature without executing it; enums emit named members.
The library validates its literal payload when the generated factory runs, not at
build time. Factories should be invariant-culture and independently AOT-safe.

Alternatively, select exactly one public constructor or static factory with Core
`[XamlConstructor]`. Its 0–16 positional parameters support string/int/double/bool
and supported enums, including nullable forms. String arguments are quoted JSON
strings; null is explicit and requires a nullable parameter. Arguments and exact
arity are validated at build time, then emitted as signature-typed static calls.
Shared Core Brush/Thickness/CornerRadius/GridLength/FontFamily/FontWeight/FontStyle/
ImageSource parameters reuse typed literal functions such as `thickness(4, 8)`,
`grid-length(2*)`, `brush(#1677ff)` and `font-family("Example Sans", system)` in
both XAML and CSS. Nested quoted font/image strings are validated and canonicalized
before C# emission. Null arguments emit signature-typed defaults without null-cast
warnings. Brush literals retain the existing solid-brush subset; no Color parameter
contract, asset loading, dynamic argument references or arbitrary object graph is added.
Optional/params/ref parameters, generic factories and nested custom values are
rejected. Cross-field/business validation still runs only when the generated call
executes. No marked member means the previous Parse(string) behavior is preserved.

XAML also supports named constructor arguments, without writable CLR properties:

```xml
<local:Meter xmlns:local="using:Example.Library">
  <local:Meter.Range>
    <local:Range Maximum="100"><local:Range.Minimum>0</local:Range.Minimum></local:Range>
  </local:Meter.Range>
</local:Meter>
```

Names match selected signature parameters case-insensitively. Every parameter is
required exactly once; declaration order does not affect signature order. Named
strings are natural XAML text, not JSON-quoted positional arguments. Nullable
arguments accept `{x:Null}` or a typed `<x:Null/>` leaf. Shared composite arguments
accept ordinary property literals, and Brush argument property elements also
accept existing solid/linear/radial Brush objects. Parameter-level bindings,
resources, static expressions and nested business values remain unsupported.
The same parser serves custom value properties on Drawing/Native controls,
resource/theme dictionaries, template visuals/blueprints, collection items and
custom-valued Drawing `Setter.Value` declarations. Explicit writable collection
objects coexist with the original item-list shorthand. Template resource values
are created once per template construction, not once per blueprint reference.

Framework-valued `Setter.Value` now accepts the same typed resource/value catalog:
solid/linear/radial Brush objects, textual FontFamily/FontWeight/FontStyle,
Thickness/CornerRadius/GridLength/ImageSource and existing transforms/effects/enums,
x:String/Double/Int32/Boolean, and bounded Grid definition collections. Values must
match the target property; a Color object does not substitute for a Brush. Typed
x:Double values retain Opacity range checks. x:Null requires an already nullable
property; no new nullable type contracts or arbitrary CLR member setters are added.
Application/page style normalization preserves typed value namespaces below
Setter.Value, including third-party values. Dynamic resources remain on the
existing Setter Value attribute; style instance sharing and contribution lifetimes
are unchanged. The shared RenderSample demonstrates scoped Brush/font/layout
object setters on its metric button, without platform-specific example code.

Drawing property elements now reuse this typed-value parser on object trees,
template visuals, owned objects and non-shared blueprints. Native public writable
properties use the same framework catalog through source/reference discovery and
metadata loading, generating direct assignments rather than Drawing styles or
bindings. Typed DrawingContentView properties are excluded from its one-scene
content count. Existing scalar/resource/binding, Grid and collection/content paths
remain unchanged. Typed slots reject duplicate attributes/sections, mismatched
types and nested dynamic expressions; no arbitrary CLR member assignment is added.
The shared sample also declares local font/corner values and native/host widths
with typed property elements, retaining its bindings and application font choice.

Structured Thickness/CornerRadius/GridLength members now compile through the same
value path for properties, setters, resources, opted-in collections and constructor
arguments. Missing edges/corners are zero; finite values and exact member names are
required. GridLength accepts Value and GridUnitType, retaining non-negative Pixel,
positive Star and zero-valued Auto validation. Brush properties and GradientStops
containers support conventional property-element markup, retaining their old limits.
Resource strings preserve whitespace; static resource-value members receive the
same typed checks as inline values (constructor arguments remain literal-only).
Framework values and brush objects honor XmlnsDefinition mappings. Property aliases
cannot declare the same BindableProperty twice in a page, template or style rule.

CSS layout values accept one to four whitespace-separated lengths or constant calc
expressions, with the existing fixed-unit conversions. Thickness follows CSS
top/right/bottom/left order; CornerRadius follows clockwise corner order. Legacy
comma-separated values retain their original constructor order. Setters, typed
variables and constructor arguments reuse the constant-value implementation.
Drawing setters additionally support em/rem/calc(), percentage Margin/Padding and
elliptical `border-radius: horizontal / vertical` (also named `corner-radius`).
Percentage spacing uses the containing width; radius percentages use each axis
of the element's border box. Unbounded spacing contributes zero for its percentage
term. Contextual constructor arguments and arbitrary runtime CSS expressions
remain unsupported.

`XamlCollectionAttribute("library-values")` opts a concrete IList<T> implementation
with a public parameterless constructor and void Add(T) into collection literals,
typed resources and Drawing property elements. Explicit instances are constructed
per declaration; stylesheet and resource values keep their existing shared semantics.

XAML/CSS variables, bindings, converters, static members and template bindings use
the same CLR identities. CSS variable IR wraps extension literals through
`DrawingStyleLiteral.From<T>` and unwraps them before property type validation;
no runtime attribute discovery is added. Source and reference assembly metadata
work without hand-written symbol files. Internal discovery kind IDs are local to
one compilation, not a metadata-index export format.

## Optional Mxui.Markups extensions

Reference `Source/Core/Mxui.Markups/Mxui.Markups.csproj` to opt in. Its namespace is
`MicroSugar.Mxui.Markups`; it references Core only, never DrawControls/Render or a
platform bridge. Core and DrawControls do not reference this optional assembly.
Existing built-in Binding/resource/template/x: extensions require no new reference.
The library supplies `IMarkupExtension.ProvideValue(IServiceProvider)` and
the optional `MarkupExtension : IMarkupExtension` convenience base class, plus
`IProvideValueTarget`, `IRootObjectProvider`, `IResourceResolver`, and
`IResourceObservable` services. Core's reusable `IBindableValueFactory` and
`IBindableValueSource` contracts also serve non-XAML/native property consumers.

Public concrete types implementing `IMarkupExtension` are discovered from source and referenced assembly
metadata; no symbol file or compiler registration is required. Both `using:` and
Core `XmlnsDefinitionAttribute` mappings work. `Caption` and `CaptionExtension`
resolve the same extension class. Positional arguments select one public constructor
by arity (0–16); ambiguous same-arity overloads are rejected. Named arguments set
public writable, non-init scalar/value properties and must follow positional arguments.
Arguments share the existing framework/custom CLR value catalog. Arbitrary CLR object
graphs, optional/params constructor resolution and unsupported member types are not
implicitly opened. Use the compiler's generated C# signature diagnostics for custom
business/type errors; the compiler never executes third-party constructors or ProvideValue.

Extensions may inherit `BindableObject` (or another base class) instead of
`MarkupExtension`. Direct, inherited and explicit interface implementations all
use the same discovery and runtime paths; a matching method name alone does not
make a type an extension. Existing subclasses of `MarkupExtension` remain valid.

```csharp
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Markups;

public sealed class CaptionExtension : BindableObject, IMarkupExtension
{
    public static readonly BindableProperty<CaptionExtension, string> TextProperty =
        BindableProperty<CaptionExtension, string>.Create(nameof(Text), "");
    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public object? ProvideValue(IServiceProvider services) => Text;
}
```

Factories and `MarkupRuntime` accept `IMarkupExtension`. Inheriting `BindableObject`
does not by itself turn a returned snapshot into a live expression; return a
`BindingBase` or `IBindableValueSource` when updates must reach the target.

```xml
<DrawingTextBlock xmlns="urn:mxui:drawing"
    xmlns:sample="using:MicroSugar.Mxui.RenderSample"
    Text="{sample:Caption 'Hello, 世界', Prefix='Markup / '}" />
```

Quoted commas and nested value extensions are supported (maximum expression length
8192 and nesting depth 16). Nested extensions and `{StaticResource key}` arguments
are snapshots and cannot return live expressions. `{x:Null}`, `{x:Static ...}`, and
string escapes follow existing literal rules. A property object can use
`<DrawingTextBlock.Text><sample:CaptionExtension Text="Hello" /></DrawingTextBlock.Text>`;
object syntax uses a public parameterless constructor and named scalar properties.
Style/ControlTheme `Setter.Value` supports the same object syntax. Markup objects
are not arbitrary resource entries or collection items; those retain their separate
value/ownership contracts. Unknown types/properties, duplicate names, malformed
quotes/braces and ambiguous constructors produce build errors, with source locations.

Drawing properties, Style/ControlTheme setters, template visual nodes and owned
blueprint nodes use per-target factories. A normal result is type-checked before
assignment. `IBindableValueSource` results subscribe at the existing Local binding,
Style/Theme/trigger or Template priority; an unset publication withdraws only that
expression. Rule deactivation, template replacement, initialization failure and
control disposal release subscriptions. A shared stylesheet never shares extension
instances across target properties. Sources must publish on the owning UI thread
and must clean up partial subscriptions if Subscribe throws.
Returning a Core `BindingBase` is supported for local bindable properties only;
use `IBindableValueSource` for live style/template contributions. Local binding
replacement uses the normal Core binding semantics. A stream's initial values are
validated before replacing an existing binding; later source exceptions are surfaced.

Native XAML attributes/property objects use direct bindable fields when discovered;
ordinary CLR properties accept snapshots only and reject live expressions explicitly.
Native page extensions receive the page as RootObject; a page implementing
IServiceProvider may supply extra application/resource services. No handler is created
by the extension library itself. DrawingContentView uses the same attribute path.

The optional `ResourceExtension` resolves one resource; prefixed
`{m:Resource key, IsDynamic=True}` returns a live value source. Drawing scopes track
resource dictionaries, reparenting and effective theme changes. Native/custom hosts
must supply IResourceObservable for live resources, rather than silently degrading to
a snapshot. Existing unprefixed `{StaticResource}` / `{DynamicResource}` keep their
own semantics and implementation.

Shared `RenderSampleControlLibrary` demonstrates a source-discovered CaptionExtension,
a nested resource argument and a dynamic Brush; the local-dark checkbox updates that
Brush. The same page is used by native and optional Skia hosts. Runtime paths contain
no markup parser, Roslyn, assembly loading, constructor reflection or member lookup.

## Command declarations and property-owner kinds

`DrawingElement.InputBindings` accepts nonvisual Core/Input KeyBinding declarations,
including `using:MicroSugar.Mxui.Input`, a checked Gesture literal and statically
typed OneWay/OneTime DataContext bindings for Command/CommandParameter/IsEnabled/AllowRepeat.
Binding leases belong to the drawing owner and are released on collection removal
or owner disposal. No global registration or runtime property reflection is generated.
Source/ElementName/RelativeSource and write-back on these nonvisual declarations
are explicitly rejected until a separate nonvisual source-scope contract is supplied.

Discovered same-name properties carry owner-specific kinds as well as owner fields,
nullability and read-only metadata: a third-party enum does not overwrite a framework
enum merely because both properties are named ExpandDirection. Known typed values
such as x:String can be boxed into object Content slots. StaticResource resolution
can use an upstream dictionary supplied at runtime; it is a resource lookup, not XAML
parsing. Cloned inline templates preserve source path/line/column for diagnostics.
Incremental input manifests include a version marker so an otherwise empty context
does not touch its timestamp and regenerate unchanged factories on every build.

## Project batch compilation (2026-10-07)

Repository builds now build the compiler once through MSBuild and invoke its DLL directly.
All outdated XAML/CSS sources in a project use one `--batch <manifest>` process. Packaged builds
use the same protocol. `MxuiStyleCompilerBatching=false` restores the individual-source CLI.
Custom `DrawingStyleCompilerCommand`/legacy `DrawingCssCompilerCommand` overrides default to
individual-source mode for compatibility; set `MxuiStyleCompilerBatching=true` only for a
compiler implementing the batch protocol. No compiler/Roslyn dependency enters the runtime.

The UTF-8 line manifest is versioned:

```text
V|1
R|absolute resource index path
M|absolute metadata index path
T|absolute mxui-types.txt context path
S|input|symbols (empty or - allowed)|output|namespace|class|page CSS (empty allowed)
```

R/M records are repeatable and optional; each S has exactly six fields. `|` is the reserved
record separator. All outputs must be unique; invalid records are rejected before compilation.
Failures preserve existing output for that source, other sources still report their diagnostics,
and any failed source returns a nonzero batch exit code. As before, this is not an atomic
transaction covering all generated files; a failed build must not compile partial results.

A batch shares its Roslyn compilation and base type/property/namespace catalog. Each source
receives a deep-cloned catalog and its own binding/static-member/markup/value/converter/resource
scopes. No persistent process, cross-project cache, runtime reflection, or daemon is added.
The original single-source CLI and source-location diagnostics remain supported.

Dependency tracking remains conservative: project source/reference/include changes can regenerate
the project. Outputs refresh timestamps on regeneration, including identical text, so the next
unchanged build skips generation. Include/resource/type input manifests use write-only-if-changed.
Per-file dependency graphs and persistent metadata caches are not claimed by this optimization.

Local Debug comparison on 2026-10-07: the 51 DrawControls.Styles XAML sources, same prepared DLL,
same inputs and output SHA256 hashes, took 104.050 s as individual processes and 9.349 s in a batch
(about 11.1x). This excludes tool compilation, NuGet restore, index export and generated C# compilation;
the older `dotnet run` project-evaluation overhead is also excluded. It is not a universal speed guarantee.

Verification covers byte-for-byte single/batch output equality, document-local discovery isolation,
duplicate outputs, failed-source output preservation, later-source diagnostics, repository/package
default batching with custom-command opt-out, MSBuild unchanged-input skips and dependency invalidation.
An unchanged theme build was observed skipping GenerateDrawingStyles with unchanged generated-file
timestamps (1.53 s on that run). Necessary rebuilds and concurrent IDE builds can still add cost.

## BitmapCache declarations

`DrawingElement.CacheMode` is an optional retained subtree cache. Declare it in ordinary XAML:

```xml
<DrawingBorder xmlns="urn:mxui:drawing">
  <DrawingBorder.CacheMode>
    <BitmapCache RenderAtScale="1.5" EnableClearType="True" SnapsToDevicePixels="False" />
  </DrawingBorder.CacheMode>
</DrawingBorder>
```

`CacheMode="BitmapCache"` constructs the default settings. `CacheMode="None"` and
`CacheMode="{x:Null}"` clear them. BitmapCache values also work in local/standalone
resource dictionaries, template roots and style/theme setters. The same type is
available through `using:MicroSugar.Mxui.DrawControls` or the assembly's mapped XML
namespace. An entire CacheMode can use the existing Binding, TemplateBinding,
StaticResource and DynamicResource paths; immutable options accept literals only.
Scalar member containers also accept matching typed Double/Boolean leaves.

RenderAtScale must be finite, greater than zero and at most 16. Unknown members,
incorrect Boolean values, duplicate settings and mismatched value objects fail
at build time. EnableClearType and SnapsToDevicePixels are accepted compatibility
options; they retain the existing backend behavior described by BitmapCache.
The generated code directly constructs the settings; it adds no runtime parser.

This element property is distinct from `DrawingComposition.CacheMode`, which
controls composition command caching. Backends without retained subtree support
continue ordinary drawing. The Avalonia page/theme converter preserves BitmapCache
settings instead of silently dropping them.
