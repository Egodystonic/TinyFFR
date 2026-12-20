#include "pch.h"
#include "environment/native_impl_window.h"

#define STBI_FAILURE_USERMSG
#include "native_impl_init.h"
#include "stb/stb_image.h"

#include "utils_and_constants.h"

#if defined(TFFR_MACOS)
#include <unordered_map>
#include "sdl/SDL_metal.h"

static std::unordered_map<WindowHandle, SDL_MetalView> metal_views;

void* native_impl_window::get_window_metal_layer(WindowHandle handle) {
	auto const iter = metal_views.find(handle);
	ThrowIf(iter == metal_views.end(), "Window has no associated metal view.");
	auto result = SDL_Metal_GetLayer(iter->second);
	ThrowIfNull(result, "Could not get metal layer for window: ", SDL_GetError());
	return result;
}
#endif

WindowHandle native_impl_window::create_window(int32_t width, int32_t height, int32_t xPos, int32_t yPos, int32_t renderingApiIndex) {
#if defined(TFFR_LINUX) || defined(TFFR_MACOS)
	Uint32 windowFlags = SDL_WINDOW_RESIZABLE | SDL_WINDOW_ALLOW_HIGHDPI;
#else
	Uint32 windowFlags = SDL_WINDOW_RESIZABLE;
#endif
	
#if defined(TFFR_WEB)
	(void) renderingApiIndex;
#else
#if defined(TFFR_MACOS)
	if (renderingApiIndex == RENDERING_API_METAL || renderingApiIndex == RENDERING_API_WEBGPU) windowFlags |= SDL_WINDOW_METAL;
#else
	if (renderingApiIndex == RENDERING_API_METAL) windowFlags |= SDL_WINDOW_METAL;
#endif
	else if (renderingApiIndex == RENDERING_API_OPENGL) windowFlags |= SDL_WINDOW_OPENGL;
	else windowFlags |= SDL_WINDOW_VULKAN;
#endif
	
	auto result = SDL_CreateWindow(
		"TinyFFR Application", 
		xPos, 
		yPos, 
		width,
		height, 
		windowFlags
	);
	ThrowIfNull(result, "Could not create window: ", SDL_GetError());

	// Allowing the user to drag or set the window size to 0 width or height can cause Vulkan to fail
	// to create a swap chain. Unfortunately filament's driver thread attempts to even if we don't
	// from C# and then throws a panic, so the best fix for now is disallowing a 0-width or 0-height window
	SDL_SetWindowMinimumSize(result, 1, 1);

#if defined(TFFR_MACOS)
	auto metalView = SDL_Metal_CreateView(result);
	if (metalView == nullptr) {
		SDL_DestroyWindow(result);
		Throw("Could not create metal view for window: ", SDL_GetError());
	}
	metal_views[result] = metalView;
	auto const metalLayer = SDL_Metal_GetLayer(metalView);
	macos_mark_metal_layer_opaque(metalLayer);
	macos_set_metal_layer_vsync(metalLayer, native_impl_init::vsync_enabled);
#endif

	SDL_ShowWindow(result);
	return result;
}
StartExportedFunc(create_window, WindowHandle* outResult, int32_t width, int32_t height, int32_t xPos, int32_t yPos, int32_t renderingApiIndex) {
	ThrowIfNull(outResult, "Window out result pointer was null.");
	auto result = native_impl_window::create_window(width, height, xPos, yPos, renderingApiIndex);
	*outResult = result;
	EndExportedFunc
}

