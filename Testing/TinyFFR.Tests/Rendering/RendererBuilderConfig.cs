namespace Egodystonic.TinyFFR.Rendering;

[TestFixture]
class RendererBuilderConfigTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	[Test]
	public void WebGpuShouldOnlyBeAvailableInTheBrowser() {
		var config = new RendererBuilderConfig { RenderingApi = RenderingBackendApi.WebGpu };
		if (OperatingSystem.IsBrowser()) Assert.AreEqual(RenderingBackendApi.WebGpu, config.GetActualRenderingApi());
		else Assert.Throws<InvalidOperationException>(() => config.GetActualRenderingApi());
	}

	[Test]
	public void SystemRecommendedApiShouldMatchTheOnlyApiSupportedOnEachPlatform() {
		var expected = OperatingSystem.IsBrowser()
			? RenderingBackendApi.WebGpu
			: (OperatingSystem.IsMacOS() ? RenderingBackendApi.Metal : RenderingBackendApi.Vulkan);

		foreach (var api in Enum.GetValues<RenderingBackendApi>()) {
			var config = new RendererBuilderConfig { RenderingApi = api };
			if (api == RenderingBackendApi.SystemRecommended || api == expected) Assert.AreEqual(expected, config.GetActualRenderingApi());
			else Assert.Throws<InvalidOperationException>(() => config.GetActualRenderingApi());
		}
	}

	[Test]
	public void ShouldRejectUndefinedRenderingApis() {
		Assert.Catch<ArgumentOutOfRangeException>(() => _ = new RendererBuilderConfig { RenderingApi = (RenderingBackendApi) 1 });
		Assert.Catch<ArgumentOutOfRangeException>(() => _ = new RendererBuilderConfig { RenderingApi = (RenderingBackendApi) (-1) });
	}

	[Test]
	public void RenderingApiValuesShouldMatchNativeConstants() {
		Assert.AreEqual(0, (int) RenderingBackendApi.SystemRecommended);
		Assert.AreEqual(2, (int) RenderingBackendApi.Vulkan);
		Assert.AreEqual(3, (int) RenderingBackendApi.Metal);
		Assert.AreEqual(4, (int) RenderingBackendApi.WebGpu);
	}
}
