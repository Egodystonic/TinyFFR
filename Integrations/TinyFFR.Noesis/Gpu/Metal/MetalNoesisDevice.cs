// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources;
using static Egodystonic.TinyFFR.NoesisGui.Gpu.Metal.ObjC;

namespace Egodystonic.TinyFFR.NoesisGui.Gpu.Metal;

sealed unsafe class MetalNoesisDevice : INoesisGpuDevice {
	nint _device;
	nint _commandQueue;
	readonly Noesis.RenderDeviceMTL _renderDevice;
	readonly string? _sharedFramesUnavailableReason;
	bool _isDisposed;

	public Noesis.RenderDevice RenderDevice => _renderDevice;
	public bool ImagesStoreRowsTopToBottom => true;
	public string? SharedFramesUnavailableReason => _sharedFramesUnavailableReason;

	MetalNoesisDevice(nint device, nint commandQueue, string? sharedFramesUnavailableReason) {
		_device = device;
		_commandQueue = commandQueue;
		_sharedFramesUnavailableReason = sharedFramesUnavailableReason;
		_renderDevice = new Noesis.RenderDeviceMTL(device, false);
	}

	public static MetalNoesisDevice Create(string? surfaceUnavailableReason) {
		var device = MtlCreateSystemDefaultDevice();
		if (device == 0) throw new InvalidOperationException("Could not create a Metal device for NoesisGUI.");
		var queue = Send(device, SelNewCommandQueue);
		if (queue == 0) {
			Release(ref device);
			throw new InvalidOperationException("Could not create a Metal command queue for NoesisGUI.");
		}
		return new MetalNoesisDevice(device, queue, surfaceUnavailableReason);
	}

	public void MakeCurrent() => ObjectDisposedException.ThrowIf(_isDisposed, this);

	public INoesisSharedFrameTarget? TryAttachShared(ImportableRenderSurface surface, out string? failureReason) {
		if (_sharedFramesUnavailableReason != null) {
			failureReason = _sharedFramesUnavailableReason;
			return null;
		}
		if (surface.Capabilities.ImageHandleType != ImportableRenderSurfaceImageHandleType.IOSurfaceRef) {
			failureReason = $"the importable render surface uses {surface.Capabilities.ImageHandleType} images, which Metal can not open";
			return null;
		}
		try {
			failureReason = null;
			return new MetalSharedFrameTarget(this, surface);
		}
		catch (InvalidOperationException e) {
			failureReason = e.Message;
			return null;
		}
	}

	public INoesisCpuFrameTarget AttachCpu(XYPair<int> dimensions) => new MetalCpuFrameTarget(this, dimensions);

	public void Dispose() {
		if (_isDisposed) return;
		try {
			_renderDevice.Dispose();
			Release(ref _commandQueue);
			Release(ref _device);
		}
		finally {
			_isDisposed = true;
		}
	}

	nint CreateTexture(nuint pixelFormat, XYPair<int> dimensions, nuint usage, nuint storageMode, nint ioSurface) {
		var descriptor = SendTexture2DDescriptor(pixelFormat, (nuint) dimensions.X, (nuint) dimensions.Y);
		if (descriptor == 0) throw new InvalidOperationException("Could not create a Metal texture descriptor for NoesisGUI.");
		SendVoidUInt(descriptor, SelSetUsage, usage);
		SendVoidUInt(descriptor, SelSetStorageMode, storageMode);
		var texture = ioSurface != 0 ? SendNewTextureWithIOSurface(_device, descriptor, ioSurface) : Send(_device, SelNewTextureWithDescriptor, descriptor);
		if (texture == 0) throw new InvalidOperationException("Could not create a Metal texture for NoesisGUI.");
		return texture;
	}

	nint CreateStencilTexture(XYPair<int> dimensions) => CreateTexture(PixelFormatStencil8, dimensions, TextureUsageRenderTarget, StorageModePrivate, 0);

	void EncodeRender(nint commandBuffer, nint colorTexture, nint stencilTexture, Noesis.Renderer renderer) {
		_renderDevice.SetOffscreenCommandBuffer(commandBuffer);
		renderer.RenderOffscreen();
		var passDescriptor = Send(ClassRenderPassDescriptor, SelRenderPassDescriptor);
		var colorAttachment = SendIndex(Send(passDescriptor, SelColorAttachments), SelObjectAtIndexedSubscript, 0);
		SendVoid(colorAttachment, SelSetTexture, colorTexture);
		SendVoidUInt(colorAttachment, SelSetLoadAction, LoadActionClear);
		SendVoidUInt(colorAttachment, SelSetStoreAction, StoreActionStore);
		SendVoidClearColor(colorAttachment, SelSetClearColor, default);
		var stencilAttachment = Send(passDescriptor, SelStencilAttachment);
		SendVoid(stencilAttachment, SelSetTexture, stencilTexture);
		SendVoidUInt(stencilAttachment, SelSetLoadAction, LoadActionClear);
		SendVoidUInt(stencilAttachment, SelSetStoreAction, StoreActionDontCare);
		SendVoidUInt32(stencilAttachment, SelSetClearStencil, 0u);
		var encoder = Send(commandBuffer, SelRenderCommandEncoderWithDescriptor, passDescriptor);
		if (encoder == 0) throw new InvalidOperationException("Could not create a Metal render command encoder for NoesisGUI.");
		_renderDevice.SetOnScreenEncoder(encoder, (uint) PixelFormatRgba8Unorm, (uint) PixelFormatStencil8, 1u);
		renderer.Render();
		SendVoid(encoder, SelEndEncoding);
	}

