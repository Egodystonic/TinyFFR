// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Runtime.InteropServices;

namespace Egodystonic.TinyFFR.NoesisGui.Gpu.Gl;

static unsafe class Egl {
	const string LibName = "libEGL.so.1";

	public const int EGL_EXTENSIONS = 0x3055;
	public const int EGL_NONE = 0x3038;
	public const int EGL_OPENGL_API = 0x30A2;
	public const int EGL_PLATFORM_DEVICE_EXT = 0x313F;
	public const int EGL_DEVICE_UUID_EXT = 0x335C;
	public const int EGL_DRIVER_UUID_EXT = 0x335D;
	public const int EGL_RENDERER_EXT = 0x335F;
	public const int EGL_DRM_DEVICE_FILE_EXT = 0x3233;
	public const int EGL_CONTEXT_MAJOR_VERSION = 0x3098;
	public const int EGL_CONTEXT_MINOR_VERSION = 0x30FB;
	public const int EGL_CONTEXT_OPENGL_PROFILE_MASK = 0x30FD;
	public const int EGL_CONTEXT_OPENGL_CORE_PROFILE_BIT = 0x1;

	[DllImport(LibName, EntryPoint = "eglGetProcAddress")] static extern nint GetProcAddressNative(byte* name);
	[DllImport(LibName, EntryPoint = "eglQueryString")] public static extern nint QueryStringNative(nint display, int name);
	[DllImport(LibName, EntryPoint = "eglInitialize")] public static extern int Initialize(nint display, int* major, int* minor);
	[DllImport(LibName, EntryPoint = "eglTerminate")] public static extern int Terminate(nint display);
	[DllImport(LibName, EntryPoint = "eglBindAPI")] public static extern int BindApi(int api);
	[DllImport(LibName, EntryPoint = "eglCreateContext")] public static extern nint CreateContext(nint display, nint config, nint shareContext, int* attribs);
	[DllImport(LibName, EntryPoint = "eglDestroyContext")] public static extern int DestroyContext(nint display, nint context);
	[DllImport(LibName, EntryPoint = "eglMakeCurrent")] public static extern int MakeCurrent(nint display, nint draw, nint read, nint context);
	[DllImport(LibName, EntryPoint = "eglGetCurrentContext")] public static extern nint GetCurrentContext();
	[DllImport(LibName, EntryPoint = "eglGetError")] public static extern int GetError();

	static delegate* unmanaged<int, nint*, int*, int> _queryDevices;
	static delegate* unmanaged<nint, int, nint> _queryDeviceString;
	static delegate* unmanaged<nint, int, nint, byte*, nint*, int> _queryDeviceBinary;
	static delegate* unmanaged<int, nint, int*, nint> _getPlatformDisplay;
	static bool _deviceExtensionsLoaded;

	public static nint GetProcAddress(string name) {
		var len = name.Length;
		var buffer = stackalloc byte[len + 1];
		for (var i = 0; i < len; ++i) buffer[i] = (byte) name[i];
		buffer[len] = 0;
		return GetProcAddressNative(buffer);
	}

	public static string QueryString(nint display, int name) {
		var p = QueryStringNative(display, name);
		return p == 0 ? "" : Marshal.PtrToStringAnsi(p) ?? "";
	}

	public static bool TryLoadDeviceExtensions(out string? failureReason) {
		if (_deviceExtensionsLoaded) {
			failureReason = null;
			return true;
		}
		var clientExtensions = QueryString(0, EGL_EXTENSIONS);
		if (!clientExtensions.Contains("EGL_EXT_device_enumeration", StringComparison.Ordinal) || !clientExtensions.Contains("EGL_EXT_platform_device", StringComparison.Ordinal)) {
			failureReason = "the EGL implementation does not support device enumeration (EGL_EXT_device_enumeration / EGL_EXT_platform_device)";
			return false;
		}
		_queryDevices = (delegate* unmanaged<int, nint*, int*, int>) GetProcAddress("eglQueryDevicesEXT");
		_queryDeviceString = (delegate* unmanaged<nint, int, nint>) GetProcAddress("eglQueryDeviceStringEXT");
		_queryDeviceBinary = (delegate* unmanaged<nint, int, nint, byte*, nint*, int>) GetProcAddress("eglQueryDeviceBinaryEXT");
		_getPlatformDisplay = (delegate* unmanaged<int, nint, int*, nint>) GetProcAddress("eglGetPlatformDisplayEXT");
		if (_queryDevices == null || _queryDeviceString == null || _getPlatformDisplay == null) {
			failureReason = "the EGL device enumeration entry points could not be loaded";
			return false;
		}
		_deviceExtensionsLoaded = true;
		failureReason = null;
		return true;
	}

	public static nint[] QueryDevices() {
		int count;
		if (_queryDevices(0, null, &count) == 0 || count <= 0) return Array.Empty<nint>();
		var result = new nint[count];
		fixed (nint* p = result) {
			if (_queryDevices(count, p, &count) == 0) return Array.Empty<nint>();
		}
		return result.AsSpan(0, count).ToArray();
	}

	public static string QueryDeviceString(nint device, int name) {
		var p = _queryDeviceString(device, name);
		return p == 0 ? "" : Marshal.PtrToStringAnsi(p) ?? "";
	}

	public static bool TryQueryDeviceUuid(nint device, int name, Span<byte> dest) {
		if (_queryDeviceBinary == null || dest.Length < 16) return false;
		nint size = 0;
		fixed (byte* p = dest) {
			if (_queryDeviceBinary(device, name, 16, p, &size) == 0) return false;
		}
		return size == 16;
	}

	public static nint GetPlatformDisplay(nint device) {
		var attribs = stackalloc int[] { EGL_NONE };
		return _getPlatformDisplay(EGL_PLATFORM_DEVICE_EXT, device, attribs);
	}
}
