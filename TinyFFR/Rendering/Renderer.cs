// Created on 2024-08-07 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.World;
using Egodystonic.TinyFFR.Threading;

namespace Egodystonic.TinyFFR.Rendering;

/// <summary>
/// Returned from <see cref="Renderer.PickModelInstanceFromRenderSurface"/>.
/// </summary>
/// <param name="ModelInstance">The model instance that was rendered at the requested co-ordinate.</param>
/// <param name="Position">The position in the scene of the pixel.</param>
public readonly record struct PixelPickResult(ModelInstance ModelInstance, Location Position);

/// <summary>
/// A renderer is what actually produces a visualization of your target scene in a window or render buffer. Created via the factory's <see cref="IRendererBuilder"/>.
/// </summary>
public readonly struct Renderer : IDisposableResource<Renderer, IRendererImplProvider> {
	readonly ResourceHandle<Renderer> _handle;
	readonly IRendererImplProvider _impl;

	internal IRendererImplProvider Implementation => _impl ?? throw InvalidObjectException.InvalidDefault<Renderer>();
	internal ResourceHandle<Renderer> Handle => IsDisposed ? throw new ObjectDisposedException(nameof(Renderer)) : _handle;

	IRendererImplProvider IResource<Renderer, IRendererImplProvider>.Implementation => Implementation;
	ResourceHandle<Renderer> IResource<Renderer>.Handle => Handle;
	ResourceIdent IResource.Ident => Handle.Ident;
	IResourceImplProvider IResource.Implementation => Implementation;
	ResourceStub IResource.AsStub => new(Handle.Ident, Implementation);

	internal Renderer(ResourceHandle<Renderer> handle, IRendererImplProvider impl) {
		_handle = handle;
		_impl = impl;
	}
	
	/// <summary>
	/// The <see cref="Scene"/> this renderer was created to capture.
	/// </summary>
	public Scene TargetScene {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetScene(_handle);
	}
	/// <summary>
	/// The <see cref="Camera"/> this renderer uses to capture the <see cref="TargetScene"/>.
	/// </summary>
	public Camera TargetCamera {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetCamera(_handle);
	}
	/// <summary>
	/// The <see cref="Window"/> this renderer renders in to, or <c>null</c> if it does not target a window.
	/// </summary>
	public Window? TargetWindow {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetWindow(_handle);
	}
	/// <summary>
	/// The <see cref="RenderOutputBuffer"/> this renderer renders in to, or <c>null</c> if it does not target an output buffer. 
	/// </summary>
	public RenderOutputBuffer? TargetBuffer {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.GetBuffer(_handle);
	}

	/// <inheritdoc />
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public string GetNameAsNewStringObject() => Implementation.GetNameAsNewStringObject(_handle);
	/// <inheritdoc />
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public int GetNameLength() => Implementation.GetNameLength(_handle);
	/// <inheritdoc />
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CopyName(Span<char> destinationBuffer) => Implementation.CopyName(_handle, destinationBuffer);

	static Renderer IResource<Renderer>.CreateFromHandleAndImpl(ResourceHandle<Renderer> handle, IResourceImplProvider impl) {
		return new Renderer(handle, impl as IRendererImplProvider ?? throw new InvalidOperationException($"Impl was '{impl}'."));
	}
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal ResourceHandle<Renderer> GetHandleWithoutDisposeCheck() => _handle;
	ResourceHandle<Renderer> IResource<Renderer>.GetHandleWithoutDisposeCheck() => GetHandleWithoutDisposeCheck();

	/// <summary>
	/// Captures a snapshot of the <see cref="TargetScene"/> with the <see cref="TargetCamera"/> right now and queues a frame to be
	/// rendered on the GPU. As soon as the GPU is ready, the frame will be displayed on the target window/buffer at some point in the
	/// future.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Note that this method will block the caller if the GPU's command queue is full, forcing a wait until the next frame can be queued. This is
	/// ultimately the manifestation of a GPU bottleneck and is somewhat normal/expected.
	/// </para>
	/// <para>
	/// This method will <i>also</i> block the caller if <see cref="RendererBuilderConfig.EnableVSync"/> is <c>true</c> until the <see cref="TargetWindow"/>
	/// is ready to refresh.
	/// </para>
	/// <para>
	/// The actual time between this invocation and the frame being rendered depends on the complexity of the frame, the existing workload
	/// of the GPU, the power of the local hardware, and various configuration options (most noticably the <see cref="RendererCreationConfig.GpuSynchronizationFrameBufferCount"/>
	/// used to create this renderer with).
	/// </para>
	/// </remarks>
	/// <seealso cref="RenderAndWaitForGpu"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Render() => Implementation.Render(_handle);

	/// <summary>
	/// Waits for all previously-submitted <see cref="Render"/> invocations to complete. This blocks the caller until the GPU render
	/// queue has caught up and output all previously-queued frames.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void WaitForGpu() => Implementation.WaitForGpu(_handle);

	/// <summary>
	/// Invokes <see cref="Render"/> and <see cref="WaitForGpu"/>, blocking the caller of this method until the frame is actually fully rendered to the target window/buffer.
	/// </summary>
	/// <remarks>
	/// <para>
	/// In cases where you need the render data before continuing (i.e. you're capturing the data) this function provides the simplest API surface. Once this method
	/// returns you can be sure the target window/buffer has been written to with the snapshot of the <see cref="TargetScene"/>. 
	/// </para>
	/// <para>
	/// Note however that this method severely impacts overall throughput (i.e. your maximum framerate) and should not be used for the majority of realtime rendering
	/// pipeline renders. 
	/// </para>
	/// </remarks>
	public void RenderAndWaitForGpu() {
		Render();
		WaitForGpu();
	}

	/// <summary>
	/// Sets the quality level that all future <see cref="Render"/> invocations will use.
	/// </summary>
	/// <param name="qualityPreset">The quality level to set. The default is <see cref="BuiltInQualityConfiguration.High"/>.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SetQuality(BuiltInQualityConfiguration qualityPreset) => SetQuality(new RenderQualityConfig(qualityPreset));
	/// <summary>
	/// Sets the quality level that all future <see cref="Render"/> invocations will use.
	/// </summary>
	/// <param name="newQualityConfig">The new quality configuration.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SetQuality(RenderQualityConfig newQualityConfig) => Implementation.SetQualityConfig(_handle, newQualityConfig);

	/// <summary>
	/// Enables or disables "frustum culling", a performance optimisation that skips the rendering of objects deemed to be entirely outside the camera's view.
	/// By default, frustum culling is enabled.
	/// </summary>
	/// <remarks>
	/// Usually you'll want to leave this enabled unless you're working with mutable vertices or objects whose bounding boxes are otherwise incalculable.
	/// </remarks>
	/// <param name="enabled">Whether or not to enable this performance optimisation.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SetFrustumCullingEnabled(bool enabled) => Implementation.SetFrustumCullingEnabled(_handle, enabled);

	/// <summary>
	/// Captures a single frame of the <see cref="TargetScene"/> and renders it to a bitmap file at the requested <paramref name="bitmapFilePath"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// For performance reasons it's not usually possible to actually read back the render target's buffer data; therefore this method re-renders the entire target/scene in to a temporary
	/// readback buffer. This means that the state of the scene/camera as they are <i>now</i> are captured, not as they were at the most recent <see cref="Render"/>.
	/// </para>
	/// <para>
	/// Because of this it should follow naturally that this method incurs a steep performance penalty and should be used sparingly. If you want continuous CPU-readable streaming, you should
	/// be rendering in to a <see cref="RenderOutputBuffer"/> instead.
	/// </para>
	/// </remarks>
	/// <param name="bitmapFilePath">The file path to write the bitmap to.</param>
	/// <param name="saveConfig">Configuration options for saving the bitmap. If <c>null</c> a 24-bit, 3-channel bitmap will be saved with no flipping.</param>
	/// <param name="captureResolution">The resolution to capture a screenshot at. If <c>null</c>, the size of this renderer's render sub-area is used (which is the size of the entire target window/buffer if no sub-area has been set).</param>
	/// <exception cref="System.IO.IOException">Thrown if TinyFFR could not write to the requested <paramref name="bitmapFilePath"/>.</exception>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CaptureScreenshot(ReadOnlySpan<char> bitmapFilePath, BitmapSaveConfig? saveConfig = null, XYPair<int>? captureResolution = null) => Implementation.CaptureScreenshot(_handle, bitmapFilePath, saveConfig, captureResolution);

	/// <summary>
	/// Captures a single frame of the <see cref="TargetScene"/> and passes the captured texel data to the given <paramref name="handler"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The handler must accept two arguments:
	/// <ul>
	/// <li>The first argument is an <see cref="XYPair{T}"/> that details the dimensions of the captured screenshot data</li>
	/// <li>The second argument is a <see cref="ReadOnlySpan{T}"/> containing the texel data. The span's length will be equal to the <see cref="XYPair{T}.Area">Area</see> of the first argument.</li>
	/// </ul>
	/// The given span's referred memory is only valid to use/access until <paramref name="handler"/> returns. The memory is laid out in rows (i.e. for a 1920x1080 screenshot, the first 1920 texels are row 1,
	/// the texels from 1920 to 3840 are row 2, etc). 
	/// </para>
	/// </remarks>
	/// <param name="handler">The function that will be invoked when the rendered screenshot is ready for processing. Must not be null.</param>
	/// <param name="captureResolution">The resolution to capture a screenshot at. If <c>null</c>, the size of this renderer's render sub-area is used (which is the size of the entire target window/buffer if no sub-area has been set).</param>
	/// <param name="presentFrameTopToBottom">If <c>true</c>, the first row in the given texel data will be the top of the screenshot, if <c>false</c> it will be the bottom.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void CaptureScreenshot(Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler, XYPair<int>? captureResolution = null, bool presentFrameTopToBottom = false) => Implementation.CaptureScreenshot(_handle, handler, captureResolution, presentFrameTopToBottom);

	/// <inheritdoc cref="CaptureScreenshot(System.Action{XYPair{System.Int32}, System.ReadOnlySpan{TexelRgba32}}, System.Nullable{XYPair{System.Int32}}, System.Boolean)" />
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void CaptureScreenshot(delegate* managed<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> handler, XYPair<int>? captureResolution = null, bool presentFrameTopToBottom = false) => Implementation.CaptureScreenshot(_handle, handler, captureResolution, presentFrameTopToBottom);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public TinyFfrAsyncOperation CaptureScreenshotAsync(ReadOnlySpan<char> bitmapFilePath, BitmapSaveConfig? saveConfig = null, XYPair<int>? captureResolution = null) => Implementation.CaptureScreenshotAsync(_handle, bitmapFilePath, saveConfig, captureResolution);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public TinyFfrAsyncOperation CaptureScreenshotAsync(Action<XYPair<int>, ReadOnlySpan<TexelRgba32>> handler, XYPair<int>? captureResolution = null, bool presentFrameTopToBottom = false) => Implementation.CaptureScreenshotAsync(_handle, handler, captureResolution, presentFrameTopToBottom);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe TinyFfrAsyncOperation CaptureScreenshotAsync(delegate* managed<XYPair<int>, ReadOnlySpan<TexelRgba32>, void> handler, XYPair<int>? captureResolution = null, bool presentFrameTopToBottom = false) => Implementation.CaptureScreenshotAsync(_handle, handler, captureResolution, presentFrameTopToBottom);

	/// <summary>
	/// Creates a <see cref="Ray"/> whose <see cref="Ray.StartPoint">StartPoint</see> starts at the requested <paramref name="pixelCoord"/>;
	/// looking "out" in to the scene from the <see cref="TargetCamera"/>'s view.
	/// </summary>
	/// <remarks>
	/// This function creates a ray as follows:
	/// <ul>
	/// <li>Its <see cref="Ray.StartPoint"/> is located at the point on the <see cref="TargetCamera"/>'s current near plane linked to the requested
	/// <paramref name="pixelCoord"/></li>
	/// <li>Its <see cref="Ray.Direction"/> points out in to the scene away from the camera's near plane. The direction is a continuation of the line from the camera's
	/// actual position to its near plane.</li>
	/// </ul>
	/// </remarks>
	/// <param name="pixelCoord">The co-ordinate of the pixel on the target window/buffer to generate a ray from.
	/// The co-ordinate is specified relative to the target window/buffer's dimensions; use <see cref="CreateRayFromRenderSubAreaSurface"/>
	/// to specify an offset within the render sub-area specifically.</param>
	/// <param name="coordOrigin">Which corner of the target window/buffer should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation. This is useful if you've already pre-adjusted for DPI
	/// before invoking this method; but in most cases this should be left at its default value of <c>false</c>.</param>
	/// <seealso cref="CreateRayFromRenderSubAreaSurface"/>
	/// <seealso cref="PickModelInstanceFromRenderSurface"/>
	/// <seealso cref="ProjectOnToRenderSurfacePixels"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Ray CreateRayFromRenderSurface(XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.CreateRayFromRenderSurface(_handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment);

	/// <summary>
	/// Executes the same function as <see cref="CreateRayFromRenderSurface"/> but the requested <paramref name="pixelCoord"/> is specified relative to
	/// the render sub-area of this Renderer. If no sub-area has been set (or the sub-area is exactly 100% of the target window/buffer), this function
	/// produces an identical result. 
	/// </summary>
	/// <remarks>
	/// This function creates a ray as follows:
	/// <ul>
	/// <li>Its <see cref="Ray.StartPoint"/> is located at the point on the <see cref="TargetCamera"/>'s current near plane linked to the requested
	/// <paramref name="pixelCoord"/></li>
	/// <li>Its <see cref="Ray.Direction"/> points out in to the scene away from the camera's near plane. The direction is a continuation of the line from the camera's
	/// actual position to its near plane.</li>
	/// </ul>
	/// </remarks>
	/// <param name="pixelCoord">The co-ordinate of the pixel in this renderer's render sub-area to generate a ray from.
	/// The co-ordinate is specified relative to the sub-area; use <see cref="CreateRayFromRenderSurface"/>
	/// to specify an offset within the entire target window/buffer.</param>
	/// <param name="coordOrigin">Which corner of the sub-area should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation. This is useful if you've already pre-adjusted for DPI
	/// before invoking this method; but in most cases this should be left at its default value of <c>false</c>.</param>
	/// <seealso cref="CreateRayFromRenderSurface"/>
	/// <seealso cref="PickModelInstanceFromRenderSubAreaSurface"/>
	/// <seealso cref="ProjectOnToRenderSubAreaSurfacePixels"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Ray CreateRayFromRenderSubAreaSurface(XYPair<int> pixelCoord, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.CreateRayFromViewportSurface(_handle, pixelCoord, coordOrigin, disableDpiScalingAdjustment);
	
	/// <summary>
	/// Determines which <see cref="ModelInstance"/> (if any) is rendered at the selected <paramref name="pixelCoord"/>, according to the <i>current</i> state
	/// of the <see cref="TargetScene"/> and <see cref="TargetCamera"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Picking performs its own additional render: The <see cref="TargetScene"/> is rendered again from the <see cref="TargetCamera"/> in to a private off-screen
	/// buffer and the pick result is read back immediately. Therefore the result reflects the state of the scene at the time this method is invoked, <i>not</i>
	/// the most recently-rendered or displayed frame. If you've moved/added/removed objects or moved the camera since the last frame was rendered, the pick will
	/// "see" those changes.
	/// </para>
	/// <para>
	/// This method blocks the caller until the GPU has completed that additional render, meaning every invocation incurs roughly a frame's worth of rendering time
	/// plus a GPU pipeline stall. It is intended for discrete events (such as handling a mouse click) and should generally not be invoked every frame.
	/// </para>
	/// <para>
	/// Nothing is written to the <see cref="TargetWindow"/>/<see cref="TargetBuffer"/> when picking, so it is safe to pick using renderers that are part of a
	/// <see cref="RendererCompositor"/> (including rate-limited renderers and those with a <see cref="RendererCreationConfig.GpuSynchronizationFrameBufferCount"/> of <c>-1</c>).
	/// </para>
	/// </remarks>
	/// <param name="pixelCoord">The co-ordinate of the pixel on the target window/buffer to pick.
	/// The co-ordinate is specified relative to the target window/buffer's dimensions; use <see cref="PickModelInstanceFromRenderSubAreaSurface"/>
	/// to specify an offset within the render sub-area specifically.</param>
	/// <param name="includeTransparentObjects">If <c>true</c> objects with alpha transparency will also be considered for picking.
	/// <c>false</c> by default as it has a performance cost and you may often actually wish to ignore objects with transparency.</param>
	/// <param name="coordOrigin">Which corner of the target window/buffer should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation. This is useful if you've already pre-adjusted for DPI
	/// before invoking this method; but in most cases this should be left at its default value of <c>false</c>.</param>
	/// <returns>A <see cref="PixelPickResult"/> detailing which <see cref="ModelInstance"/> was picked (and where in the <see cref="TargetScene"/> the picked pixel
	/// lies); or <c>null</c> if no <see cref="ModelInstance"/> was found at that pixel location.</returns>
	/// <seealso cref="PickModelInstanceFromRenderSubAreaSurface"/>
	/// <seealso cref="CreateRayFromRenderSurface"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public PixelPickResult? PickModelInstanceFromRenderSurface(XYPair<int> pixelCoord, bool includeTransparentObjects = false, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.PickModelInstanceFromRenderSurface(_handle, pixelCoord, includeTransparentObjects, coordOrigin, disableDpiScalingAdjustment);

	/// <summary>
	/// Executes the same function as <see cref="PickModelInstanceFromRenderSurface"/> but the requested <paramref name="pixelCoord"/> is specified relative to
	/// the render sub-area of this Renderer. If no sub-area has been set (or the sub-area is exactly 100% of the target window/buffer), this function
	/// produces an identical result.
	/// </summary>
	/// <inheritdoc cref="PickModelInstanceFromRenderSurface" path="/remarks"/>
	/// <param name="pixelCoord">The co-ordinate of the pixel in this renderer's render sub-area to pick.
	/// The co-ordinate is specified relative to the sub-area; use <see cref="PickModelInstanceFromRenderSurface"/>
	/// to specify an offset within the entire target window/buffer.</param>
	/// <param name="includeTransparentObjects">If <c>true</c> objects with alpha transparency will also be considered for picking.
	/// <c>false</c> by default as it has a performance cost and you may often actually wish to ignore objects with transparency.</param>
	/// <param name="coordOrigin">Which corner of the sub-area should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation. This is useful if you've already pre-adjusted for DPI
	/// before invoking this method; but in most cases this should be left at its default value of <c>false</c>.</param>
	/// <returns>A <see cref="PixelPickResult"/> detailing which <see cref="ModelInstance"/> was picked (and where in the <see cref="TargetScene"/> the picked pixel
	/// lies); or <c>null</c> if no <see cref="ModelInstance"/> was found at that pixel location (including when <paramref name="pixelCoord"/> lies outside the sub-area).</returns>
	/// <seealso cref="PickModelInstanceFromRenderSurface"/>
	/// <seealso cref="CreateRayFromRenderSubAreaSurface"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public PixelPickResult? PickModelInstanceFromRenderSubAreaSurface(XYPair<int> pixelCoord, bool includeTransparentObjects = false, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.PickModelInstanceFromViewportSurface(_handle, pixelCoord, includeTransparentObjects, coordOrigin, disableDpiScalingAdjustment);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public TinyFfrAsyncOperation<PixelPickResult?> PickModelInstanceFromRenderSurfaceAsync(XYPair<int> pixelCoord, bool includeTransparentObjects = false, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.PickModelInstanceFromRenderSurfaceAsync(_handle, pixelCoord, includeTransparentObjects, coordOrigin, disableDpiScalingAdjustment);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public TinyFfrAsyncOperation<PixelPickResult?> PickModelInstanceFromRenderSubAreaSurfaceAsync(XYPair<int> pixelCoord, bool includeTransparentObjects = false, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.PickModelInstanceFromViewportSurfaceAsync(_handle, pixelCoord, includeTransparentObjects, coordOrigin, disableDpiScalingAdjustment);

	/// <summary>
	/// Returns where the given <paramref name="location"/> in the world appears on this renderer's output, in pixels relative to the target window/buffer, according to the <i>current</i> state of the <see cref="TargetCamera"/>;
	/// or <see langword="null"/> if it is outside the camera's view.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This is the inverse of <see cref="CreateRayFromRenderSurface"/>, and is useful for (e.g.) placing something on a <see cref="CanvasScene"/> over an object in the world.
	/// The <paramref name="location"/> is considered outside the camera's view if it is behind the camera, or if it would not appear within its render sub-area (which, if no sub-area has been set, is the entire target window/buffer); i.e. the result is expressed relative to the entire target window/buffer, but a location is only considered visible if it appears within the area this renderer actually draws in to.
	/// The camera's near and far plane distances are not taken in to account.
	/// </para>
	/// <para>
	/// The result is measured in pixels from <paramref name="coordOrigin"/>, and by default is expressed in the same co-ordinate space as the mouse cursor (i.e. it is adjusted for the host/OS's DPI scaling), so it can be used directly alongside co-ordinates passed to <see cref="CreateRayFromRenderSurface"/>.
	/// </para>
	/// </remarks>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="coordOrigin">Which corner of the target window/buffer should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation, and the result is given in the target's physical pixels. In most cases this should be left at its default value of <c>false</c>.</param>
	/// <returns>Where the <paramref name="location"/> appears, or <see langword="null"/> if it is outside the camera's view.</returns>
	/// <seealso cref="ProjectOnToRenderSurfacePixelsClamped(Location, DiagonalOrientation2D, bool)"/>
	/// <seealso cref="ProjectOnToRenderSubAreaSurfacePixels"/>
	/// <seealso cref="Camera.ProjectOnToNearPlane"/>
	public XYPair<int>? ProjectOnToRenderSurfacePixels(Location location, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.ProjectOnToRenderSurface(_handle, location, coordOrigin, disableDpiScalingAdjustment, false) is { } r ? r.Round<float, int>(MidpointRounding.ToNegativeInfinity) : null;

	/// <summary>
	/// Returns where the given <paramref name="location"/> in the world appears on this renderer's output, in pixels relative to the target window/buffer, according to the <i>current</i> state of the <see cref="TargetCamera"/>;
	/// clamped to the edge of this renderer's render sub-area if it is outside the camera's view.
	/// </summary>
	/// <remarks>
	/// <para>
	/// See <see cref="ProjectOnToRenderSurfacePixels"/> for details of the returned co-ordinates.
	/// </para>
	/// <para>
	/// When the <paramref name="location"/> is outside the camera's view (behind the camera, or beyond the edges of the rendered image), the result is moved from the centre of the
	/// rendered image towards the location's direction until it reaches the edge. This means it always lies on the side of the image facing the location (even when the location is
	/// behind the camera), which makes it suitable for placing off-screen indicators. A location directly behind the camera is placed at the centre of the bottom edge.
	/// </para>
	/// </remarks>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="coordOrigin">Which corner of the target window/buffer should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation, and the result is given in the target's physical pixels. In most cases this should be left at its default value of <c>false</c>.</param>
	/// <returns>Where the <paramref name="location"/> appears, or where it is clamped to on the edge of the rendered image.</returns>
	/// <seealso cref="ProjectOnToRenderSurfacePixels"/>
	public XYPair<int> ProjectOnToRenderSurfacePixelsClamped(Location location, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.ProjectOnToRenderSurfaceClamped(_handle, location, coordOrigin, disableDpiScalingAdjustment, false, out _).Round<float, int>(MidpointRounding.ToNegativeInfinity);
	/// <inheritdoc cref="ProjectOnToRenderSurfacePixelsClamped(Location, DiagonalOrientation2D, bool)"/>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="wasClamped">When this method returns, <see langword="true"/> if the location was outside the camera's view and the result was clamped to the edge of the
	/// rendered image; otherwise <see langword="false"/>.</param>
	/// <param name="coordOrigin">Which corner of the target window/buffer should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation, and the result is given in the target's physical pixels. In most cases this should be left at its default value of <c>false</c>.</param>
	public XYPair<int> ProjectOnToRenderSurfacePixelsClamped(Location location, out bool wasClamped, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.ProjectOnToRenderSurfaceClamped(_handle, location, coordOrigin, disableDpiScalingAdjustment, false, out wasClamped).Round<float, int>(MidpointRounding.ToNegativeInfinity);

	/// <summary>
	/// Returns where the given <paramref name="location"/> in the world appears on this renderer's output, as a fraction of the size of the target window/buffer, according to the <i>current</i> state of the <see cref="TargetCamera"/>;
	/// or <see langword="null"/> if it is outside the camera's view.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This is the inverse of <see cref="CreateRayFromRenderSurface"/>, and is useful for (e.g.) placing something on a <see cref="CanvasScene"/> over an object in the world.
	/// The <paramref name="location"/> is considered outside the camera's view if it is behind the camera, or if it would not appear within its render sub-area (which, if no sub-area has been set, is the entire target window/buffer); i.e. the result is expressed relative to the entire target window/buffer, but a location is only considered visible if it appears within the area this renderer actually draws in to.
	/// The camera's near and far plane distances are not taken in to account.
	/// </para>
	/// <para>
	/// Each component is a fraction of the target window/buffer's width or height, measured from <paramref name="coordOrigin"/>: <c>0</c> at that corner and <c>1</c> at the opposite edge (or from <c>-0.5</c> to <c>0.5</c> when <paramref name="coordOrigin"/> is <see cref="DiagonalOrientation2D.None"/>). Fractions are unaffected by DPI scaling.
	/// </para>
	/// </remarks>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="coordOrigin">Which corner of the target window/buffer should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <returns>Where the <paramref name="location"/> appears, or <see langword="null"/> if it is outside the camera's view.</returns>
	/// <seealso cref="ProjectOnToRenderSurfaceFractionClamped(Location, DiagonalOrientation2D)"/>
	/// <seealso cref="ProjectOnToRenderSubAreaSurfaceFraction"/>
	/// <seealso cref="Camera.ProjectOnToNearPlane"/>
	public XYPair<float>? ProjectOnToRenderSurfaceFraction(Location location, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft) => Implementation.ProjectOnToRenderSurface(_handle, location, coordOrigin, false, true);

	/// <summary>
	/// Returns where the given <paramref name="location"/> in the world appears on this renderer's output, as a fraction of the size of the target window/buffer, according to the <i>current</i> state of the <see cref="TargetCamera"/>;
	/// clamped to the edge of this renderer's render sub-area if it is outside the camera's view.
	/// </summary>
	/// <remarks>
	/// <para>
	/// See <see cref="ProjectOnToRenderSurfaceFraction"/> for details of the returned co-ordinates.
	/// </para>
	/// <para>
	/// When the <paramref name="location"/> is outside the camera's view (behind the camera, or beyond the edges of the rendered image), the result is moved from the centre of the
	/// rendered image towards the location's direction until it reaches the edge. This means it always lies on the side of the image facing the location (even when the location is
	/// behind the camera), which makes it suitable for placing off-screen indicators. A location directly behind the camera is placed at the centre of the bottom edge.
	/// </para>
	/// </remarks>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="coordOrigin">Which corner of the target window/buffer should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <returns>Where the <paramref name="location"/> appears, or where it is clamped to on the edge of the rendered image.</returns>
	/// <seealso cref="ProjectOnToRenderSurfaceFraction"/>
	public XYPair<float> ProjectOnToRenderSurfaceFractionClamped(Location location, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft) => Implementation.ProjectOnToRenderSurfaceClamped(_handle, location, coordOrigin, false, true, out _);
	/// <inheritdoc cref="ProjectOnToRenderSurfaceFractionClamped(Location, DiagonalOrientation2D)"/>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="wasClamped">When this method returns, <see langword="true"/> if the location was outside the camera's view and the result was clamped to the edge of the
	/// rendered image; otherwise <see langword="false"/>.</param>
	/// <param name="coordOrigin">Which corner of the target window/buffer should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	public XYPair<float> ProjectOnToRenderSurfaceFractionClamped(Location location, out bool wasClamped, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft) => Implementation.ProjectOnToRenderSurfaceClamped(_handle, location, coordOrigin, false, true, out wasClamped);

	/// <summary>
	/// Returns where the given <paramref name="location"/> in the world appears on this renderer's output, in pixels relative to this renderer's render sub-area, according to the <i>current</i> state of the <see cref="TargetCamera"/>;
	/// or <see langword="null"/> if it is outside the camera's view.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This is the inverse of <see cref="CreateRayFromRenderSubAreaSurface"/>, and is useful for (e.g.) placing something on a <see cref="CanvasScene"/> over an object in the world.
	/// The <paramref name="location"/> is considered outside the camera's view if it is behind the camera, or if it would not appear within its render sub-area.
	/// The camera's near and far plane distances are not taken in to account.
	/// </para>
	/// <para>
	/// The result is measured in pixels from <paramref name="coordOrigin"/>, and by default is expressed in the same co-ordinate space as the mouse cursor (i.e. it is adjusted for the host/OS's DPI scaling), so it can be used directly alongside co-ordinates passed to <see cref="CreateRayFromRenderSubAreaSurface"/>.
	/// </para>
	/// </remarks>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="coordOrigin">Which corner of this renderer's render sub-area should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation, and the result is given in the target's physical pixels. In most cases this should be left at its default value of <c>false</c>.</param>
	/// <returns>Where the <paramref name="location"/> appears, or <see langword="null"/> if it is outside the camera's view.</returns>
	/// <seealso cref="ProjectOnToRenderSubAreaSurfacePixelsClamped(Location, DiagonalOrientation2D, bool)"/>
	/// <seealso cref="ProjectOnToRenderSurfacePixels"/>
	/// <seealso cref="Camera.ProjectOnToNearPlane"/>
	public XYPair<int>? ProjectOnToRenderSubAreaSurfacePixels(Location location, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.ProjectOnToViewportSurface(_handle, location, coordOrigin, disableDpiScalingAdjustment, false) is { } r ? r.Round<float, int>(MidpointRounding.ToNegativeInfinity) : null;

	/// <summary>
	/// Returns where the given <paramref name="location"/> in the world appears on this renderer's output, in pixels relative to this renderer's render sub-area, according to the <i>current</i> state of the <see cref="TargetCamera"/>;
	/// clamped to the edge of its render sub-area if it is outside the camera's view.
	/// </summary>
	/// <remarks>
	/// <para>
	/// See <see cref="ProjectOnToRenderSubAreaSurfacePixels"/> for details of the returned co-ordinates.
	/// </para>
	/// <para>
	/// When the <paramref name="location"/> is outside the camera's view (behind the camera, or beyond the edges of the rendered image), the result is moved from the centre of the
	/// rendered image towards the location's direction until it reaches the edge. This means it always lies on the side of the image facing the location (even when the location is
	/// behind the camera), which makes it suitable for placing off-screen indicators. A location directly behind the camera is placed at the centre of the bottom edge.
	/// </para>
	/// </remarks>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="coordOrigin">Which corner of this renderer's render sub-area should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation, and the result is given in the target's physical pixels. In most cases this should be left at its default value of <c>false</c>.</param>
	/// <returns>Where the <paramref name="location"/> appears, or where it is clamped to on the edge of the rendered image.</returns>
	/// <seealso cref="ProjectOnToRenderSubAreaSurfacePixels"/>
	public XYPair<int> ProjectOnToRenderSubAreaSurfacePixelsClamped(Location location, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.ProjectOnToViewportSurfaceClamped(_handle, location, coordOrigin, disableDpiScalingAdjustment, false, out _).Round<float, int>(MidpointRounding.ToNegativeInfinity);
	/// <inheritdoc cref="ProjectOnToRenderSubAreaSurfacePixelsClamped(Location, DiagonalOrientation2D, bool)"/>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="wasClamped">When this method returns, <see langword="true"/> if the location was outside the camera's view and the result was clamped to the edge of the
	/// rendered image; otherwise <see langword="false"/>.</param>
	/// <param name="coordOrigin">Which corner of this renderer's render sub-area should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <param name="disableDpiScalingAdjustment">If <c>true</c>, host/OS DPI adjustment will be disabled for this calculation, and the result is given in the target's physical pixels. In most cases this should be left at its default value of <c>false</c>.</param>
	public XYPair<int> ProjectOnToRenderSubAreaSurfacePixelsClamped(Location location, out bool wasClamped, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft, bool disableDpiScalingAdjustment = false) => Implementation.ProjectOnToViewportSurfaceClamped(_handle, location, coordOrigin, disableDpiScalingAdjustment, false, out wasClamped).Round<float, int>(MidpointRounding.ToNegativeInfinity);

	/// <summary>
	/// Returns where the given <paramref name="location"/> in the world appears on this renderer's output, as a fraction of the size of this renderer's render sub-area, according to the <i>current</i> state of the <see cref="TargetCamera"/>;
	/// or <see langword="null"/> if it is outside the camera's view.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This is the inverse of <see cref="CreateRayFromRenderSubAreaSurface"/>, and is useful for (e.g.) placing something on a <see cref="CanvasScene"/> over an object in the world.
	/// The <paramref name="location"/> is considered outside the camera's view if it is behind the camera, or if it would not appear within its render sub-area.
	/// The camera's near and far plane distances are not taken in to account.
	/// </para>
	/// <para>
	/// Each component is a fraction of this renderer's render sub-area's width or height, measured from <paramref name="coordOrigin"/>: <c>0</c> at that corner and <c>1</c> at the opposite edge (or from <c>-0.5</c> to <c>0.5</c> when <paramref name="coordOrigin"/> is <see cref="DiagonalOrientation2D.None"/>). Fractions are unaffected by DPI scaling.
	/// </para>
	/// </remarks>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="coordOrigin">Which corner of this renderer's render sub-area should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <returns>Where the <paramref name="location"/> appears, or <see langword="null"/> if it is outside the camera's view.</returns>
	/// <seealso cref="ProjectOnToRenderSubAreaSurfaceFractionClamped(Location, DiagonalOrientation2D)"/>
	/// <seealso cref="ProjectOnToRenderSurfaceFraction"/>
	/// <seealso cref="Camera.ProjectOnToNearPlane"/>
	public XYPair<float>? ProjectOnToRenderSubAreaSurfaceFraction(Location location, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft) => Implementation.ProjectOnToViewportSurface(_handle, location, coordOrigin, false, true);

	/// <summary>
	/// Returns where the given <paramref name="location"/> in the world appears on this renderer's output, as a fraction of the size of this renderer's render sub-area, according to the <i>current</i> state of the <see cref="TargetCamera"/>;
	/// clamped to the edge of its render sub-area if it is outside the camera's view.
	/// </summary>
	/// <remarks>
	/// <para>
	/// See <see cref="ProjectOnToRenderSubAreaSurfaceFraction"/> for details of the returned co-ordinates.
	/// </para>
	/// <para>
	/// When the <paramref name="location"/> is outside the camera's view (behind the camera, or beyond the edges of the rendered image), the result is moved from the centre of the
	/// rendered image towards the location's direction until it reaches the edge. This means it always lies on the side of the image facing the location (even when the location is
	/// behind the camera), which makes it suitable for placing off-screen indicators. A location directly behind the camera is placed at the centre of the bottom edge.
	/// </para>
	/// </remarks>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="coordOrigin">Which corner of this renderer's render sub-area should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	/// <returns>Where the <paramref name="location"/> appears, or where it is clamped to on the edge of the rendered image.</returns>
	/// <seealso cref="ProjectOnToRenderSubAreaSurfaceFraction"/>
	public XYPair<float> ProjectOnToRenderSubAreaSurfaceFractionClamped(Location location, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft) => Implementation.ProjectOnToViewportSurfaceClamped(_handle, location, coordOrigin, false, true, out _);
	/// <inheritdoc cref="ProjectOnToRenderSubAreaSurfaceFractionClamped(Location, DiagonalOrientation2D)"/>
	/// <param name="location">The location in the world to project.</param>
	/// <param name="wasClamped">When this method returns, <see langword="true"/> if the location was outside the camera's view and the result was clamped to the edge of the
	/// rendered image; otherwise <see langword="false"/>.</param>
	/// <param name="coordOrigin">Which corner of this renderer's render sub-area should be considered as <c>(0, 0)</c>. Defaults to <see cref="DiagonalOrientation2D.UpLeft"/>.</param>
	public XYPair<float> ProjectOnToRenderSubAreaSurfaceFractionClamped(Location location, out bool wasClamped, DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft) => Implementation.ProjectOnToViewportSurfaceClamped(_handle, location, coordOrigin, false, true, out wasClamped);

	/// <summary>
	/// Sets the sub-area of the <see cref="TargetWindow"/> or <see cref="TargetBuffer"/> this renderer should actually render in to.
	/// This is useful for creating picture-in-picture effects or splitscreen effects, often when using this renderer inside a <see cref="RendererCompositor"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This method specifies the sub-area via specific pixel values. If the render target is a window, and the window is resized, the sub area
	/// will not change in either size or offset, maintaining the strictly specified <paramref name="pixelOffset"/> and <paramref name="pixelDimensions"/> at
	/// all times.
	/// </para>
	/// <para>
	/// By contrast, <see cref="SetRenderSubAreaFraction"/> works with fractional values and therefore can dynamically update with window resizes.
	/// </para>
	/// </remarks>
	/// <param name="anchor">Which edge or corner of the target window/buffer the <paramref name="pixelOffset"/> is specified relative to.
	/// Can specify <see cref="Orientation2D.None"/> to mean the centre of the window/buffer.</param>
	/// <param name="pixelOffset">
	/// How far from the given <paramref name="anchor"/> the sub-area should "start" at.
	/// Ambiguous values (e.g. a non-zero Y component for a <see cref="Orientation2D.Left">Left</see>-edge <paramref name="anchor"/>) move rightward/upward for positive X/Y and leftward/downward for negative X/Y.
	/// </param>
	/// <param name="pixelDimensions">The size of the sub-area in exact pixel dimensions. Both <c>X</c> and <c>Y</c> must be positive.</param>
	/// <seealso cref="SetRenderSubAreaFraction"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SetRenderSubAreaPixels(Orientation2D anchor, XYPair<int> pixelOffset, XYPair<int> pixelDimensions) => Implementation.SetTargetViewportDimensionsByPixel(_handle, anchor, pixelOffset, pixelDimensions);
	
	/// <summary>
	/// Sets the sub-area of the <see cref="TargetWindow"/> or <see cref="TargetBuffer"/> this renderer should actually render in to.
	/// This is useful for creating picture-in-picture effects or splitscreen effects, often when using this renderer inside a <see cref="RendererCompositor"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This method specifies the sub-area via fractional values. If the render target is a window, and the window is resized, the sub area
	/// will change in both actual pixel size and offset, maintaining the requested <paramref name="fractionalOffset"/> and <paramref name="fractionalDimensions"/> at
	/// all times.
	/// </para>
	/// <para>
	/// By contrast, <see cref="SetRenderSubAreaPixels"/> works with exact pixel values and therefore remains stable with window resizes.
	/// </para>
	/// </remarks>
	/// <param name="anchor">Which edge or corner of the target window/buffer the <paramref name="fractionalOffset"/> is specified relative to.
	/// Can specify <see cref="Orientation2D.None"/> to mean the centre of the window/buffer.</param>
	/// <param name="fractionalOffset">
	/// How far from the given <paramref name="anchor"/> the sub-area should "start" at, as a fraction of the target window/buffer (e.g. <c>0f</c> means 0%, <c>1f</c> means 100%).
	/// Ambiguous values (e.g. a non-zero Y component for a <see cref="Orientation2D.Left">Left</see>-edge <paramref name="anchor"/>) move rightward/upward for positive X/Y and leftward/downward for negative X/Y.
	/// </param>
	/// <param name="fractionalDimensions">The size of the sub-area as a fraction of the target window/buffer dimensions. Both <c>X</c> and <c>Y</c> must be positive.</param>
	/// <seealso cref="SetRenderSubAreaFraction"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void SetRenderSubAreaFraction(Orientation2D anchor, XYPair<float> fractionalOffset, XYPair<float> fractionalDimensions) => Implementation.SetTargetViewportDimensionsByFraction(_handle, anchor, fractionalOffset, fractionalDimensions);

	/// <summary>
	/// Gets the current size of the render sub-area for this Renderer, in pixels.
	/// </summary>
	/// <returns>The calculated sub-area dimensions according to previously set sub-area pixel/fraction values and the target window/buffer's current dimensions.
	/// If no sub-area has been set, this will simply return the target window/buffer's dimensions.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public XYPair<int> GetRenderSubAreaPixelDimensions() => Implementation.GetTargetViewportDimensionsByPixel(_handle);

	/// <summary>
	/// Gets the current offset of the render sub-area for this Renderer, in pixels.
	/// </summary>
	/// <returns>The calculated sub-area offset according to previously set sub-area pixel/fraction values and the target window/buffer's current dimensions.
	/// If no sub-area has been set, this will simply return the target window/buffer's dimensions.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public XYPair<int> GetRenderSubAreaPixelOffset(DiagonalOrientation2D coordOrigin = DiagonalOrientation2D.UpLeft) => Implementation.GetTargetViewportOffsetByPixel(_handle, coordOrigin);

	/// <summary>
	/// Gets the current size of this renderer's whole render target (e.g. its <see cref="TargetWindow"/> or <see cref="TargetBuffer"/>), in pixels.
	/// </summary>
	/// <remarks>
	/// <para>
	/// This is the size of the entire target, ignoring any render sub-area set with <see cref="SetRenderSubAreaPixels"/> or <see cref="SetRenderSubAreaFraction"/>.
	/// Use <see cref="GetRenderSubAreaPixelDimensions"/> for the size of the region this renderer actually draws in to.
	/// </para>
	/// <para>
	/// For a window this is the size of its framebuffer, which on displays with scaling enabled is larger than the window's <see cref="Window.LogicalSize"/>.
	/// For a renderer whose output is shown in a UI framework control (via one of the UI framework integrations), this is the size of the image being
	/// rendered, which follows the control's size in pixels unless an internal render resolution has been set on the control.
	/// </para>
	/// </remarks>
	/// <returns>The current pixel dimensions of this renderer's render target.</returns>
	/// <seealso cref="GetRenderTargetLogicalDimensions"/>
	/// <seealso cref="GetRenderSubAreaPixelDimensions"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public XYPair<int> GetRenderTargetPixelDimensions() => Implementation.GetTargetDimensionsByPixel(_handle);

	/// <summary>
	/// Gets the current size of this renderer's whole render target in the operating system's own (logical) units; i.e. the coordinate space that mouse cursor positions are reported in.
	/// </summary>
	/// <remarks>
	/// <para>
	/// On displays with scaling enabled, this differs from <see cref="GetRenderTargetPixelDimensions"/> by the display's scale factor (for example, a window on a
	/// display with 200% scaling has logical dimensions half the size of its pixel dimensions). For a window, this is its <see cref="Window.LogicalSize"/>.
	/// </para>
	/// <para>
	/// For a renderer whose output is shown in a UI framework control (via one of the UI framework integrations), this is the control's size in the
	/// framework's own units (e.g. device-independent pixels), which is the space that the integration reports mouse cursor positions in.
	/// For targets that aren't shown by the operating system or a UI framework (such as <see cref="RenderOutputBuffer"/>s), this is the same as
	/// <see cref="GetRenderTargetPixelDimensions"/>.
	/// </para>
	/// </remarks>
	/// <returns>The current logical dimensions of this renderer's render target.</returns>
	/// <seealso cref="GetRenderTargetPixelDimensions"/>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public XYPair<int> GetRenderTargetLogicalDimensions() => Implementation.GetTargetLogicalDimensions(_handle);

	internal bool RendersVerticallyFlipped => Implementation.GetRendersVerticallyFlipped(_handle);

	// It's a bit messy having this here but it does just about make sense. Still- if this ever evolves in to something more it might be worth revisiting.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal void SetRenderTargetCursorStyle(MouseCursorStyle style) => Implementation.SetTargetCursorStyle(_handle, style);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal void MarkSubAreaAsHandledDownstream(bool isHandledDownstream) => Implementation.MarkSubAreaAsHandledDownstream(_handle, isHandledDownstream);

	/// <inheritdoc />
	public override string ToString() => $"Renderer {(IsDisposed ? "(Disposed)" : $"\"{GetNameAsNewStringObject()}\"")}";

	#region Disposal
	/// <inheritdoc />
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Dispose() => Implementation.Dispose(_handle);

	internal bool IsDisposed {
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get => Implementation.IsDisposed(_handle);
	}
	#endregion

	#region Equality
	/// <inheritdoc />
	public bool Equals(Renderer other) => _handle == other._handle && ReferenceEquals(_impl, other._impl);
	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is Renderer other && Equals(other);
	/// <inheritdoc />
	public override int GetHashCode() => HashCode.Combine((UIntPtr) _handle, _impl);
	/// <see cref="Equals(Renderer)"/>
	public static bool operator ==(Renderer left, Renderer right) => left.Equals(right);
	/// <see cref="Equals(Renderer)"/>
	public static bool operator !=(Renderer left, Renderer right) => !left.Equals(right);
	#endregion
}