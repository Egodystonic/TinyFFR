// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Rendering.Local;

sealed partial class LocalRendererBuilder {
	readonly record struct ImportableSurfaceData(ResourceHandle<ImportableRenderSurface> Handle, XYPair<int> Dimensions, UIntPtr SurfaceHandle, UIntPtr TextureHandle, ImportableRenderSurfaceCapabilities Capabilities, bool ImagesStoreRowsTopToBottom);

	const string DefaultImportableRenderSurfaceName = "Unnamed Importable Render Surface";
	const string ImportableRenderSurfaceTextureNamePrefix = "Dynamic texture for ";
	const int ImportableSurfaceImageCount = 3;
	readonly ArrayPoolBackedMap<ResourceHandle<ImportableRenderSurface>, ImportableSurfaceData> _loadedImportableSurfaces = new();
	readonly LocalImportableRenderSurfaceImplProvider _importableRenderSurfaceImplProvider;
	readonly LocalImportableRenderSurfaceTextureImplProvider _importableRenderSurfaceTextureImplProvider;

	ImportableRenderSurfaceCapabilities QueryImportableRenderSurfaceCapabilities(ImportableRenderSurfaceImageHandleType imageHandleType) {
		ThrowIfThisIsDisposed();
		GetImportableSurfaceSupport((int) imageHandleType, out var supported, out var syncKind).ThrowIfFailure();
		if (!supported) return ImportableRenderSurfaceCapabilities.None;
		var result = new ImportableRenderSurfaceCapabilities(imageHandleType, (ImportableRenderSurfaceSyncKind) syncKind);
		if (!Enum.IsDefined(result.SyncKind)) return ImportableRenderSurfaceCapabilities.None;
		return result;
	}

	public ImportableRenderSurface? TryCreateImportableRenderSurface(in ImportableRenderSurfaceCreationConfig config) {
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		var capabilities = QueryImportableRenderSurfaceCapabilities(config.RequiredImageHandleType);
		if (!capabilities.IsSupported) return null;

		AllocateImportableSurface(
			(uint) config.Dimensions.X,
			(uint) config.Dimensions.Y,
			(int) config.RequiredImageHandleType,
			ImportableSurfaceImageCount,
			config.ImagesStoreRowsTopToBottom,
			out var surfaceHandle,
			out var textureHandle
		).ThrowIfFailure();

		_previousHandleId++;
		var handle = new ResourceHandle<ImportableRenderSurface>(_previousHandleId);
		_loadedImportableSurfaces.Add(handle, new(handle, config.Dimensions, surfaceHandle, textureHandle, capabilities, config.ImagesStoreRowsTopToBottom));
		_globals.StoreResourceNameOrDefaultIfEmpty(handle.Ident, config.Name, DefaultImportableRenderSurfaceName);
		var result = HandleToInstance(handle);
		_globals.DependencyTracker.RegisterOwnership(result, ImportableSurfaceTextureHandleToInstance(new ResourceHandle<Texture>(textureHandle)));
		return result;
	}

	internal ResourceHandle<ImportableRenderSurface>? TryGetImportableSurfaceOwningTexture(ResourceHandle<Texture> textureHandle) {
		foreach (var kvp in _loadedImportableSurfaces) {
			if (kvp.Value.TextureHandle == textureHandle.AsInteger) return kvp.Key;
		}
		return null;
	}

