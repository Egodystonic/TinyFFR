// Created on 2024-01-22 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using Egodystonic.TinyFFR.Assets.Local;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Testing;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;
using System;
using System.Numerics;

namespace Egodystonic.TinyFFR;

[TestFixture, Explicit]
class LocalRenderOutputBufferTest {
	static readonly double MaxHslAverageDiffFraction = 0.00075d;
	static readonly float MinHueComparisonSaturation = 0.15f;
	static readonly XYPair<int> RenderDimensions = (480, 270);
	static readonly TimeSpan AsyncTimeout = TimeSpan.FromSeconds(30d);
	static readonly (string Name, ColorVect Color)[] SceneColors = [
		("purple", new(0.3f, 0f, 0.3f)),
		("green", new(0f, 0.3f, 0f))
	];
	static string _screenshotsDir = null!;
	static string _bitmapsDir = null!;

	[SetUp]
	public void SetUpTest() {
		Console.WriteLine("Screenshots and bitmaps should show cube at upper half of all captures, with a red 'Top' label above a blue 'Bottom' label on the left");
		Console.WriteLine("The window's cube is textured with the render buffer's output, which should also show its 'Top' label above its 'Bottom' label (i.e. not upside-down)");

		_screenshotsDir = SetUpCleanTestDir("screenshots");
		Console.WriteLine("Screenshots being written to " + _screenshotsDir);

		_bitmapsDir = SetUpCleanTestDir("bitmaps");
		Console.WriteLine("Bitmaps being written to " + _bitmapsDir);
	}

	[TearDown]
	public void TearDownTest() {
		Console.WriteLine("Screenshots were written to " + _screenshotsDir);
		Console.WriteLine("Bitmaps were written to " + _bitmapsDir);
	}

	[Test]
	public async Task Execute() {
		await TestRenderTargetAsTexture();
		await TestReadbacksAndBitmapWriting();
	}

