#include "pch.h"
#include "scene/native_impl_importable_surface.h"
#include "scene/native_impl_exportable_surface_vulkan.h"

#if defined(TFFR_LINUX) || defined(TFFR_WIN)
#include "native_impl_init.h"
#include "filament/Engine.h"
#include "filament/Texture.h"
#include <cmath>
#include <cstring>

using namespace bluevk;

namespace {
	constexpr uint32_t SubmissionSlotCount = 4;
	constexpr VkImageUsageFlags DisplayUsage = VK_IMAGE_USAGE_SAMPLED_BIT | VK_IMAGE_USAGE_TRANSFER_DST_BIT;
	constexpr VkFormat DisplayFormat = VK_FORMAT_R8G8B8A8_UNORM;
#if defined(TFFR_WIN)
	constexpr int32_t SupportedHandleType = IMPORTABLE_SURFACE_HANDLE_TYPE_D3D11_TEXTURE_NT_HANDLE;
	constexpr int32_t SupportedSyncKind = IMPORTABLE_SURFACE_SYNC_KIND_DXGI_KEYED_MUTEX;
	constexpr int32_t EquivalentExportHandleType = EXPORTABLE_SURFACE_HANDLE_TYPE_D3D11_TEXTURE_NT_HANDLE;
	constexpr VkFormat RingFormat = VK_FORMAT_B8G8R8A8_UNORM;
	constexpr VkImageLayout ExternalLayout = VK_IMAGE_LAYOUT_GENERAL;
	constexpr bool UsesKeyedMutex = true;
	constexpr uint32_t KeyedMutexTimeoutMs = 0xFFFFFFFFU;
#else
	constexpr int32_t SupportedHandleType = IMPORTABLE_SURFACE_HANDLE_TYPE_VULKAN_OPAQUE_FD;
	constexpr int32_t SupportedSyncKind = IMPORTABLE_SURFACE_SYNC_KIND_VULKAN_OPAQUE_FD_SEMAPHORES;
	constexpr int32_t EquivalentExportHandleType = EXPORTABLE_SURFACE_HANDLE_TYPE_VULKAN_OPAQUE_FD;
	constexpr VkFormat RingFormat = VK_FORMAT_R8G8B8A8_UNORM;
	constexpr VkImageLayout ExternalLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
	constexpr bool UsesKeyedMutex = false;
#endif
	constexpr uint64_t ProducerKeyedMutexAcquireKey = 0U;
	constexpr uint64_t ProducerKeyedMutexReleaseKey = 1U;
}

struct importable_backend_surface {
	uint32_t width = 0;
	uint32_t height = 0;
	uint32_t imageCount = 0;
	bool imagesStoreRowsTopToBottom = false;
	exportable_image_slot ring[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
	VkImage displayImage = VK_NULL_HANDLE;
	VkDeviceMemory displayMemory = VK_NULL_HANDLE;
	bool displayImageOwnedByFilament = false;
	filament::Texture* displayTexture = nullptr;
	filament::backend::Platform::ExternalImageHandle displayExternalImage;
	VkCommandPool commandPool = VK_NULL_HANDLE;
	VkCommandBuffer commandBuffers[SubmissionSlotCount] = {};
	VkFence fences[SubmissionSlotCount] = {};
	bool fenceSubmitted[SubmissionSlotCount] = {};
	uint32_t nextSubmissionSlot = 0;
	VkBuffer debugStagingBuffer = VK_NULL_HANDLE;
	VkDeviceMemory debugStagingMemory = VK_NULL_HANDLE;
	void* debugStagingMapped = nullptr;
};

namespace {
	tffr_vulkan_platform* platform_or_throw() {
		ThrowIf(tffr_vulkan_platform::instance == nullptr, "Importable surfaces require the Vulkan backend.");
		return tffr_vulkan_platform::instance;
	}

	VkImageMemoryBarrier image_barrier(VkImage image, VkImageLayout oldLayout, VkImageLayout newLayout, VkAccessFlags srcAccess, VkAccessFlags dstAccess, uint32_t srcFamily = VK_QUEUE_FAMILY_IGNORED, uint32_t dstFamily = VK_QUEUE_FAMILY_IGNORED) {
		return VkImageMemoryBarrier {
			.sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER,
			.srcAccessMask = srcAccess,
			.dstAccessMask = dstAccess,
			.oldLayout = oldLayout,
			.newLayout = newLayout,
			.srcQueueFamilyIndex = srcFamily,
			.dstQueueFamilyIndex = dstFamily,
			.image = image,
			.subresourceRange = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1 }
		};
	}

