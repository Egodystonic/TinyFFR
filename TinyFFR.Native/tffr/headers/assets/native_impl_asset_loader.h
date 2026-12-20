#pragma once

#include "native_impl_init.h"
#include "utils_and_constants.h"
#include "native_impl_render_assets.h"
#include "assimp/cimport.h"
#include "assimp/scene.h"
#include "assimp/postprocess.h"
#include "stb/stb_truetype.h"

typedef const aiScene* MemoryLoadedAssetHandle;
typedef unsigned char* MemoryLoadedTextureRgba32DataPtr;
typedef stbtt_fontinfo* FontHandle;

class native_impl_asset_loader {
public:
	enum AssetMaterialAlphaFormat : int32_t
	{
		None = 0,
		Masked = 1,
		Blended = 2
	};
	enum AssetMaterialParamDataFormat : int32_t
	{
		NotIncluded = 0,
		Numerical = 1,
		TextureMap = 2
	};
	enum class ShininessMapInterpretation : int32_t
	{
		Auto = 0,
		Glossiness = 1,
		Roughness = 2
	};
	PushSafeStructPacking
	struct AssetMaterialParam
	{
		AssetMaterialParamDataFormat Format;
		int32_t TextureMapIndex;
		float_t NumericalValueR;
		float_t NumericalValueG;
		float_t NumericalValueB;
		float_t NumericalValueA;
	};
	PopSafeStructPacking
	static_assert(sizeof(AssetMaterialParam) == 24);
	PushSafeStructPacking
	struct AssetMaterialParamGroup
	{
		AssetMaterialParam* ColorParamsPtr;
		AssetMaterialParam* NormalParamsPtr;
		AssetMaterialParam* AmbientOcclusionParamsPtr;
		AssetMaterialParam* RoughnessParamsPtr;
		AssetMaterialParam* GlossinessParamsPtr;
		AssetMaterialParam* MetallicParamsPtr;
		AssetMaterialParam* IoRParamsPtr;
		AssetMaterialParam* AbsorptionParamsPtr;
		AssetMaterialParam* TransmissionParamsPtr;
		AssetMaterialParam* EmissiveColorParamsPtr;
		AssetMaterialParam* EmissiveIntensityParamsPtr;
		AssetMaterialParam* AnisotropyAngleParamsPtr;
		AssetMaterialParam* AnisotropyStrengthParamsPtr;
		AssetMaterialParam* ClearCoatStrengthParamsPtr;
		AssetMaterialParam* ClearCoatRoughnessParamsPtr;
		AssetMaterialParam* OpacityParamsPtr;
	};
	PopSafeStructPacking
	static_assert(sizeof(AssetMaterialParamGroup) == 16 * sizeof(void*));
	PushSafeStructPacking
	struct NodeHandle
	{
		aiNode* Node;
		aiBone* BoneIfExists;
		int32_t BoneIndex;
		int32_t _;
	};
	PopSafeStructPacking
	static_assert(sizeof(NodeHandle) == 2 * sizeof(void*) + 8);
	
	static void load_asset_stream_in_to_memory(const char* data, int32_t dataLengthBytes, const char* fileTypeHint, int32_t fileTypeHintLengthBytes, interop_bool fixCommonExporterErrors, interop_bool optimize, MemoryLoadedAssetHandle* outAssetHandle);
	static void load_asset_file_in_to_memory(const char* filePath, interop_bool fixCommonExporterErrors, interop_bool optimize, MemoryLoadedAssetHandle* outAssetHandle);
	static void get_loaded_asset_mesh_count(MemoryLoadedAssetHandle assetHandle, int32_t* outMeshCount);
	static void get_loaded_asset_material_count(MemoryLoadedAssetHandle assetHandle, int32_t* outMaterialCount);
	static void get_loaded_asset_texture_count(MemoryLoadedAssetHandle assetHandle, int32_t* outTextureCount);
	static void get_loaded_asset_mesh_material_index(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, int32_t* outMaterialIndex);
	static void get_loaded_asset_mesh_vertex_count(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, int32_t* outVertexCount);
	static void get_loaded_asset_mesh_triangle_count(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, int32_t* outTriangleCount);
	static void get_loaded_asset_mesh_skeletal_bone_count(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, int32_t* outBoneCount);
	static void copy_loaded_asset_mesh_vertices(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, int32_t bufferSizeVertices, native_impl_render_assets::MeshVertex* buffer);
	static void copy_loaded_asset_mesh_skeletal_vertices(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, int32_t bufferSizeVertices, native_impl_render_assets::MeshVertexSkeletal* buffer);
	static void copy_loaded_asset_mesh_triangles(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, interop_bool correctFlippedOrientation, interop_bool prebakeTransforms, int32_t bufferSizeTriangles, int32_t* buffer);
	static void get_loaded_asset_texture_size(MemoryLoadedAssetHandle assetHandle, int32_t textureIndex, const char* assetRootDirPath, int32_t* outWidth, int32_t* outHeight);
	static void get_loaded_asset_texture_data(MemoryLoadedAssetHandle assetHandle, int32_t textureIndex, const char* assetRootDirPath, MemoryLoadedTextureRgba32DataPtr buffer, int32_t bufferLengthBytes, int32_t* outWidth, int32_t* outHeight);
	static void get_loaded_asset_texture_path_len(MemoryLoadedAssetHandle assetHandle, int32_t materialIndex, int32_t textureIndex, const char* assetRootDirPath, int32_t* outPathLength);
	static void get_loaded_asset_texture_path(MemoryLoadedAssetHandle assetHandle, int32_t materialIndex, int32_t textureIndex, const char* assetRootDirPath, char* strBuffer, int32_t bufferLengthBytes);
	static void get_loaded_asset_material_data(MemoryLoadedAssetHandle assetHandle, int32_t materialIndex, ShininessMapInterpretation shininessMapInterpretation, AssetMaterialParamGroup* paramGroupPtr, AssetMaterialAlphaFormat* outAlphaFormat, float_t* outRefractionThickness);
	static void unload_asset_file_from_memory(MemoryLoadedAssetHandle assetHandle);
	
