#include "pch.h"
#include "assets/native_impl_backdrop_generator.h"
#include "native_impl_init.h"

#include <cmath>
#include <cstdlib>
#include <cstring>
#include <exception>
#include <memory>
#include <sstream>
#include <string>
#include <thread>
#include <vector>

#include "ibl/Cubemap.h"
#include "ibl/CubemapIBL.h"
#include "ibl/CubemapSH.h"
#include "ibl/CubemapUtils.h"
#include "ibl/Image.h"
#include "ibl/utilities.h"
#include "image/ColorTransform.h"
#include "image/Ktx1Bundle.h"
#include "image/LinearImage.h"
#include "math/scalar.h"
#include "utils/JobSystem.h"
#include "utils/algorithm.h"
#include "tinyexr/tinyexr.h"

using namespace filament::math;
using namespace filament::ibl;
using namespace image;

static constexpr size_t IblMinLodSize = 16;
static constexpr size_t IblBaseNumSamples = 1024;
static constexpr size_t ShNumBands = 3;

struct generated_backdrop_ktx {
	std::vector<uint8_t> skybox;
	std::vector<uint8_t> ibl;
};

static float lod_to_perceptual_roughness(float lod) noexcept {
	const float a = 2.0f;
	const float b = -1.0f;
	return (lod != 0)
		? saturate((std::sqrt(a * a + 4.0f * b * lod) - a) / (2.0f * b))
		: 0.0f;
}

static void export_ktx_faces(Ktx1Bundle& container, uint32_t mipLevel, const Cubemap& cm) {
	static constexpr Cubemap::Face KtxFaceOrder[6] = { Cubemap::Face::PX, Cubemap::Face::NX, Cubemap::Face::PY, Cubemap::Face::NY, Cubemap::Face::PZ, Cubemap::Face::NZ };
	const auto dim = static_cast<uint32_t>(cm.getDimensions());
	for (uint32_t j = 0; j < 6; j++) {
		const Image& faceImage = cm.getImageForFace(KtxFaceOrder[j]);
		LinearImage linearImage{ dim, dim, 3 };
		for (uint32_t row = 0; row < dim; ++row) {
			memcpy(linearImage.getPixelRef(0, row), faceImage.getPixelRef(0, row), dim * sizeof(float3));
		}
		auto packed = fromLinearToRGB_10_11_11_REV(linearImage);
		container.setBlob(KtxBlobIndex{ mipLevel, 0, j }, packed.get(), dim * dim * 4);
	}
}

static void set_r11g11b10_cubemap_bundle_info(Ktx1Bundle& container, uint32_t dim) {
	container.info() = {
		.endianness = Ktx1Bundle::ENDIAN_DEFAULT,
		.glType = Ktx1Bundle::R11F_G11F_B10F,
		.glTypeSize = 1,
		.glFormat = Ktx1Bundle::RGB,
		.glInternalFormat = Ktx1Bundle::R11F_G11F_B10F,
		.glBaseInternalFormat = Ktx1Bundle::R11F_G11F_B10F,
		.pixelWidth = dim,
		.pixelHeight = dim,
		.pixelDepth = 0,
	};
}

static std::vector<uint8_t> serialize_bundle(Ktx1Bundle& container) {
	std::vector<uint8_t> result(container.getSerializedLength());
	container.serialize(result.data(), static_cast<uint32_t>(result.size()));
	return result;
}

