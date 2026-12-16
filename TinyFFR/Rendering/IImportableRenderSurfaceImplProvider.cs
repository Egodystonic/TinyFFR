// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.Rendering;

public interface IImportableRenderSurfaceImplProvider : IDisposableResourceImplProvider<ImportableRenderSurface> {
	XYPair<int> GetDimensions(ResourceHandle<ImportableRenderSurface> handle);
	ImportableRenderSurfaceCapabilities GetCapabilities(ResourceHandle<ImportableRenderSurface> handle);
	int GetImageCount(ResourceHandle<ImportableRenderSurface> handle);
	bool GetImagesStoreRowsTopToBottom(ResourceHandle<ImportableRenderSurface> handle);
	Texture CreateDynamicTexture(ResourceHandle<ImportableRenderSurface> handle);
	void CopyDeviceUuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination);
	void CopyDriverUuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination);
	bool TryCopyDeviceLuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination);
	ImportableRenderSurfaceImage ExtractImage(ResourceHandle<ImportableRenderSurface> handle, int index);
	void CloseExportedHandle(ResourceHandle<ImportableRenderSurface> handle, ResourceHandle exportedHandle);
	bool TryAcquireNextImage(ResourceHandle<ImportableRenderSurface> handle, out int index, out bool mustWaitForRelease, out ulong timelineWaitValue, out ulong timelineSignalValue);
	void PresentImage(ResourceHandle<ImportableRenderSurface> handle, int index, bool producerSignalledReady);
}