	static void get_loaded_asset_mesh_skeletal_node_count(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, int32_t* outNodeCount);
	static void generate_loaded_asset_mesh_skeletal_node_flat_buffer(MemoryLoadedAssetHandle assetHandle, int32_t meshIndex, NodeHandle* nodeHandleBuffer, int32_t handleBufferCount);
	static void get_loaded_asset_mesh_skeletal_node(NodeHandle* nodeHandleBuffer, int32_t handleBufferCount, int32_t nodeIndex, mat4f* outInverseBindPose, mat4f* outDefaultTransform, int32_t* outParentNodeIndex, int32_t* outBoneIndex, int32_t* outNodeNameLengthBytes);
	static void get_loaded_asset_mesh_skeletal_animation_count(MemoryLoadedAssetHandle assetHandle, int32_t* outAnimationCount);
	static void get_loaded_asset_mesh_skeletal_animation_metadata(MemoryLoadedAssetHandle assetHandle, int32_t animIndex, float_t ticksPerSecOverride, int32_t* outNameLengthBytes, float_t* outDurationSeconds, int32_t* outChannelCount);
	static void copy_loaded_asset_mesh_skeletal_animation_name(MemoryLoadedAssetHandle assetHandle, int32_t animIndex, char* nameBuffer, int32_t bufferLengthBytes);
	static void copy_loaded_asset_mesh_skeletal_node_name(NodeHandle nodeHandle, char* nameBuffer, int32_t bufferLengthBytes);
	static void get_loaded_asset_mesh_skeletal_animation_channel_metadata(MemoryLoadedAssetHandle assetHandle, int32_t animIndex, int32_t channelIndex, NodeHandle* nodeHandleBuffer, int32_t handleBufferCount, int32_t* outNodeIndex, int32_t* outScalingKeyframeCount, int32_t* outRotationKeyframeCount, int32_t* outTranslationKeyframeCount);
	static void copy_loaded_asset_mesh_skeletal_animation_channel_data(MemoryLoadedAssetHandle assetHandle, int32_t animIndex, int32_t channelIndex, float_t ticksPerSecOverride, float3* scalingVectorBuffer, float_t* scalingTimeBuffer, int32_t scalingBufferCount, quatf* rotationQuaternionBuffer, float_t* rotationTimeBuffer, int32_t rotationBufferCount, float3* translationVectorBuffer, float_t* translationTimeBuffer, int32_t translationBufferCount);

	static void get_texture_file_data(const char* filePath, int32_t* outWidth, int32_t* outHeight, int32_t* outChannelCount);
	static void load_texture_file_in_to_memory(const char* filePath, interop_bool includeWAlphaChannel, int32_t* outWidth, int32_t* outHeight, MemoryLoadedTextureRgba32DataPtr* outTextureData);
	static void get_texture_file_stream_data(const uint8_t* data, int32_t dataLengthBytes, int32_t* outWidth, int32_t* outHeight, int32_t* outChannelCount);
	static void load_texture_file_stream_in_to_memory(const uint8_t* data, int32_t dataLengthBytes, interop_bool includeWAlphaChannel, int32_t* outWidth, int32_t* outHeight, MemoryLoadedTextureRgba32DataPtr* outTextureData);
	static void unload_texture_file_from_memory(MemoryLoadedTextureRgba32DataPtr textureData);
	static void write_texels_to_disk(const char* filePath, int32_t width, int32_t height, int32_t bytesPerPixel, const void* data);

	static void load_skybox_file_in_to_memory(uint8_t* textureData, int32_t textureDataLength, TextureHandle* outTextureHandle);
	static void unload_skybox_file_from_memory(TextureHandle textureHandle);
	static void load_ibl_file_in_to_memory(uint8_t* textureData, int32_t textureDataLength, TextureHandle* outTextureHandle);
	static void unload_ibl_file_from_memory(TextureHandle textureHandle);
	
	static void font_load(const uint8_t* fontData, int32_t fontDataLength, int32_t fontIndex, FontHandle* outFontHandle);
	static void font_get_vertical_metrics(FontHandle font, float pixelHeight, float* outScalingConstant, int32_t* outAscent, int32_t* outDescent, int32_t* outLineGap);
	static void font_get_codepoint_glyph_index(FontHandle font, int32_t codepoint, int32_t* outGlyphIndex);
	static void font_get_glyph_advance(FontHandle font, int32_t glyphIndex, int32_t* outAdvanceWidth);
	static void font_get_glyph_pair_kern_advance(FontHandle font, int32_t glyphIndex1, int32_t glyphIndex2, int32_t* outKernAdvance);
	static void font_get_kerning_data_present(FontHandle font, interop_bool* outResult);
	static void font_get_sdf_buffer_dimensions(FontHandle font, int32_t glyphIndex, float scalingConstant, int32_t padding, int32_t* outWidth, int32_t* outHeight);
	static void font_generate_sdf_buffer(FontHandle font, int32_t glyphIndex, float scalingConstant, int32_t padding, uint8_t onedgeValue, float pixelDistScale, int32_t* outWidth, int32_t* outHeight, int32_t* outXOff, int32_t* outYOff, uint8_t** outPotentialBufferPtr);
	static void font_free_sdf_buffer(uint8_t* bufferPtr);
	static void font_dispose(FontHandle font);
};