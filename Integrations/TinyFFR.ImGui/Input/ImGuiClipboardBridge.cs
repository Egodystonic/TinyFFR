// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Egodystonic.TinyFFR.Environment.Input;
using Hexa.NET.ImGui;

namespace Egodystonic.TinyFFR.DearImGui.Input;

sealed unsafe class ImGuiClipboardBridge : IDisposable {
	GCHandle _selfHandle;
	char[] _charBuffer = Array.Empty<char>();
	byte* _utf8Buffer;
	int _utf8BufferCapacity;

	public ILatestInputRetriever? Source { get; set; }

	public void Install(ImGuiPlatformIOPtr platformIo) {
		if (!_selfHandle.IsAllocated) _selfHandle = GCHandle.Alloc(this);
		platformIo.PlatformClipboardUserData = (void*) GCHandle.ToIntPtr(_selfHandle);
		platformIo.PlatformGetClipboardTextFn = (void*) (delegate* unmanaged[Cdecl]<nint, byte*>) &GetClipboardText;
		platformIo.PlatformSetClipboardTextFn = (void*) (delegate* unmanaged[Cdecl]<nint, byte*, void>) &SetClipboardText;
	}

	static ImGuiClipboardBridge? FromCurrentContext() {
		var userData = ImGui.GetPlatformIO().PlatformClipboardUserData;
		return userData == null ? null : GCHandle.FromIntPtr((nint) userData).Target as ImGuiClipboardBridge;
	}

	static byte* EmptyUtf8String => (byte*) Unsafe.AsPointer(ref MemoryMarshal.GetReference("\0"u8));

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	static byte* GetClipboardText(nint context) {
		try {
			var bridge = FromCurrentContext();
			return bridge == null ? EmptyUtf8String : bridge.ReadFromSource();
		}
		catch (Exception e) {
			Log.Error("Could not read the clipboard for ImGui.", e);
			return EmptyUtf8String;
		}
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	static void SetClipboardText(nint context, byte* text) {
		try {
			FromCurrentContext()?.WriteToSource(text);
		}
		catch (Exception e) {
			Log.Error("Could not write ImGui's text to the clipboard.", e);
		}
	}

	byte* ReadFromSource() {
		var clipboard = Source?.Clipboard;
		if (clipboard == null) return EmptyUtf8String;
		var length = clipboard.GetClipboardTextLength();
		if (_charBuffer.Length < length) _charBuffer = new char[length];
		var written = clipboard.CopyClipboardText(_charBuffer);
		return WriteUtf8(_charBuffer.AsSpan(0, written));
	}

	void WriteToSource(byte* utf8Text) {
		var clipboard = Source?.Clipboard;
		if (clipboard == null || utf8Text == null) return;
		var bytes = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(utf8Text);
		var charCount = Encoding.UTF8.GetCharCount(bytes);
		if (_charBuffer.Length < charCount) _charBuffer = new char[charCount];
		var written = Encoding.UTF8.GetChars(bytes, _charBuffer);
		clipboard.SetClipboardText(_charBuffer.AsSpan(0, written));
	}

	byte* WriteUtf8(ReadOnlySpan<char> text) {
		var required = Encoding.UTF8.GetMaxByteCount(text.Length) + 1;
		if (required > _utf8BufferCapacity) {
			NativeMemory.Free(_utf8Buffer);
			_utf8Buffer = null;
			_utf8BufferCapacity = 0;
			_utf8Buffer = (byte*) NativeMemory.Alloc((nuint) required);
			_utf8BufferCapacity = required;
		}
		var byteCount = Encoding.UTF8.GetBytes(text, new Span<byte>(_utf8Buffer, _utf8BufferCapacity - 1));
		_utf8Buffer[byteCount] = 0;
		return _utf8Buffer;
	}

	public void Dispose() {
		Source = null;
		NativeMemory.Free(_utf8Buffer);
		_utf8Buffer = null;
		_utf8BufferCapacity = 0;
		if (_selfHandle.IsAllocated) _selfHandle.Free();
	}
}
