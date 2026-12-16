// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.Rendering;

#pragma warning disable CA1027 // "These are not bitfield enums, they just happen to land on 1, 2, 4"
public enum ImportableRenderSurfaceImageHandleType {
	None = 0,
	VulkanOpaqueFileDescriptor = ExportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor,
	D3D11TextureNtHandle = ExportableRenderSurfaceImageHandleType.D3D11TextureNtHandle,
	IOSurfaceRef = ExportableRenderSurfaceImageHandleType.IOSurfaceRef
}

public enum ImportableRenderSurfaceSyncKind {
	None = 0,
	VulkanOpaqueFileDescriptorSemaphores = ExportableRenderSurfaceSyncKind.VulkanOpaqueFileDescriptorSemaphores,
	DxgiKeyedMutex = ExportableRenderSurfaceSyncKind.DxgiKeyedMutex,
	MetalSharedEventTimeline = ExportableRenderSurfaceSyncKind.MetalSharedEventTimeline
}
#pragma warning restore CA1027

public readonly record struct ImportableRenderSurfaceImage(ResourceHandle ImageHandle, long ImageSizeBytes, bool IsDedicatedAllocation, ResourceHandle ReadySemaphoreHandle, ResourceHandle ReleasedSemaphoreHandle);

public readonly record struct ImportableRenderSurfaceCapabilities(ImportableRenderSurfaceImageHandleType ImageHandleType, ImportableRenderSurfaceSyncKind SyncKind) {
	public const int DeviceUuidLengthBytes = ExportableRenderSurfaceCapabilities.DeviceUuidLengthBytes;
	public const int DriverUuidLengthBytes = ExportableRenderSurfaceCapabilities.DriverUuidLengthBytes;
	public const int DeviceLuidLengthBytes = ExportableRenderSurfaceCapabilities.DeviceLuidLengthBytes;
	public const ulong ProducerKeyedMutexAcquireKey = 0UL;
	public const ulong ProducerKeyedMutexReleaseKey = 1UL;
	public static ImportableRenderSurfaceCapabilities None { get; } = new(ImportableRenderSurfaceImageHandleType.None, ImportableRenderSurfaceSyncKind.None);

	public bool IsSupported => ImageHandleType != ImportableRenderSurfaceImageHandleType.None && SyncKind != ImportableRenderSurfaceSyncKind.None;
}

public readonly struct ImportableRenderSurface : IDisposableResource<ImportableRenderSurface, IImportableRenderSurfaceImplProvider> {
	readonly ResourceHandle<ImportableRenderSurface> _handle;
	readonly IImportableRenderSurfaceImplProvider _impl;

	internal ResourceHandle<ImportableRenderSurface> Handle => IsDisposed ? throw new ObjectDisposedException(nameof(ImportableRenderSurface)) : _handle;
	internal IImportableRenderSurfaceImplProvider Implementation => _impl ?? throw InvalidObjectException.InvalidDefault<ImportableRenderSurface>();

	IImportableRenderSurfaceImplProvider IResource<ImportableRenderSurface, IImportableRenderSurfaceImplProvider>.Implementation => Implementation;
	ResourceHandle<ImportableRenderSurface> IResource<ImportableRenderSurface>.Handle => Handle;
	ResourceIdent IResource.Ident => Handle.Ident;
	IResourceImplProvider IResource.Implementation => Implementation;
	ResourceStub IResource.AsStub => new(Handle.Ident, Implementation);

	public XYPair<int> Dimensions {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetDimensions(_handle);
	}

	public ImportableRenderSurfaceCapabilities Capabilities {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetCapabilities(_handle);
	}

	public int ImageCount {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetImageCount(_handle);
	}

	public bool ImagesStoreRowsTopToBottom {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetImagesStoreRowsTopToBottom(_handle);
	}

	internal ImportableRenderSurface(ResourceHandle<ImportableRenderSurface> handle, IImportableRenderSurfaceImplProvider impl) {
		_handle = handle;
		_impl = impl;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Texture CreateDynamicTexture() => Implementation.CreateDynamicTexture(_handle);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CopyDeviceUuid(Span<byte> destination) => Implementation.CopyDeviceUuid(_handle, destination);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CopyDriverUuid(Span<byte> destination) => Implementation.CopyDriverUuid(_handle, destination);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool TryCopyDeviceLuid(Span<byte> destination) => Implementation.TryCopyDeviceLuid(_handle, destination);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public ImportableRenderSurfaceImage ExtractImage(int index) => Implementation.ExtractImage(_handle, index);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CloseExportedHandle(ResourceHandle exportedHandle) => Implementation.CloseExportedHandle(_handle, exportedHandle);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool TryAcquireNextImage(out int index, out bool mustWaitForRelease) => Implementation.TryAcquireNextImage(_handle, out index, out mustWaitForRelease, out _, out _);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool TryAcquireNextImage(out int index, out ulong timelineWaitValue, out ulong timelineSignalValue) => Implementation.TryAcquireNextImage(_handle, out index, out _, out timelineWaitValue, out timelineSignalValue);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void PresentImage(int index, bool producerSignalledReady) => Implementation.PresentImage(_handle, index, producerSignalledReady);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public string GetNameAsNewStringObject() => Implementation.GetNameAsNewStringObject(_handle);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public int GetNameLength() => Implementation.GetNameLength(_handle);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CopyName(Span<char> destinationBuffer) => Implementation.CopyName(_handle, destinationBuffer);

	static ImportableRenderSurface IResource<ImportableRenderSurface>.CreateFromHandleAndImpl(ResourceHandle<ImportableRenderSurface> handle, IResourceImplProvider impl) {
		return new ImportableRenderSurface(handle, impl as IImportableRenderSurfaceImplProvider ?? throw new InvalidOperationException($"Impl was '{impl}'."));
	}
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal ResourceHandle<ImportableRenderSurface> GetHandleWithoutDisposeCheck() => _handle;
	ResourceHandle<ImportableRenderSurface> IResource<ImportableRenderSurface>.GetHandleWithoutDisposeCheck() => GetHandleWithoutDisposeCheck();

	#region Disposal
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Dispose() => Implementation.Dispose(_handle);

	internal bool IsDisposed {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.IsDisposed(_handle);
	}
	#endregion

	public override string ToString() => $"Importable Render Surface {(IsDisposed ? "(Disposed)" : $"\"{GetNameAsNewStringObject()}\"")}";

	#region Equality
	public bool Equals(ImportableRenderSurface other) => _handle == other._handle && ReferenceEquals(_impl, other._impl);
	public override bool Equals(object? obj) => obj is ImportableRenderSurface other && Equals(other);
	public override int GetHashCode() => HashCode.Combine(_handle, _impl);
	public static bool operator ==(ImportableRenderSurface left, ImportableRenderSurface right) => left.Equals(right);
	public static bool operator !=(ImportableRenderSurface left, ImportableRenderSurface right) => !left.Equals(right);
	#endregion
}
