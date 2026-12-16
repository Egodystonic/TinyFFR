#pragma once

#include "scene/native_impl_vulkan_platform.h"

#if defined(TFFR_LINUX) || defined(TFFR_WIN)
#include <deque>
#include <mutex>
#include <vector>

struct exportable_surface_descriptor {
	std::mutex mutex;
	int32_t handleType;
	VkFormat colorFormat;
	VkImageLayout exportedLayout;
	uint32_t width;
	uint32_t height;
	uint32_t generation = 0;
	uint32_t liveWidth = 0;
	uint32_t liveHeight = 0;
	bool hasLiveSwapChain = false;
	exportable_image_slot slots[EXPORTABLE_SURFACE_IMAGE_COUNT + 1];
	std::deque<uint32_t> presentedQueue;
	uint32_t nextAcquireStartIndex = 0;
};

struct exportable_swap_chain : public filament::backend::Platform::SwapChain {
	static constexpr uint32_t InitialSubmissionSlotCount = 8;
	static constexpr uint32_t MaxSubmissionSlotCount = 64;

	exportable_surface_descriptor* descriptor;
	VkDevice device;
	VkQueue queue;
	VkImage depthImage = VK_NULL_HANDLE;
	VkDeviceMemory depthMemory = VK_NULL_HANDLE;
	VkFormat depthFormat = VK_FORMAT_UNDEFINED;
	VkCommandPool commandPool = VK_NULL_HANDLE;
	std::vector<VkCommandBuffer> commandBuffers;
	std::vector<VkFence> fences;
	std::vector<uint8_t> fenceSubmitted;
	uint32_t nextSubmissionSlot = 0;
};

struct exportable_submission {
	VkImage image = VK_NULL_HANDLE;
	VkImageLayout oldLayout = VK_IMAGE_LAYOUT_UNDEFINED;
	VkImageLayout newLayout = VK_IMAGE_LAYOUT_UNDEFINED;
	VkAccessFlags srcAccess = 0;
	VkAccessFlags dstAccess = 0;
	uint32_t srcQueueFamily = VK_QUEUE_FAMILY_IGNORED;
	uint32_t dstQueueFamily = VK_QUEUE_FAMILY_IGNORED;
	VkSemaphore waitSemaphores[EXPORTABLE_SURFACE_IMAGE_COUNT + 2] = {};
	uint32_t waitSemaphoreCount = 0;
	VkSemaphore signalSemaphore = VK_NULL_HANDLE;
	VkDeviceMemory keyedMutexMemory = VK_NULL_HANDLE;
	bool acquireKeyedMutex = false;
	uint64_t keyedMutexAcquireKey = 0;
	bool releaseKeyedMutex = false;
	uint64_t keyedMutexReleaseKey = 0;
	VkFence completionFence = VK_NULL_HANDLE;
};

struct alignas(16) exportable_submit_extension_storage {
	uint8_t bytes[256];
};

#endif