	uint32_t acquire_submission_slot(importable_backend_surface* surface, VkDevice device) {
		for (uint32_t offset = 0; offset < SubmissionSlotCount; ++offset) {
			auto const slot = (surface->nextSubmissionSlot + offset) % SubmissionSlotCount;
			if (surface->fenceSubmitted[slot] && vkGetFenceStatus(device, surface->fences[slot]) != VK_SUCCESS) continue;
			if (surface->fenceSubmitted[slot]) {
				exportable_check_vk(vkResetFences(device, 1, &surface->fences[slot]), "vkResetFences");
				surface->fenceSubmitted[slot] = false;
			}
			surface->nextSubmissionSlot = (slot + 1U) % SubmissionSlotCount;
			return slot;
		}
		auto const slot = surface->nextSubmissionSlot;
		exportable_check_vk(vkWaitForFences(device, 1, &surface->fences[slot], VK_TRUE, UINT64_MAX), "vkWaitForFences");
		exportable_check_vk(vkResetFences(device, 1, &surface->fences[slot]), "vkResetFences");
		surface->fenceSubmitted[slot] = false;
		surface->nextSubmissionSlot = (slot + 1U) % SubmissionSlotCount;
		return slot;
	}

	struct submit_sync {
		VkSemaphore waits[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
		uint32_t waitCount = 0;
		VkSemaphore signals[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
		uint32_t signalCount = 0;
		VkDeviceMemory keyedMutexMemory[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
		uint64_t keyedMutexAcquireKeys[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
		uint32_t keyedMutexTimeouts[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
		uint64_t keyedMutexReleaseKeys[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
		uint32_t keyedMutexCount = 0;

		void add_keyed_mutex(VkDeviceMemory memory, uint64_t acquireKey, uint64_t releaseKey) {
#if defined(TFFR_WIN)
			keyedMutexMemory[keyedMutexCount] = memory;
			keyedMutexAcquireKeys[keyedMutexCount] = acquireKey;
			keyedMutexTimeouts[keyedMutexCount] = KeyedMutexTimeoutMs;
			keyedMutexReleaseKeys[keyedMutexCount] = releaseKey;
			++keyedMutexCount;
#endif
		}
	};

	template <typename TRecorder>
	uint32_t record_and_submit(importable_backend_surface* surface, submit_sync const& sync, TRecorder recorder) {
		auto platform = platform_or_throw();
		auto device = platform->getDevice();
		auto const slot = acquire_submission_slot(surface, device);
		auto commandBuffer = surface->commandBuffers[slot];
		exportable_check_vk(vkResetCommandBuffer(commandBuffer, 0), "vkResetCommandBuffer");
		VkCommandBufferBeginInfo beginInfo { .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO, .flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT };
		exportable_check_vk(vkBeginCommandBuffer(commandBuffer, &beginInfo), "vkBeginCommandBuffer");
		recorder(commandBuffer);
		exportable_check_vk(vkEndCommandBuffer(commandBuffer), "vkEndCommandBuffer");

		VkPipelineStageFlags waitStages[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
		for (uint32_t i = 0; i < sync.waitCount; ++i) waitStages[i] = VK_PIPELINE_STAGE_TRANSFER_BIT;
		void const* submitNext = nullptr;
#if defined(TFFR_WIN)
		VkWin32KeyedMutexAcquireReleaseInfoKHR keyedMutexInfo {
			.sType = VK_STRUCTURE_TYPE_WIN32_KEYED_MUTEX_ACQUIRE_RELEASE_INFO_KHR,
			.acquireCount = sync.keyedMutexCount,
			.pAcquireSyncs = sync.keyedMutexMemory,
			.pAcquireKeys = sync.keyedMutexAcquireKeys,
			.pAcquireTimeouts = sync.keyedMutexTimeouts,
			.releaseCount = sync.keyedMutexCount,
			.pReleaseSyncs = sync.keyedMutexMemory,
			.pReleaseKeys = sync.keyedMutexReleaseKeys
		};
		if (sync.keyedMutexCount > 0) submitNext = &keyedMutexInfo;
#endif
		VkSubmitInfo submitInfo {
			.sType = VK_STRUCTURE_TYPE_SUBMIT_INFO,
			.pNext = submitNext,
			.waitSemaphoreCount = sync.waitCount,
			.pWaitSemaphores = sync.waitCount > 0 ? sync.waits : nullptr,
			.pWaitDstStageMask = sync.waitCount > 0 ? waitStages : nullptr,
			.commandBufferCount = 1,
			.pCommandBuffers = &commandBuffer,
			.signalSemaphoreCount = sync.signalCount,
			.pSignalSemaphores = sync.signalCount > 0 ? sync.signals : nullptr
		};
		exportable_check_vk(vkQueueSubmit(platform->getGraphicsQueue(), 1, &submitInfo, surface->fences[slot]), "vkQueueSubmit");
		surface->fenceSubmitted[slot] = true;
		return slot;
	}

	void wait_for_submission(importable_backend_surface* surface, uint32_t slot) {
		auto device = platform_or_throw()->getDevice();
		exportable_check_vk(vkWaitForFences(device, 1, &surface->fences[slot], VK_TRUE, UINT64_MAX), "vkWaitForFences");
	}

	void wait_for_all_submissions(importable_backend_surface* surface, VkDevice device) {
		for (uint32_t i = 0; i < SubmissionSlotCount; ++i) {
			if (surface->fenceSubmitted[i]) vkWaitForFences(device, 1, &surface->fences[i], VK_TRUE, UINT64_MAX);
		}
	}

	filament::Texture* create_display_texture(importable_backend_surface* surface) {
		auto imported = new tffr_imported_vk_image();
		imported->image = surface->displayImage;
		imported->memory = surface->displayMemory;
		imported->format = DisplayFormat;
		imported->width = surface->width;
		imported->height = surface->height;
		surface->displayExternalImage = filament::backend::Platform::ExternalImageHandle { imported };
		auto texture = filament::Texture::Builder()
			.width(surface->width)
			.height(surface->height)
			.depth(1)
			.levels(1)
			.sampler(filament::Texture::Sampler::SAMPLER_2D)
			.format(filament::Texture::InternalFormat::RGBA8)
			.usage(filament::Texture::Usage::SAMPLEABLE)
			.external()
			.build(*filament_engine);
		ThrowIfNull(texture, "Could not create importable surface texture.");
		texture->setExternalImage(*filament_engine, surface->displayExternalImage);
		surface->displayImageOwnedByFilament = true;
		return texture;
	}

	uint8_t to_unorm8(float v) {
		auto const clamped = v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v);
		return static_cast<uint8_t>(std::lround(clamped * 255.0f));
	}

	void ensure_debug_staging_buffer(importable_backend_surface* surface) {
		if (surface->debugStagingBuffer != VK_NULL_HANDLE) return;
		auto platform = platform_or_throw();
		auto device = platform->getDevice();
		VkBufferCreateInfo bufferInfo {
			.sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,
			.size = static_cast<VkDeviceSize>(surface->width) * surface->height * 4U,
			.usage = VK_BUFFER_USAGE_TRANSFER_SRC_BIT,
			.sharingMode = VK_SHARING_MODE_EXCLUSIVE
		};
		exportable_check_vk(vkCreateBuffer(device, &bufferInfo, nullptr, &surface->debugStagingBuffer), "vkCreateBuffer");
		VkMemoryRequirements requirements;
		vkGetBufferMemoryRequirements(device, surface->debugStagingBuffer, &requirements);
		VkMemoryAllocateInfo allocateInfo {
			.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
			.allocationSize = requirements.size,
			.memoryTypeIndex = platform->find_memory_type(requirements.memoryTypeBits, VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT)
		};
		exportable_check_vk(vkAllocateMemory(device, &allocateInfo, nullptr, &surface->debugStagingMemory), "vkAllocateMemory");
		exportable_check_vk(vkBindBufferMemory(device, surface->debugStagingBuffer, surface->debugStagingMemory, 0), "vkBindBufferMemory");
		exportable_check_vk(vkMapMemory(device, surface->debugStagingMemory, 0, VK_WHOLE_SIZE, 0, &surface->debugStagingMapped), "vkMapMemory");
	}
}

bool importable_surface_backend::get_support(int32_t handleType, int32_t* outSyncKind) {
	auto platform = tffr_vulkan_platform::instance;
	if (platform == nullptr || handleType != SupportedHandleType || !platform->supports_handle_type(EquivalentExportHandleType)) return false;
	*outSyncKind = SupportedSyncKind;
	return true;
}

void importable_surface_backend::get_device_ids(uint8_t* outDeviceUuid, uint8_t* outDriverUuid, uint8_t* outDeviceLuid, interop_bool* outLuidValid) {
	auto platform = tffr_vulkan_platform::instance;
	if (platform == nullptr) return;
	std::memcpy(outDeviceUuid, platform->deviceUuid, SHARED_SURFACE_DEVICE_UUID_LENGTH);
	std::memcpy(outDriverUuid, platform->driverUuid, SHARED_SURFACE_DRIVER_UUID_LENGTH);
	std::memcpy(outDeviceLuid, platform->deviceLuid, SHARED_SURFACE_DEVICE_LUID_LENGTH);
	*outLuidValid = platform->deviceLuidValid ? interop_bool_true : interop_bool_false;
}

importable_backend_surface* importable_surface_backend::create(uint32_t width, uint32_t height, int32_t handleType, uint32_t imageCount, bool imagesStoreRowsTopToBottom, TextureHandle* outTexture) {
	auto platform = platform_or_throw();
	auto device = platform->getDevice();
	auto surface = new importable_backend_surface();
	surface->width = width;
	surface->height = height;
	surface->imageCount = imageCount;
	surface->imagesStoreRowsTopToBottom = imagesStoreRowsTopToBottom;

	try {
		filament_engine->flushAndWait();
		for (uint32_t i = 0; i < imageCount; ++i) platform->create_shareable_image(RingFormat, width, height, surface->ring[i]);

		VkImageCreateInfo displayInfo {
			.sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
			.imageType = VK_IMAGE_TYPE_2D,
			.format = DisplayFormat,
			.extent = { width, height, 1 },
			.mipLevels = 1,
			.arrayLayers = 1,
			.samples = VK_SAMPLE_COUNT_1_BIT,
			.tiling = VK_IMAGE_TILING_OPTIMAL,
			.usage = DisplayUsage,
			.sharingMode = VK_SHARING_MODE_EXCLUSIVE,
			.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED
		};
		exportable_check_vk(vkCreateImage(device, &displayInfo, nullptr, &surface->displayImage), "vkCreateImage");
		VkMemoryRequirements requirements;
		vkGetImageMemoryRequirements(device, surface->displayImage, &requirements);
		VkMemoryAllocateInfo allocateInfo {
			.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
			.allocationSize = requirements.size,
			.memoryTypeIndex = platform->find_memory_type(requirements.memoryTypeBits, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT)
		};
		exportable_check_vk(vkAllocateMemory(device, &allocateInfo, nullptr, &surface->displayMemory), "vkAllocateMemory");
		exportable_check_vk(vkBindImageMemory(device, surface->displayImage, surface->displayMemory, 0), "vkBindImageMemory");

		VkCommandPoolCreateInfo poolInfo {
			.sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,
			.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT,
			.queueFamilyIndex = platform->getGraphicsQueueFamilyIndex()
		};
		exportable_check_vk(vkCreateCommandPool(device, &poolInfo, nullptr, &surface->commandPool), "vkCreateCommandPool");
		VkCommandBufferAllocateInfo bufferInfo {
			.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
			.commandPool = surface->commandPool,
			.level = VK_COMMAND_BUFFER_LEVEL_PRIMARY,
			.commandBufferCount = SubmissionSlotCount
		};
		exportable_check_vk(vkAllocateCommandBuffers(device, &bufferInfo, surface->commandBuffers), "vkAllocateCommandBuffers");
		for (auto& fence : surface->fences) {
			VkFenceCreateInfo fenceInfo { .sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO };
			exportable_check_vk(vkCreateFence(device, &fenceInfo, nullptr, &fence), "vkCreateFence");
		}

		surface->displayTexture = create_display_texture(surface);
		filament_engine->flushAndWait();

		submit_sync sync {};
		for (uint32_t i = 0; i < imageCount; ++i) sync.add_keyed_mutex(surface->ring[i].memory, ProducerKeyedMutexAcquireKey, ProducerKeyedMutexAcquireKey);
		auto const graphicsFamily = platform->getGraphicsQueueFamilyIndex();
		auto const slot = record_and_submit(surface, sync, [&](VkCommandBuffer commandBuffer) {
			VkImageMemoryBarrier barriers[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT + 1];
			uint32_t barrierCount = 0;
			barriers[barrierCount++] = image_barrier(surface->displayImage, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 0, VK_ACCESS_TRANSFER_WRITE_BIT);
			if (UsesKeyedMutex) {
				for (uint32_t i = 0; i < imageCount; ++i) {
					barriers[barrierCount++] = image_barrier(surface->ring[i].image, VK_IMAGE_LAYOUT_UNDEFINED, ExternalLayout, 0, 0, graphicsFamily, VK_QUEUE_FAMILY_EXTERNAL);
				}
			}
			vkCmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, nullptr, 0, nullptr, barrierCount, barriers);
			VkClearColorValue color { .float32 = { 0.0f, 0.0f, 0.0f, 0.0f } };
			VkImageSubresourceRange range { VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1 };
			vkCmdClearColorImage(commandBuffer, surface->displayImage, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, &color, 1, &range);
			auto toRead = image_barrier(surface->displayImage, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, VK_ACCESS_TRANSFER_WRITE_BIT, VK_ACCESS_SHADER_READ_BIT);
			vkCmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT, 0, 0, nullptr, 0, nullptr, 1, &toRead);
		});
		wait_for_submission(surface, slot);
	}
	catch (...) {
		release_texture(surface);
		filament_engine->flushAndWait();
		destroy(surface);
		throw;
	}

	*outTexture = surface->displayTexture;
	return surface;
}

void importable_surface_backend::export_image_handles(importable_backend_surface* surface, uint32_t index, int64_t* outImageHandle, uint64_t* outImageSizeBytes, interop_bool* outIsDedicatedAllocation, int64_t* outReadyHandle, int64_t* outReleasedHandle) {
	auto const& slot = surface->ring[index];
	exportable_check_vk(platform_or_throw()->export_image_handles(nullptr, slot, outImageHandle, outReadyHandle, outReleasedHandle), "export_image_handles");
	*outImageSizeBytes = slot.memorySize;
	*outIsDedicatedAllocation = slot.dedicatedAllocation ? interop_bool_true : interop_bool_false;
}

void importable_surface_backend::close_handle(int32_t handleType, int64_t handle) {
	if (handleType != SupportedHandleType) return;
	tffr_vulkan_platform::close_exported_handle(EquivalentExportHandleType, handle);
}

void importable_surface_backend::submit_latch(importable_backend_surface* surface, importable_latch_slot const* slots, uint32_t slotCount) {
	auto platform = platform_or_throw();
	auto const graphicsFamily = platform->getGraphicsQueueFamilyIndex();
	submit_sync sync {};
	int32_t copyIndex = -1;
	for (uint32_t i = 0; i < slotCount; ++i) {
		auto const& ringSlot = surface->ring[slots[i].index];
		if (slots[i].isCopySource) copyIndex = static_cast<int32_t>(slots[i].index);
		if (UsesKeyedMutex) {
			sync.add_keyed_mutex(ringSlot.memory, ProducerKeyedMutexReleaseKey, ProducerKeyedMutexAcquireKey);
		}
		else {
			sync.waits[sync.waitCount++] = ringSlot.readySemaphore;
			sync.signals[sync.signalCount++] = ringSlot.releasedSemaphore;
		}
	}

	record_and_submit(surface, sync, [&](VkCommandBuffer commandBuffer) {
		if (copyIndex < 0) {
			VkMemoryBarrier barrier { .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER };
			vkCmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 1, &barrier, 0, nullptr, 0, nullptr);
			return;
		}
		auto const source = surface->ring[copyIndex].image;
		VkImageMemoryBarrier before[2] = {
			image_barrier(source, ExternalLayout, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, 0, VK_ACCESS_TRANSFER_READ_BIT, VK_QUEUE_FAMILY_EXTERNAL, graphicsFamily),
			image_barrier(surface->displayImage, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 0, VK_ACCESS_TRANSFER_WRITE_BIT)
		};
		vkCmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT | VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, nullptr, 0, nullptr, 2, before);
		auto const w = static_cast<int32_t>(surface->width);
		auto const h = static_cast<int32_t>(surface->height);
		VkImageBlit region {
			.srcSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 },
			.srcOffsets = { { 0, 0, 0 }, { w, h, 1 } },
			.dstSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 },
			.dstOffsets = { { 0, surface->imagesStoreRowsTopToBottom ? h : 0, 0 }, { w, surface->imagesStoreRowsTopToBottom ? 0 : h, 1 } }
		};
		vkCmdBlitImage(commandBuffer, source, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, surface->displayImage, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &region, VK_FILTER_NEAREST);
		VkImageMemoryBarrier after[2] = {
			image_barrier(surface->displayImage, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL, VK_ACCESS_TRANSFER_WRITE_BIT, VK_ACCESS_SHADER_READ_BIT),
			image_barrier(source, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, ExternalLayout, VK_ACCESS_TRANSFER_READ_BIT, 0, graphicsFamily, VK_QUEUE_FAMILY_EXTERNAL)
		};
		vkCmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT | VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, 0, 0, nullptr, 0, nullptr, 2, after);
	});
}