void native_impl_window::set_window_icon(WindowHandle handle, const char* iconFilePath) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(iconFilePath, "File path pointer was null.");

	int width, height, channelCount;
	stbi_set_flip_vertically_on_load_thread(false);
	auto imageData = stbi_load(iconFilePath, &width, &height, &channelCount, 4);
	ThrowIfNull(imageData, "Could not load icon '", iconFilePath, "': ", stbi_failure_reason());

	if (width > 128 || height > 128)
	{
		// Why? Because X11 can't handle larger files.
		// We could check this only on Linux/X11 systems but then we have an inconsistency across platforms which I think is worse.
		stbi_image_free(imageData);
		Throw("Window icon file dimensions can not be larger than 128x128.");
	}

	auto sdlSurface = SDL_CreateRGBSurfaceFrom(imageData, width, height, 32, width * 4, 0xFFU, 0xFF00U, 0xFF0000U, 0xFF000000U);
	if (sdlSurface == nullptr) {
		stbi_image_free(imageData);
		Throw("Could not load icon '", iconFilePath, "': ", SDL_GetError());
	}

	SDL_SetWindowIcon(handle, sdlSurface);
	SDL_FreeSurface(sdlSurface);
	stbi_image_free(imageData);
}
StartExportedFunc(set_window_icon, WindowHandle handle, const char* iconFilePath) {
	native_impl_window::set_window_icon(handle, iconFilePath);
	EndExportedFunc
}

StartExportedFunc(set_window_icon_from_memory, WindowHandle handle, stbi_uc* data, int sizeBytes) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(data, "Data pointer was null.");

	int width, height, channelCount;
	stbi_set_flip_vertically_on_load_thread(false);
	auto imageData = stbi_load_from_memory(data, sizeBytes, &width, &height, &channelCount, 4);
	ThrowIfNull(imageData, "Could not load icon: ", stbi_failure_reason());

	auto sdlSurface = SDL_CreateRGBSurfaceFrom(imageData, width, height, 32, width * 4, 0xFFU, 0xFF00U, 0xFF0000U, 0xFF000000U);
	if (sdlSurface == nullptr) {
		stbi_image_free(imageData);
		Throw("Could not load icon: ", SDL_GetError());
	}

	SDL_SetWindowIcon(handle, sdlSurface);
	SDL_FreeSurface(sdlSurface);
	stbi_image_free(imageData);
	EndExportedFunc
}


void native_impl_window::set_window_title(WindowHandle handle, const char* newTitle) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(newTitle, "Title was null.");
	SDL_SetWindowTitle(handle, newTitle);
}
StartExportedFunc(set_window_title, WindowHandle ptr, const char* newTitle) {
	native_impl_window::set_window_title(ptr, newTitle);
	EndExportedFunc
}
void native_impl_window::get_window_title(WindowHandle handle, char* resultBuffer, int32_t bufferLen) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(resultBuffer, "Result buffer was null.");
	ThrowIfNegative(bufferLen, "Buffer length was negative.");
	auto title = SDL_GetWindowTitle(handle);
	interop_utils::safe_copy_string(resultBuffer, bufferLen, title);
}
StartExportedFunc(get_window_title, WindowHandle ptr, char* resultBuffer, int32_t bufferLen) {
	native_impl_window::get_window_title(ptr, resultBuffer, bufferLen);
	EndExportedFunc
}



