// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

namespace Egodystonic.TinyFFR.Environment.Local;

/// <summary>
/// Enumerates the kinds of <see cref="WindowEvent"/> that can be delivered to a handler set via <see cref="Window.SetEventHandler(System.Action{Window, WindowEvent})"/>.
/// </summary>
/// <remarks>
/// Which events are reported (and when) is ultimately decided by the operating system and windowing system.
/// For example, some windowing systems (such as Wayland on Linux) never report that a window has been minimized.
/// </remarks>
public enum WindowEventType {
	/// <summary>
	/// An event that does not correspond to any other value. Reserved; not currently delivered.
	/// </summary>
	Other = 0,
	/// <summary>
	/// The window was shown.
	/// </summary>
	Shown = 1,
	/// <summary>
	/// The window was hidden.
	/// </summary>
	Hidden = 2,
	/// <summary>
	/// The window was moved. Its new position is given in <see cref="WindowEvent.NewPosition"/>.
	/// </summary>
	Moved = 3,
	/// <summary>
	/// The window's size changed. Its new sizes are given in <see cref="WindowEvent.NewSize"/>, <see cref="WindowEvent.NewLogicalSize"/>,
	/// and <see cref="WindowEvent.NewViewportDimensions"/>.
	/// </summary>
	Resized = 4,
	/// <summary>
	/// The window was minimized.
	/// </summary>
	Minimized = 5,
	/// <summary>
	/// The window was maximized.
	/// </summary>
	Maximized = 6,
	/// <summary>
	/// The window was restored from being minimized or maximized.
	/// </summary>
	Restored = 7,
	/// <summary>
	/// The mouse cursor moved over the window.
	/// </summary>
	MouseEntered = 8,
	/// <summary>
	/// The mouse cursor moved off the window.
	/// </summary>
	MouseLeft = 9,
	/// <summary>
	/// The window gained keyboard focus.
	/// </summary>
	FocusGained = 10,
	/// <summary>
	/// The window lost keyboard focus.
	/// </summary>
	FocusLost = 11,
	/// <summary>
	/// The user asked to close the window (e.g. by clicking its close button).
	/// </summary>
	/// <remarks>
	/// The window is not closed automatically; dispose it if you wish to close it.
	/// Closing any window also sets <see cref="Egodystonic.TinyFFR.Environment.Input.ILatestInputRetriever.UserQuitRequested"/>, so this event is how you can tell which window was closed.
	/// </remarks>
	CloseRequested = 12,
	/// <summary>
	/// The window moved to a different display.
	/// </summary>
	DisplayChanged = 13
}

/// <summary>
/// Describes a change to a <see cref="Window"/>, as delivered to a handler set via <see cref="Window.SetEventHandler(System.Action{Window, WindowEvent})"/>.
/// </summary>
/// <remarks>
/// Only the properties relevant to the event's <see cref="Type"/> are set; all others are <see langword="default"/>.
/// </remarks>
public readonly record struct WindowEvent {
	/// <summary>
	/// The kind of event this is.
	/// </summary>
	public WindowEventType Type { get; init; }
	/// <summary>
	/// For <see cref="WindowEventType.Moved"/> events, the window's position (as <see cref="Window.Position"/> would report it) at the time the event was delivered.
	/// </summary>
	public XYPair<int> NewPosition { get; init; }
	/// <summary>
	/// For <see cref="WindowEventType.Resized"/> events, the window's size (as <see cref="Window.Size"/> would report it) at the time the event was delivered.
	/// </summary>
	public XYPair<int> NewSize { get; init; }
	/// <summary>
	/// For <see cref="WindowEventType.Resized"/> events, the window's logical size (as <see cref="Window.LogicalSize"/> would report it) at the time the event was delivered.
	/// </summary>
	public XYPair<int> NewLogicalSize { get; init; }
	/// <summary>
	/// For <see cref="WindowEventType.Resized"/> events, the size in pixels of the area renderers draw in to at the time the event was delivered.
	/// </summary>
	public XYPair<int> NewViewportDimensions { get; init; }

	/// <summary>
	/// Creates an event of the given <paramref name="type"/> with no other data.
	/// </summary>
	/// <param name="type">The kind of event.</param>
	public WindowEvent(WindowEventType type) : this(type, default, default, default, default) { }
	/// <summary>
	/// Creates a <see cref="WindowEventType.Moved"/> event.
	/// </summary>
	/// <param name="newPosition">The window's new position.</param>
	public WindowEvent(XYPair<int> newPosition) : this(WindowEventType.Moved, newPosition, default, default, default) { }
	/// <summary>
	/// Creates a <see cref="WindowEventType.Resized"/> event.
	/// </summary>
	/// <param name="newSize">The window's new size.</param>
	/// <param name="newLogicalSize">The window's new logical size.</param>
	/// <param name="newViewportDimensions">The new size in pixels of the area renderers draw in to.</param>
	public WindowEvent(XYPair<int> newSize, XYPair<int> newLogicalSize, XYPair<int> newViewportDimensions) : this(WindowEventType.Resized, default, newSize, newLogicalSize, newViewportDimensions) { }
	/// <summary>
	/// Creates an event with every property specified.
	/// </summary>
	/// <param name="type">The kind of event.</param>
	/// <param name="newPosition">The value for <see cref="NewPosition"/>.</param>
	/// <param name="newSize">The value for <see cref="NewSize"/>.</param>
	/// <param name="newLogicalSize">The value for <see cref="NewLogicalSize"/>.</param>
	/// <param name="newViewportDimensions">The value for <see cref="NewViewportDimensions"/>.</param>
	public WindowEvent(WindowEventType type, XYPair<int> newPosition, XYPair<int> newSize, XYPair<int> newLogicalSize, XYPair<int> newViewportDimensions) {
		Type = type;
		NewPosition = newPosition;
		NewSize = newSize;
		NewLogicalSize = newLogicalSize;
		NewViewportDimensions = newViewportDimensions;
	}

	/// <inheritdoc/>
	public override string ToString() {
		return Type switch {
			WindowEventType.Moved => $"{Type} (to {NewPosition})",
			WindowEventType.Resized => $"{Type} (to {NewSize}; logical size {NewLogicalSize}; viewport {NewViewportDimensions})",
			_ => Type.ToString()
		};
	}
}
