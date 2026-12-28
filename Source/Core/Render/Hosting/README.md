# Drawing content hosting

Render owns IDrawingContent and the optional native-layout adapter DrawingContentView.
DrawControls implements the content contract through DrawingScene, but Render does not reference DrawControls or Controls.

## Migration

- Remove the former Mxui.DrawControls.Hosting project reference and reference Render.
- Replace MicroSugar.Mxui.DrawControls.Hosting with MicroSugar.Mxui.Rendering.Hosting.
- The former hosting view type and its registration entry point are now DrawingContentView and RegisterDrawingContentViews.
- No old-name compatibility wrappers or old hosting assembly are retained; rebuild consumers.

IDrawingContent extends Core's IDrawingElement with CreateRenderer and AcquirePresentation.
All operations are UI-thread-only. Content implementations enforce an exclusive presentation lease across native-layout and direct platform mounts. A host borrows content, owns its surface/input binding, and manages renderer attach/detach; it never disposes content.
Content disposal raises Disposed so hosts detach. Releasing a presentation permits remounting, and lease disposal must be idempotent even after content disposal.

DrawingContentView retains the inherited Width/Height defaults of 0 (automatic size), with Stretch alignment: a window or Grid slot determines its arranged size. It does not impose a 120×36 size. Set positive Width/Height explicitly for fixed-size embedding; a content-sized Stack/Auto slot still requires an application-supplied size or minimum.

Only DrawingContentView participates in IViewHandler/native layout. Content and its drawing children remain handler-free. The current adapter requires IRenderSurfaceInputFeature, including for custom content.
The built-in sample hosts now expose that feature on all eight platforms. iOS routes touch contacts; macOS routes mouse movement/buttons/wheel. Their actual native-window and device behavior still requires platform acceptance, not just cross-compilation.

Initialization failure rolls back the presentation and host resources. If rollback also fails, AggregateException retains both the initialization and cleanup failures. Disconnect attempts input-lease disposal, input/focus cancellation, controller disposal, host disposal, and presentation release even if an earlier step fails. A single cleanup failure preserves its exception and stack; multiple failures are aggregated. Disconnect is idempotent after failure and never disposes the borrowed content.
The WinForms direct mount keeps its namespace and now accepts IDrawingContent, no longer requiring the DrawControls implementation assembly.

## Cursor support

IDrawingCursorSource optionally exposes a content-selected CurrentCursor and CursorChanged event. IRenderSurfaceCursorFeature optionally maps that selection to the platform; missing support is a no-op. Neither interface requires a DrawControls implementation dependency.

DrawingScene chooses the mouse-position hit element's Cursor, then the nearest explicit ancestor value, then the scene value. Null falls back; explicit Default stops inheritance. Empty container areas retain the existing no-hit policy and fall back to the scene. Capture does not change cursor hit selection. Invalidation rechecks a stationary mouse, so property changes, disabling, hiding, removal, and geometry changes can update the cursor. Exit/focus loss clears the selection. Touch does not establish a mouse cursor position.

DrawingContentView uses its own Cursor as the final fallback, then Default; direct WinForms mounting falls back to Default. WinForms supports the existing CursorShape values and degrades unknown values to Default. Other render backends need to opt in. The shared sample explicitly sets Hand on its drawing buttons; the button type's default remains null.

## Loaded / Unloaded semantics

These callbacks describe logical presentation, not GPU/native-resource availability or visibility. Successful initial mounting calls OnLoaded even before a visible frame. Hiding, DPI changes, and surface recreation do not themselves call OnUnloaded. Unmounting/disconnecting calls OnUnloaded; the borrowed content remains reusable. Render-resource lifetime continues to use renderer Attach/Detach separately.

DrawingContentView forwards its native-layout Loaded/Unloaded notifications to content, with duplicate transitions suppressed. The WinForms direct mount tracks removal/reinsertion of its surface Control from/to a parent in addition to mount disposal. Mere hiding leaves content loaded.

DrawingElement propagates lifecycle transitions to its children. DrawingElementCollection loads children added to a loaded owner and unloads removed/replaced/cleared children without disposing them. Custom IDrawingElement implementations must make OnLoaded/OnUnloaded idempotent and raise the corresponding events; custom containers must propagate lifecycle to their children. Lifecycle callbacks may throw: built-in elements still notify other subscribers/children and hosts still release their resources.
