#include "pch.h"
#include "environment/native_impl_loop.h"

#include "native_impl_init.h"
#include "utils_and_constants.h"

static const char* GameControllerNameFallbackValue = "Misc Game Controller";
static GameControllerHandle* _gameControllerList = nullptr;
static int32_t _gameControllerListLen = 0;

sdl_keycode_filter_translate_delegate native_impl_loop::keycode_filter_translate_delegate;
kbm_event_buffer_size_double_delegate native_impl_loop::kbm_event_buffer_double_delegate;
controller_event_buffer_size_double_delegate native_impl_loop::controller_event_buffer_double_delegate;
click_event_buffer_size_double_delegate native_impl_loop::click_event_buffer_double_delegate;
text_input_buffer_size_double_delegate native_impl_loop::text_input_buffer_double_delegate;
handle_new_controller_delegate native_impl_loop::handle_controller_delegate;
window_event_buffer_size_double_delegate native_impl_loop::window_event_buffer_double_delegate;
KeyboardOrMouseKeyEvent* native_impl_loop::kbm_event_buffer;
int32_t native_impl_loop::kbm_event_buffer_length;
RawGameControllerButtonEvent* native_impl_loop::controller_event_buffer;
int32_t native_impl_loop::controller_event_buffer_length;
MouseClickEvent* native_impl_loop::click_event_buffer;
int32_t native_impl_loop::click_event_buffer_length;
uint8_t* native_impl_loop::text_input_buffer;
int32_t native_impl_loop::text_input_buffer_length;
RawWindowEvent* native_impl_loop::window_event_buffer;
int32_t native_impl_loop::window_event_buffer_length;
int32_t native_impl_loop::iterated_window_event_count;

void native_impl_loop::set_event_poll_delegates(sdl_keycode_filter_translate_delegate keycodeFilterFuncPtr, kbm_event_buffer_size_double_delegate kbmBufferDoubleDelegate, controller_event_buffer_size_double_delegate controllerBufferDoubleDelegate, click_event_buffer_size_double_delegate clickBufferDoubleDelegate, text_input_buffer_size_double_delegate textInputBufferDoubleDelegate, handle_new_controller_delegate handleControllerDelegate) {
	ThrowIfNull(keycodeFilterFuncPtr, "Keycode filter delegate was null.");
	ThrowIfNull(kbmBufferDoubleDelegate, "Kbm buffer double delegate was null.");
	ThrowIfNull(controllerBufferDoubleDelegate, "Controller buffer double delegate was null.");
	ThrowIfNull(clickBufferDoubleDelegate, "Click buffer double delegate was null.");
	ThrowIfNull(textInputBufferDoubleDelegate, "Text input buffer double delegate was null.");
	ThrowIfNull(handleControllerDelegate, "Handle controller delegate was null.");

	keycode_filter_translate_delegate = keycodeFilterFuncPtr;
	kbm_event_buffer_double_delegate = kbmBufferDoubleDelegate;
	controller_event_buffer_double_delegate = controllerBufferDoubleDelegate;
	click_event_buffer_double_delegate = clickBufferDoubleDelegate;
	text_input_buffer_double_delegate = textInputBufferDoubleDelegate;
	handle_controller_delegate = handleControllerDelegate;
}
StartExportedFunc(set_event_poll_delegates, sdl_keycode_filter_translate_delegate keycodeFilterFuncPtr, kbm_event_buffer_size_double_delegate kbmBufferDoubleDelegate, controller_event_buffer_size_double_delegate controllerBufferDoubleDelegate, click_event_buffer_size_double_delegate clickBufferDoubleDelegate, text_input_buffer_size_double_delegate textInputBufferDoubleDelegate, handle_new_controller_delegate handleControllerDelegate) {
	native_impl_loop::set_event_poll_delegates(keycodeFilterFuncPtr, kbmBufferDoubleDelegate, controllerBufferDoubleDelegate, clickBufferDoubleDelegate, textInputBufferDoubleDelegate, handleControllerDelegate);
	EndExportedFunc
}
void native_impl_loop::set_event_poll_buffer_pointers(KeyboardOrMouseKeyEvent* kbmEventBuffer, int32_t kbmEventBufferLength, RawGameControllerButtonEvent* controllerEventBuffer, int32_t controllerEventBufferLength, MouseClickEvent* clickEventBuffer, int32_t clickEventBufferLength, uint8_t* textInputBuffer, int32_t textInputBufferLength) {
	ThrowIfNull(kbmEventBuffer, "Kbm event buffer was null.");
	ThrowIfNegative(kbmEventBufferLength, "Kbm event buffer length was negative.");
	ThrowIfNull(controllerEventBuffer, "Controller event buffer was null.");
	ThrowIfNegative(controllerEventBufferLength, "Controller event buffer length was negative.");
	ThrowIfNull(clickEventBuffer, "Click event buffer was null.");
	ThrowIfNegative(clickEventBufferLength, "Click event buffer length was negative.");
	ThrowIfNull(textInputBuffer, "Text input buffer was null.");
	ThrowIfNegative(textInputBufferLength, "Text input buffer length was negative.");

	kbm_event_buffer = kbmEventBuffer;
	kbm_event_buffer_length = kbmEventBufferLength;
	controller_event_buffer = controllerEventBuffer;
	controller_event_buffer_length = controllerEventBufferLength;
	click_event_buffer = clickEventBuffer;
	click_event_buffer_length = clickEventBufferLength;
	text_input_buffer = textInputBuffer;
	text_input_buffer_length = textInputBufferLength;
}
StartExportedFunc(set_event_poll_buffer_pointers, KeyboardOrMouseKeyEvent* kbmEventBuffer, int32_t kbmEventBufferLength, RawGameControllerButtonEvent* controllerEventBuffer, int32_t controllerEventBufferLength, MouseClickEvent* clickEventBuffer, int32_t clickEventBufferLength, uint8_t* textInputBuffer, int32_t textInputBufferLength) {
	native_impl_loop::set_event_poll_buffer_pointers(kbmEventBuffer, kbmEventBufferLength, controllerEventBuffer, controllerEventBufferLength, clickEventBuffer, clickEventBufferLength, textInputBuffer, textInputBufferLength);
	EndExportedFunc
}