void importable_surface_backend::release_texture(importable_backend_surface* surface) {
	if (surface->displayTexture != nullptr) filament_engine->destroy(surface->displayTexture);
	surface->displayTexture = nullptr;
}

void importable_surface_backend::destroy(importable_backend_surface* surface) {
	auto platform = platform_or_throw();
	auto device = platform->getDevice();
	wait_for_all_submissions(surface, device);
	for (auto fence : surface->fences) {
		if (fence != VK_NULL_HANDLE) vkDestroyFence(device, fence, nullptr);
	}
	if (surface->commandPool != VK_NULL_HANDLE) vkDestroyCommandPool(device, surface->commandPool, nullptr);
	for (uint32_t i = 0; i < surface->imageCount; ++i) platform->destroy_shareable_image(surface->ring[i]);
	if (!surface->displayImageOwnedByFilament) {
		if (surface->displayImage != VK_NULL_HANDLE) vkDestroyImage(device, surface->displayImage, nullptr);
		if (surface->displayMemory != VK_NULL_HANDLE) vkFreeMemory(device, surface->displayMemory, nullptr);
	}
	if (surface->debugStagingBuffer != VK_NULL_HANDLE) vkDestroyBuffer(device, surface->debugStagingBuffer, nullptr);
	if (surface->debugStagingMemory != VK_NULL_HANDLE) vkFreeMemory(device, surface->debugStagingMemory, nullptr);
	delete surface;
}

