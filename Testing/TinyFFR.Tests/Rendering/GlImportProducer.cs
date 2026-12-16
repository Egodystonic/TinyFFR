// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Runtime.InteropServices;

namespace Egodystonic.TinyFFR.Rendering;

sealed unsafe class GlImportProducer : IDisposable {
	const string EglLib = "libEGL.so.1";
	const int EGL_EXTENSIONS = 0x3055;
	const int EGL_NONE = 0x3038;
	const int EGL_OPENGL_API = 0x30A2;
	const int EGL_PLATFORM_DEVICE_EXT = 0x313F;
	const int EGL_DEVICE_UUID_EXT = 0x335C;
	const int EGL_CONTEXT_MAJOR_VERSION = 0x3098;
	const int EGL_CONTEXT_MINOR_VERSION = 0x30FB;
	const int EGL_CONTEXT_OPENGL_PROFILE_MASK = 0x30FD;
	const uint GL_TEXTURE_2D = 0x0DE1;
	const uint GL_RGBA8 = 0x8058;
	const uint GL_FRAMEBUFFER = 0x8D40;
	const uint GL_COLOR_ATTACHMENT0 = 0x8CE0;
	const uint GL_FRAMEBUFFER_COMPLETE = 0x8CD5;
	const uint GL_COLOR_BUFFER_BIT = 0x4000;
	const uint GL_SCISSOR_TEST = 0x0C11;
	const uint GL_TEXTURE_TILING_EXT = 0x9580;
	const uint GL_DEDICATED_MEMORY_OBJECT_EXT = 0x9581;
	const uint GL_OPTIMAL_TILING_EXT = 0x9584;
	const uint GL_HANDLE_TYPE_OPAQUE_FD_EXT = 0x9586;
	const uint GL_DEVICE_UUID_EXT = 0x9597;
	const uint GL_DRIVER_UUID_EXT = 0x9598;
	const uint GL_LAYOUT_TRANSFER_SRC_EXT = 0x9592;
	const uint GL_NUM_EXTENSIONS = 0x821D;
	const uint GL_EXTENSIONS = 0x1F03;

