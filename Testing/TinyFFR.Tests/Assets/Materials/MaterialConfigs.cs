// Created on 2025-09-15 by Ben Bowen
// (c) Egodystonic / TinyFFR 2025

using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Resources;
using static Egodystonic.TinyFFR.ConfigStructTestUtils;

namespace Egodystonic.TinyFFR.Assets.Materials;

[TestFixture]
class MaterialConfigsTest {
	sealed unsafe class FakeTextureImplProvider : ITextureImplProvider {
		public bool IsDisposed(ResourceHandle<Texture> handle) => false;
		public void Dispose(ResourceHandle<Texture> handle) => throw new NotSupportedException();
		public string GetNameAsNewStringObject(ResourceHandle<Texture> handle) => throw new NotSupportedException();
		public int GetNameLength(ResourceHandle<Texture> handle) => throw new NotSupportedException();
		public void CopyName(ResourceHandle<Texture> handle, Span<char> destinationBuffer) => throw new NotSupportedException();
		public XYPair<int> GetDimensions(ResourceHandle<Texture> handle) => throw new NotSupportedException();
		public TexelType GetTexelType(ResourceHandle<Texture> handle) => throw new NotSupportedException();
		public bool GetAllowsDynamicWrites(ResourceHandle<Texture> handle) => throw new NotSupportedException();
		public bool GetContainsMipMaps(ResourceHandle<Texture> handle) => throw new NotSupportedException();
		public TextureRenderingConfig GetRenderingConfig(ResourceHandle<Texture> handle) => throw new NotSupportedException();
		public void OverwriteTexels<TTexel>(ResourceHandle<Texture> handle, ReadOnlySpan<TTexel> newTexels, XYPair<int> dimensions, XYPair<int> offset) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgb24>, IConversionSupplyingTexel<TTexel, TexelRgba32> => throw new NotSupportedException();
		public void OverwriteTexelsParallelized<TTexel, TContext>(ResourceHandle<Texture> handle, delegate* managed<Span<TTexel>, XYPair<int>, XYPair<int>, TContext, void> blockCallback, TContext context, XYPair<int> dimensions, XYPair<int> offset) where TTexel : unmanaged, IConversionSupplyingTexel<TTexel, TexelRgb24>, IConversionSupplyingTexel<TTexel, TexelRgba32> => throw new NotSupportedException();
	}

	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	void CompareBaseConfigs(MaterialCreationConfig expected, MaterialCreationConfig actual) {
		Assert.AreEqual(expected.Name.ToString(), actual.Name.ToString());
	}

	[Test]
	public void ShouldExposeCorrectShaderParameterStrings() {
		Assert.AreEqual("color_map", LightingIgnoringMaterialCreationConfig.ColorMapParameterString.ToString());

		Assert.AreEqual("key_map", ColorKeyedMaterialCreationConfig.KeyMapParameterString.ToString());

		Assert.AreEqual("color_map", StandardMaterialCreationConfig.ColorMapParameterString.ToString());
		Assert.AreEqual("normal_map", StandardMaterialCreationConfig.NormalMapParameterString.ToString());
		Assert.AreEqual("orm_map", StandardMaterialCreationConfig.OcclusionRoughnessMetallicReflectanceMapParameterString.ToString());
		Assert.AreEqual("orm_map", StandardMaterialCreationConfig.OcclusionRoughnessMetallicMapParameterString.ToString());
		Assert.AreEqual("anisotropy_map", StandardMaterialCreationConfig.AnisotropyMapParameterString.ToString());
		Assert.AreEqual("emissive_map", StandardMaterialCreationConfig.EmissiveMapParameterString.ToString());
		Assert.AreEqual("clearcoat_map", StandardMaterialCreationConfig.ClearCoatMapParameterString.ToString());

		Assert.AreEqual("color_map", TransmissiveMaterialCreationConfig.ColorMapParameterString.ToString());
		Assert.AreEqual("at_map", TransmissiveMaterialCreationConfig.AbsorptionTransmissionMapParameterString.ToString());
		Assert.AreEqual("normal_map", TransmissiveMaterialCreationConfig.NormalMapParameterString.ToString());
		Assert.AreEqual("orm_map", TransmissiveMaterialCreationConfig.OcclusionRoughnessMetallicReflectanceMapParameterString.ToString());
		Assert.AreEqual("anisotropy_map", TransmissiveMaterialCreationConfig.AnisotropyMapParameterString.ToString());
		Assert.AreEqual("emissive_map", TransmissiveMaterialCreationConfig.EmissiveMapParameterString.ToString());
	}

