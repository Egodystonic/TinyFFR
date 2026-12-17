// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Diagnostics;
using System.IO;
using Egodystonic.TinyFFR;
using Egodystonic.TinyFFR.DearImGui;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.NoesisGui;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.World;
using TinyFFR.Tests.Integrations.NoesisGui.ViewModels;

namespace TinyFFR.Tests.Integrations.NoesisGui;

static class NoesisTestApp {
	public static int Run(bool smokeTest) {
		using var factory = new LocalTinyFfrFactory();
		var display = factory.DisplayDiscoverer.Primary ?? throw new InvalidOperationException("No display is connected.");
		using var window = factory.WindowBuilder.CreateWindow(display, title: "TinyFFR NoesisGUI Integration Test", size: (1600, 900));
		using var loop = factory.ApplicationLoopBuilder.CreateLoop();

		var viewModel = new MainViewModel(factory, window, loop);
		NoesisTestSetup.UseTheme(viewModel.SelectedThemeName);
		var view = NoesisTestSetup.CreateViewFromResource("MainView.xaml", viewModel);
		using var noesis = factory.SceneBuilder.CreateNoesisScene(factory, view, new NoesisSceneCreationConfig { AutoManageTextInputTranscription = false, Name = "Noesis Test UI" });
		using var noesisRenderer = factory.RendererBuilder.CreateRenderer(noesis, window, "Noesis Overlay");
		using var imgui = factory.SceneBuilder.CreateImGuiScene(factory, new ImGuiSceneCreationConfig { AutoManageTextInputTranscription = false });
		using var imguiRenderer = factory.RendererBuilder.CreateRenderer(imgui, window, "ImGui Overlay");
		using var weaponCard = new WeaponCard(factory);

		viewModel.AttachOverlays(noesis, noesisRenderer, imgui, imguiRenderer, weaponCard);
		window.SetEventHandler((_, e) => viewModel.OnWindowEvent(e));
		_ = viewModel.StartRenderingAsync();

		var smoke = smokeTest ? new SmokeScript(viewModel, noesisRenderer) : null;
		try {
			while (!loop.Input.UserQuitRequested) {
				var dt = loop.IterateOnce();
				viewModel.Tick(dt);
				if (smoke != null && smoke.Step()) break;
			}
		}
		finally {
			window.ClearEventHandler();
			viewModel.Shutdown();
		}
		return smoke?.Failures > 0 ? 1 : 0;
	}

	sealed class SmokeScript {
		const double FirstModelTimeoutSeconds = 90d;
		const double AllModelsTimeoutSeconds = 180d;
		const string SmokeLightThemeName = "LightRed";
		readonly MainViewModel _viewModel;
		readonly Renderer _noesisRenderer;
		readonly Stopwatch _stageTimer = Stopwatch.StartNew();
		int _stage;
		int _framesInStage;

		public int Failures { get; private set; }

		public SmokeScript(MainViewModel viewModel, Renderer noesisRenderer) {
			_viewModel = viewModel;
			_noesisRenderer = noesisRenderer;
		}

		void Expect(bool condition, string description, string detail = "") {
			Console.WriteLine($"  [{(condition ? "PASS" : "FAIL")}] {description}{(condition || detail.Length == 0 ? "" : " (" + detail + ")")}");
			if (!condition) ++Failures;
		}

		void NextStage() {
			++_stage;
			_framesInStage = 0;
			_stageTimer.Restart();
		}

