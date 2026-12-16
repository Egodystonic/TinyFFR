#include "pch.h"
#include "scene/native_impl_importable_surface.h"

#include "native_impl_init.h"
#include "utils_and_constants.h"
#include "filament/Engine.h"
#include <atomic>
#include <cstring>
#include <mutex>

namespace {
	enum class importable_slot_state : uint8_t {
		free,
		producer_owned,
		presented
	};

	struct importable_slot {
		importable_slot_state state = importable_slot_state::free;
		bool releasePending = false;
		uint64_t releaseSerial = 0;
		uint64_t presentSequence = 0;
		uint64_t timelineValue = 0;
	};
}

struct importable_surface_descriptor {
	std::mutex mutex;
	importable_backend_surface* backend = nullptr;
	int32_t handleType = IMPORTABLE_SURFACE_HANDLE_TYPE_NONE;
	uint32_t imageCount = 0;
	importable_slot slots[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
	uint32_t nextAcquireStartIndex = 0;
	uint64_t nextPresentSequence = 0;
	uint64_t nextLatchSerial = 0;
	bool latchQueued = false;
	std::atomic<uint64_t> submittedSerial { 0 };
};

namespace {
	void latch_on_backend_thread(void* user) {
		auto descriptor = static_cast<importable_surface_descriptor*>(user);
		importable_latch_slot latchSlots[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
		uint32_t latchSlotCount = 0;
		uint64_t serial;
		{
			std::lock_guard lock { descriptor->mutex };
			descriptor->latchQueued = false;
			int32_t newestIndex = -1;
			for (uint32_t i = 0; i < descriptor->imageCount; ++i) {
				auto const& slot = descriptor->slots[i];
				if (slot.state != importable_slot_state::presented) continue;
				if (newestIndex < 0 || slot.presentSequence > descriptor->slots[newestIndex].presentSequence) newestIndex = static_cast<int32_t>(i);
			}
			if (newestIndex < 0) return;

			serial = ++descriptor->nextLatchSerial;
			for (uint32_t i = 0; i < descriptor->imageCount; ++i) {
				auto& slot = descriptor->slots[i];
				if (slot.state != importable_slot_state::presented) continue;
				latchSlots[latchSlotCount++] = {
					.index = i,
					.isCopySource = static_cast<int32_t>(i) == newestIndex,
					.timelineWaitValue = slot.timelineValue + 1U,
					.timelineSignalValue = slot.timelineValue + 2U
				};
				slot.timelineValue += 2U;
				slot.state = importable_slot_state::free;
				slot.releasePending = true;
				slot.releaseSerial = serial;
			}
		}
		importable_surface_backend::submit_latch(descriptor->backend, latchSlots, latchSlotCount);
		descriptor->submittedSerial.store(serial, std::memory_order_release);
	}

	void throw_if_index_invalid(importable_surface_descriptor const* descriptor, uint32_t index) {
		ThrowIf(index >= descriptor->imageCount, "Importable surface image index was out of range.");
	}
}

void native_impl_importable_surface::get_importable_surface_support(int32_t handleType, interop_bool* outSupported, int32_t* outSyncKind) {
	ThrowIfNull(outSupported, "Supported out pointer was null.");
	ThrowIfNull(outSyncKind, "Sync kind out pointer was null.");
	*outSyncKind = IMPORTABLE_SURFACE_SYNC_KIND_NONE;
	*outSupported = importable_surface_backend::get_support(handleType, outSyncKind) ? interop_bool_true : interop_bool_false;
}
StartExportedFunc(get_importable_surface_support, int32_t handleType, interop_bool* outSupported, int32_t* outSyncKind) {
	native_impl_importable_surface::get_importable_surface_support(handleType, outSupported, outSyncKind);
	EndExportedFunc
}

void native_impl_importable_surface::get_shared_surface_device_ids(uint8_t* outDeviceUuid, uint8_t* outDriverUuid, uint8_t* outDeviceLuid, interop_bool* outLuidValid) {
	ThrowIfNull(outDeviceUuid, "Device UUID out pointer was null.");
	ThrowIfNull(outDriverUuid, "Driver UUID out pointer was null.");
	ThrowIfNull(outDeviceLuid, "Device LUID out pointer was null.");
	ThrowIfNull(outLuidValid, "LUID valid out pointer was null.");
	std::memset(outDeviceUuid, 0, SHARED_SURFACE_DEVICE_UUID_LENGTH);
	std::memset(outDriverUuid, 0, SHARED_SURFACE_DRIVER_UUID_LENGTH);
	std::memset(outDeviceLuid, 0, SHARED_SURFACE_DEVICE_LUID_LENGTH);
	*outLuidValid = interop_bool_false;
	importable_surface_backend::get_device_ids(outDeviceUuid, outDriverUuid, outDeviceLuid, outLuidValid);
}
StartExportedFunc(get_shared_surface_device_ids, uint8_t* outDeviceUuid, uint8_t* outDriverUuid, uint8_t* outDeviceLuid, interop_bool* outLuidValid) {
	native_impl_importable_surface::get_shared_surface_device_ids(outDeviceUuid, outDriverUuid, outDeviceLuid, outLuidValid);
	EndExportedFunc
}

void native_impl_importable_surface::allocate_importable_surface(uint32_t width, uint32_t height, int32_t handleType, uint32_t imageCount, interop_bool imagesStoreRowsTopToBottom, ImportableSurfaceHandle* outSurface, TextureHandle* outTexture) {
	ThrowIfNull(outSurface, "Surface out pointer was null.");
	ThrowIfNull(outTexture, "Texture out pointer was null.");
	ThrowIf(width == 0 || height == 0, "Importable surface dimensions must be positive.");
	ThrowIf(imageCount == 0 || imageCount > IMPORTABLE_SURFACE_MAX_IMAGE_COUNT, "Importable surface image count was out of range.");
	int32_t syncKind;
	ThrowIf(!importable_surface_backend::get_support(handleType, &syncKind), "Importable surfaces with this handle type are not supported on this device.");

	auto descriptor = new importable_surface_descriptor();
	descriptor->handleType = handleType;
	descriptor->imageCount = imageCount;
	try {
		descriptor->backend = importable_surface_backend::create(width, height, handleType, imageCount, static_cast<bool>(imagesStoreRowsTopToBottom), outTexture);
	}
	catch (...) {
		delete descriptor;
		throw;
	}
	*outSurface = descriptor;
}
StartExportedFunc(allocate_importable_surface, uint32_t width, uint32_t height, int32_t handleType, uint32_t imageCount, interop_bool imagesStoreRowsTopToBottom, ImportableSurfaceHandle* outSurface, TextureHandle* outTexture) {
	native_impl_importable_surface::allocate_importable_surface(width, height, handleType, imageCount, imagesStoreRowsTopToBottom, outSurface, outTexture);
	EndExportedFunc
}

void native_impl_importable_surface::export_importable_surface_image_handles(ImportableSurfaceHandle surface, uint32_t index, int64_t* outImageHandle, uint64_t* outImageSizeBytes, interop_bool* outIsDedicatedAllocation, int64_t* outReadyHandle, int64_t* outReleasedHandle) {
	ThrowIfNull(surface, "Surface was null.");
	ThrowIfNull(outImageHandle, "Image handle out pointer was null.");
	ThrowIfNull(outImageSizeBytes, "Image size out pointer was null.");
	ThrowIfNull(outIsDedicatedAllocation, "Dedicated allocation out pointer was null.");
	ThrowIfNull(outReadyHandle, "Ready handle out pointer was null.");
	ThrowIfNull(outReleasedHandle, "Released handle out pointer was null.");
	throw_if_index_invalid(surface, index);
	*outImageHandle = 0;
	*outImageSizeBytes = 0;
	*outIsDedicatedAllocation = interop_bool_false;
	*outReadyHandle = 0;
	*outReleasedHandle = 0;
	importable_surface_backend::export_image_handles(surface->backend, index, outImageHandle, outImageSizeBytes, outIsDedicatedAllocation, outReadyHandle, outReleasedHandle);
}
StartExportedFunc(export_importable_surface_image_handles, ImportableSurfaceHandle surface, uint32_t index, int64_t* outImageHandle, uint64_t* outImageSizeBytes, interop_bool* outIsDedicatedAllocation, int64_t* outReadyHandle, int64_t* outReleasedHandle) {
	native_impl_importable_surface::export_importable_surface_image_handles(surface, index, outImageHandle, outImageSizeBytes, outIsDedicatedAllocation, outReadyHandle, outReleasedHandle);
	EndExportedFunc
}

void native_impl_importable_surface::close_importable_surface_handle(int32_t handleType, int64_t handle) {
	if (handle == 0) return;
	importable_surface_backend::close_handle(handleType, handle);
}
StartExportedFunc(close_importable_surface_handle, int32_t handleType, int64_t handle) {
	native_impl_importable_surface::close_importable_surface_handle(handleType, handle);
	EndExportedFunc
}

void native_impl_importable_surface::try_acquire_importable_surface_image(ImportableSurfaceHandle surface, uint32_t* outIndex, interop_bool* outMustWaitForRelease, uint64_t* outTimelineWaitValue, uint64_t* outTimelineSignalValue, interop_bool* outAcquired) {
	ThrowIfNull(surface, "Surface was null.");
	ThrowIfNull(outIndex, "Index out pointer was null.");
	ThrowIfNull(outMustWaitForRelease, "Must-wait out pointer was null.");
	ThrowIfNull(outTimelineWaitValue, "Timeline wait value out pointer was null.");
	ThrowIfNull(outTimelineSignalValue, "Timeline signal value out pointer was null.");
	ThrowIfNull(outAcquired, "Acquired out pointer was null.");
	*outIndex = 0;
	*outMustWaitForRelease = interop_bool_false;
	*outTimelineWaitValue = 0;
	*outTimelineSignalValue = 0;
	*outAcquired = interop_bool_false;

	auto const submittedSerial = surface->submittedSerial.load(std::memory_order_acquire);
	std::lock_guard lock { surface->mutex };
	for (uint32_t offset = 0; offset < surface->imageCount; ++offset) {
		auto const index = (surface->nextAcquireStartIndex + offset) % surface->imageCount;
		auto& slot = surface->slots[index];
		if (slot.state != importable_slot_state::free) continue;
		if (slot.releasePending && slot.releaseSerial > submittedSerial) continue;
		slot.state = importable_slot_state::producer_owned;
		*outMustWaitForRelease = slot.releasePending ? interop_bool_true : interop_bool_false;
		slot.releasePending = false;
		*outTimelineWaitValue = slot.timelineValue;
		*outTimelineSignalValue = slot.timelineValue + 1U;
		*outIndex = index;
		*outAcquired = interop_bool_true;
		surface->nextAcquireStartIndex = (index + 1U) % surface->imageCount;
		return;
	}
}
StartExportedFunc(try_acquire_importable_surface_image, ImportableSurfaceHandle surface, uint32_t* outIndex, interop_bool* outMustWaitForRelease, uint64_t* outTimelineWaitValue, uint64_t* outTimelineSignalValue, interop_bool* outAcquired) {
	native_impl_importable_surface::try_acquire_importable_surface_image(surface, outIndex, outMustWaitForRelease, outTimelineWaitValue, outTimelineSignalValue, outAcquired);
	EndExportedFunc
}

void native_impl_importable_surface::present_importable_surface_image(ImportableSurfaceHandle surface, uint32_t index, interop_bool producerSignalledReady) {
	ThrowIfNull(surface, "Surface was null.");
	throw_if_index_invalid(surface, index);
	auto enqueueLatch = false;
	{
		std::lock_guard lock { surface->mutex };
		auto& slot = surface->slots[index];
		ThrowIf(slot.state != importable_slot_state::producer_owned, "Can not present an importable surface image that was not acquired.");
		if (!producerSignalledReady) {
			slot.state = importable_slot_state::free;
			return;
		}
		slot.state = importable_slot_state::presented;
		slot.presentSequence = ++surface->nextPresentSequence;
		if (!surface->latchQueued) {
			surface->latchQueued = true;
			enqueueLatch = true;
		}
	}
	if (!enqueueLatch) return;
	filament_engine->tffrEnqueueBackendCallback(&latch_on_backend_thread, surface);
	filament_engine->flush();
}
StartExportedFunc(present_importable_surface_image, ImportableSurfaceHandle surface, uint32_t index, interop_bool producerSignalledReady) {
	native_impl_importable_surface::present_importable_surface_image(surface, index, producerSignalledReady);
	EndExportedFunc
}

void native_impl_importable_surface::dispose_importable_surface(ImportableSurfaceHandle surface) {
	ThrowIfNull(surface, "Surface was null.");
	filament_engine->flushAndWait();
	importable_surface_backend::destroy(surface->backend);
	delete surface;
}
StartExportedFunc(dispose_importable_surface, ImportableSurfaceHandle surface) {
	native_impl_importable_surface::dispose_importable_surface(surface);
	EndExportedFunc
}

void native_impl_importable_surface::debug_produce_importable_surface_image(ImportableSurfaceHandle surface, uint32_t index, interop_bool mustWaitForRelease, uint64_t timelineWaitValue, uint64_t timelineSignalValue, float firstR, float firstG, float firstB, float firstA, float secondR, float secondG, float secondB, float secondA) {
	ThrowIfNull(surface, "Surface was null.");
	throw_if_index_invalid(surface, index);
	{
		std::lock_guard lock { surface->mutex };
		ThrowIf(surface->slots[index].state != importable_slot_state::producer_owned, "Can not produce into an importable surface image that was not acquired.");
	}
	float const firstHalf[4] { firstR, firstG, firstB, firstA };
	float const secondHalf[4] { secondR, secondG, secondB, secondA };
	filament_engine->flushAndWait();
	importable_surface_backend::debug_produce(surface->backend, index, static_cast<bool>(mustWaitForRelease), timelineWaitValue, timelineSignalValue, firstHalf, secondHalf);
}
StartExportedFunc(debug_produce_importable_surface_image, ImportableSurfaceHandle surface, uint32_t index, interop_bool mustWaitForRelease, uint64_t timelineWaitValue, uint64_t timelineSignalValue, float firstR, float firstG, float firstB, float firstA, float secondR, float secondG, float secondB, float secondA) {
	native_impl_importable_surface::debug_produce_importable_surface_image(surface, index, mustWaitForRelease, timelineWaitValue, timelineSignalValue, firstR, firstG, firstB, firstA, secondR, secondG, secondB, secondA);
	EndExportedFunc
}
