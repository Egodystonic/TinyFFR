// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Collections.Generic;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Rendering;

namespace Egodystonic.TinyFFR.NoesisGui.Gpu.Gl;

sealed unsafe class GlNoesisDevice : INoesisGpuDevice {
	static readonly Dictionary<nint, int> _displayRefCounts = new();
	readonly nint _display;
	readonly nint _context;
	readonly string? _sharedFramesUnavailableReason;
	bool _isDisposed;

	public Noesis.RenderDevice RenderDevice { get; }
	public bool ImagesStoreRowsTopToBottom => false;
	public string? SharedFramesUnavailableReason => _sharedFramesUnavailableReason;

	GlNoesisDevice(nint display, nint context, string? sharedFramesUnavailableReason) {
		_display = display;
		_context = context;
		_sharedFramesUnavailableReason = sharedFramesUnavailableReason;
		RenderDevice = new Noesis.RenderDeviceGL(false);
	}

	public static GlNoesisDevice Create(NoesisGpuDeviceIds ids, string? surfaceUnavailableReason) {
		if (!Egl.TryLoadDeviceExtensions(out var eglFailure)) throw new InvalidOperationException($"Could not create an OpenGL context for NoesisGUI: {eglFailure}.");
		var devices = Egl.QueryDevices();
		if (devices.Length == 0) throw new InvalidOperationException("Could not create an OpenGL context for NoesisGUI: no EGL devices were found.");

		var sharedReason = surfaceUnavailableReason;
		Span<byte> uuid = stackalloc byte[NoesisGpuDeviceIds.UuidLength];
		if (ids.HasIds) {
			foreach (var device in devices) {
				if (!Egl.TryQueryDeviceUuid(device, Egl.EGL_DEVICE_UUID_EXT, uuid) || !uuid.SequenceEqual(ids.DeviceUuid)) continue;
				var driverMismatch = Egl.TryQueryDeviceUuid(device, Egl.EGL_DRIVER_UUID_EXT, uuid) && !uuid.SequenceEqual(ids.DriverUuid);
				if (!TryCreateContext(device, out var display, out var context)) continue;
				if (driverMismatch) sharedReason ??= "the OpenGL driver on TinyFFR's GPU is not the same driver TinyFFR's Vulkan renderer uses";
				sharedReason ??= CheckExternalObjectSupport();
				return new GlNoesisDevice(display, context, sharedReason);
			}
			sharedReason ??= "no EGL device matches the GPU TinyFFR is rendering with";
		}

		for (var pass = 0; pass < 2; ++pass) {
			foreach (var device in devices) {
				var extensions = Egl.QueryDeviceString(device, Egl.EGL_EXTENSIONS);
				var isHardware = extensions.Contains("EGL_EXT_device_drm", StringComparison.Ordinal) && Egl.QueryDeviceString(device, Egl.EGL_DRM_DEVICE_FILE_EXT).Length > 0;
				if (pass == 0 && !isHardware) continue;
				if (pass == 1 && isHardware) continue;
				if (!TryCreateContext(device, out var display, out var context)) continue;
				sharedReason ??= "TinyFFR's GPU could not be identified";
				return new GlNoesisDevice(display, context, sharedReason);
			}
		}
		throw new InvalidOperationException("Could not create an OpenGL 4.5 context for NoesisGUI on any EGL device.");
	}

	static string? CheckExternalObjectSupport() {
		if (!Gl.HasExtension("GL_EXT_memory_object_fd") || !Gl.HasExtension("GL_EXT_semaphore_fd") || !Gl.ExternalObjectEntryPointsLoaded) {
			return "the OpenGL driver does not support GL_EXT_memory_object_fd and GL_EXT_semaphore_fd";
		}
		return null;
	}

