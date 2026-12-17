// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.Rendering;

#pragma warning disable CA1027 // "These are not bitfield enums, they just happen to land on 1, 2, 4"
/// <summary>
/// Identifies the kind of operating system / graphics API handle through which an <see cref="ImportableRenderSurface"/> shares its images with the API that renders in to them.
/// </summary>
/// <remarks>
/// Each value is specific to one platform. Request the type your producer can import via <see cref="ImportableRenderSurfaceCreationConfig.RequiredImageHandleType"/>;
/// <see cref="IRendererBuilder.TryCreateImportableRenderSurface(in ImportableRenderSurfaceCreationConfig)"/> returns <see langword="null"/> if it is unavailable on the current platform or device.
/// </remarks>
public enum ImportableRenderSurfaceImageHandleType {
	/// <summary>
	/// No handle type; images can not be shared.
	/// </summary>
	None = 0,
	/// <summary>
	/// <b>Linux.</b> A Vulkan opaque POSIX file descriptor (<c>VK_EXTERNAL_MEMORY_HANDLE_TYPE_OPAQUE_FD_BIT</c>) referring to the memory of an RGBA8 image with optimal tiling.
	/// Synchronized with <see cref="ImportableRenderSurfaceSyncKind.VulkanOpaqueFileDescriptorSemaphores"/>.
	/// </summary>
	VulkanOpaqueFileDescriptor = ExportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor,
	/// <summary>
	/// <b>Windows.</b> An NT handle to a shared Direct3D 11 BGRA8 texture created with a DXGI keyed mutex (<c>D3D11_RESOURCE_MISC_SHARED_NTHANDLE | D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX</c>).
	/// Synchronized with <see cref="ImportableRenderSurfaceSyncKind.DxgiKeyedMutex"/>.
	/// </summary>
	D3D11TextureNtHandle = ExportableRenderSurfaceImageHandleType.D3D11TextureNtHandle,
	/// <summary>
	/// <b>macOS.</b> An <c>IOSurfaceRef</c> referring to an RGBA8 surface.
	/// Synchronized with <see cref="ImportableRenderSurfaceSyncKind.MetalSharedEventTimeline"/>.
	/// </summary>
	IOSurfaceRef = ExportableRenderSurfaceImageHandleType.IOSurfaceRef
}

/// <summary>
/// Identifies how the producer rendering in to an <see cref="ImportableRenderSurface"/> must synchronize its access to each image with TinyFFR's rendering backend.
/// </summary>
/// <remarks>
/// The sync kind is determined by the surface's <see cref="ImportableRenderSurfaceImageHandleType"/>; see <see cref="ImportableRenderSurface.Capabilities"/>.
/// </remarks>
public enum ImportableRenderSurfaceSyncKind {
	/// <summary>
	/// No synchronization; images can not be shared.
	/// </summary>
	None = 0,
	/// <summary>
	/// A pair of binary Vulkan semaphores per image, exported as opaque POSIX file descriptors.
	/// When <see cref="ImportableRenderSurface.TryAcquireNextImage(out int, out bool)"/> reports that the producer must wait for the image's release,
	/// the producer's GPU work waits on <see cref="ImportableRenderSurfaceImage.ReleasedSemaphoreHandle"/> before writing to it.
	/// When it has finished writing, it signals <see cref="ImportableRenderSurfaceImage.ReadySemaphoreHandle"/>.
	/// The image must be in the <c>VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL</c> layout (<c>GL_LAYOUT_TRANSFER_SRC_EXT</c> in OpenGL) whenever either semaphore is signalled.
	/// </summary>
	VulkanOpaqueFileDescriptorSemaphores = ExportableRenderSurfaceSyncKind.VulkanOpaqueFileDescriptorSemaphores,
	/// <summary>
	/// A DXGI keyed mutex on the shared texture itself. The producer acquires key <see cref="ImportableRenderSurfaceCapabilities.ProducerKeyedMutexAcquireKey"/>
	/// before writing to an acquired image, and releases it with key <see cref="ImportableRenderSurfaceCapabilities.ProducerKeyedMutexReleaseKey"/> when finished.
	/// </summary>
	DxgiKeyedMutex = ExportableRenderSurfaceSyncKind.DxgiKeyedMutex,
	/// <summary>
	/// A Metal <c>MTLSharedEvent</c> per image used as a timeline semaphore (exported as both <see cref="ImportableRenderSurfaceImage.ReadySemaphoreHandle"/> and
	/// <see cref="ImportableRenderSurfaceImage.ReleasedSemaphoreHandle"/>). Acquire images with
	/// <see cref="ImportableRenderSurface.TryAcquireNextImage(out int, out ulong, out ulong)"/>: the producer's GPU work waits for the event to reach
	/// the returned wait value before writing, and raises it to the returned signal value when it has finished writing.
	/// </summary>
	MetalSharedEventTimeline = ExportableRenderSurfaceSyncKind.MetalSharedEventTimeline
}
#pragma warning restore CA1027

