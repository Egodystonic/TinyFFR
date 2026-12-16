// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Environment.Input;

namespace Egodystonic.TinyFFR.NoesisGui.Input;

sealed class NoesisInputPump {
	const int MouseButtonCount = 5;
	const int OutsideViewCoord = -100_000;
	readonly bool[] _keyHeld = new bool[NoesisKeyMap.KeyCount];
	readonly double[] _keyRepeatDueSeconds = new double[NoesisKeyMap.KeyCount];
	readonly bool _synthesizeKeyRepeat;
	readonly double _keyRepeatDelaySeconds;
	readonly double _keyRepeatIntervalSeconds;
	int _heldKeyCount;
	int _heldMouseButtons;
	int _handledHeldMouseButtons;
	int _foreignHeldMouseButtons;
	XYPair<int> _lastMousePosition = new(Int32.MinValue, Int32.MinValue);
	bool _mouseWasAccepted = true;
	char _pendingHighSurrogate;

	public bool IsMouseOverUi { get; private set; }
	public bool IsCursorInsideArea { get; private set; }
	public bool WantsMouseInput => _mouseWasAccepted && (_handledHeldMouseButtons != 0 || (IsMouseOverUi && _foreignHeldMouseButtons == 0));

	public NoesisInputPump(bool synthesizeKeyRepeat, TimeSpan keyRepeatDelay, TimeSpan keyRepeatInterval) {
		_synthesizeKeyRepeat = synthesizeKeyRepeat;
		_keyRepeatDelaySeconds = keyRepeatDelay.TotalSeconds;
		_keyRepeatIntervalSeconds = keyRepeatInterval.TotalSeconds;
	}

	public void Pump(Noesis.View view, Noesis.FrameworkElement? content, ILatestKeyboardAndMouseInputRetriever input, float scale, XYPair<int> areaOffset, XYPair<int> areaSize, bool acceptMouseInput, bool acceptKeyboardInput, bool uiChanged, double nowSeconds) {
		if (acceptMouseInput) PumpMouse(view, content, input, scale, areaOffset, areaSize, uiChanged);
		else ReleaseMouse(view, content, input);
		if (acceptKeyboardInput) PumpKeyboard(view, input, nowSeconds);
		else ReleaseKeyboard(view);
	}

	void PumpMouse(Noesis.View view, Noesis.FrameworkElement? content, ILatestKeyboardAndMouseInputRetriever input, float scale, XYPair<int> areaOffset, XYPair<int> areaSize, bool uiChanged) {
		_mouseWasAccepted = true;
		var cursor = input.MouseCursorPosition;
		var position = new XYPair<int>((int) MathF.Floor(cursor.X * scale) - areaOffset.X, (int) MathF.Floor(cursor.Y * scale) - areaOffset.Y);
		var inside = position.X >= 0 && position.Y >= 0 && position.X < areaSize.X && position.Y < areaSize.Y;
		IsCursorInsideArea = inside;
		var hoverMayHaveChanged = uiChanged;
		if (position != _lastMousePosition) {
			view.MouseMove(position.X, position.Y);
			_lastMousePosition = position;
			hoverMayHaveChanged = true;
		}

		foreach (var keyEvent in input.NewKeyEvents) {
			if (!NoesisKeyMap.TryTranslateMouseButton(keyEvent.Key, out var button)) continue;
			hoverMayHaveChanged = true;
			var bit = 1 << (int) button;
			if (keyEvent.KeyDown) {
				if (!inside) {
					_foreignHeldMouseButtons |= bit;
					ClearKeyboardFocus(content);
					continue;
				}
				var pressedOnUi = HitTest(content, position, scale);
				var handled = view.MouseButtonDown(position.X, position.Y, button);
				_heldMouseButtons |= bit;
				if (handled) _handledHeldMouseButtons |= bit;
				if (!pressedOnUi) {
					if (!handled) _foreignHeldMouseButtons |= bit;
					ClearKeyboardFocus(content);
				}
			}
			else {
				_foreignHeldMouseButtons &= ~bit;
				if ((_heldMouseButtons & bit) == 0) continue;
				view.MouseButtonUp(position.X, position.Y, button);
				_heldMouseButtons &= ~bit;
				_handledHeldMouseButtons &= ~bit;
			}
		}

		if (inside) {
			foreach (var click in input.NewMouseClicks) {
				if (click.ConsecutiveClickCount != 2) continue;
				if (!NoesisKeyMap.TryTranslateMouseButton(click.Key.ToKeyboardOrMouseKey(), out var button)) continue;
				view.MouseDoubleClick(position.X, position.Y, button);
			}
			if (input.MouseScrollWheelDelta != 0) view.MouseWheel(position.X, position.Y, -input.MouseScrollWheelDelta * 120);
		}

		if (hoverMayHaveChanged) IsMouseOverUi = inside && HitTest(content, position, scale);
	}

