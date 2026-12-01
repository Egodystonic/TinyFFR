#pragma once

#include "utils_and_constants.h"

class native_impl_backdrop_generator {
public:
	static void decode_exr(const uint8_t* data, int32_t dataLength, float** outRgbaTexels, int32_t* outWidth, int32_t* outHeight);
	static void free_decoded_exr(float* rgbaTexels);
	static void generate_backdrop_ktx(const float* texels, int32_t width, int32_t height, int32_t floatsPerTexel, int32_t outputSize, uint8_t** outSkyboxKtx, int32_t* outSkyboxKtxLength, uint8_t** outIblKtx, int32_t* outIblKtxLength);
	static void free_generated_backdrop_ktx(uint8_t* ktxData);
};