/// <summary>
/// The OS/API handles exported for a single image of an <see cref="ImportableRenderSurface"/>; see <see cref="ImportableRenderSurface.ExtractImage"/>.
/// </summary>
/// <remarks>
/// The meaning and ownership of each handle depends on the owning surface's <see cref="ImportableRenderSurfaceImageHandleType"/> and <see cref="ImportableRenderSurfaceSyncKind"/>.
/// Handles that do not apply are <see langword="default"/>.
/// </remarks>
/// <param name="ImageHandle">The handle to the image's memory/texture/surface.</param>
/// <param name="ImageSizeBytes">The size of the image's underlying memory allocation, in bytes (needed when importing Vulkan memory).</param>
/// <param name="IsDedicatedAllocation">Whether the image's memory is a dedicated allocation. If <see langword="true"/>, importers must import it as one
/// (e.g. with <c>VkMemoryDedicatedAllocateInfo</c> in Vulkan, or by setting <c>GL_DEDICATED_MEMORY_OBJECT_EXT</c> on the memory object in OpenGL).</param>
/// <param name="ReadySemaphoreHandle">The handle to the semaphore the producer signals after writing to the image, if the sync kind uses one.</param>
/// <param name="ReleasedSemaphoreHandle">The handle to the semaphore the producer waits on before writing to the image, if the sync kind uses one.</param>
public readonly record struct ImportableRenderSurfaceImage(ResourceHandle ImageHandle, long ImageSizeBytes, bool IsDedicatedAllocation, ResourceHandle ReadySemaphoreHandle, ResourceHandle ReleasedSemaphoreHandle);

/// <summary>
/// Describes how an <see cref="ImportableRenderSurface"/> shares its images: the handle type and the matching synchronization mechanism.
/// </summary>
/// <param name="ImageHandleType">The kind of handle images are exported as.</param>
/// <param name="SyncKind">The synchronization mechanism producers must use.</param>
public readonly record struct ImportableRenderSurfaceCapabilities(ImportableRenderSurfaceImageHandleType ImageHandleType, ImportableRenderSurfaceSyncKind SyncKind) {
	/// <summary>
	/// The length, in bytes, of a device UUID as written by <see cref="ImportableRenderSurface.CopyDeviceUuid"/>: <c>16</c>.
	/// </summary>
	public const int DeviceUuidLengthBytes = ExportableRenderSurfaceCapabilities.DeviceUuidLengthBytes;
	/// <summary>
	/// The length, in bytes, of a driver UUID as written by <see cref="ImportableRenderSurface.CopyDriverUuid"/>: <c>16</c>.
	/// </summary>
	public const int DriverUuidLengthBytes = ExportableRenderSurfaceCapabilities.DriverUuidLengthBytes;
	/// <summary>
	/// The length, in bytes, of an adapter LUID as written by <see cref="ImportableRenderSurface.TryCopyDeviceLuid"/>: <c>8</c>.
	/// </summary>
	public const int DeviceLuidLengthBytes = ExportableRenderSurfaceCapabilities.DeviceLuidLengthBytes;
	/// <summary>
	/// For <see cref="ImportableRenderSurfaceSyncKind.DxgiKeyedMutex"/>, the key the producer acquires before writing to an acquired image: <c>0</c>.
	/// </summary>
	public const ulong ProducerKeyedMutexAcquireKey = 0UL;
	/// <summary>
	/// For <see cref="ImportableRenderSurfaceSyncKind.DxgiKeyedMutex"/>, the key the producer releases an acquired image with once it has finished writing to it: <c>1</c>.
	/// </summary>
	public const ulong ProducerKeyedMutexReleaseKey = 1UL;
	/// <summary>
	/// A value representing no support for importing images.
	/// </summary>
	public static ImportableRenderSurfaceCapabilities None { get; } = new(ImportableRenderSurfaceImageHandleType.None, ImportableRenderSurfaceSyncKind.None);

	/// <summary>
	/// <see langword="true"/> if both <see cref="ImageHandleType"/> and <see cref="SyncKind"/> are something other than <c>None</c>.
	/// </summary>
	public bool IsSupported => ImageHandleType != ImportableRenderSurfaceImageHandleType.None && SyncKind != ImportableRenderSurfaceSyncKind.None;
}

