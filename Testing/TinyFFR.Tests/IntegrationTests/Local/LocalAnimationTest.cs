// Created on 2024-01-22 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System.Diagnostics;
using System.Numerics;
using Egodystonic.TinyFFR.Assets;
using Egodystonic.TinyFFR.Assets.Local;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Testing;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR;

[TestFixture, Explicit]
class LocalAnimationTest {
	const float AnimBlendTime = 0.5f;
	(string Filename, float ScalingFactor)[] _filesToLoad;
	
	[SetUp]
	public void SetUpTest() {
		_filesToLoad = new[] {
			("SimpleSkin.gltf", 1f),
			("RiggedSimple.glb", 0.25f),
			("RiggedFigure.glb", 1f),
			("CesiumMan.glb", 1f),
			("BrainStem.glb", 0.8f),
			("Fox.glb", 0.01f),
			("Mixamo.fbx", 0.01f),
			//"RecursiveSkeletons.glb", // One day we might need to support this; but not today
		};
	}

	[TearDown]
	public void TearDownTest() { }
	
	void TestRepeatNodeNames(LocalTinyFfrFactory factory) {
		using var rGroup = factory.AssetLoader.LoadBundledAsset(CommonTestAssets.FindAsset("models/Fox.glb"));
		var mesh = rGroup.Meshes[0];
		factory.AssetLoader.MeshBuilder.SetSkeletonNodeName(mesh, 0, mesh.Skeleton.Nodes[1].GetNameAsNewStringObject());
		factory.AssetLoader.MeshBuilder.SetSkeletonNodeName(mesh, 5, "foxnode");
		factory.AssetLoader.MeshBuilder.SetSkeletonNodeName(mesh, 6, "foxnode");
		factory.AssetLoader.MeshBuilder.SetSkeletonNodeName(mesh, 7, "foxnode");
		factory.AssetLoader.MeshBuilder.SetSkeletonNodeName(mesh, 8, "foxnode");
		
		Assert.AreEqual(mesh.Skeleton.Nodes.Count, mesh.Skeleton.Nodes.Select(n => n.GetNameAsNewStringObject()).Distinct().Count());
	}
	