	async Task TestRenderTargetAsTexture() {
		using var factory = new LocalTinyFfrFactory();
		using var cubeMesh = factory.AssetLoader.MeshBuilder.CreateCuboid(Cuboid.UnitCube);

		// RenderBuffer Scene
		using var renderBufferCamera = factory.CameraBuilder.CreateCamera(Location.Origin);
		using var renderBufferMatColorTex = factory.TextureBuilder.CreateColorMap(TexturePattern.PlainFill(ColorVect.WhiteOpaque), includeAlpha: false, name: "color");
		using var renderBufferMatNormalTex = factory.TextureBuilder.CreateNormalMap(TexturePattern.Rectangles(
			interiorSize: (256, 256),
			borderSize: (64, 64),
			paddingSize: (0, 0),
			interiorValue: SphericalTranslation.ZeroZero,
			borderRightValue: new SphericalTranslation(Orientation2D.Right.ToPolarAngle()!.Value, 45f),
			borderTopValue: new SphericalTranslation(Orientation2D.Up.ToPolarAngle()!.Value, 45f),
			borderLeftValue: new SphericalTranslation(Orientation2D.Left.ToPolarAngle()!.Value, 45f),
			borderBottomValue: new SphericalTranslation(Orientation2D.Down.ToPolarAngle()!.Value, 45f),
			paddingValue: SphericalTranslation.ZeroZero,
			repetitions: (8, 8)
		), "normal");
		using var renderBufferMat = factory.MaterialBuilder.CreateStandardMaterial(renderBufferMatColorTex, renderBufferMatNormalTex, name: "mat");
		using var renderBufferModel = factory.ObjectBuilder.CreateModelInstance(
			cubeMesh,
			renderBufferMat,
			initialPosition: Location.Origin + Direction.Forward * 1.5f + Direction.Up * 0.4f,
			initialRotation: Direction.Up % 30f + Direction.Right % 14f
		);
		using var renderBuffer = factory.RendererBuilder.CreateRenderOutputBuffer((1024, 1024));
		using var renderBufferScene = factory.SceneBuilder.CreateScene(backdropColor: StandardColor.Green);
		renderBufferScene.Add(renderBufferModel);
		AddOrientationLabels(renderBufferScene, renderBufferCamera.Position);
		using var renderBufferRenderer = factory.RendererBuilder.CreateRenderer(renderBufferScene, renderBufferCamera, renderBuffer);
		
		Assert.AreEqual(renderBufferScene, renderBufferRenderer.TargetScene);
		Assert.AreEqual(renderBuffer, renderBufferRenderer.TargetBuffer);
		Assert.AreEqual(null, renderBufferRenderer.TargetWindow);
		Assert.AreEqual(renderBufferCamera, renderBufferRenderer.TargetCamera);

		// Window Scene
		using var windowColorTex = renderBuffer.CreateDynamicTexture();
		using var windowMat = factory.MaterialBuilder.CreateStandardMaterial(windowColorTex);
		using var windowModel = factory.ObjectBuilder.CreateModelInstance(
			cubeMesh,
			windowMat,
			initialPosition: Location.Origin + Direction.Forward * 1.35f + Direction.Up * 0.4f
		);
		using var windowCamera = factory.CameraBuilder.CreateCamera((0f, 0f, -1f), initialViewDirection: (0f, 0.2f, 1f));
		using var window = factory.WindowBuilder.CreateWindow(factory.DisplayDiscoverer.Primary!.Value);
		using var windowScene = factory.SceneBuilder.CreateScene(backdropColor: ColorVect.WhiteOpaque);
		windowScene.Add(windowModel);
		AddOrientationLabels(windowScene, windowCamera.Position);
		using var windowRenderer = factory.RendererBuilder.CreateRenderer(windowScene, windowCamera, window);

		Assert.AreEqual(windowScene, windowRenderer.TargetScene);
		Assert.AreEqual(window, windowRenderer.TargetWindow);
		Assert.AreEqual(null, windowRenderer.TargetBuffer);
		Assert.AreEqual(windowCamera, windowRenderer.TargetCamera);

		await factory.ApplicationLoopBuilder.RunTestLoopAsync((frameTime, loop) => {
			var dt = (float) frameTime.TotalSeconds;
			renderBufferModel.RotateBy(dt * (Direction.Down % 90f));
			renderBufferRenderer.Render();
			windowRenderer.Render();

			return loop.TotalIteratedTime < TimeSpan.FromSeconds(10d);
		});

		Task AwaitScreenshot(TinyFfrAsyncOperation operation) => factory.ApplicationLoopBuilder.RunTestLoopUntilCompleteAsync(operation, AsyncTimeout, windowRenderer.Render);

		await AwaitScreenshot(renderBufferRenderer.CaptureScreenshotAsync(Path.Combine(_screenshotsDir, "rbb_direct.bmp")));
		await AwaitScreenshot(renderBufferRenderer.CaptureScreenshotAsync((dim, tex) => ImageUtils.SaveBitmap(Path.Combine(_screenshotsDir, "rbb_delegate.bmp"), dim, tex)));
		await AwaitScreenshot(CaptureRenderBufferViaFunctionPointer(renderBufferRenderer));

		await AwaitScreenshot(windowRenderer.CaptureScreenshotAsync(Path.Combine(_screenshotsDir, "window_direct.bmp")));
		await AwaitScreenshot(windowRenderer.CaptureScreenshotAsync((dim, tex) => ImageUtils.SaveBitmap(Path.Combine(_screenshotsDir, "window_delegate.bmp"), dim, tex)));
		await AwaitScreenshot(CaptureWindowViaFunctionPointer(windowRenderer));

		Assert.AreEqual(6, Directory.GetFiles(_screenshotsDir, "*.bmp").Length);
	}

	static unsafe TinyFfrAsyncOperation CaptureRenderBufferViaFunctionPointer(Renderer renderer) {
		static void WriteScreenshot(XYPair<int> dim, ReadOnlySpan<TexelRgba32> tex) => ImageUtils.SaveBitmap(Path.Combine(_screenshotsDir, "rbb_fnptr.bmp"), dim, tex);
		return renderer.CaptureScreenshotAsync(&WriteScreenshot, captureResolution: (800, 600));
	}

	static unsafe TinyFfrAsyncOperation CaptureWindowViaFunctionPointer(Renderer renderer) {
		static void WriteScreenshot(XYPair<int> dim, ReadOnlySpan<TexelRgba32> tex) => ImageUtils.SaveBitmap(Path.Combine(_screenshotsDir, "window_fnptr.bmp"), dim, tex);
		return renderer.CaptureScreenshotAsync(&WriteScreenshot, captureResolution: (800, 600));
	}

