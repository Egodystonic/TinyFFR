#include "pch.h"
#include "scene/native_impl_importable_surface.h"

#if !defined(TFFR_LINUX) && !defined(TFFR_WIN) && !defined(TFFR_MACOS)

struct importable_backend_surface { };

bool importable_surface_backend::get_support(int32_t handleType, int32_t* outSyncKind) { return false; }

void importable_surface_backend::get_device_ids(uint8_t* outDeviceUuid, uint8_t* outDriverUuid, uint8_t* outDeviceLuid, interop_bool* outLuidValid) { }

importable_backend_surface* importable_surface_backend::create(uint32_t width, uint32_t height, int32_t handleType, uint32_t imageCount, bool imagesStoreRowsTopToBottom, TextureHandle* outTexture) {
	Throw("Importable surfaces are not supported on this platform.");
}

void importable_surface_backend::export_image_handles(importable_backend_surface* surface, uint32_t index, int64_t* outImageHandle, uint64_t* outImageSizeBytes, interop_bool* outIsDedicatedAllocation, int64_t* outReadyHandle, int64_t* outReleasedHandle) {
	Throw("Importable surfaces are not supported on this platform.");
}

void importable_surface_backend::close_handle(int32_t handleType, int64_t handle) { }

void importable_surface_backend::submit_latch(importable_backend_surface* surface, importable_latch_slot const* slots, uint32_t slotCount) { }

void importable_surface_backend::release_texture(importable_backend_surface* surface) { }

void importable_surface_backend::destroy(importable_backend_surface* surface) { }

void importable_surface_backend::debug_produce(importable_backend_surface* surface, uint32_t index, bool mustWaitForRelease, uint64_t timelineWaitValue, uint64_t timelineSignalValue, float const* firstHalfColor, float const* secondHalfColor) {
	Throw("Importable surfaces are not supported on this platform.");
}

#endif