	static bool TryCreateContext(nint device, out nint display, out nint context) {
		context = 0;
		display = Egl.GetPlatformDisplay(device);
		if (display == 0) return false;
		int major, minor;
		if (Egl.Initialize(display, &major, &minor) == 0) return false;
		AddDisplayRef(display);
		var displayExtensions = Egl.QueryString(display, Egl.EGL_EXTENSIONS);
		if (!displayExtensions.Contains("EGL_KHR_surfaceless_context", StringComparison.Ordinal) || !displayExtensions.Contains("EGL_KHR_no_config_context", StringComparison.Ordinal) || Egl.BindApi(Egl.EGL_OPENGL_API) == 0) {
			ReleaseDisplayRef(display);
			return false;
		}
		var attribs = stackalloc int[] {
			Egl.EGL_CONTEXT_MAJOR_VERSION, 4,
			Egl.EGL_CONTEXT_MINOR_VERSION, 5,
			Egl.EGL_CONTEXT_OPENGL_PROFILE_MASK, Egl.EGL_CONTEXT_OPENGL_CORE_PROFILE_BIT,
			Egl.EGL_NONE
		};
		context = Egl.CreateContext(display, 0, 0, attribs);
		if (context == 0 || Egl.MakeCurrent(display, 0, 0, context) == 0 || !Gl.TryLoadCore(out _)) {
			if (context != 0) Egl.DestroyContext(display, context);
			context = 0;
			ReleaseDisplayRef(display);
			return false;
		}
		return true;
	}

	static void AddDisplayRef(nint display) {
		_displayRefCounts.TryGetValue(display, out var count);
		_displayRefCounts[display] = count + 1;
	}

	static void ReleaseDisplayRef(nint display) {
		if (!_displayRefCounts.TryGetValue(display, out var count)) return;
		if (count > 1) {
			_displayRefCounts[display] = count - 1;
			return;
		}
		_displayRefCounts.Remove(display);
		Egl.Terminate(display);
	}

	public void MakeCurrent() {
		ObjectDisposedException.ThrowIf(_isDisposed, this);
		if (Egl.GetCurrentContext() == _context) return;
		if (Egl.MakeCurrent(_display, 0, 0, _context) == 0) throw new InvalidOperationException($"Could not make the NoesisGUI OpenGL context current (EGL error 0x{Egl.GetError():X}).");
	}

	public INoesisSharedFrameTarget? TryAttachShared(ImportableRenderSurface surface, out string? failureReason) {
		if (_sharedFramesUnavailableReason != null) {
			failureReason = _sharedFramesUnavailableReason;
			return null;
		}
		if (surface.Capabilities.ImageHandleType != ImportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor) {
			failureReason = $"the importable render surface uses {surface.Capabilities.ImageHandleType} images, which OpenGL can not import";
			return null;
		}
		MakeCurrent();
		try {
			failureReason = null;
			return new GlSharedFrameTarget(surface);
		}
		catch (InvalidOperationException e) {
			failureReason = e.Message;
			return null;
		}
	}

	public INoesisCpuFrameTarget AttachCpu(XYPair<int> dimensions) {
		MakeCurrent();
		return new GlCpuFrameTarget(dimensions);
	}

	public void Dispose() {
		if (_isDisposed) return;
		try {
			if (Egl.GetCurrentContext() != _context) Egl.MakeCurrent(_display, 0, 0, _context);
			RenderDevice.Dispose();
			Egl.MakeCurrent(_display, 0, 0, 0);
			Egl.DestroyContext(_display, _context);
			ReleaseDisplayRef(_display);
		}
		finally {
			_isDisposed = true;
		}
	}
}

unsafe struct GlFramebuffer {
	public uint Framebuffer;
	public uint DepthStencil;

	public static GlFramebuffer Create(uint colorTexture, XYPair<int> dimensions) {
		uint fbo, rbo;
		Gl.GenFramebuffers(1, &fbo);
		Gl.GenRenderbuffers(1, &rbo);
		Gl.BindRenderbuffer(Gl.GL_RENDERBUFFER, rbo);
		Gl.RenderbufferStorage(Gl.GL_RENDERBUFFER, Gl.GL_DEPTH24_STENCIL8, dimensions.X, dimensions.Y);
		Gl.BindRenderbuffer(Gl.GL_RENDERBUFFER, 0);
		Gl.BindFramebuffer(Gl.GL_FRAMEBUFFER, fbo);
		Gl.FramebufferTexture2D(Gl.GL_FRAMEBUFFER, Gl.GL_COLOR_ATTACHMENT0, Gl.GL_TEXTURE_2D, colorTexture, 0);
		Gl.FramebufferRenderbuffer(Gl.GL_FRAMEBUFFER, Gl.GL_DEPTH_STENCIL_ATTACHMENT, Gl.GL_RENDERBUFFER, rbo);
		var status = Gl.CheckFramebufferStatus(Gl.GL_FRAMEBUFFER);
		Gl.BindFramebuffer(Gl.GL_FRAMEBUFFER, 0);
		var result = new GlFramebuffer { Framebuffer = fbo, DepthStencil = rbo };
		if (status != Gl.GL_FRAMEBUFFER_COMPLETE) {
			result.Delete();
			throw new InvalidOperationException($"the OpenGL framebuffer for NoesisGUI is incomplete (status 0x{status:X})");
		}
		return result;
	}

