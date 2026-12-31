#pragma once

#if !defined(TFFR_WIN) && !defined(TFFR_LINUX) && !defined(TFFR_MACOS) && !defined(TFFR_WEB)
#error "Require definition of at least one of TFFR_ platform specifier"
#endif
#include "utils_and_constants.h"

typedef void* BufferIdentity;
typedef void(*deallocate_asset_buffer_delegate)(BufferIdentity bufferIdentity);
typedef void(*log_notify_delegate)(const char* msg, int32_t level);

constexpr int32_t log_level_info = 0;
constexpr int32_t log_level_warning = 1;
constexpr int32_t log_level_error = 2;
constexpr int32_t log_level_debug = 3;
constexpr int32_t log_level_verbose = 4;

class native_impl_init {
public:
	static filament::Engine* filament_engine_ptr;
	static deallocate_asset_buffer_delegate deallocation_delegate;
	static log_notify_delegate log_delegate;
	static interop_bool vsync_enabled;
	
	static void exec_once_only_init_sdl();
	static void set_buffer_deallocation_delegate(deallocate_asset_buffer_delegate deallocationDelegate);
	static void set_log_notify_delegate(log_notify_delegate logNotifyDelegate);
	static void notify_of_log_msg(const char* msg, int32_t level = log_level_info);

	static void on_factory_build(interop_bool enableVsync, uint32_t commandBufferSizeMb, uint32_t minCommandBufferSizeMb, uint32_t perRenderPassArenaSizeMb, uint32_t driverHandleArenaSizeMb, uint32_t perFrameCommandsSizeMb, int32_t renderingApiIndex, filament::backend::swapchain_recreation_notify_delegate swapchainRecreationHintCallback);
	static void on_factory_teardown();
};