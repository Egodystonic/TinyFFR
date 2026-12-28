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
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.World;
using Egodystonic.TinyFFR.Testing;

namespace Egodystonic.TinyFFR;

[TestFixture, Explicit]
class LocalViewportAnchoringTest {
	Orientation2D _anchoring;
	int _lastAnchoringIndex;
	XYPair<int> _offsetPx;
	XYPair<float> _offsetFrac;
	XYPair<int> _sizePx;
	XYPair<float> _sizeFrac;
	bool _useFractional;
	
	[SetUp]
	public void SetUpTest() {
		_anchoring = Orientation2D.None;
		_lastAnchoringIndex = -1;
		_offsetPx = XYPair<int>.Zero;
		_offsetFrac = XYPair<float>.Zero;
		_sizePx = XYPair<int>.One * 400;
		_sizeFrac = XYPair<float>.One * 0.5f;
		_useFractional = false;
	}

	[TearDown]
	public void TearDownTest() { }
	
	string BuildWindowString() {
		if (_useFractional) return $"Anchoring: {_anchoring} // Offset: {(_offsetFrac * 100f):N0} % // Size: {(_sizeFrac * 100f):N0} %";
		else return $"Anchoring: {_anchoring} // Offset: {_offsetPx} px // Size: {_sizePx} px";
	}
	
	void SetRendererSubArea(Renderer r) {
		if (_useFractional) {
			r.SetRenderSubAreaFraction(_anchoring, _offsetFrac, _sizeFrac);
		}
		else {
			r.SetRenderSubAreaPixels(_anchoring, _offsetPx, _sizePx);
		}
	}
	
	[Test]
	public async Task Execute() {
		using var factory = new LocalTinyFfrFactory();
		var display = factory.DisplayDiscoverer.Primary!.Value;
		using var window = factory.WindowBuilder.CreateWindow(display);
		using var camera = factory.CameraBuilder.CreateCamera(Location.Origin);
		using var scene = factory.SceneBuilder.CreateScene(BuiltInSceneBackdrop.Clouds);
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, window);
		
		void AdjustSizeX(ILatestKeyboardAndMouseInputRetriever kbm, KeyboardOrMouseKey keyToTest, float dt) {
			if (!kbm.KeyIsCurrentlyDown(keyToTest)) return;
			
			if (_useFractional) _sizeFrac = _sizeFrac with { X = _sizeFrac.X + dt * 0.2f };
			else _sizePx = _sizePx with { X = _sizePx.X + (int) (dt * 400f) };
			
			window.SetTitle(BuildWindowString());
			SetRendererSubArea(renderer);
		}
		void AdjustSizeY(ILatestKeyboardAndMouseInputRetriever kbm, KeyboardOrMouseKey keyToTest, float dt) {
			if (!kbm.KeyIsCurrentlyDown(keyToTest)) return;
			
			if (_useFractional) _sizeFrac = _sizeFrac with { Y = _sizeFrac.Y + dt * 0.2f };
			else _sizePx = _sizePx with { Y = _sizePx.Y + (int) (dt * 400f) };
			
			window.SetTitle(BuildWindowString());
			SetRendererSubArea(renderer);
		}
		void AdjustOffsetX(ILatestKeyboardAndMouseInputRetriever kbm, KeyboardOrMouseKey keyToTest, float dt) {
			if (!kbm.KeyIsCurrentlyDown(keyToTest)) return;
			
			if (_useFractional) _offsetFrac = _offsetFrac with { X = _offsetFrac.X + dt * 0.2f };
			else _offsetPx = _offsetPx with { X = _offsetPx.X + (int) (dt * 400f) };
			
			window.SetTitle(BuildWindowString());
			SetRendererSubArea(renderer);
		}
		void AdjustOffsetY(ILatestKeyboardAndMouseInputRetriever kbm, KeyboardOrMouseKey keyToTest, float dt) {
			if (!kbm.KeyIsCurrentlyDown(keyToTest)) return;
			
			if (_useFractional) _offsetFrac = _offsetFrac with { Y = _offsetFrac.Y + dt * 0.2f };
			else _offsetPx = _offsetPx with { Y = _offsetPx.Y + (int) (dt * 400f) };
			
			window.SetTitle(BuildWindowString());
			SetRendererSubArea(renderer);
		}
		
		window.SetTitle(BuildWindowString());
		SetRendererSubArea(renderer);

		await factory.ApplicationLoopBuilder.RunTestLoopAsync((frameTime, loop) => {
			var dt = frameTime.AsDeltaTime();
			var kbm = loop.Input.KeyboardAndMouse;
			
			if (kbm.KeyWasPressedThisIteration(KeyboardOrMouseKey.A)) {
				++_lastAnchoringIndex;
				if (_lastAnchoringIndex == OrientationUtils.All2DOrientations.Length) _lastAnchoringIndex = -1;
				_anchoring = _lastAnchoringIndex < 0 ? Orientation2D.None : OrientationUtils.All2DOrientations[_lastAnchoringIndex];
				
				_offsetPx = XYPair<int>.Zero;
				_offsetFrac = XYPair<float>.Zero;
				_sizePx = XYPair<int>.One * 400;
				_sizeFrac = XYPair<float>.One * 0.5f;
				
				window.SetTitle(BuildWindowString());
				SetRendererSubArea(renderer);
			}
			if (kbm.KeyWasPressedThisIteration(KeyboardOrMouseKey.F)) {
				_useFractional = !_useFractional;
				window.SetTitle(BuildWindowString());
				SetRendererSubArea(renderer);
			}
			
			AdjustOffsetY(kbm, KeyboardOrMouseKey.ArrowUp, dt);
			AdjustOffsetY(kbm, KeyboardOrMouseKey.ArrowDown, -dt);
			AdjustOffsetX(kbm, KeyboardOrMouseKey.ArrowRight, dt);
			AdjustOffsetX(kbm, KeyboardOrMouseKey.ArrowLeft, -dt);
			
			AdjustSizeY(kbm, KeyboardOrMouseKey.PageUp, dt);
			AdjustSizeY(kbm, KeyboardOrMouseKey.PageDown, -dt);
			AdjustSizeX(kbm, KeyboardOrMouseKey.Home, dt);
			AdjustSizeX(kbm, KeyboardOrMouseKey.End, -dt);
			
			camera.RotateBy(360f % Direction.Down * dt);
			renderer.Render();

			return !loop.Input.UserQuitRequested && !kbm.KeyWasPressedThisIteration(KeyboardOrMouseKey.Escape);
		});
	}
}