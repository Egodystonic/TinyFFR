#include "pch.h"
#include "native_impl_init.h"

#include "utils_and_constants.h"
#include "assets/native_impl_texture_compression.h"
#include "scene/native_impl_vulkan_platform.h"
#include "sdl/SDL.h"
#include "filament/utils/Log.h"

filament::Engine* native_impl_init::filament_engine_ptr;
deallocate_asset_buffer_delegate native_impl_init::deallocation_delegate;
log_notify_delegate native_impl_init::log_delegate;
interop_bool native_impl_init::vsync_enabled = interop_bool_true;

void native_impl_init::exec_once_only_init_sdl() {
#if defined(TFFR_WIN)
	SDL_SetHint(SDL_HINT_WINDOWS_DPI_AWARENESS, "permonitorv2");
#elif defined(TFFR_LINUX)
	SDL_SetHint(SDL_HINT_VIDEODRIVER, "wayland");
#endif
	
	auto sdlInitResult = SDL_Init(SDL_INIT_VIDEO | SDL_INIT_GAMECONTROLLER);
	ThrowIfNotZero(sdlInitResult, "Could not initialize SDL: ", SDL_GetError());
	
	SDL_StopTextInput(); // Required to stop SDL sending some key inputs as SDL_TEXTINPUT events instead of SDL_KEYDOWN etc
}
StartExportedFunc(exec_once_only_init_sdl) {
	native_impl_init::exec_once_only_init_sdl();
	EndExportedFunc
}


void native_impl_init::set_buffer_deallocation_delegate(deallocate_asset_buffer_delegate deallocationDelegate) {
	ThrowIfNull(deallocationDelegate, "Deallocation delegate was null.");
	deallocation_delegate = deallocationDelegate;
}
StartExportedFunc(set_buffer_deallocation_delegate, deallocate_asset_buffer_delegate deallocationDelegate) {
	native_impl_init::set_buffer_deallocation_delegate(deallocationDelegate);
	EndExportedFunc
}

static void forward_filament_log(void* level, const char* msg) {
	native_impl_init::notify_of_log_msg(msg, static_cast<int32_t>(reinterpret_cast<intptr_t>(level)));
}

void native_impl_init::set_log_notify_delegate(log_notify_delegate logNotifyDelegate) {
	ThrowIfNull(logNotifyDelegate, "Log notify delegate was null.");
	log_delegate = logNotifyDelegate;
	utils::slog.i.setConsumer(&forward_filament_log, reinterpret_cast<void*>(static_cast<intptr_t>(log_level_info)));
	utils::slog.w.setConsumer(&forward_filament_log, reinterpret_cast<void*>(static_cast<intptr_t>(log_level_warning)));
	utils::slog.e.setConsumer(&forward_filament_log, reinterpret_cast<void*>(static_cast<intptr_t>(log_level_error)));
	utils::slog.d.setConsumer(&forward_filament_log, reinterpret_cast<void*>(static_cast<intptr_t>(log_level_debug)));
	utils::slog.v.setConsumer(&forward_filament_log, reinterpret_cast<void*>(static_cast<intptr_t>(log_level_verbose)));
}
StartExportedFunc(set_log_notify_delegate, log_notify_delegate logNotifyDelegate) {
	native_impl_init::set_log_notify_delegate(logNotifyDelegate);
	EndExportedFunc
}

void native_impl_init::notify_of_log_msg(const char* msg, int32_t level) {
	if (log_delegate == nullptr) return;
	log_delegate(msg == nullptr ? "" : msg, level);
}

void native_impl_init::on_factory_build(interop_bool enableVsync, uint32_t commandBufferSizeMb, interop_bool furtherReduceMemoryUsage, int32_t renderingApiIndex, filament::backend::swapchain_recreation_notify_delegate swapchainRecreationHintCallback) {
	vsync_enabled = enableVsync;

	auto config = filament::Engine::Config{
		.commandBufferSizeMB = commandBufferSizeMb * 5U, // x5 because we allow up to 5x frame queue
		.perRenderPassArenaSizeMB = furtherReduceMemoryUsage ? 3U : 70U,
		.driverHandleArenaSizeMB = furtherReduceMemoryUsage ? 8U : 128U,
		.minCommandBufferSizeMB = commandBufferSizeMb,
		.perFrameCommandsSizeMB = furtherReduceMemoryUsage ? 2U : 35U,
		.disableVsync = enableVsync ? false : true,
		.swapchainRecreationHintCallback = swapchainRecreationHintCallback
	};
	
#if defined(TFFR_MACOS)
	auto backend = filament::Engine::Backend::METAL;
#elif defined(TFFR_LINUX)
	auto backend = filament::Engine::Backend::VULKAN;
#elif defined(TFFR_WEB)
	auto backend = filament::Engine::Backend::WEBGPU;
#else
	auto backend = (renderingApiIndex == RENDERING_API_OPENGL ? filament::Engine::Backend::OPENGL : filament::Engine::Backend::VULKAN);
#endif
	if (renderingApiIndex == RENDERING_API_WEBGPU) {
#if defined(TFFR_WEBGPU)
		backend = filament::Engine::Backend::WEBGPU;
#else
		Throw("WebGPU rendering was requested but this build of TinyFFR.Native was built without the WebGPU backend (build Filament with the 'webgpu' third-party build argument).");
#endif
	}

	auto builder = filament::Engine::Builder();
	builder
		.backend(backend)
		.featureLevel(filament::Engine::FeatureLevel::FEATURE_LEVEL_3)
		.config(&config);
#if defined(TFFR_LINUX) || defined(TFFR_WIN)
	if (backend == filament::Engine::Backend::VULKAN) {
		tffr_vulkan_platform::instance = new tffr_vulkan_platform();
		builder.platform(tffr_vulkan_platform::instance);
	}
#endif
	filament_engine_ptr = builder.build();

	ThrowIfNull(filament_engine_ptr, "Could not initialize filament.");
#if defined(TFFR_LINUX) || defined(TFFR_WIN)
	if (tffr_vulkan_platform::instance != nullptr) tffr_vulkan_platform::instance->evaluate_export_support();
#endif

	native_impl_texture_compression::initialize_encoders();
}
StartExportedFunc(on_factory_build, interop_bool enableVsync, uint32_t commandBufferSizeMb, interop_bool furtherReduceMemoryUsage, int32_t renderingApiIndex, filament::backend::swapchain_recreation_notify_delegate swapchainRecreationHintCallback) {
	native_impl_init::on_factory_build(enableVsync, commandBufferSizeMb, furtherReduceMemoryUsage, renderingApiIndex, swapchainRecreationHintCallback);
	EndExportedFunc
}
void native_impl_init::on_factory_teardown() {
	vsync_enabled = interop_bool_true;
	if (filament_engine_ptr != nullptr) filament::Engine::destroy(&filament_engine_ptr);
#if defined(TFFR_LINUX) || defined(TFFR_WIN)
	if (tffr_vulkan_platform::instance != nullptr) tffr_vulkan_platform::instance->release_os_resources();
	DeleteAndNull(tffr_vulkan_platform::instance);
#endif
}
StartExportedFunc(on_factory_teardown) {
	native_impl_init::on_factory_teardown();
	EndExportedFunc
}