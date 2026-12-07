---
title: Application Loops
description: Information on how to create and manage application loops (frame timing/tick loops) with TinyFFR.
---

<div class="grid cards" markdown>

-   :chestnut:{ : style="margin-right:0.3em" } __In a nutshell...__

    * `ApplicationLoop`s are built via the `factory.ApplicationLoopBuilder` and help set & maintain a target framerate. :material-arrow-right: [Purpose](#purpose)
    * You can set a framerate cap via their `TargetFrameRate` property. :material-arrow-right: [Controlling Framerate](#controlling-framerate)
    * Multiple `ApplicationLoop`s can be used to set up sub-loops at varying tickrates. :material-arrow-right: [Multiplexing Loops](#multiplexing-loops)

</div>

## Purpose

```csharp
var loop = factory.ApplicationLoopBuilder.CreateLoop();
while (!loop.Input.UserQuitRequested) {
	var deltaTime = loop.IterateOnce().AsDeltaTime();
	
	// Do per-frame stuff here
	
	// Typically: Render frames at the end of each tick
	renderer.Render(); 
}
```

`ApplicationLoop`s are the backbone of any standalone (1) realtime (animated) rendering application built with TinyFFR; and are provided to help you produce a constant, consistent render framerate.
{ .annotate }

1.	Standalone in this context means you are not using a hosting UI framework such as Avalonia, WPF, Windows Forms, etc.

	Using ImGui integration still means you're writing a standalone application (TinyFFR hosts ImGui, not the other way around).
	
In other words:
	
* You will typically want to use an app loop when you want to drive one or more [Window](creating_and_managing_windows.md)s at an interactive framerate.
* You do __not__ need an app loop if you're using TinyFFR to render stills or output images only on-demand, ad-hoc.
* You also should not need an app loop if you're using TinyFFR within a host/environment that already provides an event loop to hook in to (e.g. a UI framework such as Avalonia, WPF, WinForms, etc).
	
## Mechanism

### Iteration

A typical usage of an `ApplicationLoop` should wrap it in a `while()` loop, invoking `IterateOnce()` or a related method at the beginning of each loop iteration:

<span class="def-icon">:material-code-block-parentheses:</span> `IterateOnce(...)`

:	This method blocks until the next frame should begin; according to the target framerate (more information on setting this target [below](#controlling-framerate)).

	When it returns, it passes back a `TimeSpan` telling you how much time has passed since the start of the previous iteration (commonly referred to as a "frame delta").
	
	The method returns a `TimeSpan` as it is a higher-resolution measurement of elapsed time, but most real-world rendering code works with a `float` (commonly passed around as `deltaTime`), indicating the fractional number of total seconds elapsed since the previous frame. TinyFFR provides an extension method to quickly convert the returned `TimeSpan` to a `deltaTime` `float`: `var deltaTime = loop.IterateOnce().AsDeltaTime();`.
	
<span class="def-icon">:material-code-block-parentheses:</span> `TryIterateOnce(...)`

:	This method returns `true` if the next frame is due according to the target framerate; `false` if not.

	When it returns `true`, it passes back a `TimeSpan` representing the frame delta since the *last* time it returned `true`, and iterates system input states; in an identical fashion to `IterateOnce(...)`.
	
	This method is provided as an alternative to `IterateOnce(...)` for workflows where you don't want to block the calling thread waiting for the next frame to be ready.
	
### User Input and Application Exit
	
By default, when a new frame is about to begin(1), TinyFFR will gather the latest input events (e.g. keyboard, mouse, and game controller events) from the system, and update the `Input` property on the target loop to reflect the current state of all input devices.
{ .annotate }

1.	I.e. when `IterateOnce()` is about to return or `TryIterateOnce()` is about to return `true`.

One of the things reported by the input system is whether the user has requested an application exit (i.e. by pressing a window's ❌ button, entering a keybind such as Alt+F4, etc). We use this as the condition for exiting the application loop (and therefore likely proceeding to the teardown/exit portion of our application): `while (!loop.Input.UserQuitRequested) { ... }`.

The input API is described in more detail in [Keyboard / Mouse Input](keyboard_and_mouse_input.md) and [Gamepad Input](gamepad_input.md).

## Controlling Framerate

By default, `ApplicationLoop`s set an unlimited framerate, resulting in your application rendering as many frames as it can (tempered on the GPU side by [vsync](render_throughput_and_latency.md#vsync)). 

<span class="def-icon">:material-card-bulleted-outline:</span> `TargetFrameRate`

:   Set to any positive value to set that as your target FPS (framerate) cap. For example, setting this to `30` means your application loop will average no more than thirty iterations per second.

	Setting this to `null` removes the limit entirely (in practice, this means your framerate will be capped by the target display's current refresh rate, known as 'vsync'; this [can also be disabled](render_throughput_and_latency.md#vsync) for a truly-unlimited framerate).

The cap is held *on average*. Iterations are scheduled at fixed intervals, so if one starts a little late (for example because the operating system woke the thread late, or because the previous frame's work overran), the next one starts correspondingly sooner to make up for it. Only up to one interval is made up this way: after a longer delay (e.g. while loading) the next iteration starts straight away and the loop then carries on at its normal rate, rather than running several iterations back-to-back to "catch up".

??? tip "Timing precision and CPU usage"
	Operating systems can only put a thread to sleep for whole milliseconds (and often wake it later than asked), so `IterateOnce()` sleeps until shortly before the next iteration is due and then busy-waits (spins) for the remainder; by default for up to 1ms per iteration. You can change this with the `FrameTimingPrecisionBusyWaitTime` property of the `LocalApplicationLoopCreationConfig` passed to `CreateLoop()`. Setting it to `TimeSpan.Zero` disables busy-waiting entirely, saving a little CPU time (and power, on battery-powered devices) at the cost of less evenly spaced frames. The average framerate is the same either way.

## Total Iterated Time

<span class="def-icon">:material-card-bulleted-outline:</span> `TotalIteratedTime`

:   Returns a `TimeSpan` that is the sum of every frame delta the loop has returned so far; i.e. how long the loop has been running, as measured by the loop itself.

	Because this value only advances when the loop is iterated, it is a good clock for anything that should stay in step with your application's simulation (e.g. animation phases, timed events, shader time inputs).

	This property is settable, meaning you can offset or rewind the clock as desired.

<span class="def-icon">:material-code-block-parentheses:</span> `ResetTotalIteratedTime()`

:   Sets `TotalIteratedTime` back to `TimeSpan.Zero`.

## Framerate Statistics

Every `ApplicationLoop` tracks its recent framerate (`FramesPerSecondRecentAverage`, `FramesPerSecondRecentMin`, `FramesPerSecondRecentMax`, and `FramesPerSecondLatest`) and the equivalent frame times (`FrameTimeRecentAverage`, `FrameTimeRecentMin`, `FrameTimeRecentMax`, and `FrameTimeLatest`). See [Measuring Framerate](measuring_framerate.md) for details, and for tips on measuring and displaying your application's framerate.

## Multiplexing Loops

Sometimes you may want certain subsystems of your application to tick at a different (usually lower) rate than your render loop; for example, stepping a physics simulation 30 times per second or sending network updates 10 times per second, whilst still rendering as fast as the display allows.

One way to achieve this is to create additional "sub-loops" with their own framerate caps, and poll them with `TryIterateOnce()` from inside your primary loop:

```csharp
var loop = factory.ApplicationLoopBuilder.CreateLoop();
var physicsLoop = factory.ApplicationLoopBuilder.CreateLoop(frameRateCapHz: 30);
var networkLoop = factory.ApplicationLoopBuilder.CreateLoop(frameRateCapHz: 10);

while (!loop.Input.UserQuitRequested) {
	var deltaTime = loop.IterateOnce().AsDeltaTime();

	if (physicsLoop.TryIterateOnce(out var physicsDelta)) {
		physicsWorld.Step(physicsDelta));
	}
	if (networkLoop.TryIterateOnce(out _)) {
		networkClient.SendStateUpdate();
	}

	UpdateWorld(deltaTime);
	
	renderer.Render();
}
```

Some things to note about this pattern:

* `TryIterateOnce()` never blocks, so the primary loop (and its `IterateOnce()` call) remains in charge of the overall frame pacing. Each sub-loop simply returns `true` whenever its next tick is due, and passes back the delta since *it* last returned `true`.
* Because each sub-loop is only polled once per primary iteration, it can tick *at most* once per frame. Its framerate cap should therefore be at or below the primary loop's framerate. 
* For the same reason, a sub-loop's ticks always land on whole frames. A cap that doesn't divide evenly into the primary loop's framerate is held on average by alternating between gaps of different whole numbers of frames (e.g. a cap of `60` polled at 144 FPS ticks alternately two and three frames apart).
* Sub-loops don't "catch up" on every missed tick: if a frame takes long enough that a sub-loop's interval elapses several times over, the sub-loop ticks once on that frame (with a correspondingly larger delta) and once more on the following frame, then carries on at its normal rate. If you need a strictly fixed timestep (e.g. for a deterministic physics simulation), accumulate the primary loop's delta yourself and step the simulation in a `while` loop instead.
* Because the sub-loops are created after the primary loop, they will not pump the system event queue (see below); all input is still gathered by the primary loop.

???+ tip "Multiple loops and IterationShouldPumpSystemEventQueue"
	When creating an `ApplicationLoop` with `CreateLoop(...)` you can optionally provide a config object and set its `IterationShouldPumpSystemEventQueue` property.
	
	By default, the value for `IterationShouldPumpSystemEventQueue` is `null`. If left as `null`: 
	
	* The first application loop you create(1) will be responsible for pumping the OS event queue, collecting application-wide input events, and making sure any active windows are not registered as "non-responsive" by the OS. 
	{ .annotate }
	
		1.	Technically this is actually the first *non-disposed* loop. Disposing all `ApplicationLoop`s and recreating them triggers this logic again each time. 
		
			If you're not disposing your loops until application shut-down this has the same outcome anyway.
	
	* Every *subsequent* loop you create will then forego these operations.
	
	
	Because input state is system/environment-wide, whenever any one loop iterates and updates the global input state that state will be updated/changed for *every* loop's `Input` view; this can actually result in lost input events between the iteration/tick of each individual loop, and you should generally try to avoid this scenario.

	The consequence is that the first loop you create should be the one you use as your "main" or "primary" loop with every other loop being created afterwards. If you want to break this rule, you must set the `IterationShouldPumpSystemEventQueue` property on each loop you create to make sure only one is created with a `true` value and all others are created with `false`.

	
	
