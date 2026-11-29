// Created on 2026-06-29 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.IO;
using System.Text;
using Egodystonic.TinyFFR.Assets.Baking;
using Egodystonic.TinyFFR.Assets.Local;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Materials.Local;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Assets.Meshes.Local;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;
using static Egodystonic.TinyFFR.Assets.Baking.BakedResourceSchemata;

namespace Egodystonic.TinyFFR.Assets.Text;

sealed unsafe class LocalFontLoader : IFontImplProvider, IResourceDirectory<Font>, IDisposable, ILocalResourceImplProvider {
	readonly record struct RenderedTextData(ManagedStringPool.RentedStringHandle Text, TextJustification Justification, PooledHeapMemory<MeshVertex> Vertices, PooledHeapMemory<VertexTriangle> Triangles, XYPair<float> Size);
	readonly record struct AtlasRuneData(XYPair<float> AtlasUVOffset, XYPair<float> AtlasUVSize, XYPair<float> NibOffset, float AdvanceWidth);
	readonly record struct TextLineRecord(int StartVertexIndex, float Width, float MinX, float MaxX);
	readonly record struct FontData(Texture Atlas, float Ascent, float Descent, float LineAdvance, Rune LineBreakRune, ArrayPoolBackedMap<Rune, AtlasRuneData> RuneMap, ArrayPoolBackedMap<ulong, float> KerningMap, ArrayPoolBackedMap<ResourceHandle<FontPen>, PenData> ActivePens, ArrayPoolBackedMap<ResourceHandle<FontString>, StringData> ActiveStrings, ArrayPoolBackedLruCache<int, RenderedTextData> RenderedTextCache);
	readonly record struct PenData(ResourceHandle<Font> OwningFont, Material Material);
	readonly record struct StringData(ResourceHandle<Font> OwningFont, Mesh Mesh, XYPair<float> Size);

	const string DefaultFontName = "Unnamed Font";
	const int SdfRenderPadding = 5; // Changes to this require changing the text shader | Defines the max outline width (but because we do single-pass rendering for now too high values overlap glyphs)
	const int AdditionalAtlasGlyphCellPadding = 2; // Any lower risks interference from bilinear filtering
	const int ReservedBackgroundBlockDimension = 3;
	const byte SdfOnEdgeValue = 180; // Changes to this require changing the text shader | Defines the crossover point (on the 0 to 255 scale) where anything lower becomes 'outline' -- higher is better to give more resolution
	const float SdfPixelDistScale = SdfOnEdgeValue / (float) SdfRenderPadding;
	const float DefaultFontHeight = 0.1f;
	static readonly int[] _atlasSizeTargets = [ 1024, 2048, 4096, 8192 ];
	static readonly int[] _sdfRenderHeightTargets = [ 64, 48, 32 ];
	readonly LocalFactoryGlobalObjectGroup _globals;
	readonly LocalAssetLoaderConfig _config;
	readonly LocalMeshBuilder _meshBuilder;
	readonly LocalTextureBuilder _textureBuilder;
	readonly LocalMaterialBuilder _materialBuilder;
	readonly MapPool<Rune, AtlasRuneData> _runeMapPool = new();
	readonly MapPool<ulong, float> _kerningMapPool = new();
	readonly MapPool<ResourceHandle<FontPen>, PenData> _penMapPool = new();
	readonly MapPool<ResourceHandle<FontString>, StringData> _stringMapPool = new();
	readonly ArrayPoolBackedObjectPool<ArrayPoolBackedLruCache<int, RenderedTextData>, LocalFontLoader> _renderedTextCachePool;
	readonly MapPool<Rune, int> _fontLoadRuneToGlyphMapMap = new();
	readonly ArrayPoolBackedMap<ResourceHandle<Font>, FontData> _activeFonts = new();
	readonly ArrayPoolBackedMap<ResourceHandle<FontPen>, ResourceHandle<Font>> _activePenOwners = new();
	readonly ArrayPoolBackedMap<ResourceHandle<FontString>, ResourceHandle<Font>> _activeStringOwners = new();
	readonly LocalFontPenImplProvider _penImplProvider;
	readonly LocalFontStringImplProvider _stringImplProvider;
	readonly WorkerJobSyncHelper<LocalFontLoader, FontLoadContext, FontCreationConfig> _fontLoadWorkerSyncHelper;
	nuint _prevHandleId = 0U;
	bool _isDisposed = false;
	
	static ArrayPoolBackedLruCache<int, RenderedTextData> CreateNewTextCache(LocalFontLoader @this) => new(Int32.Max(@this._config.MaxCachedTextMeshesPerFont, 1), &TextCacheEvictionHandler, @this);
	static void TextCacheEvictionHandler(object? localFontLoader, int textHash, RenderedTextData data) {
		var @this = (LocalFontLoader) localFontLoader!;
		@this._globals.StringPool.Return(data.Text);
		data.Vertices.Dispose();
		data.Triangles.Dispose();
	}

	static ulong PackRunePair(Rune first, Rune second) => ((ulong) (uint) first.Value << 32) | (uint) second.Value;

	public LocalFontLoader(LocalFactoryGlobalObjectGroup globals, LocalAssetLoaderConfig config, LocalMeshBuilder meshBuilder, LocalTextureBuilder textureBuilder, LocalMaterialBuilder materialBuilder) {
		_globals = globals;
		_config = config;
		_meshBuilder = meshBuilder;
		_textureBuilder = textureBuilder;
		_materialBuilder = materialBuilder;
		_renderedTextCachePool = new(&CreateNewTextCache, this);
		_penImplProvider = new(this);
		_stringImplProvider = new(this);
		_fontLoadWorkerSyncHelper = new(this, _globals.HeapPool.ThreadSafeWrapper, _globals.PrimaryThreadDispatcher, _globals.SynchronousWorkScheduler, _globals.ThreadPoolWorkScheduler);
	}

	#region Creation
	sealed class FontLoadContext : WorkerJobSyncHelper<LocalFontLoader, FontLoadContext, FontCreationConfig>.WorkerJobSyncHelperContext {
		// Primary thread owned
		public ArrayPoolBackedMap<Rune, int> FontLoadRuneToGlyphMap { get; set; } = null!;
		public ArrayPoolBackedMap<Rune, AtlasRuneData> RuneMap { get; set; } = null!;
		public ArrayPoolBackedMap<ulong, float> KerningMap { get; set; } = null!;
		public EmbeddedResourceResolver.ResourceDataRef? DataRef { get; set; } = null;
		public AssetLoadContextDataSource Source { get; } = new();
	
		// Worker thead owned
		public PooledHeapMemory<TexelRgb24>? TexelBuffer { get; set; }		
		public int AtlasDimension { get; set; }
		public float Ascent { get; set; }
		public float Descent { get; set; }
		public float LineAdvance { get; set; }
		public Rune LineBreakRune { get; set; }

		public override void TearDown() {
			TexelBuffer?.Dispose();
			TexelBuffer = null;
			if (FontLoadRuneToGlyphMap != null) Self._fontLoadRuneToGlyphMapMap.Return(FontLoadRuneToGlyphMap);
			if (RuneMap != null) Self._runeMapPool.Return(RuneMap);
			if (KerningMap != null) Self._kerningMapPool.Return(KerningMap);
			Source.Reset();
			HeapPool = null!;
			DataRef = null;
			RuneMap = null!;
			KerningMap = null!;
			FontLoadRuneToGlyphMap = null!;
			Self = null!;
		}

