#pragma once

#include "interop_utils.h"
#include "interop_result.h"
#include "filament/utils/Panic.h"

#pragma region Alloc/Dealloc

#define AlignedNew(type, alignment) new(_aligned_malloc(sizeof(type), alignment)) type

#define DeleteAndNull(ptr)			\
{									\
	delete (ptr); (ptr) = nullptr;	\
}									\

#define DeleteAndNullArray(ptr)			\
{										\
	delete[] (ptr); (ptr) = nullptr;	\
}										\

#pragma endregion

#pragma region Export and Interop

typedef uint8_t interop_bool;
#define interop_bool_true ((uint8_t) 255)
#define interop_bool_false ((uint8_t) 0)

#define PushSafeStructPacking _Pragma("pack(push, 1)")
#define PopSafeStructPacking _Pragma("pack(pop)")

#define ExportFuncFail(msg)																	\
{																							\
	interop_utils::combine_in_concat_space(func_name, " -> ", msg); \
	interop_utils::copy_concat_space_to_err_buffer(); \
	return interop_result::failure_int_val;															\
}

#define MacroStr(s) #s

#ifdef _DEBUG

#define StartExportedFunc(funcName, ...)							\
	EXPORT_FUNC uint8_t funcName(__VA_ARGS__) {					\
	static const char* func_name = MacroStr(funcName);			\
	try															\

#define EndExportedFunc									\
		return interop_result::success_int_val;			\
	}													\
	catch (utils::Panic& e) {							\
		ExportFuncFail(e.what());						\
	}													\
	catch (std::exception& e) {							\
		ExportFuncFail(e.what());						\
	}													\

#else

#define StartExportedFunc(funcName, ...)							\
	EXPORT_FUNC uint8_t funcName(__VA_ARGS__) {					\
	static const char* func_name = MacroStr(funcName);			\
	try															\

#define EndExportedFunc									\
		return interop_result::success_int_val;			\
	}													\
	catch (utils::Panic& e) {							\
		ExportFuncFail(e.what());						\
	}													\
	catch (std::exception& e) {							\
		ExportFuncFail(e.what());						\
	}													\
	catch (...) {										\
		ExportFuncFail("Unknown exception occurred.");	\
	}													\

#endif

#define RENDERING_API_DEFAULT 0
#define RENDERING_API_OPENGL 1
#define RENDERING_API_VULKAN 2
#define RENDERING_API_METAL 3

#pragma endregion

#pragma region Parameter Validation

#define ReturnUnlessNull(ptr, ...)	\
	{ \
	if ((ptr) != nullptr) return (ptr); \
		interop_utils::combine_in_concat_space(__VA_ARGS__); \
		throw std::runtime_error{ interop_utils::err_msg_concat_space }; \
	} \

#define ThrowIf(expr, ...)	\
	if (expr) { \
		interop_utils::combine_in_concat_space(__VA_ARGS__); \
		throw std::runtime_error{ interop_utils::err_msg_concat_space }; \
	} \

#define ThrowIfNull(ptr, ...)	\
	if ((ptr) == nullptr) { \
		interop_utils::combine_in_concat_space(__VA_ARGS__); \
		throw std::runtime_error{ interop_utils::err_msg_concat_space }; \
	} \

#define ThrowIfNegative(val, ...) \
	if ((val) < 0) { \
		interop_utils::combine_in_concat_space(__VA_ARGS__); \
		throw std::runtime_error{ interop_utils::err_msg_concat_space }; \
	} \

#define ThrowIfNotPositive(val, ...) \
	if ((val) <= 0) { \
		interop_utils::combine_in_concat_space(__VA_ARGS__); \
		throw std::runtime_error{ interop_utils::err_msg_concat_space }; \
	} \

#define ThrowIfNotZero(val, ...) \
	if ((val) != 0) { \
		interop_utils::combine_in_concat_space(__VA_ARGS__); \
		throw std::runtime_error{ interop_utils::err_msg_concat_space }; \
	} \

#define ThrowIfZero(val, ...) \
	if ((val) == 0) { \
		interop_utils::combine_in_concat_space(__VA_ARGS__); \
		throw std::runtime_error{ interop_utils::err_msg_concat_space }; \
	} \

#define Throw(...) \
	{ \
	interop_utils::combine_in_concat_space(__VA_ARGS__); \
	throw std::runtime_error{ interop_utils::err_msg_concat_space }; \
	} \

#pragma endregion

#pragma region Filament

#define filament_engine (native_impl_init::filament_engine_ptr)

#pragma endregion

#pragma region Logging

#define Log(...) \
	{ \
		char tffrLogMsgBuffer[interop_utils::error_msg_buf_len]; \
		interop_utils::combine_into(tffrLogMsgBuffer, interop_utils::error_msg_buf_len, __VA_ARGS__); \
		native_impl_init::notify_of_log_msg(tffrLogMsgBuffer); \
	} \



#ifdef _DEBUG

#define DebugLog(...) \
	{ \
		char tffrLogMsgBuffer[interop_utils::error_msg_buf_len]; \
		interop_utils::combine_into(tffrLogMsgBuffer, interop_utils::error_msg_buf_len, __VA_ARGS__); \
		native_impl_init::notify_of_log_msg(tffrLogMsgBuffer, log_level_debug); \
	} \

#else

#define DebugLog(...)

#endif

#define IntStr(name, val) \
	char name[50]; \
	interop_utils::int_str(name, 50, val); \
	
#define FloatStr(name, val) \
	char name[50]; \
	interop_utils::float_str(name, 50, val); \

#pragma endregion