	sealed class MetalSharedFrameTarget : INoesisSharedFrameTarget {
		readonly MetalNoesisDevice _owner;
		readonly ImportableRenderSurface _surface;
		readonly nint[] _textures;
		readonly nint[] _events;
		readonly ResourceHandle[] _eventHandles;
		nint _stencilTexture;

		public MetalSharedFrameTarget(MetalNoesisDevice owner, ImportableRenderSurface surface) {
			_owner = owner;
			_surface = surface;
			var count = surface.ImageCount;
			_textures = new nint[count];
			_events = new nint[count];
			_eventHandles = new ResourceHandle[count];
			try {
				for (var i = 0; i < count; ++i) {
					var image = surface.ExtractImage(i);
					_eventHandles[i] = image.ReadySemaphoreHandle;
					_events[i] = (nint) image.ReadySemaphoreHandle.AsInteger;
					if (image.ReleasedSemaphoreHandle.AsInteger != 0) surface.CloseExportedHandle(image.ReleasedSemaphoreHandle);
					try {
						_textures[i] = owner.CreateTexture(PixelFormatRgba8Unorm, surface.Dimensions, TextureUsageRenderTarget | TextureUsageShaderRead, StorageModeShared, (nint) image.ImageHandle.AsInteger);
					}
					finally {
						surface.CloseExportedHandle(image.ImageHandle);
					}
				}
				_stencilTexture = owner.CreateStencilTexture(surface.Dimensions);
			}
			catch {
				Dispose();
				throw;
			}
		}

		public bool TryRenderFrame(Noesis.Renderer renderer) {
			if (!_surface.TryAcquireNextImage(out var index, out var waitValue, out var signalValue)) return false;
			var pool = AutoreleasePoolPush();
			try {
				var commandBuffer = Send(_owner._commandQueue, SelCommandBuffer);
				if (commandBuffer == 0) throw new InvalidOperationException("Could not create a Metal command buffer for NoesisGUI.");
				SendVoidEventValue(commandBuffer, SelEncodeWaitForEventValue, _events[index], waitValue);
				_owner.EncodeRender(commandBuffer, _textures[index], _stencilTexture, renderer);
				SendVoidEventValue(commandBuffer, SelEncodeSignalEventValue, _events[index], signalValue);
				SendVoid(commandBuffer, SelCommit);
			}
			catch {
				_surface.PresentImage(index, false);
				throw;
			}
			finally {
				AutoreleasePoolPop(pool);
			}
			_surface.PresentImage(index, true);
			return true;
		}

		public void Dispose() {
			for (var i = 0; i < _textures.Length; ++i) {
				Release(ref _textures[i]);
				if (_events[i] != 0) _surface.CloseExportedHandle(_eventHandles[i]);
				_events[i] = 0;
			}
			Release(ref _stencilTexture);
		}
	}

	sealed class MetalCpuFrameTarget : INoesisCpuFrameTarget {
		readonly MetalNoesisDevice _owner;
		readonly XYPair<int> _dimensions;
		nint _colorTexture;
		nint _stencilTexture;

		public MetalCpuFrameTarget(MetalNoesisDevice owner, XYPair<int> dimensions) {
			_owner = owner;
			_dimensions = dimensions;
			try {
				_colorTexture = owner.CreateTexture(PixelFormatRgba8Unorm, dimensions, TextureUsageRenderTarget | TextureUsageShaderRead, StorageModeShared, 0);
				_stencilTexture = owner.CreateStencilTexture(dimensions);
			}
			catch {
				Dispose();
				throw;
			}
		}

		public void RenderFrame(Noesis.Renderer renderer, Span<TexelRgba32> bottomRowFirstDestination) {
			var pool = AutoreleasePoolPush();
			try {
				var commandBuffer = Send(_owner._commandQueue, SelCommandBuffer);
				if (commandBuffer == 0) throw new InvalidOperationException("Could not create a Metal command buffer for NoesisGUI.");
				_owner.EncodeRender(commandBuffer, _colorTexture, _stencilTexture, renderer);
				SendVoid(commandBuffer, SelCommit);
				SendVoid(commandBuffer, SelWaitUntilCompleted);
			}
			finally {
				AutoreleasePoolPop(pool);
			}
			var width = _dimensions.X;
			var height = _dimensions.Y;
			fixed (TexelRgba32* destination = bottomRowFirstDestination) {
				for (var y = 0; y < height; ++y) {
					var region = new MtlRegion { X = 0, Y = (nuint) y, Z = 0, Width = (nuint) width, Height = 1, Depth = 1 };
					SendGetBytes(_colorTexture, destination + (long) (height - 1 - y) * width, (nuint) (width * 4), region);
				}
			}
		}

		public void Dispose() {
			Release(ref _colorTexture);
			Release(ref _stencilTexture);
		}
	}
}
