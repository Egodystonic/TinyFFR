// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Egodystonic.TinyFFR;
using Egodystonic.TinyFFR.DearImGui;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.NoesisGui;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Testing.ModelViewer;
using Hexa.NET.ImGui;

namespace TinyFFR.Tests.Integrations.NoesisGui.ViewModels;

public sealed record SubAreaMode(string DisplayName, Orientation2D Anchor, XYPair<float> Dimensions) {
	public override string ToString() => DisplayName;
}

public sealed partial class MainViewModel : ObservableObject {
	const int MaxWindowEventLines = 10;
	readonly LocalTinyFfrFactory _factory;
	readonly Window _window;
	readonly ApplicationLoop _loop;
	readonly Queue<string> _windowEventLines = new();
	NoesisScene? _noesis;
	Renderer? _noesisRenderer;
	ImGuiScene? _imgui;
	Renderer? _imguiRenderer;
	WeaponCard? _weaponCard;
	RendererCompositor? _standaloneCompositor;
	ModelViewerScene? _viewer;
	bool _startInFlight;
	bool _hasDisplayedAModel;
	bool _advanceOneFrame;
	int _imguiClickCount;
	bool _imguiWantsKeyboard;
	string _imguiText = "";
	XYPair<int> _lastSurfaceDimensions;
	int _surfaceRecreationCount;
	long _statsWindowStart = Stopwatch.GetTimestamp();
	int _statsFrameCount;
	double _statsRenderMsTotal;
	double _statsRenderMsMax;

	public IReadOnlyList<string> ShadingStyleNames { get; } = Enum.GetNames<ViewerShadingStyle>();
	public IReadOnlyList<string> BackdropModeNames { get; } = Enum.GetNames<ViewerBackdropMode>();
	public IReadOnlyList<string> QualityNames { get; } = Enum.GetNames<BuiltInQualityConfiguration>();
	public IReadOnlyList<string> ThemeNames { get; } = NoesisTestSetup.ThemeNames;
	public IReadOnlyList<SubAreaMode> SubAreaModes { get; } = new[] {
		new SubAreaMode("Full window", Orientation2D.None, new(1f, 1f)),
		new SubAreaMode("Right 70%", Orientation2D.Right, new(0.7f, 1f)),
		new SubAreaMode("Centred 80%", Orientation2D.None, new(0.8f, 0.8f))
	};

	public NoesisScene? Noesis => _noesis;
	public ModelViewerScene? Viewer => _viewer;
	public WeaponCard? WeaponCard => _weaponCard;
	public int SurfaceRecreationCount => _surfaceRecreationCount;

