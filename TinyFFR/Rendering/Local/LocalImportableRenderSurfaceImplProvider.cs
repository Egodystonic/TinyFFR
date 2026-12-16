// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.Rendering.Local;

sealed class LocalImportableRenderSurfaceImplProvider : IImportableRenderSurfaceImplProvider, ILocalResourceImplProvider {
	readonly LocalRendererBuilder _owner;

	public LocalImportableRenderSurfaceImplProvider(LocalRendererBuilder owner) => _owner = owner;

	public string GetNameAsNewStringObject(ResourceHandle<ImportableRenderSurface> handle) => _owner.GetNameAsNewStringObject(handle);
	public int GetNameLength(ResourceHandle<ImportableRenderSurface> handle) => _owner.GetNameLength(handle);
	public void CopyName(ResourceHandle<ImportableRenderSurface> handle, Span<char> destinationBuffer) => _owner.CopyName(handle, destinationBuffer);
	public bool IsDisposed(ResourceHandle<ImportableRenderSurface> handle) => _owner.IsDisposed(handle);
	public void Dispose(ResourceHandle<ImportableRenderSurface> handle) => _owner.Dispose(handle);
	public XYPair<int> GetDimensions(ResourceHandle<ImportableRenderSurface> handle) => _owner.GetDimensions(handle);
	public ImportableRenderSurfaceCapabilities GetCapabilities(ResourceHandle<ImportableRenderSurface> handle) => _owner.GetCapabilities(handle);
	public int GetImageCount(ResourceHandle<ImportableRenderSurface> handle) => _owner.GetImageCount(handle);
	public bool GetImagesStoreRowsTopToBottom(ResourceHandle<ImportableRenderSurface> handle) => _owner.GetImagesStoreRowsTopToBottom(handle);
	public Texture CreateDynamicTexture(ResourceHandle<ImportableRenderSurface> handle) => _owner.CreateDynamicTexture(handle);
	public void CopyDeviceUuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination) => _owner.CopyDeviceUuid(handle, destination);
	public void CopyDriverUuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination) => _owner.CopyDriverUuid(handle, destination);
	public bool TryCopyDeviceLuid(ResourceHandle<ImportableRenderSurface> handle, Span<byte> destination) => _owner.TryCopyDeviceLuid(handle, destination);
	public ImportableRenderSurfaceImage ExtractImage(ResourceHandle<ImportableRenderSurface> handle, int index) => _owner.ExtractImage(handle, index);
	public void CloseExportedHandle(ResourceHandle<ImportableRenderSurface> handle, ResourceHandle exportedHandle) => _owner.CloseExportedHandle(handle, exportedHandle);
	public bool TryAcquireNextImage(ResourceHandle<ImportableRenderSurface> handle, out int index, out bool mustWaitForRelease, out ulong timelineWaitValue, out ulong timelineSignalValue) => _owner.TryAcquireNextImage(handle, out index, out mustWaitForRelease, out timelineWaitValue, out timelineSignalValue);
	public void PresentImage(ResourceHandle<ImportableRenderSurface> handle, int index, bool producerSignalledReady) => _owner.PresentImage(handle, index, producerSignalledReady);
	public override string ToString() => _owner.ToString();
}
