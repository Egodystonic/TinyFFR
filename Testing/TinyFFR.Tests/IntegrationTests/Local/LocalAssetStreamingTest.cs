// Created on 2026-11-25 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.IO;
using System.Linq;
using Egodystonic.TinyFFR.Assets;
using Egodystonic.TinyFFR.Assets.Baking;
using Egodystonic.TinyFFR.Assets.Local;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Assets.Text;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Testing;
using Egodystonic.TinyFFR.Threading;
using Egodystonic.TinyFFR.World;
using static Egodystonic.TinyFFR.Assets.Materials.TextureCombinationSourceTexture;
using static Egodystonic.TinyFFR.ColorChannel;

namespace Egodystonic.TinyFFR;

[TestFixture, Explicit]
class LocalAssetStreamingTest {
#if TFFR_WEB
	const int NumReclamationFrames = 5;
	const string TexturedModelFile = "models/BoxTextured.glb";
	const string ColorMapFile = "hex_metal/albedo.jpg";
	const string OpenGlNormalMapFile = "ELCrate_Normal.png";
	const string DirectXNormalMapFile = "ELCrate_Normal.png";
	const string CombinedOrmMapFile = "ELCrate_Specular.png";
	const string OcclusionMapFile = "ELCrate.png";
	const string RoughnessMapFile = "ELCrate_Specular.png";
	const string MetallicMapFile = "ELCrate_Normal.png";
	const string AbsorptionMapFile = "ELCrate.png";
	const string AnisotropyAngleMapFile = "ELCrate_Normal.png";
	const string AnisotropyStrengthMapFile = "ELCrate_Specular.png";
#else
	const string TexturedModelFile = "models/DamagedHelmet.glb";
	const string ColorMapFile = "brickwalltextures/brick_wall_001_diffuse_2k.jpg";
	const string OpenGlNormalMapFile = "brickwalltextures/brick_wall_001_nor_gl_2k.jpg";
	const string DirectXNormalMapFile = "hex_metal/norm_dx.png";
	const string CombinedOrmMapFile = "brickwalltextures/brick_wall_001_arm_2k.jpg";
	const string OcclusionMapFile = "aniso_metal/occlusion.jpg";
	const string RoughnessMapFile = "aniso_metal/roughness.jpg";
	const string MetallicMapFile = "aniso_metal/metallic.jpg";
	const string AbsorptionMapFile = "stained_glass/inverted_absorption.jpg";
	const string AnisotropyAngleMapFile = "aniso_metal/aniso_angle.jpg";
	const string AnisotropyStrengthMapFile = "aniso_metal/aniso_strength.jpg";
#endif

	enum BakedKind { Mesh, ResourceGroup, BundledAsset, Model, Material, Texture, Font, BackdropTexture }

	sealed record StreamingCase(
		string Name,
		BakedKind Kind,
		Action<string> SyncFileLoadAndBake,
		Action<string> SyncDataLoadAndBake,
		Func<string, Task> AsyncFileLoadAndBake,
		Func<string, Task> AsyncDataLoadAndBake
	);

	const byte ClobberByte = 0xCD;
	static readonly TimeSpan AsyncTimeout = TimeSpan.FromMinutes(5d);

	static readonly TextureCombinationConfig TwoSourceCombination = new() {
		OutputTextureXRedChannelSource = new(TextureA, R),
		OutputTextureYGreenChannelSource = new(TextureB, G),
		OutputTextureZBlueChannelSource = new(TextureA, B)
	};
	static readonly TextureCombinationConfig ThreeSourceCombination = new() {
		OutputTextureXRedChannelSource = new(TextureA, R),
		OutputTextureYGreenChannelSource = new(TextureB, G),
		OutputTextureZBlueChannelSource = new(TextureC, B)
	};
	static readonly TextureCombinationConfig FourSourceCombination = new() {
		OutputTextureXRedChannelSource = new(TextureA, R),
		OutputTextureYGreenChannelSource = new(TextureB, G),
		OutputTextureZBlueChannelSource = new(TextureC, B),
		OutputTextureWAlphaChannelSource = new(TextureD, R)
	};

	LocalTinyFfrFactory _factory = null!;
	RenderOutputBuffer _reclamationBuffer;
	Scene _reclamationScene;
	Camera _reclamationCamera;
	Renderer _reclamationRenderer;
	string _testDir = null!;
	ILocalAssetLoader L => _factory.AssetLoader;
	IAssetBakery Bakery => _factory.AssetBakery;

	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() => DisposeFactory();

	[Test]
	public async Task Execute() {
		_testDir = Path.GetFullPath(TestUtils.SetUpCleanTestDir(nameof(LocalAssetStreamingTest)));
		await RunWithFreshFactory(BakedOutputFromDataLoadsMatchesFileLoads);
		await RunWithFreshFactory(ReadApisFromDataMatchFileReads);
		await RunWithFreshFactory(HdrPreprocessingFromDataMatchesFilePreprocessing);
		await RunWithFreshFactory(InvalidDataIsRejected);
	}

	Task RunWithFreshFactory(Action subTest) {
		return RunWithFreshFactory(() => {
			subTest();
			return Task.CompletedTask;
		});
	}

	async Task RunWithFreshFactory(Func<Task> subTest) {
		CreateFactory();
		try {
			await subTest();
		}
		finally {
			DisposeFactory();
		}
	}

	void CreateFactory() {
		_factory = new LocalTinyFfrFactory(
			factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true },
			assetBakeryConfig: new AssetBakeryConfig { Enabled = true }
		);
		_reclamationBuffer = _factory.RendererBuilder.CreateRenderOutputBuffer((64, 64));
		_reclamationScene = _factory.SceneBuilder.CreateScene();
		_reclamationCamera = _factory.CameraBuilder.CreateCamera();
		_reclamationRenderer = _factory.RendererBuilder.CreateRenderer(_reclamationScene, _reclamationCamera, _reclamationBuffer);
	}

	void DisposeFactory() {
		if (_factory is null) return;
		_reclamationRenderer.Dispose();
		_reclamationCamera.Dispose();
		_reclamationScene.Dispose();
		_reclamationBuffer.Dispose();
		_factory.Dispose();
		_factory = null!;
	}

#if TFFR_WEB
	void ReclaimGpuResources() { }

	Task ReclaimMemoryAsync() {
		var numFramesRendered = 0;
		return _factory.ApplicationLoopBuilder.RunTestLoopAsync((_, _) => {
			_reclamationRenderer.Render();
			return ++numFramesRendered < NumReclamationFrames;
		});
	}
#else
	void ReclaimGpuResources() {
		for (var i = 0; i < 3; ++i) _reclamationRenderer.RenderAndWaitForGpu();
	}
