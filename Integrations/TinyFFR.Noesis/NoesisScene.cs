// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.NoesisGui.Gpu;
using Egodystonic.TinyFFR.NoesisGui.Input;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.World;

namespace Egodystonic.TinyFFR.NoesisGui;

public sealed class NoesisScene : IDisposable {
	const string DefaultName = "Noesis UI";
	const string SurfacesUnsupportedReason = "importable render surfaces are not supported by the current rendering backend or GPU";
	const string CpuCopyRequestedReason = "CPU-copied frames were requested via PreferCpuRenderBuffer";
	readonly ITinyFfrFactory _factory;
	readonly CanvasScene _canvas;
	readonly INoesisGpuDevice _device;
	readonly Noesis.Renderer _noesisRenderer;
	readonly Noesis.FrameworkElement? _content;
	readonly NoesisInputPump _inputPump;
	readonly string _name;
	readonly bool _manageCursor;
	readonly bool _manageClipboard;
	readonly bool _autoManageTextInputTranscription;
	readonly string? _surfacesUnavailableReason;
	NoesisFrameSlot? _current;
	NoesisFrameSlot? _pending;
	CanvasImage? _image;
	MouseCursorStyle _requestedCursorStyle = MouseCursorStyle.Arrow;
	MouseCursorStyle? _appliedCursorStyle;
	Renderer? _lastCursorRenderer;
	XYPair<int> _viewSize;
	float _viewScale;
	double _totalSeconds;
	bool _renderTreeDirty = true;
	bool _hitTestInvalidated = true;
	bool _preferCpuRenderBuffer;
	bool _wantsTextInput;
	string? _runtimeGpuFailureReason;
	string? _lastReportedFallbackReason;
	bool _isDisposed;

	public Noesis.View View { get; }
	public Scene UnderlyingScene => _canvas.UnderlyingScene;
	public Camera Camera => _canvas.Camera;
	internal CanvasScene Canvas => _canvas;
	public bool IsDisposed => _isDisposed;
	public bool WantsMouseInput => !_isDisposed && _inputPump.WantsMouseInput;
	public bool WantsTextInput => !_isDisposed && _wantsTextInput;
	public XYPair<int> SurfaceDimensions => (_current ?? _pending)?.Dimensions ?? XYPair<int>.Zero;
	public bool IsUsingGpuSharedFrames => (_current ?? _pending)?.IsGpu == true;
	public string? GpuSharedFramesUnavailableReason => IsUsingGpuSharedFrames ? null : CurrentGpuUnavailableReason;
	public bool PreferCpuRenderBuffer {
		get => _preferCpuRenderBuffer;
		set {
			if (_preferCpuRenderBuffer == value) return;
			_preferCpuRenderBuffer = value;
			if (!value) {
				_runtimeGpuFailureReason = null;
				_lastReportedFallbackReason = null;
			}
		}
	}

	string? CurrentGpuUnavailableReason => _preferCpuRenderBuffer ? CpuCopyRequestedReason : (_device.SharedFramesUnavailableReason ?? _runtimeGpuFailureReason);
	bool WantsGpuPath => !_preferCpuRenderBuffer && _device.SharedFramesUnavailableReason == null && _runtimeGpuFailureReason == null;