	[Test]
	public void ShouldReturnCachedShaderParameterStringsOnRepeatedAccess() {
		Assert.AreEqual("color_map", StandardMaterialCreationConfig.ColorMapParameterString.ToString());
		Assert.AreEqual("color_map", StandardMaterialCreationConfig.ColorMapParameterString.ToString());
		Assert.IsTrue(
			StandardMaterialCreationConfig.ColorMapParameterString
				.Overlaps(StandardMaterialCreationConfig.ColorMapParameterString)
		);
	}

	[Test]
	public void ShouldCorrectlyConvertMaterialCreationConfigToAndFromHeapStorageFormat() {
		var testConfigA = new MaterialCreationConfig {
			Name = "Aa Aa",
			EnablePerInstanceEffects = true
		};
		var testConfigB = new MaterialCreationConfig {
			Name = "BBBbbb",
			EnablePerInstanceEffects = false
		};

		AssertRoundTripHeapStorage(testConfigA, CompareBaseConfigs);
		AssertRoundTripHeapStorage(testConfigB, CompareBaseConfigs);

		AssertHeapSerializationWithObjects<MaterialCreationConfig>()
			.String("Aa Aa")
			.Bool(true)
			.For(testConfigA);

		AssertHeapSerializationWithObjects<MaterialCreationConfig>()
			.String("BBBbbb")
			.Bool(false)
			.For(testConfigB);

		AssertPropertiesAccountedFor<MaterialCreationConfig>()
			.Including(nameof(MaterialCreationConfig.Name))
			.Including(nameof(MaterialCreationConfig.EnablePerInstanceEffects))
			.End();
	}

	[Test]
	public void ShouldCorrectlyConvertLightingIgnoringMaterialCreationConfigToAndFromHeapStorageFormat() {
		var colorTexImplSub = new FakeTextureImplProvider();
		var testConfigA = new LightingIgnoringMaterialCreationConfig {
			Name = "Aa Aa",
			EnablePerInstanceEffects = true,
			ColorMap = new Texture(111, colorTexImplSub),
			ColorMapEncoding = LightingIgnoringMaterialColorMapEncoding.DisplayEncodedWithAlphaBlending
		};
		var testConfigB = new LightingIgnoringMaterialCreationConfig {
			Name = "BBBbbb",
			EnablePerInstanceEffects = false,
			ColorMap = new Texture(1111, colorTexImplSub),
			ColorMapEncoding = LightingIgnoringMaterialColorMapEncoding.DisplayEncodedWithoutAlphaBlending
		};

		void CompareConfigs(LightingIgnoringMaterialCreationConfig expected, LightingIgnoringMaterialCreationConfig actual) {
			Assert.AreEqual(expected.ColorMap, actual.ColorMap);
			Assert.AreEqual(expected.ColorMapEncoding, actual.ColorMapEncoding);
			CompareBaseConfigs(expected.BaseConfig, actual.BaseConfig);
		}

		AssertRoundTripHeapStorage(testConfigA, CompareConfigs);
		AssertRoundTripHeapStorage(testConfigB, CompareConfigs);

		AssertHeapSerializationWithObjects<LightingIgnoringMaterialCreationConfig>()
			.Resource(testConfigA.ColorMap)
			.Int((int) LightingIgnoringMaterialColorMapEncoding.DisplayEncodedWithAlphaBlending)
			.SubConfig(testConfigA.BaseConfig)
			.For(testConfigA);

		AssertHeapSerializationWithObjects<LightingIgnoringMaterialCreationConfig>()
			.Resource(testConfigB.ColorMap)
			.Int((int) LightingIgnoringMaterialColorMapEncoding.DisplayEncodedWithoutAlphaBlending)
			.SubConfig(testConfigB.BaseConfig)
			.For(testConfigB);

		AssertPropertiesAccountedFor<LightingIgnoringMaterialCreationConfig>()
			.Including(nameof(LightingIgnoringMaterialCreationConfig.ColorMap))
			.Including(nameof(LightingIgnoringMaterialCreationConfig.ColorMapEncoding))
			.Including(nameof(LightingIgnoringMaterialCreationConfig.Name))
			.Including(nameof(LightingIgnoringMaterialCreationConfig.BaseConfig))
			.Including(nameof(LightingIgnoringMaterialCreationConfig.EnablePerInstanceEffects))
			.End();
	}

