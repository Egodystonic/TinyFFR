// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Diagnostics;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering.Local;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR.Rendering;

[TestFixture]
class ImportableRenderSurfaceTest {
	const int Width = 64;
	const int Height = 48;
	static readonly ColorVect Red = new(1f, 0f, 0f, 1f);
	static readonly ColorVect Green = new(0f, 1f, 0f, 1f);
	static readonly ColorVect Blue = new(0f, 0f, 1f, 1f);

	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	sealed class Rig : IDisposable {
		public LocalTinyFfrFactory Factory { get; }
		public RenderOutputBuffer Buffer { get; }
		public CanvasScene Canvas { get; }
		public Renderer Renderer { get; }
		public LocalRendererBuilder Builder => (LocalRendererBuilder) Factory.RendererBuilder;

		public Rig() {
			Factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true });
			Buffer = Factory.RendererBuilder.CreateRenderOutputBuffer((Width, Height));
			Canvas = Factory.SceneBuilder.CreateCanvasScene();
			Renderer = Factory.RendererBuilder.CreateRenderer(Canvas, Buffer);
		}

		public ImportableRenderSurface CreateSurfaceOrIgnore(bool imagesStoreRowsTopToBottom = false, bool disposeRigIfUnsupported = false) {
			if (Factory.RendererBuilder.TryCreateImportableRenderSurface(new ImportableRenderSurfaceCreationConfig { Dimensions = (Width, Height), ImagesStoreRowsTopToBottom = imagesStoreRowsTopToBottom }) is not { } surface) {
				if (disposeRigIfUnsupported) Dispose();
				Assert.Ignore("Importable render surfaces are not supported on this platform/device.");
				throw new UnreachableException();
			}
			return surface;
		}

		public CanvasImage ShowFullScreen(ImportableRenderSurface surface) {
			var image = Canvas.Add(surface.CreateDynamicTexture());
			image.CanvasAnchor = Orientation2D.None;
			image.WidthFraction = 1f;
			image.HeightFraction = 1f;
			return image;
		}

		public void Produce(ImportableRenderSurface surface, ColorVect firstHalfOfRows, ColorVect secondHalfOfRows) {
			var stopwatch = Stopwatch.StartNew();
			while (!TryProduceViaAcquire(surface, firstHalfOfRows, secondHalfOfRows)) {
				if (stopwatch.Elapsed > TimeSpan.FromSeconds(10d)) Assert.Fail("Could not acquire an importable surface image within the timeout.");
				Renderer.Render();
			}
		}

		bool TryProduceViaAcquire(ImportableRenderSurface surface, ColorVect firstHalfOfRows, ColorVect secondHalfOfRows) {
			if (!surface.Implementation.TryAcquireNextImage(surface.Handle, out var index, out var mustWait, out var waitValue, out var signalValue)) return false;
			Builder.DebugProduceImportableSurfaceImage(surface.Handle, index, mustWait, waitValue, signalValue, firstHalfOfRows, secondHalfOfRows);
			surface.PresentImage(index, true);
			return true;
		}

		public TexelRgba32[] CaptureTopToBottom() {
			TexelRgba32[]? result = null;
			Renderer.CaptureScreenshot((_, texels) => result = texels.ToArray(), presentFrameTopToBottom: true);
			return result ?? throw new InvalidOperationException("No capture.");
		}

		public void Dispose() {
			Renderer.Dispose();
			Canvas.Dispose();
			Buffer.Dispose();
			Factory.Dispose();
		}
	}

	static TexelRgba32 TopRow(TexelRgba32[] pixels) => pixels[2 * Width + Width / 2];
	static TexelRgba32 BottomRow(TexelRgba32[] pixels) => pixels[(Height - 3) * Width + Width / 2];

	static void AssertColor(ColorVect expected, TexelRgba32 actual, string message) {
		static byte ToByte(float v) => (byte) MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);
		var expectedTexel = new TexelRgba32(ToByte(expected.Red), ToByte(expected.Green), ToByte(expected.Blue), ToByte(expected.Alpha));
		Assert.AreEqual(expectedTexel, actual, message);
	}

	[Test]
	public void ShouldDisplayPresentedImagesWithCorrectOrientation() {
		using var rig = new Rig();
		var bottomFirst = rig.CreateSurfaceOrIgnore(imagesStoreRowsTopToBottom: false);
		var image = rig.ShowFullScreen(bottomFirst);
		rig.Produce(bottomFirst, Red, Blue);
		var pixels = rig.CaptureTopToBottom();
		AssertColor(Red, BottomRow(pixels), "First rows of a bottom-first image should be at the bottom.");
		AssertColor(Blue, TopRow(pixels), "Last rows of a bottom-first image should be at the top.");

		var topFirst = rig.CreateSurfaceOrIgnore(imagesStoreRowsTopToBottom: true);
		Assert.IsTrue(topFirst.ImagesStoreRowsTopToBottom);
		image.SetTexture(topFirst.CreateDynamicTexture());
		rig.Produce(topFirst, Red, Blue);
		pixels = rig.CaptureTopToBottom();
		AssertColor(Red, TopRow(pixels), "First rows of a top-first image should be at the top.");
		AssertColor(Blue, BottomRow(pixels), "Last rows of a top-first image should be at the bottom.");

		image.Dispose();
		bottomFirst.Dispose();
		topFirst.Dispose();
	}

	[Test]
	public void ShouldStartTransparentAndRetainLastFrameUntilANewOneIsPresented() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		var image = rig.ShowFullScreen(surface);
		AssertColor(new ColorVect(0f, 0f, 0f, 0f), TopRow(rig.CaptureTopToBottom()), "A new surface should display as transparent.");
		rig.Produce(surface, Green, Green);
		for (var i = 0; i < 5; ++i) rig.Renderer.Render();
		AssertColor(Green, TopRow(rig.CaptureTopToBottom()), "The last presented image should keep being displayed.");
		image.Dispose();
		surface.Dispose();
	}

	[Test]
	public void ShouldShowOnlyTheNewestOfSeveralImagesPresentedBetweenRenders() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		var image = rig.ShowFullScreen(surface);
		for (var i = 0; i < 20; ++i) {
			var older = i % 2 == 0 ? Red : Blue;
			var newer = i % 2 == 0 ? Green : Red;
			rig.Produce(surface, older, older);
			rig.Produce(surface, newer, newer);
			var pixels = rig.CaptureTopToBottom();
			AssertColor(newer, TopRow(pixels), $"Iteration {i}: newest presented image should be displayed.");
			AssertColor(newer, BottomRow(pixels), $"Iteration {i}: newest presented image should be displayed in full.");
		}
		image.Dispose();
		surface.Dispose();
	}

	[Test]
	public void ShouldNeverShowStaleOrTornFramesAtVaryingProducerRates() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		var image = rig.ShowFullScreen(surface);
		var frame = 0;
		ColorVect ColorFor(int f) => new((f % 256) / 255f, (f / 256 % 256) / 255f, 128f / 255f, 1f);
		void Run(int iterations, Func<int, int> producedPerIteration) {
			for (var i = 0; i < iterations; ++i) {
				var count = producedPerIteration(i);
				for (var p = 0; p < count; ++p) {
					++frame;
					rig.Produce(surface, ColorFor(frame), ColorFor(frame));
				}
				var pixels = rig.CaptureTopToBottom();
				AssertColor(ColorFor(frame), TopRow(pixels), $"Frame {frame}: top");
				AssertColor(ColorFor(frame), BottomRow(pixels), $"Frame {frame}: bottom");
			}
		}
		Run(60, _ => 1);
		Run(30, _ => 2);
		Run(45, i => i % 3 == 0 ? 1 : 0);
		image.Dispose();
		surface.Dispose();
	}

	[Test]
	public void AbandonedImagesShouldNotBeDisplayed() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		var image = rig.ShowFullScreen(surface);
		rig.Produce(surface, Green, Green);
		rig.CaptureTopToBottom();
		Assert.IsTrue(surface.TryAcquireNextImage(out var index, out _));
		surface.PresentImage(index, false);
		AssertColor(Green, TopRow(rig.CaptureTopToBottom()), "An abandoned image should not replace the displayed one.");
		Assert.Throws<InvalidOperationException>(() => surface.PresentImage(index, true));
		rig.Produce(surface, Red, Red);
		AssertColor(Red, TopRow(rig.CaptureTopToBottom()), "Surface should keep working after an abandoned image.");
		image.Dispose();
		surface.Dispose();
	}

	[Test]
	public void ShouldNotAllowMoreAcquiredImagesThanImageCount() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		var acquired = new List<int>();
		while (surface.TryAcquireNextImage(out var index, out _)) acquired.Add(index);
		Assert.AreEqual(surface.ImageCount, acquired.Count);
		CollectionAssert.AllItemsAreUnique(acquired);
		foreach (var index in acquired) surface.PresentImage(index, false);
		surface.Dispose();
	}

	[Test]
	public void ShouldExposeImageHandlesAndDeviceIdentity() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		Assert.AreEqual(new XYPair<int>(Width, Height), surface.Dimensions);
		Assert.IsTrue(surface.Capabilities.IsSupported);
		Assert.AreEqual(ImportableRenderSurfaceCreationConfig.DefaultImageHandleTypeForCurrentOperatingSystem, surface.Capabilities.ImageHandleType);
		for (var i = 0; i < surface.ImageCount; ++i) {
			var exported = surface.ExtractImage(i);
			Assert.AreNotEqual(0UL, (ulong) exported.ImageHandle.AsInteger);
			Assert.Greater(exported.ImageSizeBytes, 0L);
			surface.CloseExportedHandle(exported.ImageHandle);
			surface.CloseExportedHandle(exported.ReadySemaphoreHandle);
			surface.CloseExportedHandle(exported.ReleasedSemaphoreHandle);
		}
		Assert.Throws<ArgumentOutOfRangeException>(() => surface.ExtractImage(surface.ImageCount));

		Span<byte> deviceUuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DeviceUuidLengthBytes];
		Span<byte> exportDeviceUuid = stackalloc byte[ExportableRenderSurfaceCapabilities.DeviceUuidLengthBytes];
		Span<byte> driverUuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DriverUuidLengthBytes];
		surface.CopyDeviceUuid(deviceUuid);
		surface.CopyDriverUuid(driverUuid);
		if (rig.Factory.RendererBuilder.TryCreateExportableRenderSurface((16, 16)) is { } exportable) {
			exportable.CopyDeviceUuid(exportDeviceUuid);
			Assert.IsTrue(deviceUuid.SequenceEqual(exportDeviceUuid));
			Span<byte> exportDriverUuid = stackalloc byte[ExportableRenderSurfaceCapabilities.DriverUuidLengthBytes];
			exportable.CopyDriverUuid(exportDriverUuid);
			Assert.IsTrue(driverUuid.SequenceEqual(exportDriverUuid));
			exportable.Dispose();
		}
		surface.Dispose();
	}

	[Test]
	public void ClosingDefaultHandlesShouldDoNothing() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		var fdCountBefore = OperatingSystem.IsLinux() ? Directory.GetFiles("/proc/self/fd").Length : 0;
		surface.CloseExportedHandle(default);
		if (rig.Factory.RendererBuilder.TryCreateExportableRenderSurface((16, 16)) is { } exportable) {
			exportable.CloseExportedHandle(default);
			exportable.Dispose();
		}
		if (OperatingSystem.IsLinux()) {
			Assert.IsTrue(File.Exists("/proc/self/fd/0"), "Closing a default handle closed stdin.");
			Assert.AreEqual(fdCountBefore, Directory.GetFiles("/proc/self/fd").Length);
		}
		surface.Dispose();
	}

	[Test]
	public void ShouldOwnItsTextureAndRejectDisposalWhileTheTextureIsInUse() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		var texture = surface.CreateDynamicTexture();
		Assert.AreEqual(texture, surface.CreateDynamicTexture());
		Assert.AreEqual(new XYPair<int>(Width, Height), texture.Dimensions);
		Assert.IsFalse(texture.AllowsDynamicWrites);
		StringAssert.Contains(surface.GetNameAsNewStringObject(), texture.GetNameAsNewStringObject());
		var image = rig.ShowFullScreen(surface);
		Assert.Throws<ResourceDependencyException>(() => surface.Dispose());
		image.Dispose();
		surface.Dispose();
		Assert.Throws<ObjectDisposedException>(() => _ = texture.Dimensions);
		Assert.Throws<ObjectDisposedException>(() => _ = surface.Dimensions);
	}

	[Test]
	public void RepeatedCreationAndDisposalShouldNotLeak() {
		using var rig = new Rig();
		_ = rig.CreateSurfaceOrIgnore();

		void CreateUseAndDisposeSurface(int i) {
			var surface = rig.CreateSurfaceOrIgnore();
			var image = rig.ShowFullScreen(surface);
			if (i % 10 == 0) {
				var exported = surface.ExtractImage(i % surface.ImageCount);
				surface.CloseExportedHandle(exported.ImageHandle);
				surface.CloseExportedHandle(exported.ReadySemaphoreHandle);
				surface.CloseExportedHandle(exported.ReleasedSemaphoreHandle);
				rig.Produce(surface, Green, Blue);
			}
			rig.Renderer.Render();
			image.Dispose();
			surface.Dispose();
		}

		for (var i = 0; i < 50; ++i) CreateUseAndDisposeSurface(i);
		var fdCountBefore = OperatingSystem.IsLinux() ? Directory.GetFiles("/proc/self/fd").Length : 0;
		for (var i = 0; i < 100; ++i) CreateUseAndDisposeSurface(i);
		if (OperatingSystem.IsLinux()) Assert.LessOrEqual(Directory.GetFiles("/proc/self/fd").Length, fdCountBefore + 2);
	}

	[Test]
	public void ShouldDisplayImagesRenderedByOpenGlOnTheSameDevice() {
		using var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore();
		using var producer = GlImportProducer.TryCreate(surface, out var reason);
		if (producer == null) {
			surface.Dispose();
			Assert.Ignore(reason);
			return;
		}
		Span<byte> vulkanDeviceUuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DeviceUuidLengthBytes];
		Span<byte> vulkanDriverUuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DriverUuidLengthBytes];
		surface.CopyDeviceUuid(vulkanDeviceUuid);
		surface.CopyDriverUuid(vulkanDriverUuid);
		var (glDeviceUuid, glDriverUuid) = producer.GetGlUuids();
		Assert.IsTrue(vulkanDeviceUuid.SequenceEqual(glDeviceUuid), "GL and Vulkan device UUIDs should match.");
		Assert.IsTrue(vulkanDriverUuid.SequenceEqual(glDriverUuid), "GL and Vulkan driver UUIDs should match.");

		var image = rig.ShowFullScreen(surface);
		for (var frame = 0; frame < 60; ++frame) {
			var lower = new ColorVect((frame * 4 % 256) / 255f, 1f - (frame * 4 % 256) / 255f, 0f, 1f);
			var upper = new ColorVect(0f, 0f, (255 - frame) / 255f, 1f);
			var stopwatch = Stopwatch.StartNew();
			int index;
			bool mustWait;
			while (!surface.TryAcquireNextImage(out index, out mustWait)) {
				if (stopwatch.Elapsed > TimeSpan.FromSeconds(10d)) Assert.Fail("Could not acquire an image within the timeout.");
				rig.Renderer.Render();
			}
			producer.RenderInto(index, mustWait, lower, upper);
			surface.PresentImage(index, true);
			var pixels = rig.CaptureTopToBottom();
			AssertColor(upper, TopRow(pixels), $"Frame {frame}: GL's upper rows should be at the top of the display.");
			AssertColor(lower, BottomRow(pixels), $"Frame {frame}: GL's lower rows should be at the bottom of the display.");
		}
		image.Dispose();
		surface.Dispose();
	}

	[Test]
	public void FactoryDisposalWithLiveCanvasImageUsingSurfaceTextureShouldBeSafe() {
		var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore(disposeRigIfUnsupported: true);
		_ = rig.ShowFullScreen(surface);
		rig.Produce(surface, Green, Blue);
		rig.Renderer.Render();
		Assert.DoesNotThrow(rig.Factory.Dispose);
	}

	[Test]
	public void DisposingImageThenSurfaceThenRenderingShouldBeSafe() {
		using var rig = new Rig();
		for (var i = 0; i < 5; ++i) {
			var surface = rig.CreateSurfaceOrIgnore();
			var image = rig.ShowFullScreen(surface);
			rig.Produce(surface, Green, Blue);
			rig.Renderer.Render();
			image.Dispose();
			surface.Dispose();
			rig.Renderer.Render();
			rig.Renderer.RenderAndWaitForGpu();
		}
	}

	[Test]
	public void FactoryDisposalWithLiveSurfacesShouldBeSafe() {
		var rig = new Rig();
		var surface = rig.CreateSurfaceOrIgnore(disposeRigIfUnsupported: true);
		rig.Produce(surface, Green, Blue);
		_ = rig.CreateSurfaceOrIgnore();
		Assert.DoesNotThrow(rig.Factory.Dispose);
	}
}
