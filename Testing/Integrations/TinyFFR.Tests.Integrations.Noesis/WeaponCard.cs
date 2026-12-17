// Created on 2026-12-17 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Numerics;
using Egodystonic.TinyFFR;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.NoesisGui;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.World;

namespace TinyFFR.Tests.Integrations.NoesisGui;

public sealed class WeaponCard : IDisposable {
	public static readonly XYPair<int> BufferDimensions = (480, 672);
	const float ScreenHeightFraction = 0.42f;
	const float GapScreenWidthFraction = 0.04f;
	const float EdgeMarginScreenWidthFraction = 0.05f;
	const float MinimumDepthFraction = 0.3f;
	const float ViewerFloorHeight = 0f;
	const float PopInSeconds = 0.3f;
	readonly NoesisScene _scene;
	readonly RenderOutputBuffer _buffer;
	readonly Renderer _renderer;
	readonly Texture _texture;
	readonly Material _material;
	readonly QuadMesh _quadMesh;
	readonly CameraLockedQuadInstance _instance;
	Scene? _hostScene;
	XYPair<float> _fullSize;
	float _secondsSinceShown;
	bool _isDisposed;

	public bool IsVisible => _hostScene != null;
	public NoesisScene NoesisScene => _scene;
	public RenderOutputBuffer Buffer => _buffer;
	public Renderer Renderer => _renderer;
	public CameraLockedQuadInstance Instance => _instance;

	public WeaponCard(LocalTinyFfrFactory factory) {
		var view = NoesisTestSetup.CreateViewFromResource("WeaponCard.xaml", null);
		_scene = factory.SceneBuilder.CreateNoesisScene(factory, view, new NoesisSceneCreationConfig { AutoManageTextInputTranscription = false, Name = "Weapon Card UI" });
		_buffer = factory.RendererBuilder.CreateRenderOutputBuffer(new RenderOutputBufferCreationConfig { TextureDimensions = BufferDimensions, IncludeDepthBuffer = false, Name = "Weapon Card" });
		_renderer = factory.RendererBuilder.CreateRenderer(_scene, _buffer, "Weapon Card");
		_texture = _buffer.CreateDynamicTexture();
		_material = factory.MaterialBuilder.CreateLightingIgnoringMaterial(new LightingIgnoringMaterialCreationConfig {
			ColorMap = _texture,
			ColorMapEncoding = LightingIgnoringMaterialColorMapEncoding.DisplayEncodedWithAlphaBlending,
			Name = "Weapon Card"
		});
		_quadMesh = factory.MeshBuilder.CreateQuad();
		_instance = factory.ObjectBuilder.CreateCameraLockedQuadInstance(
			_quadMesh,
			_material,
			lockedUprightDirection: Direction.Up,
			positionAnchor: Orientation2D.DownLeft,
			scalingMode: CameraLockedScalingMode.Standard,
			lockStyle: CameraLockStyle.FaceCameraPlane,
			name: "Weapon Card"
		);
	}

	public void Show(Scene scene, Camera camera, PositionedCuboid modelBounds) {
		Hide();
		var viewDirection = camera.ViewDirection;
		var sideDirection = viewDirection.Cross(Direction.Up);
		if (sideDirection == Direction.None) sideDirection = Direction.Right;
		var halfExtents = new Vector3(modelBounds.HalfWidth, modelBounds.HalfHeight, modelBounds.HalfDepth);
		var viewExtent = Vector3.Dot(Vector3.Abs(viewDirection.ToVector3()), halfExtents);
		var sideExtent = Vector3.Dot(Vector3.Abs(sideDirection.ToVector3()), halfExtents);
		var centreDepth = Vector3.Dot((modelBounds.Position - camera.Position).ToVector3(), viewDirection.ToVector3());
		var cardDepth = Single.Max(centreDepth - viewExtent, centreDepth * MinimumDepthFraction);

		var visibleHalfHeight = cardDepth * MathF.Tan(camera.VerticalFieldOfView.Radians * 0.5f);
		var visibleHalfWidth = visibleHalfHeight * camera.AspectRatio;
		var height = visibleHalfHeight * 2f * ScreenHeightFraction;
		var width = height * BufferDimensions.X / BufferDimensions.Y;
		_fullSize = new XYPair<float>(width, height);
		var sideOffset = Single.Min(sideExtent + visibleHalfWidth * 2f * GapScreenWidthFraction, visibleHalfWidth * (1f - EdgeMarginScreenWidthFraction * 2f) - width);
		var anchor = modelBounds.Position + viewDirection * -(centreDepth - cardDepth) + sideDirection * sideOffset;
		var lowestBottom = Single.Max(modelBounds.Position.Y - modelBounds.HalfHeight, ViewerFloorHeight);
		_instance.Position = new Location(anchor.X, Single.Max(anchor.Y - height * 0.5f, lowestBottom), anchor.Z);
		_secondsSinceShown = 0f;
		ApplyPopInScaling();
		scene.Add(_instance);
		_hostScene = scene;
	}

	public void Hide() {
		if (_hostScene is not { } hostScene) return;
		hostScene.Remove(_instance);
		_hostScene = null;
	}

	public void Tick(float deltaTime) {
		if (!IsVisible) return;
		_secondsSinceShown += deltaTime;
		ApplyPopInScaling();
		_scene.Update(deltaTime, _renderer);
		_renderer.Render();
	}

	void ApplyPopInScaling() {
		const float Overshoot = 1.70158f;
		var t = Single.Clamp(_secondsSinceShown / PopInSeconds, 0f, 1f) - 1f;
		var scale = 1f + (Overshoot + 1f) * t * t * t + Overshoot * t * t;
		_instance.Scaling = _fullSize * Single.Max(scale, 0.01f);
	}

	public void Dispose() {
		if (_isDisposed) return;
		_isDisposed = true;
		Hide();
		_instance.Dispose();
		_quadMesh.Dispose();
		_material.Dispose();
		_texture.Dispose();
		_renderer.Dispose();
		_buffer.Dispose();
		_scene.Dispose();
	}
}