	internal NoesisScene(ITinyFfrFactory factory, Noesis.View view, in NoesisSceneCreationConfig config) {
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentNullException.ThrowIfNull(view);
		config.ThrowIfInvalid();

		_factory = factory;
		View = view;
		_noesisRenderer = view.Renderer;
		_content = view.Content;
		_name = config.Name.IsEmpty ? DefaultName : config.Name.ToString();
		_manageCursor = config.ManageCursor;
		_manageClipboard = config.ManageClipboard;
		_autoManageTextInputTranscription = config.AutoManageTextInputTranscription;
		_preferCpuRenderBuffer = config.PreferCpuRenderBuffer;
		_inputPump = new NoesisInputPump(config.SynthesizeKeyRepeat, config.KeyRepeatDelay, config.KeyRepeatInterval);

		var ids = default(NoesisGpuDeviceIds);
		if (factory.RendererBuilder.TryCreateImportableRenderSurface(new XYPair<int>(1, 1), _name) is { } probe) {
			try {
				ids = NoesisGpuDeviceIds.FromSurface(probe);
			}
			finally {
				probe.Dispose();
			}
		}
		else {
			_surfacesUnavailableReason = SurfacesUnsupportedReason;
		}

		_device = NoesisGpuDevices.Create(ids, _surfacesUnavailableReason);
		CanvasScene? canvas = null;
		var rendererInitialized = false;
		try {
			canvas = factory.SceneBuilder.CreateCanvasScene(_name);
			_device.MakeCurrent();
			_noesisRenderer.Init(_device.RenderDevice);
			rendererInitialized = true;
			View.Activate();
		}
		catch {
			if (rendererInitialized) _noesisRenderer.Shutdown();
			canvas?.Dispose();
			_device.Dispose();
			throw;
		}
		_canvas = canvas.Value;

		NoesisGlobalCallbacks.Register(this, _manageCursor, _manageClipboard, true);
	}

	public void Update(float deltaTime, ApplicationLoop loop, Renderer renderer, bool acceptMouseInput = true, bool acceptKeyboardInput = true) {
		UpdateCore(deltaTime, loop.Input, renderer, acceptMouseInput, acceptKeyboardInput);
		if (_autoManageTextInputTranscription && loop.EnableInputTextTranscription != _wantsTextInput) loop.EnableInputTextTranscription = _wantsTextInput;
	}

	public void Update(float deltaTime, ILatestInputRetriever input, Renderer renderer, bool acceptMouseInput = true, bool acceptKeyboardInput = true) {
		ArgumentNullException.ThrowIfNull(input);
		UpdateCore(deltaTime, input, renderer, acceptMouseInput, acceptKeyboardInput);
	}

	public void Update(float deltaTime, Renderer renderer) => UpdateCore(deltaTime, null, renderer, false, false);

	void UpdateCore(float deltaTime, ILatestInputRetriever? input, Renderer renderer, bool acceptMouseInput, bool acceptKeyboardInput) {
		ObjectDisposedException.ThrowIf(_isDisposed, this);
		_device.MakeCurrent();

		var targetPixels = renderer.GetRenderTargetPixelDimensions();
		var targetLogical = renderer.GetRenderTargetLogicalDimensions();
		var areaSize = renderer.GetRenderSubAreaPixelDimensions();
		var areaOffset = renderer.GetRenderSubAreaPixelOffset();
		areaSize = new(Math.Max(1, areaSize.X), Math.Max(1, areaSize.Y));
		var scale = targetLogical.X > 0 && targetPixels.X > 0 ? targetPixels.X / (float) targetLogical.X : 1f;

		if (areaSize != _viewSize) {
			View.SetSize(areaSize.X, areaSize.Y);
			_viewSize = areaSize;
			_renderTreeDirty = true;
			_hitTestInvalidated = true;
		}
		if (scale != _viewScale) {
			View.SetScale(scale);
			_viewScale = scale;
			_renderTreeDirty = true;
			_hitTestInvalidated = true;
		}
		EnsureFrameSlot(areaSize);

		if (input != null) {
			if (_manageClipboard) NoesisGlobalCallbacks.ClipboardSource = input;
			_inputPump.Pump(View, _content, input.KeyboardAndMouse, scale, areaOffset, areaSize, acceptMouseInput, acceptKeyboardInput, _hitTestInvalidated, _totalSeconds);
			_hitTestInvalidated = false;
		}

		_totalSeconds += Math.Max(0f, deltaTime);
		View.Update(_totalSeconds);
		if (_noesisRenderer.UpdateRenderTree()) {
			_renderTreeDirty = true;
			_hitTestInvalidated = true;
		}
		RenderIfNeeded();

		ApplyCursorStyle(renderer, input != null && acceptMouseInput && _inputPump.IsCursorInsideArea);
	}

