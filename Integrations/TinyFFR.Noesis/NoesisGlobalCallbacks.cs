// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Collections.Generic;
using Egodystonic.TinyFFR.Environment.Input;

namespace Egodystonic.TinyFFR.NoesisGui;

static class NoesisGlobalCallbacks {
	static readonly List<NoesisScene> _liveScenes = new();
	static readonly Noesis.UpdateCursorCallback _cursorCallback = OnUpdateCursor;
	static readonly Noesis.GetClipboardTextCallback _getClipboardTextCallback = OnGetClipboardText;
	static readonly Noesis.SetClipboardTextCallback _setClipboardTextCallback = OnSetClipboardText;
	static readonly Noesis.SoftwareKeyboardCallback _softwareKeyboardCallback = OnSoftwareKeyboard;

	public static ILatestInputRetriever? ClipboardSource { get; set; }

	public static void Register(NoesisScene scene, bool manageCursor, bool manageClipboard, bool trackTextInputFocus) {
		_liveScenes.Add(scene);
		if (manageCursor) Noesis.GUI.SetCursorCallback(_cursorCallback);
		if (manageClipboard) Noesis.GUI.SetClipboardCallbacks(_getClipboardTextCallback, _setClipboardTextCallback);
		if (trackTextInputFocus) Noesis.GUI.SetSoftwareKeyboardCallback(_softwareKeyboardCallback);
	}

	public static void Unregister(NoesisScene scene) {
		_liveScenes.Remove(scene);
		if (_liveScenes.Count == 0) ClipboardSource = null;
	}

	static NoesisScene? FindScene(Noesis.View? view) {
		if (view == null) return null;
		var handle = Noesis.BaseComponent.getCPtr(view).Handle;
		for (var i = 0; i < _liveScenes.Count; ++i) {
			if (Noesis.BaseComponent.getCPtr(_liveScenes[i].View).Handle == handle) return _liveScenes[i];
		}
		return null;
	}

	static void OnUpdateCursor(Noesis.View view, Noesis.Cursor cursor) {
		FindScene(view)?.OnNoesisCursorChanged(cursor?.Type ?? Noesis.CursorType.Arrow);
	}

	static string OnGetClipboardText() => ClipboardSource?.Clipboard.GetClipboardTextAsNewStringObject() ?? "";

	static void OnSetClipboardText(string text) => ClipboardSource?.Clipboard.SetClipboardText(text);

	static void OnSoftwareKeyboard(Noesis.UIElement focused, bool open) {
		var scene = focused == null ? null : FindScene(Noesis.View.Find(focused));
		if (scene != null) {
			scene.OnNoesisTextInputFocusChanged(open);
			return;
		}
		if (open) return;
		for (var i = 0; i < _liveScenes.Count; ++i) _liveScenes[i].OnNoesisTextInputFocusChanged(false);
	}
}