	[ObservableProperty] public partial IReadOnlyList<ModelListEntry> CatalogItems { get; set; } = ModelCatalog.Build();
	[ObservableProperty] public partial ModelListEntry? SelectedModel { get; set; }
	[ObservableProperty] public partial bool IsRendering { get; set; }
	[ObservableProperty] public partial bool IsAwaitingFirstModel { get; set; }
	[ObservableProperty] public partial float LoadedModelCount { get; set; }
	[ObservableProperty] public partial float TotalModelCount { get; set; } = 1f;
	[ObservableProperty] public partial string LoadProgressText { get; set; } = "";
	[ObservableProperty] public partial string StatusText { get; set; } = "Not rendering.";
	[ObservableProperty] public partial string PerformanceText { get; set; } = "-- FPS";
	[ObservableProperty] public partial string ResourceListing { get; set; } = "";
	[ObservableProperty] public partial string NoesisDiagnostics { get; set; } = "";
	[ObservableProperty] public partial string WindowEventsText { get; set; } = "(none yet)";
	[ObservableProperty] public partial string NoesisText { get; set; } = "Type here: try Ctrl+A, Ctrl+C / Ctrl+V and holding Backspace.";
	[ObservableProperty] public partial string ClickCountText { get; set; } = "Clicked 0 times";
	[ObservableProperty] public partial bool Animate { get; set; } = true;
	[ObservableProperty] public partial float GpuSynchronizationFrameBufferCount { get; set; } = RendererCreationConfig.DefaultGpuSynchronizationFrameBufferCount;
	[ObservableProperty] public partial string GpuSynchronizationLabel { get; set; } = "";
	[ObservableProperty] public partial bool OverlayEnabled { get; set; } = true;
	[ObservableProperty] public partial bool ImGuiOverlayEnabled { get; set; }
	[ObservableProperty] public partial bool WeaponCardVisible { get; set; }
	[ObservableProperty] public partial bool NoesisPreferCpuRenderBuffer { get; set; }
	[ObservableProperty] public partial string SelectedThemeName { get; set; } = NoesisTestSetup.DefaultThemeName;
	[ObservableProperty] public partial SubAreaMode? SelectedSubAreaMode { get; set; }
	[ObservableProperty] public partial bool SpinX { get; set; }
	[ObservableProperty] public partial bool SpinY { get; set; }
	[ObservableProperty] public partial bool SpinZ { get; set; }
	[ObservableProperty] public partial string SelectedShadingStyleName { get; set; } = nameof(ViewerShadingStyle.Textured);
	[ObservableProperty] public partial bool RandomColorOpaque { get; set; } = true;
	[ObservableProperty] public partial float CameraLightBrightness { get; set; }
	[ObservableProperty] public partial bool SunEnabled { get; set; } = true;
	[ObservableProperty] public partial bool SunCastsShadows { get; set; } = true;
	[ObservableProperty] public partial float SunBrightness { get; set; } = 1f;
	[ObservableProperty] public partial string SelectedBackdropModeName { get; set; } = nameof(ViewerBackdropMode.Texture);
	[ObservableProperty] public partial float BackdropIntensity { get; set; } = 1f;
	[ObservableProperty] public partial string SelectedQualityName { get; set; } = nameof(BuiltInQualityConfiguration.High);
	[ObservableProperty] public partial int ClickCount { get; set; }

	public MainViewModel(LocalTinyFfrFactory factory, Window window, ApplicationLoop loop) {
		_factory = factory;
		_window = window;
		_loop = loop;
		SelectedSubAreaMode = SubAreaModes[0];
		UpdateGpuSynchronizationLabel();
	}

	public void AttachOverlays(NoesisScene noesis, Renderer noesisRenderer, ImGuiScene imgui, Renderer imguiRenderer, WeaponCard weaponCard) {
		_noesis = noesis;
		_noesisRenderer = noesisRenderer;
		_imgui = imgui;
		_imguiRenderer = imguiRenderer;
		_weaponCard = weaponCard;
		CreateStandaloneCompositor();
	}

	public void OnWindowEvent(WindowEvent windowEvent) {
		if (_noesis is { } noesis) {
			if (windowEvent.Type == WindowEventType.FocusLost) noesis.View.Deactivate();
			else if (windowEvent.Type == WindowEventType.FocusGained) noesis.View.Activate();
		}
		_windowEventLines.Enqueue($"{DateTime.Now:HH:mm:ss.fff} {windowEvent}");
		while (_windowEventLines.Count > MaxWindowEventLines) _windowEventLines.Dequeue();
		WindowEventsText = String.Join(System.Environment.NewLine, _windowEventLines);
	}

	ModelViewerScene? ActiveViewer => _viewer is { IsDisposed: false } viewer ? viewer : null;

	[RelayCommand]
	void ToggleRendering() {
		if (_viewer == null) _ = StartRenderingAsync();
		else StopRendering();
	}

	[RelayCommand]
	void RenderOnce() => _advanceOneFrame = true;

	[RelayCommand]
	void RandomizeColor() => ActiveViewer?.RandomizeColor(RandomColorOpaque);

	[RelayCommand]
	void ShiftLightHue() => ActiveViewer?.ShiftLightHue();

	[RelayCommand]
	void ClickMe() {
		++ClickCount;
		ClickCountText = $"Clicked {ClickCount} time{(ClickCount == 1 ? "" : "s")}";
	}

