// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Runtime.InteropServices;

namespace Egodystonic.TinyFFR.NoesisGui.Gpu.Gl;

static unsafe class Gl {
	public const uint GL_EXTENSIONS = 0x1F03;
	public const uint GL_NUM_EXTENSIONS = 0x821D;
	public const uint GL_TEXTURE_2D = 0x0DE1;
	public const uint GL_RGBA8 = 0x8058;
	public const uint GL_RGBA = 0x1908;
	public const uint GL_UNSIGNED_BYTE = 0x1401;
	public const uint GL_FRAMEBUFFER = 0x8D40;
	public const uint GL_READ_FRAMEBUFFER = 0x8CA8;
	public const uint GL_COLOR_ATTACHMENT0 = 0x8CE0;
	public const uint GL_RENDERBUFFER = 0x8D41;
	public const uint GL_DEPTH24_STENCIL8 = 0x88F0;
	public const uint GL_DEPTH_STENCIL_ATTACHMENT = 0x821A;
	public const uint GL_FRAMEBUFFER_COMPLETE = 0x8CD5;
	public const uint GL_COLOR_BUFFER_BIT = 0x4000;
	public const uint GL_STENCIL_BUFFER_BIT = 0x400;
	public const uint GL_DEPTH_BUFFER_BIT = 0x100;
	public const uint GL_SCISSOR_TEST = 0x0C11;
	public const uint GL_PACK_ALIGNMENT = 0x0D05;
	public const uint GL_TEXTURE_TILING_EXT = 0x9580;
	public const uint GL_DEDICATED_MEMORY_OBJECT_EXT = 0x9581;
	public const uint GL_OPTIMAL_TILING_EXT = 0x9584;
	public const uint GL_HANDLE_TYPE_OPAQUE_FD_EXT = 0x9586;
	public const uint GL_LAYOUT_TRANSFER_SRC_EXT = 0x9592;
	public const int GL_TRUE = 1;
	const int MaxPendingErrorFlags = 16;

	public static delegate* unmanaged<uint, uint, byte*> GetStringi;
	public static delegate* unmanaged<uint, int*, void> GetIntegerv;
	public static delegate* unmanaged<uint> GetError;
	public static delegate* unmanaged<uint, void> Disable;
	public static delegate* unmanaged<int, uint*, void> GenTextures;
	public static delegate* unmanaged<int, uint*, void> DeleteTextures;
	public static delegate* unmanaged<uint, uint, void> BindTexture;
	public static delegate* unmanaged<uint, uint, int, void> TexParameteri;
	public static delegate* unmanaged<uint, int, uint, int, int, void> TexStorage2D;
	public static delegate* unmanaged<int, uint*, void> GenFramebuffers;
	public static delegate* unmanaged<int, uint*, void> DeleteFramebuffers;
	public static delegate* unmanaged<uint, uint, void> BindFramebuffer;
	public static delegate* unmanaged<uint, uint, uint, uint, int, void> FramebufferTexture2D;
	public static delegate* unmanaged<uint, uint> CheckFramebufferStatus;
	public static delegate* unmanaged<int, uint*, void> GenRenderbuffers;
	public static delegate* unmanaged<int, uint*, void> DeleteRenderbuffers;
	public static delegate* unmanaged<uint, uint, void> BindRenderbuffer;
	public static delegate* unmanaged<uint, uint, int, int, void> RenderbufferStorage;
	public static delegate* unmanaged<uint, uint, uint, uint, void> FramebufferRenderbuffer;
	public static delegate* unmanaged<int, int, int, int, void> Viewport;
	public static delegate* unmanaged<byte, byte, byte, byte, void> ColorMask;
	public static delegate* unmanaged<byte, void> DepthMask;
	public static delegate* unmanaged<uint, void> StencilMask;
	public static delegate* unmanaged<float, float, float, float, void> ClearColor;
	public static delegate* unmanaged<int, void> ClearStencil;
	public static delegate* unmanaged<uint, void> Clear;
	public static delegate* unmanaged<uint, int, void> PixelStorei;
	public static delegate* unmanaged<int, int, int, int, uint, uint, void*, void> ReadPixels;
	public static delegate* unmanaged<void> Finish;
	public static delegate* unmanaged<void> Flush;