void importable_surface_backend::debug_produce(importable_backend_surface* surface, uint32_t index, bool mustWaitForRelease, uint64_t timelineWaitValue, uint64_t timelineSignalValue, float const* firstHalfColor, float const* secondHalfColor) {
	auto platform = platform_or_throw();
	ensure_debug_staging_buffer(surface);
	auto const swapRedBlue = RingFormat == VK_FORMAT_B8G8R8A8_UNORM;
	auto pixels = static_cast<uint8_t*>(surface->debugStagingMapped);
	for (uint32_t row = 0; row < surface->height; ++row) {
		auto const color = row < surface->height / 2U ? firstHalfColor : secondHalfColor;
		uint8_t const texel[4] {
			to_unorm8(swapRedBlue ? color[2] : color[0]),
			to_unorm8(color[1]),
			to_unorm8(swapRedBlue ? color[0] : color[2]),
			to_unorm8(color[3])
		};
		for (uint32_t x = 0; x < surface->width; ++x) std::memcpy(pixels + (static_cast<size_t>(row) * surface->width + x) * 4U, texel, 4U);
	}

	auto& ringSlot = surface->ring[index];
	submit_sync sync {};
	if (UsesKeyedMutex) {
		sync.add_keyed_mutex(ringSlot.memory, ProducerKeyedMutexAcquireKey, ProducerKeyedMutexReleaseKey);
	}
	else {
		if (mustWaitForRelease) sync.waits[sync.waitCount++] = ringSlot.releasedSemaphore;
		sync.signals[sync.signalCount++] = ringSlot.readySemaphore;
	}
	auto const graphicsFamily = platform->getGraphicsQueueFamilyIndex();
	auto const slot = record_and_submit(surface, sync, [&](VkCommandBuffer commandBuffer) {
		auto toDst = image_barrier(ringSlot.image, VK_IMAGE_LAYOUT_UNDEFINED, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 0, VK_ACCESS_TRANSFER_WRITE_BIT, VK_QUEUE_FAMILY_EXTERNAL, graphicsFamily);
		vkCmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, nullptr, 0, nullptr, 1, &toDst);
		VkBufferImageCopy region {
			.bufferOffset = 0,
			.bufferRowLength = 0,
			.bufferImageHeight = 0,
			.imageSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 },
			.imageOffset = { 0, 0, 0 },
			.imageExtent = { surface->width, surface->height, 1 }
		};
		vkCmdCopyBufferToImage(commandBuffer, surface->debugStagingBuffer, ringSlot.image, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &region);
		auto toExternal = image_barrier(ringSlot.image, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, ExternalLayout, VK_ACCESS_TRANSFER_WRITE_BIT, 0, graphicsFamily, VK_QUEUE_FAMILY_EXTERNAL);
		vkCmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, 0, 0, nullptr, 0, nullptr, 1, &toExternal);
	});
	wait_for_submission(surface, slot);
}

#endif