	public async Task StartRenderingAsync() {
		if (_startInFlight || _viewer != null || _noesisRenderer is not { } noesisRenderer || _imguiRenderer is not { } imguiRenderer) return;
		_startInFlight = true;
		try {
			var entries = ModelCatalog.Build();
			var selectableCount = 0;
			foreach (var entry in entries) {
				if (entry.FileName != null) ++selectableCount;
			}
			CatalogItems = entries;
			SelectedModel = null;
			LoadedModelCount = 0f;
			TotalModelCount = Math.Max(1, selectableCount);
			_hasDisplayedAModel = false;
			IsAwaitingFirstModel = true;
			UpdateLoadProgress(0, 0);

			DisposeStandaloneCompositor();
			var viewer = new ModelViewerScene(_factory, _window);
			_viewer = viewer;
			viewer.SetGpuSynchronizationFrameBufferCount((int) GpuSynchronizationFrameBufferCount);
			viewer.AttachUiOverlay(imguiRenderer, null, enabled: ImGuiOverlayEnabled);
			viewer.AttachUiOverlay(noesisRenderer, null, enabled: true);
			PushAllSettings(viewer);
			IsRendering = true;
			StatusText = "Rendering. Models are streaming in asynchronously.";

			await viewer.SetCompositeModeAsync(true);
			if (!ReferenceEquals(_viewer, viewer)) return;
			await viewer.LoadBackdropAsync();
			if (!ReferenceEquals(_viewer, viewer)) return;

			var loaded = 0;
			var failed = 0;
			foreach (var entry in entries) {
				if (entry.FileName == null) continue;
				_ = LoadEntryAsync(viewer, entry, () => UpdateLoadProgress(++loaded, failed), () => UpdateLoadProgress(loaded, ++failed));
			}
		}
		catch (Exception e) {
			StatusText = $"Failed to start rendering: {e.GetBaseException().Message}";
		}
		finally {
			_startInFlight = false;
		}
	}

	async Task LoadEntryAsync(ModelViewerScene viewer, ModelListEntry entry, Action onLoaded, Action onFailed) {
		try {
			await viewer.LoadModelAsync(entry.FileName!);
			if (viewer.IsDisposed || !ReferenceEquals(_viewer, viewer)) return;
			entry.IsLoaded = true;
			onLoaded();
			if (!_hasDisplayedAModel) {
				_hasDisplayedAModel = true;
				IsAwaitingFirstModel = false;
				SelectedModel = entry;
			}
		}
		catch (Exception e) {
			if (viewer.IsDisposed || !ReferenceEquals(_viewer, viewer)) return;
			entry.LoadFailed = true;
			onFailed();
			StatusText = $"Failed to load {entry.FileName}: {e.GetBaseException().Message}";
		}
	}

	void UpdateLoadProgress(int loaded, int failed) {
		LoadedModelCount = loaded;
		var total = (int) TotalModelCount;
		var pending = total - loaded - failed;
		if (pending <= 0 && failed == 0) LoadProgressText = $"All {total} models loaded.";
		else if (failed > 0) LoadProgressText = $"Loaded {loaded} of {total} ({failed} failed, {pending} pending)";
		else LoadProgressText = $"Loaded {loaded} of {total} ({pending} pending)";
	}

	public void StopRendering() {
		var viewer = _viewer;
		if (viewer == null) return;
		_viewer = null;
		_weaponCard?.Hide();
		viewer.Dispose();
		CreateStandaloneCompositor();
		IsRendering = false;
		IsAwaitingFirstModel = false;
		LoadedModelCount = 0f;
		LoadProgressText = "";
		ResourceListing = "";
		StatusText = "Not rendering (the UI overlays keep running on their own).";
		SelectedModel = null;
	}

	public void Shutdown() {
		var viewer = _viewer;
		_viewer = null;
		_weaponCard?.Hide();
		viewer?.Dispose();
		DisposeStandaloneCompositor();
	}

