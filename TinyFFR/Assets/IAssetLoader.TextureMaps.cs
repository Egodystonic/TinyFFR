// Created on 2026-08-26 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.IO;
using System.Threading;
using Egodystonic.TinyFFR.Assets.Baking;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;
using static Egodystonic.TinyFFR.Assets.Materials.TextureCombinationSourceTexture;
using static Egodystonic.TinyFFR.ColorChannel;

#pragma warning disable CS1573

namespace Egodystonic.TinyFFR.Assets;

public partial interface IAssetLoader {
	private static readonly TextureCombinationConfig RgbFromAAlphaFromBRedCombinationConfig = new() {
		OutputTextureXRedChannelSource = new(TextureA, R),
		OutputTextureYGreenChannelSource = new(TextureA, G),
		OutputTextureZBlueChannelSource = new(TextureA, B),
		OutputTextureWAlphaChannelSource = new(TextureB, R)
	};
	private static readonly TextureCombinationConfig RgbFromRedOfAbcCombinationConfig = new() {
		OutputTextureXRedChannelSource = new(TextureA, R),
		OutputTextureYGreenChannelSource = new(TextureB, R),
		OutputTextureZBlueChannelSource = new(TextureC, R)
	};
	private static readonly TextureCombinationConfig RgbaFromRedOfAbcdCombinationConfig = new() {
		OutputTextureXRedChannelSource = new(TextureA, R),
		OutputTextureYGreenChannelSource = new(TextureB, R),
		OutputTextureZBlueChannelSource = new(TextureC, R),
		OutputTextureWAlphaChannelSource = new(TextureD, R)
	};
	private static readonly TextureCombinationConfig RgFromABlueFromBRedCombinationConfig = new() {
		OutputTextureXRedChannelSource = new(TextureA, R),
		OutputTextureYGreenChannelSource = new(TextureA, G),
		OutputTextureZBlueChannelSource = new(TextureB, R)
	};
	private static readonly TextureCombinationConfig ClearCoatCombinationConfig = new() {
		OutputTextureXRedChannelSource = new(TextureA, R),
		OutputTextureYGreenChannelSource = new(TextureB, R),
		OutputTextureZBlueChannelSource = new(TextureA, B)
	};

	/// <inheritdoc cref="LoadCombinedTexture(ReadOnlySpan{char}, in TextureProcessingConfig, ReadOnlySpan{char}, in TextureProcessingConfig, TextureCombinationConfig, in TextureCreationConfig)"/>
	/// <param name="aData">The contents of the first source image file.</param>
	protected Texture LoadCombinedTextureFromDataAndFile(ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig, ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig);
	/// <inheritdoc cref="LoadCombinedTextureAsync(ReadOnlySpan{char}, in TextureProcessingConfig, ReadOnlySpan{char}, in TextureProcessingConfig, TextureCombinationConfig, in TextureCreationConfig)"/>
	/// <param name="aData">The contents of the first source image file.</param>
	protected TinyFfrAsyncOperation<Texture> LoadCombinedTextureFromDataAndFileAsync(ReadOnlySpan<byte> aData, in TextureProcessingConfig aProcessingConfig, ReadOnlySpan<char> bFilePath, in TextureProcessingConfig bProcessingConfig, TextureCombinationConfig combinationConfig, in TextureCreationConfig finalOutputConfig);

	#region Color & Canvas
	/// <summary>
	/// Loads a texture as a colour map, which supplies the base colour of a surface.
	/// </summary>
	/// <remarks>
	/// Colour maps are loaded in sRGB colourspace.
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadColorMap(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) => LoadColorMap(filePath, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadColorMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadColorMap(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) => LoadTexture(filePath, TextureCreationConfig.ForColorTexture(compressionQuality, name));
	/// <inheritdoc cref="LoadColorMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadColorMap(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) => LoadTexture(data, TextureCreationConfig.ForColorTexture(compressionQuality, name));

	/// <summary>
	/// Asynchronously loads a texture as a colour map, which supplies the base colour of a surface.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// Colour maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadColorMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) => LoadColorMapAsync(filePath, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadColorMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadColorMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) => LoadTextureAsync(filePath, TextureCreationConfig.ForColorTexture(compressionQuality, name));
	/// <inheritdoc cref="LoadColorMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadColorMapAsync(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) => LoadTextureAsync(data, TextureCreationConfig.ForColorTexture(compressionQuality, name));

	/// <summary>
	/// Loads a texture for drawing flat on a canvas (e.g. via a <see cref="CanvasScene"/>) rather than mapped on to a surface in the world.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Canvas textures skip the colour conversion and filtering a texture in the world goes through, because a canvas element
	/// is always viewed face-on and must appear exactly as authored.
	/// </para>
	/// <para>
	/// Canvas textures are loaded in linear colourspace as the standard <see cref="RenderQualityConfig"/> for <see cref="CanvasScene"/>s disables
	/// the colourspace conversion pipeline.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	Texture LoadCanvasTexture(ReadOnlySpan<char> filePath) => LoadCanvasTexture(filePath, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadCanvasTexture(ReadOnlySpan{char})"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadCanvasTexture(ReadOnlySpan<char> filePath, ReadOnlySpan<char> name) => LoadTexture(filePath, TextureCreationConfig.ForCanvasTexture(name));
	/// <inheritdoc cref="LoadCanvasTexture(ReadOnlySpan{char})"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadCanvasTexture(ReadOnlySpan<byte> data, ReadOnlySpan<char> name = default) => LoadTexture(data, TextureCreationConfig.ForCanvasTexture(name));

	/// <summary>
	/// Asynchronously loads a texture for drawing flat on a canvas rather than mapped on to a surface in the world.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// Canvas textures skip the colour conversion and filtering a texture in the world goes through, because a canvas element
	/// is always viewed face-on and must appear exactly as authored.
	/// </para>
	/// <para>
	/// Canvas textures are loaded in linear colourspace as the standard <see cref="RenderQualityConfig"/> for <see cref="CanvasScene"/>s disables
	/// the colourspace conversion pipeline.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	TinyFfrAsyncOperation<Texture> LoadCanvasTextureAsync(ReadOnlySpan<char> filePath) => LoadCanvasTextureAsync(filePath, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadCanvasTextureAsync(ReadOnlySpan{char})"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadCanvasTextureAsync(ReadOnlySpan<char> filePath, ReadOnlySpan<char> name) => LoadTextureAsync(filePath, TextureCreationConfig.ForCanvasTexture(name));
	/// <inheritdoc cref="LoadCanvasTextureAsync(ReadOnlySpan{char})"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadCanvasTextureAsync(ReadOnlySpan<byte> data, ReadOnlySpan<char> name = default) => LoadTextureAsync(data, TextureCreationConfig.ForCanvasTexture(name));
	#endregion

	#region Normal
	private static TextureCreationConfig CreateNormalMapCreationConfig(bool isDirectXFormat, Quality? compressionQuality, ReadOnlySpan<char> name) {
		var result = TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataUnitVector, compressionQuality, name);
		return isDirectXFormat ? result with { ProcessingToApply = new TextureProcessingConfig { InvertYGreenChannel = true } } : result;
	}
	