void native_impl_window::set_window_size(WindowHandle handle, int32_t newWidth, int32_t newHeight) {
	ThrowIfNull(handle, "Window was null.");
	SDL_SetWindowSize(handle, newWidth, newHeight);
}
StartExportedFunc(set_window_size, WindowHandle ptr, int32_t newWidth, int32_t newHeight) {
	native_impl_window::set_window_size(ptr, newWidth, newHeight);
	EndExportedFunc
}
void native_impl_window::get_window_size(WindowHandle handle, int32_t* outWidth, int32_t* outHeight) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(outWidth, "Width out pointer was null.");
	ThrowIfNull(outHeight, "Height out pointer was null.");
	SDL_GetWindowSize(handle, outWidth, outHeight);
}
StartExportedFunc(get_window_size, WindowHandle ptr, int32_t* outWidth, int32_t* outHeight) {
	native_impl_window::get_window_size(ptr, outWidth, outHeight);
	EndExportedFunc
}
void native_impl_window::set_window_fullscreen_display_mode(WindowHandle window, DisplayHandle display, int32_t modeIndex) {
	ThrowIfNull(window, "Window was null.");
	SDL_DisplayMode mode;

	// This can fail on Wayland if a window is overlapping two displays (or SDL fails to 'guess' the display correctly)
	if (SDL_GetDisplayMode(display, modeIndex, &mode) != 0) {
		Log("Could not get display mode data: ", SDL_GetError());
		return;
	}

	ThrowIfNotZero(SDL_SetWindowDisplayMode(window, &mode), "Could not set window display mode: ", SDL_GetError());
}
StartExportedFunc(set_window_fullscreen_display_mode, WindowHandle window, DisplayHandle display, int32_t modeIndex) {
	native_impl_window::set_window_fullscreen_display_mode(window, display, modeIndex);
	EndExportedFunc
}
void native_impl_window::get_window_fullscreen_display_mode(WindowHandle handle, int32_t* outWidth, int32_t* outHeight, int32_t* outRefreshRateHz) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(outWidth, "Out width pointer was null.");
	ThrowIfNull(outHeight, "Out height pointer was null.");
	ThrowIfNull(outRefreshRateHz, "Out refresh rate pointer was null.");

	// This can fail on Wayland if a window is overlapping two displays (or SDL fails to 'guess' the display correctly)
	SDL_DisplayMode mode;
	if (SDL_GetWindowDisplayMode(handle, &mode) != 0) {
		Log("Could not get display mode data: ", SDL_GetError());
		*outWidth = -1;
		*outHeight = -1;
		*outRefreshRateHz = -1;
		return;
	}

	ThrowIfNotZero(SDL_GetWindowDisplayMode(handle, &mode), "Could not get display mode data: ", SDL_GetError());
	*outWidth = mode.w;
	*outHeight = mode.h;
	*outRefreshRateHz = mode.refresh_rate;
}
StartExportedFunc(get_window_fullscreen_display_mode, WindowHandle handle, int32_t* outWidth, int32_t* outHeight, int32_t* outRefreshRateHz) {
	native_impl_window::get_window_fullscreen_display_mode(handle, outWidth, outHeight, outRefreshRateHz);
	EndExportedFunc
}
void native_impl_window::get_window_back_buffer_size_actual(WindowHandle handle, int32_t* outWidth, int32_t* outHeight) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(outWidth, "Width out pointer was null.");
	ThrowIfNull(outHeight, "Height out pointer was null.");
	SDL_GetWindowSizeInPixels(handle, outWidth, outHeight);
}
StartExportedFunc(get_window_back_buffer_size_actual, WindowHandle ptr, int32_t* outWidth, int32_t* outHeight) {
	native_impl_window::get_window_back_buffer_size_actual(ptr, outWidth, outHeight);
	EndExportedFunc
}

void native_impl_window::get_window_minimized_state(WindowHandle handle, interop_bool* outIsMinimized) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(outIsMinimized, "Out is-minimized pointer was null.");
	auto flags = SDL_GetWindowFlags(handle);
	*outIsMinimized = (flags & SDL_WINDOW_MINIMIZED) != 0 ? interop_bool_true : interop_bool_false;
}
StartExportedFunc(get_window_minimized_state, WindowHandle handle, interop_bool* outIsMinimized) {
	native_impl_window::get_window_minimized_state(handle, outIsMinimized);
	EndExportedFunc
}

void native_impl_window::get_window_display_index(WindowHandle handle, int32_t* outDisplayIndex) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(outDisplayIndex, "Out display index pointer was null.");
	*outDisplayIndex = SDL_GetWindowDisplayIndex(handle);
	if (*outDisplayIndex < 0) Log("Could not get display index for window: ", SDL_GetError())
}
StartExportedFunc(get_window_display_index, WindowHandle handle, int32_t* outDisplayIndex) {
	native_impl_window::get_window_display_index(handle, outDisplayIndex);
	EndExportedFunc
}