	void CreateStandaloneCompositor() {
		if (_standaloneCompositor != null || _noesisRenderer is not { } noesisRenderer || _imguiRenderer is not { } imguiRenderer) return;
		var compositor = _factory.RendererBuilder.CreateCompositor(_window);
		if (ImGuiOverlayEnabled) {
			compositor.Add(imguiRenderer, RenderCompositionType.Standard);
			compositor.Add(noesisRenderer, RenderCompositionType.RetainPreviousScenes);
		}
		else {
			compositor.Add(noesisRenderer, RenderCompositionType.Standard);
		}
		_standaloneCompositor = compositor;
	}

	void DisposeStandaloneCompositor() {
		_standaloneCompositor?.Dispose();
		_standaloneCompositor = null;
	}

	void PushAllSettings(ModelViewerScene viewer) {
		viewer.SetSpin(SpinX, SpinY, SpinZ);
		viewer.SetShadingStyle(Enum.Parse<ViewerShadingStyle>(SelectedShadingStyleName));
		viewer.SetCameraLightBrightness(CameraLightBrightness);
		viewer.SetSunEnabled(SunEnabled);
		viewer.SetSunCastsShadows(SunCastsShadows);
		viewer.SetSunBrightness(SunBrightness);
		viewer.SetBackdropMode(Enum.Parse<ViewerBackdropMode>(SelectedBackdropModeName));
		viewer.SetBackdropIntensity(BackdropIntensity);
		viewer.SetQuality(Enum.Parse<BuiltInQualityConfiguration>(SelectedQualityName));
		viewer.SetOverlayEnabled(OverlayEnabled);
	}

	public void Tick(TimeSpan deltaTime) {
		if (_noesis is not { } noesis || _noesisRenderer is not { } noesisRenderer || _imgui is not { } imgui || _imguiRenderer is not { } imguiRenderer) return;
		var dt = (float) deltaTime.TotalSeconds;
		var input = _loop.Input;
		var kbm = input.KeyboardAndMouse;

		noesis.Update(dt, _loop, noesisRenderer, acceptMouseInput: true, acceptKeyboardInput: !_imguiWantsKeyboard);

		var imguiWantsMouse = false;
		var imguiWantsText = false;
		_imguiWantsKeyboard = false;
		if (ImGuiOverlayEnabled) {
			imgui.BeginFrame(dt, _loop, _window, imguiRenderer, acceptMouseInput: !noesis.WantsMouseInput, acceptKeyboardInput: !noesis.WantsTextInput);
			DrawImGui(noesis, imguiRenderer);
			imgui.EndFrame();
			var io = ImGui.GetIO();
			imguiWantsMouse = io.WantCaptureMouse;
			_imguiWantsKeyboard = io.WantCaptureKeyboard;
			imguiWantsText = io.WantTextInput;
		}

		var wantsText = imguiWantsText || noesis.WantsTextInput;
		if (!wantsText && !_imguiWantsKeyboard && kbm.KeyWasPressedThisIteration(KeyboardOrMouseKey.C)) WeaponCardVisible = !WeaponCardVisible;
		if (_loop.EnableInputTextTranscription != wantsText) _loop.EnableInputTextTranscription = wantsText;
		if (noesis.SurfaceDimensions != _lastSurfaceDimensions) {
			_lastSurfaceDimensions = noesis.SurfaceDimensions;
			++_surfaceRecreationCount;
		}

		var renderStart = Stopwatch.GetTimestamp();
		if (ActiveViewer is { } viewer) {
			var uiWantsMouse = imguiWantsMouse || noesis.WantsMouseInput;
			var animate = Animate || _advanceOneFrame;
			_advanceOneFrame = false;
			viewer.Tick(animate ? dt : 0f, kbm, acceptInput: !uiWantsMouse);
			if (!uiWantsMouse && kbm.KeyWasPressedThisIteration(KeyboardOrMouseKey.MouseRight)) StatusText = viewer.PickAt(kbm.MouseCursorPosition);
			_weaponCard?.Tick(dt);
			viewer.Render();
		}
		else {
			_standaloneCompositor?.RenderAll();
		}
		RecordFrame(Stopwatch.GetElapsedTime(renderStart).TotalMilliseconds, noesis, noesisRenderer);
	}

