// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;

namespace Egodystonic.TinyFFR.Environment.Input.Local;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
readonly struct RawLocalWindowEvent {
	public readonly UIntPtr WindowHandle;
	public readonly int EventType;
	public readonly int Padding;

	public RawLocalWindowEvent(UIntPtr windowHandle, int eventType) {
		WindowHandle = windowHandle;
		EventType = eventType;
	}

	public override string ToString() => $"Window 0x{WindowHandle:X} event {EventType}";
}
