using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Egodystonic.TinyFFR;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR.Web.HelloCube;

[SupportedOSPlatform("browser")]
static partial class HelloCube {
	static readonly Rotation CubeRotationPerSec = new Rotation(60f, Direction.Up) + new Rotation(25f, Direction.Right);

	static LocalTinyFfrFactory? _factory;
	static ApplicationLoop _loop;
	static ScenePrimitive _scenePrimitive;
	static Renderer _renderer;
	static PositionedRotatedCuboid _cube = PositionedRotatedCuboid.UnitCubeAtOriginUnrotated;

	public static void Main() {
		_factory = new LocalTinyFfrFactory(
			factoryConfig: new LocalTinyFfrFactoryConfig {
				MemoryUsageRubric = MemoryUsageRubric.UseSignificantlyLessMemory,
				ThreadingConfig = new ThreadingConfig {
					WorkerThreadCount = 0,
					InstallTinyFfrSynchronizationContextIfNonePreExisting = false
				}
			},
			rendererBuilderConfig: new RendererBuilderConfig { RenderingApi = RenderingBackendApi.WebGpu }
		);

		var primaryDisplay = _factory.DisplayDiscoverer.Primary ?? throw new InvalidOperationException("No display connected!");
		var window = _factory.WindowBuilder.CreateWindow(primaryDisplay);
		var scene = _factory.SceneBuilder.CreateScene();
		var camera = _factory.CameraBuilder.CreateCamera(initialPosition: (0f, 0f, -2f));
		_scenePrimitive = scene.AddPrimitive();
		_renderer = _factory.RendererBuilder.CreateRenderer(scene, camera, window, new RendererCreationConfig { GpuSynchronizationFrameBufferCount = -1 });
		_loop = _factory.ApplicationLoopBuilder.CreateLoop();
	}

	[JSExport]
	public static void Frame() {
		if (!_loop.TryIterateOnce(out var deltaTime)) return;
		_cube = _cube.RotatedBy(CubeRotationPerSec * deltaTime.AsDeltaTime());
		_scenePrimitive.SetGeometryShape(_cube);
		_renderer.Render();
	}
}