	void DrawImGui(NoesisScene noesis, Renderer imguiRenderer) {
		ImGui.ShowDemoWindow();
		if (ImGui.Begin("TinyFFR Noesis host")) {
			ImGui.Text($"Target pixels: {imguiRenderer.GetRenderTargetPixelDimensions()}");
			ImGui.Text($"Target logical: {imguiRenderer.GetRenderTargetLogicalDimensions()}");
			ImGui.Text($"Noesis frame path: {DescribeNoesisPath(noesis)}");
			ImGui.Text($"ImGui WantCaptureMouse: {ImGui.GetIO().WantCaptureMouse}, Noesis WantsMouseInput: {noesis.WantsMouseInput}");
			if (ImGui.Button("Click me")) ++_imguiClickCount;
			ImGui.SameLine();
			ImGui.Text($"Clicked {_imguiClickCount} times");
			ImGui.InputText("Text", ref _imguiText, 256);
		}
		ImGui.End();
	}

	static string DescribeNoesisPath(NoesisScene noesis) => noesis.IsUsingGpuSharedFrames ? "GPU shared frames" : $"CPU-copied frames ({noesis.GpuSharedFramesUnavailableReason ?? "unknown reason"})";

	void RecordFrame(double renderMs, NoesisScene noesis, Renderer noesisRenderer) {
		++_statsFrameCount;
		_statsRenderMsTotal += renderMs;
		if (renderMs > _statsRenderMsMax) _statsRenderMsMax = renderMs;
		var seconds = Stopwatch.GetElapsedTime(_statsWindowStart).TotalSeconds;
		if (seconds < 0.5d) return;

		var stats = noesis.View.GetStats();
		PerformanceText = $"{_statsFrameCount / seconds:F1} FPS | render avg {_statsRenderMsTotal / _statsFrameCount:F2} ms, max {_statsRenderMsMax:F2} ms | Noesis update {stats.UpdateTime:F2} ms, render {stats.RenderTime:F2} ms, {stats.Triangles} tris, {stats.Draws} draws";
		var pixels = noesisRenderer.GetRenderTargetPixelDimensions();
		var logical = noesisRenderer.GetRenderTargetLogicalDimensions();
		NoesisDiagnostics = $"Path: {DescribeNoesisPath(noesis)}{System.Environment.NewLine}"
			+ $"Target: {pixels} px, {logical} logical (scale {(logical.X > 0 ? pixels.X / (float) logical.X : 1f):F2}){System.Environment.NewLine}"
			+ $"Surface: {noesis.SurfaceDimensions} (created {_surfaceRecreationCount}x){System.Environment.NewLine}"
			+ $"WantsMouseInput: {noesis.WantsMouseInput}, WantsTextInput: {noesis.WantsTextInput}{System.Environment.NewLine}"
			+ $"Licence: {(NoesisTestSetup.IsLicensed ? "set from environment" : $"trial (set {NoesisTestSetup.LicenseNameVariable} / {NoesisTestSetup.LicenseKeyVariable}; trial views stop rendering after 10 minutes)")}";
		if (ActiveViewer is { } viewer && ResourceListing != viewer.ResourceListing) ResourceListing = viewer.ResourceListing;

		_statsWindowStart = Stopwatch.GetTimestamp();
		_statsFrameCount = 0;
		_statsRenderMsTotal = 0d;
		_statsRenderMsMax = 0d;
	}

	void UpdateGpuSynchronizationLabel() => GpuSynchronizationLabel = $"GPU synchronization frame buffer count: {(int) GpuSynchronizationFrameBufferCount}";

	partial void OnSelectedModelChanged(ModelListEntry? value) {
		if (value is { IsHeader: true }) {
			SelectedModel = null;
			return;
		}
		if (value?.FileName is not { } fileName || ActiveViewer is not { } viewer || !viewer.IsModelLoaded(fileName)) return;
		StatusText = viewer.DisplayModel(fileName);
		ResourceListing = viewer.ResourceListing;
		RefreshWeaponCard();
	}

