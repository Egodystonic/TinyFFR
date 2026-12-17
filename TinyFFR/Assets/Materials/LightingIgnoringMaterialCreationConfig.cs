// Created on 2024-08-14 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System;
using Egodystonic.TinyFFR.Assets.Materials.Local;
using static Egodystonic.TinyFFR.IConfigStruct;

namespace Egodystonic.TinyFFR.Assets.Materials;

/// <summary>
/// Describes how the colour stored in a lighting-ignoring material's <see cref="LightingIgnoringMaterialCreationConfig.ColorMap"/> is encoded, and therefore how the material interprets it.
/// </summary>
/// <remarks>
/// <para>
/// Most colour maps, such as those loaded from image files or created by the texture builder, should use <see cref="NotDisplayEncoded"/> (the default).
/// </para>
/// <para>
/// The display-encoded options are for textures whose texels are already finished, display-ready pixels; i.e. the same values that would be shown directly in a window.
/// Common examples are the dynamic texture of a <see cref="Rendering.RenderOutputBuffer"/> that a <see cref="World.CanvasScene"/> (or a UI framework scene built on one) is rendered in to,
/// the dynamic texture of a buffer whose 3D scene is rendered with post-processing enabled (e.g. a camera feed), and (usually) the dynamic texture of an <see cref="Rendering.ImportableRenderSurface"/>.
/// The material converts these values back to linear colour before showing them, so that the rendering scene's post-processing doesn't encode them a second time.
/// The scene's post-processing (e.g. tone mapping) is still applied once, so the content looks as it would on a real screen in the scene, rather than exactly as it would in a window.
/// </para>
/// </remarks>
public enum LightingIgnoringMaterialColorMapEncoding {
	/// <summary>
	/// The colour map is an ordinary texture, and is sampled as such. The surface blends with the scene behind it if the colour map has an alpha channel, and is opaque otherwise.
	/// </summary>
	/// <remarks>
	/// This is also correct for the dynamic texture of a <see cref="Rendering.RenderOutputBuffer"/> whose 3D scene is rendered with <see cref="Rendering.RenderQualityConfig.PostProcessingEnabled"/>
	/// set to <see langword="false"/> (e.g. a camera feed or portal). Its colours are then still linear, and the post-processing of the scene showing it is applied to them exactly once.
	/// </remarks>
	NotDisplayEncoded,
	/// <summary>
	/// The colour map holds display-encoded colour with premultiplied alpha. It is decoded, and then blended with the scene behind it according to its alpha channel.
	/// </summary>
	/// <remarks>
	/// Use this for display-ready content with transparent or translucent areas, such as a user interface with rounded corners.
	/// If per-instance effects are enabled, the effect blend texture is decoded in the same way.
	/// </remarks>
	DisplayEncodedWithAlphaBlending,
	/// <summary>
	/// The colour map holds display-encoded colour. It is decoded, and drawn fully opaque; any transparent areas of the content appear black.
	/// </summary>
	/// <remarks>
	/// Use this for display-ready content that is opaque everywhere, such as a video frame or a rendered scene shown on an in-world screen.
	/// Unlike <see cref="DisplayEncodedWithAlphaBlending"/>, the surface is drawn as an opaque object, so it doesn't need transparency sorting.
	/// If per-instance effects are enabled, the effect blend texture is decoded in the same way.
	/// </remarks>
	DisplayEncodedWithoutAlphaBlending
}

