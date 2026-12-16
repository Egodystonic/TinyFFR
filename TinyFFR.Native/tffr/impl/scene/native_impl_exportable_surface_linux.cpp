#include "pch.h"
#include "scene/native_impl_exportable_surface_vulkan.h"

#if defined(TFFR_LINUX)
void tffr_vulkan_platform::create_shared_image(exportable_surface_descriptor const* descriptor, exportable_image_slot& slot) {
	create_shareable_image(descriptor->colorFormat, descriptor->liveWidth, descriptor->liveHeight, slot);
}

void const* tffr_vulkan_platform::build_submit_extension_chain(exportable_submission const& submission, exportable_submit_extension_storage& storage) {
	return nullptr;
}

#endif
