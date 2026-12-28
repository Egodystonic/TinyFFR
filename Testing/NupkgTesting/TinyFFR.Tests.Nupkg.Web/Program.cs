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

namespace TinyFFR.Tests.Nupkg.Web;

[SupportedOSPlatform("browser")]
static class Program {
	static readonly Rotation CubeRotationPerSec = new Rotation(60f, Direction.Up) + new Rotation(25f, Direction.Right);

	public static async Task Main() {
		using var factory = new LocalTinyFfrFactory();
		using var window = factory.WindowBuilder.CreateWindow(factory.DisplayDiscoverer.Primary ?? throw new InvalidOperationException("No display connected!"));
		using var scene = factory.SceneBuilder.CreateScene();
		using var camera = factory.CameraBuilder.CreateCamera(initialPosition: (0f, 0f, -2f));
		using var mesh = factory.MeshBuilder.CreateCuboid(new Cuboid(1f));
		using var colorMap = factory.TextureBuilder.CreateColorMap(StandardColor.Maroon, includeAlpha: false);
		using var material = factory.MaterialBuilder.CreateStandardMaterial(colorMap);
		using var cube = factory.ObjectBuilder.CreateModelInstance(mesh, material);
		using var light = factory.LightBuilder.CreatePointLight(position: (0.5f, 1f, -1.5f));
		scene.Add(cube);
		scene.Add(light);
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, window);

		TinyFfrAsyncOperation<PixelPickResult?>? pendingPick = null;
		TinyFfrAsyncOperation? pendingScreenshot = null;

		await factory.ApplicationLoopBuilder.StartWebBrowserUiLoopAsync((deltaTime, loop) => {
			cube.RotateBy(CubeRotationPerSec * deltaTime.AsDeltaTime());

			if (pendingPick is null && loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.MouseLeft)) {
				pendingPick = renderer.PickModelInstanceFromRenderSurfaceAsync(loop.Input.KeyboardAndMouse.MouseCursorPosition);
			}
			if (pendingPick is { IsCompleted: true } completedPick) {
				_ = completedPick.GetResultAndDisposeOperation(TimeSpan.Zero, out var pickResult);
				Console.WriteLine(pickResult is { } hit ? $"Picked the cube at {hit.Position}." : "Picked nothing.");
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