/// <summary>
/// Describes a simple material that shows its colour map exactly as given, unaffected by any light in the scene.
/// </summary>
/// <remarks>
/// <para>
/// Because nothing about the lighting matters, a surface using one of these looks the same however the scene is lit. That makes it
/// the right choice for diagnostic overlays, non-realistic workflows, and anything that must stay legible regardless of what is
/// going on around it.
/// </para>
/// <para>
/// Only a colour map is supported. Where the colour map has an alpha channel, the surface always blends with the scene rather
/// than being masked (unless <see cref="ColorMapEncoding"/> is <see cref="LightingIgnoringMaterialColorMapEncoding.DisplayEncodedWithoutAlphaBlending"/>).
/// </para>
/// <para>
/// To show a texture that already holds finished, display-ready pixels (such as a rendered user interface), set <see cref="ColorMapEncoding"/>.
/// </para>
/// </remarks>
public readonly ref struct LightingIgnoringMaterialCreationConfig : IConfigStruct<LightingIgnoringMaterialCreationConfig> {
	static char[]? _colorMapParameterString = null;
	/// <summary>
	/// The name the shader uses for the colour map, for use when setting it through a material's parameters directly.
	/// </summary>
	/// <remarks>
	/// You only need this when addressing a material's shader parameters by name; creating a material through
	/// the material builder never requires it.
	/// </remarks>
	public static ReadOnlySpan<char> ColorMapParameterString => MaterialCreationConfig.GetOrCreateParameterString(ref _colorMapParameterString, LocalShaderPackageConstants.LightingIgnoringMaterialShader.ParamColorMap);
	/// <summary>
	/// The default value for <see cref="ColorMapEncoding"/>: <see cref="LightingIgnoringMaterialColorMapEncoding.NotDisplayEncoded"/>.
	/// </summary>
	public static readonly LightingIgnoringMaterialColorMapEncoding DefaultColorMapEncoding = LightingIgnoringMaterialColorMapEncoding.NotDisplayEncoded;

	/// <summary>
	/// The texture supplying the surface's colour. This property is required. Can be three or four channel.
	/// </summary>
	public required Texture ColorMap { get; init; }

	/// <summary>
	/// How the colour stored in <see cref="ColorMap"/> is encoded, and whether the surface blends with the scene behind it. Defaults to <see cref="DefaultColorMapEncoding"/>.
	/// </summary>
	/// <remarks>
	/// Leave this as <see cref="LightingIgnoringMaterialColorMapEncoding.NotDisplayEncoded"/> for ordinary textures. The display-encoded options are for textures that
	/// already hold finished, display-ready pixels (such as a rendered user interface); see <see cref="LightingIgnoringMaterialColorMapEncoding"/> for details.
	/// With either display-encoded option, whether the surface blends with the scene is decided by the option rather than by whether the colour map has an alpha channel.
	/// </remarks>
	public LightingIgnoringMaterialColorMapEncoding ColorMapEncoding { get; init; } = DefaultColorMapEncoding;

	/// <summary>
	/// The settings common to every kind of material, such as its name.
	/// </summary>
	public MaterialCreationConfig BaseConfig { get; private init; } = new();
	/// <summary>
	/// The name to give the material. May be left empty.
	/// </summary>
	/// <remarks>
	/// This is <see cref="MaterialCreationConfig.Name"/> on <see cref="BaseConfig"/>, surfaced here for convenience.
	/// </remarks>
	public ReadOnlySpan<char> Name {
		get => BaseConfig.Name;
		init => BaseConfig = BaseConfig with { Name = value };
	}
	/// <summary>
	/// Whether to allow objects using this material to alter it individually at runtime. Defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// Enabling this lets each object using the material transform its textures or blend them towards a second set. It makes
	/// the material markedly more expensive to render whether or not any object actually uses those effects, so leave it off
	/// unless it is needed. This is <see cref="MaterialCreationConfig.EnablePerInstanceEffects"/> on
	/// <see cref="BaseConfig"/>, surfaced here for convenience.
	/// </remarks>
	public bool EnablePerInstanceEffects {
		get => BaseConfig.EnablePerInstanceEffects;
		init => BaseConfig = BaseConfig with { EnablePerInstanceEffects = value };
	}

	/// <summary>
	/// Constructs a new <see cref="LightingIgnoringMaterialCreationConfig"/> with default values for every property except <see cref="ColorMap"/>, which must be supplied.
	/// </summary>
	public LightingIgnoringMaterialCreationConfig() { }
	/// <summary>
	/// Constructs a new <see cref="LightingIgnoringMaterialCreationConfig"/> from the given common settings.
	/// </summary>
	/// <param name="baseConfig">The value for <see cref="BaseConfig"/>.</param>
	public LightingIgnoringMaterialCreationConfig(MaterialCreationConfig baseConfig) => BaseConfig = baseConfig;

	internal void ThrowIfInvalid() {
		BaseConfig.ThrowIfInvalid();
		if (ColorMap == default) throw InvalidObjectException.InvalidDefault<Texture>(nameof(ColorMap));
		if (!Enum.IsDefined(ColorMapEncoding)) throw new ArgumentOutOfRangeException(nameof(ColorMapEncoding), ColorMapEncoding, null);
	}

	/// <inheritdoc cref="IConfigStruct{TSelf}.GetHeapStorageFormattedLength"/>
	public static int GetHeapStorageFormattedLength(in LightingIgnoringMaterialCreationConfig src) {
		return	SerializationSizeOfResource() // ColorMap
			+	SerializationSizeOfInt() // ColorMapEncoding
			+	SerializationSizeOfSubConfig(src.BaseConfig); // BaseConfig
	}
	/// <inheritdoc cref="IConfigStruct{TSelf}.AllocateAndConvertToHeapStorage"/>
	public static void AllocateAndConvertToHeapStorage(Span<byte> dest, in LightingIgnoringMaterialCreationConfig src) {
		SerializationWriteAndAllocateResource(ref dest, src.ColorMap);
		SerializationWriteInt(ref dest, (int) src.ColorMapEncoding);
		SerializationWriteSubConfig(ref dest, src.BaseConfig);
	}
	/// <inheritdoc />
	public static LightingIgnoringMaterialCreationConfig ConvertFromAllocatedHeapStorage(ReadOnlySpan<byte> src) {
		return new LightingIgnoringMaterialCreationConfig {
			ColorMap = SerializationReadResource<Texture>(ref src),
			ColorMapEncoding = (LightingIgnoringMaterialColorMapEncoding) SerializationReadInt(ref src),
			BaseConfig = SerializationReadSubConfig<MaterialCreationConfig>(ref src)
		};
	}
	/// <inheritdoc />
	public static void DisposeAllocatedHeapStorage(ReadOnlySpan<byte> src) {
		SerializationDisposeResourceHandle(src);
	}
}