	public XYPair<int> GetDimensions(ResourceHandle<ImportableRenderSurface> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedImportableSurfaces[handle].Dimensions;
	}
	public ImportableRenderSurfaceCapabilities GetCapabilities(ResourceHandle<ImportableRenderSurface> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedImportableSurfaces[handle].Capabilities;
	}
	public int GetImageCount(ResourceHandle<ImportableRenderSurface> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return ImportableSurfaceImageCount;
	}
	public bool GetImagesStoreRowsTopToBottom(ResourceHandle<ImportableRenderSurface> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _loadedImportableSurfaces[handle].ImagesStoreRowsTopToBottom;
	}
	public Texture CreateDynamicTexture(ResourceHandle<ImportableRenderSurface> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return ImportableSurfaceTextureHandleToInstance(new ResourceHandle<Texture>(_loadedImportableSurfaces[handle].TextureHandle));
	}
	public void CopyDeviceUuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination) {
		ThrowIfThisOrHandleIsDisposed(handle);
		CopySharedSurfaceDeviceIds(destination, ImportableRenderSurfaceCapabilities.DeviceUuidLengthBytes, DeviceIdKind.DeviceUuid);
	}
	public void CopyDriverUuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination) {
		ThrowIfThisOrHandleIsDisposed(handle);
		CopySharedSurfaceDeviceIds(destination, ImportableRenderSurfaceCapabilities.DriverUuidLengthBytes, DeviceIdKind.DriverUuid);
	}
	public bool TryCopyDeviceLuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return CopySharedSurfaceDeviceIds(destination, ImportableRenderSurfaceCapabilities.DeviceLuidLengthBytes, DeviceIdKind.DeviceLuid);
	}
	public ImportableRenderSurfaceImage ExtractImage(ResourceHandle<ImportableRenderSurface> handle, int index) {
		ThrowIfThisOrHandleIsDisposed(handle);
		ThrowIfImportableSurfaceImageIndexIsInvalid(index);
		ExportImportableSurfaceImageHandles(_loadedImportableSurfaces[handle].SurfaceHandle, (uint) index, out var image, out var imageSize, out var dedicated, out var ready, out var released).ThrowIfFailure();
		return new ImportableRenderSurfaceImage(new ResourceHandle((nuint) image), (long) imageSize, dedicated, new ResourceHandle((nuint) ready), new ResourceHandle((nuint) released));
	}
	public void CloseExportedHandle(ResourceHandle<ImportableRenderSurface> handle, ResourceHandle exportedHandle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		if (exportedHandle.AsInteger == 0U) return;
		CloseImportableSurfaceHandle((int) _loadedImportableSurfaces[handle].Capabilities.ImageHandleType, (long) exportedHandle.AsInteger).ThrowIfFailure();
	}
	public bool TryAcquireNextImage(ResourceHandle<ImportableRenderSurface> handle, out int index, out bool mustWaitForRelease, out ulong timelineWaitValue, out ulong timelineSignalValue) {
		ThrowIfThisOrHandleIsDisposed(handle);
		TryAcquireImportableSurfaceImage(_loadedImportableSurfaces[handle].SurfaceHandle, out var nativeIndex, out var mustWait, out timelineWaitValue, out timelineSignalValue, out var acquired).ThrowIfFailure();
		index = acquired ? (int) nativeIndex : -1;
		mustWaitForRelease = acquired && mustWait;
		return acquired;
	}
	public void PresentImage(ResourceHandle<ImportableRenderSurface> handle, int index, bool producerSignalledReady) {
		ThrowIfThisOrHandleIsDisposed(handle);
		ThrowIfImportableSurfaceImageIndexIsInvalid(index);
		PresentImportableSurfaceImage(_loadedImportableSurfaces[handle].SurfaceHandle, (uint) index, producerSignalledReady).ThrowIfFailure();
	}

	internal void DebugProduceImportableSurfaceImage(ResourceHandle<ImportableRenderSurface> handle, int index, bool mustWaitForRelease, ulong timelineWaitValue, ulong timelineSignalValue, ColorVect firstHalfOfRows, ColorVect secondHalfOfRows) {
		ThrowIfThisOrHandleIsDisposed(handle);
		ThrowIfImportableSurfaceImageIndexIsInvalid(index);
		DebugProduceImportableSurfaceImage(
			_loadedImportableSurfaces[handle].SurfaceHandle,
			(uint) index,
			mustWaitForRelease,
			timelineWaitValue,
			timelineSignalValue,
			firstHalfOfRows.Red, firstHalfOfRows.Green, firstHalfOfRows.Blue, firstHalfOfRows.Alpha,
			secondHalfOfRows.Red, secondHalfOfRows.Green, secondHalfOfRows.Blue, secondHalfOfRows.Alpha
		).ThrowIfFailure();
	}

	enum DeviceIdKind { DeviceUuid, DriverUuid, DeviceLuid }
	static bool CopySharedSurfaceDeviceIds(Span<byte> destination, int requiredLength, DeviceIdKind kind) {
		if (destination.Length < requiredLength) {
			throw new ArgumentException($"Destination must be at least {requiredLength} bytes long.", nameof(destination));
		}
		Span<byte> deviceUuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DeviceUuidLengthBytes];
		Span<byte> driverUuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DriverUuidLengthBytes];
		Span<byte> deviceLuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DeviceLuidLengthBytes];
		GetSharedSurfaceDeviceIds(ref deviceUuid[0], ref driverUuid[0], ref deviceLuid[0], out var luidValid).ThrowIfFailure();
		var source = kind switch {
			DeviceIdKind.DeviceUuid => deviceUuid,
			DeviceIdKind.DriverUuid => driverUuid,
			_ => deviceLuid
		};
		source.CopyTo(destination);
		return kind != DeviceIdKind.DeviceLuid || luidValid;
	}

	static void ThrowIfImportableSurfaceImageIndexIsInvalid(int index) {
		if (index < 0 || index >= ImportableSurfaceImageCount) throw new ArgumentOutOfRangeException(nameof(index), index, $"Must be between 0 and {ImportableSurfaceImageCount - 1}.");
	}

	public string GetNameAsNewStringObject(ResourceHandle<ImportableRenderSurface> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetResourceName(handle.Ident, DefaultImportableRenderSurfaceName));
	}
	public int GetNameLength(ResourceHandle<ImportableRenderSurface> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetResourceName(handle.Ident, DefaultImportableRenderSurfaceName).Length;
	}
	public void CopyName(ResourceHandle<ImportableRenderSurface> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyResourceName(handle.Ident, DefaultImportableRenderSurfaceName, destinationBuffer);
	}

	internal string GetImportableSurfaceTextureNameAsNewStringObject(ResourceHandle<ImportableRenderSurface> handle) => ImportableRenderSurfaceTextureNamePrefix + GetNameAsNewStringObject(handle);
	internal int GetImportableSurfaceTextureNameLength(ResourceHandle<ImportableRenderSurface> handle) => ImportableRenderSurfaceTextureNamePrefix.Length + GetNameLength(handle);
	internal void CopyImportableSurfaceTextureName(ResourceHandle<ImportableRenderSurface> handle, Span<char> destinationBuffer) {
		ImportableRenderSurfaceTextureNamePrefix.CopyTo(destinationBuffer);
		CopyName(handle, destinationBuffer[ImportableRenderSurfaceTextureNamePrefix.Length..]);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	ImportableRenderSurface HandleToInstance(ResourceHandle<ImportableRenderSurface> h) => new(h, _importableRenderSurfaceImplProvider);
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	Texture ImportableSurfaceTextureHandleToInstance(ResourceHandle<Texture> h) => new(h, _importableRenderSurfaceTextureImplProvider);

	unsafe IndirectEnumerable<object, ImportableRenderSurface> IResourceDirectory<ImportableRenderSurface>.AllActiveInstances {
		get {
			static LocalRendererBuilder CastSelf(object self) => self as LocalRendererBuilder ?? throw new InvalidOperationException($"Enumeration invoked on {self?.GetType().Name}.");
			static int GetCount(object self) => CastSelf(self)._loadedImportableSurfaces.Count;
			static int GetVersion(object self) => CastSelf(self)._loadedImportableSurfaces.Version;
			static ImportableRenderSurface GetItem(object self, int index) => CastSelf(self).HandleToInstance(CastSelf(self)._loadedImportableSurfaces.GetPairAtIndex(index).Key);

			ThrowIfThisIsDisposed();
			return new(
				this,
				GetVersion(this),
				&GetCount,
				&GetVersion,
				&GetItem
			);
		}
	}
	bool IResourceDirectory<ImportableRenderSurface>.ResourceNameMatchIsMatching(ImportableRenderSurface resource, ReadOnlySpan<char> name, bool allowPartialMatch, StringComparison comparisonType) {
		var handle = resource.GetHandleWithoutDisposeCheck();
		ThrowIfThisOrHandleIsDisposed(handle);
		return allowPartialMatch
			? _globals.GetResourceName(handle.Ident, DefaultImportableRenderSurfaceName).Contains(name, comparisonType)
			: _globals.GetResourceName(handle.Ident, DefaultImportableRenderSurfaceName).Equals(name, comparisonType);
	}

	public bool IsDisposed(ResourceHandle<ImportableRenderSurface> handle) => _isDisposed || !_loadedImportableSurfaces.ContainsKey(handle);
	public unsafe void Dispose(ResourceHandle<ImportableRenderSurface> handle) {
		if (IsDisposed(handle)) return;
		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(HandleToInstance(handle));

		var data = _loadedImportableSurfaces[handle];
		_globals.DependencyTracker.DeregisterDependency(ImportableSurfaceTextureHandleToInstance(new ResourceHandle<Texture>(data.TextureHandle)), HandleToInstance(handle));
		DisposeImportableSurface(data.SurfaceHandle).ThrowIfFailure();
		LocalFrameSynchronizationManager.QueueResourceDisposal(_globals.PrimaryThreadStallingSupported, data.TextureHandle, &DisposeRenderTargetBuffer);
		_globals.DisposeResourceNameIfExists(handle.Ident);
		_loadedImportableSurfaces.Remove(handle);
	}

	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<ImportableRenderSurface> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(ImportableRenderSurface));

	#region Native Methods
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_importable_surface_support")]
	static extern InteropResult GetImportableSurfaceSupport(
		int handleType,
		out InteropBool outSupported,
		out int outSyncKind
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "get_shared_surface_device_ids")]
	static extern InteropResult GetSharedSurfaceDeviceIds(
		ref byte outDeviceUuid,
		ref byte outDriverUuid,
		ref byte outDeviceLuid,
		out InteropBool outLuidValid
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "allocate_importable_surface")]
	static extern InteropResult AllocateImportableSurface(
		uint width,
		uint height,
		int handleType,
		uint imageCount,
		InteropBool imagesStoreRowsTopToBottom,
		out UIntPtr outSurface,
		out UIntPtr outTexture
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "export_importable_surface_image_handles")]
	static extern InteropResult ExportImportableSurfaceImageHandles(
		UIntPtr surface,
		uint index,
		out long outImageHandle,
		out ulong outImageSizeBytes,
		out InteropBool outIsDedicatedAllocation,
		out long outReadyHandle,
		out long outReleasedHandle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "close_importable_surface_handle")]
	static extern InteropResult CloseImportableSurfaceHandle(
		int handleType,
		long handle
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "try_acquire_importable_surface_image")]
	static extern InteropResult TryAcquireImportableSurfaceImage(
		UIntPtr surface,
		out uint outIndex,
		out InteropBool outMustWaitForRelease,
		out ulong outTimelineWaitValue,
		out ulong outTimelineSignalValue,
		out InteropBool outAcquired
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "present_importable_surface_image")]
	static extern InteropResult PresentImportableSurfaceImage(
		UIntPtr surface,
		uint index,
		InteropBool producerSignalledReady
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "dispose_importable_surface")]
	static extern InteropResult DisposeImportableSurface(
		UIntPtr surface
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "debug_produce_importable_surface_image")]
	static extern InteropResult DebugProduceImportableSurfaceImage(
		UIntPtr surface,
		uint index,
		InteropBool mustWaitForRelease,
		ulong timelineWaitValue,
		ulong timelineSignalValue,
		float firstR, float firstG, float firstB, float firstA,
		float secondR, float secondG, float secondB, float secondA
	);
	#endregion
}
