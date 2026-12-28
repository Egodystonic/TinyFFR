// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Diagnostics;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering;

namespace Egodystonic.TinyFFR;

[TestFixture, Explicit, IgnoredOnWeb("Needs a real desktop window to move, resize, minimize and close.")]
class LocalWindowEventTest {
	static readonly List<(Window Window, WindowEvent Event)> _functionPointerEvents = new();

	[SetUp]
	public void SetUpTest() => _functionPointerEvents.Clear();

	[TearDown]
	public void TearDownTest() => _functionPointerEvents.Clear();

	static void RecordViaFunctionPointer(Window window, WindowEvent windowEvent) => _functionPointerEvents.Add((window, windowEvent));

	[Test]
	public unsafe void Execute() {
		using var factory = new LocalTinyFfrFactory();
		var display = factory.DisplayDiscoverer.Primary ?? throw new InvalidOperationException("No display connected.");
		using var window = factory.WindowBuilder.CreateWindow(display, title: "Window Events", size: (640, 480));
		using var camera = factory.CameraBuilder.CreateCamera();
		using var scene = factory.SceneBuilder.CreateScene();
		scene.SetBackdrop(StandardColor.Black);
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, window);
		using var loop = factory.ApplicationLoopBuilder.CreateLoop(60);

		var delegateEvents = new List<WindowEvent>();
		window.SetEventHandler((w, e) => {
			Assert.AreEqual(window, w);
			delegateEvents.Add(e);
		});

		IterateFor(loop, renderer, TimeSpan.FromSeconds(0.5d));
		delegateEvents.Clear();
		window.Size = (800, 500);
		var resized = WaitForEvent(loop, renderer, delegateEvents, WindowEventType.Resized, TimeSpan.FromSeconds(3d));
		Assert.IsNotNull(resized, "No Resized event was received after setting the window's size.");
		Assert.AreEqual(window.Size, resized!.Value.NewSize);
		Assert.AreEqual(window.LogicalSize, resized.Value.NewLogicalSize);
		Assert.AreEqual(((IRenderTarget) window).ViewportDimensions, resized.Value.NewViewportDimensions);

		window.SetEventHandler(&RecordViaFunctionPointer);
		delegateEvents.Clear();
		window.Size = (700, 450);
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.Elapsed < TimeSpan.FromSeconds(3d) && !_functionPointerEvents.Exists(t => t.Event.Type == WindowEventType.Resized)) IterateOnce(loop, renderer);
		Assert.IsTrue(_functionPointerEvents.Exists(t => t.Event.Type == WindowEventType.Resized && t.Window == window), "Function pointer handler did not receive a Resized event.");
		Assert.AreEqual(0, delegateEvents.Count, "Replaced delegate handler still received events.");

		window.ClearEventHandler();
		_functionPointerEvents.Clear();
		window.Size = (640, 480);
		IterateFor(loop, renderer, TimeSpan.FromSeconds(1d));
		Assert.AreEqual(0, _functionPointerEvents.Count, "Cleared handler still received events.");

		Console.WriteLine("Interact with the window for 15 seconds (move, resize, minimize/restore, focus other windows, hover, try to close it). Events are logged below.");
		window.SetEventHandler((_, e) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {e}"));
		IterateFor(loop, renderer, TimeSpan.FromSeconds(15d));
	}

	static void IterateOnce(ApplicationLoop loop, Renderer renderer) {
		_ = loop.IterateOnce();
		renderer.Render();
	}

	static void IterateFor(ApplicationLoop loop, Renderer renderer, TimeSpan duration) {
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.Elapsed < duration) IterateOnce(loop, renderer);
	}

	static WindowEvent? WaitForEvent(ApplicationLoop loop, Renderer renderer, List<WindowEvent> events, WindowEventType type, TimeSpan timeout) {
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.Elapsed < timeout) {
			IterateOnce(loop, renderer);
			var index = events.FindLastIndex(e => e.Type == type);
			if (index >= 0) return events[index];
		}
		return null;
	}
}
