// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Rendering;
using static Egodystonic.TinyFFR.NoesisGui.Gpu.D3D11.D3D11Interop;

namespace Egodystonic.TinyFFR.NoesisGui.Gpu.D3D11;

sealed unsafe class D3D11NoesisDevice : INoesisGpuDevice {
	const uint KeyedMutexTimeoutMs = 1000u;
	nint _device;
	nint _device1;
	nint _context;
	readonly string? _sharedFramesUnavailableReason;
	bool _isDisposed;

	public Noesis.RenderDevice RenderDevice { get; }
	public bool ImagesStoreRowsTopToBottom => true;
	public string? SharedFramesUnavailableReason => _sharedFramesUnavailableReason;

	D3D11NoesisDevice(nint device, nint device1, nint context, string? sharedFramesUnavailableReason) {
		_device = device;
		_device1 = device1;
		_context = context;
		_sharedFramesUnavailableReason = sharedFramesUnavailableReason;
		RenderDevice = new Noesis.RenderDeviceD3D11(context, false);
	}

	public static D3D11NoesisDevice Create(NoesisGpuDeviceIds ids, string? surfaceUnavailableReason) {
		var sharedReason = surfaceUnavailableReason;
		var adapter = ids.Luid.Length == NoesisGpuDeviceIds.LuidLength ? FindAdapter(ids.Luid) : 0;
		if (adapter == 0) sharedReason ??= "no DXGI adapter matches the GPU TinyFFR is rendering with";

		nint device = 0, context = 0;
		int featureLevel;
		var hr = D3D11CreateDevice(adapter, adapter != 0 ? DriverTypeUnknown : DriverTypeHardware, 0, CreateDeviceBgraSupport, null, 0, SdkVersion, &device, &featureLevel, &context);
		Release(ref adapter);
		ThrowIfFailed(hr, "Creating the Direct3D 11 device for NoesisGUI");

		if (QueryInterface(device, IidD3D11Device1, out var device1) < 0) {
			device1 = 0;
			sharedReason ??= "the Direct3D 11 device does not support ID3D11Device1";
		}
		return new D3D11NoesisDevice(device, device1, context, sharedReason);
	}

	static nint FindAdapter(ReadOnlySpan<byte> luid) {
		nint factory;
		var iid = IidDxgiFactory1;
		if (CreateDxgiFactory1(&iid, &factory) < 0) return 0;
		var desc = stackalloc byte[AdapterDescSizeBytes];
		nint result = 0;
		for (var i = 0u; ; ++i) {
			if (EnumAdapters1(factory, i, out var adapter) < 0) break;
			var matches = GetDesc1(adapter, desc) >= 0 && new ReadOnlySpan<byte>(desc + AdapterDescLuidOffset, NoesisGpuDeviceIds.LuidLength).SequenceEqual(luid);
			if (matches) {
				result = adapter;
				break;
			}
			Release(ref adapter);
		}
		Release(ref factory);
		return result;
	}

	public void MakeCurrent() => ObjectDisposedException.ThrowIf(_isDisposed, this);

	public INoesisSharedFrameTarget? TryAttachShared(ImportableRenderSurface surface, out string? failureReason) {
		if (_sharedFramesUnavailableReason != null) {
			failureReason = _sharedFramesUnavailableReason;
			return null;
		}
		if (surface.Capabilities.ImageHandleType != ImportableRenderSurfaceImageHandleType.D3D11TextureNtHandle) {
			failureReason = $"the importable render surface uses {surface.Capabilities.ImageHandleType} images, which Direct3D 11 can not open";
			return null;
		}
		try {
			failureReason = null;
			return new D3D11SharedFrameTarget(_device, _device1, _context, surface);
		}
		catch (InvalidOperationException e) {
			failureReason = e.Message;
			return null;
		}
	}

	public INoesisCpuFrameTarget AttachCpu(XYPair<int> dimensions) => new D3D11CpuFrameTarget(_device, _context, dimensions);

	public void Dispose() {
		if (_isDisposed) return;
		try {
			RenderDevice.Dispose();
			Release(ref _device1);
			Release(ref _context);
			Release(ref _device);
		}
		finally {
			_isDisposed = true;
		}
	}

	internal static (nint Texture, nint View) CreateDepthStencil(nint device, XYPair<int> dimensions) {
		var desc = new D3D11Texture2DDesc {
			Width = (uint) dimensions.X,
			Height = (uint) dimensions.Y,
			MipLevels = 1,
			ArraySize = 1,
			Format = DxgiFormatD24UnormS8Uint,
			SampleCount = 1,
			Usage = UsageDefault,
			BindFlags = BindDepthStencil
		};
		ThrowIfFailed(CreateTexture2D(device, &desc, out var texture), "Creating the NoesisGUI depth-stencil texture");
		var hr = CreateDepthStencilView(device, texture, out var view);
		if (hr < 0) {
			Release(ref texture);
			ThrowIfFailed(hr, "Creating the NoesisGUI depth-stencil view");
		}
		return (texture, view);
	}

	internal static void RenderInto(nint context, nint renderTargetView, nint depthStencilView, XYPair<int> dimensions, Noesis.Renderer renderer) {
		renderer.RenderOffscreen();
		OMSetRenderTargets(context, renderTargetView, depthStencilView);
		RSSetViewport(context, dimensions);
		RSSetScissorRect(context, dimensions);
		ClearRenderTargetView(context, renderTargetView);
		ClearDepthStencilView(context, depthStencilView);
		renderer.Render();
		OMSetRenderTargets(context, 0, 0);
	}

