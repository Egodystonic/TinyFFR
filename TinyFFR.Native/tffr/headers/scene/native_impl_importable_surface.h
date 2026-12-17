#pragma once

#include "utils_and_constants.h"
#include "assets/native_impl_render_assets.h"

#define IMPORTABLE_SURFACE_HANDLE_TYPE_NONE 0
#define IMPORTABLE_SURFACE_HANDLE_TYPE_VULKAN_OPAQUE_FD 1
#define IMPORTABLE_SURFACE_HANDLE_TYPE_D3D11_TEXTURE_NT_HANDLE 2
#define IMPORTABLE_SURFACE_HANDLE_TYPE_IOSURFACE_REF 4

#define IMPORTABLE_SURFACE_SYNC_KIND_NONE 0
#define IMPORTABLE_SURFACE_SYNC_KIND_VULKAN_OPAQUE_FD_SEMAPHORES 1
#define IMPORTABLE_SURFACE_SYNC_KIND_DXGI_KEYED_MUTEX 2
#define IMPORTABLE_SURFACE_SYNC_KIND_METAL_SHARED_EVENT_TIMELINE 4

#define IMPORTABLE_SURFACE_MAX_IMAGE_COUNT 8
#define SHARED_SURFACE_DEVICE_UUID_LENGTH 16
#define SHARED_SURFACE_DRIVER_UUID_LENGTH 16
#define SHARED_SURFACE_DEVICE_LUID_LENGTH 8

struct importable_surface_descriptor;
typedef importable_surface_descriptor* ImportableSurfaceHandle;

struct importable_backend_surface;

struct importable_latch_slot {
	uint32_t index;
	bool isCopySource;
	uint64_t timelineWaitValue;
	uint64_t timelineSignalValue;
};

namespace importable_surface_backend {
	bool get_support(int32_t handleType, int32_t* outSyncKind);
	void get_device_ids(uint8_t* outDeviceUuid, uint8_t* outDriverUuid, uint8_t* outDeviceLuid, interop_bool* outLuidValid);
	importable_backend_surface* create(uint32_t width, uint32_t height, int32_t handleType, uint32_t imageCount, bool imagesStoreRowsTopToBottom, TextureHandle* outTexture);
	void export_image_handles(importable_backend_surface* surface, uint32_t index, int64_t* outImageHandle, uint64_t* outImageSizeBytes, interop_bool* outIsDedicatedAllocation, int64_t* outReadyHandle, int64_t* outReleasedHandle);
	void close_handle(int32_t handleType, int64_t handle);
	void submit_latch(importable_backend_surface* surface, importable_latch_slot const* slots, uint32_t slotCount);
	void release_texture(importable_backend_surface* surface);
	void destroy(importable_backend_surface* surface);
	void debug_produce(importable_backend_surface* surface, uint32_t index, bool mustWaitForRelease, uint64_t timelineWaitValue, uint64_t timelineSignalValue, float const* firstHalfColor, float const* secondHalfColor);
}

class native_impl_importable_surface {
public:
	static void get_importable_surface_support(int32_t handleType, interop_bool* outSupported, int32_t* outSyncKind);
	static void get_shared_surface_device_ids(uint8_t* outDeviceUuid, uint8_t* outDriverUuid, uint8_t* outDeviceLuid, interop_bool* outLuidValid);
	static void allocate_importable_surface(uint32_t width, uint32_t height, int32_t handleType, uint32_t imageCount, interop_bool imagesStoreRowsTopToBottom, ImportableSurfaceHandle* outSurface, TextureHandle* outTexture);
	static void export_importable_surface_image_handles(ImportableSurfaceHandle surface, uint32_t index, int64_t* outImageHandle, uint64_t* outImageSizeBytes, interop_bool* outIsDedicatedAllocation, int64_t* outReadyHandle, int64_t* outReleasedHandle);
	static void close_importable_surface_handle(int32_t handleType, int64_t handle);
	static void try_acquire_importable_surface_image(ImportableSurfaceHandle surface, uint32_t* outIndex, interop_bool* outMustWaitForRelease, uint64_t* outTimelineWaitValue, uint64_t* outTimelineSignalValue, interop_bool* outAcquired);
	static void present_importable_surface_image(ImportableSurfaceHandle surface, uint32_t index, interop_bool producerSignalledReady);
	static void dispose_importable_surface(ImportableSurfaceHandle surface);
	static void debug_produce_importable_surface_image(ImportableSurfaceHandle surface, uint32_t index, interop_bool mustWaitForRelease, uint64_t timelineWaitValue, uint64_t timelineSignalValue, float firstR, float firstG, float firstB, float firstA, float secondR, float secondG, float secondB, float secondA);
};