	[Test]
	public void ShouldCorrectlyConvertColorKeyedMaterialCreationConfigToAndFromHeapStorageFormat() {
		var keyTexImplSub = new FakeTextureImplProvider();
		var testConfigA = new ColorKeyedMaterialCreationConfig {
			Name = "Aa Aa",
			BlendOutputAlphaWithScene = true,
			KeyMap = new Texture(111, keyTexImplSub),
		};
		var testConfigB = new ColorKeyedMaterialCreationConfig {
			Name = "BBBbbb",
			BlendOutputAlphaWithScene = false,
			KeyMap = new Texture(1111, keyTexImplSub),
		};

		void CompareConfigs(ColorKeyedMaterialCreationConfig expected, ColorKeyedMaterialCreationConfig actual) {
			Assert.AreEqual(expected.KeyMap, actual.KeyMap);
			Assert.AreEqual(expected.BlendOutputAlphaWithScene, actual.BlendOutputAlphaWithScene);
			CompareBaseConfigs(expected.BaseConfig, actual.BaseConfig);
		}

		AssertRoundTripHeapStorage(testConfigA, CompareConfigs);
		AssertRoundTripHeapStorage(testConfigB, CompareConfigs);

		AssertHeapSerializationWithObjects<ColorKeyedMaterialCreationConfig>()
			.Resource(testConfigA.KeyMap)
			.Bool(true)
			.SubConfig(testConfigA.BaseConfig)
			.For(testConfigA);

		AssertHeapSerializationWithObjects<ColorKeyedMaterialCreationConfig>()
			.Resource(testConfigB.KeyMap)
			.Bool(false)
			.SubConfig(testConfigB.BaseConfig)
			.For(testConfigB);

		AssertPropertiesAccountedFor<ColorKeyedMaterialCreationConfig>()
			.Including(nameof(ColorKeyedMaterialCreationConfig.KeyMap))
			.Including(nameof(ColorKeyedMaterialCreationConfig.BlendOutputAlphaWithScene))
			.Including(nameof(ColorKeyedMaterialCreationConfig.Name))
			.Including(nameof(ColorKeyedMaterialCreationConfig.BaseConfig))
			.End();
	}

