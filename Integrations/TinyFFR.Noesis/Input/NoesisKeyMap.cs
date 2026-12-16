// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Environment.Input;
using NKey = Noesis.Key;
using TKey = Egodystonic.TinyFFR.Environment.Input.KeyboardOrMouseKey;

namespace Egodystonic.TinyFFR.NoesisGui.Input;

static class NoesisKeyMap {
	public const int KeyCount = 256;

	public static NKey Translate(TKey key) {
		if (key >= TKey.A && key <= TKey.Z) return NKey.A + (key - TKey.A);
		if (key >= TKey.NumberRow0 && key <= TKey.NumberRow9) return NKey.D0 + (key - TKey.NumberRow0);
		if (key >= TKey.F1 && key <= TKey.F12) return NKey.F1 + (key - TKey.F1);
		if (key >= TKey.F13 && key <= TKey.F24) return NKey.F13 + (key - TKey.F13);
		return key switch {
			TKey.Return => NKey.Enter,
			TKey.NumpadEnter => NKey.Enter,
			TKey.Escape => NKey.Escape,
			TKey.Backspace => NKey.Back,
			TKey.NumpadBackspace => NKey.Back,
			TKey.Tab => NKey.Tab,
			TKey.NumpadTab => NKey.Tab,
			TKey.Space => NKey.Space,
			TKey.CapsLock => NKey.CapsLock,
			TKey.PrintScreen => NKey.PrintScreen,
			TKey.ScrollLock => NKey.Scroll,
			TKey.Pause => NKey.Pause,
			TKey.Insert => NKey.Insert,
			TKey.Delete => NKey.Delete,
			TKey.Home => NKey.Home,
			TKey.End => NKey.End,
			TKey.PageUp => NKey.PageUp,
			TKey.PageDown => NKey.PageDown,
			TKey.ArrowLeft => NKey.Left,
			TKey.ArrowRight => NKey.Right,
			TKey.ArrowUp => NKey.Up,
			TKey.ArrowDown => NKey.Down,
			TKey.NumLock => NKey.NumLock,
			TKey.NumpadDivide => NKey.Divide,
			TKey.NumpadMultiply => NKey.Multiply,
			TKey.NumpadMinus => NKey.Subtract,
			TKey.NumpadPlus => NKey.Add,
			TKey.NumpadPeriod => NKey.Decimal,
			TKey.NumpadDecimalsSeparator => NKey.Decimal,
			TKey.NumpadComma => NKey.Separator,
			TKey.NumpadThousandsSeparator => NKey.Separator,
			TKey.Numpad0 => NKey.NumPad0,
			TKey.Numpad1 => NKey.NumPad1,
			TKey.Numpad2 => NKey.NumPad2,
			TKey.Numpad3 => NKey.NumPad3,
			TKey.Numpad4 => NKey.NumPad4,
			TKey.Numpad5 => NKey.NumPad5,
			TKey.Numpad6 => NKey.NumPad6,
			TKey.Numpad7 => NKey.NumPad7,
			TKey.Numpad8 => NKey.NumPad8,
			TKey.Numpad9 => NKey.NumPad9,
			TKey.WindowsContextMenu => NKey.Apps,
			TKey.Semicolon or TKey.Colon => NKey.OemSemicolon,
			TKey.Equals or TKey.Plus => NKey.OemPlus,
			TKey.Comma or TKey.LessThan => NKey.OemComma,
			TKey.Minus or TKey.Underscore => NKey.OemMinus,
			TKey.Period or TKey.GreaterThan => NKey.OemPeriod,
			TKey.ForwardSlash or TKey.QuestionMark => NKey.OemQuestion,
			TKey.Backtick => NKey.OemTilde,
			TKey.LeftSquareBracket => NKey.OemOpenBrackets,
			TKey.BackSlash => NKey.OemPipe,
			TKey.RightSquareBracket => NKey.OemCloseBrackets,
			TKey.SingleQuote or TKey.DoubleQuote => NKey.OemQuotes,
			TKey.LeftShift => NKey.LeftShift,
			TKey.RightShift => NKey.RightShift,
			TKey.LeftControl => NKey.LeftCtrl,
			TKey.RightControl => NKey.RightCtrl,
			TKey.LeftAlt => NKey.LeftAlt,
			TKey.RightAlt => NKey.RightAlt,
			TKey.LeftWinKey => NKey.LWin,
			TKey.RightWinKey => NKey.RWin,
			_ => NKey.None
		};
	}

	public static bool TryTranslateMouseButton(TKey key, out Noesis.MouseButton button) {
		switch (key) {
			case TKey.MouseLeft: button = Noesis.MouseButton.Left; return true;
			case TKey.MouseRight: button = Noesis.MouseButton.Right; return true;
			case TKey.MouseMiddle: button = Noesis.MouseButton.Middle; return true;
			case TKey.Mouse4: button = Noesis.MouseButton.XButton1; return true;
			case TKey.Mouse5: button = Noesis.MouseButton.XButton2; return true;
			default: button = default; return false;
		}
	}

	public static bool IsRepeatable(NKey key) => key is not (NKey.LeftShift or NKey.RightShift or NKey.LeftCtrl or NKey.RightCtrl
		or NKey.LeftAlt or NKey.RightAlt or NKey.LWin or NKey.RWin or NKey.CapsLock or NKey.NumLock or NKey.Scroll or NKey.Escape or NKey.None);

	public static MouseCursorStyle TranslateCursor(Noesis.CursorType type) => type switch {
		Noesis.CursorType.IBeam => MouseCursorStyle.TextInput,
		Noesis.CursorType.Hand => MouseCursorStyle.Hand,
		Noesis.CursorType.Wait => MouseCursorStyle.Wait,
		Noesis.CursorType.AppStarting => MouseCursorStyle.WaitArrow,
		Noesis.CursorType.Cross => MouseCursorStyle.Crosshair,
		Noesis.CursorType.SizeWE or Noesis.CursorType.ScrollWE or Noesis.CursorType.ScrollW or Noesis.CursorType.ScrollE => MouseCursorStyle.ResizeHorizontal,
		Noesis.CursorType.SizeNS or Noesis.CursorType.ScrollNS or Noesis.CursorType.ScrollN or Noesis.CursorType.ScrollS => MouseCursorStyle.ResizeVertical,
		Noesis.CursorType.SizeNWSE or Noesis.CursorType.ScrollNW or Noesis.CursorType.ScrollSE => MouseCursorStyle.ResizeTopLeftBottomRight,
		Noesis.CursorType.SizeNESW or Noesis.CursorType.ScrollNE or Noesis.CursorType.ScrollSW => MouseCursorStyle.ResizeTopRightBottomLeft,
		Noesis.CursorType.SizeAll or Noesis.CursorType.ScrollAll => MouseCursorStyle.ResizeAll,
		Noesis.CursorType.No => MouseCursorStyle.NotAllowed,
		Noesis.CursorType.None => MouseCursorStyle.Invisible,
		_ => MouseCursorStyle.Arrow
	};
}
