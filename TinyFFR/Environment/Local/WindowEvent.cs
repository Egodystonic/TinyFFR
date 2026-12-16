// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

namespace Egodystonic.TinyFFR.Environment.Local;

public enum WindowEventType {
	Other = 0,
	Shown = 1,
	Hidden = 2,
	Moved = 3,
	Resized = 4,
	Minimized = 5,
	Maximized = 6,
	Restored = 7,
	MouseEntered = 8,
	MouseLeft = 9,
	FocusGained = 10,
	FocusLost = 11,
	CloseRequested = 12,
	DisplayChanged = 13
}

public readonly record struct WindowEvent {
	public WindowEventType Type { get; init; }
	public XYPair<int> NewPosition { get; init; }
	public XYPair<int> NewSize { get; init; }
	public XYPair<int> NewLogicalSize { get; init; }
	public XYPair<int> NewViewportDimensions { get; init; }

	public WindowEvent(WindowEventType type) : this(type, default, default, default, default) { }
	public WindowEvent(XYPair<int> newPosition) : this(WindowEventType.Moved, newPosition, default, default, default) { }
	public WindowEvent(XYPair<int> newSize, XYPair<int> newLogicalSize, XYPair<int> newViewportDimensions) : this(WindowEventType.Resized, default, newSize, newLogicalSize, newViewportDimensions) { }
	public WindowEvent(WindowEventType type, XYPair<int> newPosition, XYPair<int> newSize, XYPair<int> newLogicalSize, XYPair<int> newViewportDimensions) {
		Type = type;
		NewPosition = newPosition;
		NewSize = newSize;
		NewLogicalSize = newLogicalSize;
		NewViewportDimensions = newViewportDimensions;
	}

	public override string ToString() {
		return Type switch {
			WindowEventType.Moved => $"{Type} (to {NewPosition})",
			WindowEventType.Resized => $"{Type} (to {NewSize}; logical size {NewLogicalSize}; viewport {NewViewportDimensions})",
			_ => Type.ToString()
		};
	}
}