static void generate_backdrop_ktx_on_adopted_thread(utils::JobSystem& js, const float* texels, size_t width, size_t height, size_t floatsPerTexel, size_t outputSize, generated_backdrop_ktx& result) {
	std::vector<Image> images;
	std::vector<Cubemap> levels;

	{
		Image inputImage{ width, height };
		for (size_t y = 0; y < height; ++y) {
			auto* dst = static_cast<float*>(inputImage.getPixelRef(0, y));
			const float* src = texels + y * width * floatsPerTexel;
			if (floatsPerTexel == 3) {
				memcpy(dst, src, width * sizeof(float3));
				continue;
			}
			for (size_t x = 0; x < width; ++x) {
				dst[x * 3 + 0] = src[x * floatsPerTexel + 0];
				dst[x * 3 + 1] = src[x * floatsPerTexel + 1];
				dst[x * 3 + 2] = src[x * floatsPerTexel + 2];
			}
		}

		Image temp;
		Cubemap cml = CubemapUtils::create(temp, outputSize);
		if ((isPOT(width) && (width * 3 == height * 4)) || (isPOT(height) && (height * 3 == width * 4))) {
			CubemapUtils::crossToCubemap(js, cml, inputImage);
		}
		else {
			CubemapUtils::equirectangularToCubemap(js, cml, inputImage);
		}
		images.push_back(std::move(temp));
		levels.push_back(std::move(cml));
	}

	{
		Image temp;
		Cubemap cml = CubemapUtils::create(temp, levels[0].getDimensions());
		CubemapUtils::mirrorCubemap(js, cml, levels[0]);
		std::swap(levels[0], cml);
		std::swap(images[0], temp);
	}
	levels[0].makeSeamless();

	{
		Image temp;
		size_t dim = levels[0].getDimensions();
		size_t mipLevel = 0;
		while (dim > 1) {
			dim >>= 1u;
			Cubemap dst = CubemapUtils::create(temp, dim);
			const Cubemap& src = levels[mipLevel++];
			CubemapUtils::downsampleCubemapLevelBoxFilter(js, dst, src);
			dst.makeSeamless();
			images.push_back(std::move(temp));
			levels.push_back(std::move(dst));
		}
	}

	auto sh = CubemapSH::computeSH(js, levels[0], ShNumBands, true);
	CubemapSH::windowSH(sh, ShNumBands, 0.0f);
	CubemapSH::preprocessSHForShader(sh);

	{
		const size_t baseExp = utils::ctz(outputSize);
		size_t minLod = utils::ctz(IblMinLodSize);
		if (minLod >= baseExp) minLod = 0;
		const size_t numLevels = (baseExp + 1) - minLod;
		size_t numSamples = IblBaseNumSamples;

		Ktx1Bundle container{ static_cast<uint32_t>(numLevels), 1, true };
		set_r11g11b10_cubemap_bundle_info(container, 1U << baseExp);
		for (ptrdiff_t i = static_cast<ptrdiff_t>(baseExp); i >= static_cast<ptrdiff_t>((baseExp + 1) - numLevels); --i) {
			const size_t dim = 1U << i;
			const size_t level = baseExp - i;
			if (level >= 2) numSamples *= 2;

			const float lod = saturate(level / (numLevels - 1.0f));
			const float perceptualRoughness = lod_to_perceptual_roughness(lod);
			const float roughness = perceptualRoughness * perceptualRoughness;

			Image image;
			Cubemap dst = CubemapUtils::create(image, dim);
			CubemapIBL::roughnessFilter(js, dst, levels, roughness, numSamples, float3{ 1, 1, 1 }, true);
			dst.makeSeamless();
			export_ktx_faces(container, static_cast<uint32_t>(level), dst);
		}

		std::ostringstream shText;
		for (ptrdiff_t l = 0; l < static_cast<ptrdiff_t>(ShNumBands); l++) {
			for (ptrdiff_t m = -l; m <= l; m++) {
				auto v = sh[CubemapSH::getShIndex(m, static_cast<size_t>(l))];
				shText << v.r << " " << v.g << " " << v.b << "\n";
			}
		}
		container.setMetadata("sh", shText.str().c_str());
		result.ibl = serialize_bundle(container);
	}

	{
		Ktx1Bundle container{ 1, 1, true };
		set_r11g11b10_cubemap_bundle_info(container, static_cast<uint32_t>(levels[0].getDimensions()));
		export_ktx_faces(container, 0, levels[0]);
		result.skybox = serialize_bundle(container);
	}
}

void native_impl_backdrop_generator::decode_exr(const uint8_t* data, int32_t dataLength, float** outRgbaTexels, int32_t* outWidth, int32_t* outHeight) {
	ThrowIfNull(data, "Data pointer was null.");
	ThrowIfNotPositive(dataLength, "Data length was non-positive.");
	ThrowIfNull(outRgbaTexels, "Out texels pointer was null.");
	ThrowIfNull(outWidth, "Out width pointer was null.");
	ThrowIfNull(outHeight, "Out height pointer was null.");

	float* rgba = nullptr;
	int width = 0;
	int height = 0;
	const char* error = nullptr;
	auto loadResult = LoadEXRFromMemory(&rgba, &width, &height, data, static_cast<size_t>(dataLength), &error);
	if (loadResult != TINYEXR_SUCCESS) {
		std::string errorStr{ error != nullptr ? error : "Unknown error." };
		if (error != nullptr) FreeEXRErrorMessage(error);
		if (rgba != nullptr) free(rgba);
		Throw("Could not decode OpenEXR data:", errorStr.c_str());
	}

	*outRgbaTexels = rgba;
	*outWidth = width;
	*outHeight = height;
}
StartExportedFunc(decode_exr, const uint8_t* data, int32_t dataLength, float** outRgbaTexels, int32_t* outWidth, int32_t* outHeight) {
	native_impl_backdrop_generator::decode_exr(data, dataLength, outRgbaTexels, outWidth, outHeight);
	EndExportedFunc
}