void native_impl_loop::set_window_event_poll_buffer(RawWindowEvent* windowEventBuffer, int32_t windowEventBufferLength, window_event_buffer_size_double_delegate windowEventBufferDoubleDelegate) {
	ThrowIfNull(windowEventBuffer, "Window event buffer was null.");
	ThrowIfNegative(windowEventBufferLength, "Window event buffer length was negative.");
	ThrowIfNull(windowEventBufferDoubleDelegate, "Window event buffer double delegate was null.");

	window_event_buffer = windowEventBuffer;
	window_event_buffer_length = windowEventBufferLength;
	window_event_buffer_double_delegate = windowEventBufferDoubleDelegate;
}
StartExportedFunc(set_window_event_poll_buffer, RawWindowEvent* windowEventBuffer, int32_t windowEventBufferLength, window_event_buffer_size_double_delegate windowEventBufferDoubleDelegate) {
	native_impl_loop::set_window_event_poll_buffer(windowEventBuffer, windowEventBufferLength, windowEventBufferDoubleDelegate);
	EndExportedFunc
}

void native_impl_loop::get_iterated_window_event_count(int32_t* outCount) {
	ThrowIfNull(outCount, "Count out pointer was null.");
	*outCount = iterated_window_event_count;
}
StartExportedFunc(get_iterated_window_event_count, int32_t* outCount) {
	native_impl_loop::get_iterated_window_event_count(outCount);
	EndExportedFunc
}

void native_impl_loop::set_text_input_enabled(interop_bool enabled) {
	if (enabled) SDL_StartTextInput();
	else SDL_StopTextInput();
}
StartExportedFunc(set_text_input_enabled, interop_bool enabled) {
	native_impl_loop::set_text_input_enabled(enabled);
	EndExportedFunc
}