	sealed class D3D11SharedFrameTarget : INoesisSharedFrameTarget {
		readonly ImportableRenderSurface _surface;
		readonly nint _context;
		readonly XYPair<int> _dimensions;
		readonly nint[] _textures;
		readonly nint[] _keyedMutexes;
		readonly nint[] _renderTargetViews;
		nint _depthStencilTexture;
		nint _depthStencilView;

		public D3D11SharedFrameTarget(nint device, nint device1, nint context, ImportableRenderSurface surface) {
			_surface = surface;
			_context = context;
			_dimensions = surface.Dimensions;
			var count = surface.ImageCount;
			_textures = new nint[count];
			_keyedMutexes = new nint[count];
			_renderTargetViews = new nint[count];
			try {
				for (var i = 0; i < count; ++i) {
					var image = surface.ExtractImage(i);
					int hr;
					try {
						hr = OpenSharedResource1(device1, (nint) image.ImageHandle.AsInteger, IidD3D11Texture2D, out _textures[i]);
					}
					finally {
						surface.CloseExportedHandle(image.ImageHandle);
					}
					ThrowIfFailed(hr, "Opening a shared surface image in Direct3D 11");
					ThrowIfFailed(QueryInterface(_textures[i], IidDxgiKeyedMutex, out _keyedMutexes[i]), "Querying a shared surface image's keyed mutex");
					ThrowIfFailed(CreateRenderTargetView(device, _textures[i], out _renderTargetViews[i]), "Creating a render target view for a shared surface image");
				}
				(_depthStencilTexture, _depthStencilView) = CreateDepthStencil(device, _dimensions);
			}
			catch {
				Dispose();
				throw;
			}
		}

		public bool TryRenderFrame(Noesis.Renderer renderer) {
			if (!_surface.TryAcquireNextImage(out var index, out _)) return false;
			if (AcquireSync(_keyedMutexes[index], ImportableRenderSurfaceCapabilities.ProducerKeyedMutexAcquireKey, KeyedMutexTimeoutMs) != 0) {
				_surface.PresentImage(index, false);
				return false;
			}
			try {
				RenderInto(_context, _renderTargetViews[index], _depthStencilView, _dimensions, renderer);
				Flush(_context);
			}
			catch {
				ReleaseSync(_keyedMutexes[index], ImportableRenderSurfaceCapabilities.ProducerKeyedMutexAcquireKey);
				_surface.PresentImage(index, false);
				throw;
			}
			ReleaseSync(_keyedMutexes[index], ImportableRenderSurfaceCapabilities.ProducerKeyedMutexReleaseKey);
			_surface.PresentImage(index, true);
			return true;
		}

		public void Dispose() {
			for (var i = 0; i < _textures.Length; ++i) {
				Release(ref _renderTargetViews[i]);
				Release(ref _keyedMutexes[i]);
				Release(ref _textures[i]);
			}
			Release(ref _depthStencilView);
			Release(ref _depthStencilTexture);
		}
	}

	sealed class D3D11CpuFrameTarget : INoesisCpuFrameTarget {
		readonly nint _context;
		readonly XYPair<int> _dimensions;
		nint _texture;
		nint _renderTargetView;
		nint _stagingTexture;
		nint _depthStencilTexture;
		nint _depthStencilView;

		public D3D11CpuFrameTarget(nint device, nint context, XYPair<int> dimensions) {
			_context = context;
			_dimensions = dimensions;
			try {
				var desc = new D3D11Texture2DDesc {
					Width = (uint) dimensions.X,
					Height = (uint) dimensions.Y,
					MipLevels = 1,
					ArraySize = 1,
					Format = DxgiFormatR8G8B8A8Unorm,
					SampleCount = 1,
					Usage = UsageDefault,
					BindFlags = BindRenderTarget | BindShaderResource
				};
				ThrowIfFailed(CreateTexture2D(device, &desc, out _texture), "Creating the NoesisGUI render target");
				ThrowIfFailed(CreateRenderTargetView(device, _texture, out _renderTargetView), "Creating the NoesisGUI render target view");
				desc.Usage = UsageStaging;
				desc.BindFlags = 0;
				desc.CpuAccessFlags = CpuAccessRead;
				ThrowIfFailed(CreateTexture2D(device, &desc, out _stagingTexture), "Creating the NoesisGUI staging texture");
				(_depthStencilTexture, _depthStencilView) = CreateDepthStencil(device, dimensions);
			}
			catch {
				Dispose();
				throw;
			}
		}

		public void RenderFrame(Noesis.Renderer renderer, Span<TexelRgba32> bottomRowFirstDestination) {
			RenderInto(_context, _renderTargetView, _depthStencilView, _dimensions, renderer);
			CopyResource(_context, _stagingTexture, _texture);
			D3D11MappedSubresource mapped;
			ThrowIfFailed(Map(_context, _stagingTexture, &mapped), "Reading back the NoesisGUI render target");
			try {
				var width = _dimensions.X;
				var height = _dimensions.Y;
				for (var y = 0; y < height; ++y) {
					var sourceRow = new ReadOnlySpan<TexelRgba32>((byte*) mapped.Data + (long) y * mapped.RowPitch, width);
					sourceRow.CopyTo(bottomRowFirstDestination.Slice((height - 1 - y) * width, width));
				}
			}
			finally {
				Unmap(_context, _stagingTexture);
			}
		}

		public void Dispose() {
			Release(ref _renderTargetView);
			Release(ref _texture);
			Release(ref _stagingTexture);
			Release(ref _depthStencilView);
			Release(ref _depthStencilTexture);
		}
	}
}
