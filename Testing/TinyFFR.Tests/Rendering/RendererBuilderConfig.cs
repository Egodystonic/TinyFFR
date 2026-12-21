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
}