void push_new_controller(GameControllerHandle handle) {
	auto controllerName = SDL_GameControllerName(handle);
	if (controllerName == nullptr) controllerName = GameControllerNameFallbackValue;
	auto controllerNameLen = strlen(controllerName);
	if (controllerNameLen >= INT32_MAX) { // To prevent issues narrowing size_t to int32_t below. A controller with a name length of 2 billion chars is nonsense but for security's sake I'll check anyway
		controllerName = GameControllerNameFallbackValue;
		controllerNameLen = strlen(controllerName);
	}



	auto newGameControllerList = new GameControllerHandle[_gameControllerListLen + 1];
	for (auto i = 0; i < _gameControllerListLen; ++i) {
		newGameControllerList[i] = _gameControllerList[i];
	}
	newGameControllerList[_gameControllerListLen] = handle;
	_gameControllerListLen++;

	if (_gameControllerList != nullptr) delete[] _gameControllerList;
	_gameControllerList = newGameControllerList;



	native_impl_loop::handle_controller_delegate(handle, controllerName, static_cast<int32_t>(controllerNameLen));
}
void append_kbm_event(int32_t numEventsWrittenSoFar, int32_t keyCode, bool keyDown, bool isRepeat = false) {
	if (numEventsWrittenSoFar == native_impl_loop::kbm_event_buffer_length) {
		if (native_impl_loop::kbm_event_buffer_length > (INT32_MAX / 2) - 1) Throw("Can not expand KBM event buffer any more.");
		native_impl_loop::kbm_event_buffer = native_impl_loop::kbm_event_buffer_double_delegate();
		native_impl_loop::kbm_event_buffer_length *= 2;
	}

	native_impl_loop::kbm_event_buffer[numEventsWrittenSoFar].KeyCode = keyCode;
	native_impl_loop::kbm_event_buffer[numEventsWrittenSoFar].KeyDown = keyDown;
	native_impl_loop::kbm_event_buffer[numEventsWrittenSoFar].IsRepeat = isRepeat;
}
void append_controller_event(int32_t numEventsWrittenSoFar, GameControllerHandle handle, int32_t eventCode, int16_t value) {
	if (numEventsWrittenSoFar == native_impl_loop::controller_event_buffer_length) {
		if (native_impl_loop::controller_event_buffer_length > (INT32_MAX / 2) - 1) Throw("Can not expand controller event buffer any more.");
		native_impl_loop::controller_event_buffer = native_impl_loop::controller_event_buffer_double_delegate();
		native_impl_loop::controller_event_buffer_length *= 2;
	}

	native_impl_loop::controller_event_buffer[numEventsWrittenSoFar].Handle = handle;
	native_impl_loop::controller_event_buffer[numEventsWrittenSoFar].EventType = eventCode;
	native_impl_loop::controller_event_buffer[numEventsWrittenSoFar].NewValue = value;
}
void append_controller_event(int32_t numEventsWrittenSoFar, SDL_JoystickID id, int32_t eventCode, int16_t value) {
	for (auto i = 0; i < _gameControllerListLen; ++i) {
		auto handle = _gameControllerList[i];
		if (SDL_JoystickInstanceID(SDL_GameControllerGetJoystick(handle)) == id) {
			append_controller_event(numEventsWrittenSoFar, handle, eventCode, value);
			return;
		}
	}
}
void append_click_event(int32_t numEventsWrittenSoFar, int32_t x, int32_t y, int32_t keyCode, int32_t clickCount) {
	if (numEventsWrittenSoFar == native_impl_loop::click_event_buffer_length) {
		if (native_impl_loop::click_event_buffer_length > (INT32_MAX / 2) - 1) Throw("Can not expand click event buffer any more.");
		native_impl_loop::click_event_buffer = native_impl_loop::click_event_buffer_double_delegate();
		native_impl_loop::click_event_buffer_length *= 2;
	}

	native_impl_loop::click_event_buffer[numEventsWrittenSoFar].X = x;
	native_impl_loop::click_event_buffer[numEventsWrittenSoFar].Y = y;
	native_impl_loop::click_event_buffer[numEventsWrittenSoFar].EventType = keyCode;
	native_impl_loop::click_event_buffer[numEventsWrittenSoFar].ClickCount = clickCount;
}
int32_t translate_window_event_type(uint8_t sdlWindowEvent) {
	switch (sdlWindowEvent) {
		case SDL_WINDOWEVENT_SHOWN: return WINDOW_EVENT_TYPE_SHOWN;
		case SDL_WINDOWEVENT_HIDDEN: return WINDOW_EVENT_TYPE_HIDDEN;
		case SDL_WINDOWEVENT_MOVED: return WINDOW_EVENT_TYPE_MOVED;
		case SDL_WINDOWEVENT_SIZE_CHANGED: return WINDOW_EVENT_TYPE_RESIZED;
		case SDL_WINDOWEVENT_MINIMIZED: return WINDOW_EVENT_TYPE_MINIMIZED;
		case SDL_WINDOWEVENT_MAXIMIZED: return WINDOW_EVENT_TYPE_MAXIMIZED;
		case SDL_WINDOWEVENT_RESTORED: return WINDOW_EVENT_TYPE_RESTORED;
		case SDL_WINDOWEVENT_ENTER: return WINDOW_EVENT_TYPE_MOUSE_ENTERED;
		case SDL_WINDOWEVENT_LEAVE: return WINDOW_EVENT_TYPE_MOUSE_LEFT;
		case SDL_WINDOWEVENT_FOCUS_GAINED: return WINDOW_EVENT_TYPE_FOCUS_GAINED;
		case SDL_WINDOWEVENT_FOCUS_LOST: return WINDOW_EVENT_TYPE_FOCUS_LOST;
		case SDL_WINDOWEVENT_CLOSE: return WINDOW_EVENT_TYPE_CLOSE_REQUESTED;
		case SDL_WINDOWEVENT_DISPLAY_CHANGED: return WINDOW_EVENT_TYPE_DISPLAY_CHANGED;
		default: return -1;
	}
}
void append_window_event(int32_t* numEventsWrittenSoFar, SDL_WindowEvent const& windowEvent) {
	if (native_impl_loop::window_event_buffer == nullptr) return;
	auto eventType = translate_window_event_type(windowEvent.event);
	if (eventType < 0) return;
	auto windowHandle = SDL_GetWindowFromID(windowEvent.windowID);
	if (windowHandle == nullptr) return;

	auto const isCoalescable = eventType == WINDOW_EVENT_TYPE_MOVED || eventType == WINDOW_EVENT_TYPE_RESIZED;
	if (isCoalescable) {
		for (auto i = *numEventsWrittenSoFar - 1; i >= 0; --i) {
			auto const& existing = native_impl_loop::window_event_buffer[i];
			if (existing.WindowHandle != windowHandle || existing.EventType != eventType) continue;
			return;
		}
	}

	if (*numEventsWrittenSoFar == native_impl_loop::window_event_buffer_length) {
		if (native_impl_loop::window_event_buffer_length > (INT32_MAX / 2) - 1) Throw("Can not expand window event buffer any more.");
		native_impl_loop::window_event_buffer = native_impl_loop::window_event_buffer_double_delegate();
		native_impl_loop::window_event_buffer_length *= 2;
	}

	native_impl_loop::window_event_buffer[*numEventsWrittenSoFar].WindowHandle = windowHandle;
	native_impl_loop::window_event_buffer[*numEventsWrittenSoFar].EventType = eventType;
	native_impl_loop::window_event_buffer[*numEventsWrittenSoFar]._padding = 0;
	*numEventsWrittenSoFar += 1;
}
void append_text_input(int32_t* numBytesWrittenSoFar, const char* utf8Text) {
	auto textLen = strlen(utf8Text);
	if (textLen == 0) return;
	if (textLen >= INT32_MAX) Throw("Text input event was impossibly long.");
	auto textLenInt = static_cast<int32_t>(textLen);

	while (native_impl_loop::text_input_buffer_length - *numBytesWrittenSoFar < textLenInt) {
		if (native_impl_loop::text_input_buffer_length > (INT32_MAX / 2) - 1) Throw("Can not expand text input buffer any more.");
		native_impl_loop::text_input_buffer = native_impl_loop::text_input_buffer_double_delegate();
		native_impl_loop::text_input_buffer_length *= 2;
	}

	memcpy(native_impl_loop::text_input_buffer + *numBytesWrittenSoFar, utf8Text, textLenInt);
	*numBytesWrittenSoFar += textLenInt;
}
void native_impl_loop::iterate_events(int32_t* outNumKbmEventsWritten, int32_t* outNumControllerEventsWritten, int32_t* outNumClickEventsWritten, int32_t* outNumTextInputBytesWritten, int32_t* outMousePosX, int32_t* outMousePosY, int32_t* outMouseDeltaX, int32_t* outMouseDeltaY, interop_bool* outQuitRequested) {
	ThrowIfNull(outNumKbmEventsWritten, "Num kbm events out pointer was null.");
	ThrowIfNull(outNumControllerEventsWritten, "Num controller events out pointer was null.");
	ThrowIfNull(outNumClickEventsWritten, "Num click events out pointer was null.");
	ThrowIfNull(outNumTextInputBytesWritten, "Num text input bytes out pointer was null.");
	ThrowIfNull(outMousePosX, "MouseX out pointer was null.");
	ThrowIfNull(outMousePosY, "MouseY out pointer was null.");
	ThrowIfNull(outMouseDeltaX, "MouseX delta out pointer was null.");
	ThrowIfNull(outMouseDeltaY, "MouseY delta out pointer was null.");
	ThrowIfNull(outQuitRequested, "Quit request out pointer was null.");

	static constexpr int32_t NonSdlKeyStartValue = 380;
	static constexpr int32_t RawGameControllerAxisEventStartValue = 200;
	int32_t numKbmEventsWritten = 0;
	int32_t numControllerEventsWritten = 0;
	int32_t numClickEventsWritten = 0;
	int32_t numTextInputBytesWritten = 0;
	int32_t mousePosX = INT32_MIN;
	int32_t mousePosY = INT32_MIN;
	int32_t mouseDeltaX = 0;
	int32_t mouseDeltaY = 0;
	interop_bool quitRequested = interop_bool_false;
	int32_t numWindowEventsWritten = 0;
	native_impl_loop::iterated_window_event_count = 0;

	SDL_Event event;
	while (SDL_PollEvent(&event)) {
		switch (event.type) {
			case SDL_EventType::SDL_MOUSEMOTION: {
				auto motionEvent = event.motion;
				mousePosX = motionEvent.x;
				mousePosY = motionEvent.y;
				mouseDeltaX += motionEvent.xrel;
				mouseDeltaY += motionEvent.yrel;
				break;
			}
		
			case SDL_EventType::SDL_CONTROLLERAXISMOTION:{
				auto axisEvent = event.caxis;
				append_controller_event(numControllerEventsWritten++, axisEvent.which, RawGameControllerAxisEventStartValue + axisEvent.axis, axisEvent.value);
				break;
			}
		
			case SDL_EventType::SDL_KEYDOWN:
			case SDL_EventType::SDL_KEYUP: {
				auto keyEvent = event.key;
				auto keyVal = keyEvent.keysym.sym;
				if (!keycode_filter_translate_delegate(&keyVal)) continue;
				append_kbm_event(numKbmEventsWritten++, keyVal, keyEvent.type == SDL_EventType::SDL_KEYDOWN, keyEvent.repeat > 0);
				break;
			}
		
			case SDL_EventType::SDL_MOUSEBUTTONDOWN:
			case SDL_EventType::SDL_MOUSEBUTTONUP: {
				auto mouseEvent = event.button;
				append_kbm_event(numKbmEventsWritten++, (NonSdlKeyStartValue - 1) + mouseEvent.button, mouseEvent.type == SDL_EventType::SDL_MOUSEBUTTONDOWN);
				if (mouseEvent.type == SDL_EventType::SDL_MOUSEBUTTONDOWN) {
					append_click_event(numClickEventsWritten++, mouseEvent.x, mouseEvent.y, (NonSdlKeyStartValue - 1) + mouseEvent.button, mouseEvent.clicks);
				}
				break;
			}
		
			case SDL_EventType::SDL_CONTROLLERBUTTONDOWN:
			case SDL_EventType::SDL_CONTROLLERBUTTONUP:{
				auto buttonEvent = event.cbutton;
				append_controller_event(numControllerEventsWritten++, buttonEvent.which, buttonEvent.button, buttonEvent.type == SDL_EventType::SDL_CONTROLLERBUTTONDOWN ? INT16_MAX : 0);
				break;
			}
		
			case SDL_EventType::SDL_MOUSEWHEEL: {
				auto wheelEvent = event.wheel;
				auto keyCode = (NonSdlKeyStartValue + 5) + ((wheelEvent.y * (wheelEvent.direction == SDL_MOUSEWHEEL_FLIPPED ? -1 : 1)) > 0 ? 0 : 1);
				for (auto i = 0; i < abs(wheelEvent.y); ++i) {
					append_kbm_event(numKbmEventsWritten++, keyCode, interop_bool_true);
					append_kbm_event(numKbmEventsWritten++, keyCode, interop_bool_false);
				}
				break;
			}
		
			case SDL_EventType::SDL_CONTROLLERDEVICEADDED: {
				auto deviceEvent = event.cdevice;
				auto handle = SDL_GameControllerOpen(deviceEvent.which);
				ThrowIfNull(handle, "Could not connect to new game controller: ", SDL_GetError());
				push_new_controller(handle);
				break;
			}
		
			case SDL_EventType::SDL_TEXTINPUT: {
				append_text_input(&numTextInputBytesWritten, event.text.text);
				break;
			}

			case SDL_EventType::SDL_QUIT: {
				quitRequested = interop_bool_true;
				break;
			}

			case SDL_EventType::SDL_WINDOWEVENT: {
				if (event.window.event == SDL_WINDOWEVENT_CLOSE) {
					quitRequested = interop_bool_true;
				}
				append_window_event(&numWindowEventsWritten, event.window);
				break;
			}
		}
	}

	*outNumKbmEventsWritten = numKbmEventsWritten;
	*outNumControllerEventsWritten = numControllerEventsWritten;
	*outNumClickEventsWritten = numClickEventsWritten;
	*outNumTextInputBytesWritten = numTextInputBytesWritten;
	*outMousePosX = mousePosX;
	*outMousePosY = mousePosY;
	*outMouseDeltaX = mouseDeltaX;
	*outMouseDeltaY = mouseDeltaY;
	*outQuitRequested = quitRequested;
	native_impl_loop::iterated_window_event_count = numWindowEventsWritten;
}
StartExportedFunc(iterate_events, int32_t* outNumKbmEventsWritten, int32_t* outNumControllerEventsWritten, int32_t* outNumClickEventsWritten, int32_t* outNumTextInputBytesWritten, int32_t* outMousePosX, int32_t* outMousePosY, int32_t* outMouseDeltaX, int32_t* outMouseDeltaY, interop_bool* outQuitRequested) {
	native_impl_loop::iterate_events(
		outNumKbmEventsWritten,
		outNumControllerEventsWritten,
		outNumClickEventsWritten,
		outNumTextInputBytesWritten,
		outMousePosX,
		outMousePosY,
		outMouseDeltaX,
		outMouseDeltaY,
		outQuitRequested
	);
	EndExportedFunc
}

void native_impl_loop::detect_controllers() {
	auto numJoysticks = SDL_NumJoysticks();
	ThrowIfNegative(numJoysticks, "Could not obtain connected game controllers: ", SDL_GetError());
	for (auto i = 0; i < numJoysticks; ++i) {
		if (!SDL_IsGameController(i)) continue;
		auto handle = SDL_GameControllerOpen(i);
		ThrowIfNull(handle, "Could not connect to game controller: ", SDL_GetError());
		push_new_controller(handle);
	}
}
StartExportedFunc(detect_controllers) {
	native_impl_loop::detect_controllers();
	EndExportedFunc
}
