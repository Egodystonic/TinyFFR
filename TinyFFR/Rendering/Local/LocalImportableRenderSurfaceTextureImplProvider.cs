// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.Rendering.Local;

sealed class LocalImportableRenderSurfaceTextureImplProvider : ITextureImplProvider, ILocalResourceImplProvider {
	readonly LocalRendererBuilder _owner;

	public LocalImportableRenderSurfaceTextureImplProvider(LocalRendererBuilder owner) => _owner = owner;

	ResourceHandle<ImportableRenderSurface> GetOwningSurface(ResourceHandle<Texture> handle) {
		return TryGetOwningSurface(handle) ?? throw new ObjectDisposedException($"Can not use given {nameof(Texture)} as its owning {nameof(ImportableRenderSurface)} has been disposed.");
	}
	ResourceHandle<ImportableRenderSurface>? TryGetOwningSurface(ResourceHandle<Texture> handle) => _owner.TryGetImportableSurfaceOwningTexture(handle);

	public string GetNameAsNewStringObject(ResourceHandle<Texture> handle) => _owner.GetImportableSurfaceTextureNameAsNewStringObject(GetOwningSurface(handle));
	public int GetNameLength(ResourceHandle<Texture> handle) => _owner.GetImportableSurfaceTextureNameLength(GetOwningSurface(handle));
	public void CopyName(ResourceHandle<Texture> handle, Span<char> destinationBuffer) => _owner.CopyImportableSurfaceTextureName(GetOwningSurface(handle), destinationBuffer);
	public bool IsDisposed(ResourceHandle<Texture> handle) => TryGetOwningSurface(handle) == null;
	public void Dispose(ResourceHandle<Texture> handle) { }
	public XYPair<int> GetDimensions(ResourceHandle<Texture> handle) => _owner.GetDimensions(GetOwningSurface(handle));
	public TexelType GetTexelType(ResourceHandle<Texture> handle) => TexelType.Rgba32;
	public bool GetAllowsDynamicWrites(ResourceHandle<Texture> handle) => false;
	public bool GetContainsMipMaps(ResourceHandle<Texture> handle) => false;
	public TextureRenderingConfig GetRenderingConfig(ResourceHandle<Texture> handle) => new(true, false, Quality.Standard);
	public void OverwriteTexels<TTexel>(ResourceHandle<Texture> handle, ReadOnlySpan<TTexel> newTexels, XYPair<int> dimensions, XYPair<int> offset) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgb24>, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		throw new InvalidOperationException($"Dynamic textures associated with {nameof(ImportableRenderSurface)}s can not be dynamically written to.");
	}
	public unsafe void OverwriteTexelsParallelized<TTexel, TContext>(ResourceHandle<Texture> handle, delegate* managed<Span<TTexel>, XYPair<int>, XYPair<int>, TContext, void> blockCallback, TContext context, XYPair<int> dimensions, XYPair<int> offset) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgb24>, IConversionSupplyingTexel<TTexel, TexelRgba32> {
		throw new InvalidOperationException($"Dynamic textures associated with {nameof(ImportableRenderSurface)}s can not be dynamically written to.");
	}
	public override string ToString() => _owner.ToString();
}
