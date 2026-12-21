using System.IO;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Egodystonic.TinyFFR.Rendering.Local;

[TestFixture]
class LocalRendererBuilderTest {
	const int Width = 160;
	const int Height = 120;
	static readonly XYPair<int> CentrePixel = (Width / 2, Height / 2);
	static readonly XYPair<int> CornerPixel = (0, 0);

	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	sealed class PickRig : IDisposable {
		public LocalTinyFfrFactory Factory { get; }
		public RenderOutputBuffer Buffer { get; }
		public Scene Scene { get; }
		public Camera Camera { get; }
		public Mesh Mesh { get; }
		public Texture Texture { get; }
		public Material Material { get; }
		public ModelInstance Cube { get; }
		public Renderer Renderer { get; }

		public PickRig(bool browserMode, ILogger? logger = null) {
			Factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true, BrowserMode = browserMode, Logger = logger });
			Buffer = Factory.RendererBuilder.CreateRenderOutputBuffer((Width, Height));
			Scene = Factory.SceneBuilder.CreateScene();
			Camera = Factory.CameraBuilder.CreateCamera(new Location(0f, 0f, -3f));
			Mesh = Factory.MeshBuilder.CreateCuboid(new Cuboid(1f));
			Texture = Factory.TextureBuilder.CreateColorMap(StandardColor.Red, includeAlpha: false);
			Material = Factory.MaterialBuilder.CreateStandardMaterial(Texture);
			Cube = Factory.ObjectBuilder.CreateModelInstance(Mesh, Material);
			Scene.Add(Cube);
			Renderer = Factory.RendererBuilder.CreateRenderer(Scene, Camera, Buffer);
		}

		public void RenderUntilCompleted(TinyFfrAsyncOperation operation) {
			for (var i = 0; i < 30 && !operation.IsCompleted; ++i) Renderer.Render();
			Assert.IsTrue(operation.IsCompleted, "Operation did not complete within 30 rendered frames.");
		}

		public void Dispose() {
			Renderer.Dispose();
			Scene.Remove(Cube);
			Cube.Dispose();
			Material.Dispose();
			Texture.Dispose();
			Mesh.Dispose();
			Camera.Dispose();
			Scene.Dispose();
			Buffer.Dispose();
			Factory.Dispose();
		}
	}

	[Test]
	public void AsyncPickShouldMatchSynchronousPick() {
		using var rig = new PickRig(browserMode: false);
		rig.Renderer.Render();

		var synchronousHit = rig.Renderer.PickModelInstanceFromRenderSurface(CentrePixel);
		var asynchronousHit = rig.Renderer.PickModelInstanceFromRenderSurfaceAsync(CentrePixel).GetResultAndDisposeOperation();
		var asynchronousMiss = rig.Renderer.PickModelInstanceFromRenderSurfaceAsync(CornerPixel).GetResultAndDisposeOperation();
		var asynchronousSubAreaHit = rig.Renderer.PickModelInstanceFromRenderSubAreaSurfaceAsync(CentrePixel).GetResultAndDisposeOperation();

		Assert.IsNotNull(synchronousHit);
		Assert.IsNotNull(asynchronousHit);
		Assert.IsNotNull(asynchronousSubAreaHit);
		Assert.IsNull(asynchronousMiss);
		Assert.AreEqual(rig.Cube, synchronousHit!.Value.ModelInstance);
		Assert.AreEqual(rig.Cube, asynchronousHit!.Value.ModelInstance);
		Assert.AreEqual(rig.Cube, asynchronousSubAreaHit!.Value.ModelInstance);
		Assert.IsTrue(synchronousHit.Value.Position.Equals(asynchronousHit.Value.Position, 0.01f), $"{synchronousHit.Value.Position} vs {asynchronousHit.Value.Position}");
	}

	[Test]
	public void PicksShouldNotBeVerticallyMirrored() {
		using var rig = new PickRig(browserMode: false);
		rig.Cube.SetPosition(new Location(0f, 0.8f, 0f));
		rig.Renderer.Render();
		var topPixel = new XYPair<int>(Width / 2, Height / 6);
		var bottomPixel = new XYPair<int>(Width / 2, Height - Height / 6);

		var synchronousTopHit = rig.Renderer.PickModelInstanceFromRenderSurface(topPixel);
		var synchronousBottomHit = rig.Renderer.PickModelInstanceFromRenderSurface(bottomPixel);
		var asynchronousTopHit = rig.Renderer.PickModelInstanceFromRenderSurfaceAsync(topPixel).GetResultAndDisposeOperation();
		var asynchronousBottomHit = rig.Renderer.PickModelInstanceFromRenderSurfaceAsync(bottomPixel).GetResultAndDisposeOperation();

		Assert.AreEqual(rig.Cube, synchronousTopHit?.ModelInstance);
		Assert.AreEqual(rig.Cube, asynchronousTopHit?.ModelInstance);
		Assert.Greater(synchronousTopHit!.Value.Position.Y, 0.5f);
		Assert.Greater(asynchronousTopHit!.Value.Position.Y, 0.5f);
		Assert.IsNull(synchronousBottomHit);
		Assert.IsNull(asynchronousBottomHit);
	}

	[Test]
	public void AsyncScreenshotShouldMatchSynchronousScreenshot() {
		using var rig = new PickRig(browserMode: false);
		rig.Renderer.Render();

		TexelRgba32[]? synchronousTexels = null;
		rig.Renderer.CaptureScreenshot((_, texels) => synchronousTexels = texels.ToArray(), presentFrameTopToBottom: true);
		TexelRgba32[]? asynchronousTexels = null;
		var operation = rig.Renderer.CaptureScreenshotAsync((_, texels) => asynchronousTexels = texels.ToArray(), presentFrameTopToBottom: true);
		operation.DisposeOperation();

		Assert.IsNotNull(synchronousTexels);
		Assert.IsNotNull(asynchronousTexels);
		Assert.AreEqual(synchronousTexels!.Length, asynchronousTexels!.Length);
		var maxChannelDifference = 0;
		for (var i = 0; i < synchronousTexels.Length; ++i) {
			maxChannelDifference = Math.Max(maxChannelDifference, Math.Abs(synchronousTexels[i].R - asynchronousTexels[i].R));
			maxChannelDifference = Math.Max(maxChannelDifference, Math.Abs(synchronousTexels[i].G - asynchronousTexels[i].G));
			maxChannelDifference = Math.Max(maxChannelDifference, Math.Abs(synchronousTexels[i].B - asynchronousTexels[i].B));
		}
		Assert.LessOrEqual(maxChannelDifference, 2);
	}

	[Test]
	public void AsyncScreenshotShouldWriteBitmapFile() {
		using var rig = new PickRig(browserMode: false);
		rig.Renderer.Render();

		var filePath = Path.Combine(Path.GetTempPath(), $"tinyffr_async_screenshot_{Guid.NewGuid():N}.bmp");
		try {
			rig.Renderer.CaptureScreenshotAsync(filePath).DisposeOperation();
			Assert.IsTrue(File.Exists(filePath));
			Assert.Greater(new FileInfo(filePath).Length, Width * Height * 3L);
		}
		finally {
			if (File.Exists(filePath)) File.Delete(filePath);
		}
	}

	[Test]
	public void GpuWaitsShouldBeSilentNoOpsInBrowserMode() {
		using var rig = new PickRig(browserMode: true);
		rig.Renderer.Render();

		Assert.DoesNotThrow(() => rig.Renderer.WaitForGpu());
		Assert.DoesNotThrow(() => rig.Renderer.RenderAndWaitForGpu());
	}

	[Test]
	public void SynchronousPickAndScreenshotShouldThrowInBrowserMode() {
		using var rig = new PickRig(browserMode: true);
		rig.Renderer.Render();

		Assert.Throws<NotSupportedException>(() => rig.Renderer.PickModelInstanceFromRenderSurface(CentrePixel));
		Assert.Throws<NotSupportedException>(() => rig.Renderer.PickModelInstanceFromRenderSubAreaSurface(CentrePixel));
		Assert.Throws<NotSupportedException>(() => rig.Renderer.CaptureScreenshot((_, _) => { }));
		Assert.Throws<NotSupportedException>(() => rig.Renderer.CaptureScreenshot(Path.Combine(Path.GetTempPath(), "tinyffr_unused.bmp")));
	}

	[Test]
	public void AsyncPickAndScreenshotShouldCompleteFromRendersInBrowserMode() {
		using var rig = new PickRig(browserMode: true);
		rig.Renderer.Render();

		var pickOperation = rig.Renderer.PickModelInstanceFromRenderSurfaceAsync(CentrePixel);
		rig.RenderUntilCompleted(pickOperation);
		Assert.IsTrue(pickOperation.GetResultAndDisposeOperation(TimeSpan.Zero, out var pickResult));
		Assert.AreEqual(rig.Cube, pickResult?.ModelInstance);

		var handlerWasInvoked = false;
		var screenshotOperation = rig.Renderer.CaptureScreenshotAsync((_, _) => handlerWasInvoked = true);
		rig.RenderUntilCompleted(screenshotOperation);
		screenshotOperation.DisposeOperation();
		Assert.IsTrue(handlerWasInvoked);
	}

	[Test]
	public void BlockingAsyncWaitsShouldThrowInBrowserMode() {
		using var rig = new PickRig(browserMode: true);
		rig.Renderer.Render();

		var operation = rig.Renderer.PickModelInstanceFromRenderSurfaceAsync(CentrePixel);
		if (!operation.IsCompleted) {
			Assert.Throws<NotSupportedException>(() => operation.WaitForCompletion());
			Assert.IsFalse(operation.WaitForCompletion(TimeSpan.Zero));
		}
		rig.RenderUntilCompleted(operation);
		Assert.IsTrue(operation.GetResultAndDisposeOperation(TimeSpan.Zero, out _));
	}

	[TestCase(false)]
	[TestCase(true)]
	public void WarmAsyncPickAndScreenshotShouldNotAllocate(bool browserMode) {
		using var rig = new PickRig(browserMode, NullLogger.Instance);
		rig.Renderer.Render();
		for (var i = 0; i < 3; ++i) RunAsyncPickAndScreenshot(rig);

		var minAllocatedBytes = Int64.MaxValue;
		for (var i = 0; i < 5; ++i) {
			var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
			RunAsyncPickAndScreenshot(rig);
			minAllocatedBytes = Math.Min(minAllocatedBytes, GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);
		}
		Assert.AreEqual(0L, minAllocatedBytes);
	}

	static unsafe void RunAsyncPickAndScreenshot(PickRig rig) {
		var pickOperation = rig.Renderer.PickModelInstanceFromRenderSurfaceAsync(CentrePixel);
		for (var i = 0; i < 30 && !pickOperation.IsCompleted; ++i) rig.Renderer.Render();
		_ = pickOperation.GetResultAndDisposeOperation(TimeSpan.Zero, out _);

		var screenshotOperation = rig.Renderer.CaptureScreenshotAsync(&IgnoreScreenshot);
		for (var i = 0; i < 30 && !screenshotOperation.IsCompleted; ++i) rig.Renderer.Render();
		screenshotOperation.DisposeOperation();
	}

	static void IgnoreScreenshot(XYPair<int> dimensions, ReadOnlySpan<TexelRgba32> texels) { }
}