	void TestSynthesizedMesh(LocalTinyFfrFactory factory) {
		var vertices = new MeshVertexSkeletal[] {
			new(Location.Random(), XYPair<float>.Random(), Direction.Random(), Direction.Random(), Direction.Random(), MeshVertexSkeletal.BoneIndexArray.Create(1, 2, 3, 4), MeshVertexSkeletal.BoneWeightArray.Create(1, 2, 3, 4)), 
			new(Location.Random(), XYPair<float>.Random(), Direction.Random(), Direction.Random(), Direction.Random(), MeshVertexSkeletal.BoneIndexArray.Create(1, 2, 3, 4), MeshVertexSkeletal.BoneWeightArray.Create(1, 2, 3, 4)), 
			new(Location.Random(), XYPair<float>.Random(), Direction.Random(), Direction.Random(), Direction.Random(), MeshVertexSkeletal.BoneIndexArray.Create(1, 2, 3, 4), MeshVertexSkeletal.BoneWeightArray.Create(1, 2, 3, 4)), 
		};
		var triangles = new VertexTriangle[] {
			new(1, 2, 0),
			new(0, 2, 1),
		};
		var nodes = new SkeletalAnimationNode[] {
			new(Matrix4x4.CreateTranslation(1f, 0f, 0f), Matrix4x4.Identity, 1, 0),	
			new(Matrix4x4.CreateTranslation(0f, 2f, 0f), Matrix4x4.Identity, null, 1),	
			new(Matrix4x4.CreateTranslation(0f, 0f, 3f), Matrix4x4.Identity, 0, 1),	
		};
		
		var mesh = factory.MeshBuilder.CreateFromVertices(
			vertices,
			triangles,
			nodes
		);
		factory.MeshBuilder.SetSkeletonNodeName(
			mesh,
			0,
			"node0"
		);
		factory.MeshBuilder.SetSkeletonNodeName(
			mesh,
			1,
			"node1"
		);
		factory.MeshBuilder.SetSkeletonNodeName(
			mesh,
			2,
			"node2"
		);

		Assert.AreEqual("node0", mesh.Skeleton.Nodes[0].GetNameAsNewStringObject());
		Assert.AreEqual("node1", mesh.Skeleton.Nodes[1].GetNameAsNewStringObject());
		Assert.AreEqual("node2", mesh.Skeleton.Nodes[2].GetNameAsNewStringObject());
		Assert.AreEqual(0, mesh.Skeleton.Nodes[0].Index);
		Assert.AreEqual(1, mesh.Skeleton.Nodes[1].Index);
		Assert.AreEqual(2, mesh.Skeleton.Nodes[2].Index);
		var nodesIn = new[] { mesh.Skeleton.Nodes[0], mesh.Skeleton.Nodes[1], mesh.Skeleton.Nodes[2] };
		var indicesIn = new[] { mesh.Skeleton.Nodes[0].Index, mesh.Skeleton.Nodes[1].Index, mesh.Skeleton.Nodes[2].Index };
		var nodesOut = new Matrix4x4[3];
		var indicesOut = new Matrix4x4[3];
		mesh.Skeleton.GetBindPoseNodeTransforms(nodesIn, nodesOut);
		mesh.Skeleton.GetBindPoseNodeTransforms(indicesIn, indicesOut);
		AssertToleranceEquals(Matrix4x4.CreateTranslation(1f, 2f, 0f), nodesOut[0], 0.01f);
		AssertToleranceEquals(Matrix4x4.CreateTranslation(0f, 2f, 0f), nodesOut[1], 0.01f);
		AssertToleranceEquals(Matrix4x4.CreateTranslation(1f, 2f, 3f), nodesOut[2], 0.01f);
		AssertToleranceEquals(Matrix4x4.CreateTranslation(1f, 2f, 0f), indicesOut[0], 0.01f);
		AssertToleranceEquals(Matrix4x4.CreateTranslation(0f, 2f, 0f), indicesOut[1], 0.01f);
		AssertToleranceEquals(Matrix4x4.CreateTranslation(1f, 2f, 3f), indicesOut[2], 0.01f);
	}

	[Test]
	public async Task Execute() {
		using var factory = new LocalTinyFfrFactory();
		TestRepeatNodeNames(factory);
		TestSynthesizedMesh(factory);
		var display = factory.DisplayDiscoverer.Primary!.Value;
		using var window = factory.WindowBuilder.CreateWindow(display, title: "Press Space");
		using var camera = factory.CameraBuilder.CreateCamera(new Location(0f, 0f, -1f));
		using var cameraController = camera.CreateController<FreeFlyingCameraController>();
		camera.NearPlaneDistance = 0.001f;
		var lightBrightnessStage = 3;
		using var light = factory.LightBuilder.CreateSpotLight(position: camera.Position, coneDirection: camera.ViewDirection, highQuality: true);
		using var sunlight = factory.LightBuilder.CreateDirectionalLight(castsShadows: true);
		using var backdrop = factory.AssetLoader.LoadPreprocessedBackdropTexture(CommonTestAssets.FindAsset(KnownTestAsset.MetroSkyKtx), CommonTestAssets.FindAsset(KnownTestAsset.MetroIblKtx));
		using var nodeHighlightMesh = factory.MeshBuilder.CreateCuboid(new Cuboid(0.1f, 0.4f, 0.1f));
		using var nodeHighlightMat = factory.MaterialBuilder.CreateLightingIgnoringMaterial(factory.TextureBuilder.CreateColorMap(StandardColor.Red, includeAlpha: false));
		using var nodeHighlighter = factory.ObjectBuilder.CreateModelInstance(nodeHighlightMesh, nodeHighlightMat); 
		using var scene = factory.SceneBuilder.CreateScene(backdrop);
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, window);
		renderer.SetQuality(new RenderQualityConfig(BuiltInQualityConfiguration.Ultra));
		

