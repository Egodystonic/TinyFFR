---
title: Creating / Managing Windows
description: Information on how to create and manage windows with TinyFFR.
---

<div class="grid cards" markdown>

-   :chestnut:{ : style="margin-right:0.3em" } __In a nutshell...__

    * Windows can be built via `factory.WindowBuilder`. :material-arrow-right: [The WindowBuilder](#the-windowbuilder)
    * Each active `Window` can have its size, fullscreen state, icon, and more set. :material-arrow-right: [The Window Type](#the-window-type)
    * You can be notified when a window is resized, moved, minimized, focused, closed, etc. :material-arrow-right: [Window Events](#window-events)

</div>

## The WindowBuilder

```csharp
var primaryDisplay = factory.DisplayDiscoverer.Primary
	?? throw new InvalidOperationException("No displays connected to this machine.");
var newWindow = factory.WindowBuilder.CreateWindow(primaryDisplay);
newWindow.SetTitle("My Application");
newWindow.SetIcon(pathToIconFile);
newWindow.Size = (1920, 1080);
newWindow.FullscreenStyle = WindowFullscreenStyle.NotFullscreen;
```


It is possible to create windows using an `IWindowBuilder`; accessed via the `WindowBuilder` property on the factory.

The `IWindowBuilder` only offers one method; `CreateWindow()`. The only required parameter for `CreateWindow()` is the `Display` on which to initially show the window.

??? failure "Not Supported in Headless Mode"
	The window builder only works when the factory is __not__ created in "headless mode", e.g.:
	
	```csharp
	var factory = new LocalTinyFfrFactory(
		// ⚠️ Enabling "HeadlessMode" like this disables window creation
		factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true }
	);
	```
	
	By default, the factory is *not* created in headless mode, but headless mode *is* suggested for UI framework integrations (e.g. Avalonia, WPF, WinForms, etc).
	
## The Window Type

### Positioning

When supplying a position for a `Window` (either via `CreateWindow()` or by setting the `Position` property on the `Window` itself):

* The position is relative to the window's `Display`.
* Each `Display`'s (0, 0) point is at its top left corner.

Therefore, setting the position to `(0, 0)` will always move the window to the top-left corner of the selected `Display`(1).
{ .annotate }

1.	Some display protocols (e.g. Wayland on Linux) prohibit allowing applications setting their own windows' position and target display. In these cases, setting `Display` and `Position` may have no effect.

You can also set the `Display` after the `Window` is created (i.e. `#!csharp window.Display = display2;`) and the window will keep its relative position on the new display.

### Size and FullscreenStyle

#### FullscreenStyle

TinyFFR supports three `FullscreenStyle` options for `Window` objects: `NotFullscreen` for a standard window with a border and typical controls (e.g. minimize, restore, close) etc.; and `Fullscreen` or `FullscreenBorderless` for a window that should take the entire display's screen space with no border or typical window controls.

The difference between `Fullscreen` and `FullscreenBorderless` is ultimately in how the operating system and TinyFFR interact: 

* With standard `Fullscreen` TinyFFR takes control of the target display itself, setting the target display's resolution according to your requested window `Size`.
* With `FullscreenBorderless`, the window is instead drawn as an OS window that is set to perfectly match the resolution of the user's desktop, with no borders or controls. The target display's resolution is not adjusted.

In general, `FullscreenBorderless` is recommended over `Fullscreen` as it interacts more nicely with the user's existing desktop configuration (especially concerning multi-monitor setups). However, the size of the window resolution can not be set in this mode. In cases where you wish to set the fullscreen resolution, traditional `Fullscreen` is the only option. Where possible, offer your users the option to configure between the two. Some graphics drivers or desktop OSs may, in some cases, require one option over the other.

#### Size

Setting a window's `Size` property has a different effect depending on its `FullscreenStyle`:

* `NotFullscreen`: The `Size` property simply sets the size of the window.
* `Fullscreen`: The `Size` property sets the resolution of the display. This resolution must be one of the `SupportedDisplayModes`. If you specify a width/height that is not supported, TinyFFR will automatically pick the nearest one for you.
* `FullscreenBorderless`: The `Size` property has no effect, but will be remembered & applied if you change the `FullscreenStyle` again later. 

### Multiple Windows

It is possible to operate multiple windows in one application. You can also operate independent `Scene`s and `Renderer`s (or render the same scene twice from different camera angles, etc).

## Window Events

To be notified when something happens to a window (e.g. the user resizes it, minimizes it, or switches to another application), set an event handler on it:

```csharp
window.SetEventHandler((w, e) => { // (1)!
	switch (e.Type) {
		case WindowEventType.Resized:
			Console.WriteLine($"Window resized to {e.NewSize}.");
			break;
		case WindowEventType.FocusLost:
			gameIsPaused = true;
			break;
		case WindowEventType.FocusGained:
			gameIsPaused = false;
			break;
	}
});
```

1.	The handler is passed the `Window` the event happened to (`w`) and a `WindowEvent` describing what happened (`e`).

??? info "When are Events Raised?"
	Events are always-and-only raised when you invoke your [Application Loop](application_loops.md)'s `IterateOnce()` or `TryIterateOnce()`. They're always raised in the order they occurred.

	Events are guaranteed to be raised on the primary thread (the same thread you invoke the loop's iteration from), so it's safe to touch any of the TinyFFR API from an event handler.

<span class="def-icon">:material-code-block-parentheses:</span> `SetEventHandler(handler)`

:   Sets the function that will be invoked for every event that happens to this window. Each window can have only one handler at a time; setting a new handler replaces the previous one.

	As well as an `Action<Window, WindowEvent>`, this method accepts a function pointer (`delegate* managed<Window, WindowEvent, void>`), which can be used to avoid allocating a delegate (see [Avoiding GC Stutter](avoiding_gc_stutter.md)):

	```csharp
	unsafe { 
		window.SetEventHandler(&HandleWindowEvent); 
	}

	static void HandleWindowEvent(Window window, WindowEvent e) {
		// ...
	}
	```

<span class="def-icon">:material-code-block-parentheses:</span> `ClearEventHandler()`

:   Removes the window's event handler (if it has one). Disposing a window also removes its handler.

### Event Types

The `Type` property of each `WindowEvent` is one of the following `WindowEventType` values:

| Type             | Happens When...                                                   |
| :--------------- | :---------------------------------------------------------------- |
| `Shown`          | The window was shown.                                             |
| `Hidden`         | The window was hidden.                                            |
| `Moved`          | The window was moved. See `NewPosition` below.                    |
| `Resized`        | The window's size changed. See `NewSize` etc. below.              |
| `Minimized`      | The window was minimized.                                         |
| `Maximized`      | The window was maximized.                                         |
| `Restored`       | The window was restored from being minimized or maximized.        |
| `MouseEntered`   | The mouse cursor moved over the window.                           |
| `MouseLeft`      | The mouse cursor moved off the window.                            |
| `FocusGained`    | The window gained keyboard focus.                                 |
| `FocusLost`      | The window lost keyboard focus (e.g. the user switched to another application). |
| `CloseRequested` | The user asked to close the window (e.g. via its close button).   |
| `DisplayChanged` | The window moved on to a different `Display`.                     |

`Moved` and `Resized` events also carry the window's new position/size. Only the properties relevant to each event's type are set; all others are `default`:

<span class="def-icon">:material-card-bulleted-outline:</span> `NewPosition`

:   For `Moved` events, the window's new position (as `window.Position` would report it).

<span class="def-icon">:material-card-bulleted-outline:</span> `NewSize` / `NewLogicalSize`

:   For `Resized` events, the window's new size and logical size (as `window.Size` and `window.LogicalSize` would report them).

<span class="def-icon">:material-card-bulleted-outline:</span> `NewViewportDimensions`

:   For `Resized` events, the new size in pixels of the area renderers draw in to.

A window can be moved or resized many times between two iterations of your loop (e.g. whilst the user drags it). Rather than flooding your handler, `Moved` and `Resized` are each delivered at most once per window per iteration, and report the window's position/size as of that iteration.

???+ info "Closing Windows"
	A `CloseRequested` event does not close the window by itself; dispose the window if you want it to close.

	A close request also sets `loop.Input.UserQuitRequested` to `true` (for the iteration in which it happened)- you may not actually want to interpret this as a quit if the user is only closing a 'sub'/child window.

???+ info "Platform Differences"
	Which events are reported, and exactly when, is ultimately decided by the operating system. For example, Wayland (on Linux) never reports that a window has been minimized. Make sure your application still behaves sensibly if an event you rely on never arrives.
