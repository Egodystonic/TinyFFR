using System.Reflection;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Assets.Materials.Local;

[TestFixture]
class LocalMaterialBuilderTest {
	const string HighQualityShaderNameSection = "_refractionquality=high_";
	const string LowQualityShaderNameSection = "_refractionquality=low_";

	static string CreateTransmissiveMaterialAndGetShaderName(bool browserMode, bool enableEffects, bool useAnisotropyMap, TransmissiveMaterialQuality quality = TransmissiveMaterialQuality.FullReflectionsAndRefraction) {
		using var factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true, BrowserMode = browserMode });
		using var colorMap = factory.TextureBuilder.CreateColorMap();
		using var atMap = factory.TextureBuilder.CreateAbsorptionTransmissionMap();
		using var normalMap = factory.TextureBuilder.CreateNormalMap();
		using var ormMap = factory.TextureBuilder.CreateOcclusionRoughnessMetallicReflectanceMap();
		using var emissiveMap = factory.TextureBuilder.CreateEmissiveMap();
		using var anisotropyMap = factory.TextureBuilder.CreateAnisotropyMap();
		using var material = factory.MaterialBuilder.CreateTransmissiveMaterial(new TransmissiveMaterialCreationConfig {
			ColorMap = colorMap,
			AbsorptionTransmissionMap = atMap,
			NormalMap = normalMap,
			OcclusionRoughnessMetallicReflectanceMap = ormMap,
			EmissiveMap = emissiveMap,
			AnisotropyMap = useAnisotropyMap ? anisotropyMap : null,
			Quality = quality,
			EnablePerInstanceEffects = enableEffects
		});

		var loadedPackages = (ArrayPoolBackedMap<string, UIntPtr>) typeof(LocalMaterialBuilder)
			.GetField("_loadedShaderPackages", BindingFlags.Instance | BindingFlags.NonPublic)!
			.GetValue(factory.MaterialBuilder)!;
		return loadedPackages.Keys.Single(k => k.Contains("transmissive", StringComparison.Ordinal));
	}

	[Test]
	public void TransmissiveMaterialShouldUseLowRefractionQualityInBrowserOnlyWhenAllMapsAndEffectsAreEnabled() {
		StringAssert.Contains(LowQualityShaderNameSection, CreateTransmissiveMaterialAndGetShaderName(browserMode: true, enableEffects: true, useAnisotropyMap: true));
		StringAssert.Contains(HighQualityShaderNameSection, CreateTransmissiveMaterialAndGetShaderName(browserMode: true, enableEffects: false, useAnisotropyMap: true));
		StringAssert.Contains(HighQualityShaderNameSection, CreateTransmissiveMaterialAndGetShaderName(browserMode: true, enableEffects: true, useAnisotropyMap: false));
	}

	[Test]
	public void TransmissiveMaterialShouldKeepRequestedRefractionQualityOutsideBrowser() {
		StringAssert.Contains(HighQualityShaderNameSection, CreateTransmissiveMaterialAndGetShaderName(browserMode: false, enableEffects: true, useAnisotropyMap: true));
		StringAssert.Contains(LowQualityShaderNameSection, CreateTransmissiveMaterialAndGetShaderName(browserMode: false, enableEffects: true, useAnisotropyMap: true, TransmissiveMaterialQuality.SkyboxOnlyReflectionsAndRefraction));
	}
}
