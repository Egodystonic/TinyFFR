// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Runtime.InteropServices;

namespace Egodystonic.TinyFFR.NoesisGui.Gpu.D3D11;

[StructLayout(LayoutKind.Sequential)]
struct D3D11Texture2DDesc {
	public uint Width;
	public uint Height;
	public uint MipLevels;
	public uint ArraySize;
	public uint Format;
	public uint SampleCount;
	public uint SampleQuality;
	public uint Usage;
	public uint BindFlags;
	public uint CpuAccessFlags;
	public uint MiscFlags;
}

[StructLayout(LayoutKind.Sequential)]
struct D3D11Viewport {
	public float TopLeftX;
	public float TopLeftY;
	public float Width;
	public float Height;
	public float MinDepth;
	public float MaxDepth;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct D3D11MappedSubresource {
	public void* Data;
	public uint RowPitch;
	public uint DepthPitch;
}

static unsafe class D3D11Interop {
	public const uint DxgiFormatR8G8B8A8Unorm = 28;
	public const uint DxgiFormatB8G8R8A8Unorm = 87;
	public const uint DxgiFormatD24UnormS8Uint = 45;
	public const uint UsageDefault = 0;
	public const uint UsageStaging = 3;
	public const uint BindShaderResource = 0x8;
	public const uint BindRenderTarget = 0x20;
	public const uint BindDepthStencil = 0x40;
	public const uint CpuAccessRead = 0x20000;
	public const uint CreateDeviceBgraSupport = 0x20;
	public const int DriverTypeUnknown = 0;
	public const int DriverTypeHardware = 1;
	public const uint SdkVersion = 7;
	public const int MapRead = 1;
	public const uint ClearDepth = 0x1;
	public const uint ClearStencil = 0x2;
	public const int DxgiErrorNotFound = unchecked((int) 0x887A0002);
	public const int AdapterDescSizeBytes = 312;
	public const int AdapterDescLuidOffset = 296;

	public static readonly Guid IidDxgiFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
	public static readonly Guid IidD3D11Device1 = new("a04bfb29-08ef-43d6-a49c-a9bdbdcbe686");
	public static readonly Guid IidD3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
	public static readonly Guid IidDxgiKeyedMutex = new("9d8e1289-d7b3-465f-8126-250e349af85d");

	[DllImport("dxgi.dll", EntryPoint = "CreateDXGIFactory1")]
	public static extern int CreateDxgiFactory1(Guid* riid, nint* factory);

	[DllImport("d3d11.dll", EntryPoint = "D3D11CreateDevice")]
	public static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags, int* featureLevels, uint featureLevelCount, uint sdkVersion, nint* device, int* featureLevel, nint* immediateContext);

	static nint Slot(nint obj, int index) => (*(nint**) obj)[index];

	public static int QueryInterface(nint obj, Guid iid, out nint result) {
		nint r = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>) Slot(obj, 0))(obj, &iid, &r);
		result = r;
		return hr;
	}
	public static void Release(ref nint obj) {
		if (obj == 0) return;
		((delegate* unmanaged[Stdcall]<nint, uint>) Slot(obj, 2))(obj);
		obj = 0;
	}

	public static int EnumAdapters1(nint factory, uint index, out nint adapter) {
		nint r = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>) Slot(factory, 12))(factory, index, &r);
		adapter = r;
		return hr;
	}
	public static int GetDesc1(nint adapter, byte* desc) => ((delegate* unmanaged[Stdcall]<nint, byte*, int>) Slot(adapter, 10))(adapter, desc);

	public static int CreateTexture2D(nint device, D3D11Texture2DDesc* desc, out nint texture) {
		nint r = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, D3D11Texture2DDesc*, nint, nint*, int>) Slot(device, 5))(device, desc, 0, &r);
		texture = r;
		return hr;
	}
	public static int CreateRenderTargetView(nint device, nint resource, out nint view) {
		nint r = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>) Slot(device, 9))(device, resource, 0, &r);
		view = r;
		return hr;
	}
	public static int CreateDepthStencilView(nint device, nint resource, out nint view) {
		nint r = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>) Slot(device, 10))(device, resource, 0, &r);
		view = r;
		return hr;
	}
	public static int OpenSharedResource1(nint device1, nint handle, Guid iid, out nint resource) {
		nint r = 0;
		var hr = ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>) Slot(device1, 48))(device1, handle, &iid, &r);
		resource = r;
		return hr;
	}

	public static int Map(nint context, nint resource, D3D11MappedSubresource* mapped) => ((delegate* unmanaged[Stdcall]<nint, nint, uint, int, uint, D3D11MappedSubresource*, int>) Slot(context, 14))(context, resource, 0, MapRead, 0, mapped);
	public static void Unmap(nint context, nint resource) => ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>) Slot(context, 15))(context, resource, 0);
	public static void OMSetRenderTargets(nint context, nint renderTargetView, nint depthStencilView) {
		var rtv = renderTargetView;
		((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>) Slot(context, 33))(context, rtv == 0 ? 0u : 1u, rtv == 0 ? null : &rtv, depthStencilView);
	}
	public static void RSSetViewport(nint context, XYPair<int> dimensions) {
		var viewport = new D3D11Viewport { Width = dimensions.X, Height = dimensions.Y, MaxDepth = 1f };
		((delegate* unmanaged[Stdcall]<nint, uint, D3D11Viewport*, void>) Slot(context, 44))(context, 1u, &viewport);
	}
	public static void RSSetScissorRect(nint context, XYPair<int> dimensions) {
		var rect = stackalloc int[] { 0, 0, dimensions.X, dimensions.Y };
		((delegate* unmanaged[Stdcall]<nint, uint, int*, void>) Slot(context, 45))(context, 1u, rect);
	}
	public static void CopyResource(nint context, nint destination, nint source) => ((delegate* unmanaged[Stdcall]<nint, nint, nint, void>) Slot(context, 47))(context, destination, source);
	public static void ClearRenderTargetView(nint context, nint view) {
		var color = stackalloc float[4];
		((delegate* unmanaged[Stdcall]<nint, nint, float*, void>) Slot(context, 50))(context, view, color);
	}
	public static void ClearDepthStencilView(nint context, nint view) => ((delegate* unmanaged[Stdcall]<nint, nint, uint, float, byte, void>) Slot(context, 53))(context, view, ClearDepth | ClearStencil, 1f, 0);
	public static void Flush(nint context) => ((delegate* unmanaged[Stdcall]<nint, void>) Slot(context, 111))(context);

	public static int AcquireSync(nint keyedMutex, ulong key, uint timeoutMs) => ((delegate* unmanaged[Stdcall]<nint, ulong, uint, int>) Slot(keyedMutex, 8))(keyedMutex, key, timeoutMs);
	public static int ReleaseSync(nint keyedMutex, ulong key) => ((delegate* unmanaged[Stdcall]<nint, ulong, int>) Slot(keyedMutex, 9))(keyedMutex, key);

	public static void ThrowIfFailed(int hr, string operation) {
		if (hr < 0) throw new InvalidOperationException($"{operation} failed (HRESULT 0x{hr:X8})");
	}
}