	[DllImport(EglLib)] static extern nint eglGetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name);
	[DllImport(EglLib)] static extern nint eglQueryString(nint display, int name);
	[DllImport(EglLib)] static extern int eglInitialize(nint display, out int major, out int minor);
	[DllImport(EglLib)] static extern int eglTerminate(nint display);
	[DllImport(EglLib)] static extern int eglBindAPI(int api);
	[DllImport(EglLib)] static extern nint eglCreateContext(nint display, nint config, nint shareContext, int* attribs);
	[DllImport(EglLib)] static extern int eglDestroyContext(nint display, nint context);
	[DllImport(EglLib)] static extern int eglMakeCurrent(nint display, nint draw, nint read, nint context);

	readonly struct Slot {
		public required uint MemoryObject { get; init; }
		public required uint Texture { get; init; }
		public required uint Framebuffer { get; init; }
		public required uint ReadySemaphore { get; init; }
		public required uint ReleasedSemaphore { get; init; }
	}

	readonly nint _display;
	readonly nint _context;
	readonly Slot[] _slots;
	readonly XYPair<int> _dimensions;

	delegate* unmanaged<uint, uint, byte*> _getStringi;
	delegate* unmanaged<uint, int*, void> _getIntegerv;
	delegate* unmanaged<uint> _getError;
	delegate* unmanaged<uint, void> _enable;
	delegate* unmanaged<uint, void> _disable;
	delegate* unmanaged<int, uint*, void> _genTextures;
	delegate* unmanaged<int, uint*, void> _deleteTextures;
	delegate* unmanaged<uint, uint, void> _bindTexture;
	delegate* unmanaged<uint, uint, int, void> _texParameteri;
	delegate* unmanaged<int, uint*, void> _genFramebuffers;
	delegate* unmanaged<int, uint*, void> _deleteFramebuffers;
	delegate* unmanaged<uint, uint, void> _bindFramebuffer;
	delegate* unmanaged<uint, uint, uint, uint, int, void> _framebufferTexture2D;
	delegate* unmanaged<uint, uint> _checkFramebufferStatus;
	delegate* unmanaged<int, int, int, int, void> _viewport;
	delegate* unmanaged<int, int, int, int, void> _scissor;
	delegate* unmanaged<float, float, float, float, void> _clearColor;
	delegate* unmanaged<uint, void> _clear;
	delegate* unmanaged<void> _flush;
	delegate* unmanaged<void> _finish;
	delegate* unmanaged<uint, byte*, void> _getUnsignedBytevEXT;
	delegate* unmanaged<uint, uint, byte*, void> _getUnsignedBytei_vEXT;
	delegate* unmanaged<int, uint*, void> _createMemoryObjectsEXT;
	delegate* unmanaged<int, uint*, void> _deleteMemoryObjectsEXT;
	delegate* unmanaged<uint, uint, int*, void> _memoryObjectParameterivEXT;
	delegate* unmanaged<uint, ulong, uint, int, void> _importMemoryFdEXT;
	delegate* unmanaged<uint, int, uint, int, int, uint, ulong, void> _texStorageMem2DEXT;
	delegate* unmanaged<int, uint*, void> _genSemaphoresEXT;
	delegate* unmanaged<int, uint*, void> _deleteSemaphoresEXT;
	delegate* unmanaged<uint, uint, int, void> _importSemaphoreFdEXT;
	delegate* unmanaged<uint, uint, uint*, uint, uint*, uint*, void> _waitSemaphoreEXT;
	delegate* unmanaged<uint, uint, uint*, uint, uint*, uint*, void> _signalSemaphoreEXT;

	GlImportProducer(nint display, nint context, ImportableRenderSurface surface) {
		_display = display;
		_context = context;
		_dimensions = surface.Dimensions;
		LoadEntryPoints();
		_slots = new Slot[surface.ImageCount];
		for (var i = 0; i < _slots.Length; ++i) _slots[i] = ImportSlot(surface, i);
	}

	public static GlImportProducer? TryCreate(ImportableRenderSurface surface, out string reasonIfNull) {
		reasonIfNull = "";
		if (!OperatingSystem.IsLinux() || surface.Capabilities.ImageHandleType != ImportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor) {
			reasonIfNull = "GL producer test only applies to the Linux opaque fd handle type.";
			return null;
		}
		try {
			var clientExtensions = Marshal.PtrToStringAnsi(eglQueryString(0, EGL_EXTENSIONS)) ?? "";
			if (!clientExtensions.Contains("EGL_EXT_device_enumeration") || !clientExtensions.Contains("EGL_EXT_platform_device")) {
				reasonIfNull = "EGL device enumeration is unavailable.";
				return null;
			}
			var queryDevices = (delegate* unmanaged<int, nint*, int*, int>) eglGetProcAddress("eglQueryDevicesEXT");
			var queryDeviceString = (delegate* unmanaged<nint, int, nint>) eglGetProcAddress("eglQueryDeviceStringEXT");
			var queryDeviceBinary = (delegate* unmanaged<nint, int, nint, byte*, nint*, int>) eglGetProcAddress("eglQueryDeviceBinaryEXT");
			var getPlatformDisplay = (delegate* unmanaged<int, nint, int*, nint>) eglGetProcAddress("eglGetPlatformDisplayEXT");
			if (queryDevices == null || queryDeviceString == null || queryDeviceBinary == null || getPlatformDisplay == null) {
				reasonIfNull = "Required EGL device extension entry points are unavailable.";
				return null;
			}
			Span<byte> requiredUuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DeviceUuidLengthBytes];
			surface.CopyDeviceUuid(requiredUuid);
			int count;
			queryDevices(0, null, &count);
			var devices = new nint[count];
			fixed (nint* p = devices) queryDevices(count, p, &count);
			foreach (var device in devices) {
				var extensions = Marshal.PtrToStringAnsi(queryDeviceString(device, EGL_EXTENSIONS)) ?? "";
				if (!extensions.Contains("EGL_EXT_device_persistent_id")) continue;
				var uuid = new byte[16];
				nint size = 0;
				fixed (byte* p = uuid) {
					if (queryDeviceBinary(device, EGL_DEVICE_UUID_EXT, 16, p, &size) == 0 || size != 16) continue;
				}
				if (!uuid.AsSpan().SequenceEqual(requiredUuid)) continue;
				var attribs = stackalloc int[] { EGL_NONE };
				var display = getPlatformDisplay(EGL_PLATFORM_DEVICE_EXT, device, attribs);
				if (display == 0 || eglInitialize(display, out _, out _) == 0) continue;
				var displayExtensions = Marshal.PtrToStringAnsi(eglQueryString(display, EGL_EXTENSIONS)) ?? "";
				if (!displayExtensions.Contains("EGL_KHR_surfaceless_context") || !displayExtensions.Contains("EGL_KHR_no_config_context") || eglBindAPI(EGL_OPENGL_API) == 0) {
					eglTerminate(display);
					continue;
				}
				var contextAttribs = stackalloc int[] { EGL_CONTEXT_MAJOR_VERSION, 4, EGL_CONTEXT_MINOR_VERSION, 5, EGL_CONTEXT_OPENGL_PROFILE_MASK, 1, EGL_NONE };
				var context = eglCreateContext(display, 0, 0, contextAttribs);
				if (context == 0 || eglMakeCurrent(display, 0, 0, context) == 0) {
					if (context != 0) eglDestroyContext(display, context);
					eglTerminate(display);
					continue;
				}
				if (!HasRequiredGlExtensions()) {
					eglMakeCurrent(display, 0, 0, 0);
					eglDestroyContext(display, context);
					eglTerminate(display);
					reasonIfNull = "GL_EXT_memory_object_fd / GL_EXT_semaphore_fd are unavailable.";
					return null;
				}
				return new GlImportProducer(display, context, surface);
			}
			reasonIfNull = "No EGL device matches the Vulkan device UUID.";
			return null;
		}
		catch (DllNotFoundException) {
			reasonIfNull = "libEGL is unavailable.";
			return null;
		}
	}

	static bool HasRequiredGlExtensions() {
		var getIntegerv = (delegate* unmanaged<uint, int*, void>) eglGetProcAddress("glGetIntegerv");
		var getStringi = (delegate* unmanaged<uint, uint, byte*>) eglGetProcAddress("glGetStringi");
		if (getIntegerv == null || getStringi == null) return false;
		int count;
		getIntegerv(GL_NUM_EXTENSIONS, &count);
		var found = 0;
		for (var i = 0u; i < count; ++i) {
			var name = Marshal.PtrToStringAnsi((nint) getStringi(GL_EXTENSIONS, i));
			if (name is "GL_EXT_memory_object_fd" or "GL_EXT_semaphore_fd") ++found;
		}
		return found == 2;
	}

	static nint Proc(string name) {
		var p = eglGetProcAddress(name);
		return p != 0 ? p : throw new InvalidOperationException($"GL entry point {name} unavailable.");
	}

	void LoadEntryPoints() {
		_getStringi = (delegate* unmanaged<uint, uint, byte*>) Proc("glGetStringi");
		_getIntegerv = (delegate* unmanaged<uint, int*, void>) Proc("glGetIntegerv");
		_getError = (delegate* unmanaged<uint>) Proc("glGetError");
		_enable = (delegate* unmanaged<uint, void>) Proc("glEnable");
		_disable = (delegate* unmanaged<uint, void>) Proc("glDisable");
		_genTextures = (delegate* unmanaged<int, uint*, void>) Proc("glGenTextures");
		_deleteTextures = (delegate* unmanaged<int, uint*, void>) Proc("glDeleteTextures");
		_bindTexture = (delegate* unmanaged<uint, uint, void>) Proc("glBindTexture");
		_texParameteri = (delegate* unmanaged<uint, uint, int, void>) Proc("glTexParameteri");
		_genFramebuffers = (delegate* unmanaged<int, uint*, void>) Proc("glGenFramebuffers");
		_deleteFramebuffers = (delegate* unmanaged<int, uint*, void>) Proc("glDeleteFramebuffers");
		_bindFramebuffer = (delegate* unmanaged<uint, uint, void>) Proc("glBindFramebuffer");
		_framebufferTexture2D = (delegate* unmanaged<uint, uint, uint, uint, int, void>) Proc("glFramebufferTexture2D");
		_checkFramebufferStatus = (delegate* unmanaged<uint, uint>) Proc("glCheckFramebufferStatus");
		_viewport = (delegate* unmanaged<int, int, int, int, void>) Proc("glViewport");
		_scissor = (delegate* unmanaged<int, int, int, int, void>) Proc("glScissor");
		_clearColor = (delegate* unmanaged<float, float, float, float, void>) Proc("glClearColor");
		_clear = (delegate* unmanaged<uint, void>) Proc("glClear");
		_flush = (delegate* unmanaged<void>) Proc("glFlush");
		_finish = (delegate* unmanaged<void>) Proc("glFinish");
		_getUnsignedBytevEXT = (delegate* unmanaged<uint, byte*, void>) Proc("glGetUnsignedBytevEXT");
		_getUnsignedBytei_vEXT = (delegate* unmanaged<uint, uint, byte*, void>) Proc("glGetUnsignedBytei_vEXT");
		_createMemoryObjectsEXT = (delegate* unmanaged<int, uint*, void>) Proc("glCreateMemoryObjectsEXT");
		_deleteMemoryObjectsEXT = (delegate* unmanaged<int, uint*, void>) Proc("glDeleteMemoryObjectsEXT");
		_memoryObjectParameterivEXT = (delegate* unmanaged<uint, uint, int*, void>) Proc("glMemoryObjectParameterivEXT");
		_importMemoryFdEXT = (delegate* unmanaged<uint, ulong, uint, int, void>) Proc("glImportMemoryFdEXT");
		_texStorageMem2DEXT = (delegate* unmanaged<uint, int, uint, int, int, uint, ulong, void>) Proc("glTexStorageMem2DEXT");
		_genSemaphoresEXT = (delegate* unmanaged<int, uint*, void>) Proc("glGenSemaphoresEXT");
		_deleteSemaphoresEXT = (delegate* unmanaged<int, uint*, void>) Proc("glDeleteSemaphoresEXT");
		_importSemaphoreFdEXT = (delegate* unmanaged<uint, uint, int, void>) Proc("glImportSemaphoreFdEXT");
		_waitSemaphoreEXT = (delegate* unmanaged<uint, uint, uint*, uint, uint*, uint*, void>) Proc("glWaitSemaphoreEXT");
		_signalSemaphoreEXT = (delegate* unmanaged<uint, uint, uint*, uint, uint*, uint*, void>) Proc("glSignalSemaphoreEXT");
	}

	void ThrowIfGlError(string where) {
		var error = _getError();
		if (error != 0) throw new InvalidOperationException($"GL error 0x{error:X} after {where}.");
	}

	public (byte[] DeviceUuid, byte[] DriverUuid) GetGlUuids() {
		var device = new byte[16];
		var driver = new byte[16];
		fixed (byte* d = device) _getUnsignedBytei_vEXT(GL_DEVICE_UUID_EXT, 0, d);
		fixed (byte* d = driver) _getUnsignedBytevEXT(GL_DRIVER_UUID_EXT, d);
		return (device, driver);
	}

	Slot ImportSlot(ImportableRenderSurface surface, int index) {
		var exported = surface.ExtractImage(index);
		uint memory, texture, framebuffer, ready, released;
		_createMemoryObjectsEXT(1, &memory);
		if (exported.IsDedicatedAllocation) {
			var one = 1;
			_memoryObjectParameterivEXT(memory, GL_DEDICATED_MEMORY_OBJECT_EXT, &one);
		}
		_importMemoryFdEXT(memory, (ulong) exported.ImageSizeBytes, GL_HANDLE_TYPE_OPAQUE_FD_EXT, (int) exported.ImageHandle.AsInteger);
		_genTextures(1, &texture);
		_bindTexture(GL_TEXTURE_2D, texture);
		_texParameteri(GL_TEXTURE_2D, GL_TEXTURE_TILING_EXT, (int) GL_OPTIMAL_TILING_EXT);
		_texStorageMem2DEXT(GL_TEXTURE_2D, 1, GL_RGBA8, _dimensions.X, _dimensions.Y, memory, 0UL);
		_bindTexture(GL_TEXTURE_2D, 0);
		_genFramebuffers(1, &framebuffer);
		_bindFramebuffer(GL_FRAMEBUFFER, framebuffer);
		_framebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, texture, 0);
		var status = _checkFramebufferStatus(GL_FRAMEBUFFER);
		if (status != GL_FRAMEBUFFER_COMPLETE) throw new InvalidOperationException($"Imported framebuffer incomplete: 0x{status:X}.");
		_bindFramebuffer(GL_FRAMEBUFFER, 0);
		_genSemaphoresEXT(1, &ready);
		_genSemaphoresEXT(1, &released);
		_importSemaphoreFdEXT(ready, GL_HANDLE_TYPE_OPAQUE_FD_EXT, (int) exported.ReadySemaphoreHandle.AsInteger);
		_importSemaphoreFdEXT(released, GL_HANDLE_TYPE_OPAQUE_FD_EXT, (int) exported.ReleasedSemaphoreHandle.AsInteger);
		ThrowIfGlError("importing image " + index);
		return new Slot { MemoryObject = memory, Texture = texture, Framebuffer = framebuffer, ReadySemaphore = ready, ReleasedSemaphore = released };
	}

	public void RenderInto(int index, bool mustWaitForRelease, ColorVect lowerRows, ColorVect upperQuarterRows) {
		var slot = _slots[index];
		var texture = slot.Texture;
		var layout = GL_LAYOUT_TRANSFER_SRC_EXT;
		if (mustWaitForRelease) _waitSemaphoreEXT(slot.ReleasedSemaphore, 0, null, 1, &texture, &layout);
		_bindFramebuffer(GL_FRAMEBUFFER, slot.Framebuffer);
		_viewport(0, 0, _dimensions.X, _dimensions.Y);
		_disable(GL_SCISSOR_TEST);
		_clearColor(lowerRows.Red, lowerRows.Green, lowerRows.Blue, lowerRows.Alpha);
		_clear(GL_COLOR_BUFFER_BIT);
		_enable(GL_SCISSOR_TEST);
		_scissor(0, _dimensions.Y * 3 / 4, _dimensions.X, _dimensions.Y - _dimensions.Y * 3 / 4);
		_clearColor(upperQuarterRows.Red, upperQuarterRows.Green, upperQuarterRows.Blue, upperQuarterRows.Alpha);
		_clear(GL_COLOR_BUFFER_BIT);
		_disable(GL_SCISSOR_TEST);
		_bindFramebuffer(GL_FRAMEBUFFER, 0);
		_signalSemaphoreEXT(slot.ReadySemaphore, 0, null, 1, &texture, &layout);
		_flush();
		ThrowIfGlError("rendering into image " + index);
	}

	public void Dispose() {
		_finish();
		foreach (var slot in _slots) {
			var memory = slot.MemoryObject;
			var texture = slot.Texture;
			var framebuffer = slot.Framebuffer;
			var ready = slot.ReadySemaphore;
			var released = slot.ReleasedSemaphore;
			_deleteFramebuffers(1, &framebuffer);
			_deleteTextures(1, &texture);
			_deleteMemoryObjectsEXT(1, &memory);
			_deleteSemaphoresEXT(1, &ready);
			_deleteSemaphoresEXT(1, &released);
		}
		_finish();
		eglMakeCurrent(_display, 0, 0, 0);
		eglDestroyContext(_display, _context);
		eglTerminate(_display);
	}
}