	public void RenderNoesis(Noesis.Renderer renderer, XYPair<int> dimensions) {
		renderer.RenderOffscreen();
		Gl.BindFramebuffer(Gl.GL_FRAMEBUFFER, Framebuffer);
		Gl.Viewport(0, 0, dimensions.X, dimensions.Y);
		Gl.Disable(Gl.GL_SCISSOR_TEST);
		Gl.ColorMask(1, 1, 1, 1);
		Gl.DepthMask(1);
		Gl.StencilMask(0xFFFFFFFFu);
		Gl.ClearColor(0f, 0f, 0f, 0f);
		Gl.ClearStencil(0);
		Gl.Clear(Gl.GL_COLOR_BUFFER_BIT | Gl.GL_STENCIL_BUFFER_BIT | Gl.GL_DEPTH_BUFFER_BIT);
		renderer.Render();
	}

	public void Delete() {
		var fbo = Framebuffer;
		var rbo = DepthStencil;
		if (fbo != 0) Gl.DeleteFramebuffers(1, &fbo);
		if (rbo != 0) Gl.DeleteRenderbuffers(1, &rbo);
		Framebuffer = 0;
		DepthStencil = 0;
	}
}

sealed unsafe class GlSharedFrameTarget : INoesisSharedFrameTarget {
	readonly ImportableRenderSurface _surface;
	readonly XYPair<int> _dimensions;
	readonly uint[] _memoryObjects;
	readonly uint[] _textures;
	readonly uint[] _readySemaphores;
	readonly uint[] _releasedSemaphores;
	readonly GlFramebuffer[] _framebuffers;

	public GlSharedFrameTarget(ImportableRenderSurface surface) {
		_surface = surface;
		_dimensions = surface.Dimensions;
		var count = surface.ImageCount;
		_memoryObjects = new uint[count];
		_textures = new uint[count];
		_readySemaphores = new uint[count];
		_releasedSemaphores = new uint[count];
		_framebuffers = new GlFramebuffer[count];
		Gl.ClearPendingErrors();
		try {
			for (var i = 0; i < count; ++i) ImportImage(i);
		}
		catch {
			DeleteObjects();
			throw;
		}
	}