		public bool Step() {
			++_framesInStage;
			var noesis = _viewModel.Noesis!;
			var viewport = _noesisRenderer.GetRenderTargetPixelDimensions();
			switch (_stage) {
				case 0:
					if (_viewModel.IsAwaitingFirstModel && _stageTimer.Elapsed.TotalSeconds < FirstModelTimeoutSeconds) return false;
					Expect(!_viewModel.IsAwaitingFirstModel, "first model loaded and displayed", _viewModel.StatusText);
					Expect(_viewModel.Viewer?.ActiveCompositor != null, "viewer is compositing the Noesis and ImGui overlays");
					Expect(noesis.SurfaceDimensions == viewport, "Noesis surface covers the whole window", $"{noesis.SurfaceDimensions} vs {viewport}");
					Expect(noesis.IsUsingGpuSharedFrames, "Noesis uses GPU-shared frames", noesis.GpuSharedFramesUnavailableReason ?? "");
					CaptureNoesisLayer("noesis_smoke_ui.bmp");
					_viewModel.NoesisPreferCpuRenderBuffer = true;
					NextStage();
					return false;
				case 1:
					if (_framesInStage < 10) return false;
					Expect(!noesis.IsUsingGpuSharedFrames, "switched to CPU-copied frames");
					_viewModel.NoesisPreferCpuRenderBuffer = false;
					NextStage();
					return false;
				case 2:
					if (_framesInStage < 10) return false;
					Expect(noesis.IsUsingGpuSharedFrames, "switched back to GPU-shared frames", noesis.GpuSharedFramesUnavailableReason ?? "");
					_viewModel.SelectedSubAreaMode = _viewModel.SubAreaModes[1];
					NextStage();
					return false;
				case 3:
					if (_framesInStage < 10) return false;
					Expect(Math.Abs(noesis.SurfaceDimensions.X - (int) (viewport.X * 0.7f)) <= 2 && noesis.SurfaceDimensions.Y == viewport.Y, "Noesis surface follows the sub-area", noesis.SurfaceDimensions.ToString());
					CaptureNoesisLayer("noesis_smoke_subarea.bmp");
					_viewModel.SelectedSubAreaMode = _viewModel.SubAreaModes[0];
					_viewModel.SelectedThemeName = SmokeLightThemeName;
					NextStage();
					return false;
				case 4:
					if (_framesInStage < 10) return false;
					CaptureNoesisLayer("noesis_smoke_light_theme.bmp");
					_viewModel.SelectedThemeName = NoesisTestSetup.DefaultThemeName;
					_viewModel.ImGuiOverlayEnabled = true;
					NextStage();
					return false;
				case 5:
					if (_viewModel.LoadedModelCount < _viewModel.TotalModelCount && _stageTimer.Elapsed.TotalSeconds < AllModelsTimeoutSeconds) return false;
					Expect(_viewModel.LoadedModelCount >= _viewModel.TotalModelCount, "every model finished streaming in", _viewModel.LoadProgressText);
					_viewModel.WeaponCardVisible = true;
					NextStage();
					return false;
				case 6:
					if (_stageTimer.Elapsed.TotalSeconds < 3d) return false;
					Expect(_viewModel.Viewer is { } viewer && _viewModel.ImGuiOverlayEnabled, "ImGui overlay runs alongside Noesis");
					Expect(_viewModel.WeaponCard is { IsVisible: true }, "weapon item card is shown in-world");
					Console.WriteLine($"  Frame rate with every layer enabled: {_framesInStage / _stageTimer.Elapsed.TotalSeconds:F1} FPS");
					CaptureWeaponCard("noesis_smoke_weapon_card.bmp");
					_viewModel.ToggleRenderingCommand.Execute(null);
					NextStage();
					return false;
				case 7:
					if (_framesInStage < 20) return false;
					Expect(_viewModel.Viewer == null && !_viewModel.IsRendering, "rendering stopped while the overlays keep running");
					Expect(_viewModel.WeaponCard is { IsVisible: false }, "weapon item card is hidden while rendering is stopped");
					_viewModel.ToggleRenderingCommand.Execute(null);
					NextStage();
					return false;
				case 8:
					if (_viewModel.Viewer?.ActiveCompositor == null && _stageTimer.Elapsed.TotalSeconds < 30d) return false;
					Expect(_viewModel.Viewer?.ActiveCompositor != null, "rendering restarted with the overlays re-attached");
					NextStage();
					return false;
				case 9:
					if (_viewModel.WeaponCard is { IsVisible: false } && _stageTimer.Elapsed.TotalSeconds < FirstModelTimeoutSeconds) return false;
					Expect(_viewModel.WeaponCard is { IsVisible: true }, "weapon item card is shown again once the first model is re-displayed");
					_viewModel.WeaponCardVisible = false;
					Expect(_viewModel.WeaponCard is { IsVisible: false }, "weapon item card can be hidden again");
					Console.WriteLine(Failures == 0 ? "NOESIS SMOKE TEST: ALL PASSED" : $"NOESIS SMOKE TEST: {Failures} FAILURE(S)");
					return true;
				default:
					return true;
			}
		}

		void CaptureWeaponCard(string fileName) {
			if (_viewModel.WeaponCard is not { } card) return;
			var path = Path.Combine(Path.GetTempPath(), fileName);
			try {
				card.Renderer.CaptureScreenshot(path);
				Console.WriteLine($"  Captured the weapon item card to {path}");
			}
			catch (Exception e) {
				Console.WriteLine($"  Could not capture the weapon item card: {e.Message}");
			}
		}

		void CaptureNoesisLayer(string fileName) {
			var path = Path.Combine(Path.GetTempPath(), fileName);
			try {
				_noesisRenderer.CaptureScreenshot(path);
				Console.WriteLine($"  Captured the Noesis layer to {path}");
			}
			catch (Exception e) {
				Console.WriteLine($"  Could not capture the Noesis layer: {e.Message}");
			}
		}
	}
}