	[Test]
	public void ShouldCorrectlyConvertStandardMaterialCreationConfigToAndFromHeapStorageFormat() {
		var colorTexImplSub = new FakeTextureImplProvider();
		var testConfigA = new StandardMaterialCreationConfig {
			Name = "Aa Aa",
			ColorMap = new Texture(111, colorTexImplSub),
			NormalMap = null,
			OcclusionRoughnessMetallicMap = new Texture(333, colorTexImplSub),
			AnisotropyMap = null,
			EmissiveMap = new Texture(5555, colorTexImplSub),
			ClearCoatMap = null,
			AlphaMode = StandardMaterialAlphaMode.FullBlending
		};
		var testConfigB = new StandardMaterialCreationConfig {
			Name = "BBBbbb",
			ColorMap = new Texture(1111, colorTexImplSub),
			NormalMap = new Texture(2222, colorTexImplSub),
			OcclusionRoughnessMetallicMap = null,
			AnisotropyMap = new Texture(4444, colorTexImplSub),
			EmissiveMap = null,
			ClearCoatMap = new Texture(6666, colorTexImplSub),
			AlphaMode = StandardMaterialAlphaMode.MaskOnly
		};

		void CompareConfigs(StandardMaterialCreationConfig expected, StandardMaterialCreationConfig actual) {
			Assert.AreEqual(expected.ColorMap, actual.ColorMap);
			Assert.AreEqual(expected.NormalMap, actual.NormalMap);
			Assert.AreEqual(expected.OcclusionRoughnessMetallicMap, actual.OcclusionRoughnessMetallicMap);
			Assert.AreEqual(expected.OcclusionRoughnessMetallicReflectanceMap, actual.OcclusionRoughnessMetallicReflectanceMap);
			Assert.AreEqual(expected.AnisotropyMap, actual.AnisotropyMap);
			Assert.AreEqual(expected.EmissiveMap, actual.EmissiveMap);
			Assert.AreEqual(expected.ClearCoatMap, actual.ClearCoatMap);
			Assert.AreEqual(expected.AlphaMode, actual.AlphaMode);
			CompareBaseConfigs(expected.BaseConfig, actual.BaseConfig);
		}

		AssertRoundTripHeapStorage(testConfigA, CompareConfigs);
		AssertRoundTripHeapStorage(testConfigB, CompareConfigs);

		AssertHeapSerializationWithObjects<StandardMaterialCreationConfig>()
			.Resource(testConfigA.ColorMap)
			.Bool(false)
			.ZeroResource()
			.Bool(true)
			.Resource(testConfigA.OcclusionRoughnessMetallicMap.Value)
			.Bool(false)
			.ZeroResource()
			.Bool(true)
			.Resource(testConfigA.EmissiveMap.Value)
			.Bool(false)
			.ZeroResource()
			.Int((int) StandardMaterialAlphaMode.FullBlending)
			.SubConfig(testConfigA.BaseConfig)
			.For(testConfigA);

		AssertHeapSerializationWithObjects<StandardMaterialCreationConfig>()
			.Resource(testConfigB.ColorMap)
			.Bool(true)
			.Resource(testConfigB.NormalMap.Value)
			.Bool(false)
			.ZeroResource()
			.Bool(true)
			.Resource(testConfigB.AnisotropyMap.Value)
			.Bool(false)
			.ZeroResource()
			.Bool(true)
			.Resource(testConfigB.ClearCoatMap.Value)
			.Int((int) StandardMaterialAlphaMode.MaskOnly)
			.SubConfig(testConfigB.BaseConfig)
			.For(testConfigB);

		AssertPropertiesAccountedFor<StandardMaterialCreationConfig>()
			.Including(nameof(StandardMaterialCreationConfig.ColorMap))
			.Including(nameof(StandardMaterialCreationConfig.NormalMap))
			.Including(nameof(StandardMaterialCreationConfig.OcclusionRoughnessMetallicMap))
			.Including(nameof(StandardMaterialCreationConfig.OcclusionRoughnessMetallicReflectanceMap))
			.Including(nameof(StandardMaterialCreationConfig.AnisotropyMap))
			.Including(nameof(StandardMaterialCreationConfig.EmissiveMap))
			.Including(nameof(StandardMaterialCreationConfig.ClearCoatMap))
			.Including(nameof(StandardMaterialCreationConfig.AlphaMode))
			.Including(nameof(StandardMaterialCreationConfig.BaseConfig))
			.Including(nameof(StandardMaterialCreationConfig.EnablePerInstanceEffects))
			.Including(nameof(StandardMaterialCreationConfig.Name))
			.End();
	}

