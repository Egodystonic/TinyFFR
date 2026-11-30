// Created on 2026-11-30 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Diagnostics;
using Egodystonic.TinyFFR.Factory.Local;

namespace Egodystonic.TinyFFR.Rendering;

[TestFixture]
class ExportableRenderSurfaceTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	static LocalTinyFfrFactory CreateFactory() => new(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true });

	static ExportableRenderSurface CreateSurfaceOrIgnore(LocalTinyFfrFactory factory) {
		if (factory.RendererBuilder.TryCreateExportableRenderSurface((64, 64)) is not { } surface) {
			Assert.Ignore("Exportable render surfaces are not supported on this platform/device.");
			throw new UnreachableException();
		}
		return surface;
	}

	static void RenderToBuffer(LocalTinyFfrFactory factory) {
		using var scene = factory.SceneBuilder.CreateScene();
		using var camera = factory.CameraBuilder.CreateCamera();
		using var buffer = factory.RendererBuilder.CreateRenderOutputBuffer((64, 64));
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, buffer);
		renderer.RenderAndWaitForGpu();
	}

	[Test]
	public void ShouldBeSafeToRenderAfterDisposingCompositorThenSurface() {
		using var factory = CreateFactory();
		for (var i = 0; i < 3; ++i) {
			var surface = CreateSurfaceOrIgnore(factory);
			var compositor = factory.RendererBuilder.CreateCompositor(surface);
			compositor.Dispose();
			surface.Dispose();
			RenderToBuffer(factory);
		}
	}

	[Test]
	public void ShouldBeSafeToRenderAfterDisposingRendererThenSurface() {
		using var factory = CreateFactory();
		for (var i = 0; i < 3; ++i) {
			var surface = CreateSurfaceOrIgnore(factory);
			var scene = factory.SceneBuilder.CreateScene();
			var camera = factory.CameraBuilder.CreateCamera();
			var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, surface);
			renderer.Render();
			renderer.Dispose();
			surface.Dispose();
			camera.Dispose();
			scene.Dispose();
			RenderToBuffer(factory);
		}
	}

	[Test]
	public void ShouldBeSafeToDisposeFactoryWithLiveCompositorOnSurface() {
		var factory = CreateFactory();
		try {
			var surface = CreateSurfaceOrIgnore(factory);
			_ = factory.RendererBuilder.CreateCompositor(surface);
		}
		finally {
			factory.Dispose();
		}
	}
}
