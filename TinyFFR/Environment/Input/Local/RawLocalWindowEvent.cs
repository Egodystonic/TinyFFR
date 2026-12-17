// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;

namespace Egodystonic.TinyFFR.Environment.Input.Local;

[StructLayout(LayoutKind.Explicit, Pack = 1, Size = 16)]
readonly struct RawLocalWindowEvent {
	[FieldOffset(0)]
	public readonly UIntPtr WindowHandle;
	[FieldOffset(8)]
	public readonly int EventType;

	public RawLocalWindowEvent(UIntPtr windowHandle, int eventType) {
		WindowHandle = windowHandle;
		EventType = eventType;
	}

	public override string ToString() => $"Window 0x{WindowHandle:X} event {EventType}";
}
