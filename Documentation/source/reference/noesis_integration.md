---
title: Noesis Integration
description: Tutorial on integrating TinyFFR with NoesisGUI, a XAML-based user interface library.
---

<div class="grid cards" markdown>

-   :chestnut:{ : style="margin-right:0.3em" } __In a nutshell...__

    * Noesis GUI support is enabled via an optional additional package (`Egodystonic.TinyFFR.Noesis`) which has a dependency on `Noesis.GUI`. :material-arrow-right: [Installation & Initialization](#installation-initialization)
    * TinyFFR integrates Noesis by adding a new scene type (`NoesisScene`) and treating it similarly to a [Canvas Scene](canvas_scenes.md). :material-arrow-right [Noesis Scene Setup](#noesis-scene-setup)
    * Each frame, `Update(...)` passes TinyFFR's input to the view and re-renders it whenever it has changed. :material-arrow-right: [Loop](#loop)

</div>

## Installation & Initialization

Install `Egodystonic.TinyFFR.Noesis` from Nuget in to your application project.(1)
{ .annotate }

1. This package contains a transitive reference to `Egodystonic.TinyFFR` so you won't need to explicitly install both, but if you do decide to reference both please make sure their version numbers match.

TinyFFR's NoesisGUI integration depends on [Noesis.GUI](https://www.noesisengine.com/) version `4.*`.

???+ note "Licensing"
	NoesisGUI is a commercial product with its own license. TinyFFR does not supply the license key, you must supply your own. Without a license key, NoesisGUI runs in a time-limited trial mode. 
	
	See [Noesis's website](https://www.noesisengine.com/licensing.php) for licensing options.

### Initializing NoesisGUI

NoesisGUI must be initialized before any scene is created, and shut down after every scene has been disposed. TinyFFR leaves both to you:

```csharp
Noesis.GUI.SetLicense(myLicenseName, myLicenseKey);
Noesis.GUI.Init();
Noesis.GUI.SetXamlProvider(myXamlProvider);

// ... Create & use your TinyFFR/Noesis scenes here ...

Noesis.GUI.Shutdown();
```

???+ tip "Namespace Clashes"
	The `Noesis` namespace contains several types whose names clash with types you're likely to be using already (e.g. `Renderer`, `Window`, and `Path`). Rather than adding `using Noesis;` to files that also use TinyFFR, it's usually easier to write NoesisGUI types with their `Noesis.` prefix (as this page does).

## Noesis Scene Setup

Any NoesisGUI interface is rendered as a 2D `NoesisScene`, similar to a [Canvas Scene](canvas_scenes.md). Typically you'll want to render the GUI on top of your 3D scene using a [Compositor](compositing.md).

Firstly, create a NoesisGUI `View` as normal. Then set up the scene using `CreateNoesisScene(...)`(1), and create a `Renderer` for that scene using `CreateRenderer(...)`(2):
{ .annotate }

1.	This extension method is provided in the `Egodystonic.TinyFFR.Noesis` package under the `Egodystonic.TinyFFR.World` namespace (the same namespace as the `ISceneBuilder` type).
2.	This extension method is provided in the `Egodystonic.TinyFFR.Noesis` package under the `Egodystonic.TinyFFR.Rendering` namespace (the same namespace as the `IRendererBuilder` type).

```csharp
var root = (Noesis.FrameworkElement) Noesis.GUI.LoadXaml("MainView.xaml"); // (1)!
root.DataContext = myViewModel;
var view = Noesis.GUI.CreateView(root);
view.SetFlags(Noesis.RenderFlags.PPAA); // (2)!

using var noesisScene = factory.SceneBuilder.CreateNoesisScene(
	factory, // (3)!
	view,
	new NoesisSceneCreationConfig { Name = "Main Menu" } // (4)!
);

using var noesisRenderer = factory.RendererBuilder.CreateRenderer(
	noesisScene, 
	window
);
```

1.	Loading XAML and creating a view are done with NoesisGUI's own API, exactly as you would without TinyFFR.

2.	This optional line enables NoesisGUI's per-primitive antialiasing, smoothing the edges of shapes and text.

3.	The factory itself must be passed in to the scene builder, as the scene needs to create textures, materials, etc. on demand.

4.	This parameter is optional; see [Scene Configuration](#scene-configuration) below.

??? info "View Management"
	TinyFFR's `NoesisScene` takes care of Noesis's `view`'s renderer (initializing it, and shutting it down again when the scene is disposed) and activates the `view` for you. 
	
	Don't initialize the `view`'s renderer yourself, or host the same view in more than one scene.

	The scene does not dispose the `view` when it itself is disposed. Dispose the `view` yourself after the scene has been disposed once you're done with it.

Then, if desired, add the scene renderer to a compositor:

```csharp
using var compositor = factory.RendererBuilder.CreateCompositor(window); // (1)!
compositor.Add(worldRenderer, RenderCompositionType.Standard); // (2)!
compositor.Add(noesisRenderer, RenderCompositionType.RetainPreviousScenes);
```

1.	Compositors are a standard library feature of TinyFFR; they combine multiple renders in to a final output image. See [Compositing](compositing.md) for more information.

2.	In this line, `worldRenderer` is assumed to be your 'main' 3D scene renderer.

Adding the NoesisGUI renderer last is what lets it appear "on top" of everything else. It's important to specify the `compositionType` as `RenderCompositionType.RetainPreviousScenes`, otherwise the interface will completely wipe everything else already rendered (rather than letting your scene show through its transparent areas).

### Scene Configuration

`CreateNoesisScene(...)` optionally takes a `NoesisSceneCreationConfig`:

<span class="def-icon">:material-card-bulleted-outline:</span> `ManageCursor`

:   If `true`, the cursor shape NoesisGUI asks for (e.g. a text cursor over a `TextBox`) is applied to the render target (e.g. your window) whilst the mouse is over the interface. Defaults to `true`.

	This replaces any callback you've set via `Noesis.GUI.SetCursorCallback()`.

<span class="def-icon">:material-card-bulleted-outline:</span> `ManageClipboard`

:   If `true`, NoesisGUI's copy/cut/paste use the operating system's clipboard (via TinyFFR's [Clipboard Access](clipboard_access.md)). Defaults to `true`.

	This replaces any callbacks you've set via `Noesis.GUI.SetClipboardCallbacks()`.

<span class="def-icon">:material-card-bulleted-outline:</span> `AutoManageTextInputTranscription`

:   If `true`, `Update(...)` switches the loop's [text transcription](keyboard_and_mouse_input.md) on and off for you (see below). Defaults to `true`.

<span class="def-icon">:material-card-bulleted-outline:</span> `PreferCpuRenderBuffer`

:   If `true`, CPU-copied frames are used even where GPU shared frames are available. Defaults to `false`. See [GPU Interop](#gpu-interop).

<span class="def-icon">:material-card-bulleted-outline:</span> `Name`

:   A name for the scene and the resources it creates. Defaults to "Noesis UI".

### Rendering to a Sub-Area

By default the interface spans the whole render target (window). To confine it to part of the target instead, set a render sub-area on the NoesisGUI `Renderer` (e.g. via `SetRenderSubAreaFraction(...)`). The view is then sized to that sub-area, and mouse positions are interpreted relative to it.

## Loop

Create an [Application Loop](application_loops.md) as standard. Inside the loop, each frame, invoke `Update(...)` on the `noesisScene`, and then invoke `RenderAll(...)` on the `compositor`.

```csharp
while (!loop.Input.UserQuitRequested) {
	var deltaTime = loop.IterateOnce().AsDeltaTime();
	
	noesisScene.Update(deltaTime, loop, noesisRenderer); // (1)!

	if (!noesisScene.WantsMouseInput) { // (2)!
		cameraController.AdjustAllViaDefaultControls(loop.Input.KeyboardAndMouse, deltaTime);
	}
	cameraController.Progress(deltaTime);

	compositor.RenderAll();
}
```

1.	`Update(...)` does everything the interface needs each frame:

	* It sizes the view to `noesisRenderer`'s render target (or sub-area), and scales it according to the display's scaling factor.
	* It passes the loop's keyboard and mouse input to the view.
	* It advances the view's time, so animations progress.
	* It prompts Noesis to re-render the interface if something has changed.

	The `ApplicationLoop` is required as TinyFFR uses it to manage text transcription on your behalf (see below).

2.	NoesisGUI shares the window's input with the rest of your code. Here, the camera is only driven when the mouse isn't being used by the interface. See [Input Management](#input-management) below.

??? info "Text Input & Transcription"
	Noesis' text input controls typically require the *characters* a user's keystrokes actually produce rather than raw key codes (e.g. `Shift` + `a` is reported as `A`). TinyFFR does this automatically when [text transcription](keyboard_and_mouse_input.md) is enabled. 
	
	By default, `Update(...)` handles this for you. Each frame it switches the loop's `EnableInputTextTranscription` on whenever a text control (e.g. a `TextBox`) has keyboard focus, and off again once none does. This is why `Update(...)` takes the `ApplicationLoop` rather than just its `Input`. 

	Because the loop's default [key repeat](keyboard_and_mouse_input.md#key-repeat) mode repeats held keys whilst transcription is enabled, this also means held keys (e.g. backspace, or the arrow keys) repeat in text controls, just as they do elsewhere on the user's system.

	Elsewhere in the interface, held keys aren't repeated by default (e.g. holding an arrow key in a focused `ListBox` moves the selection only once). If you want them to be, set the loop's `InputKeyRepeatMode` to `InputKeyRepeatMode.Always`. Note that this repeats held keys for the rest of your application too.

### Input Management

Two properties report whether the interface is currently using the mouse or keyboard, so the rest of your application can defer to it:

<span class="def-icon">:material-card-bulleted-outline:</span> `WantsMouseInput`

:   `true` whilst the mouse cursor is over any hit-testable part of the interface, and whilst a mouse button that was pressed on the interface is still held down.

	Parts of the interface with no `Background` (such as a bare root `Grid`) aren't hit-testable, so the mouse passes straight through them to your scene. Equally, if a mouse button was pressed *outside* the interface (e.g. to start rotating your camera), the interface won't claim the mouse until it's released, even if the cursor is dragged over it.

<span class="def-icon">:material-card-bulleted-outline:</span> `WantsTextInput`

:   `true` whilst a text control (e.g. a `TextBox`) has keyboard focus.

Clicking anywhere outside the interface removes keyboard focus from it.

`Update(...)` also takes two optional parameters (`acceptMouseInput` / `acceptKeyboardInput`) to override this. When something else should have the mouse or keyboard priority this frame pass `false` for either/both and the interface will ignore it (releasing any buttons or keys it thought were held).

Alternatively, if you want to update the interface without passing it any input at all (e.g. for a non-interactive heads-up display), use the `Update(deltaTime, renderer)` overload instead.

### Window Focus

NoesisGUI views can be told when your application gains and loses focus via `View.Activate()` and `View.Deactivate()` (see NoesisGUI's documentation for what this affects). You can do this with a [window event handler](creating_and_managing_windows.md#window-events):

```csharp
window.SetEventHandler((_, e) => {
	if (e.Type == WindowEventType.FocusGained) noesisScene.View.Activate();
	else if (e.Type == WindowEventType.FocusLost) noesisScene.View.Deactivate();
});
```

## Showing an Interface In-World

An interface can also be rendered in to a [render output buffer](capturing_render_output.md) and shown on a surface in your 3D scene, e.g. as an in-world screen or a diegetic menu:

```csharp
using var panelBuffer = factory.RendererBuilder.CreateRenderOutputBuffer(new RenderOutputBufferCreationConfig {
	TextureDimensions = (1024, 768),
	IncludeDepthBuffer = false // (1)!
});
using var panelRenderer = factory.RendererBuilder.CreateRenderer(noesisScene, panelBuffer); // (2)!

using var panelMaterial = factory.MaterialBuilder.CreateLightingIgnoringMaterial(new LightingIgnoringMaterialCreationConfig {
	ColorMap = panelBuffer.CreateDynamicTexture(), // (3)!
	ColorMapEncoding = LightingIgnoringMaterialColorMapEncoding.DisplayEncodedWithAlphaBlending // (4)!
});
using var panel = factory.ObjectBuilder.CreateQuadInstance(quadMesh, panelMaterial, position: panelPosition, size: (1.6f, 1.2f));
scene.Add(panel);

// Per-frame:
noesisScene.Update(deltaTime, panelRenderer); // (5)!
panelRenderer.Render(); // (6)!
worldRenderer.Render();
```

1.	Only the interface is ever rendered in to this buffer, and NoesisGUI scenes never need a [depth buffer](capturing_render_output.md#depth-buffer).

2.	Renders the interface in to the buffer rather than in to a window. The view is sized to match the buffer.

3.	A texture that always shows the latest frame of the interface.

4.	The interface's pixels are finished and display-ready, with premultiplied alpha; see [Display-Encoded Color Maps](lighting_ignoring_materials.md#display-encoded-color-maps). Transparent areas of the interface (e.g. outside rounded corners) show the scene behind the panel. Use `DisplayEncodedWithoutAlphaBlending` instead for an interface that's opaque everywhere.

5.	The overload that passes the interface no input (see below).

6.	Renders the interface in to the buffer before the main scene is rendered, so the panel shows the latest frame.

The panel is part of your 3D scene, so it's affected by the scene's post-processing (e.g. tone mapping and bloom).

TinyFFR doesn't currently map the mouse cursor on to an in-world interface, which is why the example above passes it no input. If you need this, you should explore a manual solution using [Ray Casting](ray_casting_pixel_picking_projecting.md).

## Using Alongside ImGui

A NoesisGUI interface can be drawn on top of or underneath a [Dear ImGui](imgui_integration.md) interface (e.g. a NoesisGUI game interface with ImGui debugging tools). The two then need to agree on who gets the mouse and keyboard each frame, and who manages text transcription:

```csharp
using var noesisScene = factory.SceneBuilder.CreateNoesisScene(
	factory, 
	view, 
	new NoesisSceneCreationConfig { AutoManageTextInputTranscription = false } // (1)!
);
using var noesisRenderer = factory.RendererBuilder.CreateRenderer(noesisScene, window);
using var imguiScene = factory.SceneBuilder.CreateImGuiScene(
	factory, 
	new ImGuiSceneCreationConfig { AutoManageTextInputTranscription = false }
);
using var imguiRenderer = factory.RendererBuilder.CreateRenderer(imguiScene, window);

using var compositor = factory.RendererBuilder.CreateCompositor(window);
compositor.Add(sceneRenderer, RenderCompositionType.Standard);
compositor.Add(imguiRenderer, RenderCompositionType.RetainPreviousScenes);
compositor.Add(noesisRenderer, RenderCompositionType.RetainPreviousScenes); // (2)!

var imguiWantedKeyboard = false;
while (!loop.Input.UserQuitRequested) {
	var deltaTime = loop.IterateOnce().AsDeltaTime();

	noesisScene.Update( // (3)!
		deltaTime, 
		loop, 
		noesisRenderer, 
		acceptKeyboardInput: !imguiWantedKeyboard
	);

	imguiScene.BeginFrame( // (4)!
		deltaTime, 
		loop, 
		window, 
		imguiRenderer, 
		acceptMouseInput: !noesisScene.WantsMouseInput, 
		acceptKeyboardInput: !noesisScene.WantsTextInput
	);
	ImGui.ShowDemoWindow();
	imguiScene.EndFrame();

	var imguiIo = ImGui.GetIO();
	imguiWantedKeyboard = imguiIo.WantCaptureKeyboard;
	loop.EnableInputTextTranscription = imguiIo.WantTextInput || noesisScene.WantsTextInput; // (5)!

	compositor.RenderAll();
}
```

1.	Both interfaces would otherwise try to manage the loop's text transcription by themselves, each turning it off whenever *it* doesn't need it. We turn that off for both, and manage it ourselves below.

2.	In this example the NoesisGUI interface is added last, so it's drawn on top of the ImGui interface.

	Swap the order of these lines to reverse that.

3.	In this example NoesisGUI is on top, so it's updated first, and gets the mouse whenever it wants it. It only gives up the keyboard when ImGui was using it on the previous frame (ImGui's frame hasn't started yet, so the previous frame's answer is the latest one available).

4.	ImGui only gets the mouse when NoesisGUI isn't using it, and only gets the keyboard when no NoesisGUI text control has focus.

	When ImGui isn't given the mouse, it still sees mouse button presses, so clicking on the NoesisGUI interface removes keyboard focus from ImGui's windows (and vice-versa).

5.	Transcription is enabled whenever either interface has a text field focused.

## Integrating with Other UI Frameworks

A NoesisGUI interface can also be drawn over a scene hosted inside a UI framework (e.g. [WinForms](winforms_integration.md)). As with [ImGui](imgui_integration.md#integrating-with-other-ui-frameworks), there are two differences in approach:

* There's no `Window` to render to, so create a *bindable* renderer for the scene (passing `noesisScene.UnderlyingScene` and `noesisScene.Camera`) and add it to a bindable compositor.
* There's no `ApplicationLoop`, so update the scene each frame with the `Update(deltaTime, input, renderer)` overload, passing the `ILatestInputRetriever` supplied by the framework integration's loop.

`AutoManageTextInputTranscription` has no effect here, as the UI framework manages all transcription anyway.

??? bug "Key repeat not forwarded in Avalonia + WPF"
	Held keys aren't repeated to Noesis when hosted inside Avalonia or WPF, as input supplied by those UI frameworks never contains [key repeats](keyboard_and_mouse_input.md#key-repeat). For example, holding backspace in a `TextBox` deletes only one character. 
	
	If this limitation is a blocker for you, please raise an issue on github.

## GPU Interop

Wherever possible, NoesisGUI renders directly in to GPU images that are shared with TinyFFR (using an [Importable Render Surface](importing_render_output.md)). This avoids copying every changed frame from the GPU to the CPU and back again.

This happens automatically; you don't need to do anything to enable it. When it isn't possible, the scene falls back to *CPU-copied frames* instead, which work everywhere but cost more for each frame in which the interface changes.

| Platform | NoesisGUI Renders With | Requirements |
| :------- | :--------------------- | :----------- |
| Windows  | Direct3D 11            | None. |
| Linux    | OpenGL (via EGL)       | GPU drivers that support choosing a GPU via EGL (`EGL_EXT_device_enumeration` and `EGL_EXT_platform_device`) and OpenGL/Vulkan memory sharing (`GL_EXT_memory_object_fd` and `GL_EXT_semaphore_fd`). |
| macOS    | Metal                  | None. |

On every platform, NoesisGUI must also be able to render with the same GPU (and on Linux, the same driver) as TinyFFR. The scene picks that GPU automatically.

When the scene falls back to CPU-copied frames without having been asked to, it writes a message explaining why to the console, e.g.:

```
GPU shared frames are unavailable: <reason>. Falling back to CPU-copied frames.
```

The following members of `NoesisScene` can be used to control or inspect this:

<span class="def-icon">:material-card-bulleted-outline:</span> `PreferCpuRenderBuffer`

:   Set this to `true` to always use CPU-copied frames, even where GPU shared frames are available. This can be useful to rule out a driver or interop problem. Initially set from the `NoesisSceneCreationConfig`, and can be changed at any time (taking effect on the next `Update(...)`).

<span class="def-icon">:material-card-bulleted-outline:</span> `IsUsingGpuSharedFrames`

:   `true` if the interface is currently being rendered via GPU shared frames; `false` if it's using CPU-copied frames.

<span class="def-icon">:material-card-bulleted-outline:</span> `GpuSharedFramesUnavailableReason`

:   A description of why the interface is not currently using GPU shared frames, or `null` if it is.

<span class="def-icon">:material-card-bulleted-outline:</span> `SurfaceDimensions`

:   The size in pixels the interface is currently being rendered at.