void native_impl_backdrop_generator::free_decoded_exr(float* rgbaTexels) {
	ThrowIfNull(rgbaTexels, "Texels pointer was null.");
	free(rgbaTexels);
}
StartExportedFunc(free_decoded_exr, float* rgbaTexels) {
	native_impl_backdrop_generator::free_decoded_exr(rgbaTexels);
	EndExportedFunc
}

void native_impl_backdrop_generator::generate_backdrop_ktx(const float* texels, int32_t width, int32_t height, int32_t floatsPerTexel, int32_t outputSize, uint8_t** outSkyboxKtx, int32_t* outSkyboxKtxLength, uint8_t** outIblKtx, int32_t* outIblKtxLength) {
	ThrowIfNull(texels, "Texels pointer was null.");
	ThrowIfNotPositive(width, "Width was non-positive.");
	ThrowIfNotPositive(height, "Height was non-positive.");
	ThrowIf(floatsPerTexel < 3, "Floats per texel must be at least 3.");
	ThrowIfNotPositive(outputSize, "Output size was non-positive.");
	ThrowIf(!isPOT(static_cast<size_t>(outputSize)), "Output size must be a power of two.");
	ThrowIfNull(outSkyboxKtx, "Out skybox pointer was null.");
	ThrowIfNull(outSkyboxKtxLength, "Out skybox length pointer was null.");
	ThrowIfNull(outIblKtx, "Out IBL pointer was null.");
	ThrowIfNull(outIblKtxLength, "Out IBL length pointer was null.");

	const auto w = static_cast<size_t>(width);
	const auto h = static_cast<size_t>(height);
	const bool isCross = (isPOT(w) && (w * 3 == h * 4)) || (isPOT(h) && (h * 3 == w * 4));
	ThrowIf(!isCross && w != 2 * h, "Unsupported image shape; must be a 2:1 equirectangular image or a 4:3/3:4 cross cubemap whose longer side is a power of two.");

	generated_backdrop_ktx result{};
	std::string failureMessage{};
	bool failed = false;
	const auto runGeneration = [&] {
		try {
#if defined(TFFR_WEB)
			generate_backdrop_ktx_on_adopted_thread(filament_engine->getJobSystem(), texels, w, h, static_cast<size_t>(floatsPerTexel), static_cast<size_t>(outputSize), result);
#else
			utils::JobSystem js{};
			js.adopt();
			generate_backdrop_ktx_on_adopted_thread(js, texels, w, h, static_cast<size_t>(floatsPerTexel), static_cast<size_t>(outputSize), result);
			js.emancipate();
#endif
		}
		catch (std::exception& e) {
			failureMessage = e.what();
			failed = true;
		}
		catch (...) {
			failureMessage = "Unknown exception occurred.";
			failed = true;
		}
	};
#if defined(TFFR_WEB)
	runGeneration();
#else
	std::thread generationThread{ runGeneration };
	generationThread.join();
#endif
	ThrowIf(failed, "Backdrop generation failed:", failureMessage.c_str());

	auto* skybox = static_cast<uint8_t*>(malloc(result.skybox.size()));
	ThrowIfNull(skybox, "Could not allocate skybox KTX buffer.");
	auto* ibl = static_cast<uint8_t*>(malloc(result.ibl.size()));
	if (ibl == nullptr) {
		free(skybox);
		Throw("Could not allocate IBL KTX buffer.");
	}
	memcpy(skybox, result.skybox.data(), result.skybox.size());
	memcpy(ibl, result.ibl.data(), result.ibl.size());

	*outSkyboxKtx = skybox;
	*outSkyboxKtxLength = static_cast<int32_t>(result.skybox.size());
	*outIblKtx = ibl;
	*outIblKtxLength = static_cast<int32_t>(result.ibl.size());
}
StartExportedFunc(generate_backdrop_ktx, const float* texels, int32_t width, int32_t height, int32_t floatsPerTexel, int32_t outputSize, uint8_t** outSkyboxKtx, int32_t* outSkyboxKtxLength, uint8_t** outIblKtx, int32_t* outIblKtxLength) {
	native_impl_backdrop_generator::generate_backdrop_ktx(texels, width, height, floatsPerTexel, outputSize, outSkyboxKtx, outSkyboxKtxLength, outIblKtx, outIblKtxLength);
	EndExportedFunc
}

void native_impl_backdrop_generator::free_generated_backdrop_ktx(uint8_t* ktxData) {
	ThrowIfNull(ktxData, "KTX data pointer was null.");
	free(ktxData);
}
StartExportedFunc(free_generated_backdrop_ktx, uint8_t* ktxData) {
	native_impl_backdrop_generator::free_generated_backdrop_ktx(ktxData);
	EndExportedFunc
}
