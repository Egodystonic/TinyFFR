// Created on 2024-01-22 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Assets;
using Egodystonic.TinyFFR.Assets.Text;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Testing;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR;

[TestFixture, Explicit]
class LocalResourceDisposalTest {
#if TFFR_WEB
	const Quality BackdropQuality = Quality.VeryLow;
#else
	const Quality BackdropQuality = Quality.Standard;
#endif

	char[] _nameDestinationBuffer = null!;

	[SetUp]
	public void SetUpTest() {
		_nameDestinationBuffer = new char[1000];
	}

	[TearDown]
	public void TearDownTest() { }

	[Test]
	public void Execute() {
		var factory = new LocalTinyFfrFactory();

		var displayDiscoverer = factory.DisplayDiscoverer;
		var recommendedDisplay = displayDiscoverer.Primary!.Value;
		var windowBuilder = factory.WindowBuilder;
		var window = windowBuilder.CreateWindow(recommendedDisplay, size: XYPair<int>.One);
		var windowActions = new Action<Window>[] {
			v => _ = v.Handle,
			v => _ = v.GetTitleAsNewStringObject(),
			v => _ = v.GetTitleLength(),
			v => v.CopyTitle(_nameDestinationBuffer),
			v => _ = v.Display,
			v => _ = v.FullscreenStyle,
			v => _ = v.LockCursor,
			v => _ = v.Position,
			v => _ = v.Size,
			v => v.Display = displayDiscoverer.Primary!.Value,
			v => v.FullscreenStyle = WindowFullscreenStyle.NotFullscreen,
			v => v.LockCursor = false,
			v => v.Position = XYPair<int>.Zero,
			v => v.Size = XYPair<int>.One,
			v => v.SetTitle("test")
		};
		AssertUseAfterDisposalThrowsException(windowBuilder.CreateWindow(recommendedDisplay, size: XYPair<int>.One), objectIsAlreadyDisposed: false, windowActions);
		var loopBuilder = factory.ApplicationLoopBuilder;
		var loop = loopBuilder.CreateLoop();
		var loopActions = new Action<ApplicationLoop>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.Input,
			v => _ = v.TimeUntilNextIteration,
			v => _ = v.TotalIteratedTime,
#if !TFFR_WEB
			v => _ = v.IterateOnce(),
#endif
			v => _ = v.TryIterateOnce(out _)
		};
		AssertUseAfterDisposalThrowsException(loopBuilder.CreateLoop(), objectIsAlreadyDisposed: false, loopActions);
		var cameraBuilder = factory.CameraBuilder;
		var camera = cameraBuilder.CreateCamera();
		var cameraActions = new Action<Camera>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.FarPlaneDistance,
			v => _ = v.GetModelMatrix(),
			v => v.GetModelMatrix(out _),
			v => _ = v.GetProjectionMatrix(),
			v => v.GetProjectionMatrix(out _),
			v => _ = v.GetViewMatrix(),
			v => v.GetViewMatrix(out _),
			v => _ = v.HorizontalFieldOfView,
			v => v.MoveBy(Vect.One),
			v => _ = v.NearPlaneDistance,
			v => _ = v.Position,
			v => v.RotateBy(Rotation.None),
			v => v.SetModelMatrix(new Matrix4x4()),
			v => v.SetProjectionMatrix(new Matrix4x4()),
			v => v.SetViewMatrix(new Matrix4x4()),
			v => _ = v.UpDirection,
			v => _ = v.VerticalFieldOfView,
			v => _ = v.ViewDirection,
			v => v.FarPlaneDistance = 1f,
			v => v.HorizontalFieldOfView = 1f,
			v => v.NearPlaneDistance = 0.1f,
			v => v.Position = Location.Origin,
			v => v.UpDirection = Direction.Up,
			v => v.VerticalFieldOfView = 1f,
			v => v.ViewDirection = Direction.Forward
		};
		AssertUseAfterDisposalThrowsException(cameraBuilder.CreateCamera(), objectIsAlreadyDisposed: false, cameraActions);
		var assetLoader = factory.AssetLoader;
		var meshBuilder = assetLoader.MeshBuilder;
		var mesh = meshBuilder.CreateCuboid(new Cuboid(1f));
		var meshActions = new Action<Mesh>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.BufferData
		};
		AssertUseAfterDisposalThrowsException(meshBuilder.CreateCuboid(new Cuboid(1f)), objectIsAlreadyDisposed: false, meshActions);
		var textureBuilder = assetLoader.TextureBuilder;
		var texture = textureBuilder.CreateColorMap(TexturePattern.PlainFill<ColorVect>(StandardColor.RealWorldBrick), includeAlpha: false);
		var textureActions = new Action<Texture>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => _ = v.Dimensions,
			v => _ = v.TexelType,
			v => v.CopyName(_nameDestinationBuffer),
		};
		AssertUseAfterDisposalThrowsException(textureBuilder.CreateColorMap(TexturePattern.PlainFill<ColorVect>(StandardColor.RealWorldBrick), includeAlpha: false), objectIsAlreadyDisposed: false, textureActions);
		var materialBuilder = assetLoader.MaterialBuilder;
		var material = materialBuilder.CreateStandardMaterial(texture, enablePerInstanceEffects: true);
		var materialActions = new Action<Material>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
		};
		AssertUseAfterDisposalThrowsException(materialBuilder.CreateStandardMaterial(texture), objectIsAlreadyDisposed: false, materialActions);
		var model = assetLoader.CreateModel(mesh, material);
		var modelActions = new Action<Model>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.Material,
			v => _ = v.Mesh,
		};
		AssertUseAfterDisposalThrowsException(assetLoader.CreateModel(mesh, material), objectIsAlreadyDisposed: false, modelActions);
		var bundle = assetLoader.LoadBundledAsset(CommonTestAssets.FindAsset("models/CesiumMan.glb"));
		var bundleTable = bundle.AnimationTable;
		bundle.UnderlyingResourceGroup.Dispose(disposeContainedResources: false);
		var bundleTableActions = new Action<MeshGroupAnimationTable>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.Animations.Count,
			v => _ = v.Animations[0].DefaultDurationSeconds,
			v => _ = v.Skeleton.Nodes.Count,
			v => v.Skeleton.GetBindPoseNodeTransforms(v.Skeleton.Nodes[0], out _),
		};
		AssertUseAfterDisposalThrowsException(bundleTable, objectIsAlreadyDisposed: false, bundleTableActions);
		var font = assetLoader.LoadFont();
		var fontActions = new Action<Font>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.MeasureString("Test"),
			v => _ = v.CreatePen(ColorVect.WhiteOpaque),
			v => { var s = v.CreateString("Test"); _ = s.Size; s.Dispose(); },
			v => _ = v.GetTextInstanceTransform(new XYPair<float>(10f, 10f), Location.Origin, Direction.Forward, null, new(1f))
		};
		AssertUseAfterDisposalThrowsException(assetLoader.LoadFont(), objectIsAlreadyDisposed: false, fontActions);
		var objectBuilder = factory.ObjectBuilder;
		var modelInstance = objectBuilder.CreateModelInstance(model);
		var modelInstanceActions = new Action<ModelInstance>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => v.AdjustScaleBy(Vect.One),
			v => v.AdjustScaleBy(1f),
			v => _ = v.Material,
			v => _ = v.MaterialEffects,
			v => v.MaterialEffects!.Value.SetTransform(Transform2D.None),
			v => v.MaterialEffects!.Value.SetBlendTexture(MaterialEffectMapType.Color, texture),
			v => v.MaterialEffects!.Value.SetBlendDistance(MaterialEffectMapType.Color, 1f),
			v => _ = v.Mesh,
			v => v.MoveBy(Vect.One),
			v => _ = v.Position,
			v => v.RotateBy(Rotation.None),
			v => _ = v.Rotation,
			v => v.ScaleBy(Vect.One),
			v => v.ScaleBy(1f),
			v => _ = v.Scaling,
			v => _ = v.Transform,
			v => v.Material = material,
			v => v.Mesh = mesh,
			v => v.Position = Location.Origin,
			v => v.Rotation = Rotation.None,
			v => v.Scaling = Vect.One,
			v => v.Transform = Transform.None
		};
		AssertUseAfterDisposalThrowsException(objectBuilder.CreateModelInstance(model), objectIsAlreadyDisposed: false, modelInstanceActions);
		var lightBuilder = factory.LightBuilder;
		var pointLight = lightBuilder.CreatePointLight();
		var pointLightActions = new Action<PointLight>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => v.AdjustBrightnessBy(1f),
			v => v.AdjustColorHueBy(1f),
			v => v.AdjustColorLightnessBy(1f),
			v => v.AdjustColorSaturationBy(1f),
			v => _ = v.Brightness,
			v => _ = v.Color,
			v => _ = v.ColorHue,
			v => _ = v.ColorLightness,
			v => _ = v.ColorSaturation,
			v => _ = v.MaxIlluminationRadius,
			v => v.MoveBy(Vect.One),
			v => _ = v.Position,
			v => v.ScaleBrightnessBy(1f),
			v => v.Brightness = 1f,
			v => v.Color = ColorVect.WhiteOpaque,
			v => v.ColorHue = 1f,
			v => v.ColorLightness = 1f,
			v => v.ColorSaturation = 1f,
			v => v.MaxIlluminationRadius = 1f,
		};
		AssertUseAfterDisposalThrowsException(lightBuilder.CreatePointLight(), objectIsAlreadyDisposed: false, pointLightActions);
		var spotLight = lightBuilder.CreateSpotLight();
		var spotLightActions = new Action<SpotLight>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => v.AdjustBrightnessBy(1f),
			v => v.AdjustColorHueBy(1f),
			v => v.AdjustColorLightnessBy(1f),
			v => v.AdjustColorSaturationBy(1f),
			v => _ = v.Brightness,
			v => _ = v.Color,
			v => _ = v.ColorHue,
			v => _ = v.ColorLightness,
			v => _ = v.ColorSaturation,
			v => _ = v.ConeAngle,
			v => _ = v.ConeDirection,
			v => _ = v.IntenseBeamAngle,
			v => _ = v.MaxIlluminationDistance,
			v => v.MoveBy(Vect.One),
			v => _ = v.Position,
			v => v.ScaleBrightnessBy(1f),
			v => v.Brightness = 1f,
			v => v.Color = ColorVect.WhiteOpaque,
			v => v.ColorHue = 1f,
			v => v.ColorLightness = 1f,
			v => v.ColorSaturation = 1f,
			v => _ = v.ConeAngle = 1f,
			v => _ = v.ConeDirection = Direction.Forward,
			v => _ = v.IntenseBeamAngle = 1f,
			v => v.MaxIlluminationDistance = 1f,
		};
		AssertUseAfterDisposalThrowsException(lightBuilder.CreateSpotLight(), objectIsAlreadyDisposed: false, spotLightActions);
		var sceneBuilder = factory.SceneBuilder;
		var scene = sceneBuilder.CreateScene();
		var sceneActions = new Action<Scene>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => v.Add(modelInstance),
			v => v.Remove(modelInstance)
		};
		AssertUseAfterDisposalThrowsException(sceneBuilder.CreateScene(), objectIsAlreadyDisposed: false, sceneActions);
		var cubemap = factory.AssetLoader.LoadBackdropTexture(CommonTestAssets.FindAsset(KnownTestAsset.CloudsHdr), BackdropQuality);
		var cubemapActions = new Action<BackdropTexture>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.SkyboxTextureHandle,
			v => _ = v.IndirectLightingTextureHandle,
		};
		AssertUseAfterDisposalThrowsException(factory.AssetLoader.LoadBackdropTexture(CommonTestAssets.FindAsset(KnownTestAsset.CloudsHdr), BackdropQuality), objectIsAlreadyDisposed: false, cubemapActions);
		var rendererBuilder = factory.RendererBuilder;
		var renderer = rendererBuilder.CreateRenderer(scene, camera, window);
		var rendererActions = new Action<Renderer>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => v.Render()
		};
		AssertUseAfterDisposalThrowsException(rendererBuilder.CreateRenderer(scene, camera, window), objectIsAlreadyDisposed: false, rendererActions);
		var renderBuffer = rendererBuilder.CreateRenderOutputBuffer();
		var renderBufferActions = new Action<RenderOutputBuffer>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => v.ReadNextFrame((_, _) => { }),
			v => v.StartReadingFrames((_, _) => { }),
			v => v.StopReadingFrames(true),
			v => _ = v.TextureDimensions
		};
		AssertUseAfterDisposalThrowsException(rendererBuilder.CreateRenderOutputBuffer(), objectIsAlreadyDisposed: false, renderBufferActions);
		if (rendererBuilder.TryCreateExportableRenderSurface() is { } exportableSurface) {
			var exportableSurfaceActions = new Action<ExportableRenderSurface>[] {
				v => _ = v.Handle,
				v => _ = v.GetNameAsNewStringObject(),
				v => _ = v.GetNameLength(),
				v => v.CopyName(_nameDestinationBuffer),
				v => _ = v.Dimensions,
				v => v.Dimensions = (100, 100),
				v => _ = v.Capabilities,
				v => _ = v.ImageCount,
				v => _ = v.CurrentImageSet,
				v => v.CopyDeviceUuid(new byte[ExportableRenderSurfaceCapabilities.DeviceUuidLengthBytes]),
				v => v.CopyDriverUuid(new byte[ExportableRenderSurfaceCapabilities.DriverUuidLengthBytes]),
				v => v.TryCopyDeviceLuid(new byte[ExportableRenderSurfaceCapabilities.DeviceLuidLengthBytes]),
				v => v.CloseExportedHandle(default),
				v => v.ExtractImage(0, 0),
				v => v.TryTakeLatestPresentedImage(0, out _, out _, out _),
				v => v.ReturnImage(0, 0, false)
			};
			AssertUseAfterDisposalThrowsException(exportableSurface, objectIsAlreadyDisposed: false, exportableSurfaceActions);
		}
		if (rendererBuilder.TryCreateImportableRenderSurface((64, 64)) is { } importableSurface) {
			var importableSurfaceActions = new Action<ImportableRenderSurface>[] {
				v => _ = v.Handle,
				v => _ = v.GetNameAsNewStringObject(),
				v => _ = v.GetNameLength(),
				v => v.CopyName(_nameDestinationBuffer),
				v => _ = v.Dimensions,
				v => _ = v.Capabilities,
				v => _ = v.ImageCount,
				v => _ = v.ImagesStoreRowsTopToBottom,
				v => _ = v.CreateDynamicTexture(),
				v => v.CopyDeviceUuid(new byte[ImportableRenderSurfaceCapabilities.DeviceUuidLengthBytes]),
				v => v.CopyDriverUuid(new byte[ImportableRenderSurfaceCapabilities.DriverUuidLengthBytes]),
				v => v.TryCopyDeviceLuid(new byte[ImportableRenderSurfaceCapabilities.DeviceLuidLengthBytes]),
				v => v.CloseExportedHandle(default),
				v => v.ExtractImage(0),
				v => v.TryAcquireNextImage(out _, out bool _),
				v => v.TryAcquireNextImage(out _, out ulong _, out _),
				v => v.PresentImage(0, false)
			};
			AssertUseAfterDisposalThrowsException(importableSurface, objectIsAlreadyDisposed: false, importableSurfaceActions);
		}
		var compositor = rendererBuilder.CreateCompositor(window);
		var compositorActions = new Action<RendererCompositor>[] {
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.AddedRenderers,
			v => v.Add(renderer, RenderCompositionType.Standard),
			v => v.SetEnabledState(renderer, true),
			v => v.RenderAll(),
			v => v.WaitForGpu()
		};
		AssertUseAfterDisposalThrowsException(rendererBuilder.CreateCompositor(window), objectIsAlreadyDisposed: false, compositorActions);



		// === Factory disposed here ===
		AssertUseAfterDisposalThrowsException(
			factory, objectIsAlreadyDisposed: false,
			v => _ = v.ApplicationLoopBuilder,
			v => _ = v.AssetLoader,
			v => _ = v.CameraBuilder,
			v => _ = v.DisplayDiscoverer,
			v => _ = v.ObjectBuilder,
			v => _ = v.RendererBuilder,
			v => _ = v.SceneBuilder,
			v => _ = v.WindowBuilder,
			v => _ = v.ResourceAllocator.CreateResourceGroup(true),
			v => _ = v.ResourceAllocator.CreateResourceGroup(true, "test"),
			v => _ = v.ResourceAllocator.CreateResourceGroup(true, "test", 3),
			v => _ = v.ResourceAllocator.CreateResourceGroup(true, 3)
		);

		// === Now check everything we created above has been auto-disposed
		AssertUseAfterDisposalThrowsException(window, objectIsAlreadyDisposed: true, windowActions);
		AssertUseAfterDisposalThrowsException(loop, objectIsAlreadyDisposed: true, loopActions);
		AssertUseAfterDisposalThrowsException(camera, objectIsAlreadyDisposed: true, cameraActions);
		AssertUseAfterDisposalThrowsException(mesh, objectIsAlreadyDisposed: true, meshActions);
		AssertUseAfterDisposalThrowsException(texture, objectIsAlreadyDisposed: true, textureActions);
		AssertUseAfterDisposalThrowsException(material, objectIsAlreadyDisposed: true, materialActions);
		AssertUseAfterDisposalThrowsException(model, objectIsAlreadyDisposed: true, modelActions);
		AssertUseAfterDisposalThrowsException(font, objectIsAlreadyDisposed: true, fontActions);
		AssertUseAfterDisposalThrowsException(modelInstance, objectIsAlreadyDisposed: true, modelInstanceActions);
		AssertUseAfterDisposalThrowsException(pointLight, objectIsAlreadyDisposed: true, pointLightActions);
		AssertUseAfterDisposalThrowsException(spotLight, objectIsAlreadyDisposed: true, spotLightActions);
		AssertUseAfterDisposalThrowsException(scene, objectIsAlreadyDisposed: true, sceneActions);
		AssertUseAfterDisposalThrowsException(cubemap, objectIsAlreadyDisposed: true, cubemapActions);
		AssertUseAfterDisposalThrowsException(renderer, objectIsAlreadyDisposed: true, rendererActions);
		AssertUseAfterDisposalThrowsException(renderBuffer, objectIsAlreadyDisposed: true, renderBufferActions);
		AssertUseAfterDisposalThrowsException(compositor, objectIsAlreadyDisposed: true, compositorActions);

		AssertUseAfterDisposalThrowsException(
			displayDiscoverer, objectIsAlreadyDisposed: true,
			v => _ = v.All,
			v => _ = v.Primary,
			v => _ = v.HighestResolution,
			v => _ = v.HighestRefreshRate,
			v => _ = v.AtLeastOneDisplayConnected
		);
		AssertUseAfterDisposalThrowsException(
			recommendedDisplay, objectIsAlreadyDisposed: true,
			v => _ = v.Handle,
			v => _ = v.GetNameAsNewStringObject(),
			v => _ = v.GetNameLength(),
			v => v.CopyName(_nameDestinationBuffer),
			v => _ = v.CurrentResolution,
			v => _ = v.GlobalPositionOffset,
			v => _ = v.HighestSupportedRefreshRateMode,
			v => _ = v.HighestSupportedResolutionMode,
			v => _ = v.IsPrimary,
			v => _ = v.SupportedDisplayModes,
			v => _ = v.TranslateDisplayLocalWindowPositionToGlobal(XYPair<int>.Zero),
			v => _ = v.TranslateGlobalWindowPositionToDisplayLocal(XYPair<int>.Zero)
		);
		AssertUseAfterDisposalThrowsException(
			windowBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateWindow(new WindowCreationConfig { Display = default })
		);
		AssertUseAfterDisposalThrowsException(
			loopBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateLoop()
		);
		AssertUseAfterDisposalThrowsException(
			cameraBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateCamera()
		);
		AssertUseAfterDisposalThrowsException(
			assetLoader, objectIsAlreadyDisposed: true,
			v => _ = v.MeshBuilder,
			v => _ = v.MaterialBuilder,
			v => _ = v.TextureBuilder,
			v => _ = v.LoadTexture("", TextureDataType.ColorSrgb),
			v => _ = v.LoadMesh(""),
			v => _ = v.LoadFont()
		);
		AssertUseAfterDisposalThrowsException(
			meshBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateCuboid(new Cuboid(1f))
		);
		AssertUseAfterDisposalThrowsException(
			textureBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateColorMap(TexturePattern.PlainFill<ColorVect>(StandardColor.RealWorldBrick), includeAlpha: false)
		);
		AssertUseAfterDisposalThrowsException(
			materialBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateTestMaterial()
		);
		AssertUseAfterDisposalThrowsException(
			objectBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateModelInstance(mesh, material),
			v => _ = v.CreateModelInstance(default(Mesh), default(Material))
		);
		AssertUseAfterDisposalThrowsException(
			sceneBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateScene()
		);
		AssertUseAfterDisposalThrowsException(
			rendererBuilder, objectIsAlreadyDisposed: true,
			v => _ = v.CreateRenderer(scene, camera, window),
			v => _ = v.CreateRenderer(default, default, default(Window)),
			v => _ = v.CreateCompositor(window)
		);
	}

	void AssertUseAfterDisposalThrowsException<T>(T disposable, bool objectIsAlreadyDisposed, params Action<T>[] usageActions) {
		if (!objectIsAlreadyDisposed) {
			for (var i = 0; i < usageActions.Length; i++) {
				try {
					Assert.DoesNotThrow(() => usageActions[i](disposable));
				}
				catch {
					Console.WriteLine($"Exception thrown before disposal for {disposable}. Action index: {i}");
					throw;
				}
			}

			(disposable as IDisposable)?.Dispose();
		}
		
		if (disposable is IDisposable d) Assert.DoesNotThrow(d.Dispose);

		try {
#pragma warning disable CS8602 // Dereference of a possibly null reference -- seems like a compiler error?
			Assert.DoesNotThrow(() => _ = disposable.ToString());
			// ReSharper disable once EqualExpressionComparison
			Assert.IsTrue(disposable.Equals(disposable));
#pragma warning restore CS8602
		}
		catch {
			Console.WriteLine($"Unexpected exception when invoking ToString() or Equals() for disposed object of type {typeof(T).Name}.");
			throw;
		}

		for (var i = 0; i < usageActions.Length; i++) {
			try {
				Assert.Catch<ObjectDisposedException>(() => usageActions[i](disposable));
			}
			catch {
				Console.WriteLine($"Exception not thrown after disposal for {disposable}. Action index: {i}");
				throw;
			}
		}
	}
} 