	[Test]
	public void ShouldCorrectlyConvertTransmissiveMaterialCreationConfigToAndFromHeapStorageFormat() {
		var colorTexImplSub = new FakeTextureImplProvider();
		var testConfigA = new TransmissiveMaterialCreationConfig {
			Name = "Aa Aa",
			ColorMap = new Texture(111, colorTexImplSub),
			AbsorptionTransmissionMap = new Texture(11, colorTexImplSub),
			NormalMap = null,
			OcclusionRoughnessMetallicReflectanceMap = new Texture(333, colorTexImplSub),
			AnisotropyMap = null,
			EmissiveMap = new Texture(5555, colorTexImplSub),
			RefractionThickness = 1f,
			Quality = TransmissiveMaterialQuality.FullReflectionsAndRefraction,
			AlphaMode = TransmissiveMaterialAlphaMode.FullBlending
		};
		var testConfigB = new TransmissiveMaterialCreationConfig {
			Name = "BBBbbb",
			ColorMap = new Texture(1111, colorTexImplSub),
			AbsorptionTransmissionMap = new Texture(111, colorTexImplSub),
			NormalMap = new Texture(2222, colorTexImplSub),
			OcclusionRoughnessMetallicReflectanceMap = null,
			AnisotropyMap = new Texture(4444, colorTexImplSub),
			EmissiveMap = null,
			RefractionThickness = 0.1f,
			Quality = TransmissiveMaterialQuality.SkyboxOnlyReflectionsAndRefraction,
			AlphaMode = TransmissiveMaterialAlphaMode.MaskOnly
		};

		void CompareConfigs(TransmissiveMaterialCreationConfig expected, TransmissiveMaterialCreationConfig actual) {
			Assert.AreEqual(expected.ColorMap, actual.ColorMap);
			Assert.AreEqual(expected.AbsorptionTransmissionMap, actual.AbsorptionTransmissionMap);
			Assert.AreEqual(expected.NormalMap, actual.NormalMap);
			Assert.AreEqual(expected.OcclusionRoughnessMetallicReflectanceMap, actual.OcclusionRoughnessMetallicReflectanceMap);
			Assert.AreEqual(expected.AnisotropyMap, actual.AnisotropyMap);
			Assert.AreEqual(expected.EmissiveMap, actual.EmissiveMap);
			Assert.AreEqual(expected.RefractionThickness, actual.RefractionThickness);
			Assert.AreEqual(expected.Quality, actual.Quality);
			Assert.AreEqual(expected.AlphaMode, actual.AlphaMode);
			CompareBaseConfigs(expected.BaseConfig, actual.BaseConfig);
		}

		AssertRoundTripHeapStorage(testConfigA, CompareConfigs);
		AssertRoundTripHeapStorage(testConfigB, CompareConfigs);

		AssertHeapSerializationWithObjects<TransmissiveMaterialCreationConfig>()
			.Resource(testConfigA.ColorMap)
			.Resource(testConfigA.AbsorptionTransmissionMap)
			.Bool(false)
			.ZeroResource()
			.Bool(true)
			.Resource(testConfigA.OcclusionRoughnessMetallicReflectanceMap.Value)
			.Bool(false)
			.ZeroResource()
			.Bool(true)
			.Resource(testConfigA.EmissiveMap.Value)
			.Float(1f)
			.Int((int) TransmissiveMaterialQuality.FullReflectionsAndRefraction)
			.Int((int) TransmissiveMaterialAlphaMode.FullBlending)
			.SubConfig(testConfigA.BaseConfig)
			.For(testConfigA);

		AssertHeapSerializationWithObjects<TransmissiveMaterialCreationConfig>()
			.Resource(testConfigB.ColorMap)
			.Resource(testConfigB.AbsorptionTransmissionMap)
			.Bool(true)
			.Resource(testConfigB.NormalMap.Value)
			.Bool(false)
			.ZeroResource()
			.Bool(true)
			.Resource(testConfigB.AnisotropyMap.Value)
			.Bool(false)
			.ZeroResource()
			.Float(0.1f)
			.Int((int) TransmissiveMaterialQuality.SkyboxOnlyReflectionsAndRefraction)
			.Int((int) TransmissiveMaterialAlphaMode.MaskOnly)
			.SubConfig(testConfigB.BaseConfig)
			.For(testConfigB);

		AssertPropertiesAccountedFor<TransmissiveMaterialCreationConfig>()
			.Including(nameof(TransmissiveMaterialCreationConfig.ColorMap))
			.Including(nameof(TransmissiveMaterialCreationConfig.AbsorptionTransmissionMap))
			.Including(nameof(TransmissiveMaterialCreationConfig.NormalMap))
			.Including(nameof(TransmissiveMaterialCreationConfig.OcclusionRoughnessMetallicReflectanceMap))
			.Including(nameof(TransmissiveMaterialCreationConfig.AnisotropyMap))
			.Including(nameof(TransmissiveMaterialCreationConfig.EmissiveMap))
			.Including(nameof(TransmissiveMaterialCreationConfig.RefractionThickness))
			.Including(nameof(TransmissiveMaterialCreationConfig.Quality))
			.Including(nameof(TransmissiveMaterialCreationConfig.AlphaMode))
			.Including(nameof(TransmissiveMaterialCreationConfig.BaseConfig))
			.Including(nameof(TransmissiveMaterialCreationConfig.EnablePerInstanceEffects))
			.Including(nameof(TransmissiveMaterialCreationConfig.Name))
			.End();
	}
}