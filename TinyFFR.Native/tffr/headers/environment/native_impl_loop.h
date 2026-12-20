#pragma once

#include "utils_and_constants.h"
#include "sdl/SDL.h"
#include "filament/Fence.h"

typedef SDL_GameController* GameControllerHandle;

PushSafeStructPacking
struct KeyboardOrMouseKeyEvent {
	int32_t KeyCode;
	interop_bool KeyDown;
	interop_bool IsRepeat;
	uint8_t _padding[2];
};
PopSafeStructPacking
static_assert(sizeof(KeyboardOrMouseKeyEvent) == 8);

PushSafeStructPacking
struct RawGameControllerButtonEvent {
	GameControllerHandle Handle;
	int32_t EventType;
	int16_t _padding;
	int16_t NewValue;
};
PopSafeStructPacking
static_assert(sizeof(RawGameControllerButtonEvent) == sizeof(void*) + 8);

PushSafeStructPacking
struct MouseClickEvent {
	int32_t X;
	int32_t Y;
	int32_t EventType;
	int32_t ClickCount;
};
PopSafeStructPacking
static_assert(sizeof(MouseClickEvent) == 16);

#define WINDOW_EVENT_TYPE_OTHER 0
#define WINDOW_EVENT_TYPE_SHOWN 1
#define WINDOW_EVENT_TYPE_HIDDEN 2
#define WINDOW_EVENT_TYPE_MOVED 3
#define WINDOW_EVENT_TYPE_RESIZED 4
#define WINDOW_EVENT_TYPE_MINIMIZED 5
#define WINDOW_EVENT_TYPE_MAXIMIZED 6
#define WINDOW_EVENT_TYPE_RESTORED 7
#define WINDOW_EVENT_TYPE_MOUSE_ENTERED 8
#define WINDOW_EVENT_TYPE_MOUSE_LEFT 9
#define WINDOW_EVENT_TYPE_FOCUS_GAINED 10
#define WINDOW_EVENT_TYPE_FOCUS_LOST 11
#define WINDOW_EVENT_TYPE_CLOSE_REQUESTED 12
#define WINDOW_EVENT_TYPE_DISPLAY_CHANGED 13

PushSafeStructPacking
struct RawWindowEvent {
	SDL_Window* WindowHandle;
	int32_t EventType;
	int32_t _padding;
};
PopSafeStructPacking
static_assert(sizeof(RawWindowEvent) == sizeof(void*) + 8);


typedef interop_bool(*sdl_keycode_filter_translate_delegate)(SDL_Keycode* keycodeRef);
typedef KeyboardOrMouseKeyEvent*(*kbm_event_buffer_size_double_delegate)();
typedef RawGameControllerButtonEvent*(*controller_event_buffer_size_double_delegate)();
typedef MouseClickEvent*(*click_event_buffer_size_double_delegate)();
typedef uint8_t*(*text_input_buffer_size_double_delegate)();
typedef void(*handle_new_controller_delegate)(GameControllerHandle handle, const char* utf8NamePtr, int32_t utf8NameLen);
typedef RawWindowEvent*(*window_event_buffer_size_double_delegate)();

class native_impl_loop {
public:
	static sdl_keycode_filter_translate_delegate keycode_filter_translate_delegate;
	static kbm_event_buffer_size_double_delegate kbm_event_buffer_double_delegate;
	static controller_event_buffer_size_double_delegate controller_event_buffer_double_delegate;
	static click_event_buffer_size_double_delegate click_event_buffer_double_delegate;
	static text_input_buffer_size_double_delegate text_input_buffer_double_delegate;
	static handle_new_controller_delegate handle_controller_delegate;
	static window_event_buffer_size_double_delegate window_event_buffer_double_delegate;

	static KeyboardOrMouseKeyEvent* kbm_event_buffer;
	static int32_t kbm_event_buffer_length;
	static RawGameControllerButtonEvent* controller_event_buffer;
	static int32_t controller_event_buffer_length;
	static MouseClickEvent* click_event_buffer;
	static int32_t click_event_buffer_length;
	static uint8_t* text_input_buffer;
	static int32_t text_input_buffer_length;
	static RawWindowEvent* window_event_buffer;
	static int32_t window_event_buffer_length;
	static int32_t iterated_window_event_count;

	static void detect_controllers();
	static void iterate_events(int32_t* outNumKbmEventsWritten, int32_t* outNumControllerEventsWritten, int32_t* outNumClickEventsWritten, int32_t* outNumTextInputBytesWritten, int32_t* outMousePosX, int32_t* outMousePosY, int32_t* outMouseDeltaX, int32_t* outMouseDeltaY, interop_bool* outQuitRequested);
	static void set_event_poll_delegates(sdl_keycode_filter_translate_delegate keycodeFilterFuncPtr, kbm_event_buffer_size_double_delegate kbmBufferDoubleDelegate, controller_event_buffer_size_double_delegate controllerBufferDoubleDelegate, click_event_buffer_size_double_delegate clickBufferDoubleDelegate, text_input_buffer_size_double_delegate textInputBufferDoubleDelegate, handle_new_controller_delegate handleControllerDelegate);
	static void set_event_poll_buffer_pointers(KeyboardOrMouseKeyEvent* kbmEventBuffer, int32_t kbmEventBufferLength, RawGameControllerButtonEvent* controllerEventBuffer, int32_t controllerEventBufferLength, MouseClickEvent* clickEventBuffer, int32_t clickEventBufferLength, uint8_t* textInputBuffer, int32_t textInputBufferLength);
	static void set_text_input_enabled(interop_bool enabled);
	static void set_window_event_poll_buffer(RawWindowEvent* windowEventBuffer, int32_t windowEventBufferLength, window_event_buffer_size_double_delegate windowEventBufferDoubleDelegate);
	static void get_iterated_window_event_count(int32_t* outCount);
};