#include "pch.h"
#include "scene/native_impl_vulkan_platform.h"

#if defined(TFFR_LINUX) || defined(TFFR_WIN)
#include "native_impl_init.h"
#include "filament/Engine.h"
#include <cstring>
#include <vector>

using namespace bluevk;

namespace {
	int device_type_rank(VkPhysicalDeviceType deviceType) {
		switch (deviceType) {
			case VK_PHYSICAL_DEVICE_TYPE_OTHER: return 0;
			case VK_PHYSICAL_DEVICE_TYPE_VIRTUAL_GPU: return 1;
			case VK_PHYSICAL_DEVICE_TYPE_CPU: return 2;
			case VK_PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU: return 3;
			case VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU: return 4;
			default: return -1;
		}
	}

	bool has_graphics_queue(VkPhysicalDevice physicalDevice) {
		uint32_t count = 0;
		vkGetPhysicalDeviceQueueFamilyProperties(physicalDevice, &count, nullptr);
		std::vector<VkQueueFamilyProperties> families(count);
		vkGetPhysicalDeviceQueueFamilyProperties(physicalDevice, &count, families.data());
		for (auto const& family : families) {
			if (family.queueCount != 0 && (family.queueFlags & VK_QUEUE_GRAPHICS_BIT) != 0) return true;
		}
		return false;
	}

	bool is_translation_layer_driver(VkPhysicalDevice physicalDevice, uint32_t apiVersion) {
		if (vkGetPhysicalDeviceProperties2 == nullptr) return false;
		auto const hasDriverProperties = VK_API_VERSION_MAJOR(apiVersion) > 1 || VK_API_VERSION_MINOR(apiVersion) >= 2 || exportable_device_supports_extension(physicalDevice, VK_KHR_DRIVER_PROPERTIES_EXTENSION_NAME);
		if (!hasDriverProperties) return false;
		VkPhysicalDeviceDriverProperties driverProperties { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DRIVER_PROPERTIES };
		VkPhysicalDeviceProperties2 properties { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2, .pNext = &driverProperties };
		vkGetPhysicalDeviceProperties2(physicalDevice, &properties);
		return driverProperties.driverID == VK_DRIVER_ID_MESA_DOZEN;
	}

	int8_t select_preferred_gpu_index(VkInstance instance) {
		if (instance == VK_NULL_HANDLE) return -1;
		uint32_t count = 0;
		if (vkEnumeratePhysicalDevices(instance, &count, nullptr) != VK_SUCCESS || count == 0) return -1;
		std::vector<VkPhysicalDevice> physicalDevices(count);
		if (vkEnumeratePhysicalDevices(instance, &count, physicalDevices.data()) != VK_SUCCESS) return -1;

		int8_t bestIndex = -1;
		auto bestTypeRank = -1;
		auto bestIsTranslationLayer = false;
		auto anyCandidateIsTranslationLayer = false;
		for (uint32_t i = 0; i < count && i <= static_cast<uint32_t>(INT8_MAX); ++i) {
			auto const physicalDevice = physicalDevices[i];
			VkPhysicalDeviceProperties properties;
			vkGetPhysicalDeviceProperties(physicalDevice, &properties);
			auto const major = VK_API_VERSION_MAJOR(properties.apiVersion);
			auto const minor = VK_API_VERSION_MINOR(properties.apiVersion);
			if (major < 1 || (major == 1 && minor < 1)) continue;
			if (!has_graphics_queue(physicalDevice)) continue;
			if (!exportable_device_supports_extension(physicalDevice, VK_KHR_SWAPCHAIN_EXTENSION_NAME)) continue;

			auto const typeRank = device_type_rank(properties.deviceType);
			auto const isTranslationLayer = is_translation_layer_driver(physicalDevice, properties.apiVersion);
			anyCandidateIsTranslationLayer |= isTranslationLayer;
			auto const isBetter = bestIndex < 0
				|| typeRank > bestTypeRank
				|| (typeRank == bestTypeRank && bestIsTranslationLayer && !isTranslationLayer);
			if (!isBetter) continue;
			bestIndex = static_cast<int8_t>(i);
			bestTypeRank = typeRank;
			bestIsTranslationLayer = isTranslationLayer;
		}
		return anyCandidateIsTranslationLayer ? bestIndex : static_cast<int8_t>(-1);
	}
}

void exportable_check_vk(VkResult result, const char* operation) {
	if (result == VK_SUCCESS) return;
	char resultStr[16];
	interop_utils::int_str(resultStr, sizeof(resultStr), static_cast<int>(result));
	Throw(operation, " failed with VkResult ", resultStr, ".");
}

bool exportable_device_supports_extension(VkPhysicalDevice physicalDevice, const char* extensionName) {
	uint32_t count = 0;
	if (vkEnumerateDeviceExtensionProperties(physicalDevice, nullptr, &count, nullptr) != VK_SUCCESS) return false;
	std::vector<VkExtensionProperties> properties(count);
	if (vkEnumerateDeviceExtensionProperties(physicalDevice, nullptr, &count, properties.data()) != VK_SUCCESS) return false;
	for (auto const& p : properties) {
		if (std::strcmp(p.extensionName, extensionName) == 0) return true;
	}
	return false;
}

tffr_vulkan_platform* tffr_vulkan_platform::instance = nullptr;