	async Task TestReadbacksAndBitmapWriting() {
		using var factory = new LocalTinyFfrFactory();
		using var camera = factory.CameraBuilder.CreateCamera(Location.Origin);
		using var colorTex = factory.TextureBuilder.CreateColorMap(TexturePattern.PlainFill(ColorVect.WhiteOpaque), includeAlpha: false, name: "color");
		using var normalTex = factory.TextureBuilder.CreateNormalMap(TexturePattern.Rectangles(
			interiorSize: (256, 256),
			borderSize: (64, 64),
			paddingSize: (0, 0),
			interiorValue: SphericalTranslation.ZeroZero,
			borderRightValue: new SphericalTranslation(Orientation2D.Right.ToPolarAngle()!.Value, 45f),
			borderTopValue: new SphericalTranslation(Orientation2D.Up.ToPolarAngle()!.Value, 45f),
			borderLeftValue: new SphericalTranslation(Orientation2D.Left.ToPolarAngle()!.Value, 45f),
			borderBottomValue: new SphericalTranslation(Orientation2D.Down.ToPolarAngle()!.Value, 45f),
			paddingValue: SphericalTranslation.ZeroZero,
			repetitions: (8, 8)
		), "normal");
		using var mat = factory.MaterialBuilder.CreateStandardMaterial(colorTex, normalTex, name: "mat");
		using var mesh = factory.AssetLoader.MeshBuilder.CreateCuboid(Cuboid.UnitCube);
		using var cube = factory.ObjectBuilder.CreateModelInstance(
			mesh,
			mat,
			Direction.Forward * 2.2f + Location.Origin + Direction.Up * 0.4f,
			Direction.Up % 30f + Direction.Right % 14f
		);
		using var light = factory.LightBuilder.CreatePointLight(camera.Position);

		var texelDumps = SceneColors.ToDictionary(tuple => tuple.Name, _ => new List<TexelRgba32[]>());
		for (var frameBufferCount = 0; frameBufferCount <= RendererCreationConfig.MaxGpuSynchronizationFrameBufferCount; ++frameBufferCount) {
			var scenes = SceneColors.ToDictionary(tuple => tuple.Name, tuple => {
				var result = factory.SceneBuilder.CreateScene(backdropColor: tuple.Color);
				result.Add(cube);
				result.Add(light);
				AddOrientationLabels(result, camera.Position);
				return result;
			});

			try {
				foreach (var kvp in scenes) {
					await RenderSceneToBitmapAndStoreTexels(
						factory.RendererBuilder,
						factory.ApplicationLoopBuilder,
						kvp.Value,
						camera,
						texelDumps[kvp.Key],
						Path.Combine(_bitmapsDir, kvp.Key + "_wait_" + frameBufferCount + ".bmp"),
						frameBufferCount,
						waitExplicitly: true
					);
					await RenderSceneToBitmapAndStoreTexels(
						factory.RendererBuilder,
						factory.ApplicationLoopBuilder,
						kvp.Value,
						camera,
						texelDumps[kvp.Key],
						Path.Combine(_bitmapsDir, kvp.Key + "_cycle_" + frameBufferCount + ".bmp"),
						frameBufferCount,
						waitExplicitly: false
					);
				}
			}
			finally {
				foreach (var scene in scenes.Values) scene.Dispose();
			}
		}

		Console.WriteLine($"Comparing texel dumps (max diff = {PercentageUtils.ConvertFractionToPercentageString((float) MaxHslAverageDiffFraction, "N5")})");
		foreach (var kvp in texelDumps) {
			var list = kvp.Value;
			foreach (var file in Directory.GetFiles(_bitmapsDir).Where(f => Path.GetFileName(f).StartsWith(kvp.Key, StringComparison.OrdinalIgnoreCase))) {
				var dump = new TexelRgba32[list[0].Length];
				factory.AssetLoader.ReadTexture(file, dump.AsSpan());
				list.Add(dump);
			}
			Assert.AreEqual(4 * (RendererCreationConfig.MaxGpuSynchronizationFrameBufferCount + 1), list.Count);

			var hueValues = new float[list.Count][];
			var saturationValues = new float[list.Count][];
			var cumulativeSaturationValues = new double[list.Count];
			var cumulativeLightnessValues = new double[list.Count];
			for (var i = 0; i < list.Count; ++i) {
				Assert.AreEqual(list[0].Length, list[i].Length);

				hueValues[i] = new float[list[0].Length];
				saturationValues[i] = new float[list[0].Length];
				for (var t = 0; t < list[0].Length; ++t) {
					list[i][t].ToColorVect().ToHueSaturationLightness(out var h, out var s, out var l);
					hueValues[i][t] = h.Radians;
					saturationValues[i][t] = s;
					cumulativeSaturationValues[i] += s;
					cumulativeLightnessValues[i] += l;
				}
			}

			for (var i = 1; i < list.Count; ++i) {
				var chromaticTexelCount = 0;
				var referenceHueSum = 0d;
				var comparisonHueSum = 0d;
				for (var t = 0; t < list[0].Length; ++t) {
					if (saturationValues[0][t] < MinHueComparisonSaturation || saturationValues[i][t] < MinHueComparisonSaturation) continue;
					referenceHueSum += hueValues[0][t];
					comparisonHueSum += hueValues[i][t];
					++chromaticTexelCount;
				}
				Assert.Greater(chromaticTexelCount, 0);

				var meanReferenceHue = referenceHueSum / chromaticTexelCount;
				var hueDiff = Math.Abs(meanReferenceHue - comparisonHueSum / chromaticTexelCount);
				var satDiff = Math.Abs(cumulativeSaturationValues[0] / list[0].Length - cumulativeSaturationValues[i] / list[0].Length);
				var lightDiff = Math.Abs(cumulativeLightnessValues[0] / list[0].Length - cumulativeLightnessValues[i] / list[0].Length);

				Console.WriteLine($"Hue diff #{i}: {PercentageUtils.ConvertFractionToPercentageString((float) (hueDiff / meanReferenceHue), "N5")} (over {chromaticTexelCount} chromatic texels)");
				Console.WriteLine($"Sat diff #{i}: {PercentageUtils.ConvertFractionToPercentageString((float) (satDiff / (cumulativeSaturationValues[0] / list[0].Length)), "N5")}");
				Console.WriteLine($"Lig diff #{i}: {PercentageUtils.ConvertFractionToPercentageString((float) (lightDiff / (cumulativeLightnessValues[0] / list[0].Length)), "N5")}");
				Assert.LessOrEqual(hueDiff / meanReferenceHue, MaxHslAverageDiffFraction);
				Assert.LessOrEqual(satDiff / (cumulativeSaturationValues[0] / list[0].Length), MaxHslAverageDiffFraction);
				Assert.LessOrEqual(lightDiff / (cumulativeLightnessValues[0] / list[0].Length), MaxHslAverageDiffFraction);
			}
		}
	}