		scene.Add(light);
		scene.Add(sunlight);
		scene.Add(nodeHighlighter);
		
		var prevAnimIndex = 0;
		var prevAnimTimeRemaining = 0f;
		var curFileIndex = -1;
		var curAnimIndex = 0;
		var curNodeIndex = 0;
		var curAnimCount = 1;
		var playingAnim = false;
		var animPlaybackViaIndividualMeshes = false;
		ModelBundle? loadedResources = null;
		ModelInstanceGroup? modelInstanceGroup = null;
		
		var boundingBoxColours = new PrimitivePaintbrush[100];
		for (var i = 0; i < boundingBoxColours.Length; ++i) {
			boundingBoxColours[i] = new(ColorVect.Random() with { Alpha = 0.17f });
		}
		
		var boundingBoxesOn = false;
		void UpdateBoundingBoxes() {
			scene.RemoveAll(false, false, true);
			if (!boundingBoxesOn) return;
			if (modelInstanceGroup is { } mig) {
				var bbcIdx = curFileIndex;
				foreach (var mi in mig) {
					scene.AddPrimitiveShape(mi.GetWorldSpaceBoundingBox()).SetPaintbrush(boundingBoxColours[bbcIdx]);
					bbcIdx = (bbcIdx + 1) % boundingBoxColours.Length;
					scene.AddPrimitiveShape(mi.GetWorldSpaceAxisAlignedBoundingBox(true), wireframe: true).SetPaintbrush(boundingBoxColours[bbcIdx]);
					bbcIdx = (bbcIdx + 1) % boundingBoxColours.Length;
					scene.AddPrimitiveShape(mi.GetWorldSpaceBoundingSphere(true), wireframe: true).SetPaintbrush(boundingBoxColours[bbcIdx]);
					bbcIdx = (bbcIdx + 1) % boundingBoxColours.Length;
				}
			}
		}
		
		void UpdateTitle() {
			window.SetTitle(
				$"X/Y/Z rotates | " +
				$"B boundingbox | " +
				$"A = chg anim | " +
				$"S = chg start/stop | " +
				$"N = chg node | " +
				$"I = mesh vs meshgroup | " +
				$"Mousewheel scales | " +
				$"'{_filesToLoad[curFileIndex].Filename}' anim {(curAnimIndex + 1)} / {curAnimCount} | " +
				$"'{modelInstanceGroup?[0].Skeleton.Nodes[curNodeIndex].GetNameAsNewStringObject()}' node | " +
				$"{(animPlaybackViaIndividualMeshes ? "via Mesh" : "via MeshGroup")} | " +
				$"{modelInstanceGroup?.Count ?? 0} models"
			);
		}

