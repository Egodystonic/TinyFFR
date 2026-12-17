// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.Rendering;

/// <summary>
/// An <see cref="IResourceImplProvider{TResource}"/> for <see cref="ImportableRenderSurface"/> resources.
/// </summary>
public interface IImportableRenderSurfaceImplProvider : IDisposableResourceImplProvider<ImportableRenderSurface> {
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.Dimensions"/>.
	/// </summary>
	XYPair<int> GetDimensions(ResourceHandle<ImportableRenderSurface> handle);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.Capabilities"/>.
	/// </summary>
	ImportableRenderSurfaceCapabilities GetCapabilities(ResourceHandle<ImportableRenderSurface> handle);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.ImageCount"/>.
	/// </summary>
	int GetImageCount(ResourceHandle<ImportableRenderSurface> handle);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.ImagesStoreRowsTopToBottom"/>.
	/// </summary>
	bool GetImagesStoreRowsTopToBottom(ResourceHandle<ImportableRenderSurface> handle);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.CreateDynamicTexture"/>.
	/// </summary>
	Texture CreateDynamicTexture(ResourceHandle<ImportableRenderSurface> handle);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.CopyDeviceUuid"/>.
	/// </summary>
	void CopyDeviceUuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.CopyDriverUuid"/>.
	/// </summary>
	void CopyDriverUuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.TryCopyDeviceLuid"/>.
	/// </summary>
	bool TryCopyDeviceLuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.ExtractImage"/>.
	/// </summary>
	ImportableRenderSurfaceImage ExtractImage(ResourceHandle<ImportableRenderSurface> handle, int index);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.CloseExportedHandle"/>.
	/// </summary>
	void CloseExportedHandle(ResourceHandle<ImportableRenderSurface> handle, ResourceHandle exportedHandle);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.TryAcquireNextImage(out int, out bool)"/> and <see cref="ImportableRenderSurface.TryAcquireNextImage(out int, out ulong, out ulong)"/>.
	/// </summary>
	bool TryAcquireNextImage(ResourceHandle<ImportableRenderSurface> handle, out int index, out bool mustWaitForRelease, out ulong timelineWaitValue, out ulong timelineSignalValue);
	/// <summary>
	/// Invoked via <see cref="ImportableRenderSurface.PresentImage"/>.
	/// </summary>
	void PresentImage(ResourceHandle<ImportableRenderSurface> handle, int index, bool producerSignalledReady);
}
