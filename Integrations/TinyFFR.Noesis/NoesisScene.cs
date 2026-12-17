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

/// <summary>
/// Hosts a NoesisGUI <see cref="Noesis.View"/>, drawing it over a TinyFFR scene and forwarding TinyFFR's input to it.
/// </summary>
/// <remarks>
/// <para>
/// The interface is a separate scene with its own renderer, composited over your three-dimensional pass in the same way a canvas is.
/// Add the interface's renderer to the compositor last, with a composition type that retains the scenes drawn before it, so that
/// your scene shows through the transparent parts of the interface.
/// </para>
/// <para>
/// Call one of the <c>Update</c> overloads once per frame, before rendering. It sizes the view to the renderer's target (or sub-area), forwards input,
/// advances the view's time, and renders the interface in to a texture whenever it has changed.
/// </para>
/// <para>
/// Wherever possible, NoesisGUI renders directly in to GPU images shared with TinyFFR via an <see cref="ImportableRenderSurface"/> (OpenGL on Linux,
/// Direct3D 11 on Windows, Metal on macOS). Where that isn't possible, each changed frame is instead rendered offscreen, read back to the CPU, and
/// uploaded to a texture; see <see cref="IsUsingGpuSharedFrames"/> and <see cref="PreferCpuRenderBuffer"/>.
/// </para>
/// <para>
/// The scene initializes the view's renderer and activates the view, and shuts the renderer down when disposed. It does not dispose the
/// <see cref="Noesis.View"/> itself, nor initialize or shut down NoesisGUI (<c>Noesis.GUI.Init()</c>/<c>Noesis.GUI.Shutdown()</c>); both remain your responsibility.
/// </para>
/// </remarks>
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

	/// <summary>
	/// The NoesisGUI view this scene hosts.
	/// </summary>
	/// <remarks>
	/// Use this to interact with the view directly (e.g. to call <c>Activate()</c>/<c>Deactivate()</c> as your window gains or loses focus).
	/// Its size, scale, and time are managed by <c>Update</c>, and its renderer is managed by this scene; don't set or use those yourself.
	/// </remarks>
	public Noesis.View View { get; }
	/// <summary>
	/// The scene the interface's image is placed in.
	/// </summary>
	/// <remarks>
	/// Pass this to the renderer builder when creating a renderer for the interface yourself (e.g. a bindable renderer when hosted inside another UI framework),
	/// or use the <c>CreateRenderer</c> overload that takes a <see cref="NoesisScene"/> directly and does it for you.
	/// </remarks>
	public Scene UnderlyingScene => _canvas.UnderlyingScene;
	/// <summary>
	/// The camera the interface is viewed through.
	/// </summary>
	/// <remarks>
	/// This is an orthographic camera maintained automatically as the render target is resized. There is no reason to move it.
	/// </remarks>
	public Camera Camera => _canvas.Camera;
	internal CanvasScene Canvas => _canvas;
	/// <summary>
	/// Whether this scene has been disposed.
	/// </summary>
	public bool IsDisposed => _isDisposed;
	/// <summary>
	/// Whether the interface is using the mouse, as of the latest <c>Update</c>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This is <see langword="true"/> whilst the cursor is over any hit-testable part of the interface (elements with no <c>Background</c>, such as a bare
	/// root <c>Grid</c>, let the mouse through), and whilst a mouse button press that the interface handled is held down. It is <see langword="false"/> whilst a button that was pressed elsewhere is
	/// still held, so dragging in your scene across the interface doesn't hand the mouse to it partway through.
	/// </para>
	/// <para>
	/// Use this to decide whether the rest of your application (e.g. a camera controller, or another interface beneath this one) should react to the mouse.
	/// It is always <see langword="false"/> if the latest <c>Update</c> did not accept mouse input.
	/// </para>
	/// </remarks>
	public bool WantsMouseInput => !_isDisposed && _inputPump.WantsMouseInput;
	/// <summary>
	/// Whether a text input control (e.g. a <c>TextBox</c>) in the interface currently has keyboard focus.
	/// </summary>
	/// <remarks>
	/// Use this to decide whether the rest of your application should react to the keyboard. Unless
	/// <see cref="NoesisSceneCreationConfig.AutoManageTextInputTranscription"/> is disabled, the <see cref="Update(float, ApplicationLoop, Renderer, bool, bool)"/>
	/// overload also uses it to switch the loop's <see cref="ApplicationLoop.EnableInputTextTranscription"/> on and off.
	/// </remarks>
	public bool WantsTextInput => !_isDisposed && _wantsTextInput;
	/// <summary>
	/// The pixel dimensions the interface is currently being rendered at (i.e. the size of the renderer's target or sub-area as of the latest <c>Update</c>),
	/// or <see cref="XYPair{T}.Zero"/> before the first <c>Update</c>.
	/// </summary>
	public XYPair<int> SurfaceDimensions => (_current ?? _pending)?.Dimensions ?? XYPair<int>.Zero;
	/// <summary>
	/// Whether NoesisGUI is currently rendering directly in to GPU images shared with TinyFFR, rather than via CPU-copied frames.
	/// </summary>
	/// <remarks>
	/// When this is <see langword="false"/>, <see cref="GpuSharedFramesUnavailableReason"/> explains why.
	/// </remarks>
	public bool IsUsingGpuSharedFrames => (_current ?? _pending)?.IsGpu == true;
	/// <summary>
	/// Why the interface is using CPU-copied frames, or <see langword="null"/> if <see cref="IsUsingGpuSharedFrames"/> is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// Unless the fallback was requested via <see cref="PreferCpuRenderBuffer"/>, the same reason is also logged as an error once, when the fallback first happens.
	/// </remarks>
	public string? GpuSharedFramesUnavailableReason => IsUsingGpuSharedFrames ? null : CurrentGpuUnavailableReason;
	/// <summary>
	/// Whether to use CPU-copied frames even when GPU-shared frames are available. Initially set from <see cref="NoesisSceneCreationConfig.PreferCpuRenderBuffer"/>.
	/// </summary>
	/// <remarks>
	/// Changes take effect on the next <c>Update</c>. Setting this back to <see langword="false"/> also retries GPU-shared frames if an earlier attempt to use them failed.
	/// </remarks>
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

	/// <summary>
	/// Advances the interface by one frame, forwarding the given loop's input to it, and renders it if it has changed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Call this once per frame, after iterating <paramref name="loop"/> and before rendering <paramref name="renderer"/>.
	/// The view is sized to the renderer's target, or to its render sub-area if one is set, and scaled according to the target's DPI scaling.
	/// </para>
	/// <para>
	/// Unless <see cref="NoesisSceneCreationConfig.AutoManageTextInputTranscription"/> is disabled, this also switches the loop's
	/// <see cref="ApplicationLoop.EnableInputTextTranscription"/> on whilst <see cref="WantsTextInput"/> is <see langword="true"/>, and off again afterwards.
	/// </para>
	/// </remarks>
	/// <param name="deltaTime">How long has elapsed since the previous frame, in seconds.</param>
	/// <param name="loop">The application loop whose keyboard and mouse input is forwarded to the interface.</param>
	/// <param name="renderer">The renderer the interface will be drawn with (see <c>CreateRenderer</c>).</param>
	/// <param name="acceptMouseInput">Whether the interface may use the mouse this frame. When <see langword="false"/>, the cursor is treated as having left
	/// the interface, any held buttons are released, and the cursor shape is left alone; and a button press still removes keyboard focus from the interface.
	/// Pass <see langword="false"/> when another layer drawn above this interface is using the mouse.</param>
	/// <param name="acceptKeyboardInput">Whether the interface may use the keyboard this frame. When <see langword="false"/>, key events and transcribed text
	/// are not forwarded, and any held keys are released. Pass <see langword="false"/> when another layer has keyboard focus.</param>
	/// <exception cref="ObjectDisposedException">Thrown if this scene has been disposed.</exception>
	public void Update(float deltaTime, ApplicationLoop loop, Renderer renderer, bool acceptMouseInput = true, bool acceptKeyboardInput = true) {
		UpdateCore(deltaTime, loop.Input, renderer, acceptMouseInput, acceptKeyboardInput);
		if (_autoManageTextInputTranscription && loop.EnableInputTextTranscription != _wantsTextInput) loop.EnableInputTextTranscription = _wantsTextInput;
	}

	/// <summary>
	/// Advances the interface by one frame, forwarding the given input to it, and renders it if it has changed.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This is the overload to use when TinyFFR is hosted inside another UI framework (such as Avalonia, WPF or WinForms): pass the input retriever
	/// your loop callback is given alongside the bindable renderer created for this interface.
	/// </para>
	/// <para>
	/// With no loop to manage, this overload ignores <see cref="NoesisSceneCreationConfig.AutoManageTextInputTranscription"/>. If your input source doesn't
	/// transcribe text by itself, enable transcription yourself whilst <see cref="WantsTextInput"/> is <see langword="true"/>, or text controls will receive no characters.
	/// </para>
	/// </remarks>
	/// <param name="deltaTime">How long has elapsed since the previous frame, in seconds.</param>
	/// <param name="input">The input whose keyboard and mouse state is forwarded to the interface.</param>
	/// <param name="renderer">The renderer the interface will be drawn with.</param>
	/// <param name="acceptMouseInput"><inheritdoc cref="Update(float, ApplicationLoop, Renderer, bool, bool)" path="/param[@name='acceptMouseInput']"/></param>
	/// <param name="acceptKeyboardInput"><inheritdoc cref="Update(float, ApplicationLoop, Renderer, bool, bool)" path="/param[@name='acceptKeyboardInput']"/></param>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="input"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">Thrown if this scene has been disposed.</exception>
	public void Update(float deltaTime, ILatestInputRetriever input, Renderer renderer, bool acceptMouseInput = true, bool acceptKeyboardInput = true) {
		ArgumentNullException.ThrowIfNull(input);
		UpdateCore(deltaTime, input, renderer, acceptMouseInput, acceptKeyboardInput);
	}

	/// <summary>
	/// Advances the interface by one frame without forwarding any input to it, and renders it if it has changed.
	/// </summary>
	/// <remarks>
	/// Use this for display-only interfaces (e.g. a heads-up display), or whilst input should be withheld from the interface entirely.
	/// </remarks>
	/// <param name="deltaTime">How long has elapsed since the previous frame, in seconds.</param>
	/// <param name="renderer">The renderer the interface will be drawn with.</param>
	/// <exception cref="ObjectDisposedException">Thrown if this scene has been disposed.</exception>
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

	/// <inheritdoc/>
	public override string ToString() => _isDisposed ? $"{nameof(NoesisScene)} \"{_name}\" [Disposed]" : $"{nameof(NoesisScene)} \"{_name}\"";

	/// <summary>
	/// Disposes this scene, shutting down the view's renderer and releasing every resource the scene created for drawing.
	/// </summary>
	/// <remarks>
	/// Any renderer targeting <see cref="UnderlyingScene"/> must be disposed first. The <see cref="View"/> itself is not disposed.
	/// </remarks>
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
