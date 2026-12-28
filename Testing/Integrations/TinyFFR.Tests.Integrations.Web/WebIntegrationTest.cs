using System.Net.Http;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Egodystonic.TinyFFR;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.Web;
using Egodystonic.TinyFFR.World;

namespace TinyFFR.Tests.Integrations.Web;

[SupportedOSPlatform("browser")]
[TestFixture, Explicit]
class WebIntegrationTest {
	const string FileSystemModelPath = "models/BoxTextured.glb";
	const string HttpModelPath = "models/EmissiveStrengthTest.glb";
	static readonly Rotation CubeRotationPerSec = new Rotation(60f, Direction.Up) + new Rotation(25f, Direction.Right);

	[Test]
	public async Task Execute() {
		var pageUri = new Uri(JSHost.GlobalThis.GetPropertyAsJSObject("location")!.GetPropertyAsString("href")!);
		using var httpClient = new HttpClient { BaseAddress = pageUri };
		var httpModelBytes = await httpClient.GetByteArrayAsync(HttpModelPath);

		using var factory = new LocalTinyFfrFactory();
		using var window = factory.WindowBuilder.CreateWindow(factory.DisplayDiscoverer.Primary ?? throw new InvalidOperationException("No display connected!"));
		using var scene = factory.SceneBuilder.CreateScene();
		using var camera = factory.CameraBuilder.CreateCamera(initialPosition: (0f, 0.6f, -5f));
		using var light = factory.LightBuilder.CreatePointLight(position: (0.5f, 2f, -3f));
		scene.Add(light);
		scene.SetBackdrop(BuiltInSceneBackdrop.Clouds);

		using var mesh = factory.MeshBuilder.CreateCuboid(new Cuboid(1f));
		using var chequerboardMap = factory.TextureBuilder.CreateColorMap(TexturePattern.Chequerboard<ColorVect>(StandardColor.Maroon, StandardColor.White), includeAlpha: false);
		using var blendMap = factory.TextureBuilder.CreateColorMap(StandardColor.Blue, includeAlpha: false);
		using var absorptionTransmissionMap = factory.TextureBuilder.CreateAbsorptionTransmissionMap();
		using var absorptionBlendMap = factory.TextureBuilder.CreateAbsorptionTransmissionMap(absorption: StandardColor.Green);

		using var standardMaterial = factory.MaterialBuilder.CreateStandardMaterial(chequerboardMap, enablePerInstanceEffects: true);
		using var fullRefractionMaterial = factory.MaterialBuilder.CreateTransmissiveMaterial(chequerboardMap, absorptionTransmissionMap, TransmissiveMaterialQuality.FullReflectionsAndRefraction, enablePerInstanceEffects: true);
		using var skyboxRefractionMaterial = factory.MaterialBuilder.CreateTransmissiveMaterial(chequerboardMap, absorptionTransmissionMap, TransmissiveMaterialQuality.SkyboxOnlyReflectionsAndRefraction, enablePerInstanceEffects: true);

		using var standardCube = factory.ObjectBuilder.CreateModelInstance(mesh, standardMaterial, initialPosition: (-2.2f, 1f, 0f), name: "Standard Effects Cube");
		using var fullRefractionCube = factory.ObjectBuilder.CreateModelInstance(mesh, fullRefractionMaterial, initialPosition: (0f, 1f, 0f), name: "Full Refraction Cube");
		using var skyboxRefractionCube = factory.ObjectBuilder.CreateModelInstance(mesh, skyboxRefractionMaterial, initialPosition: (2.2f, 1f, 0f), name: "Skybox Refraction Cube");
		ModelInstance[] cubes = [standardCube, fullRefractionCube, skyboxRefractionCube];
		foreach (var cube in cubes) scene.Add(cube);

		standardCube.MaterialEffects!.Value.SetBlendTexture(MaterialEffectMapType.Color, blendMap);
		fullRefractionCube.MaterialEffects!.Value.SetBlendTexture(MaterialEffectMapType.AbsorptionTransmission, absorptionBlendMap);
		skyboxRefractionCube.MaterialEffects!.Value.SetBlendTexture(MaterialEffectMapType.AbsorptionTransmission, absorptionBlendMap);

		using var fileSystemModel = factory.AssetLoader.LoadBundledAsset(FileSystemModelPath);
		using var fileSystemInstances = factory.ObjectBuilder.CreateModelInstances(fileSystemModel, initialPosition: (-1.1f, -0.8f, 0f), initialScaling: fileSystemModel.CalculateScalingForSize((1f, 1f, 1f)));
		scene.Add(fileSystemInstances);

		using var httpModel = factory.AssetLoader.LoadBundledAsset(httpModelBytes, "glb");
		using var httpInstances = factory.ObjectBuilder.CreateModelInstances(httpModel, initialPosition: (1.1f, -0.8f, 0f), initialScaling: httpModel.CalculateScalingForSize((1f, 1f, 1f)));
		scene.Add(httpInstances);

		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, window);

		TinyFfrAsyncOperation<PixelPickResult?>? pendingPick = null;
		TinyFfrAsyncOperation? pendingScreenshot = null;
		var elapsedSeconds = 0f;
		var pickCoord = XYPair<int>.Zero;

		await factory.ApplicationLoopBuilder.StartWebBrowserUiLoopAsync((deltaTime, loop) => {
			elapsedSeconds += (float) deltaTime.TotalSeconds;
			var blendDistance = MathF.Sin(elapsedSeconds) * 0.5f + 0.5f;
			foreach (var cube in cubes) {
				cube.RotateBy(CubeRotationPerSec * deltaTime.AsDeltaTime());
				var effects = cube.MaterialEffects!.Value;
				effects.SetTransform(new Transform2D(translation: (elapsedSeconds * 0.1f, 0f), scaling: (2f, 2f)));
				effects.SetBlendDistance(cube == standardCube ? MaterialEffectMapType.Color : MaterialEffectMapType.AbsorptionTransmission, blendDistance);
			}

			if (pendingPick is null && loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.MouseLeft)) {
				pickCoord = loop.Input.KeyboardAndMouse.MouseCursorPosition;
				pendingPick = renderer.PickModelInstanceFromRenderSurfaceAsync(pickCoord);
			}
			if (pendingPick is { IsCompleted: true } completedPick) {
				_ = completedPick.GetResultAndDisposeOperation(TimeSpan.Zero, out var pickResult);
				Console.WriteLine(pickResult is { } hit ? $"Picked '{hit.ModelInstance.GetNameAsNewStringObject()}' at {hit.Position} (cursor {pickCoord})." : $"Picked nothing (cursor {pickCoord}).");
				pendingPick = null;
			}

			if (pendingScreenshot is null && loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.S)) {
				pendingScreenshot = renderer.CaptureScreenshotAsync((dimensions, texels) => Console.WriteLine($"Captured a {dimensions.X}x{dimensions.Y} screenshot ({texels.Length} texels)."));
			}
			if (pendingScreenshot is { IsCompleted: true } completedScreenshot) {
				completedScreenshot.DisposeOperation();
				pendingScreenshot = null;
			}

			renderer.Render();
		});
	}
}
