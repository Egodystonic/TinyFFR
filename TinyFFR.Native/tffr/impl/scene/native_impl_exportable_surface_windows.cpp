#include "pch.h"
#if defined(TFFR_WIN)
#include <d3d11_1.h>
#include <dxgi1_2.h>
#include <utils/unwindows.h>
#endif
#include "scene/native_impl_exportable_surface_vulkan.h"

#if defined(TFFR_WIN)
#include <cstring>
#include <new>

using namespace bluevk;

namespace {
	constexpr DWORD KeyedMutexAcquireTimeoutMs = INFINITE;

	struct keyed_mutex_submit_extension {
		VkWin32KeyedMutexAcquireReleaseInfoKHR info;
		VkDeviceMemory acquireMemory;
		uint64_t acquireKey;
		uint32_t acquireTimeout;
		VkDeviceMemory releaseMemory;
		uint64_t releaseKey;
	};
	static_assert(sizeof(keyed_mutex_submit_extension) <= sizeof(exportable_submit_extension_storage));
}

void tffr_vulkan_platform::create_shared_image(exportable_surface_descriptor const* descriptor, exportable_image_slot& slot) {
	create_d3d11_backed_image(descriptor->handleType, descriptor->colorFormat, descriptor->liveWidth, descriptor->liveHeight, slot);
}

void const* tffr_vulkan_platform::build_submit_extension_chain(exportable_submission const& submission, exportable_submit_extension_storage& storage) {
	if (!submission.acquireKeyedMutex && !submission.releaseKeyedMutex) return nullptr;
	auto extension = new (storage.bytes) keyed_mutex_submit_extension {};
	extension->acquireMemory = submission.keyedMutexMemory;
	extension->acquireKey = submission.keyedMutexAcquireKey;
	extension->acquireTimeout = KeyedMutexAcquireTimeoutMs;
	extension->releaseMemory = submission.keyedMutexMemory;
	extension->releaseKey = submission.keyedMutexReleaseKey;
	extension->info = {
		.sType = VK_STRUCTURE_TYPE_WIN32_KEYED_MUTEX_ACQUIRE_RELEASE_INFO_KHR,
		.acquireCount = submission.acquireKeyedMutex ? 1U : 0U,
		.pAcquireSyncs = &extension->acquireMemory,
		.pAcquireKeys = &extension->acquireKey,
		.pAcquireTimeouts = &extension->acquireTimeout,
		.releaseCount = submission.releaseKeyedMutex ? 1U : 0U,
		.pReleaseSyncs = &extension->releaseMemory,
		.pReleaseKeys = &extension->releaseKey
	};
	return &extension->info;
}

#endif