	public static delegate* unmanaged<int, uint*, void> CreateMemoryObjectsEXT;
	public static delegate* unmanaged<int, uint*, void> DeleteMemoryObjectsEXT;
	public static delegate* unmanaged<uint, uint, int*, void> MemoryObjectParameterivEXT;
	public static delegate* unmanaged<uint, ulong, uint, int, void> ImportMemoryFdEXT;
	public static delegate* unmanaged<uint, int, uint, int, int, uint, ulong, void> TexStorageMem2DEXT;
	public static delegate* unmanaged<int, uint*, void> GenSemaphoresEXT;
	public static delegate* unmanaged<int, uint*, void> DeleteSemaphoresEXT;
	public static delegate* unmanaged<uint, uint, int, void> ImportSemaphoreFdEXT;
	public static delegate* unmanaged<uint, uint, uint*, uint, uint*, uint*, void> WaitSemaphoreEXT;
	public static delegate* unmanaged<uint, uint, uint*, uint, uint*, uint*, void> SignalSemaphoreEXT;

	static bool _coreLoaded;

	public static bool TryLoadCore(out string? failureReason) {
		if (_coreLoaded) {
			failureReason = null;
			return true;
		}
		try {
			GetStringi = (delegate* unmanaged<uint, uint, byte*>) Require("glGetStringi");
			GetIntegerv = (delegate* unmanaged<uint, int*, void>) Require("glGetIntegerv");
			GetError = (delegate* unmanaged<uint>) Require("glGetError");
			Disable = (delegate* unmanaged<uint, void>) Require("glDisable");
			GenTextures = (delegate* unmanaged<int, uint*, void>) Require("glGenTextures");
			DeleteTextures = (delegate* unmanaged<int, uint*, void>) Require("glDeleteTextures");
			BindTexture = (delegate* unmanaged<uint, uint, void>) Require("glBindTexture");
			TexParameteri = (delegate* unmanaged<uint, uint, int, void>) Require("glTexParameteri");
			TexStorage2D = (delegate* unmanaged<uint, int, uint, int, int, void>) Require("glTexStorage2D");
			GenFramebuffers = (delegate* unmanaged<int, uint*, void>) Require("glGenFramebuffers");
			DeleteFramebuffers = (delegate* unmanaged<int, uint*, void>) Require("glDeleteFramebuffers");
			BindFramebuffer = (delegate* unmanaged<uint, uint, void>) Require("glBindFramebuffer");
			FramebufferTexture2D = (delegate* unmanaged<uint, uint, uint, uint, int, void>) Require("glFramebufferTexture2D");
			CheckFramebufferStatus = (delegate* unmanaged<uint, uint>) Require("glCheckFramebufferStatus");
			GenRenderbuffers = (delegate* unmanaged<int, uint*, void>) Require("glGenRenderbuffers");
			DeleteRenderbuffers = (delegate* unmanaged<int, uint*, void>) Require("glDeleteRenderbuffers");
			BindRenderbuffer = (delegate* unmanaged<uint, uint, void>) Require("glBindRenderbuffer");
			RenderbufferStorage = (delegate* unmanaged<uint, uint, int, int, void>) Require("glRenderbufferStorage");
			FramebufferRenderbuffer = (delegate* unmanaged<uint, uint, uint, uint, void>) Require("glFramebufferRenderbuffer");
			Viewport = (delegate* unmanaged<int, int, int, int, void>) Require("glViewport");
			ColorMask = (delegate* unmanaged<byte, byte, byte, byte, void>) Require("glColorMask");
			DepthMask = (delegate* unmanaged<byte, void>) Require("glDepthMask");
			StencilMask = (delegate* unmanaged<uint, void>) Require("glStencilMask");
			ClearColor = (delegate* unmanaged<float, float, float, float, void>) Require("glClearColor");
			ClearStencil = (delegate* unmanaged<int, void>) Require("glClearStencil");
			Clear = (delegate* unmanaged<uint, void>) Require("glClear");
			PixelStorei = (delegate* unmanaged<uint, int, void>) Require("glPixelStorei");
			ReadPixels = (delegate* unmanaged<int, int, int, int, uint, uint, void*, void>) Require("glReadPixels");
			Finish = (delegate* unmanaged<void>) Require("glFinish");
			Flush = (delegate* unmanaged<void>) Require("glFlush");
		}
		catch (InvalidOperationException e) {
			failureReason = e.Message;
			return false;
		}
		CreateMemoryObjectsEXT = (delegate* unmanaged<int, uint*, void>) Egl.GetProcAddress("glCreateMemoryObjectsEXT");
		DeleteMemoryObjectsEXT = (delegate* unmanaged<int, uint*, void>) Egl.GetProcAddress("glDeleteMemoryObjectsEXT");
		MemoryObjectParameterivEXT = (delegate* unmanaged<uint, uint, int*, void>) Egl.GetProcAddress("glMemoryObjectParameterivEXT");
		ImportMemoryFdEXT = (delegate* unmanaged<uint, ulong, uint, int, void>) Egl.GetProcAddress("glImportMemoryFdEXT");
		TexStorageMem2DEXT = (delegate* unmanaged<uint, int, uint, int, int, uint, ulong, void>) Egl.GetProcAddress("glTexStorageMem2DEXT");
		GenSemaphoresEXT = (delegate* unmanaged<int, uint*, void>) Egl.GetProcAddress("glGenSemaphoresEXT");
		DeleteSemaphoresEXT = (delegate* unmanaged<int, uint*, void>) Egl.GetProcAddress("glDeleteSemaphoresEXT");
		ImportSemaphoreFdEXT = (delegate* unmanaged<uint, uint, int, void>) Egl.GetProcAddress("glImportSemaphoreFdEXT");
		WaitSemaphoreEXT = (delegate* unmanaged<uint, uint, uint*, uint, uint*, uint*, void>) Egl.GetProcAddress("glWaitSemaphoreEXT");
		SignalSemaphoreEXT = (delegate* unmanaged<uint, uint, uint*, uint, uint*, uint*, void>) Egl.GetProcAddress("glSignalSemaphoreEXT");
		_coreLoaded = true;
		failureReason = null;
		return true;
	}

