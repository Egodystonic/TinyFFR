// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using static Egodystonic.TinyFFR.IConfigStruct;

namespace Egodystonic.TinyFFR.Rendering;

public readonly ref struct ImportableRenderSurfaceCreationConfig : IConfigStruct<ImportableRenderSurfaceCreationConfig> {
	public static readonly XYPair<int> DefaultDimensions = (960, 540);
	public const int DimensionsMaxComponent = RenderOutputBufferCreationConfig.MaxTextureDimensionXY;
	public const int DimensionsMinComponent = RenderOutputBufferCreationConfig.MinTextureDimensionXY;

	public static ImportableRenderSurfaceImageHandleType DefaultImageHandleTypeForCurrentOperatingSystem {
		get {
			if (OperatingSystem.IsWindows()) return ImportableRenderSurfaceImageHandleType.D3D11TextureNtHandle;
			if (OperatingSystem.IsMacOS()) return ImportableRenderSurfaceImageHandleType.IOSurfaceRef;
			return ImportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor;
		}
	}

	public XYPair<int> Dimensions { get; init; } = DefaultDimensions;

	public ImportableRenderSurfaceImageHandleType RequiredImageHandleType { get; init; } = DefaultImageHandleTypeForCurrentOperatingSystem;

	public bool ImagesStoreRowsTopToBottom { get; init; } = false;

	public ReadOnlySpan<char> Name { get; init; }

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

	public static int GetHeapStorageFormattedLength(in ImportableRenderSurfaceCreationConfig src) {
		return	SerializationSizeOf<XYPair<int>>()
			+	SerializationSizeOfInt()
			+	SerializationSizeOfBool()
			+	SerializationSizeOfString(src.Name);
	}
	public static void AllocateAndConvertToHeapStorage(Span<byte> dest, in ImportableRenderSurfaceCreationConfig src) {
		SerializationWrite(ref dest, src.Dimensions);
		SerializationWriteInt(ref dest, (int) src.RequiredImageHandleType);
		SerializationWriteBool(ref dest, src.ImagesStoreRowsTopToBottom);
		SerializationWriteString(ref dest, src.Name);
	}
	public static ImportableRenderSurfaceCreationConfig ConvertFromAllocatedHeapStorage(ReadOnlySpan<byte> src) {
		return new() {
			Dimensions = SerializationRead<XYPair<int>>(ref src),
			RequiredImageHandleType = (ImportableRenderSurfaceImageHandleType) SerializationReadInt(ref src),
			ImagesStoreRowsTopToBottom = SerializationReadBool(ref src),
			Name = SerializationReadString(ref src)
		};
	}
	public static void DisposeAllocatedHeapStorage(ReadOnlySpan<byte> src) { }
}