	void ApplyCursorStyle(Renderer renderer, bool cursorIsOverThisScene) {
		if (!_manageCursor) return;
		if (!cursorIsOverThisScene) {
			_appliedCursorStyle = null;
			return;
		}
		if (_appliedCursorStyle == _requestedCursorStyle && _lastCursorRenderer is { } lastRenderer && lastRenderer.Equals(renderer)) return;
		renderer.SetRenderTargetCursorStyle(_requestedCursorStyle);
		_appliedCursorStyle = _requestedCursorStyle;
		_lastCursorRenderer = renderer;
	}

	void EnsureFrameSlot(XYPair<int> size) {
		var wantGpu = WantsGpuPath;
		var latest = _pending ?? _current;
		if (latest != null && latest.Dimensions == size && latest.IsGpu == wantGpu) return;
		if (_pending != null) {
			_pending.Dispose();
			_pending = null;
		}
		if (_current != null && _current.Dimensions == size && _current.IsGpu == wantGpu) return;
		_pending = CreateFrameSlot(size, wantGpu);
		_renderTreeDirty = true;
	}

	NoesisFrameSlot CreateFrameSlot(XYPair<int> size, bool wantGpu) {
		if (wantGpu) {
			var surface = _factory.RendererBuilder.TryCreateImportableRenderSurface(new ImportableRenderSurfaceCreationConfig {
				Dimensions = size,
				ImagesStoreRowsTopToBottom = _device.ImagesStoreRowsTopToBottom,
				Name = _name
			});
			if (surface is { } s) {
				var target = _device.TryAttachShared(s, out var failureReason);
				if (target != null) return NoesisFrameSlot.ForSharedSurface(s, target);
				s.Dispose();
				_runtimeGpuFailureReason = failureReason ?? "the shared surface could not be opened by the NoesisGUI render device";
			}
			else {
				_runtimeGpuFailureReason = SurfacesUnsupportedReason;
			}
		}
		if (!_preferCpuRenderBuffer && CurrentGpuUnavailableReason is { } reason) ReportFallback(reason);
		return NoesisFrameSlot.ForCpuCopy(_factory, _device, size, _name);
	}

	void ReportFallback(string reason) {
		if (_lastReportedFallbackReason == reason) return;
		_lastReportedFallbackReason = reason;
		Log.Error($"GPU shared frames are unavailable: {reason}. Falling back to CPU-copied frames.");
	}

	void RenderIfNeeded() {
		var slot = _pending ?? _current;
		if (slot == null || (!_renderTreeDirty && slot.HasPresented)) return;
		if (!slot.TryRender(_noesisRenderer)) return;
		_renderTreeDirty = false;
		if (ReferenceEquals(slot, _pending)) PromotePendingSlot();
	}

	void PromotePendingSlot() {
		var pending = _pending!;
		var texture = pending.DisplayTexture;
		if (_image is { } image) {
			image.SetTexture(texture);
		}
		else {
			var newImage = _canvas.Add(texture, _name);
			newImage.CanvasAnchor = Orientation2D.None;
			newImage.WidthFraction = 1f;
			newImage.HeightFraction = 1f;
			_image = newImage;
		}
		_current?.Dispose();
		_current = pending;
		_pending = null;
	}

	internal void OnNoesisCursorChanged(Noesis.CursorType cursorType) {
		if (!_manageCursor) return;
		_requestedCursorStyle = NoesisKeyMap.TranslateCursor(cursorType);
	}

	internal void OnNoesisTextInputFocusChanged(bool hasTextInputFocus) => _wantsTextInput = hasTextInputFocus;

	public override string ToString() => _isDisposed ? $"{nameof(NoesisScene)} \"{_name}\" [Disposed]" : $"{nameof(NoesisScene)} \"{_name}\"";

	public void Dispose() {
		if (_isDisposed) return;
		NoesisGlobalCallbacks.Unregister(this);
		try {
			_device.MakeCurrent();
			_image?.Dispose();
			_image = null;
			_pending?.Dispose();
			_pending = null;
			_current?.Dispose();
			_current = null;
			_noesisRenderer.Shutdown();
			_device.Dispose();
			_canvas.Dispose();
		}
		finally {
			_isDisposed = true;
		}
	}
}
