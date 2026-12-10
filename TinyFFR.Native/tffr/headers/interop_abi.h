#pragma once

#include <cstdint>
#include <type_traits>

#include "filament/math/vec2.h"
#include "filament/math/vec3.h"
#include "filament/math/vec4.h"
#include "filament/math/quat.h"
#include "filament/math/mat3.h"
#include "filament/math/mat4.h"

namespace interop_abi {
	enum class kind : uint8_t {
		void_type = 0,
		signed_int = 1,
		unsigned_int = 2,
		boolean = 3,
		floating = 4,
		pointer = 5,
		function_pointer = 6,
		structure = 7
	};

	constexpr uint8_t float_aggregate_flag = 1;

	struct function;

	struct type {
		uint8_t kind;
		uint8_t flags;
		uint16_t alignment;
		uint32_t size;
		uint32_t pointee_size;
		uint8_t pointee_kind;
		const function* signature;
	};

	struct function {
		type return_type;
		int32_t param_count;
		const type* params;
	};

	template<typename T> struct is_float_aggregate : std::false_type { };
	template<typename T> struct is_float_aggregate<filament::math::details::TVec2<T>> : std::is_floating_point<T> { };
	template<typename T> struct is_float_aggregate<filament::math::details::TVec3<T>> : std::is_floating_point<T> { };
	template<typename T> struct is_float_aggregate<filament::math::details::TVec4<T>> : std::is_floating_point<T> { };
	template<typename T> struct is_float_aggregate<filament::math::details::TQuaternion<T>> : std::is_floating_point<T> { };
	template<typename T> struct is_float_aggregate<filament::math::details::TMat33<T>> : std::is_floating_point<T> { };
	template<typename T> struct is_float_aggregate<filament::math::details::TMat44<T>> : std::is_floating_point<T> { };

	template<typename T> constexpr bool is_complete = requires { sizeof(T); };

	template<typename T>
	constexpr kind kind_of() {
		using U = std::remove_cv_t<T>;
		if constexpr (std::is_void_v<U>) return kind::void_type;
		else if constexpr (std::is_same_v<U, bool>) return kind::boolean;
		else if constexpr (std::is_enum_v<U>) return kind_of<std::underlying_type_t<U>>();
		else if constexpr (std::is_floating_point_v<U>) return kind::floating;
		else if constexpr (std::is_integral_v<U>) return std::is_signed_v<U> ? kind::signed_int : kind::unsigned_int;
		else if constexpr (std::is_pointer_v<U> && std::is_function_v<std::remove_pointer_t<U>>) return kind::function_pointer;
		else if constexpr (std::is_pointer_v<U>) return kind::pointer;
		else return kind::structure;
	}

	template<typename F> struct describe_function;

	template<typename T>
	constexpr type describe_value_type() {
		using U = std::remove_cv_t<T>;
		type result{ };
		result.kind = static_cast<uint8_t>(kind_of<U>());
		if constexpr (!std::is_void_v<U>) {
			result.size = static_cast<uint32_t>(sizeof(U));
			result.alignment = static_cast<uint16_t>(alignof(U));
		}
		if constexpr (std::is_class_v<U>) {
			if constexpr (is_float_aggregate<U>::value) result.flags = float_aggregate_flag;
		}
		if constexpr (std::is_pointer_v<U>) {
			using P = std::remove_cv_t<std::remove_pointer_t<U>>;
			if constexpr (std::is_function_v<P>) {
				result.signature = &describe_function<U>::value;
			}
			else if constexpr (!std::is_void_v<P> && is_complete<P>) {
				result.pointee_size = static_cast<uint32_t>(sizeof(P));
				result.pointee_kind = static_cast<uint8_t>(kind_of<P>());
			}
		}
		return result;
	}

	template<typename T>
	constexpr type describe_type() {
		if constexpr (std::is_reference_v<T>) return describe_value_type<std::add_pointer_t<std::remove_reference_t<T>>>();
		else return describe_value_type<T>();
	}

	template<typename R, typename... A>
	struct describe_function<R(*)(A...)> {
		static constexpr type param_types[sizeof...(A) == 0 ? 1 : sizeof...(A)] = { describe_type<A>()... };
		static constexpr function value{ describe_type<R>(), static_cast<int32_t>(sizeof...(A)), sizeof...(A) == 0 ? nullptr : param_types };
	};

	template<typename R, typename... A>
	struct describe_function<R(*)(A...) noexcept> : describe_function<R(*)(A...)> { };
}
