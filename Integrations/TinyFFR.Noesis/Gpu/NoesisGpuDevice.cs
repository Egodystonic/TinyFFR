// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.NoesisGui.Gpu.D3D11;
using Egodystonic.TinyFFR.NoesisGui.Gpu.Gl;
using Egodystonic.TinyFFR.NoesisGui.Gpu.Metal;
using Egodystonic.TinyFFR.Rendering;

namespace Egodystonic.TinyFFR.NoesisGui.Gpu;

interface INoesisGpuDevice : IDisposable {
	Noesis.RenderDevice RenderDevice { get; }
	bool ImagesStoreRowsTopToBottom { get; }
	string? SharedFramesUnavailableReason { get; }
	void MakeCurrent();
	INoesisSharedFrameTarget? TryAttachShared(ImportableRenderSurface surface, out string? failureReason);
	INoesisCpuFrameTarget AttachCpu(XYPair<int> dimensions);
}

interface INoesisSharedFrameTarget : IDisposable {
	bool TryRenderFrame(Noesis.Renderer renderer);
}

interface INoesisCpuFrameTarget : IDisposable {
	void RenderFrame(Noesis.Renderer renderer, Span<TexelRgba32> bottomRowFirstDestination);
}

readonly struct NoesisGpuDeviceIds {
	public const int UuidLength = 16;
	public const int LuidLength = 8;
	readonly byte[]? _deviceUuid;
	readonly byte[]? _driverUuid;
	readonly byte[]? _luid;

	public bool HasIds => _deviceUuid != null;
	public ReadOnlySpan<byte> DeviceUuid => _deviceUuid;
	public ReadOnlySpan<byte> DriverUuid => _driverUuid;
	public ReadOnlySpan<byte> Luid => _luid;

	NoesisGpuDeviceIds(byte[] deviceUuid, byte[] driverUuid, byte[]? luid) {
		_deviceUuid = deviceUuid;
		_driverUuid = driverUuid;
		_luid = luid;
	}

	public static NoesisGpuDeviceIds FromSurface(ImportableRenderSurface surface) {
		var deviceUuid = new byte[UuidLength];
		var driverUuid = new byte[UuidLength];
		var luid = new byte[LuidLength];
		surface.CopyDeviceUuid(deviceUuid);
		surface.CopyDriverUuid(driverUuid);
		return new(deviceUuid, driverUuid, surface.TryCopyDeviceLuid(luid) ? luid : null);
	}
}

static class NoesisGpuDevices {
	public static INoesisGpuDevice Create(NoesisGpuDeviceIds ids, string? surfaceUnavailableReason) {
		if (OperatingSystem.IsWindows()) return D3D11NoesisDevice.Create(ids, surfaceUnavailableReason);
		if (OperatingSystem.IsMacOS()) return MetalNoesisDevice.Create(surfaceUnavailableReason);
		if (OperatingSystem.IsLinux()) return GlNoesisDevice.Create(ids, surfaceUnavailableReason);
		throw new PlatformNotSupportedException("NoesisGUI integration is supported on Windows, macOS and Linux only.");
	}
}