filament::backend::VulkanPlatform::Customization tffr_vulkan_platform::getCustomization() const noexcept {
	auto result = tffr_vulkan_platform_base::getCustomization();
	if (result.gpu.index >= 0 || !result.gpu.deviceName.empty()) return result;
	if (!preferredGpuIndexResolved) {
		preferredGpuIndex = select_preferred_gpu_index(getInstance());
		preferredGpuIndexResolved = true;
	}
	result.gpu.index = preferredGpuIndex;
	return result;
}

void tffr_vulkan_platform::evaluate_export_support() {
	supportedHandleTypeMask = 0;
	deviceLuidValid = false;
	auto physicalDevice = getPhysicalDevice();
	if (physicalDevice == VK_NULL_HANDLE || getDevice() == VK_NULL_HANDLE) return;
	if (vkGetPhysicalDeviceImageFormatProperties2 == nullptr || vkGetPhysicalDeviceExternalSemaphoreProperties == nullptr || vkGetPhysicalDeviceProperties2 == nullptr || vkGetImageMemoryRequirements2 == nullptr) return;

	VkPhysicalDeviceIDProperties idProperties { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ID_PROPERTIES };
	VkPhysicalDeviceProperties2 deviceProperties { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2, .pNext = &idProperties };
	vkGetPhysicalDeviceProperties2(physicalDevice, &deviceProperties);
	std::memcpy(deviceUuid, idProperties.deviceUUID, EXPORTABLE_SURFACE_DEVICE_UUID_LENGTH);
	std::memcpy(driverUuid, idProperties.driverUUID, EXPORTABLE_SURFACE_DEVICE_UUID_LENGTH);
	if (idProperties.deviceLUIDValid == VK_TRUE) {
		std::memcpy(deviceLuid, idProperties.deviceLUID, EXPORTABLE_SURFACE_DEVICE_LUID_LENGTH);
		deviceLuidValid = true;
	}

	supportedHandleTypeMask = evaluate_os_supported_handle_types(physicalDevice);
}

bool tffr_vulkan_platform::supports_handle_type(int32_t handleType) const {
	if (handleType <= 0 || handleType >= 32) return false;
	return (supportedHandleTypeMask & (1U << handleType)) != 0;
}

uint32_t tffr_vulkan_platform::find_memory_type(uint32_t typeBits, VkMemoryPropertyFlags flags) {
	VkPhysicalDeviceMemoryProperties memoryProperties;
	vkGetPhysicalDeviceMemoryProperties(getPhysicalDevice(), &memoryProperties);
	for (uint32_t i = 0; i < memoryProperties.memoryTypeCount; ++i) {
		if ((typeBits & (1U << i)) != 0 && (memoryProperties.memoryTypes[i].propertyFlags & flags) == flags) return i;
	}
	Throw("Could not find a suitable memory type for exportable surface image.");
}

void tffr_vulkan_platform::destroy_shareable_image(exportable_image_slot& slot) {
	auto device = getDevice();
	if (slot.image != VK_NULL_HANDLE) vkDestroyImage(device, slot.image, nullptr);
	if (slot.memory != VK_NULL_HANDLE) vkFreeMemory(device, slot.memory, nullptr);
	if (slot.readySemaphore != VK_NULL_HANDLE) vkDestroySemaphore(device, slot.readySemaphore, nullptr);
	if (slot.releasedSemaphore != VK_NULL_HANDLE) vkDestroySemaphore(device, slot.releasedSemaphore, nullptr);
	if (slot.acquireSemaphore != VK_NULL_HANDLE) vkDestroySemaphore(device, slot.acquireSemaphore, nullptr);
	release_shared_image_os_resources(slot);
	slot = {};
}

VkSemaphore tffr_vulkan_platform::create_semaphore(VkExternalSemaphoreHandleTypeFlags exportHandleTypes) {
	VkExportSemaphoreCreateInfo exportInfo {
		.sType = VK_STRUCTURE_TYPE_EXPORT_SEMAPHORE_CREATE_INFO,
		.handleTypes = exportHandleTypes
	};
	VkSemaphoreCreateInfo createInfo {
		.sType = VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO,
		.pNext = exportHandleTypes != 0 ? &exportInfo : nullptr
	};
	VkSemaphore result;
	exportable_check_vk(vkCreateSemaphore(getDevice(), &createInfo, nullptr, &result), "vkCreateSemaphore");
	return result;
}

filament::backend::VulkanPlatform::ExternalImageMetadata tffr_vulkan_platform::extractExternalImageMetadata(ExternalImageHandleRef image) const {
	auto imported = static_cast<tffr_imported_vk_image const*>(image.get());
	ExternalImageMetadata result {};
	if (imported == nullptr) return result;
	result.filamentFormat = filament::backend::TextureFormat::RGBA8;
	result.filamentUsage = filament::backend::TextureUsage::SAMPLEABLE;
	result.width = imported->width;
	result.height = imported->height;
	result.mipLevels = 1;
	result.layers = 1;
	result.samples = VK_SAMPLE_COUNT_1_BIT;
	result.format = imported->format;
	result.externalFormat = 0;
	result.usage = VK_IMAGE_USAGE_SAMPLED_BIT;
	return result;
}

filament::backend::VulkanPlatform::ImageData tffr_vulkan_platform::createVkImageFromExternal(ExternalImageHandleRef image, uint32_t, uint32_t) const {
	auto imported = static_cast<tffr_imported_vk_image const*>(image.get());
	ImageData result {};
	if (imported == nullptr) return result;
	result.internal.image = imported->image;
	result.internal.memory = imported->memory;
	return result;
}

#endif
