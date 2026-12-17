// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.NoesisGui.Gpu;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.NoesisGui;

sealed class NoesisFrameSlot : IDisposable {
	readonly ImportableRenderSurface? _surface;
	readonly INoesisSharedFrameTarget? _sharedTarget;
	readonly Texture? _texture;
	readonly INoesisCpuFrameTarget? _cpuTarget;
	readonly IResourceAllocator? _allocator;
	readonly Memory<TexelRgba32> _cpuBuffer;
	bool _isDisposed;

	public XYPair<int> Dimensions { get; }
	public bool IsGpu => _sharedTarget != null;
	public bool HasPresented { get; private set; }
	public Texture DisplayTexture => _surface is { } surface ? surface.CreateDynamicTexture() : _texture!.Value;

	NoesisFrameSlot(XYPair<int> dimensions, ImportableRenderSurface surface, INoesisSharedFrameTarget sharedTarget) {
		Dimensions = dimensions;
		_surface = surface;
		_sharedTarget = sharedTarget;
	}

	NoesisFrameSlot(XYPair<int> dimensions, Texture texture, INoesisCpuFrameTarget cpuTarget, IResourceAllocator allocator, Memory<TexelRgba32> cpuBuffer) {
		Dimensions = dimensions;
		_texture = texture;
		_cpuTarget = cpuTarget;
		_allocator = allocator;
		_cpuBuffer = cpuBuffer;
	}

	public static NoesisFrameSlot ForSharedSurface(ImportableRenderSurface surface, INoesisSharedFrameTarget target) => new(surface.Dimensions, surface, target);

	public static NoesisFrameSlot ForCpuCopy(ITinyFfrFactory factory, INoesisGpuDevice device, XYPair<int> dimensions, ReadOnlySpan<char> name) {
		var allocator = factory.ResourceAllocator;
		var buffer = allocator.CreatePooledMemoryBuffer<TexelRgba32>(dimensions.Area);
		INoesisCpuFrameTarget? target = null;
		try {
			buffer.Span.Clear();
			target = device.AttachCpu(dimensions);
			var texture = factory.TextureBuilder.CreateTexture(
				(ReadOnlySpan<TexelRgba32>) buffer.Span,
				new TextureGenerationConfig { Dimensions = dimensions },
				new TextureCreationConfig {
					DataType = TextureDataType.LinearData,
					GenerateMipMaps = false,
					AllowsDynamicWrites = true,
					CompressionQuality = null,
					RenderingConfig = new(disableTextureRepeat: true, disableTexelBlending: false, Quality.Standard),
					Name = name
				}
			);
			return new(dimensions, texture, target, allocator, buffer);
		}
		catch {
			target?.Dispose();
			allocator.ReturnPooledMemoryBuffer(buffer);
			throw;
		}
	}

	public bool TryRender(Noesis.Renderer renderer) {
		if (_sharedTarget != null) {
			if (!_sharedTarget.TryRenderFrame(renderer)) return false;
		}
		else {
			_cpuTarget!.RenderFrame(renderer, _cpuBuffer.Span);
			_texture!.Value.OverwriteTexels((ReadOnlySpan<TexelRgba32>) _cpuBuffer.Span);
		}
		HasPresented = true;
		return true;
	}

	public void Dispose() {
		if (_isDisposed) return;
		_isDisposed = true;
		try {
			_sharedTarget?.Dispose();
			_cpuTarget?.Dispose();
		}
		finally {
			_surface?.Dispose();
			_texture?.Dispose();
			_allocator?.ReturnPooledMemoryBuffer(_cpuBuffer);
		}
	}
}