	/// <summary>
	/// Loads a normal map, which describes the small-scale bumps and grooves of a surface.
	/// </summary>
	/// <remarks>
	/// <para>
	/// TinyFFR expects normal maps in the OpenGL convention. A DirectX-format file can be loaded by setting
	/// <paramref name="isDirectXFormat"/>, which converts it as it loads at a small cost in load time.
	/// </para>
	/// <para>
	/// Normal maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="isDirectXFormat">Whether the file is in the DirectX convention rather than the OpenGL one.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadNormalMap(ReadOnlySpan<char> filePath, bool isDirectXFormat = false, Quality? compressionQuality = null) => LoadNormalMap(filePath, isDirectXFormat, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadNormalMap(ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadNormalMap(ReadOnlySpan<char> filePath, bool isDirectXFormat, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadTexture(filePath, CreateNormalMapCreationConfig(isDirectXFormat, compressionQuality, name));
	}
	/// <inheritdoc cref="LoadNormalMap(ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadNormalMap(ReadOnlySpan<byte> data, bool isDirectXFormat = false, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadTexture(data, CreateNormalMapCreationConfig(isDirectXFormat, compressionQuality, name));
	}

	/// <summary>
	/// Asynchronously loads a normal map, which describes the small-scale bumps and grooves of a surface.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// TinyFFR expects normal maps in the OpenGL convention. A DirectX-format file can be loaded by setting
	/// <paramref name="isDirectXFormat"/>, which converts it as it loads at a small cost in load time.
	/// </para>
	/// <para>
	/// Normal maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="isDirectXFormat">Whether the file is in the DirectX convention rather than the OpenGL one.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadNormalMapAsync(ReadOnlySpan<char> filePath, bool isDirectXFormat = false, Quality? compressionQuality = null) => LoadNormalMapAsync(filePath, isDirectXFormat, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadNormalMapAsync(ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadNormalMapAsync(ReadOnlySpan<char> filePath, bool isDirectXFormat, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadTextureAsync(filePath, CreateNormalMapCreationConfig(isDirectXFormat, compressionQuality, name));
	}
	/// <inheritdoc cref="LoadNormalMapAsync(ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadNormalMapAsync(ReadOnlySpan<byte> data, bool isDirectXFormat = false, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadTextureAsync(data, CreateNormalMapCreationConfig(isDirectXFormat, compressionQuality, name));
	}
	#endregion

	#region ORM & ORMR
	/// <summary>
	/// Loads an ORM map, whose three channels hold occlusion, roughness and metallic data.
	/// </summary>
	/// <remarks>
	/// <para>
	/// ORM maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadOcclusionRoughnessMetallicMap(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) => LoadOcclusionRoughnessMetallicMap(filePath, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicMap(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) => LoadTexture(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicMap(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) => LoadTexture(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
	/// <summary>
	/// Loads an ORM (occlusion, roughness, metallic) data map by combining three separate single-channel files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Where separate files hold each piece of data, this loads them and packs them in to one texture's channels. The result
	/// takes the largest width and height of any of the 3 sources.
	/// </para>
	/// <para>
	/// ORM maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="occlusionFilePath">The path of the occlusion file to load. Must name an existing file in a supported format.</param>
	/// <param name="roughnessFilePath">The path of the roughness file to load. Must name an existing file in a supported format.</param>
	/// <param name="metallicFilePath">The path of the metallic file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadOcclusionRoughnessMetallicMap(ReadOnlySpan<char> occlusionFilePath, ReadOnlySpan<char> roughnessFilePath, ReadOnlySpan<char> metallicFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(occlusionFilePath);
		var b = Path.GetFileName(roughnessFilePath);
		var c = Path.GetFileName(metallicFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b, "+", c)];
		SpanUtils.Concatenate(name, a, "+", b, "+", c);

		return LoadOcclusionRoughnessMetallicMap(occlusionFilePath, roughnessFilePath, metallicFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicMap(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicMap(ReadOnlySpan<char> occlusionFilePath, ReadOnlySpan<char> roughnessFilePath, ReadOnlySpan<char> metallicFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTexture(
			occlusionFilePath,
			roughnessFilePath,
			metallicFilePath,
			RgbFromRedOfAbcCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicMap(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="occlusionData">The contents of the occlusion file to load. Must be in a supported format.</param>
	/// <param name="roughnessData">The contents of the roughness file to load. Must be in a supported format.</param>
	/// <param name="metallicData">The contents of the metallic file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicMap(ReadOnlySpan<byte> occlusionData, ReadOnlySpan<byte> roughnessData, ReadOnlySpan<byte> metallicData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTexture(
			occlusionData,
			roughnessData,
			metallicData,
			RgbFromRedOfAbcCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}

	/// <summary>
	/// Asynchronously loads an ORM map, whose three channels hold occlusion, roughness and metallic values.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// ORM maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) => LoadOcclusionRoughnessMetallicMapAsync(filePath, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) => LoadTextureAsync(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) => LoadTextureAsync(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
	/// <summary>
	/// Asynchronously loads an ORM (occlusion, roughness, metallic) map by combining three separate single-channel files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// ORM maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="occlusionFilePath">The path of the occlusion file to load. Must name an existing file in a supported format.</param>
	/// <param name="roughnessFilePath">The path of the roughness file to load. Must name an existing file in a supported format.</param>
	/// <param name="metallicFilePath">The path of the metallic file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan<char> occlusionFilePath, ReadOnlySpan<char> roughnessFilePath, ReadOnlySpan<char> metallicFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(occlusionFilePath);
		var b = Path.GetFileName(roughnessFilePath);
		var c = Path.GetFileName(metallicFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b, "+", c)];
		SpanUtils.Concatenate(name, a, "+", b, "+", c);

		return LoadOcclusionRoughnessMetallicMapAsync(occlusionFilePath, roughnessFilePath, metallicFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan<char> occlusionFilePath, ReadOnlySpan<char> roughnessFilePath, ReadOnlySpan<char> metallicFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTextureAsync(
			occlusionFilePath,
			roughnessFilePath,
			metallicFilePath,
			RgbFromRedOfAbcCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="occlusionData">The contents of the occlusion file to load. Must be in a supported format.</param>
	/// <param name="roughnessData">The contents of the roughness file to load. Must be in a supported format.</param>
	/// <param name="metallicData">The contents of the metallic file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicMapAsync(ReadOnlySpan<byte> occlusionData, ReadOnlySpan<byte> roughnessData, ReadOnlySpan<byte> metallicData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTextureAsync(
			occlusionData,
			roughnessData,
			metallicData,
			RgbFromRedOfAbcCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}

	/// <summary>
	/// Loads an ORMR map, whose four channels hold occlusion, roughness, metallic and reflectance values.
	/// </summary>
	/// <remarks>
	/// <para>
	/// ORMR maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) {
		if (ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadTexture(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, Path.GetFileName(filePath)));
		return LoadOcclusionRoughnessMetallicReflectanceMap(filePath, BuiltInTexturePaths.DefaultReflectanceValue, compressionQuality);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		if (ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadTexture(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
		else return LoadOcclusionRoughnessMetallicReflectanceMap(filePath, BuiltInTexturePaths.DefaultReflectanceValue, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		if (ReadTextureMetadata(data).IncludesAlphaChannel) return LoadTexture(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
		return LoadCombinedTextureFromDataAndFile(data, TextureProcessingConfig.None, BuiltInTexturePaths.DefaultReflectanceValue, TextureProcessingConfig.None, RgbFromAAlphaFromBRedCombinationConfig, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
	}
	/// <summary>
	/// Loads an ORMR (occlusion, roughness, metallic, reflectance) map by combining a three-channel ORM file with a separate reflectance file.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Where separate files hold each piece of data, this loads them and packs them in to one texture's channels. The result
	/// takes the largest width and height of any of the 2 sources.
	/// </para>
	/// <para>
	/// ORMR maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="occlusionRoughnessMetallicFilePath">The path of the ORM file to load. Must name an existing file in a supported format.</param>
	/// <param name="reflectanceFilePath">The path of the reflectance file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<char> occlusionRoughnessMetallicFilePath, ReadOnlySpan<char> reflectanceFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(occlusionRoughnessMetallicFilePath);
		var b = Path.GetFileName(reflectanceFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadOcclusionRoughnessMetallicReflectanceMap(occlusionRoughnessMetallicFilePath, reflectanceFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<char> occlusionRoughnessMetallicFilePath, ReadOnlySpan<char> reflectanceFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTexture(
			occlusionRoughnessMetallicFilePath,
			reflectanceFilePath,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="occlusionRoughnessMetallicData">The contents of the ORM file to load. Must be in a supported format.</param>
	/// <param name="reflectanceData">The contents of the reflectance file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<byte> occlusionRoughnessMetallicData, ReadOnlySpan<byte> reflectanceData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTexture(
			occlusionRoughnessMetallicData,
			reflectanceData,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <summary>
	/// Loads an ORMR (occlusion, roughness, metallic, reflectance) map by combining four separate single-channel files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Where separate files hold each piece of data, this loads them and packs them in to one texture's channels. The result
	/// takes the largest width and height of any of the 4 sources.
	/// </para>
	/// <para>
	/// ORMR maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="occlusionFilePath">The path of the occlusion file to load. Must name an existing file in a supported format.</param>
	/// <param name="roughnessFilePath">The path of the roughness file to load. Must name an existing file in a supported format.</param>
	/// <param name="metallicFilePath">The path of the metallic file to load. Must name an existing file in a supported format.</param>
	/// <param name="reflectanceFilePath">The path of the reflectance file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<char> occlusionFilePath, ReadOnlySpan<char> roughnessFilePath, ReadOnlySpan<char> metallicFilePath, ReadOnlySpan<char> reflectanceFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(occlusionFilePath);
		var b = Path.GetFileName(roughnessFilePath);
		var c = Path.GetFileName(metallicFilePath);
		var d = Path.GetFileName(reflectanceFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b, "+", c, "+", d)];
		SpanUtils.Concatenate(name, a, "+", b, "+", c, "+", d);

		return LoadOcclusionRoughnessMetallicReflectanceMap(occlusionFilePath, roughnessFilePath, metallicFilePath, reflectanceFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<char> occlusionFilePath, ReadOnlySpan<char> roughnessFilePath, ReadOnlySpan<char> metallicFilePath, ReadOnlySpan<char> reflectanceFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTexture(
			occlusionFilePath,
			roughnessFilePath,
			metallicFilePath,
			reflectanceFilePath,
			RgbaFromRedOfAbcdCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="occlusionData">The contents of the occlusion file to load. Must be in a supported format.</param>
	/// <param name="roughnessData">The contents of the roughness file to load. Must be in a supported format.</param>
	/// <param name="metallicData">The contents of the metallic file to load. Must be in a supported format.</param>
	/// <param name="reflectanceData">The contents of the reflectance file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadOcclusionRoughnessMetallicReflectanceMap(ReadOnlySpan<byte> occlusionData, ReadOnlySpan<byte> roughnessData, ReadOnlySpan<byte> metallicData, ReadOnlySpan<byte> reflectanceData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTexture(
			occlusionData,
			roughnessData,
			metallicData,
			reflectanceData,
			RgbaFromRedOfAbcdCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}

	/// <summary>
	/// Asynchronously loads an ORMR map, whose four channels hold occlusion, roughness, metallic and reflectance values.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// ORMR maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) {
		if (ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadTextureAsync(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, Path.GetFileName(filePath)));
		return LoadOcclusionRoughnessMetallicReflectanceMapAsync(filePath, BuiltInTexturePaths.DefaultReflectanceValue, compressionQuality);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		if (ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadTextureAsync(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
		else return LoadOcclusionRoughnessMetallicReflectanceMapAsync(filePath, BuiltInTexturePaths.DefaultReflectanceValue, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		if (ReadTextureMetadata(data).IncludesAlphaChannel) return LoadTextureAsync(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
		return LoadCombinedTextureFromDataAndFileAsync(data, TextureProcessingConfig.None, BuiltInTexturePaths.DefaultReflectanceValue, TextureProcessingConfig.None, RgbFromAAlphaFromBRedCombinationConfig, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name));
	}
	/// <summary>
	/// Asynchronously loads an ORMR map by combining a three-channel ORM file with a separate reflectance file.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// ORMR maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="occlusionRoughnessMetallicFilePath">The path of the ORM file to load. Must name an existing file in a supported format.</param>
	/// <param name="reflectanceFilePath">The path of the reflectance file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<char> occlusionRoughnessMetallicFilePath, ReadOnlySpan<char> reflectanceFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(occlusionRoughnessMetallicFilePath);
		var b = Path.GetFileName(reflectanceFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadOcclusionRoughnessMetallicReflectanceMapAsync(occlusionRoughnessMetallicFilePath, reflectanceFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<char> occlusionRoughnessMetallicFilePath, ReadOnlySpan<char> reflectanceFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTextureAsync(
			occlusionRoughnessMetallicFilePath,
			reflectanceFilePath,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="occlusionRoughnessMetallicData">The contents of the ORM file to load. Must be in a supported format.</param>
	/// <param name="reflectanceData">The contents of the reflectance file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<byte> occlusionRoughnessMetallicData, ReadOnlySpan<byte> reflectanceData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTextureAsync(
			occlusionRoughnessMetallicData,
			reflectanceData,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <summary>
	/// Asynchronously loads an ORMR map by combining four separate single-channel files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// ORMR maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="occlusionFilePath">The path of the occlusion file to load. Must name an existing file in a supported format.</param>
	/// <param name="roughnessFilePath">The path of the roughness file to load. Must name an existing file in a supported format.</param>
	/// <param name="metallicFilePath">The path of the metallic file to load. Must name an existing file in a supported format.</param>
	/// <param name="reflectanceFilePath">The path of the reflectance file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<char> occlusionFilePath, ReadOnlySpan<char> roughnessFilePath, ReadOnlySpan<char> metallicFilePath, ReadOnlySpan<char> reflectanceFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(occlusionFilePath);
		var b = Path.GetFileName(roughnessFilePath);
		var c = Path.GetFileName(metallicFilePath);
		var d = Path.GetFileName(reflectanceFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b, "+", c, "+", d)];
		SpanUtils.Concatenate(name, a, "+", b, "+", c, "+", d);

		return LoadOcclusionRoughnessMetallicReflectanceMapAsync(occlusionFilePath, roughnessFilePath, metallicFilePath, reflectanceFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<char> occlusionFilePath, ReadOnlySpan<char> roughnessFilePath, ReadOnlySpan<char> metallicFilePath, ReadOnlySpan<char> reflectanceFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTextureAsync(
			occlusionFilePath,
			roughnessFilePath,
			metallicFilePath,
			reflectanceFilePath,
			RgbaFromRedOfAbcdCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="occlusionData">The contents of the occlusion file to load. Must be in a supported format.</param>
	/// <param name="roughnessData">The contents of the roughness file to load. Must be in a supported format.</param>
	/// <param name="metallicData">The contents of the metallic file to load. Must be in a supported format.</param>
	/// <param name="reflectanceData">The contents of the reflectance file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadOcclusionRoughnessMetallicReflectanceMapAsync(ReadOnlySpan<byte> occlusionData, ReadOnlySpan<byte> roughnessData, ReadOnlySpan<byte> metallicData, ReadOnlySpan<byte> reflectanceData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTextureAsync(
			occlusionData,
			roughnessData,
			metallicData,
			reflectanceData,
			RgbaFromRedOfAbcdCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	#endregion

	#region AT
	private static TextureProcessingConfig GetAbsorptionProcessingConfig(bool invertAbsorption) {
		return invertAbsorption ? TextureProcessingConfig.Invert(includeAlphaChannel: false) : TextureProcessingConfig.None;
	}

	private static TextureCreationConfig CreateAbsorptionTransmissionCreationConfig(bool invertAbsorption, Quality? compressionQuality, ReadOnlySpan<char> name) {
		var result = TextureCreationConfig.ForColorTexture(compressionQuality, name);
		return invertAbsorption ? result with { ProcessingToApply = TextureProcessingConfig.Invert(includeAlphaChannel: false) } : result;
	}
	
	/// <summary>
	/// Loads an absorption-transmission map, which describes how light passes through a see-through surface.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The colour channels hold the absorption (what the surface takes out of the light passing through it) and the fourth
	/// channel how much light gets through at all. Only transmissive materials use this.
	/// </para>
	/// <para>
	/// AT maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="invertAbsorption">Whether to invert the absorption data as it loads. Set this when supplying an ordinary colour image, whose colours say what is <i>seen</i> through the surface rather than what is absorbed by it.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadAbsorptionTransmissionMap(ReadOnlySpan<char> filePath, bool invertAbsorption = false, Quality? compressionQuality = null) {
		if (!ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadAbsorptionTransmissionMap(filePath, BuiltInTexturePaths.DefaultTransmissionValue, invertAbsorption, compressionQuality);
		return LoadTexture(filePath, CreateAbsorptionTransmissionCreationConfig(invertAbsorption, compressionQuality, Path.GetFileName(filePath)));
	}
	/// <inheritdoc cref="LoadAbsorptionTransmissionMap(ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAbsorptionTransmissionMap(ReadOnlySpan<char> filePath, bool invertAbsorption, Quality? compressionQuality, ReadOnlySpan<char> name) {
		var includesTransmission = ReadTextureMetadata(filePath).IncludesAlphaChannel;
		if (!includesTransmission) return LoadAbsorptionTransmissionMap(filePath, BuiltInTexturePaths.DefaultTransmissionValue, invertAbsorption, compressionQuality, name);
		return LoadTexture(filePath, CreateAbsorptionTransmissionCreationConfig(invertAbsorption, compressionQuality, name));
	}
	/// <inheritdoc cref="LoadAbsorptionTransmissionMap(ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAbsorptionTransmissionMap(ReadOnlySpan<byte> data, bool invertAbsorption = false, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		if (!ReadTextureMetadata(data).IncludesAlphaChannel) {
			return LoadCombinedTextureFromDataAndFile(data, GetAbsorptionProcessingConfig(invertAbsorption), BuiltInTexturePaths.DefaultTransmissionValue, TextureProcessingConfig.None, RgbFromAAlphaFromBRedCombinationConfig, TextureCreationConfig.ForColorTexture(compressionQuality, name));
		}
		return LoadTexture(data, CreateAbsorptionTransmissionCreationConfig(invertAbsorption, compressionQuality, name));
	}
	/// <summary>
	/// Loads an absorption-transmission map by combining separate absorption and transmission files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Where separate files hold each piece of data, this loads them and packs them in to one texture's channels. The result
	/// takes the largest width and height of any of the 2 sources.
	/// </para>
	/// <para>
	/// The colour channels hold the absorption (what the surface takes out of the light passing through it) and the fourth
	/// channel how much light gets through at all. Only transmissive materials use this.
	/// </para>
	/// <para>
	/// AT maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="absorptionFilePath">The path of the absorption file to load. Must name an existing file in a supported format.</param>
	/// <param name="transmissionFilePath">The path of the transmission file to load. Must name an existing file in a supported format.</param>
	/// <param name="invertAbsorption">Whether to invert the absorption data as it loads. Set this when supplying an ordinary colour image, whose colours say what is <i>seen</i> through the surface rather than what is absorbed by it.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadAbsorptionTransmissionMap(ReadOnlySpan<char> absorptionFilePath, ReadOnlySpan<char> transmissionFilePath, bool invertAbsorption = false, Quality? compressionQuality = null) {
		var a = Path.GetFileName(absorptionFilePath);
		var b = Path.GetFileName(transmissionFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadAbsorptionTransmissionMap(absorptionFilePath, transmissionFilePath, invertAbsorption, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadAbsorptionTransmissionMap(ReadOnlySpan{char}, ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAbsorptionTransmissionMap(ReadOnlySpan<char> absorptionFilePath, ReadOnlySpan<char> transmissionFilePath, bool invertAbsorption, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTexture(
			absorptionFilePath, GetAbsorptionProcessingConfig(invertAbsorption),
			transmissionFilePath, TextureProcessingConfig.None,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForColorTexture(compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadAbsorptionTransmissionMap(ReadOnlySpan{char}, ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="absorptionData">The contents of the absorption file to load. Must be in a supported format.</param>
	/// <param name="transmissionData">The contents of the transmission file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAbsorptionTransmissionMap(ReadOnlySpan<byte> absorptionData, ReadOnlySpan<byte> transmissionData, bool invertAbsorption = false, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTexture(
			absorptionData, GetAbsorptionProcessingConfig(invertAbsorption),
			transmissionData, TextureProcessingConfig.None,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForColorTexture(compressionQuality, name)
		);
	}

	/// <summary>
	/// Asynchronously loads an absorption-transmission map, which describes how light passes through a see-through surface.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// The colour channels hold the absorption (what the surface takes out of the light passing through it) and the fourth
	/// channel how much light gets through at all. Only transmissive materials use this.
	/// </para>
	/// <para>
	/// AT maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="invertAbsorption">Whether to invert the absorption data as it loads. Set this when supplying an ordinary colour image, whose colours say what is <i>seen</i> through the surface rather than what is absorbed by it.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadAbsorptionTransmissionMapAsync(ReadOnlySpan<char> filePath, bool invertAbsorption = false, Quality? compressionQuality = null) {
		if (!ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadAbsorptionTransmissionMapAsync(filePath, BuiltInTexturePaths.DefaultTransmissionValue, invertAbsorption, compressionQuality);
		return LoadTextureAsync(filePath, CreateAbsorptionTransmissionCreationConfig(invertAbsorption, compressionQuality, Path.GetFileName(filePath)));
	}
	/// <inheritdoc cref="LoadAbsorptionTransmissionMapAsync(ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAbsorptionTransmissionMapAsync(ReadOnlySpan<char> filePath, bool invertAbsorption, Quality? compressionQuality, ReadOnlySpan<char> name) {
		var includesTransmission = ReadTextureMetadata(filePath).IncludesAlphaChannel;
		if (!includesTransmission) return LoadAbsorptionTransmissionMapAsync(filePath, BuiltInTexturePaths.DefaultTransmissionValue, invertAbsorption, compressionQuality, name);
		return LoadTextureAsync(filePath, CreateAbsorptionTransmissionCreationConfig(invertAbsorption, compressionQuality, name));
	}
	/// <inheritdoc cref="LoadAbsorptionTransmissionMapAsync(ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAbsorptionTransmissionMapAsync(ReadOnlySpan<byte> data, bool invertAbsorption = false, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		if (!ReadTextureMetadata(data).IncludesAlphaChannel) {
			return LoadCombinedTextureFromDataAndFileAsync(data, GetAbsorptionProcessingConfig(invertAbsorption), BuiltInTexturePaths.DefaultTransmissionValue, TextureProcessingConfig.None, RgbFromAAlphaFromBRedCombinationConfig, TextureCreationConfig.ForColorTexture(compressionQuality, name));
		}
		return LoadTextureAsync(data, CreateAbsorptionTransmissionCreationConfig(invertAbsorption, compressionQuality, name));
	}
	/// <summary>
	/// Asynchronously loads an absorption-transmission map by combining separate absorption and transmission files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// The colour channels hold the absorption (what the surface takes out of the light passing through it) and the fourth
	/// channel how much light gets through at all. Only transmissive materials use this.
	/// </para>
	/// <para>
	/// AT maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="absorptionFilePath">The path of the absorption file to load. Must name an existing file in a supported format.</param>
	/// <param name="transmissionFilePath">The path of the transmission file to load. Must name an existing file in a supported format.</param>
	/// <param name="invertAbsorption">Whether to invert the absorption data as it loads. Set this when supplying an ordinary colour image, whose colours say what is <i>seen</i> through the surface rather than what is absorbed by it.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadAbsorptionTransmissionMapAsync(ReadOnlySpan<char> absorptionFilePath, ReadOnlySpan<char> transmissionFilePath, bool invertAbsorption = false, Quality? compressionQuality = null) {
		var a = Path.GetFileName(absorptionFilePath);
		var b = Path.GetFileName(transmissionFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadAbsorptionTransmissionMapAsync(absorptionFilePath, transmissionFilePath, invertAbsorption, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadAbsorptionTransmissionMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAbsorptionTransmissionMapAsync(ReadOnlySpan<char> absorptionFilePath, ReadOnlySpan<char> transmissionFilePath, bool invertAbsorption, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTextureAsync(
			absorptionFilePath, GetAbsorptionProcessingConfig(invertAbsorption),
			transmissionFilePath, TextureProcessingConfig.None,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForColorTexture(compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadAbsorptionTransmissionMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, bool, Quality?)"/>
	/// <param name="absorptionData">The contents of the absorption file to load. Must be in a supported format.</param>
	/// <param name="transmissionData">The contents of the transmission file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAbsorptionTransmissionMapAsync(ReadOnlySpan<byte> absorptionData, ReadOnlySpan<byte> transmissionData, bool invertAbsorption = false, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTextureAsync(
			absorptionData, GetAbsorptionProcessingConfig(invertAbsorption),
			transmissionData, TextureProcessingConfig.None,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForColorTexture(compressionQuality, name)
		);
	}
	#endregion

	#region Emissive
	/// <summary>
	/// Loads an emissive map, which makes parts of a surface appear to glow with their own light.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A three-channel file glows at full strength everywhere it is not black; a four-channel file uses its fourth channel
	/// as the strength of the glow.
	/// </para>
	/// <para>
	/// Emissive maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadEmissiveMap(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) {
		if (ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadTexture(filePath, TextureCreationConfig.ForColorTexture(compressionQuality, Path.GetFileName(filePath)));
		return LoadEmissiveMap(filePath, BuiltInTexturePaths.DefaultEmissiveIntensityValue, compressionQuality);
	}
	/// <inheritdoc cref="LoadEmissiveMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadEmissiveMap(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		if (ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadTexture(filePath, TextureCreationConfig.ForColorTexture(compressionQuality, name));
		else return LoadEmissiveMap(filePath, BuiltInTexturePaths.DefaultEmissiveIntensityValue, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadEmissiveMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadEmissiveMap(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		if (ReadTextureMetadata(data).IncludesAlphaChannel) return LoadTexture(data, TextureCreationConfig.ForColorTexture(compressionQuality, name));
		return LoadCombinedTextureFromDataAndFile(data, TextureProcessingConfig.None, BuiltInTexturePaths.DefaultEmissiveIntensityValue, TextureProcessingConfig.None, RgbFromAAlphaFromBRedCombinationConfig, TextureCreationConfig.ForColorTexture(compressionQuality, name));
	}
	/// <summary>
	/// Loads an emissive map by combining separate colour and intensity files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Where separate files hold each piece of data, this loads them and packs them in to one texture's channels. The result
	/// takes the largest width and height of any of the 2 sources.
	/// </para>
	/// <para>
	/// A three-channel file glows at full strength everywhere it is not black; a four-channel file uses its fourth channel
	/// as the strength of the glow.
	/// </para>
	/// <para>
	/// Emissive maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="emissiveColorFilePath">The path of the emissive colour file to load. Must name an existing file in a supported format.</param>
	/// <param name="emissiveIntensityFilePath">The path of the emissive intensity file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadEmissiveMap(ReadOnlySpan<char> emissiveColorFilePath, ReadOnlySpan<char> emissiveIntensityFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(emissiveColorFilePath);
		var b = Path.GetFileName(emissiveIntensityFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadEmissiveMap(emissiveColorFilePath, emissiveIntensityFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadEmissiveMap(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadEmissiveMap(ReadOnlySpan<char> emissiveColorFilePath, ReadOnlySpan<char> emissiveIntensityFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTexture(
			emissiveColorFilePath,
			emissiveIntensityFilePath,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForColorTexture(compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadEmissiveMap(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="emissiveColorData">The contents of the emissive colour file to load. Must be in a supported format.</param>
	/// <param name="emissiveIntensityData">The contents of the emissive intensity file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadEmissiveMap(ReadOnlySpan<byte> emissiveColorData, ReadOnlySpan<byte> emissiveIntensityData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTexture(
			emissiveColorData,
			emissiveIntensityData,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForColorTexture(compressionQuality, name)
		);
	}

	/// <summary>
	/// Asynchronously loads an emissive map, which makes parts of a surface appear to glow with their own light.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// A three-channel file glows at full strength everywhere it is not black; a four-channel file uses its fourth channel
	/// as the strength of the glow.
	/// </para>
	/// <para>
	/// Emissive maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadEmissiveMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) {
		if (ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadTextureAsync(filePath, TextureCreationConfig.ForColorTexture(compressionQuality, Path.GetFileName(filePath)));
		return LoadEmissiveMapAsync(filePath, BuiltInTexturePaths.DefaultEmissiveIntensityValue, compressionQuality);
	}
	/// <inheritdoc cref="LoadEmissiveMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadEmissiveMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		if (ReadTextureMetadata(filePath).IncludesAlphaChannel) return LoadTextureAsync(filePath, TextureCreationConfig.ForColorTexture(compressionQuality, name));
		else return LoadEmissiveMapAsync(filePath, BuiltInTexturePaths.DefaultEmissiveIntensityValue, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadEmissiveMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadEmissiveMapAsync(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		if (ReadTextureMetadata(data).IncludesAlphaChannel) return LoadTextureAsync(data, TextureCreationConfig.ForColorTexture(compressionQuality, name));
		return LoadCombinedTextureFromDataAndFileAsync(data, TextureProcessingConfig.None, BuiltInTexturePaths.DefaultEmissiveIntensityValue, TextureProcessingConfig.None, RgbFromAAlphaFromBRedCombinationConfig, TextureCreationConfig.ForColorTexture(compressionQuality, name));
	}
	/// <summary>
	/// Asynchronously loads an emissive map by combining separate colour and intensity files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// A three-channel file glows at full strength everywhere it is not black; a four-channel file uses its fourth channel
	/// as the strength of the glow.
	/// </para>
	/// <para>
	/// Emissive maps are loaded in sRGB colourspace.
	/// </para>
	/// </remarks>
	/// <param name="emissiveColorFilePath">The path of the emissive colour file to load. Must name an existing file in a supported format.</param>
	/// <param name="emissiveIntensityFilePath">The path of the emissive intensity file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadEmissiveMapAsync(ReadOnlySpan<char> emissiveColorFilePath, ReadOnlySpan<char> emissiveIntensityFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(emissiveColorFilePath);
		var b = Path.GetFileName(emissiveIntensityFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadEmissiveMapAsync(emissiveColorFilePath, emissiveIntensityFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadEmissiveMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadEmissiveMapAsync(ReadOnlySpan<char> emissiveColorFilePath, ReadOnlySpan<char> emissiveIntensityFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTextureAsync(
			emissiveColorFilePath,
			emissiveIntensityFilePath,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForColorTexture(compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadEmissiveMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="emissiveColorData">The contents of the emissive colour file to load. Must be in a supported format.</param>
	/// <param name="emissiveIntensityData">The contents of the emissive intensity file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadEmissiveMapAsync(ReadOnlySpan<byte> emissiveColorData, ReadOnlySpan<byte> emissiveIntensityData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTextureAsync(
			emissiveColorData,
			emissiveIntensityData,
			RgbFromAAlphaFromBRedCombinationConfig,
			TextureCreationConfig.ForColorTexture(compressionQuality, name)
		);
	}
	#endregion

	#region Anisotropy
	private sealed class RadialAngleAnisotropyArguments {
		public Orientation2D ZeroDirection { get; set; }
		public AnisotropyRadialAngleRange EncodedRange { get; set; }
		public bool EncodedAnticlockwise { get; set; }
		public ColorChannel? StrengthChannel { get; set; }
	}

	private static readonly Lock _staticMutationLock = new();
	private static readonly unsafe ArrayPoolBackedObjectPool<RadialAngleAnisotropyArguments> _radialAngleAnisotropyArgumentPool = new(&CreateRadialAngleAnisotropyArguments);

	private static RadialAngleAnisotropyArguments CreateRadialAngleAnisotropyArguments() => new();

	private static RadialAngleAnisotropyArguments RentRadialAngleAnisotropyArguments(Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel) {
		RadialAngleAnisotropyArguments result;
		lock (_staticMutationLock) result = _radialAngleAnisotropyArgumentPool.Rent();
		result.ZeroDirection = zeroDirection;
		result.EncodedRange = encodedRange;
		result.EncodedAnticlockwise = encodedAnticlockwise;
		result.StrengthChannel = strengthChannel;
		return result;
	}

	private static void ReturnRadialAngleAnisotropyArguments(RadialAngleAnisotropyArguments arguments) {
		lock (_staticMutationLock) _radialAngleAnisotropyArgumentPool.Return(arguments);
	}

	private static void ApplyRadialAngleAnisotropyConversionRgb24(Span<TexelRgb24> texels, object? argument) {
		var arguments = (RadialAngleAnisotropyArguments) argument!;
		try {
			ConvertRadialAngleToVectorFormatAnisotropy(texels, arguments.ZeroDirection, arguments.EncodedRange, arguments.EncodedAnticlockwise, arguments.StrengthChannel);
		}
		finally {
			ReturnRadialAngleAnisotropyArguments(arguments);
		}
	}

	private static void ApplyRadialAngleAnisotropyConversionRgba32(Span<TexelRgba32> texels, object? argument) {
		var arguments = (RadialAngleAnisotropyArguments) argument!;
		try {
			ConvertRadialAngleToVectorFormatAnisotropy(texels, arguments.ZeroDirection, arguments.EncodedRange, arguments.EncodedAnticlockwise, arguments.StrengthChannel);
		}
		finally {
			ReturnRadialAngleAnisotropyArguments(arguments);
		}
	}

	private static unsafe TextureProcessingConfig CreateRadialAngleAnisotropyProcessingConfig(bool includesAlphaChannel, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel) {
		return new TextureProcessingConfig {
			PostProcessingFunction = includesAlphaChannel
				? TexelProcessingFunction.Create<TexelRgba32>(&ApplyRadialAngleAnisotropyConversionRgba32)
				: TexelProcessingFunction.Create<TexelRgb24>(&ApplyRadialAngleAnisotropyConversionRgb24),
			PostProcessingArgument = RentRadialAngleAnisotropyArguments(zeroDirection, encodedRange, encodedAnticlockwise, strengthChannel)
		};
	}

	private static readonly TextureCombinationConfig RadialAngleAnisotropyCombinationConfig = new(
		TextureCombinationScalingStrategy.PixelUpscale,
		new TextureCombinationSource(TextureA, R),
		new TextureCombinationSource(TextureA, G),
		new TextureCombinationSource(TextureB, R)
	);
	
	/// <summary>
	/// Loads an anisotropy map stored in vector form.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Anisotropy maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="strengthChannel">Which channel of the file holds the strength of the effect, or <see langword="null"/> if it holds none, in which case every texel is taken to be at full strength.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadAnisotropyMapVectorFormatted(ReadOnlySpan<char> filePath, ColorChannel? strengthChannel, Quality? compressionQuality = null) {
		return strengthChannel switch {
			B => LoadTexture(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, Path.GetFileName(filePath))),
			A => LoadTexture(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, Path.GetFileName(filePath)) with { ProcessingToApply = TextureProcessingConfig.Swizzle(blueSource: A) }),
			_ => LoadAnisotropyMapVectorFormatted(filePath, BuiltInTexturePaths.DefaultAnisotropyStrengthValue, compressionQuality)
		};
	}
	/// <inheritdoc cref="LoadAnisotropyMapVectorFormatted(ReadOnlySpan{char}, ColorChannel?, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAnisotropyMapVectorFormatted(ReadOnlySpan<char> filePath, ColorChannel? strengthChannel, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return strengthChannel switch {
			B => LoadTexture(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)),
			A => LoadTexture(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with { ProcessingToApply = TextureProcessingConfig.Swizzle(blueSource: A) }),
			_ => LoadAnisotropyMapVectorFormatted(filePath, BuiltInTexturePaths.DefaultAnisotropyStrengthValue, compressionQuality, name)
		};
	}
	/// <inheritdoc cref="LoadAnisotropyMapVectorFormatted(ReadOnlySpan{char}, ColorChannel?, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAnisotropyMapVectorFormatted(ReadOnlySpan<byte> data, ColorChannel? strengthChannel, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return strengthChannel switch {
			B => LoadTexture(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)),
			A => LoadTexture(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with { ProcessingToApply = TextureProcessingConfig.Swizzle(blueSource: A) }),
			_ => LoadCombinedTextureFromDataAndFile(data, TextureProcessingConfig.None, BuiltInTexturePaths.DefaultAnisotropyStrengthValue, TextureProcessingConfig.None, RgFromABlueFromBRedCombinationConfig, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name))
		};
	}
	/// <summary>
	/// Loads an anisotropy map by combining a vector-formatted file with a separate strength file.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Where separate files hold each piece of data, this loads them and packs them in to one texture's channels. The result
	/// takes the largest width and height of any of the 2 sources.
	/// </para>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels.
	/// </para>
	/// <para>
	/// Anisotropy maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="vectorFilePath">The path of the vector-formatted anisotropy file to load. Must name an existing file in a supported format.</param>
	/// <param name="strengthFilePath">The path of the strength file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadAnisotropyMapVectorFormatted(ReadOnlySpan<char> vectorFilePath, ReadOnlySpan<char> strengthFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(vectorFilePath);
		var b = Path.GetFileName(strengthFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadAnisotropyMapVectorFormatted(vectorFilePath, strengthFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadAnisotropyMapVectorFormatted(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAnisotropyMapVectorFormatted(ReadOnlySpan<char> vectorFilePath, ReadOnlySpan<char> strengthFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTexture(
			vectorFilePath,
			strengthFilePath,
			RgFromABlueFromBRedCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadAnisotropyMapVectorFormatted(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="vectorData">The contents of the vector-formatted anisotropy file to load. Must be in a supported format.</param>
	/// <param name="strengthData">The contents of the strength file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAnisotropyMapVectorFormatted(ReadOnlySpan<byte> vectorData, ReadOnlySpan<byte> strengthData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTexture(
			vectorData,
			strengthData,
			RgFromABlueFromBRedCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}

	/// <summary>
	/// Asynchronously loads an anisotropy map already stored in the vector form TinyFFR uses internally.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Anisotropy maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="strengthChannel">Which channel of the file holds the strength of the effect, or <see langword="null"/> if it holds none, in which case every texel is taken to be at full strength.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan<char> filePath, ColorChannel? strengthChannel, Quality? compressionQuality = null) {
		return strengthChannel switch {
			B => LoadTextureAsync(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, Path.GetFileName(filePath))),
			A => LoadTextureAsync(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, Path.GetFileName(filePath)) with { ProcessingToApply = TextureProcessingConfig.Swizzle(blueSource: A) }),
			_ => LoadAnisotropyMapVectorFormattedAsync(filePath, BuiltInTexturePaths.DefaultAnisotropyStrengthValue, compressionQuality)
		};
	}
	/// <inheritdoc cref="LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan{char}, ColorChannel?, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan<char> filePath, ColorChannel? strengthChannel, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return strengthChannel switch {
			B => LoadTextureAsync(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)),
			A => LoadTextureAsync(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with { ProcessingToApply = TextureProcessingConfig.Swizzle(blueSource: A) }),
			_ => LoadAnisotropyMapVectorFormattedAsync(filePath, BuiltInTexturePaths.DefaultAnisotropyStrengthValue, compressionQuality, name)
		};
	}
	/// <inheritdoc cref="LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan{char}, ColorChannel?, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan<byte> data, ColorChannel? strengthChannel, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return strengthChannel switch {
			B => LoadTextureAsync(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)),
			A => LoadTextureAsync(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with { ProcessingToApply = TextureProcessingConfig.Swizzle(blueSource: A) }),
			_ => LoadCombinedTextureFromDataAndFileAsync(data, TextureProcessingConfig.None, BuiltInTexturePaths.DefaultAnisotropyStrengthValue, TextureProcessingConfig.None, RgFromABlueFromBRedCombinationConfig, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name))
		};
	}
	/// <summary>
	/// Asynchronously loads an anisotropy map by combining a vector-formatted file with a separate strength file.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Anisotropy maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="vectorFilePath">The path of the vector-formatted anisotropy file to load. Must name an existing file in a supported format.</param>
	/// <param name="strengthFilePath">The path of the strength file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan<char> vectorFilePath, ReadOnlySpan<char> strengthFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(vectorFilePath);
		var b = Path.GetFileName(strengthFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadAnisotropyMapVectorFormattedAsync(vectorFilePath, strengthFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan<char> vectorFilePath, ReadOnlySpan<char> strengthFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTextureAsync(
			vectorFilePath,
			strengthFilePath,
			RgFromABlueFromBRedCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="vectorData">The contents of the vector-formatted anisotropy file to load. Must be in a supported format.</param>
	/// <param name="strengthData">The contents of the strength file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapVectorFormattedAsync(ReadOnlySpan<byte> vectorData, ReadOnlySpan<byte> strengthData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTextureAsync(
			vectorData,
			strengthData,
			RgFromABlueFromBRedCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name)
		);
	}

	/// <summary>
	/// Converts a span of three-channel anisotropy texels from the angle form to the vector form TinyFFR uses internally.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Use this to convert an angle-formatted texture ahead of time.
	/// </para>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Angle-formatted maps instead store that data as a single channel of values indicating an angle of the effect and another channel
	/// indicating the strength of the effect.
	/// </para>
	/// </remarks>
	/// <param name="texels">The texels to convert, in place.</param>
	/// <param name="zeroDirection">Which direction across the surface the channel's lowest value stands for.</param>
	/// <param name="encodedRange">Whether the channel's full range of values covers a complete turn or a half turn.</param>
	/// <param name="encodedAnticlockwise">Whether increasing values turn anticlockwise across the surface. Pass <see langword="false"/> where they turn clockwise instead.</param>
	/// <param name="strengthChannel">Which channel of the file holds the strength of the effect, or <see langword="null"/> if it holds none, in which case every texel is taken to be at full strength.</param>
	static void ConvertRadialAngleToVectorFormatAnisotropy(Span<TexelRgb24> texels, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel) {
		const float StrengthCoefficient = 1f / Byte.MaxValue;
		const float AngleCoefficientZeroTo180 = 0.5f / Byte.MaxValue;
		const float AngleCoefficientZeroTo360 = 1f / Byte.MaxValue;
		var angleAddition = Angle.From2DPolarAngle(zeroDirection) ?? Angle.Zero;
		var angleCoefficient = encodedRange == AnisotropyRadialAngleRange.ZeroTo180 ? AngleCoefficientZeroTo180 : AngleCoefficientZeroTo360;
		if (!encodedAnticlockwise) angleCoefficient *= -1f;

		if (strengthChannel is G or B) {
			for (var i = 0; i < texels.Length; ++i) {
				texels[i] = ITextureBuilder.CreateAnisotropyTexel(Angle.FromFullCircleFraction(texels[i].R * angleCoefficient) + angleAddition, texels[i][strengthChannel.Value] * StrengthCoefficient);
			}
		}
		else {
			for (var i = 0; i < texels.Length; ++i) {
				texels[i] = ITextureBuilder.CreateAnisotropyTexel(Angle.FromFullCircleFraction(texels[i].R * angleCoefficient) + angleAddition, ITextureBuilder.DefaultAnisotropyStrength);
			}
		}
	}
	/// <summary>
	/// Converts a span of four-channel anisotropy texels from the angle form to the vector form TinyFFR uses internally.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Use this to convert an angle-formatted texture ahead of time.
	/// </para>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Angle-formatted maps instead store that data as a single channel of values indicating an angle of the effect and another channel
	/// indicating the strength of the effect.
	/// </para>
	/// </remarks>
	/// <param name="texels">The texels to convert, in place.</param>
	/// <param name="zeroDirection">Which direction across the surface the channel's lowest value stands for.</param>
	/// <param name="encodedRange">Whether the channel's full range of values covers a complete turn or a half turn.</param>
	/// <param name="encodedAnticlockwise">Whether increasing values turn anticlockwise across the surface. Pass <see langword="false"/> where they turn clockwise instead.</param>
	/// <param name="strengthChannel">Which channel of the file holds the strength of the effect, or <see langword="null"/> if it holds none, in which case every texel is taken to be at full strength.</param>
	static void ConvertRadialAngleToVectorFormatAnisotropy(Span<TexelRgba32> texels, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel) {
		const float StrengthCoefficient = 1f / Byte.MaxValue;
		const float AngleCoefficientZeroTo180 = 0.5f / Byte.MaxValue;
		const float AngleCoefficientZeroTo360 = 1f / Byte.MaxValue;
		var angleAddition = Angle.From2DPolarAngle(zeroDirection) ?? Angle.Zero;
		var angleCoefficient = encodedRange == AnisotropyRadialAngleRange.ZeroTo180 ? AngleCoefficientZeroTo180 : AngleCoefficientZeroTo360;
		if (!encodedAnticlockwise) angleCoefficient *= -1f;

		if (strengthChannel is G or B or A) {
			for (var i = 0; i < texels.Length; ++i) {
				texels[i] = ITextureBuilder.CreateAnisotropyTexel(Angle.FromFullCircleFraction(texels[i].R * angleCoefficient) + angleAddition, texels[i][strengthChannel.Value] * StrengthCoefficient).ToRgba32();
			}
		}
		else {
			for (var i = 0; i < texels.Length; ++i) {
				texels[i] = ITextureBuilder.CreateAnisotropyTexel(Angle.FromFullCircleFraction(texels[i].R * angleCoefficient) + angleAddition, ITextureBuilder.DefaultAnisotropyStrength).ToRgba32();
			}
		}
	}
	/// <summary>
	/// Loads an anisotropy map whose direction is stored as an angle in a single channel.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Angle-formatted maps instead store that data as a single channel of values indicating an angle of the effect and another channel
	/// indicating the strength of the effect.
	/// </para>
	/// <para>
	/// Converting angle-formatted data to the vector form used internally takes some time at load. Where that matters,
	/// <see cref="ConvertRadialAngleToVectorFormatAnisotropy(Span{Materials.TexelRgb24}, Orientation2D, AnisotropyRadialAngleRange, bool, ColorChannel?)"/>
	/// can be used to do the conversion ahead of time.
	/// </para>
	/// <para>
	/// Anisotropy maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="zeroDirection">Which direction across the surface the channel's lowest value stands for.</param>
	/// <param name="encodedRange">Whether the channel's full range of values covers a complete turn or a half turn.</param>
	/// <param name="encodedAnticlockwise">Whether increasing values turn anticlockwise across the surface. Pass <see langword="false"/> where they turn clockwise instead.</param>
	/// <param name="strengthChannel">Which channel of the file holds the strength of the effect, or <see langword="null"/> if it holds none, in which case every texel is taken to be at full strength.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan<char> filePath, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel, Quality? compressionQuality = null) => LoadAnisotropyMapRadialAngleFormatted(filePath, zeroDirection, encodedRange, encodedAnticlockwise, strengthChannel, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan{char}, Orientation2D, AnisotropyRadialAngleRange, bool, ColorChannel?, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan<char> filePath, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel, Quality? compressionQuality, ReadOnlySpan<char> name) {
		var includesAlphaChannel = ReadTextureMetadata(filePath).IncludesAlphaChannel;
		return LoadTexture(
			filePath,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with {
				ProcessingToApply = CreateRadialAngleAnisotropyProcessingConfig(includesAlphaChannel, zeroDirection, encodedRange, encodedAnticlockwise, strengthChannel)
			},
			new TextureReadConfig { IncludeWAlphaChannel = includesAlphaChannel, ForceWAlphaChannelPresence = includesAlphaChannel }
		);
	}
	/// <inheritdoc cref="LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan{char}, Orientation2D, AnisotropyRadialAngleRange, bool, ColorChannel?, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan<byte> data, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		var includesAlphaChannel = ReadTextureMetadata(data).IncludesAlphaChannel;
		return LoadTexture(
			data,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with {
				ProcessingToApply = CreateRadialAngleAnisotropyProcessingConfig(includesAlphaChannel, zeroDirection, encodedRange, encodedAnticlockwise, strengthChannel)
			},
			new TextureReadConfig { IncludeWAlphaChannel = includesAlphaChannel, ForceWAlphaChannelPresence = includesAlphaChannel }
		);
	}
	/// <summary>
	/// Loads an anisotropy map from separate angle-formatted direction and strength files, converting as it loads.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Angle-formatted maps instead store that data as a single channel of values indicating an angle of the effect and another channel
	/// indicating the strength of the effect.
	/// </para>
	/// <para>
	/// Converting angle-formatted data to the vector form used internally takes some time at load. Where that matters,
	/// <see cref="ConvertRadialAngleToVectorFormatAnisotropy(Span{Materials.TexelRgb24}, Orientation2D, AnisotropyRadialAngleRange, bool, ColorChannel?)"/>
	/// can be used to do the conversion ahead of time.
	/// </para>
	/// <para>
	/// Anisotropy maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="radialAngleFilePath">The path of the angle-formatted anisotropy file to load. Must name an existing file in a supported format.</param>
	/// <param name="strengthFilePath">The path of the strength file to load. Must name an existing file in a supported format.</param>
	/// <param name="zeroDirection">Which direction across the surface the channel's lowest value stands for.</param>
	/// <param name="encodedRange">Whether the channel's full range of values covers a complete turn or a half turn.</param>
	/// <param name="encodedAnticlockwise">Whether increasing values turn anticlockwise across the surface. Pass <see langword="false"/> where they turn clockwise instead.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan<char> radialAngleFilePath, ReadOnlySpan<char> strengthFilePath, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, Quality? compressionQuality = null) {
		var a = Path.GetFileName(radialAngleFilePath);
		var b = Path.GetFileName(strengthFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadAnisotropyMapRadialAngleFormatted(radialAngleFilePath, strengthFilePath, zeroDirection, encodedRange, encodedAnticlockwise, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan{char}, ReadOnlySpan{char}, Orientation2D, AnisotropyRadialAngleRange, bool, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan<char> radialAngleFilePath, ReadOnlySpan<char> strengthFilePath, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTexture(
			radialAngleFilePath,
			strengthFilePath,
			RadialAngleAnisotropyCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with {
				ProcessingToApply = CreateRadialAngleAnisotropyProcessingConfig(false, zeroDirection, encodedRange, encodedAnticlockwise, B)
			}
		);
	}
	/// <inheritdoc cref="LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan{char}, ReadOnlySpan{char}, Orientation2D, AnisotropyRadialAngleRange, bool, Quality?)"/>
	/// <param name="radialAngleData">The contents of the angle-formatted anisotropy file to load. Must be in a supported format.</param>
	/// <param name="strengthData">The contents of the strength file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadAnisotropyMapRadialAngleFormatted(ReadOnlySpan<byte> radialAngleData, ReadOnlySpan<byte> strengthData, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTexture(
			radialAngleData,
			strengthData,
			RadialAngleAnisotropyCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with {
				ProcessingToApply = CreateRadialAngleAnisotropyProcessingConfig(false, zeroDirection, encodedRange, encodedAnticlockwise, B)
			}
		);
	}

	/// <summary>
	/// Asynchronously loads an anisotropy map whose direction is stored as an angle in a single channel.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Angle-formatted maps instead store that data as a single channel of values indicating an angle of the effect and another channel
	/// indicating the strength of the effect.
	/// </para>
	/// <para>
	/// Converting angle-formatted data to the vector form used internally takes some time at load. Where that matters,
	/// <see cref="ConvertRadialAngleToVectorFormatAnisotropy(Span{Materials.TexelRgb24}, Orientation2D, AnisotropyRadialAngleRange, bool, ColorChannel?)"/>
	/// can be used to do the conversion ahead of time.
	/// </para>
	/// <para>
	/// Anisotropy maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="zeroDirection">Which direction across the surface the channel's lowest value stands for.</param>
	/// <param name="encodedRange">Whether the channel's full range of values covers a complete turn or a half turn.</param>
	/// <param name="encodedAnticlockwise">Whether increasing values turn anticlockwise across the surface. Pass <see langword="false"/> where they turn clockwise instead.</param>
	/// <param name="strengthChannel">Which channel of the file holds the strength of the effect, or <see langword="null"/> if it holds none, in which case every texel is taken to be at full strength.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan<char> filePath, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel, Quality? compressionQuality = null) => LoadAnisotropyMapRadialAngleFormattedAsync(filePath, zeroDirection, encodedRange, encodedAnticlockwise, strengthChannel, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan{char}, Orientation2D, AnisotropyRadialAngleRange, bool, ColorChannel?, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan<char> filePath, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel, Quality? compressionQuality, ReadOnlySpan<char> name) {
		var includesAlphaChannel = ReadTextureMetadata(filePath).IncludesAlphaChannel;
		return LoadTextureAsync(
			filePath,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with {
				ProcessingToApply = CreateRadialAngleAnisotropyProcessingConfig(includesAlphaChannel, zeroDirection, encodedRange, encodedAnticlockwise, strengthChannel)
			},
			new TextureReadConfig { IncludeWAlphaChannel = includesAlphaChannel, ForceWAlphaChannelPresence = includesAlphaChannel }
		);
	}
	/// <inheritdoc cref="LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan{char}, Orientation2D, AnisotropyRadialAngleRange, bool, ColorChannel?, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan<byte> data, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, ColorChannel? strengthChannel, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		var includesAlphaChannel = ReadTextureMetadata(data).IncludesAlphaChannel;
		return LoadTextureAsync(
			data,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with {
				ProcessingToApply = CreateRadialAngleAnisotropyProcessingConfig(includesAlphaChannel, zeroDirection, encodedRange, encodedAnticlockwise, strengthChannel)
			},
			new TextureReadConfig { IncludeWAlphaChannel = includesAlphaChannel, ForceWAlphaChannelPresence = includesAlphaChannel }
		);
	}
	/// <summary>
	/// Asynchronously loads an anisotropy map from separate angle-formatted direction and strength files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// Anisotropy describes surfaces that reflect light unevenly in different directions, as brushed metal does: its highlights
	/// stretch along the direction of the brushing rather than forming a round spot. Vector-formatted maps store the direction as a
	/// vector across the surface in the first two channels, and the strength of the effect in the third.
	/// </para>
	/// <para>
	/// Angle-formatted maps instead store that data as a single channel of values indicating an angle of the effect and another channel
	/// indicating the strength of the effect.
	/// </para>
	/// <para>
	/// Converting angle-formatted data to the vector form used internally takes some time at load. Where that matters,
	/// <see cref="ConvertRadialAngleToVectorFormatAnisotropy(Span{Materials.TexelRgb24}, Orientation2D, AnisotropyRadialAngleRange, bool, ColorChannel?)"/>
	/// can be used to do the conversion ahead of time.
	/// </para>
	/// <para>
	/// Anisotropy maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="radialAngleFilePath">The path of the angle-formatted anisotropy file to load. Must name an existing file in a supported format.</param>
	/// <param name="strengthFilePath">The path of the strength file to load. Must name an existing file in a supported format.</param>
	/// <param name="zeroDirection">Which direction across the surface the channel's lowest value stands for.</param>
	/// <param name="encodedRange">Whether the channel's full range of values covers a complete turn or a half turn.</param>
	/// <param name="encodedAnticlockwise">Whether increasing values turn anticlockwise across the surface. Pass <see langword="false"/> where they turn clockwise instead.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan<char> radialAngleFilePath, ReadOnlySpan<char> strengthFilePath, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, Quality? compressionQuality = null) {
		var a = Path.GetFileName(radialAngleFilePath);
		var b = Path.GetFileName(strengthFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadAnisotropyMapRadialAngleFormattedAsync(radialAngleFilePath, strengthFilePath, zeroDirection, encodedRange, encodedAnticlockwise, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Orientation2D, AnisotropyRadialAngleRange, bool, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan<char> radialAngleFilePath, ReadOnlySpan<char> strengthFilePath, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTextureAsync(
			radialAngleFilePath,
			strengthFilePath,
			RadialAngleAnisotropyCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with {
				ProcessingToApply = CreateRadialAngleAnisotropyProcessingConfig(false, zeroDirection, encodedRange, encodedAnticlockwise, B)
			}
		);
	}
	/// <inheritdoc cref="LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Orientation2D, AnisotropyRadialAngleRange, bool, Quality?)"/>
	/// <param name="radialAngleData">The contents of the angle-formatted anisotropy file to load. Must be in a supported format.</param>
	/// <param name="strengthData">The contents of the strength file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadAnisotropyMapRadialAngleFormattedAsync(ReadOnlySpan<byte> radialAngleData, ReadOnlySpan<byte> strengthData, Orientation2D zeroDirection, AnisotropyRadialAngleRange encodedRange, bool encodedAnticlockwise, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTextureAsync(
			radialAngleData,
			strengthData,
			RadialAngleAnisotropyCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name) with {
				ProcessingToApply = CreateRadialAngleAnisotropyProcessingConfig(false, zeroDirection, encodedRange, encodedAnticlockwise, B)
			}
		);
	}
	#endregion

	#region Clearcoat
	/// <summary>
	/// Loads a clearcoat map, which describes a thin glossy layer over the top of a surface.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A clearcoat is a thin glossy layer over the top of a surface, like lacquer or wax, which reflects light in its own
	/// right on top of whatever the surface beneath it does. The first channel holds the coat's thickness and the second its
	/// roughness.
	/// </para>
	/// <para>
	/// Clearcoat maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadClearCoatMap(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) => LoadClearCoatMap(filePath, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadClearCoatMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadClearCoatMap(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) => LoadTexture(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataTwoChannelMax, compressionQuality, name));
	/// <inheritdoc cref="LoadClearCoatMap(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadClearCoatMap(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) => LoadTexture(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataTwoChannelMax, compressionQuality, name));
	/// <summary>
	/// Loads a clearcoat map by combining separate thickness and roughness files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A clearcoat is a thin glossy layer over the top of a surface, like lacquer or wax, which reflects light in its own
	/// right on top of whatever the surface beneath it does. The first channel holds the coat's thickness and the second its
	/// roughness.
	/// </para>
	/// <para>
	/// Where separate files hold each piece of data, this loads them and packs them in to one texture's channels. The result
	/// takes the largest width and height of any of the 2 sources.
	/// </para>
	/// <para>
	/// Clearcoat maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="thicknessFilePath">The path of the thickness file to load. Must name an existing file in a supported format.</param>
	/// <param name="roughnessFilePath">The path of the roughness file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	Texture LoadClearCoatMap(ReadOnlySpan<char> thicknessFilePath, ReadOnlySpan<char> roughnessFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(thicknessFilePath);
		var b = Path.GetFileName(roughnessFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadClearCoatMap(thicknessFilePath, roughnessFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadClearCoatMap(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadClearCoatMap(ReadOnlySpan<char> thicknessFilePath, ReadOnlySpan<char> roughnessFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTexture(
			thicknessFilePath,
			roughnessFilePath,
			ClearCoatCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataTwoChannelMax, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadClearCoatMap(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="thicknessData">The contents of the thickness file to load. Must be in a supported format.</param>
	/// <param name="roughnessData">The contents of the roughness file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	Texture LoadClearCoatMap(ReadOnlySpan<byte> thicknessData, ReadOnlySpan<byte> roughnessData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTexture(
			thicknessData,
			roughnessData,
			ClearCoatCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataTwoChannelMax, compressionQuality, name)
		);
	}

	/// <summary>
	/// Asynchronously loads a clearcoat map, which describes a thin glossy layer over the top of a surface.
	/// </summary>
	/// <remarks>
	///  <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// A clearcoat is a thin glossy layer over the top of a surface, like lacquer or wax, which reflects light in its own
	/// right on top of whatever the surface beneath it does. The first channel holds the coat's thickness and the second its
	/// roughness.
	/// </para>
	/// <para>
	/// Clearcoat maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="filePath">The path of the image file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadClearCoatMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality = null) => LoadClearCoatMapAsync(filePath, compressionQuality, Path.GetFileName(filePath));
	/// <inheritdoc cref="LoadClearCoatMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadClearCoatMapAsync(ReadOnlySpan<char> filePath, Quality? compressionQuality, ReadOnlySpan<char> name) => LoadTextureAsync(filePath, TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataTwoChannelMax, compressionQuality, name));
	/// <inheritdoc cref="LoadClearCoatMapAsync(ReadOnlySpan{char}, Quality?)"/>
	/// <param name="data">The contents of the image file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadClearCoatMapAsync(ReadOnlySpan<byte> data, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) => LoadTextureAsync(data, TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataTwoChannelMax, compressionQuality, name));
	/// <summary>
	/// Asynchronously loads a clearcoat map by combining separate thickness and roughness files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The asynchronous counterpart to the method of the same name without the <c>Async</c> suffix. The returned operation
	/// must be consumed exactly once; see <see cref="Threading.TinyFfrAsyncOperation{T}"/>.
	/// </para>
	/// <para>
	/// A clearcoat is a thin glossy layer over the top of a surface, like lacquer or wax, which reflects light in its own
	/// right on top of whatever the surface beneath it does. The first channel holds the coat's thickness and the second its
	/// roughness.
	/// </para>
	/// <para>
	/// Clearcoat maps are loaded in linear colourspace.
	/// </para>
	/// </remarks>
	/// <param name="thicknessFilePath">The path of the thickness file to load. Must name an existing file in a supported format.</param>
	/// <param name="roughnessFilePath">The path of the roughness file to load. Must name an existing file in a supported format.</param>
	/// <param name="compressionQuality">How aggressively to compress the texture in video memory, or <see langword="null"/> not to compress it at all. Note that compression takes time, slowing the load process down. Lower compression quality levels are faster; higher levels should generally only be used when baking assets (via the <see cref="IAssetBakery" />) as they take a considerable amount of time.</param>
	TinyFfrAsyncOperation<Texture> LoadClearCoatMapAsync(ReadOnlySpan<char> thicknessFilePath, ReadOnlySpan<char> roughnessFilePath, Quality? compressionQuality = null) {
		var a = Path.GetFileName(thicknessFilePath);
		var b = Path.GetFileName(roughnessFilePath);
		Span<char> name = stackalloc char[SpanUtils.GetConcatenatedLength(a, "+", b)];
		SpanUtils.Concatenate(name, a, "+", b);

		return LoadClearCoatMapAsync(thicknessFilePath, roughnessFilePath, compressionQuality, name);
	}
	/// <inheritdoc cref="LoadClearCoatMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadClearCoatMapAsync(ReadOnlySpan<char> thicknessFilePath, ReadOnlySpan<char> roughnessFilePath, Quality? compressionQuality, ReadOnlySpan<char> name) {
		return LoadCombinedTextureAsync(
			thicknessFilePath,
			roughnessFilePath,
			ClearCoatCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataTwoChannelMax, compressionQuality, name)
		);
	}
	/// <inheritdoc cref="LoadClearCoatMapAsync(ReadOnlySpan{char}, ReadOnlySpan{char}, Quality?)"/>
	/// <param name="thicknessData">The contents of the thickness file to load. Must be in a supported format.</param>
	/// <param name="roughnessData">The contents of the roughness file to load. Must be in a supported format.</param>
	/// <param name="name">The name to give the texture. May be left empty.</param>
	TinyFfrAsyncOperation<Texture> LoadClearCoatMapAsync(ReadOnlySpan<byte> thicknessData, ReadOnlySpan<byte> roughnessData, Quality? compressionQuality = null, ReadOnlySpan<char> name = default) {
		return LoadCombinedTextureAsync(
			thicknessData,
			roughnessData,
			ClearCoatCombinationConfig,
			TextureCreationConfig.ForDataTexture(TextureDataType.LinearDataTwoChannelMax, compressionQuality, name)
		);
	}
	#endregion
}
