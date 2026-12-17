// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

#if TFFR_TESTCOMMON_INCLUDE_INTEGRATIONS || TFFR_TESTCOMMON_INCLUDE_MODEL_VIEWER
using System;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR.Testing.ModelViewer;

interface IModelViewerTarget : IDisposable {
	LocalTinyFfrFactory Factory { get; }
	Renderer CreateMainRenderer(Scene scene, Camera camera, bool preferCpuRenderBuffer, int gpuSynchronizationFrameBufferCount);
	Renderer CreateOverlayRenderer(Scene scene, Camera camera);
	RendererCompositor CreateCompositor(bool preferCpuRenderBuffer);
}

sealed class WindowModelViewerTarget : IModelViewerTarget {
	readonly Window _window;

	public LocalTinyFfrFactory Factory { get; }

	public WindowModelViewerTarget(LocalTinyFfrFactory factory, Window window) {
		ArgumentNullException.ThrowIfNull(factory);
		Factory = factory;
		_window = window;
	}

	public Renderer CreateMainRenderer(Scene scene, Camera camera, bool preferCpuRenderBuffer, int gpuSynchronizationFrameBufferCount) {
		return Factory.RendererBuilder.CreateRenderer(scene, camera, _window, new RendererCreationConfig {
			GpuSynchronizationFrameBufferCount = gpuSynchronizationFrameBufferCount
		});
	}

	public Renderer CreateOverlayRenderer(Scene scene, Camera camera) {
		return Factory.RendererBuilder.CreateRenderer(scene, camera, _window, new RendererCreationConfig {
			GpuSynchronizationFrameBufferCount = -1
		});
	}

	public RendererCompositor CreateCompositor(bool preferCpuRenderBuffer) => Factory.RendererBuilder.CreateCompositor(_window);

	public void Dispose() { }
}

#if TFFR_TESTCOMMON_INCLUDE_INTEGRATIONS
sealed class BindableModelViewerTarget : IModelViewerTarget {
	public LocalTinyFfrFactory Factory { get; } = new(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true });

	public Renderer CreateMainRenderer(Scene scene, Camera camera, bool preferCpuRenderBuffer, int gpuSynchronizationFrameBufferCount) {
		return Factory.RendererBuilder.CreateBindableRenderer(scene, camera, Factory.ResourceAllocator, new BindableRendererCreationConfig {
			PreferCpuRenderBuffer = preferCpuRenderBuffer,
			GpuSynchronizationFrameBufferCount = gpuSynchronizationFrameBufferCount
		});
	}

	public Renderer CreateOverlayRenderer(Scene scene, Camera camera) {
		return Factory.RendererBuilder.CreateBindableRenderer(scene, camera, Factory.ResourceAllocator, new BindableRendererCreationConfig {
			GpuSynchronizationFrameBufferCount = -1
		});
	}

	public RendererCompositor CreateCompositor(bool preferCpuRenderBuffer) {
		return Factory.RendererBuilder.CreateBindableCompositor(new BindableRendererCompositorCreationConfig {
			PreferCpuRenderBuffer = preferCpuRenderBuffer
		});
	}

	public void Dispose() => Factory.Dispose();
}
#endif
#endif