	static bool HitTest(Noesis.FrameworkElement? content, XYPair<int> position, float scale) {
		if (content == null) return false;
		var inverseScale = scale > 0f ? 1f / scale : 1f;
		return Noesis.VisualTreeHelper.HitTest(content, new Noesis.Point(position.X * inverseScale, position.Y * inverseScale)).VisualHit != null;
	}

	void ReleaseMouse(Noesis.View view, Noesis.FrameworkElement? content, ILatestKeyboardAndMouseInputRetriever input) {
		IsMouseOverUi = false;
		IsCursorInsideArea = false;
		if (_mouseWasAccepted) {
			_mouseWasAccepted = false;
			for (var i = 0; i < MouseButtonCount; ++i) {
				if ((_heldMouseButtons & (1 << i)) == 0) continue;
				view.MouseButtonUp(_lastMousePosition.X, _lastMousePosition.Y, (Noesis.MouseButton) i);
			}
			_foreignHeldMouseButtons |= _heldMouseButtons;
			_heldMouseButtons = 0;
			_handledHeldMouseButtons = 0;
			_lastMousePosition = new(OutsideViewCoord, OutsideViewCoord);
			view.MouseMove(OutsideViewCoord, OutsideViewCoord);
		}

		foreach (var keyEvent in input.NewKeyEvents) {
			if (!NoesisKeyMap.TryTranslateMouseButton(keyEvent.Key, out var button)) continue;
			var bit = 1 << (int) button;
			if (keyEvent.KeyDown) {
				_foreignHeldMouseButtons |= bit;
				ClearKeyboardFocus(content);
			}
			else {
				_foreignHeldMouseButtons &= ~bit;
			}
		}
	}

	static void ClearKeyboardFocus(Noesis.FrameworkElement? content) => content?.Keyboard?.ClearFocus();

	void PumpKeyboard(Noesis.View view, ILatestKeyboardAndMouseInputRetriever input, double nowSeconds) {
		foreach (var keyEvent in input.NewKeyEvents) {
			if (NoesisKeyMap.TryTranslateMouseButton(keyEvent.Key, out _)) continue;
			var key = NoesisKeyMap.Translate(keyEvent.Key);
			if (key == Noesis.Key.None) continue;
			var index = (int) key;
			if (keyEvent.KeyDown) {
				view.KeyDown(key);
				if (!_keyHeld[index]) ++_heldKeyCount;
				_keyHeld[index] = true;
				_keyRepeatDueSeconds[index] = nowSeconds + _keyRepeatDelaySeconds;
			}
			else if (_keyHeld[index]) {
				view.KeyUp(key);
				_keyHeld[index] = false;
				--_heldKeyCount;
			}
		}

		if (_synthesizeKeyRepeat && _heldKeyCount > 0) {
			for (var i = 0; i < _keyHeld.Length; ++i) {
				if (!_keyHeld[i] || nowSeconds < _keyRepeatDueSeconds[i]) continue;
				var key = (Noesis.Key) i;
				if (!NoesisKeyMap.IsRepeatable(key)) continue;
				view.KeyDown(key);
				_keyRepeatDueSeconds[i] = Math.Max(_keyRepeatDueSeconds[i] + _keyRepeatIntervalSeconds, nowSeconds);
			}
		}

		foreach (var c in input.TranscribedText) {
			if (Char.IsHighSurrogate(c)) {
				_pendingHighSurrogate = c;
				continue;
			}
			if (Char.IsLowSurrogate(c)) {
				if (_pendingHighSurrogate != default) view.Char((uint) Char.ConvertToUtf32(_pendingHighSurrogate, c));
				_pendingHighSurrogate = default;
				continue;
			}
			_pendingHighSurrogate = default;
			view.Char(c);
		}
	}

	void ReleaseKeyboard(Noesis.View view) {
		_pendingHighSurrogate = default;
		if (_heldKeyCount == 0) return;
		for (var i = 0; i < _keyHeld.Length; ++i) {
			if (!_keyHeld[i]) continue;
			view.KeyUp((Noesis.Key) i);
			_keyHeld[i] = false;
		}
		_heldKeyCount = 0;
	}
}
