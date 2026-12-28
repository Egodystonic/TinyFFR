// Created on 2024-01-22 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System.Diagnostics;
using System.Numerics;
using Egodystonic.TinyFFR.Assets.Local;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.World;
using Egodystonic.TinyFFR.Testing;

namespace Egodystonic.TinyFFR;

[TestFixture, Explicit]
class LocalCameraControllerTest {
	[Test]
	public async Task Execute() {
		using var factory = new LocalTinyFfrFactory();
		var display = factory.DisplayDiscoverer.Primary!.Value;
		using var window = factory.WindowBuilder.CreateWindow(display, title: "press space | Space to change scenario, num keys to change params");
		window.LockCursor = true;
		using var camera = factory.CameraBuilder.CreateCamera();
		using var mesh = factory.AssetLoader.MeshBuilder.CreateSphere(Sphere.OneMeterCubedVolumeSphere);
		using var mat = factory.AssetLoader.MaterialBuilder.CreateTestMaterial();
		using var scene = factory.SceneBuilder.CreateScene(BuiltInSceneBackdrop.Clouds);
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, window);
		
		var scenarios = new CameraControllerScenario[] {
			new InspectorScenario(factory, camera, mesh, mat, scene),
			new ProgrammedScenario(factory, camera, mesh, mat, scene),
			new FollowScenario(factory, camera, mesh, mat, scene),
			new FirstPersonScenario(factory, camera, mesh, mat, scene),
			new OrbitalScenario(factory, camera, mesh, mat, scene),
			new FreeFlyingScenario(factory, camera, mesh, mat, scene),
			new PtzScenario(factory, camera, mesh, mat, scene),
		};
		var scenarioIndex = -1;

		await factory.ApplicationLoopBuilder.RunTestLoopAsync((frameTime, loop) => {
			var dt = frameTime.AsDeltaTime();
			
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.Space)) {
				scenarioIndex++;
				if (scenarioIndex != 0) {
					scenarios[scenarioIndex - 1].Stop();
				}
				if (scenarioIndex == scenarios.Length) scenarioIndex = 0;
				scenarios[scenarioIndex].Start();
			}
			
			if (scenarioIndex >= 0) {
				scenarios[scenarioIndex].Iterate(dt, loop.Input);
				window.SetTitle(scenarios[scenarioIndex].GetType().Name + " | " + scenarios[scenarioIndex].GetWindowTitleString());				
			}
			
			renderer.Render();