	void ImportImage(int index) {
		var image = _surface.ExtractImage(index);
		uint memory;
		Gl.CreateMemoryObjectsEXT(1, &memory);
		_memoryObjects[index] = memory;
		if (image.IsDedicatedAllocation) {
			var one = Gl.GL_TRUE;
			Gl.MemoryObjectParameterivEXT(memory, Gl.GL_DEDICATED_MEMORY_OBJECT_EXT, &one);
		}
		Gl.ImportMemoryFdEXT(memory, (ulong) image.ImageSizeBytes, Gl.GL_HANDLE_TYPE_OPAQUE_FD_EXT, (int) image.ImageHandle.AsInteger);
		uint texture;
		Gl.GenTextures(1, &texture);
		_textures[index] = texture;
		Gl.BindTexture(Gl.GL_TEXTURE_2D, texture);
		Gl.TexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_TILING_EXT, (int) Gl.GL_OPTIMAL_TILING_EXT);
		Gl.TexStorageMem2DEXT(Gl.GL_TEXTURE_2D, 1, Gl.GL_RGBA8, _dimensions.X, _dimensions.Y, memory, 0UL);
		Gl.BindTexture(Gl.GL_TEXTURE_2D, 0);
		uint ready, released;
		Gl.GenSemaphoresEXT(1, &ready);
		Gl.GenSemaphoresEXT(1, &released);
		_readySemaphores[index] = ready;
		_releasedSemaphores[index] = released;
		Gl.ImportSemaphoreFdEXT(ready, Gl.GL_HANDLE_TYPE_OPAQUE_FD_EXT, (int) image.ReadySemaphoreHandle.AsInteger);
		Gl.ImportSemaphoreFdEXT(released, Gl.GL_HANDLE_TYPE_OPAQUE_FD_EXT, (int) image.ReleasedSemaphoreHandle.AsInteger);
		Gl.ThrowIfError("importing a shared image in to OpenGL");
		_framebuffers[index] = GlFramebuffer.Create(texture, _dimensions);
	}

	public bool TryRenderFrame(Noesis.Renderer renderer) {
		if (!_surface.TryAcquireNextImage(out var index, out var mustWaitForRelease)) return false;
		var texture = _textures[index];
		var layout = Gl.GL_LAYOUT_TRANSFER_SRC_EXT;
		try {
			if (mustWaitForRelease) Gl.WaitSemaphoreEXT(_releasedSemaphores[index], 0, null, 1, &texture, &layout);
			_framebuffers[index].RenderNoesis(renderer, _dimensions);
			Gl.BindFramebuffer(Gl.GL_FRAMEBUFFER, 0);
			Gl.SignalSemaphoreEXT(_readySemaphores[index], 0, null, 1, &texture, &layout);
			Gl.Flush();
		}
		catch {
			_surface.PresentImage(index, false);
			throw;
		}
		_surface.PresentImage(index, true);
		return true;
	}

	void DeleteObjects() {
		for (var i = 0; i < _textures.Length; ++i) {
			_framebuffers[i].Delete();
			var texture = _textures[i];
			var memory = _memoryObjects[i];
			var ready = _readySemaphores[i];
			var released = _releasedSemaphores[i];
			if (texture != 0) Gl.DeleteTextures(1, &texture);
			if (memory != 0) Gl.DeleteMemoryObjectsEXT(1, &memory);
			if (ready != 0) Gl.DeleteSemaphoresEXT(1, &ready);
			if (released != 0) Gl.DeleteSemaphoresEXT(1, &released);
			_textures[i] = _memoryObjects[i] = _readySemaphores[i] = _releasedSemaphores[i] = 0;
		}
	}

	public void Dispose() {
		Gl.Finish();
		DeleteObjects();
		Gl.Finish();
	}
}

sealed unsafe class GlCpuFrameTarget : INoesisCpuFrameTarget {
	readonly XYPair<int> _dimensions;
	uint _texture;
	GlFramebuffer _framebuffer;

	public GlCpuFrameTarget(XYPair<int> dimensions) {
		_dimensions = dimensions;
		Gl.ClearPendingErrors();
		uint texture;
		Gl.GenTextures(1, &texture);
		_texture = texture;
		Gl.BindTexture(Gl.GL_TEXTURE_2D, texture);
		Gl.TexStorage2D(Gl.GL_TEXTURE_2D, 1, Gl.GL_RGBA8, dimensions.X, dimensions.Y);
		Gl.BindTexture(Gl.GL_TEXTURE_2D, 0);
		try {
			Gl.ThrowIfError("creating the NoesisGUI OpenGL render target");
			_framebuffer = GlFramebuffer.Create(texture, dimensions);
		}
		catch {
			Dispose();
			throw;
		}
	}

	public void RenderFrame(Noesis.Renderer renderer, Span<TexelRgba32> bottomRowFirstDestination) {
		_framebuffer.RenderNoesis(renderer, _dimensions);
		Gl.BindFramebuffer(Gl.GL_FRAMEBUFFER, 0);
		Gl.BindFramebuffer(Gl.GL_READ_FRAMEBUFFER, _framebuffer.Framebuffer);
		Gl.PixelStorei(Gl.GL_PACK_ALIGNMENT, 1);
		fixed (TexelRgba32* dest = bottomRowFirstDestination) {
			Gl.ReadPixels(0, 0, _dimensions.X, _dimensions.Y, Gl.GL_RGBA, Gl.GL_UNSIGNED_BYTE, dest);
		}
		Gl.BindFramebuffer(Gl.GL_READ_FRAMEBUFFER, 0);
	}

	public void Dispose() {
		_framebuffer.Delete();
		var texture = _texture;
		if (texture != 0) Gl.DeleteTextures(1, &texture);
		_texture = 0;
	}
}