	public static bool ExternalObjectEntryPointsLoaded => CreateMemoryObjectsEXT != null && DeleteMemoryObjectsEXT != null && MemoryObjectParameterivEXT != null
		&& ImportMemoryFdEXT != null && TexStorageMem2DEXT != null && GenSemaphoresEXT != null && DeleteSemaphoresEXT != null
		&& ImportSemaphoreFdEXT != null && WaitSemaphoreEXT != null && SignalSemaphoreEXT != null;

	static nint Require(string name) {
		var p = Egl.GetProcAddress(name);
		if (p == 0) throw new InvalidOperationException($"the OpenGL entry point {name} is unavailable");
		return p;
	}

	public static bool HasExtension(string name) {
		int count;
		GetIntegerv(GL_NUM_EXTENSIONS, &count);
		for (var i = 0u; i < count; ++i) {
			var ext = Marshal.PtrToStringAnsi((nint) GetStringi(GL_EXTENSIONS, i));
			if (String.Equals(ext, name, StringComparison.Ordinal)) return true;
		}
		return false;
	}

	public static void ClearPendingErrors() {
		for (var i = 0; i < MaxPendingErrorFlags; ++i) {
			if (GetError() == 0) return;
		}
	}

	public static void ThrowIfError(string operation) {
		var error = GetError();
		if (error != 0) throw new InvalidOperationException($"OpenGL error 0x{error:X} during {operation}.");
	}
}