			return !loop.Input.UserQuitRequested && !loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.Escape);
		});
		
		if (scenarioIndex >= 0) scenarios[scenarioIndex].Stop();
	}
	
	sealed class FollowScenario : CameraControllerScenario {
		FollowCameraController _controller = null!;
		ModelInstanceGroup _instances;
		ModelInstance _targetInstance;
		Location _nextTargetLoc;
		float _nextTargetSpeed;
		
		public FollowScenario(ILocalTinyFfrFactory factory, Camera camera, Mesh testMesh, Material testMat, Scene scene) : base(factory, camera, testMesh, testMat, scene) { }

		public override void Start() {
			Smoothing = SmoothingStrength.VeryMild;
			UseAlternativeControlScheme = false;
			_instances = AddTestModelsToScene(100);
			_targetInstance = AddTestModelToScene();			
			_controller = Camera.CreateController<FollowCameraController>();
			_controller.SetGlobalSmoothing(SmoothingStrength.VeryMild);
			
			foreach (var i in _instances) i.SetPosition(Location.Random(new Sphere(10f)));
			_nextTargetLoc = Location.Origin;
			_targetInstance.SetPosition(Location.Origin);
		}
		public override void Stop() {
			_controller.Dispose();
			RemoveAndDispose(_targetInstance);
			RemoveAndDispose(_instances);
		}
		public override string GetWindowTitleString() {
			return
				$"D/H/L {_controller.FollowDistance:N2}/{_controller.FollowHeight:N2}/{_controller.FollowLateralOffset:N2} " +
				$"[0] Smoothing {Smoothing} " +
				$"[A] {(UseAlternativeControlScheme ? "Alt" : "Std")} Ctrl";
		}

		public override void Iterate(float dt, ILatestInputRetriever input) {
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow0)) {
				CycleSmoothing();
				_controller.SetGlobalSmoothing(Smoothing);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.A)) {
				UseAlternativeControlScheme = !UseAlternativeControlScheme;
			}
			
			if (_targetInstance.Position.DistanceFrom(_nextTargetLoc) < 0.1f) {
				_nextTargetLoc = Location.Random(new Cuboid(20f, 2f, 20f));
				_nextTargetSpeed = _targetInstance.Position.DistanceFrom(_nextTargetLoc) * 0.33f;
			}
			var vectToTarget = _targetInstance.Position >> _nextTargetLoc;
			_targetInstance.MoveBy(vectToTarget.WithLength(_nextTargetSpeed * dt));
			_controller.TargetForward = vectToTarget.Direction;
			_controller.TargetUp = Direction.Up.OrthogonalizedAgainst(_controller.TargetForward) ?? _controller.TargetForward.AnyOrthogonal();
			_controller.Target = _targetInstance.Position;

			if (UseAlternativeControlScheme) {
				_controller.AdjustFollowDistanceViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowDown, false);
				_controller.AdjustFollowDistanceViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowUp, true);
				_controller.AdjustFollowHeightViaMouseWheel(input.KeyboardAndMouse);
				_controller.AdjustFollowLateralOffsetViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowLeft, true);
				_controller.AdjustFollowLateralOffsetViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowRight, false);
				
				_controller.AdjustFollowDistanceViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.A, false);
				_controller.AdjustFollowDistanceViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.B, true);
				_controller.AdjustFollowHeightViaControllerStick(input.GameControllersCombined, dt);
				_controller.AdjustFollowLateralOffsetViaControllerTriggers(input.GameControllersCombined, dt);
			}
			else {
				_controller.AdjustAllViaDefaultControls(input.KeyboardAndMouse, dt);
				_controller.AdjustAllViaDefaultControls(input.GameControllersCombined, dt);
			}
			
			_controller.Progress(dt);
		}
	}
	
	sealed class FirstPersonScenario : CameraControllerScenario {
		FirstPersonCameraController _controller = null!;
		ModelInstanceGroup _instances;
		
		public FirstPersonScenario(ILocalTinyFfrFactory factory, Camera camera, Mesh testMesh, Material testMat, Scene scene) : base(factory, camera, testMesh, testMat, scene) { }

		public override void Start() {
			const int NumInstancesPerPlane = 100;
			Smoothing = SmoothingStrength.VeryMild;
			UseAlternativeControlScheme = false;
			_instances = AddTestModelsToScene(NumInstancesPerPlane * 2);
			_controller = Camera.CreateController<FirstPersonCameraController>();
			_controller.SetGlobalSmoothing(SmoothingStrength.VeryMild);
			
			for (var i = 0; i < NumInstancesPerPlane; ++i) {
				_instances[i].SetPosition(Location.Random(new PositionedCuboid(7f, 2f, 7f, (0f, 1.5f, 0f))));
				_instances[i + NumInstancesPerPlane].SetPosition(Location.Random(new PositionedCuboid(7f, 2f, 7f, (0f, -1.5f, 0f))));
			}
		}
		public override void Stop() {
			_controller.Dispose();
			RemoveAndDispose(_instances);
		}
		public override string GetWindowTitleString() {
			return
				$"[0] Smoothing {Smoothing} " +
				$"[A] {(UseAlternativeControlScheme ? "Alt" : "Std")} Ctrl";
		}

		public override void Iterate(float dt, ILatestInputRetriever input) {
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow0)) {
				CycleSmoothing();
				_controller.SetGlobalSmoothing(Smoothing);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.A)) {
				UseAlternativeControlScheme = !UseAlternativeControlScheme;
			}

			if (UseAlternativeControlScheme) {
				_controller.AdjustPitchViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowDown, false);
				_controller.AdjustPitchViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowUp, true);
				_controller.AdjustYawViaMouseWheel(input.KeyboardAndMouse);
				_controller.AdjustPositionViaMouseCursor(input.KeyboardAndMouse, axis: Axis2D.X);
				_controller.AdjustPositionViaMouseCursor(input.KeyboardAndMouse, axis: Axis2D.Y);
				
				_controller.AdjustPitchViaControllerTriggers(input.GameControllersCombined, dt);
				_controller.AdjustYawViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.A, false);
				_controller.AdjustYawViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.B, true);
				_controller.AdjustPositionViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.DirectionalPadUp, Orientation2D.Up);
				_controller.AdjustPositionViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.DirectionalPadDown, Orientation2D.Down);
				_controller.AdjustPositionViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.DirectionalPadLeft, Orientation2D.Left);
				_controller.AdjustPositionViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.DirectionalPadRight, Orientation2D.Right);
			}
			else {
				_controller.AdjustAllViaDefaultControls(input.KeyboardAndMouse, dt);
				_controller.AdjustAllViaDefaultControls(input.GameControllersCombined, dt);
			}
			
			_controller.Progress(dt);
		}
	}
	
	sealed class FreeFlyingScenario : CameraControllerScenario {
		FreeFlyingCameraController _controller = null!;
		ModelInstanceGroup _instances;
		
		public FreeFlyingScenario(ILocalTinyFfrFactory factory, Camera camera, Mesh testMesh, Material testMat, Scene scene) : base(factory, camera, testMesh, testMat, scene) { }

		public override void Start() {
			Smoothing = SmoothingStrength.VeryMild;
			UseAlternativeControlScheme = false;
			_instances = AddTestModelsToScene(100);
			_controller = Camera.CreateController<FreeFlyingCameraController>();
			_controller.SetGlobalSmoothing(SmoothingStrength.VeryMild);
			
			foreach (var i in _instances) i.SetPosition(Location.Random(new Sphere(10f)));
		}
		public override void Stop() {
			_controller.Dispose();
			RemoveAndDispose(_instances);
		}
		public override string GetWindowTitleString() {
			return
				$"[1] Allow Flip {(_controller.AllowUpsideDownFlip ? "<yes>" : "<no>")} " +
				$"[0] Smoothing {Smoothing} " +
				$"[A] {(UseAlternativeControlScheme ? "Alt" : "Std")} Ctrl";
		}

		public override void Iterate(float dt, ILatestInputRetriever input) {
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow1)) {
				_controller.AllowUpsideDownFlip = !_controller.AllowUpsideDownFlip;
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow0)) {
				CycleSmoothing();
				_controller.SetGlobalSmoothing(Smoothing);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.A)) {
				UseAlternativeControlScheme = !UseAlternativeControlScheme;
			}

			if (UseAlternativeControlScheme) {
				_controller.AdjustPitchViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowDown, false);
				_controller.AdjustPitchViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowUp, true);
				_controller.AdjustYawViaMouseWheel(input.KeyboardAndMouse);
				_controller.AdjustPositionViaMouseCursor(input.KeyboardAndMouse, Orientation.Right, axis: Axis2D.X);
				_controller.AdjustPositionViaMouseCursor(input.KeyboardAndMouse, Orientation.Forward, axis: Axis2D.Y);
				
				_controller.AdjustPitchViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.X, false);
				_controller.AdjustPitchViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.Y, true);
				_controller.AdjustYawViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.A, false);
				_controller.AdjustYawViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.B, true);
				_controller.AdjustPositionViaControllerTriggers(input.GameControllersCombined, dt, Orientation.Backward);
			}
			else {
				_controller.AdjustAllViaDefaultControls(input.KeyboardAndMouse, dt);
				_controller.AdjustAllViaDefaultControls(input.GameControllersCombined, dt);
			}
			
			_controller.Progress(dt);
		}
	}
	
	sealed class PtzScenario : CameraControllerScenario {
		PanTiltZoomCameraController _controller = null!;
		ModelInstance _modelInstance;
		Angle _startFov;
		
		public PtzScenario(ILocalTinyFfrFactory factory, Camera camera, Mesh testMesh, Material testMat, Scene scene) : base(factory, camera, testMesh, testMat, scene) { }

		public override void Start() {
			_startFov = Camera.VerticalFieldOfView;
			Smoothing = SmoothingStrength.VeryMild;
			UseAlternativeControlScheme = false;
			_modelInstance = AddTestModelToScene();
			_controller = Camera.CreateController<PanTiltZoomCameraController>();
			_controller.Position = (0f, 1f, -2f);
			_controller.ZeroPanTiltDirection = _controller.Position.DirectionTo(Location.Origin);
			_controller.UpDirection = Direction.Up;
			_modelInstance.SetPosition(Location.Origin);
		}
		public override void Stop() {
			_controller.Dispose();
			RemoveAndDispose(_modelInstance);
			Camera.VerticalFieldOfView = _startFov;
		}
		public override string GetWindowTitleString() {
			return 
				$"[1] Pan {_controller.Pan:N0} (range {_controller.PanRange?.ToString("N0", null) ?? "<none>"}) " +
				$"[2] Tilt {_controller.Tilt:N2} (max up {_controller.MaxTiltUp.ToString("N2", null)} max down {_controller.MaxTiltDown.ToString("N2", null)}) " +
				$"[3] Zoom {PercentageUtils.ConvertFractionToPercentageString(_controller.Zoom, "N2")} (max in {_controller.MaxZoomInFov.ToString("N0", null)} max out {_controller.MaxZoomOutFov.ToString("N0", null)} " +
				$"[0] Smoothing {Smoothing} " +
				$"[A] {(UseAlternativeControlScheme ? "Alt" : "Std")} Ctrl";
		}

		public override void Iterate(float dt, ILatestInputRetriever input) {
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow1)) {
				_controller.PanRange = CycleValue(_controller.PanRange, PanTiltZoomCameraController.PanRangeDefault, 90f, 20f, null);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow2)) {
				_controller.MaxTiltDown = CycleValue<Angle>(_controller.MaxTiltDown, PanTiltZoomCameraController.MaxTiltDownDefault, PanTiltZoomCameraController.MaxTiltDownDefault * 0.5f, PanTiltZoomCameraController.MaxTiltDownDefault * 2f)!.Value;
				_controller.MaxTiltUp = CycleValue<Angle>(_controller.MaxTiltUp, PanTiltZoomCameraController.MaxTiltUpDefault, PanTiltZoomCameraController.MaxTiltUpDefault * 0.5f, PanTiltZoomCameraController.MaxTiltUpDefault * 2f)!.Value;
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow3)) {
				_controller.MaxZoomInFov = CycleValue<Angle>(_controller.MaxZoomInFov, PanTiltZoomCameraController.MaxZoomInFovDefault, PanTiltZoomCameraController.MaxZoomInFovDefault * 0.5f, PanTiltZoomCameraController.MaxZoomInFovDefault * 1.3f)!.Value;
				_controller.MaxZoomOutFov = CycleValue<Angle>(_controller.MaxZoomOutFov, PanTiltZoomCameraController.MaxZoomOutFovDefault, PanTiltZoomCameraController.MaxZoomOutFovDefault * 0.5f, PanTiltZoomCameraController.MaxZoomOutFovDefault * 1.3f)!.Value;
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow0)) {
				CycleSmoothing();
				_controller.SetGlobalSmoothing(Smoothing);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.A)) {
				UseAlternativeControlScheme = !UseAlternativeControlScheme;
			}
			
			if (UseAlternativeControlScheme) {
				_controller.AdjustTiltViaMouseWheel(input.KeyboardAndMouse);
				_controller.AdjustPanViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowLeft, false);
				_controller.AdjustPanViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowRight, true);
				_controller.AdjustZoomViaMouseCursor(input.KeyboardAndMouse);
				
				_controller.AdjustPanViaControllerTriggers(input.GameControllersCombined, dt);
				_controller.AdjustTiltViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.A, false);
				_controller.AdjustTiltViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.B, true);
				_controller.AdjustZoomViaControllerStick(input.GameControllersCombined, dt);
			}
			else {
				_controller.AdjustAllViaDefaultControls(input.KeyboardAndMouse, dt);
				_controller.AdjustAllViaDefaultControls(input.GameControllersCombined, dt);
			}
			
			_controller.Progress(dt);
		}
	}
	
	sealed class OrbitalScenario : CameraControllerScenario {
		OrbitalCameraController _controller = null!;
		ModelInstance[] _staticInstances = null!;
		ModelInstance _targetInstance;
		
		public OrbitalScenario(ILocalTinyFfrFactory factory, Camera camera, Mesh testMesh, Material testMat, Scene scene) : base(factory, camera, testMesh, testMat, scene) { }

		public override void Start() {
			Smoothing = SmoothingStrength.VeryMild;
			UseAlternativeControlScheme = false;
			_staticInstances = Enumerable.Range(0, 4).Select(_ => AddTestModelToScene()).ToArray();
			_targetInstance = AddTestModelToScene();
			_controller = Camera.CreateController<OrbitalCameraController>();
			
			_staticInstances[0].SetPosition(new Location(-0.5f, 0f, 0f));
			_staticInstances[1].SetPosition(new Location(0.5f, 0f, 0f));
			_staticInstances[2].SetPosition(new Location(0, 0f, -0.5f));
			_staticInstances[3].SetPosition(new Location(0, 0f, 0.5f));
			_targetInstance.SetPosition(Location.Origin + Direction.Forward * 1f);
		}
		public override void Stop() {
			_controller.Dispose();
			foreach (var si in _staticInstances) RemoveAndDispose(si);
			RemoveAndDispose(_targetInstance);
		}
		public override string GetWindowTitleString() {
			return 
				$"[1] Angle {_controller.Angle:N0} (range {_controller.AngleRange?.ToString("N0", null) ?? "<none>"}) " +
				$"[2] Height {_controller.Height:N2} (min {_controller.MinHeight?.ToString("N2") ?? "<none>"} max {_controller.MaxHeight?.ToString("N2") ?? "<none>"}) " +
				$"[3] Distance {_controller.Distance:N2} (min {_controller.MinDistance?.ToString("N2") ?? "<none>"} max {_controller.MaxDistance?.ToString("N2") ?? "<none>"}) " +
				$"[0] Smoothing {Smoothing} " +
				$"[A] {(UseAlternativeControlScheme ? "Alt" : "Std")} Ctrl";
		}

		public override void Iterate(float dt, ILatestInputRetriever input) {
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow1)) {
				_controller.AngleRange = CycleValue(_controller.AngleRange, null, 180f, 90f, 20f);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow2)) {
				_controller.MinHeight = CycleValue<Real>(_controller.MinHeight, OrbitalCameraController.MinHeightDefault, OrbitalCameraController.MinHeightDefault * 2f, OrbitalCameraController.MinHeightDefault * 0.2f, null);
				_controller.MaxHeight = CycleValue<Real>(_controller.MaxHeight, OrbitalCameraController.MaxHeightDefault, OrbitalCameraController.MaxHeightDefault * 2f, OrbitalCameraController.MaxHeightDefault * 0.2f, null);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow3)) {
				_controller.MinDistance = CycleValue<Real>(_controller.MinDistance, OrbitalCameraController.MinDistanceDefault, OrbitalCameraController.MinDistanceDefault * 2f, OrbitalCameraController.MinDistanceDefault * 0.2f, null);
				_controller.MaxDistance = CycleValue<Real>(_controller.MaxDistance, OrbitalCameraController.MaxDistanceDefault, OrbitalCameraController.MaxDistanceDefault * 2f, OrbitalCameraController.MaxDistanceDefault * 0.2f, null);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow0)) {
				CycleSmoothing();
				_controller.SetGlobalSmoothing(Smoothing);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.A)) {
				UseAlternativeControlScheme = !UseAlternativeControlScheme;
			}
			
			_targetInstance.RotateBy(90f % Direction.Up * dt, Location.Origin);

			if (UseAlternativeControlScheme) {
				_controller.AdjustDistanceViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowDown, false);
				_controller.AdjustDistanceViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowUp, true);
				_controller.AdjustHeightViaMouseWheel(input.KeyboardAndMouse);
				_controller.AdjustAngleViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowLeft, true);
				_controller.AdjustAngleViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowRight, false);
				
				_controller.AdjustDistanceViaControllerStick(input.GameControllersCombined, dt);
				_controller.AdjustHeightViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.DirectionalPadUp, false);
				_controller.AdjustHeightViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.DirectionalPadDown, true);
				_controller.AdjustAngleViaControllerTriggers(input.GameControllersCombined, dt);
			}
			else {
				_controller.AdjustAllViaDefaultControls(input.KeyboardAndMouse, dt);
				_controller.AdjustAllViaDefaultControls(input.GameControllersCombined, dt);
			}
			
			_controller.Target = _targetInstance.Position;
			_controller.Progress(dt);
		}
	}
	
	sealed class InspectorScenario : CameraControllerScenario {
		InspectorCameraController _controller = null!;
		ModelInstance[] _staticInstances = null!;
		ModelInstance _targetInstance;
		
		public InspectorScenario(ILocalTinyFfrFactory factory, Camera camera, Mesh testMesh, Material testMat, Scene scene) : base(factory, camera, testMesh, testMat, scene) { }

		public override void Start() {
			Smoothing = SmoothingStrength.VeryMild;
			UseAlternativeControlScheme = false;
			_staticInstances = Enumerable.Range(0, 4).Select(_ => AddTestModelToScene()).ToArray();
			_targetInstance = AddTestModelToScene();
			_controller = Camera.CreateController<InspectorCameraController>();
			
			_staticInstances[0].SetPosition(new Location(-0.5f, 0f, 0f));
			_staticInstances[1].SetPosition(new Location(0.5f, 0f, 0f));
			_staticInstances[2].SetPosition(new Location(0, 0f, -0.5f));
			_staticInstances[3].SetPosition(new Location(0, 0f, 0.5f));
			_targetInstance.SetPosition(Location.Origin + Direction.Forward * 1f);
		}
		public override void Stop() {
			_controller.Dispose();
			foreach (var si in _staticInstances) RemoveAndDispose(si);
			RemoveAndDispose(_targetInstance);
		}
		public override string GetWindowTitleString() {
			return 
				$"[1] Allow Flip ({(_controller.AllowUpsideDownFlip ? "<yes>" : "<no>")}) " +
				$"[2] Distance {_controller.Distance:N2} (min {_controller.MinDistance?.ToString("N2") ?? "<none>"} max {_controller.MaxDistance?.ToString("N2") ?? "<none>"}) " +
				$"[0] Smoothing {Smoothing} " +
				$"[A] {(UseAlternativeControlScheme ? "Alt" : "Std")} Ctrl";
		}

		public override void Iterate(float dt, ILatestInputRetriever input) {
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow1)) {
				_controller.AllowUpsideDownFlip = !_controller.AllowUpsideDownFlip;
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow2)) {
				_controller.MinDistance = CycleValue<Real>(_controller.MinDistance, InspectorCameraController.MinDistanceDefault, InspectorCameraController.MinDistanceDefault * 2f, InspectorCameraController.MinDistanceDefault * 0.2f, null);
				_controller.MaxDistance = CycleValue<Real>(_controller.MaxDistance, InspectorCameraController.MaxDistanceDefault, InspectorCameraController.MaxDistanceDefault * 2f, InspectorCameraController.MaxDistanceDefault * 0.2f, null);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow0)) {
				CycleSmoothing();
				_controller.SetGlobalSmoothing(Smoothing);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.A)) {
				UseAlternativeControlScheme = !UseAlternativeControlScheme;
			}
			
			_targetInstance.RotateBy(90f % Direction.Up * dt, Location.Origin);

			if (UseAlternativeControlScheme) {
				_controller.AdjustDistanceViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowDown, false);
				_controller.AdjustDistanceViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowUp, true);
				_controller.AdjustPitchViaMouseWheel(input.KeyboardAndMouse);
				_controller.AdjustYawViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowLeft, true);
				_controller.AdjustYawViaKeyPress(input.KeyboardAndMouse, dt, KeyboardOrMouseKey.ArrowRight, false);
				
				_controller.AdjustDistanceViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.A, false);
				_controller.AdjustDistanceViaButtonPress(input.GameControllersCombined, dt, GameControllerButton.B, true);
				_controller.AdjustPitchViaControllerStick(input.GameControllersCombined, dt);
				_controller.AdjustYawViaControllerTriggers(input.GameControllersCombined, dt);
			}
			else {
				_controller.AdjustAllViaDefaultControls(input.KeyboardAndMouse, dt);
				_controller.AdjustAllViaDefaultControls(input.GameControllersCombined, dt);
			}
			
			_controller.Target = _targetInstance.Position;
			_controller.Progress(dt);
		}
	}
	
	sealed class ProgrammedScenario : CameraControllerScenario {
		ProgrammedCameraController _controller = null!;
		ModelInstanceGroup _instances;
		float? _originalFocusDistance;
		CameraExposureParams _originalExposure;

		public ProgrammedScenario(ILocalTinyFfrFactory factory, Camera camera, Mesh testMesh, Material testMat, Scene scene) : base(factory, camera, testMesh, testMat, scene) { }

		public override void Start() {
			_instances = AddTestModelsToScene(100);
			_controller = Camera.CreateController<ProgrammedCameraController>();
			_originalFocusDistance = Camera.FocusDistance;
			_originalExposure = Camera.Exposure;

			foreach (var i in _instances) i.SetPosition(Location.Random(new Sphere(10f)));

			_controller.AddPositionKeyframe(new(2f, InterpolationAlgorithm<Location>.Natural(true), new Location(3f, 0f, -3f)));
			_controller.AddPositionKeyframe(new(2f, InterpolationAlgorithm<Location>.Natural(true), new Location(0f, 3f, 3f)));
			_controller.AddPositionKeyframe(new(2f, InterpolationAlgorithm<Location>.Natural(true), new Location(-3f, 0f, 0f)));
			_controller.AddPositionKeyframe(new(2f, InterpolationAlgorithm<Location>.Linear(), new Location(0f, 0f, -3f), Location.Origin));
			_controller.AddPositionKeyframe(new(2f, InterpolationAlgorithm<Location>.Linear(), new Location(3f, 0f, 0f), Location.Origin));
			_controller.AddPositionKeyframe(new(2f, InterpolationAlgorithm<Location>.Linear(), new Location(0f, 0f, 3f), Location.Origin));
			_controller.AddPositionKeyframe(new(2f, InterpolationAlgorithm<Location>.Linear(), new Location(-3f, 0f, 0f), Location.Origin));
			_controller.AddPositionKeyframe(new(3f, InterpolationAlgorithm<Location>.Natural(true), new Location(0f, 4f, -8f), Location.Origin));

			_controller.AddOrientationKeyframe(new(1.5f, InterpolationAlgorithm<Direction>.Natural(false), Direction.Forward, Direction.Up));
			_controller.AddOrientationKeyframe(new(1.5f, InterpolationAlgorithm<Direction>.Natural(false), Direction.Right, Direction.Up));
			_controller.AddOrientationKeyframe(new(1.5f, InterpolationAlgorithm<Direction>.Natural(false), Direction.Backward, Direction.Up));
			_controller.AddOrientationKeyframe(new(1.5f, InterpolationAlgorithm<Direction>.Natural(false), Location.Origin, Direction.Up));
			_controller.AddOrientationKeyframe(new(11f, InterpolationAlgorithm<Direction>.Linear(), Location.Origin, Direction.Up));

			_controller.AddFieldOfViewKeyframe(new(1f, InterpolationAlgorithm<Angle>.Linear(), Angle.FromDegrees(60f)));
			_controller.AddFieldOfViewKeyframe(new(1f, InterpolationAlgorithm<Angle>.Linear(), Angle.FromDegrees(90f)));
			_controller.AddFieldOfViewKeyframe(new(1f, InterpolationAlgorithm<Angle>.Linear(), Angle.FromDegrees(45f)));

			_controller.AddFocusDistanceKeyframe(new(0f, InterpolationAlgorithm<Real>.Linear(), 1f));
			_controller.AddFocusDistanceKeyframe(new(3f, InterpolationAlgorithm<Real>.Natural(), 10f));
			_controller.AddFocusDistanceKeyframe(new(3f, InterpolationAlgorithm<Real>.Natural(), 2f));
			_controller.AddFocusDistanceKeyframe(new(2f, InterpolationAlgorithm<Real>.Linear(), null));

			_controller.AddExposureKeyframe(new(4f, InterpolationAlgorithm<CameraExposureParams>.Natural(), CameraExposurePreset.InsideBrightLighting));
			_controller.AddExposureKeyframe(new(4f, InterpolationAlgorithm<CameraExposureParams>.Natural(), CameraExposurePreset.InsideMoodLighting));
			_controller.AddExposureKeyframe(new(4f, InterpolationAlgorithm<CameraExposureParams>.Natural(), CameraExposurePreset.OutsideOvercast));
			_controller.AddExposureKeyframe(new(4f, InterpolationAlgorithm<CameraExposureParams>.Natural(), CameraExposurePreset.InsideBrightLighting));
		}
		public override void Stop() {
			_controller.Dispose();
			Camera.FocusDistance = _originalFocusDistance;
			Camera.Exposure = _originalExposure;
			RemoveAndDispose(_instances);
		}
		public override string GetWindowTitleString() {
			return
				$"[1] PosWrap {_controller.PositionTrackWrapping?.ToString() ?? "<none>"} " +
				$"[2] OrientWrap {_controller.OrientationTrackWrapping?.ToString() ?? "<none>"} " +
				$"[3] FovWrap {_controller.FieldOfViewTrackWrapping?.ToString() ?? "<none>"} " +
				$"[4] FocusWrap {_controller.FocusDistanceTrackWrapping?.ToString() ?? "<none>"} " +
				$"[5] ExposureWrap {_controller.ExposureTrackWrapping?.ToString() ?? "<none>"} " +
				$"[6] Time {_controller.CurrentTimestampSeconds:N2} " +
				$"Focus {Camera.FocusDistance?.ToString("N2") ?? "<off>"} EV {Camera.Exposure.Ev100:N1}";
		}

		public override void Iterate(float dt, ILatestInputRetriever input) {
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow1)) {
				_controller.PositionTrackWrapping = CycleWrapStyle(_controller.PositionTrackWrapping);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow2)) {
				_controller.OrientationTrackWrapping = CycleWrapStyle(_controller.OrientationTrackWrapping);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow3)) {
				_controller.FieldOfViewTrackWrapping = CycleWrapStyle(_controller.FieldOfViewTrackWrapping);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow4)) {
				_controller.FocusDistanceTrackWrapping = CycleWrapStyle(_controller.FocusDistanceTrackWrapping);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow5)) {
				_controller.ExposureTrackWrapping = CycleWrapStyle(_controller.ExposureTrackWrapping);
			}
			if (input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow6)) {
				_controller.CurrentTimestampSeconds = 0f;
			}

			_controller.Progress(dt);
		}

		static AnimationWrapStyle? CycleWrapStyle(AnimationWrapStyle? current) {
			if (current == null) return AnimationWrapStyle.Once;
			var next = (AnimationWrapStyle) ((int) current.Value + 1);
			return Enum.IsDefined(next) ? next : null;
		}
	}

	abstract class CameraControllerScenario {
		protected readonly ILocalTinyFfrFactory Factory;
		protected readonly Camera Camera;
		protected readonly Mesh TestMesh;
		protected readonly Material TestMat;
		protected readonly Scene Scene;
		protected SmoothingStrength Smoothing;
		protected bool UseAlternativeControlScheme;

		protected CameraControllerScenario(ILocalTinyFfrFactory factory, Camera camera, Mesh testMesh, Material testMat, Scene scene) {
			Factory = factory;
			Camera = camera;
			TestMesh = testMesh;
			TestMat = testMat;
			Scene = scene;
		}

		public abstract void Start();
		public abstract void Stop();
		public abstract void Iterate(float dt, ILatestInputRetriever input);
		public abstract string GetWindowTitleString();
		
		protected ModelInstance AddTestModelToScene() {
			var result = Factory.ObjectBuilder.CreateModelInstance(TestMesh, TestMat);
			result.Scaling = Vect.One * 0.3f;
			Scene.Add(result);
			return result;
		}
		protected void RemoveAndDispose(ModelInstance i) {
			Scene.Remove(i);
			i.Dispose();
		}
		
		protected ModelInstanceGroup AddTestModelsToScene(int count) {
			var instances = new ModelInstance[count];
			for (var i = 0; i < count; ++i) {
				instances[i] = Factory.ObjectBuilder.CreateModelInstance(TestMesh, TestMat);
			}
			var result = Factory.ObjectBuilder.GroupModelInstances(instances);
			result.Scaling = Vect.One * 0.3f;
			Scene.Add(result);
			return result;
		}
		protected void RemoveAndDispose(ModelInstanceGroup i) {
			Scene.Remove(i);
			i.Dispose(disposeContainedInstances: true);
		}

		protected T? CycleValue<T>(T? val, params T?[] options) where T : struct, IToleranceEquatable<T> {
			for (var i = 0; i < options.Length; ++i) {
				if ((val == null && options[i] == null) || (val != null && options[i] != null && val.Value.Equals(options[i]!.Value, 0.001f))) {
					return options[(i + 1) % options.Length];
				}
			}
			
			return options[0];
		}
		protected void CycleSmoothing() {
			Smoothing = (SmoothingStrength) ((int) Smoothing + 1);
			if (!Enum.IsDefined(Smoothing)) Smoothing = 0;
		}
	}
}