		await factory.ApplicationLoopBuilder.RunTestLoopAsync((frameTime, loop) => {
			var deltaTime = frameTime.AsDeltaTime();
			
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.Space)) {
				boundingBoxesOn = false;
				UpdateBoundingBoxes();
				if (modelInstanceGroup is {} i) {
					scene.Remove(i);
					i.Dispose();
				}
				
				if (loadedResources is {} g) {
					g.Dispose();
				}
				
				curFileIndex++;
				if (curFileIndex >= _filesToLoad.Length) curFileIndex = 0;
				curAnimIndex = 0;
				curNodeIndex = 0;
				prevAnimTimeRemaining = 0f;

				Console.WriteLine("Loading " + _filesToLoad[curFileIndex].Filename + "...");
				loadedResources = factory.AssetLoader.LoadBundledAsset(
					CommonTestAssets.FindAsset("models/" + _filesToLoad[curFileIndex].Filename),
					new ModelCreationConfig() {
						MeshConfig = new() {
							LinearRescalingFactor = _filesToLoad[curFileIndex].ScalingFactor,
							OriginTranslation = Vect.Random(new(-0.2f),
								new(0.2f))
						}
					},
					new ModelReadConfig() {
						HandleUriEscapedStrings = true
					}
				);
				curAnimCount = loadedResources.Value.Models.Max(m => m.Mesh.Animations.All.Count);
				foreach (var mesh in loadedResources.Value.Meshes) {
					Console.WriteLine($"\t{mesh} : {mesh.Skeleton.Nodes.Count} nodes");
					foreach (var anim in mesh.Animations.Skeletal) {
						Console.WriteLine($"\t\t{anim.GetNameAsNewStringObject()}");
					}
				}
				Assert.GreaterOrEqual(curAnimCount, 1);

				modelInstanceGroup = factory.ObjectBuilder.CreateModelInstances(loadedResources.Value);
				scene.Add(modelInstanceGroup.Value);
				UpdateTitle();
			}
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.B)) {
				boundingBoxesOn = !boundingBoxesOn;
				UpdateBoundingBoxes();
			}
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.A) && modelInstanceGroup.HasValue) {
				prevAnimIndex = curAnimIndex;
				prevAnimTimeRemaining = AnimBlendTime;
				++curAnimIndex;
				if (curAnimIndex >= curAnimCount) curAnimIndex = 0;
				UpdateTitle();
			}
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.S) && modelInstanceGroup.HasValue) {
				playingAnim = !playingAnim;
			}
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.I)) {
				animPlaybackViaIndividualMeshes = !animPlaybackViaIndividualMeshes;
				UpdateTitle();
			}
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow0) && modelInstanceGroup.HasValue) {
				Console.WriteLine("Setting t=0 on anim #" + curAnimIndex);
				foreach (var mi in modelInstanceGroup) {
					if (curAnimIndex >= mi.Mesh.Animations.All.Count) continue;
					mi.GetAnimationPlayer(mi.Animations[curAnimIndex]).SetCompletionFraction(0f);
				}
				playingAnim = false;
			}
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.NumberRow1) && modelInstanceGroup.HasValue) {
				Console.WriteLine("Setting t=max on anim #" + curAnimIndex);
				foreach (var mi in modelInstanceGroup) {
					if (curAnimIndex >= mi.Mesh.Animations.All.Count) continue;
					mi.GetAnimationPlayer(mi.Animations[curAnimIndex]).SetCompletionFraction(1f);
				}
				playingAnim = false;
			}

			if (loop.Input.KeyboardAndMouse.KeyIsCurrentlyDown(KeyboardOrMouseKey.X)) {
				modelInstanceGroup?.RotateBy((90f * deltaTime) % Direction.Left);
				UpdateBoundingBoxes();
			}
			if (loop.Input.KeyboardAndMouse.KeyIsCurrentlyDown(KeyboardOrMouseKey.Y)) {
				modelInstanceGroup?.RotateBy((90f * deltaTime) % Direction.Up);
				UpdateBoundingBoxes();
			}
			if (loop.Input.KeyboardAndMouse.KeyIsCurrentlyDown(KeyboardOrMouseKey.Z)) {
				modelInstanceGroup?.RotateBy((90f * deltaTime) % Direction.Forward);
				UpdateBoundingBoxes();
			}
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.L)) {
				lightBrightnessStage++;
				if (lightBrightnessStage > 3) lightBrightnessStage = 0;
				light.SetBrightness(lightBrightnessStage switch {
					0 => 0f,
					1 => 0.33f,
					2 => 0.66f,
					_ => 1f
				});
			}
			modelInstanceGroup?.ScaleBy(1f - (0.05f * loop.Input.KeyboardAndMouse.MouseScrollWheelDelta)); 
			if (loop.Input.KeyboardAndMouse.MouseScrollWheelDelta != 0) UpdateBoundingBoxes();
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.E)) {
				factory.AssetLoader.LoadBundledAsset(CommonTestAssets.FindAsset("models/" + _filesToLoad[0])).Meshes[0].ApplySkeletalBindPose(modelInstanceGroup!.Value.Instances[0]);
			}
			if (loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.N)) {
				if (modelInstanceGroup is { } mig) {
					++curNodeIndex;
					if (curNodeIndex >= mig[0].Skeleton.Nodes.Count) curNodeIndex = 0;
					mig[0].Skeleton.GetBindPoseNodeTransforms(mig[0].Skeleton.Nodes[curNodeIndex], out var bpt);
					nodeHighlighter.SetTransform(bpt * mig[0].Transform.ToMatrix());
					nodeHighlighter.SetScaling(1f);
					UpdateTitle();
				}
			}

			if (playingAnim && modelInstanceGroup is { } group) {
				var isFirst = true;
				if (animPlaybackViaIndividualMeshes) {
					foreach (var mi in group) {
						if (curAnimIndex >= mi.Mesh.Animations.All.Count) continue;
						
						if (prevAnimTimeRemaining > 0f && prevAnimIndex < mi.Mesh.Animations.All.Count) {
							if (isFirst) {
								mi.GetAnimationPlayer(mi.Animations[curAnimIndex], mi.Animations[prevAnimIndex])
									.SetTimePointAndGetNodeTransforms((float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, (float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, prevAnimTimeRemaining / AnimBlendTime, mi.Skeleton.Nodes[curNodeIndex], out var transform);
								nodeHighlighter.SetTransform(transform * mi.Transform.ToMatrix());
								nodeHighlighter.SetScaling(1f);
							}
							else {
								mi.GetAnimationPlayer(mi.Animations[curAnimIndex], mi.Animations[prevAnimIndex])
									.SetTimePoint((float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, (float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, prevAnimTimeRemaining / AnimBlendTime);
							}
							prevAnimTimeRemaining -= deltaTime;
						}
						else {
							if (isFirst) {
								mi.GetAnimationPlayer(mi.Animations[curAnimIndex]).SetTimePointAndGetNodeTransforms((float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, mi.Skeleton.Nodes[curNodeIndex], out var transform);
								nodeHighlighter.SetTransform(transform * mi.Transform.ToMatrix());
								nodeHighlighter.SetScaling(1f);
							}
							else {
								mi.GetAnimationPlayer(mi.Animations[curAnimIndex]).SetTimePoint((float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop);
							}	
						}
					}
				}
				else {
					if (prevAnimTimeRemaining > 0f && prevAnimIndex < group.Animations.All.Count) {
						if (isFirst) {
							group.GetAnimationPlayer(group.Animations[curAnimIndex], group.Animations[prevAnimIndex])
								.SetTimePointAndGetNodeTransforms((float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, (float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, prevAnimTimeRemaining / AnimBlendTime, group.Skeleton.Nodes[curNodeIndex], out var transform);
							nodeHighlighter.SetTransform(transform * group.Transform.ToMatrix());
							nodeHighlighter.SetScaling(1f);
						}
						else {
							group.GetAnimationPlayer(group.Animations[curAnimIndex], group.Animations[prevAnimIndex])
								.SetTimePoint((float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, (float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, prevAnimTimeRemaining / AnimBlendTime);
						}
						prevAnimTimeRemaining -= deltaTime;
					}
					else {
						if (isFirst) {
							group.GetAnimationPlayer(group.Animations[curAnimIndex]).SetTimePointAndGetNodeTransforms((float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop, group.Skeleton.Nodes[curNodeIndex], out var transform);
							nodeHighlighter.SetTransform(transform * group.Transform.ToMatrix());
							nodeHighlighter.SetScaling(1f);
						}
						else {
							group.GetAnimationPlayer(group.Animations[curAnimIndex]).SetTimePoint((float) loop.TotalIteratedTime.TotalSeconds, AnimationWrapStyle.Loop);
						}	
					}
				}
			}
			
			DefaultCameraInputHandler.TickKbm(loop.Input.KeyboardAndMouse, cameraController, deltaTime, window);
			DefaultCameraInputHandler.TickGamepad(loop.Input.GameControllersCombined, cameraController, deltaTime);
			DefaultCameraInputHandler.Progress(cameraController, deltaTime);
			
			light.Position = camera.Position;
			light.ConeDirection = camera.ViewDirection;
			
			renderer.Render();

			return !loop.Input.UserQuitRequested && !loop.Input.KeyboardAndMouse.KeyWasPressedThisIteration(KeyboardOrMouseKey.Escape);
		}, 60);
	}
}