	static void AddOrientationLabels(Scene scene, Location cameraPosition) {
		var labelColumn = cameraPosition + Direction.Forward * 2f + Direction.Left * 0.9f;
		_ = scene.AddPrimitiveString(labelColumn + Direction.Up * 0.55f, "Top", new PrimitivePaintbrush(StandardColor.Red), ScenePrimitiveSize.VeryLarge);
		_ = scene.AddPrimitiveString(labelColumn + Direction.Down * 0.55f, "Bottom", new PrimitivePaintbrush(StandardColor.Blue), ScenePrimitiveSize.VeryLarge);
	}

	async Task RenderSceneToBitmapAndStoreTexels(IRendererBuilder builder, ILocalApplicationLoopBuilder loopBuilder, Scene scene, Camera camera, List<TexelRgba32[]> renderDumpList, string bitmapFilePath, int frameBufferCount, bool waitExplicitly) {
		Console.WriteLine("..." + Path.GetFileNameWithoutExtension(bitmapFilePath));

		using var buffer = builder.CreateRenderOutputBuffer(textureDimensions: RenderDimensions);
		using var renderer = builder.CreateRenderer(scene, camera, buffer);

		buffer.ReadNextFrame((size, texels) => {
			Console.WriteLine("> callback for " + Path.GetFileNameWithoutExtension(bitmapFilePath));
			Assert.AreEqual(RenderDimensions, size);
			renderDumpList.Add(texels.ToArray());

			ImageUtils.SaveBitmap(bitmapFilePath, size, texels, new() { IncludeAlphaChannel = false });
		});

		var targetDumpCount = renderDumpList.Count + 1;
		var numFramesToRender = waitExplicitly ? 1 : frameBufferCount + 1;
		var numFramesRendered = 0;
		await loopBuilder.RunTestLoopAsync((_, loop) => {
			if (waitExplicitly) renderer.RenderAndWaitForGpu();
			else renderer.Render();

			if (++numFramesRendered < numFramesToRender) return true;
			return OperatingSystem.IsBrowser() && renderDumpList.Count < targetDumpCount && loop.TotalIteratedTime < AsyncTimeout;
		});
	}
}