#endif

	async Task BakedOutputFromDataLoadsMatchesFileLoads() {
		var failures = new List<string>();
		var cases = CreateCases();

		foreach (var phase in new[] { "sync/control", "sync/file", "sync/data", "async/file", "async/data", "baked/sync/file", "baked/sync/data", "baked/async/file", "baked/async/data" }) {
			Directory.CreateDirectory(Path.Combine(_testDir, phase));
		}

		foreach (var c in cases) {
			Console.WriteLine($"Checking {c.Name}...");
			var controlMatched = false;
			await RunCase(failures, c.Name, "sync control", () => {
				c.SyncFileLoadAndBake(BakedPath("sync/file", c));
				c.SyncFileLoadAndBake(BakedPath("sync/control", c));
				controlMatched = FilesMatch(BakedPath("sync/file", c), BakedPath("sync/control", c), out var controlDifference);
				if (!controlMatched) failures.Add($"{c.Name} [sync file vs sync file control]: baking the same file twice produced different output ({controlDifference}).");
			});
			if (!controlMatched) continue;

			await RunCase(failures, c.Name, "sync data", () => {
				c.SyncDataLoadAndBake(BakedPath("sync/data", c));
				CompareFiles(failures, $"{c.Name} [sync file vs sync data]", BakedPath("sync/file", c), BakedPath("sync/data", c));
			});
			await RunCase(failures, c.Name, "async", async () => {
				await c.AsyncFileLoadAndBake(BakedPath("async/file", c));
				await c.AsyncDataLoadAndBake(BakedPath("async/data", c));
				CompareFiles(failures, $"{c.Name} [async file vs async data]", BakedPath("async/file", c), BakedPath("async/data", c));
			});
			var isRebakeable = c.Kind != BakedKind.BackdropTexture;
			await RunCase(failures, c.Name, "baked sync", async () => {
				var source = BakedPath("sync/file", c);
				await LoadBakedAndRebake(c.Kind, source, asData: false, isAsync: false, BakedPath("baked/sync/file", c));
				await LoadBakedAndRebake(c.Kind, source, asData: true, isAsync: false, BakedPath("baked/sync/data", c));
				if (isRebakeable) CompareFiles(failures, $"{c.Name} [baked sync file vs baked sync data]", BakedPath("baked/sync/file", c), BakedPath("baked/sync/data", c));
			});
			await RunCase(failures, c.Name, "baked async", async () => {
				var source = BakedPath("sync/file", c);
				await LoadBakedAndRebake(c.Kind, source, asData: false, isAsync: true, BakedPath("baked/async/file", c));
				await LoadBakedAndRebake(c.Kind, source, asData: true, isAsync: true, BakedPath("baked/async/data", c));
				if (isRebakeable) CompareFiles(failures, $"{c.Name} [baked async file vs baked async data]", BakedPath("baked/async/file", c), BakedPath("baked/async/data", c));
			});
#if TFFR_WEB
			foreach (var bakedFile in Directory.GetFiles(_testDir, c.Name + ".tinyffr", SearchOption.AllDirectories)) File.Delete(bakedFile);
#endif
		}

		Console.WriteLine($"Checked {cases.Count} cases.");
		Assert.IsEmpty(failures, $"{failures.Count} failure(s):{System.Environment.NewLine}{String.Join(System.Environment.NewLine, failures)}");
	}

	void ReadApisFromDataMatchFileReads() {
		var texturedModelPath = CommonTestAssets.FindAsset(TexturedModelFile);
		var texturedModelData = File.ReadAllBytes(texturedModelPath);
		Assert.AreEqual(L.ReadMeshMetadata(texturedModelPath), L.ReadMeshMetadata(texturedModelData, "glb"));

		var crateMeshPath = CommonTestAssets.FindAsset("ELCrate.obj");
		var crateMeshData = File.ReadAllBytes(crateMeshPath);
		var crateMetadata = L.ReadMeshMetadata(crateMeshPath);
		Assert.AreEqual(crateMetadata, L.ReadMeshMetadata(crateMeshData, "obj"));
		var fileVertices = new MeshVertex[crateMetadata.TotalVertexCount];
		var fileTriangles = new VertexTriangle[crateMetadata.TotalTriangleCount];
		var dataVertices = new MeshVertex[crateMetadata.TotalVertexCount];
		var dataTriangles = new VertexTriangle[crateMetadata.TotalTriangleCount];
		Assert.AreEqual(L.ReadMesh(crateMeshPath, fileVertices, fileTriangles), L.ReadMesh(crateMeshData, "obj", dataVertices, dataTriangles));
		Assert.IsTrue(fileVertices.AsSpan().SequenceEqual(dataVertices));
		Assert.IsTrue(fileTriangles.AsSpan().SequenceEqual(dataTriangles));

		var foxPath = CommonTestAssets.FindAsset("models/Fox.glb");
		var foxData = File.ReadAllBytes(foxPath);
		var foxMetadata = L.ReadMeshMetadata(foxPath);
		var fileSkeletalVertices = new MeshVertexSkeletal[foxMetadata.TotalVertexCount];
		var dataSkeletalVertices = new MeshVertexSkeletal[foxMetadata.TotalVertexCount];
		var foxFileTriangles = new VertexTriangle[foxMetadata.TotalTriangleCount];
		var foxDataTriangles = new VertexTriangle[foxMetadata.TotalTriangleCount];
		Assert.AreEqual(L.ReadMesh(foxPath, fileSkeletalVertices, foxFileTriangles), L.ReadMesh(foxData, "", dataSkeletalVertices, foxDataTriangles));
		Assert.IsTrue(fileSkeletalVertices.AsSpan().SequenceEqual(dataSkeletalVertices));
		Assert.IsTrue(foxFileTriangles.AsSpan().SequenceEqual(foxDataTriangles));

		var cratePath = CommonTestAssets.FindAsset("ELCrate.png");
		var crateNormalPath = CommonTestAssets.FindAsset("ELCrate_Normal.png");
		var crateSpecularPath = CommonTestAssets.FindAsset("ELCrate_Specular.png");
		var swatchAlphaPath = CommonTestAssets.FindAsset("swatch_alpha.png");
		var crateData = File.ReadAllBytes(cratePath);
		var crateNormalData = File.ReadAllBytes(crateNormalPath);
		var crateSpecularData = File.ReadAllBytes(crateSpecularPath);
		var swatchAlphaData = File.ReadAllBytes(swatchAlphaPath);

		foreach (var (path, data) in new[] { (cratePath, crateData), (swatchAlphaPath, swatchAlphaData) }) {
			var metadata = L.ReadTextureMetadata(path);
			Assert.AreEqual(metadata, L.ReadTextureMetadata(data));
			var fileRgba = new TexelRgba32[metadata.Dimensions.Area];
			var dataRgba = new TexelRgba32[metadata.Dimensions.Area];
			Assert.AreEqual(L.ReadTexture(path, fileRgba.AsSpan()), L.ReadTexture(data, dataRgba.AsSpan()));
			Assert.IsTrue(fileRgba.AsSpan().SequenceEqual(dataRgba));
			var processing = TextureProcessingConfig.Invert(includeAlphaChannel: false);
			var fileRgb = new TexelRgb24[metadata.Dimensions.Area];
			var dataRgb = new TexelRgb24[metadata.Dimensions.Area];
			Assert.AreEqual(L.ReadTexture(path, in processing, fileRgb.AsSpan()), L.ReadTexture(data, in processing, dataRgb.AsSpan()));
			Assert.IsTrue(fileRgb.AsSpan().SequenceEqual(dataRgb));
		}

		Assert.AreEqual(L.ReadCombinedTextureMetadata(cratePath, swatchAlphaPath), L.ReadCombinedTextureMetadata(crateData, swatchAlphaData));
		Assert.AreEqual(L.ReadCombinedTextureMetadata(cratePath, crateNormalPath, crateSpecularPath), L.ReadCombinedTextureMetadata(crateData, crateNormalData, crateSpecularData));
		Assert.AreEqual(L.ReadCombinedTextureMetadata(cratePath, crateNormalPath, crateSpecularPath, swatchAlphaPath), L.ReadCombinedTextureMetadata(crateData, crateNormalData, crateSpecularData, swatchAlphaData));

		var combinedMetadata = L.ReadCombinedTextureMetadata(cratePath, crateNormalPath, crateSpecularPath, swatchAlphaPath);
		var fileCombined = new TexelRgba32[combinedMetadata.Dimensions.Area];
		var dataCombined = new TexelRgba32[combinedMetadata.Dimensions.Area];
		Assert.AreEqual(
			L.ReadCombinedTexture(cratePath, crateNormalPath, crateSpecularPath, swatchAlphaPath, FourSourceCombination, TextureProcessingConfig.None, fileCombined.AsSpan()),
			L.ReadCombinedTexture(crateData, crateNormalData, crateSpecularData, swatchAlphaData, FourSourceCombination, TextureProcessingConfig.None, dataCombined.AsSpan())
		);
		Assert.IsTrue(fileCombined.AsSpan().SequenceEqual(dataCombined));
	}

	async Task HdrPreprocessingFromDataMatchesFilePreprocessing() {
		var hdrPath = CommonTestAssets.FindAsset(KnownTestAsset.CloudsHdr);
		var dirs = new[] { "pre/sync/file", "pre/sync/data", "pre/async/file", "pre/async/data" }.Select(d => Path.Combine(_testDir, d)).ToArray();
		foreach (var d in dirs) Directory.CreateDirectory(d);

		L.PreprocessHdrOrExrTextureToBackdropTextureDirectory(hdrPath, dirs[0], Quality.VeryLow);
		L.PreprocessHdrOrExrTextureToBackdropTextureDirectory(File.ReadAllBytes(hdrPath), dirs[1], Quality.VeryLow);
		await AwaitOperation(L.PreprocessHdrOrExrTextureToBackdropTextureDirectoryAsync(hdrPath, dirs[2], Quality.VeryLow));
		var asyncData = File.ReadAllBytes(hdrPath);
		var asyncOp = L.PreprocessHdrOrExrTextureToBackdropTextureDirectoryAsync(asyncData, dirs[3], Quality.VeryLow);
		Array.Fill(asyncData, ClobberByte);
		await AwaitOperation(asyncOp);

		var failures = new List<string>();
		foreach (var pattern in new[] { "*_skybox.ktx", "*_ibl.ktx" }) {
			var outputs = dirs.Select(d => Directory.GetFiles(d, pattern).Single()).ToArray();
			CompareFiles(failures, $"preprocess sync {pattern}", outputs[0], outputs[1]);
			CompareFiles(failures, $"preprocess async {pattern}", outputs[2], outputs[3]);
		}
		Assert.IsEmpty(failures, String.Join(System.Environment.NewLine, failures));
	}

	async Task InvalidDataIsRejected() {
		var companionDir = Path.Combine(_testDir, "companion_files");
		Directory.CreateDirectory(companionDir);
		File.Copy(CommonTestAssets.FindAsset("ELCrate.png"), Path.Combine(companionDir, "ELCrate.png"));
		File.WriteAllText(Path.Combine(companionDir, "crate_with_mtl.mtl"), "newmtl crate\nmap_Kd ELCrate.png\n");
		var objPath = Path.Combine(companionDir, "crate_with_mtl.obj");
		File.WriteAllText(objPath, "mtllib crate_with_mtl.mtl\nusemtl crate\n" + File.ReadAllText(CommonTestAssets.FindAsset("ELCrate.obj")));
		using (var fileBundle = L.LoadBundledAsset(objPath, "Obj")) {
			Assert.Greater(CountNonPlaceholderTextures(fileBundle), 0, "File load should resolve the companion .mtl and its texture.");
		}
		var previousWorkingDirectory = System.Environment.CurrentDirectory;
		try {
			System.Environment.CurrentDirectory = companionDir;
			using var dataBundle = L.LoadBundledAsset(File.ReadAllBytes(objPath), "obj", "Obj");
			Assert.AreEqual(0, CountNonPlaceholderTextures(dataBundle), "Data load must not read the companion .mtl from disk, even when it sits in the working directory.");
		}
		finally {
			System.Environment.CurrentDirectory = previousWorkingDirectory;
		}

		var gltfJson = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(CommonTestAssets.FindAsset("models/BoxTexturedSelfContained.gltf")))!;
		var imageUri = gltfJson["images"]![0]!["uri"]!.GetValue<string>();
		File.WriteAllBytes(Path.Combine(companionDir, "external.png"), Convert.FromBase64String(imageUri[(imageUri.IndexOf(',') + 1)..]));
		gltfJson["images"]![0]!["uri"] = "external.png";
		var externalImageGltfPath = Path.Combine(companionDir, "external_image.gltf");
		File.WriteAllText(externalImageGltfPath, gltfJson.ToJsonString());
		using (var fileBundle = L.LoadBundledAsset(externalImageGltfPath, "ExternalImage")) {
			Assert.Greater(CountNonPlaceholderTextures(fileBundle), 0, "File load should resolve the external image.");
		}
		var externalImageGltfData = File.ReadAllBytes(externalImageGltfPath);
		var embeddedOnlyException = Assert.Catch<InvalidOperationException>(() => L.LoadBundledAsset(externalImageGltfData, "gltf", "ExternalImage").Dispose());
		StringAssert.Contains("only embedded textures", embeddedOnlyException!.ToString());
		Assert.DoesNotThrow(() => L.LoadMesh(externalImageGltfData, "gltf", "ExternalImageMesh").Dispose(), "Mesh-only data loads ignore materials, so the external image must not matter.");

		var boxTexturedWithExternalBuffer = File.ReadAllBytes(CommonTestAssets.FindAsset("models/BoxTextured.gltf"));
		for (var i = 0; i < 5; ++i) {
			Assert.Catch<InvalidOperationException>(() => L.LoadMesh(boxTexturedWithExternalBuffer, "gltf", "BoxTextured").Dispose());
			Assert.Catch<InvalidOperationException>(() => L.LoadBundledAsset(boxTexturedWithExternalBuffer, "gltf", "BoxTextured").Dispose());
		}

		Assert.Catch<ArgumentException>(() => L.LoadMesh(ReadOnlySpan<byte>.Empty, "glb", "Empty").Dispose());
		Assert.Catch<ArgumentException>(() => L.LoadTexture(ReadOnlySpan<byte>.Empty, TextureCreationConfig.ForColorTexture("Empty")).Dispose());
		Assert.Catch<ArgumentException>(() => L.LoadFont(ReadOnlySpan<byte>.Empty, "Empty").Dispose());
		Assert.Catch<ArgumentException>(() => L.LoadBakedMesh(ReadOnlySpan<byte>.Empty, "Empty").Dispose());

		var garbage = Enumerable.Range(0, 4096).Select(i => (byte) (i * 7)).ToArray();
		Assert.Catch<InvalidOperationException>(() => L.LoadMesh(garbage, "glb", "Garbage").Dispose());
		Assert.Catch<InvalidOperationException>(() => L.LoadMesh(garbage, "", "Garbage").Dispose());
		Assert.Catch<Exception>(() => L.LoadTexture(garbage, TextureCreationConfig.ForColorTexture("Garbage")).Dispose());
		Assert.Catch<Exception>(() => L.LoadBakedMesh(garbage, "Garbage").Dispose());
		Assert.Catch<ArgumentException>(() => L.LoadBackdropTexture(garbage, Quality.VeryLow, "Garbage").Dispose());

		var foxData = File.ReadAllBytes(CommonTestAssets.FindAsset("models/Fox.glb"));
		await AssertThrowsAsync<ArgumentException>(async () => (await Await(L.LoadMeshAsync(foxData, "glé", "Fox"))).Dispose());
		await AssertThrowsAsync<ArgumentException>(async () => (await Await(L.LoadMeshAsync(foxData, new String('a', 201), "Fox"))).Dispose());
		await AssertThrowsAsync<ArgumentException>(async () => (await Await(L.LoadBundledAssetAsync(foxData, "glé", "Fox"))).Dispose());
		Assert.Catch<ArgumentException>(() => L.LoadMesh(foxData, "glé", "Fox").Dispose());
		Assert.Catch<ArgumentException>(() => L.LoadBundledAsset(foxData, new String('a', 201), "Fox").Dispose());
		Assert.Catch<ArgumentException>(() => L.ReadMeshMetadata(foxData, "glé"));
		Assert.AreEqual(L.ReadMeshMetadata(foxData, "glb"), L.ReadMeshMetadata(foxData, " .GLB "));
	}

	List<StreamingCase> CreateCases() {
		return [
			Case("mesh_crate_obj", BakedKind.Mesh, Bake, ["ELCrate.obj"],
				p => L.LoadMesh(p[0], "Crate"),
				d => L.LoadMesh(d[0], "obj", "Crate"),
				p => L.LoadMeshAsync(p[0], "Crate"),
				d => L.LoadMeshAsync(d[0], "obj", "Crate")),
			Case("mesh_mixamo_fbx", BakedKind.Mesh, Bake, ["models/Mixamo.fbx"],
				p => L.LoadMesh(p[0], "Mixamo"),
				d => L.LoadMesh(d[0], "FBX", "Mixamo"),
				p => L.LoadMeshAsync(p[0], "Mixamo"),
				d => L.LoadMeshAsync(d[0], " .Fbx ", "Mixamo")),
			Case("mesh_box_selfcontained_gltf", BakedKind.Mesh, Bake, ["models/BoxTexturedSelfContained.gltf"],
				p => L.LoadMesh(p[0], "Box"),
				d => L.LoadMesh(d[0], ".gltf", "Box"),
				p => L.LoadMeshAsync(p[0], "Box"),
				d => L.LoadMeshAsync(d[0], "gltf", "Box")),
			Case("bundle_textured_model", BakedKind.BundledAsset, Bake, [TexturedModelFile],
				p => L.LoadBundledAsset(p[0], "Textured Model"),
				d => L.LoadBundledAsset(d[0], "glb", "Textured Model"),
				p => L.LoadBundledAssetAsync(p[0], "Textured Model"),
				d => L.LoadBundledAssetAsync(d[0], "glb", "Textured Model")),
			Case("bundle_box_selfcontained_gltf", BakedKind.BundledAsset, Bake, ["models/BoxTexturedSelfContained.gltf"],
				p => L.LoadBundledAsset(p[0], "Box"),
				d => L.LoadBundledAsset(d[0], "gltf", "Box"),
				p => L.LoadBundledAssetAsync(p[0], "Box"),
				d => L.LoadBundledAssetAsync(d[0], "gltf", "Box")),
			Case("model_textured_model", BakedKind.Model, BakeFirstModel, [TexturedModelFile],
				p => L.LoadBundledAsset(p[0], "Textured Model"),
				d => L.LoadBundledAsset(d[0], "glb", "Textured Model"),
				p => L.LoadBundledAssetAsync(p[0], "Textured Model"),
				d => L.LoadBundledAssetAsync(d[0], "glb", "Textured Model")),
			Case("material_textured_model", BakedKind.Material, BakeFirstMaterial, [TexturedModelFile],
				p => L.LoadBundledAsset(p[0], "Textured Model"),
				d => L.LoadBundledAsset(d[0], "glb", "Textured Model"),
				p => L.LoadBundledAssetAsync(p[0], "Textured Model"),
				d => L.LoadBundledAssetAsync(d[0], "glb", "Textured Model")),

			TextureCase("tex_crate_png", "ELCrate.png", isColor: true, null),
			TextureCase("tex_color_map_jpg", ColorMapFile, isColor: true, null),
			TextureCase("tex_swatch_bmp", "swatch.bmp", isColor: false, null),
			TextureCase("tex_swatch_alpha_png", "swatch_alpha.png", isColor: true, null),
			TextureCase("tex_crate_compressed", "ELCrate.png", isColor: true, Quality.VeryLow),
			Case("tex_logo_datatype", BakedKind.Texture, Bake, ["egdLogo.png"],
				p => L.LoadTexture(p[0], TextureDataType.ColorSrgb, "Logo"),
				d => L.LoadTexture(d[0], TextureDataType.ColorSrgb, "Logo"),
				p => L.LoadTextureAsync(p[0], TextureDataType.ColorSrgb, "Logo"),
				d => L.LoadTextureAsync(d[0], TextureDataType.ColorSrgb, "Logo")),
			Case("combined_2", BakedKind.Texture, Bake, ["ELCrate.png", "ELCrate_Normal.png"],
				p => L.LoadCombinedTexture(p[0], p[1], TwoSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined2")),
				d => L.LoadCombinedTexture(d[0], d[1], TwoSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined2")),
				p => L.LoadCombinedTextureAsync(p[0], p[1], TwoSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined2")),
				d => L.LoadCombinedTextureAsync(d[0], d[1], TwoSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined2"))),
			Case("combined_2_processed", BakedKind.Texture, Bake, ["ELCrate.png", "swatch_alpha.png"],
				p => L.LoadCombinedTexture(p[0], TextureProcessingConfig.Invert(includeAlphaChannel: false), p[1], TextureProcessingConfig.None, TwoSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined2P")),
				d => L.LoadCombinedTexture(d[0], TextureProcessingConfig.Invert(includeAlphaChannel: false), d[1], TextureProcessingConfig.None, TwoSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined2P")),
				p => L.LoadCombinedTextureAsync(p[0], TextureProcessingConfig.Invert(includeAlphaChannel: false), p[1], TextureProcessingConfig.None, TwoSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined2P")),
				d => L.LoadCombinedTextureAsync(d[0], TextureProcessingConfig.Invert(includeAlphaChannel: false), d[1], TextureProcessingConfig.None, TwoSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined2P"))),
			Case("combined_3", BakedKind.Texture, Bake, ["ELCrate.png", "ELCrate_Normal.png", "ELCrate_Specular.png"],
				p => L.LoadCombinedTexture(p[0], p[1], p[2], ThreeSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined3")),
				d => L.LoadCombinedTexture(d[0], d[1], d[2], ThreeSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined3")),
				p => L.LoadCombinedTextureAsync(p[0], p[1], p[2], ThreeSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined3")),
				d => L.LoadCombinedTextureAsync(d[0], d[1], d[2], ThreeSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined3"))),
			Case("combined_4", BakedKind.Texture, Bake, ["ELCrate.png", "ELCrate_Normal.png", "ELCrate_Specular.png", "swatch_alpha.png"],
				p => L.LoadCombinedTexture(p[0], p[1], p[2], p[3], FourSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined4")),
				d => L.LoadCombinedTexture(d[0], d[1], d[2], d[3], FourSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined4")),
				p => L.LoadCombinedTextureAsync(p[0], p[1], p[2], p[3], FourSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined4")),
				d => L.LoadCombinedTextureAsync(d[0], d[1], d[2], d[3], FourSourceCombination, TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, "Combined4"))),

			Case("map_color", BakedKind.Texture, Bake, [ColorMapFile],
				p => L.LoadColorMap(p[0], null, "Color"),
				d => L.LoadColorMap(d[0], name: "Color"),
				p => L.LoadColorMapAsync(p[0], null, "Color"),
				d => L.LoadColorMapAsync(d[0], name: "Color")),
			Case("map_canvas", BakedKind.Texture, Bake, ["egdLogo.png"],
				p => L.LoadCanvasTexture(p[0], "Canvas"),
				d => L.LoadCanvasTexture(d[0], "Canvas"),
				p => L.LoadCanvasTextureAsync(p[0], "Canvas"),
				d => L.LoadCanvasTextureAsync(d[0], "Canvas")),
			Case("map_normal_gl", BakedKind.Texture, Bake, [OpenGlNormalMapFile],
				p => L.LoadNormalMap(p[0], false, null, "NormalGl"),
				d => L.LoadNormalMap(d[0], name: "NormalGl"),
				p => L.LoadNormalMapAsync(p[0], false, null, "NormalGl"),
				d => L.LoadNormalMapAsync(d[0], name: "NormalGl")),
			Case("map_normal_dx", BakedKind.Texture, Bake, [DirectXNormalMapFile],
				p => L.LoadNormalMap(p[0], true, null, "NormalDx"),
				d => L.LoadNormalMap(d[0], true, name: "NormalDx"),
				p => L.LoadNormalMapAsync(p[0], true, null, "NormalDx"),
				d => L.LoadNormalMapAsync(d[0], true, name: "NormalDx")),
			Case("map_orm", BakedKind.Texture, Bake, [CombinedOrmMapFile],
				p => L.LoadOcclusionRoughnessMetallicMap(p[0], null, "Orm"),
				d => L.LoadOcclusionRoughnessMetallicMap(d[0], name: "Orm"),
				p => L.LoadOcclusionRoughnessMetallicMapAsync(p[0], null, "Orm"),
				d => L.LoadOcclusionRoughnessMetallicMapAsync(d[0], name: "Orm")),
			Case("map_orm_3", BakedKind.Texture, Bake, [OcclusionMapFile, RoughnessMapFile, MetallicMapFile],
				p => L.LoadOcclusionRoughnessMetallicMap(p[0], p[1], p[2], null, "Orm3"),
				d => L.LoadOcclusionRoughnessMetallicMap(d[0], d[1], d[2], name: "Orm3"),
				p => L.LoadOcclusionRoughnessMetallicMapAsync(p[0], p[1], p[2], null, "Orm3"),
				d => L.LoadOcclusionRoughnessMetallicMapAsync(d[0], d[1], d[2], name: "Orm3")),
			Case("map_ormr_builtin_fallback", BakedKind.Texture, Bake, [CombinedOrmMapFile],
				p => L.LoadOcclusionRoughnessMetallicReflectanceMap(p[0], null, "Ormr"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMap(d[0], name: "Ormr"),
				p => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(p[0], null, "Ormr"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(d[0], name: "Ormr")),
			Case("map_ormr_builtin_fallback_compressed", BakedKind.Texture, Bake, ["ELCrate_Specular.png"],
				p => L.LoadOcclusionRoughnessMetallicReflectanceMap(p[0], Quality.VeryLow, "OrmrCompressed"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMap(d[0], Quality.VeryLow, "OrmrCompressed"),
				p => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(p[0], Quality.VeryLow, "OrmrCompressed"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(d[0], Quality.VeryLow, "OrmrCompressed")),
			Case("map_ormr_alpha", BakedKind.Texture, Bake, ["swatch_alpha.png"],
				p => L.LoadOcclusionRoughnessMetallicReflectanceMap(p[0], null, "OrmrAlpha"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMap(d[0], name: "OrmrAlpha"),
				p => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(p[0], null, "OrmrAlpha"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(d[0], name: "OrmrAlpha")),
			Case("map_ormr_2", BakedKind.Texture, Bake, [CombinedOrmMapFile, "white.bmp"],
				p => L.LoadOcclusionRoughnessMetallicReflectanceMap(p[0], p[1], null, "Ormr2"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMap(d[0], d[1], name: "Ormr2"),
				p => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(p[0], p[1], null, "Ormr2"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(d[0], d[1], name: "Ormr2")),
			Case("map_ormr_4", BakedKind.Texture, Bake, [OcclusionMapFile, RoughnessMapFile, MetallicMapFile, "white.bmp"],
				p => L.LoadOcclusionRoughnessMetallicReflectanceMap(p[0], p[1], p[2], p[3], null, "Ormr4"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMap(d[0], d[1], d[2], d[3], name: "Ormr4"),
				p => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(p[0], p[1], p[2], p[3], null, "Ormr4"),
				d => L.LoadOcclusionRoughnessMetallicReflectanceMapAsync(d[0], d[1], d[2], d[3], name: "Ormr4")),
			Case("map_at_builtin_fallback", BakedKind.Texture, Bake, [AbsorptionMapFile],
				p => L.LoadAbsorptionTransmissionMap(p[0], true, null, "At"),
				d => L.LoadAbsorptionTransmissionMap(d[0], true, name: "At"),
				p => L.LoadAbsorptionTransmissionMapAsync(p[0], true, null, "At"),
				d => L.LoadAbsorptionTransmissionMapAsync(d[0], true, name: "At")),
			Case("map_at_alpha_inverted", BakedKind.Texture, Bake, ["swatch_alpha.png"],
				p => L.LoadAbsorptionTransmissionMap(p[0], true, null, "AtAlpha"),
				d => L.LoadAbsorptionTransmissionMap(d[0], true, name: "AtAlpha"),
				p => L.LoadAbsorptionTransmissionMapAsync(p[0], true, null, "AtAlpha"),
				d => L.LoadAbsorptionTransmissionMapAsync(d[0], true, name: "AtAlpha")),
			Case("map_at_2", BakedKind.Texture, Bake, [AbsorptionMapFile, "white.bmp"],
				p => L.LoadAbsorptionTransmissionMap(p[0], p[1], false, null, "At2"),
				d => L.LoadAbsorptionTransmissionMap(d[0], d[1], false, name: "At2"),
				p => L.LoadAbsorptionTransmissionMapAsync(p[0], p[1], false, null, "At2"),
				d => L.LoadAbsorptionTransmissionMapAsync(d[0], d[1], false, name: "At2")),
			Case("map_emissive_builtin_fallback", BakedKind.Texture, Bake, ["ELCrate.png"],
				p => L.LoadEmissiveMap(p[0], null, "Emissive"),
				d => L.LoadEmissiveMap(d[0], name: "Emissive"),
				p => L.LoadEmissiveMapAsync(p[0], null, "Emissive"),
				d => L.LoadEmissiveMapAsync(d[0], name: "Emissive")),
			Case("map_emissive_builtin_fallback_compressed", BakedKind.Texture, Bake, ["ELCrate.png"],
				p => L.LoadEmissiveMap(p[0], Quality.VeryLow, "EmissiveCompressed"),
				d => L.LoadEmissiveMap(d[0], Quality.VeryLow, "EmissiveCompressed"),
				p => L.LoadEmissiveMapAsync(p[0], Quality.VeryLow, "EmissiveCompressed"),
				d => L.LoadEmissiveMapAsync(d[0], Quality.VeryLow, "EmissiveCompressed")),
			Case("map_emissive_2", BakedKind.Texture, Bake, ["ELCrate.png", "white.bmp"],
				p => L.LoadEmissiveMap(p[0], p[1], null, "Emissive2"),
				d => L.LoadEmissiveMap(d[0], d[1], name: "Emissive2"),
				p => L.LoadEmissiveMapAsync(p[0], p[1], null, "Emissive2"),
				d => L.LoadEmissiveMapAsync(d[0], d[1], name: "Emissive2")),
			Case("map_aniso_vector_builtin_fallback", BakedKind.Texture, Bake, [AnisotropyAngleMapFile],
				p => L.LoadAnisotropyMapVectorFormatted(p[0], (ColorChannel?) null, null, "AnisoVector"),
				d => L.LoadAnisotropyMapVectorFormatted(d[0], (ColorChannel?) null, name: "AnisoVector"),
				p => L.LoadAnisotropyMapVectorFormattedAsync(p[0], (ColorChannel?) null, null, "AnisoVector"),
				d => L.LoadAnisotropyMapVectorFormattedAsync(d[0], (ColorChannel?) null, name: "AnisoVector")),
			Case("map_aniso_vector_b", BakedKind.Texture, Bake, [AnisotropyAngleMapFile],
				p => L.LoadAnisotropyMapVectorFormatted(p[0], B, null, "AnisoVectorB"),
				d => L.LoadAnisotropyMapVectorFormatted(d[0], B, name: "AnisoVectorB"),
				p => L.LoadAnisotropyMapVectorFormattedAsync(p[0], B, null, "AnisoVectorB"),
				d => L.LoadAnisotropyMapVectorFormattedAsync(d[0], B, name: "AnisoVectorB")),
			Case("map_aniso_vector_2", BakedKind.Texture, Bake, [AnisotropyAngleMapFile, AnisotropyStrengthMapFile],
				p => L.LoadAnisotropyMapVectorFormatted(p[0], p[1], null, "AnisoVector2"),
				d => L.LoadAnisotropyMapVectorFormatted(d[0], d[1], name: "AnisoVector2"),
				p => L.LoadAnisotropyMapVectorFormattedAsync(p[0], p[1], null, "AnisoVector2"),
				d => L.LoadAnisotropyMapVectorFormattedAsync(d[0], d[1], name: "AnisoVector2")),
			Case("map_aniso_radial", BakedKind.Texture, Bake, [AnisotropyAngleMapFile],
				p => L.LoadAnisotropyMapRadialAngleFormatted(p[0], Orientation2D.Right, AnisotropyRadialAngleRange.ZeroTo360, true, G, null, "AnisoRadial"),
				d => L.LoadAnisotropyMapRadialAngleFormatted(d[0], Orientation2D.Right, AnisotropyRadialAngleRange.ZeroTo360, true, G, name: "AnisoRadial"),
				p => L.LoadAnisotropyMapRadialAngleFormattedAsync(p[0], Orientation2D.Right, AnisotropyRadialAngleRange.ZeroTo360, true, G, null, "AnisoRadial"),
				d => L.LoadAnisotropyMapRadialAngleFormattedAsync(d[0], Orientation2D.Right, AnisotropyRadialAngleRange.ZeroTo360, true, G, name: "AnisoRadial")),
			Case("map_aniso_radial_2", BakedKind.Texture, Bake, [AnisotropyAngleMapFile, AnisotropyStrengthMapFile],
				p => L.LoadAnisotropyMapRadialAngleFormatted(p[0], p[1], Orientation2D.Up, AnisotropyRadialAngleRange.ZeroTo360, false, null, "AnisoRadial2"),
				d => L.LoadAnisotropyMapRadialAngleFormatted(d[0], d[1], Orientation2D.Up, AnisotropyRadialAngleRange.ZeroTo360, false, name: "AnisoRadial2"),
				p => L.LoadAnisotropyMapRadialAngleFormattedAsync(p[0], p[1], Orientation2D.Up, AnisotropyRadialAngleRange.ZeroTo360, false, null, "AnisoRadial2"),
				d => L.LoadAnisotropyMapRadialAngleFormattedAsync(d[0], d[1], Orientation2D.Up, AnisotropyRadialAngleRange.ZeroTo360, false, name: "AnisoRadial2")),
			Case("map_clearcoat", BakedKind.Texture, Bake, [CombinedOrmMapFile],
				p => L.LoadClearCoatMap(p[0], null, "ClearCoat"),
				d => L.LoadClearCoatMap(d[0], name: "ClearCoat"),
				p => L.LoadClearCoatMapAsync(p[0], null, "ClearCoat"),
				d => L.LoadClearCoatMapAsync(d[0], name: "ClearCoat")),
			Case("map_clearcoat_2", BakedKind.Texture, Bake, [MetallicMapFile, RoughnessMapFile],
				p => L.LoadClearCoatMap(p[0], p[1], null, "ClearCoat2"),
				d => L.LoadClearCoatMap(d[0], d[1], name: "ClearCoat2"),
				p => L.LoadClearCoatMapAsync(p[0], p[1], null, "ClearCoat2"),
				d => L.LoadClearCoatMapAsync(d[0], d[1], name: "ClearCoat2")),

			Case("font_ehsmb", BakedKind.Font, Bake, ["EHSMB.TTF"],
				p => L.LoadFont(p[0], "EHSMB"),
				d => L.LoadFont(d[0], "EHSMB"),
				p => L.LoadFontAsync(p[0], "EHSMB"),
				d => L.LoadFontAsync(d[0], "EHSMB")),
			Case("font_dejavu", BakedKind.Font, Bake, ["DejaVuSans.ttf"],
				p => L.LoadFont(p[0], "DejaVu"),
				d => L.LoadFont(d[0], "DejaVu"),
				p => L.LoadFontAsync(p[0], "DejaVu"),
				d => L.LoadFontAsync(d[0], "DejaVu")),

			Case("backdrop_ktx", BakedKind.BackdropTexture, Bake, ["metro_skybox.ktx", "metro_ibl.ktx"],
				p => L.LoadPreprocessedBackdropTexture(p[0], p[1], "Metro"),
				d => L.LoadPreprocessedBackdropTexture(d[0], d[1], "Metro"),
				p => L.LoadPreprocessedBackdropTextureAsync(p[0], p[1], "Metro"),
				d => L.LoadPreprocessedBackdropTextureAsync(d[0], d[1], "Metro")),
			Case("backdrop_hdr", BakedKind.BackdropTexture, Bake, [KnownTestAsset.CloudsHdr.GetFilename()],
				p => L.LoadBackdropTexture(p[0], Quality.VeryLow, "Clouds"),
				d => L.LoadBackdropTexture(d[0], Quality.VeryLow, "Clouds"),
				p => L.LoadBackdropTextureAsync(p[0], Quality.VeryLow, "Clouds"),
				d => L.LoadBackdropTextureAsync(d[0], Quality.VeryLow, "Clouds")),
		];
	}

	StreamingCase TextureCase(string name, string asset, bool isColor, Quality? compressionQuality) {
		return Case(name, BakedKind.Texture, Bake, [asset],
			p => L.LoadTexture(p[0], CreateTextureConfig(name, isColor, compressionQuality)),
			d => L.LoadTexture(d[0], CreateTextureConfig(name, isColor, compressionQuality)),
			p => L.LoadTextureAsync(p[0], CreateTextureConfig(name, isColor, compressionQuality)),
			d => L.LoadTextureAsync(d[0], CreateTextureConfig(name, isColor, compressionQuality)));
	}

	static TextureCreationConfig CreateTextureConfig(string name, bool isColor, Quality? compressionQuality) {
		return isColor
			? TextureCreationConfig.ForColorTexture(compressionQuality, name)
			: TextureCreationConfig.ForDataTexture(TextureDataType.LinearData, compressionQuality, name);
	}

	StreamingCase Case<T>(
		string name,
		BakedKind kind,
		Action<T, string> bake,
		string[] assets,
		Func<string[], T> syncFileLoad,
		Func<byte[][], T> syncDataLoad,
		Func<string[], TinyFfrAsyncOperation<T>> asyncFileLoad,
		Func<byte[][], TinyFfrAsyncOperation<T>> asyncDataLoad
	) {
		string[] Paths() => assets.Select(CommonTestAssets.FindAsset).ToArray();
		byte[][] ReadAll() => assets.Select(a => File.ReadAllBytes(CommonTestAssets.FindAsset(a))).ToArray();

		return new StreamingCase(
			name,
			kind,
			outPath => bake(syncFileLoad(Paths()), outPath),
			outPath => bake(syncDataLoad(ReadAll()), outPath),
			async outPath => bake(await Await(asyncFileLoad(Paths())), outPath),
			async outPath => {
				var data = ReadAll();
				var op = asyncDataLoad(data);
				foreach (var d in data) Array.Fill(d, ClobberByte);
				bake(await Await(op), outPath);
			}
		);
	}

	Task LoadBakedAndRebake(BakedKind kind, string bakedFilePath, bool asData, bool isAsync, string outPath) {
		switch (kind) {
			case BakedKind.Mesh:
				return LoadBakedAndRebake(bakedFilePath, asData, isAsync, outPath, Bake, p => L.LoadBakedMesh(p), d => L.LoadBakedMesh(d), p => L.LoadBakedMeshAsync(p), d => L.LoadBakedMeshAsync(d));
			case BakedKind.ResourceGroup:
				return LoadBakedAndRebake(bakedFilePath, asData, isAsync, outPath, Bake, p => L.LoadBakedResourceGroup(p), d => L.LoadBakedResourceGroup(d), p => L.LoadBakedResourceGroupAsync(p), d => L.LoadBakedResourceGroupAsync(d));
			case BakedKind.BundledAsset:
				return LoadBakedAndRebake(bakedFilePath, asData, isAsync, outPath, Bake, p => L.LoadBakedBundledAsset(p), d => L.LoadBakedBundledAsset(d), p => L.LoadBakedBundledAssetAsync(p), d => L.LoadBakedBundledAssetAsync(d));
			case BakedKind.Model:
				return LoadBakedAndRebake(bakedFilePath, asData, isAsync, outPath, BakeFirstModel, p => L.LoadBakedModel(p), d => L.LoadBakedModel(d), p => L.LoadBakedModelAsync(p), d => L.LoadBakedModelAsync(d));
			case BakedKind.Material:
				return LoadBakedAndRebake(bakedFilePath, asData, isAsync, outPath, BakeFirstMaterial, p => L.LoadBakedMaterial(p), d => L.LoadBakedMaterial(d), p => L.LoadBakedMaterialAsync(p), d => L.LoadBakedMaterialAsync(d));
			case BakedKind.Texture:
				return LoadBakedAndRebake(bakedFilePath, asData, isAsync, outPath, Bake, p => L.LoadBakedTexture(p), d => L.LoadBakedTexture(d), p => L.LoadBakedTextureAsync(p), d => L.LoadBakedTextureAsync(d));
			case BakedKind.Font:
				return LoadBakedAndRebake(bakedFilePath, asData, isAsync, outPath, Bake, p => L.LoadBakedFont(p), d => L.LoadBakedFont(d), p => L.LoadBakedFontAsync(p), d => L.LoadBakedFontAsync(d));
			case BakedKind.BackdropTexture:
				return LoadBakedAndRebake(bakedFilePath, asData, isAsync, outPath, DisposeWithoutBaking, p => L.LoadBakedBackdropTexture(p), d => L.LoadBakedBackdropTexture(d), p => L.LoadBakedBackdropTextureAsync(p), d => L.LoadBakedBackdropTextureAsync(d));
			default:
				throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
		}
	}

	async Task LoadBakedAndRebake<T>(
		string bakedFilePath,
		bool asData,
		bool isAsync,
		string outPath,
		Action<T, string> bake,
		Func<string, T> syncFileLoad,
		Func<byte[], T> syncDataLoad,
		Func<string, TinyFfrAsyncOperation<T>> asyncFileLoad,
		Func<byte[], TinyFfrAsyncOperation<T>> asyncDataLoad
	) {
		if (!asData) {
			bake(isAsync ? await Await(asyncFileLoad(bakedFilePath)) : syncFileLoad(bakedFilePath), outPath);
			return;
		}

		var data = File.ReadAllBytes(bakedFilePath);
		if (!isAsync) {
			bake(syncDataLoad(data), outPath);
			return;
		}
		var op = asyncDataLoad(data);
		Array.Fill(data, ClobberByte);
		bake(await Await(op), outPath);
	}

	void Bake(Mesh resource, string path) {
		using (resource) Bakery.Bake(resource, path);
		ReclaimGpuResources();
	}
	void Bake(ResourceGroup resource, string path) {
		using (resource) Bakery.Bake(resource, path);
		ReclaimGpuResources();
	}
	void Bake(ModelBundle resource, string path) {
		using (resource) Bakery.Bake(resource, path);
		ReclaimGpuResources();
	}
	void Bake(Texture resource, string path) {
		using (resource) Bakery.Bake(resource, path);
		ReclaimGpuResources();
	}
	void Bake(Font resource, string path) {
		using (resource) Bakery.Bake(resource, path);
		ReclaimGpuResources();
	}
	void Bake(BackdropTexture resource, string path) {
		using (resource) Bakery.Bake(resource, path);
		ReclaimGpuResources();
	}
	static int CountNonPlaceholderTextures(ModelBundle bundle) {
		var result = 0;
		foreach (var texture in bundle.Textures) {
			if (texture.Dimensions.Area > 1) ++result;
		}
		return result;
	}

	static void DisposeWithoutBaking(BackdropTexture resource, string path) => resource.Dispose();
	void BakeFirstModel(ModelBundle bundle, string path) {
		using (bundle) Bakery.Bake(bundle.Models[0], path);
		ReclaimGpuResources();
	}
	void BakeFirstModel(ResourceGroup group, string path) {
		using (group) Bakery.Bake(group.Models[0], path);
		ReclaimGpuResources();
	}
	void BakeFirstMaterial(ModelBundle bundle, string path) {
		using (bundle) Bakery.Bake(bundle.Materials[0], path);
		ReclaimGpuResources();
	}
	void BakeFirstMaterial(ResourceGroup group, string path) {
		using (group) Bakery.Bake(group.Materials[0], path);
		ReclaimGpuResources();
	}

	string BakedPath(string phase, StreamingCase c) => Path.Combine(_testDir, phase, c.Name + ".tinyffr");

	Task<T> Await<T>(TinyFfrAsyncOperation<T> op) => _factory.ApplicationLoopBuilder.RunTestLoopUntilCompleteAsync(op, AsyncTimeout);

	Task AwaitOperation(TinyFfrAsyncOperation op) => _factory.ApplicationLoopBuilder.RunTestLoopUntilCompleteAsync(op, AsyncTimeout);

	static async Task AssertThrowsAsync<TException>(Func<Task> action) where TException : Exception {
		try {
			await action();
		}
		catch (TException) {
			return;
		}
		Assert.Fail($"Expected {typeof(TException).Name} but nothing was thrown.");
	}

	Task RunCase(List<string> failures, string caseName, string stage, Action action) {
		return RunCase(failures, caseName, stage, () => {
			action();
			return Task.CompletedTask;
		});
	}

	async Task RunCase(List<string> failures, string caseName, string stage, Func<Task> action) {
		try {
			await action();
		}
		catch (Exception e) {
			failures.Add($"{caseName} [{stage}] threw {e}");
		}
#if TFFR_WEB
		await ReclaimMemoryAsync();
#endif
	}

	static void CompareFiles(List<string> failures, string description, string expectedPath, string actualPath) {
		if (!FilesMatch(expectedPath, actualPath, out var difference)) failures.Add($"{description}: baked files differ ({difference}).");
	}

	static bool FilesMatch(string expectedPath, string actualPath, out string difference) {
		var expected = File.ReadAllBytes(expectedPath);
		var actual = File.ReadAllBytes(actualPath);
		if (expected.AsSpan().SequenceEqual(actual)) {
			difference = "";
			return true;
		}
		difference = $"{expected.Length} vs {actual.Length} bytes, first difference at byte {expected.AsSpan().CommonPrefixLength(actual)}";
		return false;
	}
}