void native_impl_window::set_window_position(WindowHandle handle, int32_t newX, int32_t newY) {
	ThrowIfNull(handle, "Window was null.");
	SDL_SetWindowPosition(handle, newX, newY);
}
StartExportedFunc(set_window_position, WindowHandle ptr, int32_t newX, int32_t newY) {
	native_impl_window::set_window_position(ptr, newX, newY);
	EndExportedFunc
}
void native_impl_window::get_window_position(WindowHandle handle, int32_t* outX, int32_t* outY) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(outX, "OutX pointer was null.");
	ThrowIfNull(outY, "OutY pointer was null.");
	SDL_GetWindowPosition(handle, outX, outY);
}
StartExportedFunc(get_window_position, WindowHandle ptr, int32_t* outX, int32_t* outY) {
	native_impl_window::get_window_position(ptr, outX, outY);
	EndExportedFunc
}



void native_impl_window::set_window_fullscreen_state(WindowHandle handle, interop_bool fullscreen, interop_bool borderless) {
	ThrowIfNull(handle, "Window was null.");
	int fsSetResult;
	if (!fullscreen) fsSetResult = SDL_SetWindowFullscreen(handle, 0);
	else if (!borderless) fsSetResult = SDL_SetWindowFullscreen(handle, SDL_WINDOW_FULLSCREEN);
	else fsSetResult = SDL_SetWindowFullscreen(handle, SDL_WINDOW_FULLSCREEN_DESKTOP);
	
	ThrowIfNotZero(fsSetResult, "Could not set fullscreen state of window: ", SDL_GetError());
}
StartExportedFunc(set_window_fullscreen_state, WindowHandle ptr, interop_bool fullscreen, interop_bool borderless) {
	native_impl_window::set_window_fullscreen_state(ptr, fullscreen, borderless);
	EndExportedFunc
}
void native_impl_window::get_window_fullscreen_state(WindowHandle handle, interop_bool* outFullscreen, interop_bool* outBorderless) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(outFullscreen, "Out fullscreen pointer was null.");
	ThrowIfNull(outBorderless, "Out borderless pointer was null.");
	auto flags = SDL_GetWindowFlags(handle);
	auto isFullscreen = (flags & SDL_WINDOW_FULLSCREEN) != 0;
	auto isBorderless = (flags & SDL_WINDOW_FULLSCREEN_DESKTOP) > SDL_WINDOW_FULLSCREEN;
	*outFullscreen = (isFullscreen || isBorderless) ? interop_bool_true : interop_bool_false;
	*outBorderless = isBorderless ? interop_bool_true : interop_bool_false;
}
StartExportedFunc(get_window_fullscreen_state, WindowHandle ptr, interop_bool* outFullscreen, interop_bool* outBorderless) {
	native_impl_window::get_window_fullscreen_state(ptr, outFullscreen, outBorderless);
	EndExportedFunc
}



void native_impl_window::set_window_cursor_lock_state(WindowHandle handle, interop_bool lockState) {
	ThrowIfNull(handle, "Window was null.");
	auto setModeResult = SDL_SetRelativeMouseMode(lockState == interop_bool_true ? SDL_TRUE : SDL_FALSE);
	ThrowIfNotZero(setModeResult, "Could not set relative mouse mode: ", SDL_GetError());
}
StartExportedFunc(set_window_cursor_lock_state, WindowHandle handle, interop_bool lockState) {
	native_impl_window::set_window_cursor_lock_state(handle, lockState);
	EndExportedFunc
}
void native_impl_window::get_window_cursor_lock_state(WindowHandle handle, interop_bool* outLockState) {
	ThrowIfNull(handle, "Window was null.");
	ThrowIfNull(outLockState, "Out lock state pointer was null.");
	*outLockState = SDL_GetRelativeMouseMode() == SDL_TRUE ? interop_bool_true : interop_bool_false;
}
StartExportedFunc(get_window_cursor_lock_state, WindowHandle handle, interop_bool* outLockState) {
	native_impl_window::get_window_cursor_lock_state(handle, outLockState);
	EndExportedFunc
}



