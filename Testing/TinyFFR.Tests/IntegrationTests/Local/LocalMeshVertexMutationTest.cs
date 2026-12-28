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
class LocalMeshVertexMutationTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }
	
	[Test]
	public async Task Execute() {
		await DoStandardCubeTest();
		await DoMinefieldTest();
	}
	
	public async Task DoStandardCubeTest() {
		using var factory = new LocalTinyFfrFactory();
		var display = factory.DisplayDiscoverer.Primary!.Value;
		using var window = factory.WindowBuilder.CreateWindow(display, title: "Local Mesh Vertex Mutation Test Part 1/2 (Standard Cube)");
		using var camera = factory.CameraBuilder.CreateCamera(Location.Origin);
		using var mesh = factory.AssetLoader.MeshBuilder.CreateCuboid(Cuboid.UnitCube, centreTextureOrigin: false, generationConfig: new(), config: new() { AllowsPerInstanceVertexMutation = true });
		using var mat = factory.AssetLoader.MaterialBuilder.CreateTestMaterial();
		using var scene = factory.SceneBuilder.CreateScene(BuiltInSceneBackdrop.Clouds);
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, window);
		using var instance = factory.ObjectBuilder.CreateModelInstance(mesh, mat);
		
		scene.Add(instance);
		
		using var cameraController = camera.CreateController<InspectorCameraController>();
		cameraController.MaxDistance = 4f;
		cameraController.MinDistance = 2f;
		cameraController.Distance = 4f;
		
		MeshVertex[] vertexBuffer;
		using (var lease = mesh.BorrowDefaultVerticesSpan()) {
			vertexBuffer = lease.Span.ToArray();
		}
		
		for (var i = 0; i < vertexBuffer.Length; ++i) Console.WriteLine(i + " : " + vertexBuffer[i].Location);
	
		await factory.ApplicationLoopBuilder.RunTestLoopAsync((frameTime, loop) => {
			var dt = frameTime.AsDeltaTime();
			
			const float MutationSpeed = 0.2f;
			using (var leaseA = instance.BorrowVerticesSpan(true))
			using (var leaseB = instance.BorrowVerticesSpan(true, new Range(15, 18))) {
				leaseA.Span[0] = leaseA.Span[0] with { Location = leaseA.Span[0].Location.AsVect().WithLengthIncreasedBy(dt * MutationSpeed).AsLocation() };
				
				leaseB.Span[0] = leaseB.Span[0] with { Location = leaseB.Span[0].Location.AsVect().WithLengthIncreasedBy(dt * MutationSpeed).AsLocation() };
				leaseB.Span[2] = leaseB.Span[2] with { Location = leaseB.Span[2].Location.AsVect().WithLengthIncreasedBy(dt * MutationSpeed).AsLocation() };
			}
			
			if (loop.Input.KeyboardAndMouse.NewMouseClicks.Any(mc => mc.Key == MouseKey.MouseLeft)) window.LockCursor = !window.LockCursor;
			
			cameraController.AdjustAllViaDefaultControls(loop.Input.KeyboardAndMouse, dt);
			cameraController.AdjustAllViaDefaultControls(loop.Input.GameControllersCombined, dt);
			cameraController.Progress(dt);
			
			renderer.Render();

			return !loop.Input.UserQuitRequested && !loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.Escape);
		});
		
		scene.Remove(instance);
	}

	public async Task DoMinefieldTest() {
		const int NumInstances = 5;
		const float TimeBetweenVertexSelectionsSecs = 0.05f;
		const float VertexAnimationTime = 1f;
		const float VertexDisplacementStep = 0.2f;
		
		using var factory = new LocalTinyFfrFactory();
		var display = factory.DisplayDiscoverer.Primary!.Value;
		using var window = factory.WindowBuilder.CreateWindow(display, title: "Local Mesh Vertex Mutation Test Part 2/2 (Minefield)");
		using var camera = factory.CameraBuilder.CreateCamera(Location.Origin);
		using var mesh = factory.AssetLoader.MeshBuilder.CreateSphere(Sphere.OneMeterCubedVolumeSphere, subdivisionLevel: 6, generationConfig: new(), config: new() { AllowsPerInstanceVertexMutation = true });
		using var mat = factory.AssetLoader.MaterialBuilder.CreateTestMaterial();
		using var scene = factory.SceneBuilder.CreateScene(BuiltInSceneBackdrop.Clouds);
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, window);
		
		using var instances = factory.ObjectBuilder.GroupModelInstances(
			Enumerable.Range(0, NumInstances)
				.Select(i => factory.ObjectBuilder.CreateModelInstance(mesh, mat, new Vect(0f, 0f, 1.4f).RotatedBy((360f / NumInstances) * i % Direction.Up).AsLocation()))
				.ToArray()
		);
		
		scene.Add(instances);
		
		using var cameraController = camera.CreateController<InspectorCameraController>();
		cameraController.MaxDistance = 6f;
		cameraController.MinDistance = 2f;
		cameraController.Distance = 4f;
		
		var timeUntilNextVerticesSelected = TimeBetweenVertexSelectionsSecs;
		var ongoingMutationIndices = new List<(int Index, float Time)>[NumInstances];
		for (var i = 0; i < NumInstances; ++i) ongoingMutationIndices[i] = new List<(int Index, float Time)>();
		
		MeshVertex[] defaultVertices;
		using (var lease = mesh.BorrowDefaultVerticesSpan()) {
			defaultVertices = lease.Span.ToArray();
		}
		
		var interpAlgo = InterpolationAlgorithm<Real>.DecelerateFromFastWithOvershoot();
	
		await factory.ApplicationLoopBuilder.RunTestLoopAsync((frameTime, loop) => {
			var dt = frameTime.AsDeltaTime();
			
			timeUntilNextVerticesSelected -= dt;
			while (timeUntilNextVerticesSelected <= 0f) {
				for (var i = 0; i < NumInstances; ++i) {
					// Could technically double-add the same index but that's fine, it'll just look a bit odd for a bit
					ongoingMutationIndices[i].Add((Random.Shared.Next(defaultVertices.Length), 0f));
				}
				timeUntilNextVerticesSelected += TimeBetweenVertexSelectionsSecs;
			}
			
			for (var i = 0; i < NumInstances; ++i) {
				var list = ongoingMutationIndices[i];
				for (var j = list.Count - 1; j >= 0; --j) {
					var tuple = list[j];
					var defaultVert = defaultVertices[tuple.Index];
					var newTime = tuple.Time += dt;
					var displacementTarget = 1f + VertexDisplacementStep * (i + 1);
					if (newTime >= VertexAnimationTime) {
						list.RemoveAt(j);
						var newVert = defaultVert with { Location = defaultVert.Location.AsVect().WithLength(displacementTarget).AsLocation() };
						using (var lease = instances[i].BorrowVerticesSpan(false, tuple.Index..(tuple.Index + 1))) {
							lease.Span[0] = newVert;
						}
					}
					else {
						list[j] = (tuple.Index, newTime);
						var newVert = defaultVert with { Location = defaultVert.Location.AsVect().WithLength(displacementTarget * interpAlgo.GetValue(0f, 1f, newTime, VertexAnimationTime)).AsLocation() };
						using (var lease = instances[i].BorrowVerticesSpan(false, tuple.Index..(tuple.Index + 1))) {
							lease.Span[0] = newVert;
						}
					}
				}
			}
		
			
			
			if (loop.Input.KeyboardAndMouse.NewMouseClicks.Any(mc => mc.Key == MouseKey.MouseLeft)) window.LockCursor = !window.LockCursor;
			
			cameraController.AdjustAllViaDefaultControls(loop.Input.KeyboardAndMouse, dt);
			cameraController.AdjustAllViaDefaultControls(loop.Input.GameControllersCombined, dt);
			cameraController.Progress(dt);
			
			renderer.Render();

			return !loop.Input.UserQuitRequested && !loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.Escape);
		});
		
		scene.Remove(instances);
	}
}