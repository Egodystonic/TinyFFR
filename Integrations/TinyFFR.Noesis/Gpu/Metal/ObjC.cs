// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Runtime.InteropServices;

namespace Egodystonic.TinyFFR.NoesisGui.Gpu.Metal;

[StructLayout(LayoutKind.Sequential)]
struct MtlClearColor {
	public double Red;
	public double Green;
	public double Blue;
	public double Alpha;
}

[StructLayout(LayoutKind.Sequential)]
struct MtlRegion {
	public nuint X;
	public nuint Y;
	public nuint Z;
	public nuint Width;
	public nuint Height;
	public nuint Depth;
}

static unsafe class ObjC {
	const string LibObjCPath = "/usr/lib/libobjc.A.dylib";
	const string MetalFrameworkPath = "/System/Library/Frameworks/Metal.framework/Metal";

	public const nuint PixelFormatRgba8Unorm = 70;
	public const nuint PixelFormatStencil8 = 253;
	public const nuint TextureUsageShaderRead = 0x1;
	public const nuint TextureUsageRenderTarget = 0x4;
	public const nuint StorageModeShared = 0;
	public const nuint StorageModePrivate = 2;
	public const nuint LoadActionClear = 2;
	public const nuint StoreActionDontCare = 0;
	public const nuint StoreActionStore = 1;

	[DllImport(LibObjCPath, EntryPoint = "sel_registerName")] static extern nint SelRegisterName(byte* name);
	[DllImport(LibObjCPath, EntryPoint = "objc_getClass")] static extern nint GetClassNative(byte* name);
	[DllImport(LibObjCPath, EntryPoint = "objc_autoreleasePoolPush")] public static extern nint AutoreleasePoolPush();
	[DllImport(LibObjCPath, EntryPoint = "objc_autoreleasePoolPop")] public static extern void AutoreleasePoolPop(nint pool);
	[DllImport(MetalFrameworkPath, EntryPoint = "MTLCreateSystemDefaultDevice")] public static extern nint MtlCreateSystemDefaultDevice();

	static readonly nint _msgSend = NativeLibrary.GetExport(NativeLibrary.Load(LibObjCPath), "objc_msgSend");

	public static readonly nint SelRelease = Selector("release");
	public static readonly nint SelNewCommandQueue = Selector("newCommandQueue");
	public static readonly nint SelCommandBuffer = Selector("commandBuffer");
	public static readonly nint SelCommit = Selector("commit");
	public static readonly nint SelWaitUntilCompleted = Selector("waitUntilCompleted");
	public static readonly nint SelEncodeWaitForEventValue = Selector("encodeWaitForEvent:value:");
	public static readonly nint SelEncodeSignalEventValue = Selector("encodeSignalEvent:value:");
	public static readonly nint SelTexture2DDescriptor = Selector("texture2DDescriptorWithPixelFormat:width:height:mipmapped:");
	public static readonly nint SelSetUsage = Selector("setUsage:");
	public static readonly nint SelSetStorageMode = Selector("setStorageMode:");
	public static readonly nint SelNewTextureWithDescriptor = Selector("newTextureWithDescriptor:");
	public static readonly nint SelNewTextureWithDescriptorIOSurfacePlane = Selector("newTextureWithDescriptor:iosurface:plane:");
	public static readonly nint SelRenderPassDescriptor = Selector("renderPassDescriptor");
	public static readonly nint SelColorAttachments = Selector("colorAttachments");
	public static readonly nint SelObjectAtIndexedSubscript = Selector("objectAtIndexedSubscript:");
	public static readonly nint SelStencilAttachment = Selector("stencilAttachment");
	public static readonly nint SelSetTexture = Selector("setTexture:");
	public static readonly nint SelSetLoadAction = Selector("setLoadAction:");
	public static readonly nint SelSetStoreAction = Selector("setStoreAction:");
	public static readonly nint SelSetClearColor = Selector("setClearColor:");
	public static readonly nint SelSetClearStencil = Selector("setClearStencil:");
	public static readonly nint SelRenderCommandEncoderWithDescriptor = Selector("renderCommandEncoderWithDescriptor:");
	public static readonly nint SelEndEncoding = Selector("endEncoding");
	public static readonly nint SelGetBytes = Selector("getBytes:bytesPerRow:fromRegion:mipmapLevel:");
	public static readonly nint ClassTextureDescriptor = Class("MTLTextureDescriptor");
	public static readonly nint ClassRenderPassDescriptor = Class("MTLRenderPassDescriptor");

	static nint Selector(string name) {
		var buffer = stackalloc byte[name.Length + 1];
		for (var i = 0; i < name.Length; ++i) buffer[i] = (byte) name[i];
		buffer[name.Length] = 0;
		return SelRegisterName(buffer);
	}

	static nint Class(string name) {
		var buffer = stackalloc byte[name.Length + 1];
		for (var i = 0; i < name.Length; ++i) buffer[i] = (byte) name[i];
		buffer[name.Length] = 0;
		return GetClassNative(buffer);
	}

	public static nint Send(nint receiver, nint selector) => ((delegate* unmanaged<nint, nint, nint>) _msgSend)(receiver, selector);
	public static nint Send(nint receiver, nint selector, nint arg) => ((delegate* unmanaged<nint, nint, nint, nint>) _msgSend)(receiver, selector, arg);
	public static nint SendIndex(nint receiver, nint selector, nuint arg) => ((delegate* unmanaged<nint, nint, nuint, nint>) _msgSend)(receiver, selector, arg);
	public static void SendVoid(nint receiver, nint selector) => ((delegate* unmanaged<nint, nint, void>) _msgSend)(receiver, selector);
	public static void SendVoid(nint receiver, nint selector, nint arg) => ((delegate* unmanaged<nint, nint, nint, void>) _msgSend)(receiver, selector, arg);
	public static void SendVoidUInt(nint receiver, nint selector, nuint arg) => ((delegate* unmanaged<nint, nint, nuint, void>) _msgSend)(receiver, selector, arg);
	public static void SendVoidUInt32(nint receiver, nint selector, uint arg) => ((delegate* unmanaged<nint, nint, uint, void>) _msgSend)(receiver, selector, arg);
	public static void SendVoidEventValue(nint receiver, nint selector, nint mtlEvent, ulong value) => ((delegate* unmanaged<nint, nint, nint, ulong, void>) _msgSend)(receiver, selector, mtlEvent, value);
	public static void SendVoidClearColor(nint receiver, nint selector, MtlClearColor color) => ((delegate* unmanaged<nint, nint, MtlClearColor, void>) _msgSend)(receiver, selector, color);
	public static nint SendTexture2DDescriptor(nuint pixelFormat, nuint width, nuint height) => ((delegate* unmanaged<nint, nint, nuint, nuint, nuint, byte, nint>) _msgSend)(ClassTextureDescriptor, SelTexture2DDescriptor, pixelFormat, width, height, 0);
	public static nint SendNewTextureWithIOSurface(nint device, nint descriptor, nint ioSurface) => ((delegate* unmanaged<nint, nint, nint, nint, nuint, nint>) _msgSend)(device, SelNewTextureWithDescriptorIOSurfacePlane, descriptor, ioSurface, 0);
	public static void SendGetBytes(nint texture, void* destination, nuint bytesPerRow, MtlRegion region) => ((delegate* unmanaged<nint, nint, void*, nuint, MtlRegion, nuint, void>) _msgSend)(texture, SelGetBytes, destination, bytesPerRow, region, 0);

	public static void Release(ref nint obj) {
		if (obj == 0) return;
		SendVoid(obj, SelRelease);
		obj = 0;
	}
}