	void RefreshWeaponCard() {
		if (_weaponCard is not { } card) return;
		if (WeaponCardVisible && ActiveViewer is { DisplayedModelBounds: { } bounds } viewer) card.Show(viewer.Scene, viewer.Camera, bounds);
		else card.Hide();
	}

	partial void OnWeaponCardVisibleChanged(bool value) {
		RefreshWeaponCard();
		if (!value) StatusText = "Weapon item card hidden.";
		else if (_weaponCard is { IsVisible: true }) StatusText = "Showing a weapon item card in-world: a NoesisGUI view rendered in to a RenderOutputBuffer, shown on a camera-locked quad beside the model.";
		else StatusText = "The weapon item card will appear beside the model once one is displayed.";
	}

	partial void OnGpuSynchronizationFrameBufferCountChanged(float value) {
		UpdateGpuSynchronizationLabel();
		if (ActiveViewer is not { } viewer) return;
		try {
			viewer.SetGpuSynchronizationFrameBufferCount((int) value);
			StatusText = $"Main renderer recreated with GPU synchronization frame buffer count {(int) value}.";
		}
		catch (Exception e) {
			StatusText = $"Failed to change GPU synchronization frame buffer count: {e.GetBaseException().Message}";
		}
	}

	partial void OnImGuiOverlayEnabledChanged(bool value) {
		if (_imguiRenderer is not { } imguiRenderer) return;
		if (ActiveViewer is { } viewer) viewer.SetUiOverlayEnabled(imguiRenderer, value);
		if (_standaloneCompositor == null) return;
		DisposeStandaloneCompositor();
		CreateStandaloneCompositor();
	}

	partial void OnNoesisPreferCpuRenderBufferChanged(bool value) {
		if (_noesis is { } noesis) noesis.PreferCpuRenderBuffer = value;
	}

	partial void OnSelectedThemeNameChanged(string value) => NoesisTestSetup.ApplyTheme(value);

	partial void OnSelectedSubAreaModeChanged(SubAreaMode? value) {
		if (value is null || _noesisRenderer is not { } noesisRenderer) return;
		noesisRenderer.SetRenderSubAreaFraction(value.Anchor, XYPair<float>.Zero, value.Dimensions);
	}

	partial void OnSpinXChanged(bool value) => ActiveViewer?.SetSpin(SpinX, SpinY, SpinZ);
	partial void OnSpinYChanged(bool value) => ActiveViewer?.SetSpin(SpinX, SpinY, SpinZ);
	partial void OnSpinZChanged(bool value) => ActiveViewer?.SetSpin(SpinX, SpinY, SpinZ);
	partial void OnSelectedShadingStyleNameChanged(string value) => ActiveViewer?.SetShadingStyle(Enum.Parse<ViewerShadingStyle>(value));
	partial void OnCameraLightBrightnessChanged(float value) => ActiveViewer?.SetCameraLightBrightness(value);
	partial void OnSunEnabledChanged(bool value) => ActiveViewer?.SetSunEnabled(value);
	partial void OnSunCastsShadowsChanged(bool value) => ActiveViewer?.SetSunCastsShadows(value);
	partial void OnSunBrightnessChanged(float value) => ActiveViewer?.SetSunBrightness(value);
	partial void OnSelectedBackdropModeNameChanged(string value) => ActiveViewer?.SetBackdropMode(Enum.Parse<ViewerBackdropMode>(value));
	partial void OnBackdropIntensityChanged(float value) => ActiveViewer?.SetBackdropIntensity(value);
	partial void OnSelectedQualityNameChanged(string value) => ActiveViewer?.SetQuality(Enum.Parse<BuiltInQualityConfiguration>(value));
	partial void OnOverlayEnabledChanged(bool value) => ActiveViewer?.SetOverlayEnabled(value);
}