		public override void Dispose() { /* no-op */ }
	}
	
	EmbeddedResourceResolver.ResourceDataRef GetResourceDataRefForBuiltInFont(BuiltInFont font) {
		return font switch {
			BuiltInFont.Serif => EmbeddedResourceResolver.GetResource("Assets.Text.builtin_font_dejavu_serif.zip"),
			BuiltInFont.Monospace => EmbeddedResourceResolver.GetResource("Assets.Text.builtin_font_dejavu_mono.zip"),
			_ => EmbeddedResourceResolver.GetResource("Assets.Text.builtin_font_dejavu_sans.zip")
		};
	}
	
	void SetUpContext(FontLoadContext context, ReadOnlySpan<char> name) {
		context.FontLoadRuneToGlyphMap = _fontLoadRuneToGlyphMapMap.Rent();
		context.RuneMap = _runeMapPool.Rent();
		context.KerningMap = _kerningMapPool.Rent();
		context.SetName(name);
	}
	public Font LoadFont(BuiltInFont font, in FontCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		
		var contextWrapper = _fontLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.DataRef = GetResourceDataRefForBuiltInFont(font);
		SetUpContext(
			contextWrapper.Context,
			!config.Name.IsEmpty ? config.Name : (font switch {
				BuiltInFont.Serif => "Built-In Font 'Serif'",
				BuiltInFont.Monospace => "Built-In Font 'Monospace'",
				_ => "Built-In Font 'Sans-Serif'",
			})
		);
		
		return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadFontCore, in config);
	}
	public Font LoadFont(ReadOnlySpan<char> fontFilePath, in FontCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		
		var contextWrapper = _fontLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsFilePath(fontFilePath, _globals.HeapPool);
		SetUpContext(contextWrapper.Context, !config.Name.IsEmpty ? config.Name : Path.GetFileName(fontFilePath));
		
		return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadFontCore, in config);
	}
	public TinyFfrAsyncOperation<Font> LoadFontAsync(BuiltInFont font, in FontCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		
		var contextWrapper = _fontLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.DataRef = GetResourceDataRefForBuiltInFont(font);
		SetUpContext(
			contextWrapper.Context,
			!config.Name.IsEmpty ? config.Name : (font switch {
				BuiltInFont.Serif => "Built-In Font 'Serif'",
				BuiltInFont.Monospace => "Built-In Font 'Monospace'",
				_ => "Built-In Font 'Sans-Serif'",
			})
		);
		
		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadFontCore, in config);
	}
	public TinyFfrAsyncOperation<Font> LoadFontAsync(ReadOnlySpan<char> fontFilePath, in FontCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		
		var contextWrapper = _fontLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsFilePath(fontFilePath, _globals.HeapPool);
		SetUpContext(contextWrapper.Context, !config.Name.IsEmpty ? config.Name : Path.GetFileName(fontFilePath));
		
		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadFontCore, in config);
	}


	public Font LoadFont(ReadOnlySpan<byte> fontData, in FontCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		LocalAssetLoader.ThrowIfAssetDataIsEmpty(fontData, nameof(fontData));

		var contextWrapper = _fontLoadWorkerSyncHelper.CreateContextWrapper();
		fixed (byte* fontDataPtr = fontData) {
			contextWrapper.Context.Source.SetAsBorrowedReference(fontDataPtr, fontData.Length, default, _globals.HeapPool);
			SetUpContext(contextWrapper.Context, config.Name);
			return contextWrapper.DispatchResourceReturningSynchronousOperation(&LoadFontCore, in config);
		}
	}
	public TinyFfrAsyncOperation<Font> LoadFontAsync(ReadOnlySpan<byte> fontData, in FontCreationConfig config) {
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();
		LocalAssetLoader.ThrowIfAssetDataIsEmpty(fontData, nameof(fontData));

		var contextWrapper = _fontLoadWorkerSyncHelper.CreateContextWrapper();
		contextWrapper.Context.Source.SetAsOwnedBinarySpan(fontData, default, _globals.HeapPool);
		SetUpContext(contextWrapper.Context, config.Name);

		return contextWrapper.DispatchResourceReturningAsynchronousOperation(&LoadFontCore, in config);
	}

	static int GetAtlasCellHeight(int renderHeight) => renderHeight + SdfRenderPadding * 2 + AdditionalAtlasGlyphCellPadding;
	static (int RenderHeight, float ScalingConstant, int AtlasDimension, float Ascent, float Descent, float LineGap) DetermineAppropriateFontRenderMetrics(UIntPtr fontHandle, ArrayPoolBackedMap<Rune, int> fontLoadRuneToGlyphMap, in FontCreationConfig config) {
		// Assumes _fontLoadRuneToGlyphMap has been populated
		
		for (var i = 0; i < _atlasSizeTargets.Length; ++i) {
			var heightTargetRange = i == _atlasSizeTargets.Length - 1 
				? new Range(0, ^0)
				: new Range(0, 1);

			var heightTargets = _sdfRenderHeightTargets.AsSpan(heightTargetRange);
			for (var j = 0; j < heightTargets.Length; ++j) {
				FontGetVerticalMetrics(
					fontHandle,
					heightTargets[j],
					out var scalingConstant,
					out var ascent,
					out var descent,
					out var lineGap
				).ThrowIfFailure();
				
				var cellHeight = GetAtlasCellHeight(heightTargets[j]);
				
				var numRowsRemaining = _atlasSizeTargets[i] / cellHeight;
				var texelsRemainingInCurrentRow = _atlasSizeTargets[i] - (ReservedBackgroundBlockDimension + AdditionalAtlasGlyphCellPadding);
				
				for (var r = 0; r < config.SupportedRunes.Length; ++r) {
					var glyphIndex = fontLoadRuneToGlyphMap[config.SupportedRunes[r]];
					if (glyphIndex == 0) continue;

					FontGetSdfBufferDimensions(
						fontHandle,
						glyphIndex,
						scalingConstant,
						SdfRenderPadding,
						out var width,
						out _
					).ThrowIfFailure();
					
					if (width <= 0) continue;
					if (width > _atlasSizeTargets[i]) goto atlasTooSmall;
					
					if (width > texelsRemainingInCurrentRow) {
						--numRowsRemaining;
						if (numRowsRemaining == 0) goto atlasTooSmall;
						texelsRemainingInCurrentRow = _atlasSizeTargets[i];
					}
					texelsRemainingInCurrentRow -= width + AdditionalAtlasGlyphCellPadding;
				}
				
				return (heightTargets[j], scalingConstant, _atlasSizeTargets[i], ascent, descent, lineGap);
				atlasTooSmall: continue;
			}
		}
		
		throw new InvalidOperationException(
			$"Can not load font because the requested rune set " +
			$"({config.SupportedRunes.Length} runes) is too large " +
			$"to fit in a pre-baked font atlas. TinyFFR does not yet " +
			$"support dynamic font atlas writing for larger rune sets."
		);
	}
	static Font LoadFontCore(FontLoadContext context, in FontCreationConfig config) {
		byte* ttfFileStreamPtr;
		int ttfFileStreamLengthBytes;
		PooledHeapMemory<byte>? ttfFileData = null;
		GCHandle? ttfFixedFileDataHandle = null;
		nuint fontHandle = default;
		InteropResult? fontLoadInteropResult = null;
		
		try {
			if (context.DataRef is { } dataRef) {
				ttfFileStreamPtr = (byte*) dataRef.DataPtr;
				ttfFileStreamLengthBytes = dataRef.DataLenBytes;
			}
			else if (context.Source.Type == AssetLoadContextDataSourceType.BorrowedReference) {
				var borrowedRef = context.Source.AsBorrowedReference;
				ttfFileStreamPtr = borrowedRef.Pointer;
				ttfFileStreamLengthBytes = borrowedRef.LengthBytes;
			}
			else if (context.Source.Type != AssetLoadContextDataSourceType.Unset) {
				try {
					ttfFileData = context.Source.TakeOrExtractToHeapPoolBuffer(context.HeapPool, "font file");
				}
				catch (Exception e) {
					context.Source.RethrowWrappedExceptionIfSetAsMissingFilePath(e);
					throw new InvalidOperationException("Error occured when reading and/or loading font file.", e);
				}
				
				ttfFixedFileDataHandle = ttfFileData.Value.FixData();
				ttfFileStreamPtr = (byte*) ttfFixedFileDataHandle.Value.AddrOfPinnedObject();
				ttfFileStreamLengthBytes = ttfFileData.Value.Span.Length;
			}
			else {
				throw new InvalidOperationException("No data ref, file path or data set in context (this is a bug in TinyFFR).");
			}
			
			fontLoadInteropResult = FontLoad(
				ttfFileStreamPtr,
				ttfFileStreamLengthBytes, 
				0, 
				out fontHandle
			);
			fontLoadInteropResult.Value.ThrowIfFailure();
			var runes = config.SupportedRunes;
		
			context.FontLoadRuneToGlyphMap.Clear();
			for (var r = 0; r < runes.Length; ++r) {
				FontGetCodepointGlyphIndex(
					fontHandle,
					runes[r].Value,
					out var glyphIndex
				).ThrowIfFailure();
				context.FontLoadRuneToGlyphMap[runes[r]] = glyphIndex;
			}
			
			var (renderHeight, scalingConstant, atlasDimension, ascent, descent, lineGap) = DetermineAppropriateFontRenderMetrics(fontHandle, context.FontLoadRuneToGlyphMap, in config);
			var atlasDimensionReciprocal = 1f / atlasDimension;
			var cellHeight = GetAtlasCellHeight(renderHeight);
			var texelBuffer = context.HeapPool.Borrow<TexelRgb24>(atlasDimension * atlasDimension);
			context.TexelBuffer = texelBuffer;
			texelBuffer.Span.Clear();
			for (var row = 0; row < ReservedBackgroundBlockDimension; ++row) {
				for (var column = 0; column < ReservedBackgroundBlockDimension; ++column) {
					texelBuffer.Span[row * atlasDimension + column] = new TexelRgb24(0, 0, 255);
				}
			}
			var nib = new XYPair<int>(ReservedBackgroundBlockDimension + AdditionalAtlasGlyphCellPadding, 0);
			
			for (var r = 0; r < runes.Length; ++r) {
				if (context.FontLoadRuneToGlyphMap[runes[r]] == 0) continue;

				FontGetGlyphAdvance(fontHandle, context.FontLoadRuneToGlyphMap[runes[r]], out var rawAdvance).ThrowIfFailure();
				var advanceWidth = rawAdvance * scalingConstant * atlasDimensionReciprocal;

				byte* potentialBufferPtr = null;
				try {
					FontGenerateSdfBuffer(
						fontHandle,
						context.FontLoadRuneToGlyphMap[runes[r]],
						scalingConstant,
						SdfRenderPadding,
						SdfOnEdgeValue,
						SdfPixelDistScale,
						out var bufferWidth,
						out var bufferHeight,
						out var xOffset,
						out var yOffset,
						out potentialBufferPtr
					).ThrowIfFailure();
					
					if (potentialBufferPtr == null || bufferWidth == 0 || bufferHeight == 0) {
						context.RuneMap[runes[r]] = new AtlasRuneData(XYPair<float>.Zero, XYPair<float>.Zero, XYPair<float>.Zero, advanceWidth);
						continue;
					}
					if (nib.X + bufferWidth > atlasDimension) {
						nib = (0, nib.Y + cellHeight);
						if (bufferWidth > atlasDimension || nib.Y + cellHeight > atlasDimension) {
							throw new InvalidOperationException("Ran out of atlas space when generating font (this is a bug in TinyFFR).");
						}
					}
					
					bufferHeight = Int32.Min(bufferHeight, cellHeight);
					for (var row = 0; row < bufferHeight; ++row) {
						var verticalNibOffset = bufferHeight - (row + 1); // Because stb returns bitmap in top-to-bottom order
						var spanStartIndex = (verticalNibOffset + nib.Y) * atlasDimension + nib.X;
						var bufferStartIndex = row * bufferWidth;
						for (var column = 0; column < bufferWidth; ++column) {
							var sdfValue = potentialBufferPtr[bufferStartIndex + column];
							texelBuffer.Span[spanStartIndex + column] = new TexelRgb24(sdfValue, sdfValue, 0);
						}
					}
					
					context.RuneMap[runes[r]] = new AtlasRuneData(
						nib.Cast<float>() * atlasDimensionReciprocal,
						new XYPair<float>(bufferWidth, bufferHeight) * atlasDimensionReciprocal, 
						new XYPair<float>(xOffset, yOffset) * atlasDimensionReciprocal,
						advanceWidth
					);
					
					nib = nib with { X = nib.X + bufferWidth + AdditionalAtlasGlyphCellPadding };
				}
				finally {
					if (potentialBufferPtr != null) FontFreeSdfBuffer(potentialBufferPtr).ThrowIfFailure();
				}
			}

			FontGetKerningDataPresent(fontHandle, out var fontHasKerningData).ThrowIfFailure();
			if (fontHasKerningData) {
				for (var first = 0; first < runes.Length; ++first) {
					var firstGlyphIndex = context.FontLoadRuneToGlyphMap[runes[first]];
					if (firstGlyphIndex == 0) continue;

					for (var second = 0; second < runes.Length; ++second) {
						var secondGlyphIndex = context.FontLoadRuneToGlyphMap[runes[second]];
						if (secondGlyphIndex == 0) continue;

						FontGetGlyphPairKernAdvance(fontHandle, firstGlyphIndex, secondGlyphIndex, out var rawKerningAdvance).ThrowIfFailure();
						if (rawKerningAdvance == 0) continue;
						context.KerningMap[PackRunePair(runes[first], runes[second])] = rawKerningAdvance * scalingConstant * atlasDimensionReciprocal;
					}
				}
			}
			
			context.AtlasDimension = atlasDimension; 
			context.Ascent = ascent * scalingConstant * atlasDimensionReciprocal; 
			context.Descent = descent * scalingConstant * atlasDimensionReciprocal; 
			context.LineAdvance = (ascent - descent + lineGap) * scalingConstant * atlasDimensionReciprocal * config.LineSpacingMultiplier;
			context.LineBreakRune = config.LineBreakRune;
			
			static Font Complete(FontLoadContext ctx) {
				ThreadSafetyTracker.AssertCurrentThreadIsPrimary();
				if (ctx.TexelBuffer is not { } texelBuffer) throw new InvalidOperationException("Texel buffer was null (this is a bug in TinyFFR).");
				
				var atlas = ctx.Self._textureBuilder.CreateTexture(
					texelBuffer.Span,
					new TextureGenerationConfig {
						Dimensions = new(ctx.AtlasDimension, ctx.AtlasDimension)
					},
					new TextureCreationConfig {
						DataType = TextureDataType.LinearData,
						GenerateMipMaps = false,
						RenderingConfig = new(disableTextureRepeat: true, disableTexelBlending: false, Quality.Standard),
						Name = ctx.Name
					}
				);
				
				ctx.Self._prevHandleId++;
				var handle = new ResourceHandle<Font>(ctx.Self._prevHandleId);
				ctx.Self._globals.StoreResourceNameOrDefaultIfEmpty(handle.Ident, ctx.Name, DefaultFontName);
				ctx.Self._activeFonts.Add(
					handle,
					new FontData(
						atlas,
						ctx.Ascent,
						ctx.Descent,
						ctx.LineAdvance,
						ctx.LineBreakRune,
						ctx.RuneMap,
						ctx.KerningMap,
						ctx.Self._penMapPool.Rent(),
						ctx.Self._stringMapPool.Rent(),
						ctx.Self._renderedTextCachePool.Rent()
					)
				);
				var result = ctx.Self.HandleToInstance(handle);
				ctx.Self._globals.DependencyTracker.RegisterOwnership(result, atlas);
				ctx.Self.RegisterInBakery(result, ctx.Self._activeFonts[handle], ctx.Name);
				ctx.RuneMap = null!;
				ctx.KerningMap = null!;
				return result;
			}
			
			return context.GenerateResourceOnPrimaryAndWait(&Complete);
		}
		finally {
			ttfFixedFileDataHandle?.Free();
			ttfFileData?.Dispose();
			if (fontLoadInteropResult is { } r && r) FontDispose(fontHandle).ThrowIfFailure();
		}
	}
	#endregion

	#region Baking
	void RegisterInBakery(Font resource, in FontData data, ReadOnlySpan<char> name) {
		if (!_globals.Bakery.Enabled) return;
		var bakery = _globals.Bakery;

		bakery.StartResourceBake(resource);
		bakery.AddResourceBakeValue(resource, LocalAssetBakery.ResourceNameSectionName, name);
		bakery.AddResourceBakeValue(resource, FontBakingSchema.Ascent, data.Ascent);
		bakery.AddResourceBakeValue(resource, FontBakingSchema.Descent, data.Descent);
		bakery.AddResourceBakeValue(resource, FontBakingSchema.LineAdvance, data.LineAdvance);
		bakery.AddResourceBakeValue(resource, FontBakingSchema.LineBreakRune, data.LineBreakRune.Value);
		bakery.AddResourceBakeReference(resource, BakedReferenceSlot.FontAtlas, data.Atlas);

		using (var runeBuffer = _globals.HeapPool.Borrow<FontBakingSchema.BakedRuneEntry>(data.RuneMap.Count)) {
			var index = 0;
			foreach (var kvp in data.RuneMap) {
				runeBuffer.Span[index++] = new FontBakingSchema.BakedRuneEntry(
					kvp.Key.Value,
					kvp.Value.AtlasUVOffset.X,
					kvp.Value.AtlasUVOffset.Y,
					kvp.Value.AtlasUVSize.X,
					kvp.Value.AtlasUVSize.Y,
					kvp.Value.NibOffset.X,
					kvp.Value.NibOffset.Y,
					kvp.Value.AdvanceWidth
				);
			}
			bakery.AddResourceBakeValue(resource, FontBakingSchema.RuneMap, MemoryMarshal.AsBytes(runeBuffer.Span[..index]));
		}

		using (var kerningBuffer = _globals.HeapPool.Borrow<FontBakingSchema.BakedKerningEntry>(data.KerningMap.Count)) {
			var index = 0;
			foreach (var kvp in data.KerningMap) {
				kerningBuffer.Span[index++] = new FontBakingSchema.BakedKerningEntry(kvp.Key, kvp.Value);
			}
			bakery.AddResourceBakeValue(resource, FontBakingSchema.KerningMap, MemoryMarshal.AsBytes(kerningBuffer.Span[..index]));
		}

		bakery.CompleteResourceBake(resource);
	}

	internal Font CreateFontFromBakedData(Texture atlas, float ascent, float descent, float lineAdvance, Rune lineBreakRune, ReadOnlySpan<FontBakingSchema.BakedRuneEntry> runeEntries, ReadOnlySpan<FontBakingSchema.BakedKerningEntry> kerningEntries, ReadOnlySpan<char> name) {
		ThrowIfThisIsDisposed();
		ThreadSafetyTracker.AssertCurrentThreadIsPrimary();

		var runeMap = _runeMapPool.Rent();
		var kerningMap = _kerningMapPool.Rent();

		foreach (var entry in runeEntries) {
			runeMap[new Rune(entry.RuneValue)] = new AtlasRuneData(
				new XYPair<float>(entry.AtlasUvOffsetX, entry.AtlasUvOffsetY),
				new XYPair<float>(entry.AtlasUvSizeX, entry.AtlasUvSizeY),
				new XYPair<float>(entry.NibOffsetX, entry.NibOffsetY),
				entry.AdvanceWidth
			);
		}
		foreach (var entry in kerningEntries) {
			kerningMap[entry.PackedRunePair] = entry.Advance;
		}

		_prevHandleId++;
		var handle = new ResourceHandle<Font>(_prevHandleId);
		_globals.StoreResourceNameOrDefaultIfEmpty(handle.Ident, name, DefaultFontName);
		_activeFonts.Add(
			handle,
			new FontData(
				atlas,
				ascent,
				descent,
				lineAdvance,
				lineBreakRune,
				runeMap,
				kerningMap,
				_penMapPool.Rent(),
				_stringMapPool.Rent(),
				_renderedTextCachePool.Rent()
			)
		);

		var result = HandleToInstance(handle);
		_globals.DependencyTracker.RegisterOwnership(result, atlas);
		RegisterInBakery(result, _activeFonts[handle], name);
		return result;
	}
	#endregion

	static int GetTextCacheKey(ReadOnlySpan<char> text, TextJustification justification) {
		return HashCode.Combine(String.GetHashCode(text, StringComparison.Ordinal), justification);
	}

	public XYPair<float> MeasureString(ResourceHandle<Font> handle, ReadOnlySpan<char> text, TextJustification multiLineJustification) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var fontData = _activeFonts[handle];
		var cacheKey = GetTextCacheKey(text, multiLineJustification);
		if (fontData.RenderedTextCache.TryGet(cacheKey, out var cachedTextData) && cachedTextData.Justification == multiLineJustification && cachedTextData.Text.AsSpan.SequenceEqual(text)) {
			return cachedTextData.Size;
		}

		return RenderAndCacheText(handle, text, multiLineJustification, cacheKey).Size;
	}

	public FontString CreateString(ResourceHandle<Font> handle, ReadOnlySpan<char> text, TextJustification multiLineJustification) {
		const string NameJoiningString = " string \"";
		const string NameEndingString = "\"";

		ThrowIfThisOrHandleIsDisposed(handle);
		var fontData = _activeFonts[handle];
		var cacheKey = GetTextCacheKey(text, multiLineJustification);
		if (!fontData.RenderedTextCache.TryGet(cacheKey, out var textData) || textData.Justification != multiLineJustification || !textData.Text.AsSpan.SequenceEqual(text)) {
			textData = RenderAndCacheText(handle, text, multiLineJustification, cacheKey);
		}
		
		var nameLength = SpanUtils.GetConcatenatedLength(
			_globals.GetResourceName(handle.Ident, DefaultFontName),
			NameJoiningString,
			text,
			NameEndingString
		);
		using var nameBuffer = _globals.HeapPool.CreateSpanLease<char>(nameLength);
		SpanUtils.Concatenate(
			nameBuffer.Span,
			_globals.GetResourceName(handle.Ident, DefaultFontName),
			NameJoiningString,
			text,
			NameEndingString
		);
		var mesh = _meshBuilder.CreateFromVertices(
			textData.Vertices.Span, 
			textData.Triangles.Span, 
			new MeshCreationConfig {
				Name = nameBuffer.Span,
				OriginTranslation = -GetTextMeshOriginOffset(fontData, textData.Size)
			}
		);
		++_prevHandleId;
		fontData.ActiveStrings[_prevHandleId] = new StringData(handle, mesh, textData.Size);
		_activeStringOwners.Add(_prevHandleId, handle);
		var result = new FontString(_prevHandleId, _stringImplProvider);
		_globals.StoreMandatoryResourceName(result.GetHandleWithoutDisposeCheck().Ident, nameBuffer.Span);
		_globals.DependencyTracker.RegisterOwnership(HandleToInstance(handle), result);
		_globals.DependencyTracker.RegisterOwnership(result, mesh);
		return result;
	}

	RenderedTextData RenderAndCacheText(ResourceHandle<Font> fontHandle, ReadOnlySpan<char> text, TextJustification justification, int cacheKey) {
		const int UnicodeReplacementChar = 0xFFFD;
		var fontData = _activeFonts[fontHandle];
		var runeCount = 0;
		var lineCount = 1;
		foreach (var rune in text.EnumerateRunes()) {
			++runeCount;
			if (rune == fontData.LineBreakRune) ++lineCount;
		}

		var vertexBuffer = _globals.HeapPool.Borrow<MeshVertex>(runeCount * 4 + 4);
		var triangleBuffer = _globals.HeapPool.Borrow<VertexTriangle>(runeCount * 2 + 2);
		using var lineRecordBuffer = _globals.HeapPool.Borrow<TextLineRecord>(lineCount);
		var runeMap = fontData.RuneMap;
		var kerningMap = fontData.KerningMap;
		if (!runeMap.TryGetValue(new Rune(UnicodeReplacementChar), out var replacementRuneData)) {
			if (!runeMap.TryGetValue(new Rune('?'), out replacementRuneData)) {
				replacementRuneData = new AtlasRuneData(XYPair<float>.Zero, XYPair<float>.Zero, XYPair<float>.Zero, 0f);
			}
		}

		var runeIndex = 0;
		var lineIndex = 0;
		var lineStartVertexIndex = 4;
		var lineWidth = 0f;
		var lineMinX = Single.PositiveInfinity;
		var lineMaxX = Single.NegativeInfinity;
		var nibHorizontalLocation = 0f;
		var nibVerticalLocation = 0f;
		var tangentRotation = MeshVertex.CalculateTangentRotation(Direction.Right, Direction.Up, Direction.Backward);
		var backgroundBounds = (MinX: Single.PositiveInfinity, MaxX: Single.NegativeInfinity, MinY: Single.PositiveInfinity, MaxY: Single.NegativeInfinity);
		Rune? previousRune = null;
		foreach (var rune in text.EnumerateRunes()) {
			var vertexStartIndex = runeIndex * 4 + 4;

			if (rune == fontData.LineBreakRune) {
				// A degenerate (zero-size) quad keeps the vertex/triangle indexing exact without rendering anything
				var breakVertex = new MeshVertex(
					location: new(nibHorizontalLocation, nibVerticalLocation, 0f),
					textureCoords: XYPair<float>.Zero,
					tangentRotation: tangentRotation
				);
				vertexBuffer.Span[vertexStartIndex + 0] = breakVertex;
				vertexBuffer.Span[vertexStartIndex + 1] = breakVertex;
				vertexBuffer.Span[vertexStartIndex + 2] = breakVertex;
				vertexBuffer.Span[vertexStartIndex + 3] = breakVertex;
				triangleBuffer.Span[runeIndex * 2 + 2] = new VertexTriangle(vertexStartIndex + 0, vertexStartIndex + 1, vertexStartIndex + 2);
				triangleBuffer.Span[runeIndex * 2 + 3] = new VertexTriangle(vertexStartIndex + 0, vertexStartIndex + 2, vertexStartIndex + 3);

				lineRecordBuffer.Span[lineIndex] = new TextLineRecord(lineStartVertexIndex, lineWidth, lineMinX, lineMaxX);
				++lineIndex;
				lineStartVertexIndex = vertexStartIndex + 4;
				lineWidth = 0f;
				lineMinX = Single.PositiveInfinity;
				lineMaxX = Single.NegativeInfinity;
				nibHorizontalLocation = 0f;
				nibVerticalLocation -= fontData.LineAdvance;
				previousRune = null;
				++runeIndex;
				continue;
			}

			if (!runeMap.TryGetValue(rune, out var runeData)) runeData = replacementRuneData;

			if (previousRune is { } prev && kerningMap.TryGetValue(PackRunePair(prev, rune), out var kerningAdvance)) {
				nibHorizontalLocation -= kerningAdvance;
			}

			var quadStartPoint = new XYPair<float>(
				nibHorizontalLocation - runeData.NibOffset.X,
				nibVerticalLocation - (runeData.NibOffset.Y + runeData.AtlasUVSize.Y)
			);

			if (runeData.AtlasUVSize != XYPair<float>.Zero) {
				lineMinX = Single.Min(lineMinX, quadStartPoint.X - runeData.AtlasUVSize.X);
				lineMaxX = Single.Max(lineMaxX, quadStartPoint.X);
				backgroundBounds.MinY = Single.Min(backgroundBounds.MinY, quadStartPoint.Y);
				backgroundBounds.MaxY = Single.Max(backgroundBounds.MaxY, quadStartPoint.Y + runeData.AtlasUVSize.Y);
			}

			vertexBuffer.Span[vertexStartIndex + 0] = new MeshVertex(
				location: new(quadStartPoint.X, quadStartPoint.Y, 0f),
				textureCoords: runeData.AtlasUVOffset,
				tangentRotation: tangentRotation
			);
			vertexBuffer.Span[vertexStartIndex + 1] = new MeshVertex(
				location: new(quadStartPoint.X - runeData.AtlasUVSize.X, quadStartPoint.Y, 0f),
				textureCoords: runeData.AtlasUVOffset with { X = runeData.AtlasUVOffset.X + runeData.AtlasUVSize.X },
				tangentRotation: tangentRotation
			);
			vertexBuffer.Span[vertexStartIndex + 2] = new MeshVertex(
				location: new(quadStartPoint.X - runeData.AtlasUVSize.X, quadStartPoint.Y + runeData.AtlasUVSize.Y, 0f),
				textureCoords: runeData.AtlasUVOffset + runeData.AtlasUVSize,
				tangentRotation: tangentRotation
			);
			vertexBuffer.Span[vertexStartIndex + 3] = new MeshVertex(
				location: new(quadStartPoint.X, quadStartPoint.Y + runeData.AtlasUVSize.Y, 0f),
				textureCoords: runeData.AtlasUVOffset with { Y = runeData.AtlasUVOffset.Y + runeData.AtlasUVSize.Y },
				tangentRotation: tangentRotation
			);

			triangleBuffer.Span[runeIndex * 2 + 2] = new VertexTriangle(vertexStartIndex + 0, vertexStartIndex + 1, vertexStartIndex + 2);
			triangleBuffer.Span[runeIndex * 2 + 3] = new VertexTriangle(vertexStartIndex + 0, vertexStartIndex + 2, vertexStartIndex + 3);

			lineWidth = -quadStartPoint.X + runeData.AtlasUVSize.X;
			++runeIndex;
			nibHorizontalLocation -= runeData.AdvanceWidth;
			previousRune = rune;
		}
		lineRecordBuffer.Span[lineIndex] = new TextLineRecord(lineStartVertexIndex, lineWidth, lineMinX, lineMaxX);

		var maxLineWidth = 0f;
		for (var l = 0; l < lineCount; ++l) {
			maxLineWidth = Single.Max(maxLineWidth, lineRecordBuffer.Span[l].Width);
		}

		// Justification pass: lines are laid out flush at X = 0, then shifted towards negative X
		// (the visual-right direction in mesh space) according to the block's widest line
		for (var l = 0; l < lineCount; ++l) {
			var lineRecord = lineRecordBuffer.Span[l];
			var horizontalShift = justification switch {
				TextJustification.Left => 0f,
				TextJustification.Right => -(maxLineWidth - lineRecord.Width),
				_ => (maxLineWidth - lineRecord.Width) * -0.5f
			};
			if (horizontalShift != 0f) {
				var lineEndVertexIndex = l + 1 < lineCount ? lineRecordBuffer.Span[l + 1].StartVertexIndex : runeCount * 4 + 4;
				for (var v = lineRecord.StartVertexIndex; v < lineEndVertexIndex; ++v) {
					var vertex = vertexBuffer.Span[v];
					vertexBuffer.Span[v] = vertex with { Location = vertex.Location with { X = vertex.Location.X + horizontalShift } };
				}
			}
			if (lineRecord.MinX <= lineRecord.MaxX) {
				backgroundBounds.MinX = Single.Min(backgroundBounds.MinX, lineRecord.MinX + horizontalShift);
				backgroundBounds.MaxX = Single.Max(backgroundBounds.MaxX, lineRecord.MaxX + horizontalShift);
			}
		}

		// The background quad occupies the first vertex/triangle slots so every glyph quad rasterizes after
		// (and therefore composites over) it; its constant UV points at the reserved B=255 atlas block
		if (backgroundBounds.MinX > backgroundBounds.MaxX) backgroundBounds = (0f, 0f, 0f, 0f);
		vertexBuffer.Span[0] = new MeshVertex(
			location: new(backgroundBounds.MaxX, backgroundBounds.MinY, 0f),
			textureCoords: XYPair<float>.Zero,
			tangentRotation: tangentRotation
		);
		vertexBuffer.Span[1] = new MeshVertex(
			location: new(backgroundBounds.MinX, backgroundBounds.MinY, 0f),
			textureCoords: XYPair<float>.Zero,
			tangentRotation: tangentRotation
		);
		vertexBuffer.Span[2] = new MeshVertex(
			location: new(backgroundBounds.MinX, backgroundBounds.MaxY, 0f),
			textureCoords: XYPair<float>.Zero,
			tangentRotation: tangentRotation
		);
		vertexBuffer.Span[3] = new MeshVertex(
			location: new(backgroundBounds.MaxX, backgroundBounds.MaxY, 0f),
			textureCoords: XYPair<float>.Zero,
			tangentRotation: tangentRotation
		);
		triangleBuffer.Span[0] = new VertexTriangle(0, 1, 2);
		triangleBuffer.Span[1] = new VertexTriangle(0, 2, 3);

		var result = new RenderedTextData(
			_globals.StringPool.RentAndCopy(text),
			justification,
			vertexBuffer,
			triangleBuffer,
			new XYPair<float>(maxLineWidth, (fontData.Ascent - fontData.Descent) + (lineCount - 1) * fontData.LineAdvance)
		);
		if (fontData.RenderedTextCache.AddOrSet(cacheKey, result, out var previouslyCachedData)) {
			TextCacheEvictionHandler(this, cacheKey, previouslyCachedData);
		}
		return result;
	}
	
	StringData GetStringData(ResourceHandle<FontString> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _activeFonts[_activeStringOwners[handle]].ActiveStrings[handle];
	}
	public Font GetFont(ResourceHandle<FontString> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return HandleToInstance(_activeStringOwners[handle]);
	}
	public Mesh GetMesh(ResourceHandle<FontString> handle) => GetStringData(handle).Mesh;
	public XYPair<float> GetSize(ResourceHandle<FontString> handle) => GetStringData(handle).Size;

	public FontPen CreatePen(ResourceHandle<Font> handle, ColorVect foregroundColor, ColorVect backgroundColor, ColorVect outlineColor, float outlineThicknessNormalized) {
		const string NameEndingString = " pen";
		const string MaterialNameEndingString = " material";
		ThrowIfThisOrHandleIsDisposed(handle);
		var fontData = _activeFonts[handle];

		if (!Single.IsFinite(outlineThicknessNormalized)) {
			throw new ArgumentOutOfRangeException(nameof(outlineThicknessNormalized), outlineThicknessNormalized, "Outline thickness multiplier must be a finite value.");
		}
		outlineThicknessNormalized = Single.Clamp(outlineThicknessNormalized, 0f, 1f);
		// With zero thickness the shader's outline coverage equals its text coverage; matching the colours makes
		// the mix chain collapse to the foreground colour alone, keeping the antialiased fringe untinted
		if (outlineThicknessNormalized == 0f) outlineColor = foregroundColor;

		var nameLength = SpanUtils.GetConcatenatedLength(
			_globals.GetResourceName(handle.Ident, DefaultFontName),
			NameEndingString
		);
		using var nameBuffer = _globals.HeapPool.CreateSpanLease<char>(nameLength);
		SpanUtils.Concatenate(
			nameBuffer.Span,
			_globals.GetResourceName(handle.Ident, DefaultFontName),
			NameEndingString
		);
		using var materialNameBuffer = _globals.HeapPool.CreateSpanLease<char>(nameLength + MaterialNameEndingString.Length);
		SpanUtils.Concatenate(materialNameBuffer.Span, nameBuffer.Span, MaterialNameEndingString);
		var material = _materialBuilder.AllocateTextMaterialInstance(fontData.Atlas, foregroundColor, backgroundColor, outlineColor, outlineThicknessNormalized, materialNameBuffer.Span);
		++_prevHandleId;
		fontData.ActivePens[_prevHandleId] = new PenData(handle, material);
		_activePenOwners.Add(_prevHandleId, handle);
		var result = new FontPen(_prevHandleId, _penImplProvider);
		_globals.StoreMandatoryResourceName(result.GetHandleWithoutDisposeCheck().Ident, nameBuffer.Span);
		_globals.DependencyTracker.RegisterOwnership(HandleToInstance(handle), result);
		_globals.DependencyTracker.RegisterOwnership(result, material);
		return result;
	}

	public Font GetFont(ResourceHandle<FontPen> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return HandleToInstance(_activePenOwners[handle]);
	}
	public Material GetMaterial(ResourceHandle<FontPen> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _activeFonts[_activePenOwners[handle]].ActivePens[handle].Material;
	}

	/* Maintainer's note:
	 * Text meshes are built with their origin at the block's left edge and first baseline, then shifted on to their centre origin
	 * (horizontal centre, mean baseline) via OriginTranslation when the mesh is created in CreateString. GetTextMeshOriginOffset below
	 * is the single source of truth for that shift: the mesh build subtracts it and the anchor query adds it back, so the two must never
	 * be allowed to drift apart or camera-locked text accumulates positional error every frame.
	 *
	 * To stop text instances 'jumping around' vertically as the string data changes, the vertical offsets are essentially hard-coded according to the font:
	 *	Vertical top: First line's ascent
	 *	Vertical bottom: Last line's descent (== Descent for single-line strings, derived via Ascent - blockHeight otherwise)
	 *	Vertical centre: Mean baseline of all lines (== first baseline for single-line strings)
	 */
	// stringSize.Y is (Ascent - Descent) + (lineCount - 1) * LineAdvance, so the Y term is exactly half the total line advance without needing to recover the line count
	static Vect GetTextMeshOriginOffset(in FontData fontData, XYPair<float> stringSize) => new(
		stringSize.X * 0.5f,
		(stringSize.Y - (fontData.Ascent - fontData.Descent)) * 0.5f,
		0f
	);

	public XYPair<float> GetTextInstanceScaling(ResourceHandle<Font> handle, XYPair<float> stringSize, float? textInstanceWidth, float? textInstanceHeight, bool disableAutomaticLineCountBasedHeightScaling) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var fontData = _activeFonts[handle];
		// stringSize.Y == (Ascent - Descent) + (lineCount - 1) * LineAdvance, so this inverts it (rounding kills FP noise)
		var heightMultiplier = !disableAutomaticLineCountBasedHeightScaling && fontData.LineAdvance > 0f
			? Single.Round((stringSize.Y - (fontData.Ascent - fontData.Descent)) / fontData.LineAdvance) + 1f
			: 1f;
		return (stringWidth: textInstanceWidth, stringHeight: textInstanceHeight) switch {
			(null, not null) => new XYPair<float>(textInstanceHeight.Value * heightMultiplier) / stringSize.Y,
			(not null, null) => new XYPair<float>(textInstanceWidth.Value) / stringSize.X,
			(not null, not null) => new XYPair<float>(textInstanceWidth.Value / stringSize.X, textInstanceHeight.Value * heightMultiplier / stringSize.Y),
			_ => new XYPair<float>(DefaultFontHeight * heightMultiplier) / stringSize.Y,
		};
	}

	public Transform GetTextInstanceTransform(ResourceHandle<Font> handle, float? textInstanceWidth, float? textInstanceHeight, XYPair<float> stringSize, Location position, Direction facingDirection, Direction uprightDirection, Orientation2D positionAnchor, bool disableAutomaticLineCountBasedHeightScaling) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var scaling = GetTextInstanceScaling(handle, stringSize, textInstanceWidth, textInstanceHeight, disableAutomaticLineCountBasedHeightScaling);
		var rotation = Rotation.FromStartAndEndOrientation(Direction.Backward, Direction.Up, facingDirection, uprightDirection, enforceOrthogonality: false);

		return new Transform(
			translation: position.AsVect() + GetTextInstanceAnchorOffset(handle, stringSize, scaling, positionAnchor) * rotation,
			rotation: rotation,
			scaling: new Vect(scaling.X, scaling.Y, 1f)
		);
	}

	public Vect GetTextInstanceAnchorOffset(ResourceHandle<Font> handle, XYPair<float> stringSize, XYPair<float> scaling, Orientation2D positionAnchor) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var fontData = _activeFonts[handle];
		var originOffset = GetTextMeshOriginOffset(fontData, stringSize);
		var horizontalOffset = Direction.Left * ((positionAnchor.GetHorizontalComponent() switch {
			HorizontalOrientation2D.Right => stringSize.X * scaling.X,
			HorizontalOrientation2D.Left => 0f,
			_ => stringSize.X * scaling.X * 0.5f
		}) - originOffset.X * scaling.X);
		var verticalOffset = Direction.Down * ((positionAnchor.GetVerticalComponent() switch {
			VerticalOrientation2D.Up => fontData.Ascent * scaling.Y,
			VerticalOrientation2D.Down => (fontData.Ascent - stringSize.Y) * scaling.Y,
			_ => (fontData.Ascent - fontData.Descent - stringSize.Y) * 0.5f * scaling.Y
		}) + originOffset.Y * scaling.Y);
		return horizontalOffset + verticalOffset;
	}
	
	public string GetNameAsNewStringObject(ResourceHandle<Font> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetResourceName(handle.Ident, DefaultFontName));
	}
	public int GetNameLength(ResourceHandle<Font> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetResourceName(handle.Ident, DefaultFontName).Length;
	}
	public void CopyName(ResourceHandle<Font> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyResourceName(handle.Ident, DefaultFontName, destinationBuffer);
	}
	public string GetNameAsNewStringObject(ResourceHandle<FontPen> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetMandatoryResourceName(handle.Ident));
	}
	public int GetNameLength(ResourceHandle<FontPen> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetMandatoryResourceName(handle.Ident).Length;
	}
	public void CopyName(ResourceHandle<FontPen> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyMandatoryResourceName(handle.Ident, destinationBuffer);
	}
	public string GetNameAsNewStringObject(ResourceHandle<FontString> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetMandatoryResourceName(handle.Ident));
	}
	public int GetNameLength(ResourceHandle<FontString> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetMandatoryResourceName(handle.Ident).Length;
	}
	public void CopyName(ResourceHandle<FontString> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyMandatoryResourceName(handle.Ident, destinationBuffer);
	}

	#region Native Methods
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_load")]
	static extern InteropResult FontLoad(
		byte* fontData,
		int fontDataLength,
		int fontIndex,
		out UIntPtr outFontHandle
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_get_vertical_metrics")]
	static extern InteropResult FontGetVerticalMetrics(
		UIntPtr fontHandle,
		float pixelHeight,
		out float outScalingConstant,
		out int outAscent,
		out int outDescent,
		out int outLineGap
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_get_codepoint_glyph_index")]
	[SuppressGCTransition]
	static extern InteropResult FontGetCodepointGlyphIndex(
		UIntPtr fontHandle,
		int codepoint,
		out int outGlyphIndex
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_get_glyph_advance")]
	[SuppressGCTransition]
	static extern InteropResult FontGetGlyphAdvance(
		UIntPtr fontHandle,
		int glyphIndex,
		out int outAdvanceWidth
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_get_glyph_pair_kern_advance")]
	[SuppressGCTransition]
	static extern InteropResult FontGetGlyphPairKernAdvance(
		UIntPtr fontHandle,
		int glyphIndex1,
		int glyphIndex2,
		out int outKernAdvance
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_get_kerning_data_present")]
	[SuppressGCTransition]
	static extern InteropResult FontGetKerningDataPresent(
		UIntPtr fontHandle,
		out InteropBool outResult
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_get_sdf_buffer_dimensions")]
	static extern InteropResult FontGetSdfBufferDimensions(
		UIntPtr fontHandle,
		int glyphIndex,
		float scalingConstant,
		int padding,
		out int outWidth,
		out int outHeight
	);
	
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_generate_sdf_buffer")]
	static extern InteropResult FontGenerateSdfBuffer(
		UIntPtr fontHandle,
		int glyphIndex,
		float scalingConstant,
		int padding,
		byte onedgeValue,
		float pixelDistScale,
		out int outWidth,
		out int outHeight,
		out int outXOff,
		out int outYOff,
		out byte* outPotentialBufferPtr
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_free_sdf_buffer")]
	static extern InteropResult FontFreeSdfBuffer(
		byte* bufferPtr
	);

	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "font_dispose")]
	static extern InteropResult FontDispose(
		UIntPtr fontHandle
	);
	#endregion
	
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	Font HandleToInstance(ResourceHandle<Font> h) => new(h, this);
	
	#region Resource Directory
	public unsafe IndirectEnumerable<object, Font> AllActiveInstances {
		get {
			static LocalFontLoader CastSelf(object self) => self as LocalFontLoader ?? throw new InvalidOperationException($"Enumeration invoked on {self?.GetType().Name}.");
			static int GetCount(object self) => CastSelf(self)._activeFonts.Count;
			static int GetVersion(object self) => CastSelf(self)._activeFonts.Version;
			static Font GetItem(object self, int index) => CastSelf(self).HandleToInstance(CastSelf(self)._activeFonts.GetPairAtIndex(index).Key);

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
	public bool ResourceNameMatchIsMatching(Font resource, ReadOnlySpan<char> name, bool allowPartialMatch, StringComparison comparisonType) {
		var handle = resource.GetHandleWithoutDisposeCheck();
		ThrowIfThisOrHandleIsDisposed(handle);
		return allowPartialMatch
			? _globals.GetResourceName(handle.Ident, DefaultFontName).Contains(name, comparisonType)
			: _globals.GetResourceName(handle.Ident, DefaultFontName).Equals(name, comparisonType);
	}
	#endregion
	
	#region Disposal
	public bool IsDisposed(ResourceHandle<Font> handle) => _isDisposed || !_activeFonts.ContainsKey(handle);
	
	public void Dispose(ResourceHandle<Font> handle) => Dispose(handle, true);
	public bool IsDisposed(ResourceHandle<FontPen> handle) => _isDisposed || !_activePenOwners.ContainsKey(handle);
	public bool IsDisposed(ResourceHandle<FontString> handle) => _isDisposed || !_activeStringOwners.ContainsKey(handle);
	public void Dispose(ResourceHandle<FontPen> handle) {
		if (IsDisposed(handle)) return;
		var pen = new FontPen(handle, _penImplProvider);
		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(pen);
		DisposePen(_activePenOwners[handle], handle, true);
	}
	public void Dispose(ResourceHandle<FontString> handle) {
		if (IsDisposed(handle)) return;
		var str = new FontString(handle, _stringImplProvider);
		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(str);
		DisposeString(_activeStringOwners[handle], handle, true);
	}
	
	void Dispose(ResourceHandle<Font> handle, bool removeFromMap) {
		if (IsDisposed(handle)) return;
		var data = _activeFonts[handle];

		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(HandleToInstance(handle));
		_globals.Bakery.DiscardBakeryDataIfPresent(HandleToInstance(handle));

		foreach (var penHandle in data.ActivePens.Keys) {
			DisposePen(handle, penHandle, false);
		}
		foreach (var stringHandle in data.ActiveStrings.Keys) {
			DisposeString(handle, stringHandle, false);
		}
		
		var atlasStub = ResourceUtils.ToStub(data.Atlas);
		data.Atlas.Dispose();
		_globals.DependencyTracker.DeregisterDependency(atlasStub, HandleToInstance(handle));
		data.RenderedTextCache.Clear(invokeCacheEvictionCallbackOnAllContainedValues: true);
		_renderedTextCachePool.Return(data.RenderedTextCache);
		_penMapPool.Return(data.ActivePens);
		_stringMapPool.Return(data.ActiveStrings);
		_runeMapPool.Return(data.RuneMap);
		_kerningMapPool.Return(data.KerningMap);

		_globals.DisposeResourceNameIfExists(handle.Ident);
		if (removeFromMap) _activeFonts.Remove(handle);
	}
	void DisposePen(ResourceHandle<Font> handle, ResourceHandle<FontPen> penHandle, bool removeFromMap) {
		if (IsDisposed(handle)) return;
		var fontData = _activeFonts[handle];
		if (!fontData.ActivePens.TryGetValue(penHandle, out var penData)) return;
		
		var pen = new FontPen(penHandle, _penImplProvider);
		var materialStub = ResourceUtils.ToStub(penData.Material);
		penData.Material.Dispose();
		_globals.DependencyTracker.DeregisterDependency(materialStub, pen);
		_globals.DependencyTracker.DeregisterDependency(pen, HandleToInstance(handle));
		_globals.DisposeResourceNameIfExists(penHandle.Ident);
		_activePenOwners.Remove(penHandle);
		if (removeFromMap) fontData.ActivePens.Remove(penHandle);
	}
	void DisposeString(ResourceHandle<Font> handle, ResourceHandle<FontString> stringHandle, bool removeFromMap) {
		if (IsDisposed(handle)) return;
		var fontData = _activeFonts[handle];
		if (!fontData.ActiveStrings.TryGetValue(stringHandle, out var stringData)) return;
		
		var str = new FontString(stringHandle, _stringImplProvider);
		var meshStub = ResourceUtils.ToStub(stringData.Mesh);
		stringData.Mesh.Dispose();
		_globals.DependencyTracker.DeregisterDependency(meshStub, str);
		_globals.DependencyTracker.DeregisterDependency(str, HandleToInstance(handle));
		_globals.DisposeResourceNameIfExists(stringHandle.Ident);
		_activeStringOwners.Remove(stringHandle);
		if (removeFromMap) fontData.ActiveStrings.Remove(stringHandle);
	}

	public void Dispose() {
		if (_isDisposed) return;
		try {
			_fontLoadRuneToGlyphMapMap.Dispose();

			foreach (var kvp in _activeFonts) { 
				Dispose(kvp.Key, false);
			}
			
			_activeFonts.Dispose();
			_activePenOwners.Dispose();
			_activeStringOwners.Dispose();
			_renderedTextCachePool.Dispose(invokeDisposeOnEachItemBeforeRelease: true);
			_penMapPool.Dispose();
			_stringMapPool.Dispose();
			_runeMapPool.Dispose();
			_kerningMapPool.Dispose();
			_fontLoadWorkerSyncHelper.Dispose();
		}
		finally {
			_isDisposed = true;
		}
	}
	
	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<Font> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(Font));
	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<FontPen> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(FontPen));
	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<FontString> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(FontString));
	void ThrowIfThisIsDisposed() => ObjectDisposedException.ThrowIf(_isDisposed, this);
	#endregion
}