static SDL_Cursor* cached_system_cursors[SDL_NUM_SYSTEM_CURSORS] = { nullptr };

void native_impl_window::set_cursor_style(int32_t systemCursorIndex) {
	ThrowIfNegative(systemCursorIndex, "System cursor index was negative.");
	ThrowIf(systemCursorIndex >= SDL_NUM_SYSTEM_CURSORS, "System cursor index was out of range.");
	if (cached_system_cursors[systemCursorIndex] == nullptr) {
		auto newCursor = SDL_CreateSystemCursor(static_cast<SDL_SystemCursor>(systemCursorIndex));
		ThrowIfNull(newCursor, "Could not create system cursor: ", SDL_GetError());
		cached_system_cursors[systemCursorIndex] = newCursor;
	}
	SDL_SetCursor(cached_system_cursors[systemCursorIndex]);
}
StartExportedFunc(set_cursor_style, int32_t systemCursorIndex) {
	native_impl_window::set_cursor_style(systemCursorIndex);
	EndExportedFunc
}

void native_impl_window::set_cursor_visibility(interop_bool visible) {
	auto result = SDL_ShowCursor(visible ? SDL_ENABLE : SDL_DISABLE);
	ThrowIfNegative(result, "Could not set cursor visibility: ", SDL_GetError());
}
StartExportedFunc(set_cursor_visibility, interop_bool visible) {
	native_impl_window::set_cursor_visibility(visible);
	EndExportedFunc
}

void native_impl_window::get_clipboard_text_length(int32_t* outByteLength) {
	ThrowIfNull(outByteLength, "Out byte length pointer was null.");
	if (SDL_HasClipboardText() != SDL_TRUE) {
		*outByteLength = 0;
		return;
	}
	auto text = SDL_GetClipboardText();
	if (text == nullptr) {
		*outByteLength = 0;
		return;
	}
	*outByteLength = static_cast<int32_t>(SDL_strlen(text));
	SDL_free(text);
}
StartExportedFunc(get_clipboard_text_length, int32_t* outByteLength) {
	native_impl_window::get_clipboard_text_length(outByteLength);
	EndExportedFunc
}

void native_impl_window::get_clipboard_text(char* resultBuffer, int32_t bufferLen) {
	ThrowIfNull(resultBuffer, "Result buffer was null.");
	ThrowIfNegative(bufferLen, "Buffer length was negative.");
	if (bufferLen == 0) return;
	auto text = SDL_GetClipboardText();
	if (text == nullptr) {
		resultBuffer[0] = '\0';
		return;
	}
	interop_utils::safe_copy_string(resultBuffer, bufferLen, text);
	SDL_free(text);
}
StartExportedFunc(get_clipboard_text, char* resultBuffer, int32_t bufferLen) {
	native_impl_window::get_clipboard_text(resultBuffer, bufferLen);
	EndExportedFunc
}

void native_impl_window::set_clipboard_text(const char* newText) {
	ThrowIfNull(newText, "Text was null.");
	ThrowIfNotZero(SDL_SetClipboardText(newText), "Could not set clipboard text: ", SDL_GetError());
}
StartExportedFunc(set_clipboard_text, const char* newText) {
	native_impl_window::set_clipboard_text(newText);
	EndExportedFunc
}



void native_impl_window::dispose_window(WindowHandle handle) {
	ThrowIfNull(handle, "Window was null.");
#if defined(TFFR_MACOS)
	auto const iter = metal_views.find(handle);
	if (iter != metal_views.end()) {
		SDL_Metal_DestroyView(iter->second);
		metal_views.erase(iter);
	}
#endif
	SDL_DestroyWindow(handle);
}
StartExportedFunc(dispose_window, WindowHandle handle) {
	native_impl_window::dispose_window(handle);
	EndExportedFunc
}