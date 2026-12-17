// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using static Egodystonic.TinyFFR.IConfigStruct;

namespace Egodystonic.TinyFFR.Rendering;

/// <summary>
/// An <see cref="IConfigStruct{TSelf}"/> passed to the <see cref="IRendererBuilder"/> when creating an <see cref="ImportableRenderSurface"/>.
/// </summary>
public readonly ref struct ImportableRenderSurfaceCreationConfig : IConfigStruct<ImportableRenderSurfaceCreationConfig> {
	/// <summary>
	/// The default value of <see cref="Dimensions"/>: <c>(960, 540)</c>.
	/// </summary>
	public static readonly XYPair<int> DefaultDimensions = (960, 540);
	/// <summary>
	/// The maximum permitted value for either component of <see cref="Dimensions"/>: <c>32,768</c>.
	/// </summary>
	public const int DimensionsMaxComponent = RenderOutputBufferCreationConfig.MaxTextureDimensionXY;
	/// <summary>
	/// The minimum permitted value for either component of <see cref="Dimensions"/>: <c>1</c>.
	/// </summary>
	public const int DimensionsMinComponent = RenderOutputBufferCreationConfig.MinTextureDimensionXY;

	/// <summary>
	/// The default value of <see cref="RequiredImageHandleType"/> for the current operating system.
	/// </summary>
	/// <remarks>
	/// <see cref="ImportableRenderSurfaceImageHandleType.D3D11TextureNtHandle"/> on Windows, <see cref="ImportableRenderSurfaceImageHandleType.IOSurfaceRef"/> on macOS,
	/// and <see cref="ImportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor"/> on Linux.
	/// </remarks>
	public static ImportableRenderSurfaceImageHandleType DefaultImageHandleTypeForCurrentOperatingSystem {
		get {
			if (OperatingSystem.IsWindows()) return ImportableRenderSurfaceImageHandleType.D3D11TextureNtHandle;
			if (OperatingSystem.IsMacOS()) return ImportableRenderSurfaceImageHandleType.IOSurfaceRef;
			return ImportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor;
		}
	}

	/// <summary>
	/// The pixel dimensions of the new <see cref="ImportableRenderSurface"/>'s images. Defaults to <see cref="DefaultDimensions"/>.
	/// </summary>
	/// <remarks>
	/// Both <see cref="XYPair{T}.X"/> and <see cref="XYPair{T}.Y"/> must be between <see cref="DimensionsMinComponent"/> and <see cref="DimensionsMaxComponent"/> (inclusive).
	/// The dimensions of an importable surface can not be changed after it is created.
	/// </remarks>
	public XYPair<int> Dimensions { get; init; } = DefaultDimensions;

	/// <summary>
	/// The kind of handle the new surface's images must be shared as; i.e. the kind that the intended producer can import. Defaults to <see cref="DefaultImageHandleTypeForCurrentOperatingSystem"/>.
	/// </summary>
	/// <remarks>
	/// Must not be <see cref="ImportableRenderSurfaceImageHandleType.None"/>. If the current platform or device can not provide this handle type,
	/// <see cref="IRendererBuilder.TryCreateImportableRenderSurface(in ImportableRenderSurfaceCreationConfig)"/> returns <see langword="null"/>.
	/// </remarks>
	public ImportableRenderSurfaceImageHandleType RequiredImageHandleType { get; init; } = DefaultImageHandleTypeForCurrentOperatingSystem;

	/// <summary>
	/// Whether the producer stores the top row of each image first. Defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// Set this to match the producer's convention, so that the texture returned by <see cref="ImportableRenderSurface.CreateDynamicTexture"/> displays upright.
	/// OpenGL renders the bottom row first (leave this <see langword="false"/>), whereas Direct3D, Metal, and Vulkan render the top row first (set this to <see langword="true"/>).
	/// </remarks>
	public bool ImagesStoreRowsTopToBottom { get; init; } = false;

	/// <summary>
	/// The name given to the new <see cref="ImportableRenderSurface"/>.
	/// </summary>
	public ReadOnlySpan<char> Name { get; init; }

	/// <summary>
	/// Creates a new config object with all default values set.
	/// </summary>
	public ImportableRenderSurfaceCreationConfig() { }

	internal void ThrowIfInvalid() {
		static void ThrowArgException(object erroneousArg, string message, [CallerArgumentExpression(nameof(erroneousArg))] string? argName = null) {
			throw new ArgumentException($"{nameof(ImportableRenderSurfaceCreationConfig)}.{argName} {message} Value was {erroneousArg}.", argName);
		}

		if (Dimensions.Clamp(new(DimensionsMinComponent), new(DimensionsMaxComponent)) != Dimensions) {
			ThrowArgException(Dimensions, $"must have both X and Y values between {DimensionsMinComponent} and {DimensionsMaxComponent}.");
		}
		if (RequiredImageHandleType == ImportableRenderSurfaceImageHandleType.None || !Enum.IsDefined(RequiredImageHandleType)) {
			ThrowArgException(RequiredImageHandleType, $"must be a defined value other than {nameof(ImportableRenderSurfaceImageHandleType.None)}.");
		}
	}

	/// <inheritdoc cref="IConfigStruct{TSelf}.GetHeapStorageFormattedLength"/>
	public static int GetHeapStorageFormattedLength(in ImportableRenderSurfaceCreationConfig src) {
		return	SerializationSizeOf<XYPair<int>>()
			+	SerializationSizeOfInt()
			+	SerializationSizeOfBool()
			+	SerializationSizeOfString(src.Name);
	}
	/// <inheritdoc cref="IConfigStruct{TSelf}.AllocateAndConvertToHeapStorage"/>
	public static void AllocateAndConvertToHeapStorage(Span<byte> dest, in ImportableRenderSurfaceCreationConfig src) {
		SerializationWrite(ref dest, src.Dimensions);
		SerializationWriteInt(ref dest, (int) src.RequiredImageHandleType);
		SerializationWriteBool(ref dest, src.ImagesStoreRowsTopToBottom);
		SerializationWriteString(ref dest, src.Name);
	}
	/// <inheritdoc/>
	public static ImportableRenderSurfaceCreationConfig ConvertFromAllocatedHeapStorage(ReadOnlySpan<byte> src) {
		return new() {
			Dimensions = SerializationRead<XYPair<int>>(ref src),
			RequiredImageHandleType = (ImportableRenderSurfaceImageHandleType) SerializationReadInt(ref src),
			ImagesStoreRowsTopToBottom = SerializationReadBool(ref src),
			Name = SerializationReadString(ref src)
		};
	}
	/// <inheritdoc/>
	public static void DisposeAllocatedHeapStorage(ReadOnlySpan<byte> src) { }
}