/// <summary>
/// Represents a small set of GPU images that another graphics API (the <i>producer</i>) renders in to, and that TinyFFR can then display as a <see cref="Texture"/>
/// without copying via the CPU. This is the inverse of an <see cref="ExportableRenderSurface"/>.
/// Created via the factory's <see cref="IRendererBuilder"/> (see <see cref="IRendererBuilder.TryCreateImportableRenderSurface(in ImportableRenderSurfaceCreationConfig)"/>).
/// </summary>
/// <remarks>
/// <para>
/// The producer imports every image once (see <see cref="ExtractImage"/>). Then, each time it has a new frame, it acquires an image
/// (<see cref="TryAcquireNextImage(out int, out bool)"/>), renders in to it, signals that it has finished via the surface's sync mechanism
/// (see <see cref="ImportableRenderSurfaceSyncKind"/>), and presents it (<see cref="PresentImage"/>).
/// </para>
/// <para>
/// TinyFFR copies the newest presented image in to the texture returned by <see cref="CreateDynamicTexture"/> on the GPU. That texture can be used anywhere
/// a <see cref="Texture"/> can be (e.g. in a material, or as a canvas image), and always shows the most recently presented frame.
/// </para>
/// <para>
/// The size of an importable surface is fixed. To change it, create a new surface (and switch to its texture once its first frame has been presented).
/// </para>
/// <para>
/// Most users do not need this type directly: integrations such as TinyFFR's NoesisGUI package use it automatically where possible.
/// </para>
/// </remarks>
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

	/// <summary>
	/// The pixel dimensions of this surface's images (and of the texture returned by <see cref="CreateDynamicTexture"/>). Fixed for the lifetime of the surface.
	/// </summary>
	public XYPair<int> Dimensions {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetDimensions(_handle);
	}

	/// <summary>
	/// The handle type and synchronization mechanism this surface's images are shared with.
	/// </summary>
	public ImportableRenderSurfaceCapabilities Capabilities {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetCapabilities(_handle);
	}

	/// <summary>
	/// The number of images the producer cycles through. Valid image indices are <c>0</c> to <c>ImageCount - 1</c>.
	/// </summary>
	public int ImageCount {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetImageCount(_handle);
	}

	/// <summary>
	/// Whether the producer stores the top row of each image first, as specified by <see cref="ImportableRenderSurfaceCreationConfig.ImagesStoreRowsTopToBottom"/>.
	/// </summary>
	public bool ImagesStoreRowsTopToBottom {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetImagesStoreRowsTopToBottom(_handle);
	}

	internal ImportableRenderSurface(ResourceHandle<ImportableRenderSurface> handle, IImportableRenderSurfaceImplProvider impl) {
		_handle = handle;
		_impl = impl;
	}

	/// <summary>
	/// Returns a <see cref="Texture"/> that always shows the newest image presented to this surface, for use as a material's texture input or anywhere else a texture is accepted.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Every call returns the same texture. It is owned by this surface: disposing it has no effect, and this surface can not be disposed whilst anything
	/// (e.g. a material) is still using it. It can not be written to via <see cref="Texture.OverwriteTexels{TTexel}(ReadOnlySpan{TTexel})"/>.
	/// </para>
	/// <para>
	/// Until the first image is presented, the texture is fully transparent black.
	/// </para>
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Texture CreateDynamicTexture() => Implementation.CreateDynamicTexture(_handle);

	/// <summary>
	/// Writes the UUID of the GPU TinyFFR renders with in to <paramref name="destination"/>.
	/// </summary>
	/// <remarks>
	/// Producers can compare this against their own device's UUID (e.g. Vulkan's <c>VkPhysicalDeviceIDProperties.deviceUUID</c>, or OpenGL's
	/// <c>GL_DEVICE_UUID_EXT</c>) to make sure they render with the same GPU. All zeroes are written when the platform does not provide a UUID.
	/// </remarks>
	/// <param name="destination">The span to write to. Must be at least <see cref="ImportableRenderSurfaceCapabilities.DeviceUuidLengthBytes"/> long.</param>
	/// <exception cref="ArgumentException">Thrown if <paramref name="destination"/> is too short.</exception>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CopyDeviceUuid(Span<byte> destination) => Implementation.CopyDeviceUuid(_handle, destination);
	/// <summary>
	/// Writes the UUID of the GPU driver TinyFFR renders with in to <paramref name="destination"/>.
	/// </summary>
	/// <remarks>
	/// Producers can compare this against their own driver's UUID (e.g. Vulkan's <c>VkPhysicalDeviceIDProperties.driverUUID</c>, or OpenGL's
	/// <c>GL_DRIVER_UUID_EXT</c>). Sharing memory via opaque file descriptors requires both the device and driver UUIDs to match.
	/// All zeroes are written when the platform does not provide a UUID.
	/// </remarks>
	/// <param name="destination">The span to write to. Must be at least <see cref="ImportableRenderSurfaceCapabilities.DriverUuidLengthBytes"/> long.</param>
	/// <exception cref="ArgumentException">Thrown if <paramref name="destination"/> is too short.</exception>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CopyDriverUuid(Span<byte> destination) => Implementation.CopyDriverUuid(_handle, destination);
	/// <summary>
	/// Writes the LUID of the graphics adapter TinyFFR renders with in to <paramref name="destination"/>, if the platform provides one (currently only Windows).
	/// </summary>
	/// <remarks>
	/// Producers can compare this against their own adapter's LUID (e.g. DXGI's <c>DXGI_ADAPTER_DESC1.AdapterLuid</c>) to make sure they render with the same adapter.
	/// </remarks>
	/// <param name="destination">The span to write to. Must be at least <see cref="ImportableRenderSurfaceCapabilities.DeviceLuidLengthBytes"/> long.</param>
	/// <returns><see langword="true"/> if a LUID was written; <see langword="false"/> if none is available.</returns>
	/// <exception cref="ArgumentException">Thrown if <paramref name="destination"/> is too short.</exception>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool TryCopyDeviceLuid(Span<byte> destination) => Implementation.TryCopyDeviceLuid(_handle, destination);

	/// <summary>
	/// Exports the handles the producer needs to import the image at <paramref name="index"/>.
	/// </summary>
	/// <remarks>
	/// Every call creates <i>new</i> handles, owned by the caller. Handles handed to an importer that takes ownership of them (e.g. Vulkan's
	/// <c>vkImportMemoryFdKHR</c> or OpenGL's <c>glImportMemoryFdEXT</c>, when the import succeeds) must not be closed again; all others must be closed via
	/// <see cref="CloseExportedHandle"/> once they are no longer needed (e.g. after Direct3D 11's <c>OpenSharedResource1</c> has opened the texture).
	/// </remarks>
	/// <param name="index">The index of the image, between <c>0</c> and <see cref="ImageCount"/><c> - 1</c>.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="index"/> is out of range.</exception>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public ImportableRenderSurfaceImage ExtractImage(int index) => Implementation.ExtractImage(_handle, index);
	/// <summary>
	/// Closes/releases a handle previously exported via <see cref="ExtractImage"/> that was not handed to an importer that takes ownership of it.
	/// </summary>
	/// <remarks>
	/// The handle is released in the way appropriate to this surface's <see cref="ImportableRenderSurfaceImageHandleType"/> (closing the file descriptor or NT handle,
	/// or releasing the retained Core Foundation object). <see langword="default"/> handles are ignored.
	/// </remarks>
	/// <param name="exportedHandle">The handle to close.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CloseExportedHandle(ResourceHandle exportedHandle) => Implementation.CloseExportedHandle(_handle, exportedHandle);

	/// <summary>
	/// Acquires an image for the producer to render its next frame in to, if one is available.
	/// </summary>
	/// <remarks>
	/// <para>
	/// TinyFFR does not use an acquired image again until it is given back via <see cref="PresentImage"/>, so every acquired image must eventually be presented
	/// (even if rendering it failed).
	/// </para>
	/// <para>
	/// Returns <see langword="false"/> when every image is either acquired already or presented and still waiting to be copied by TinyFFR. In that case, try again later
	/// (e.g. on the next frame).
	/// </para>
	/// <para>
	/// For the <see cref="ImportableRenderSurfaceSyncKind.MetalSharedEventTimeline"/> sync kind, use <see cref="TryAcquireNextImage(out int, out ulong, out ulong)"/> instead.
	/// </para>
	/// </remarks>
	/// <param name="index">The index of the acquired image, or <c>-1</c> if none was acquired.</param>
	/// <param name="mustWaitForRelease">For <see cref="ImportableRenderSurfaceSyncKind.VulkanOpaqueFileDescriptorSemaphores"/>, whether the producer's GPU work must
	/// wait on the image's <see cref="ImportableRenderSurfaceImage.ReleasedSemaphoreHandle"/> before writing to it. Ignore for every other sync kind.</param>
	/// <returns><see langword="true"/> if an image was acquired.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool TryAcquireNextImage(out int index, out bool mustWaitForRelease) => Implementation.TryAcquireNextImage(_handle, out index, out mustWaitForRelease, out _, out _);
	/// <summary>
	/// Acquires an image for the producer to render its next frame in to, if one is available, also outputting the timeline values needed for the
	/// <see cref="ImportableRenderSurfaceSyncKind.MetalSharedEventTimeline"/> sync kind.
	/// </summary>
	/// <remarks>
	/// See <see cref="TryAcquireNextImage(out int, out bool)"/>. For every sync kind other than <see cref="ImportableRenderSurfaceSyncKind.MetalSharedEventTimeline"/>, both
	/// timeline values are <c>0</c> and can be ignored.
	/// </remarks>
	/// <param name="index">The index of the acquired image, or <c>-1</c> if none was acquired.</param>
	/// <param name="timelineWaitValue">The value the image's shared event must reach before the producer's GPU work writes to the image.</param>
	/// <param name="timelineSignalValue">The value the producer's GPU work must raise the image's shared event to once it has finished writing to the image.</param>
	/// <returns><see langword="true"/> if an image was acquired.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public bool TryAcquireNextImage(out int index, out ulong timelineWaitValue, out ulong timelineSignalValue) => Implementation.TryAcquireNextImage(_handle, out index, out _, out timelineWaitValue, out timelineSignalValue);
	/// <summary>
	/// Gives back an image acquired via <c>TryAcquireNextImage()</c>, either presenting it as the newest frame or discarding it.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Pass <paramref name="producerSignalledReady"/> as <see langword="true"/> once the producer has submitted its rendering and performed its side of the synchronization
	/// (e.g. signalled the ready semaphore). TinyFFR then copies the image in to the texture returned by <see cref="CreateDynamicTexture"/> on the GPU, once it is ready.
	/// If several images are presented before TinyFFR copies any of them, only the newest is copied and the others are discarded.
	/// </para>
	/// <para>
	/// Pass <see langword="false"/> if the producer did not perform its side of the synchronization (e.g. because rendering failed), so that TinyFFR doesn't wait for a signal
	/// that will never arrive. The image is then simply made available to acquire again.
	/// </para>
	/// </remarks>
	/// <param name="index">The index of the image being given back.</param>
	/// <param name="producerSignalledReady">Whether the producer rendered the image and signalled it ready through its sync mechanism.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="index"/> is out of range.</exception>
	/// <exception cref="InvalidOperationException">Thrown if the image at <paramref name="index"/> is not currently acquired.</exception>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void PresentImage(int index, bool producerSignalledReady) => Implementation.PresentImage(_handle, index, producerSignalledReady);

	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public string GetNameAsNewStringObject() => Implementation.GetNameAsNewStringObject(_handle);
	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public int GetNameLength() => Implementation.GetNameLength(_handle);
	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CopyName(Span<char> destinationBuffer) => Implementation.CopyName(_handle, destinationBuffer);

	static ImportableRenderSurface IResource<ImportableRenderSurface>.CreateFromHandleAndImpl(ResourceHandle<ImportableRenderSurface> handle, IResourceImplProvider impl) {
		return new ImportableRenderSurface(handle, impl as IImportableRenderSurfaceImplProvider ?? throw new InvalidOperationException($"Impl was '{impl}'."));
	}
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal ResourceHandle<ImportableRenderSurface> GetHandleWithoutDisposeCheck() => _handle;
	ResourceHandle<ImportableRenderSurface> IResource<ImportableRenderSurface>.GetHandleWithoutDisposeCheck() => GetHandleWithoutDisposeCheck();

	#region Disposal
	/// <inheritdoc/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Dispose() => Implementation.Dispose(_handle);

	internal bool IsDisposed {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.IsDisposed(_handle);
	}
	#endregion

	/// <inheritdoc/>
	public override string ToString() => $"Importable Render Surface {(IsDisposed ? "(Disposed)" : $"\"{GetNameAsNewStringObject()}\"")}";

	#region Equality
	/// <inheritdoc/>
	public bool Equals(ImportableRenderSurface other) => _handle == other._handle && ReferenceEquals(_impl, other._impl);
	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is ImportableRenderSurface other && Equals(other);
	/// <inheritdoc/>
	public override int GetHashCode() => HashCode.Combine(_handle, _impl);
	/// <see cref="Equals(ImportableRenderSurface)"/>
	public static bool operator ==(ImportableRenderSurface left, ImportableRenderSurface right) => left.Equals(right);
	/// <see cref="Equals(ImportableRenderSurface)"/>
	public static bool operator !=(ImportableRenderSurface left, ImportableRenderSurface right) => !left.Equals(right);
	#endregion
}
