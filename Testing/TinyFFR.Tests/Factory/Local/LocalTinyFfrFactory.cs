using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Threading;

namespace Egodystonic.TinyFFR.Factory.Local;

[TestFixture]
class LocalTinyFfrFactoryTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	[Test]
	public void BrowserModeShouldDefaultToWhetherTheProcessIsRunningInABrowser() {
		Assert.AreEqual(OperatingSystem.IsBrowser(), LocalTinyFfrFactoryConfig.DefaultBrowserMode);
		Assert.AreEqual(OperatingSystem.IsBrowser(), new LocalTinyFfrFactoryConfig().BrowserMode);
	}

	[Test]
	public void BrowserModeShouldRejectWorkerThreads() {
		Assert.Throws<ArgumentException>(() => _ = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig {
			HeadlessMode = true,
			BrowserMode = true,
			ThreadingConfig = new ThreadingConfig { WorkerThreadCount = 2 }
		}));

		using var factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig {
			HeadlessMode = true,
			BrowserMode = true,
			ThreadingConfig = new ThreadingConfig { WorkerThreadCount = 0 }
		});
		Assert.IsFalse(factory.IsDisposed);
	}

	[Test]
	public void BrowserModeShouldRejectBlockingLoopIterationButAllowNonBlockingIteration() {
		using var factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true, BrowserMode = true });
		using var loop = factory.ApplicationLoopBuilder.CreateLoop();

		Assert.Throws<NotSupportedException>(() => loop.IterateOnce());
		Assert.DoesNotThrow(() => loop.TryIterateOnce(out _));
	}

	[Test]
	public void BrowserModeStateShouldNotOutliveTheFactory() {
		using (new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true, BrowserMode = true })) {
			Assert.IsTrue(LocalNativeUtils.IsBrowserModeActive);
		}
		Assert.IsFalse(LocalNativeUtils.IsBrowserModeActive);

		using var factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true });
		using var loop = factory.ApplicationLoopBuilder.CreateLoop();
		Assert.DoesNotThrow(() => loop.IterateOnce());
	}

	[Test]
	public void WebGpuShouldBeRejectedOutsideTheBrowser() {
		Assert.Throws<InvalidOperationException>(() => _ = new LocalTinyFfrFactory(
			factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true, BrowserMode = true },
			rendererBuilderConfig: new RendererBuilderConfig { RenderingApi = RenderingBackendApi.WebGpu }
		));
		Assert.IsFalse(LocalNativeUtils.IsBrowserModeActive);

		using var factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true });
		Assert.IsFalse(factory.IsDisposed);
	}
}
