using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Testing;

namespace Egodystonic.TinyFFR;

[TestFixture]
unsafe class LocalNativeExportAbiTest {
	const string DescriptorExportPrefix = "tffr_abi_";
	const byte FloatAggregateFlag = 1;

	enum AbiKind : byte {
		Void = 0,
		SignedInt = 1,
		UnsignedInt = 2,
		Boolean = 3,
		Floating = 4,
		Pointer = 5,
		FunctionPointer = 6,
		Structure = 7
	}

	[StructLayout(LayoutKind.Sequential)]
	struct NativeAbiType {
		public AbiKind Kind;
		public byte Flags;
		public ushort Alignment;
		public uint Size;
		public uint PointeeSize;
		public AbiKind PointeeKind;
		public NativeAbiFunction* Signature;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct NativeAbiFunction {
		public NativeAbiType ReturnType;
		public int ParamCount;
		public NativeAbiType* Params;
	}

	sealed record AbiShape(AbiKind Kind, uint Size, uint Alignment, bool IsFloatAggregate, AbiShape? Pointee, AbiSignature? Signature, string Description) {
		public AbiShape? UniformElement { get; init; }
	}
	sealed record AbiSignature(AbiShape Return, AbiShape[] Params);

	[Test]
	public void Execute() {
		var tinyFfrAssembly = typeof(ITinyFfrFactory).Assembly;
		var libPath = CommonTestSupportFunctions.FindNativeLibraryInBuildOutputDir(LocalNativeUtils.NativeLibName);
		Assert.That(libPath, Is.Not.Null, "Could not locate the native library in build_output.");
		var lib = NativeLibrary.Load(libPath!);

		var imports = tinyFfrAssembly.GetTypes()
			.SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
			.Select(m => (Method: m, Import: m.GetCustomAttribute<DllImportAttribute>()))
			.Where(x => x.Import?.Value == LocalNativeUtils.NativeLibName)
			.ToArray();
		Assert.That(imports, Is.Not.Empty);

		var mismatches = new List<string>();
		var describedCount = 0;
		foreach (var (method, import) in imports) {
			var entryPoint = import!.EntryPoint ?? method.Name;
			var location = $"{method.DeclaringType?.Name}.{method.Name} ({entryPoint})";

			if (!NativeLibrary.TryGetExport(lib, DescriptorExportPrefix + entryPoint, out var descriptorExport)) {
				mismatches.Add(NativeLibrary.TryGetExport(lib, entryPoint, out _)
					? $"{location}: export exists but has no ABI descriptor (not defined via StartExportedFunc or DescribeExport)"
					: $"{location}: no such native export"
				);
				continue;
			}

			describedCount++;
			var nativeSignature = DescribeNative(*((delegate* unmanaged<NativeAbiFunction*>) descriptorExport)());
			var managedSignature = DescribeManaged(method.ReturnParameter, method.GetParameters());
			CompareSignatures(location, nativeSignature, managedSignature, mismatches);
		}

		if (describedCount == 0) {
			Assert.Ignore("The loaded native library exports no ABI descriptors; they are only compiled into non-NDEBUG (Debug) native builds.");
		}

		TestContext.Out.WriteLine($"Checked {describedCount} of {imports.Length} imported entry points against their native ABI descriptors.");
		if (mismatches.Count > 0) {
			Assert.Fail($"{mismatches.Count} interop ABI mismatch(es):\n{String.Join("\n", mismatches)}");
		}
	}

	[Test]
	public void ShouldNotUseFunctionPointerTypesInImportSignatures() {
		var imports = typeof(ITinyFfrFactory).Assembly.GetTypes()
			.SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
			.Where(m => m.Attributes.HasFlag(MethodAttributes.PinvokeImpl))
			.ToArray();
		Assert.That(imports, Is.Not.Empty);

		var violations = imports
			.SelectMany(m => m.GetParameters().Prepend(m.ReturnParameter), (m, p) => (Method: m, Parameter: p))
			.Where(x => x.Parameter.ParameterType.IsFunctionPointer)
			.Select(x => $"{x.Method.DeclaringType?.Name}.{x.Method.Name}: {(x.Parameter.Position < 0 ? "return value" : $"parameter '{x.Parameter.Name}'")}")
			.ToArray();

		if (violations.Length > 0) {
			Assert.Fail(
				$"{violations.Length} function pointer(s) (delegate*) found in P/Invoke signatures:\n{String.Join("\n", violations)}\n\n" +
				"Declare these as void* instead, and cast at the call site: (void*) (delegate* unmanaged<int, void>) &MyCallback.\n\n" +
				"Why: this works on desktop, but calling such a P/Invoke in a browser aborts the whole application. " +
				"The .NET WebAssembly runtime looks up a precompiled caller for each P/Invoke according to its parameter types, " +
				"but that lookup (type_to_c in the runtime's aot-runtime-wasm.c) does not recognize function pointer types, so no caller is found " +
				"(\"CANNOT HANDLE INTERP ICALL SIG\"). It does recognize void*, which is passed in exactly the same way. Last confirmed in the source of .NET 11.0.1."
			);
		}
	}

	static AbiSignature DescribeNative(in NativeAbiFunction function) {
		var parameters = new AbiShape[function.ParamCount];
		for (var i = 0; i < function.ParamCount; ++i) parameters[i] = DescribeNative(function.Params[i]);
		return new AbiSignature(DescribeNative(function.ReturnType), parameters);
	}

	static AbiShape DescribeNative(in NativeAbiType type) {
		var pointee = type.PointeeSize > 0 ? new AbiShape(type.PointeeKind, type.PointeeSize, 0, false, null, null, $"{type.PointeeKind}{type.PointeeSize * 8}") : null;
		var signature = type.Signature != null ? DescribeNative(*type.Signature) : null;
		var isFloatAggregate = (type.Flags & FloatAggregateFlag) != 0;
		return new AbiShape(type.Kind, type.Size, type.Alignment, isFloatAggregate, pointee, signature, DescribeShape(type.Kind, type.Size, type.Alignment, isFloatAggregate, pointee));
	}

	static AbiSignature DescribeManaged(ParameterInfo returnParameter, ParameterInfo[] parameters) {
		return new AbiSignature(DescribeManaged(returnParameter.ParameterType, returnParameter.GetCustomAttribute<MarshalAsAttribute>()), parameters.Select(p => DescribeManaged(p.ParameterType, p.GetCustomAttribute<MarshalAsAttribute>())).ToArray());
	}

	static AbiShape DescribeManaged(Type type, MarshalAsAttribute? marshalAs = null) {
		var pointerSize = (uint) IntPtr.Size;
		if (type.IsByRef || type.IsPointer) {
			var element = type.GetElementType()!;
			var pointee = element == typeof(void) ? null : DescribeManaged(element);
			return new AbiShape(AbiKind.Pointer, pointerSize, pointerSize, false, pointee, null, $"{type.Name}");
		}
		if (type.IsFunctionPointer) {
			var signature = new AbiSignature(DescribeManaged(type.GetFunctionPointerReturnType()), type.GetFunctionPointerParameterTypes().Select(t => DescribeManaged(t)).ToArray());
			return new AbiShape(AbiKind.FunctionPointer, pointerSize, pointerSize, false, null, signature, type.ToString());
		}
		if (type == typeof(void)) return new AbiShape(AbiKind.Void, 0, 0, false, null, null, "void");
		if (type.IsEnum) return DescribeManaged(Enum.GetUnderlyingType(type)) with { Description = $"{type.Name}:{Enum.GetUnderlyingType(type).Name}" };
		if (type == typeof(bool)) {
			return marshalAs?.Value switch {
				UnmanagedType.U1 => Scalar(AbiKind.UnsignedInt, 1, "bool(U1)"),
				UnmanagedType.I1 => Scalar(AbiKind.SignedInt, 1, "bool(I1)"),
				_ => Scalar(AbiKind.SignedInt, 4, "bool(marshalled as 4-byte BOOL)")
			};
		}
		if (type == typeof(char)) return Scalar(AbiKind.UnsignedInt, 1, "char(marshalled as ANSI)");
		if (type == typeof(sbyte)) return Scalar(AbiKind.SignedInt, 1, "sbyte");
		if (type == typeof(byte)) return Scalar(AbiKind.UnsignedInt, 1, "byte");
		if (type == typeof(short)) return Scalar(AbiKind.SignedInt, 2, "short");
		if (type == typeof(ushort)) return Scalar(AbiKind.UnsignedInt, 2, "ushort");
		if (type == typeof(int)) return Scalar(AbiKind.SignedInt, 4, "int");
		if (type == typeof(uint)) return Scalar(AbiKind.UnsignedInt, 4, "uint");
		if (type == typeof(long)) return Scalar(AbiKind.SignedInt, 8, "long");
		if (type == typeof(ulong)) return Scalar(AbiKind.UnsignedInt, 8, "ulong");
		if (type == typeof(nint)) return Scalar(AbiKind.SignedInt, pointerSize, "nint");
		if (type == typeof(nuint)) return Scalar(AbiKind.UnsignedInt, pointerSize, "nuint");
		if (type == typeof(float)) return Scalar(AbiKind.Floating, 4, "float");
		if (type == typeof(double)) return Scalar(AbiKind.Floating, 8, "double");
		if (type.IsValueType) {
			var size = SizeOf(type);
			var alignment = AlignmentOf(type);
			var isFloatAggregate = IsFloatAggregate(type);
			var uniformLeaf = UniformLeafPrimitive(type);
			return new AbiShape(AbiKind.Structure, size, alignment, isFloatAggregate, null, null, $"{type.Name}:{DescribeShape(AbiKind.Structure, size, alignment, isFloatAggregate, null)}") {
				UniformElement = uniformLeaf == null ? null : DescribeManaged(uniformLeaf)
			};
		}
		return new AbiShape(AbiKind.Pointer, pointerSize, pointerSize, false, null, null, $"{type.Name}(marshalled reference type)");
	}

	static AbiShape Scalar(AbiKind kind, uint size, string description) => new(kind, size, size, false, null, null, description);

	static uint SizeOf(Type type) {
		return (uint) (int) typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!.MakeGenericMethod(type).Invoke(null, null)!;
	}

	static uint AlignmentOf(Type type) {
		if (type.IsEnum) return AlignmentOf(Enum.GetUnderlyingType(type));
		if (type.IsPointer || type.IsFunctionPointer || !type.IsValueType) return (uint) IntPtr.Size;
		if (type.IsPrimitive) return SizeOf(type);
		var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		var natural = fields.Length == 0 ? 1U : fields.Max(f => AlignmentOf(f.FieldType));
		var pack = type.StructLayoutAttribute?.Pack ?? 0;
		return pack > 0 ? Math.Min((uint) pack, natural) : natural;
	}

	static Type? UniformLeafPrimitive(Type type) {
		Type? result = null;
		foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
			var fieldType = field.FieldType.IsEnum ? Enum.GetUnderlyingType(field.FieldType) : field.FieldType;
			var leaf = fieldType.IsPrimitive ? fieldType : (fieldType.IsValueType && !fieldType.IsPointer ? UniformLeafPrimitive(fieldType) : null);
			if (leaf == null || (result != null && leaf != result)) return null;
			result = leaf;
		}
		return result;
	}

	static bool IsFloatAggregate(Type type) {
		var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (fields.Length == 0) return false;
		return fields.All(f => f.FieldType == typeof(float) || f.FieldType == typeof(double) || (f.FieldType.IsValueType && !f.FieldType.IsPrimitive && !f.FieldType.IsEnum && !f.FieldType.IsPointer && IsFloatAggregate(f.FieldType)));
	}

	static string DescribeShape(AbiKind kind, uint size, uint alignment, bool isFloatAggregate, AbiShape? pointee) {
		return kind switch {
			AbiKind.Structure => $"struct(size {size}, align {alignment}{(isFloatAggregate ? ", float-only" : "")})",
			AbiKind.Pointer => pointee == null ? "pointer" : $"pointer to {pointee.Kind}{pointee.Size * 8}",
			AbiKind.Void => "void",
			_ => $"{kind}{size * 8}"
		};
	}

	static void CompareSignatures(string location, AbiSignature native, AbiSignature managed, List<string> mismatches) {
		CompareShapes($"{location} return", native.Return, managed.Return, mismatches);
		if (native.Params.Length != managed.Params.Length) {
			mismatches.Add($"{location}: native takes {native.Params.Length} parameter(s), managed declares {managed.Params.Length}");
			return;
		}
		for (var i = 0; i < native.Params.Length; ++i) {
			CompareShapes($"{location} param #{i + 1}", native.Params[i], managed.Params[i], mismatches);
		}
	}

	static bool IsWordLike(AbiShape shape) {
		return shape.Kind is AbiKind.Pointer or AbiKind.FunctionPointer
			|| (shape.Kind is AbiKind.SignedInt or AbiKind.UnsignedInt && shape.Size == IntPtr.Size);
	}

	static bool IsInteger(AbiShape shape) => shape.Kind is AbiKind.SignedInt or AbiKind.UnsignedInt;

	static void CompareShapes(string location, AbiShape native, AbiShape managed, List<string> mismatches) {
		void Mismatch(string reason) => mismatches.Add($"{location}: {reason} (native {native.Description}, managed {managed.Description})");

		if (native.Kind == AbiKind.FunctionPointer && managed.Kind == AbiKind.FunctionPointer && native.Signature != null && managed.Signature != null) {
			CompareSignatures($"{location} callback", native.Signature, managed.Signature, mismatches);
			return;
		}

		if (IsWordLike(native) && IsWordLike(managed)) {
			if (native.Pointee is { } nativePointee && managed.Pointee is { } managedPointee) {
				if (nativePointee.Kind != AbiKind.Structure && managedPointee.UniformElement is { } element) {
					if (element.Size != nativePointee.Size || (element.Kind == AbiKind.Floating) != (nativePointee.Kind == AbiKind.Floating)) Mismatch("managed pointee is an array of a different element type");
				}
				else if (nativePointee.Size != managedPointee.Size) Mismatch("pointee size differs");
				else if ((nativePointee.Kind == AbiKind.Floating) != (managedPointee.Kind == AbiKind.Floating) && nativePointee.Kind != AbiKind.Structure && managedPointee.Kind != AbiKind.Structure) Mismatch("pointee is float on one side and integer on the other");
			}
			return;
		}

		switch (native.Kind) {
			case AbiKind.Void:
				if (managed.Kind != AbiKind.Void) Mismatch("native is void");
				return;
			case AbiKind.Boolean:
				Mismatch("native C++ bool must only ever receive 0 or 1; use interop_bool");
				return;
			case AbiKind.Floating:
				if (managed.Kind != AbiKind.Floating) Mismatch("float on one side only");
				else if (native.Size != managed.Size) Mismatch("float width differs");
				return;
			case AbiKind.SignedInt or AbiKind.UnsignedInt:
				if (managed.Kind == AbiKind.Structure) Mismatch("native scalar is passed as a managed struct");
				else if (!IsInteger(managed)) Mismatch("integer on one side only");
				else if (native.Size != managed.Size) Mismatch("integer width differs");
				else if (native.Size < 4 && native.Kind != managed.Kind) Mismatch("signedness differs for a sub-32-bit integer");
				return;
			case AbiKind.Structure:
				if (managed.Kind != AbiKind.Structure) Mismatch("native struct is passed as a managed scalar");
				else if (native.Size != managed.Size) Mismatch("struct size differs");
				else if (native.Alignment != managed.Alignment) Mismatch("struct alignment differs");
				else if (native.IsFloatAggregate && !managed.IsFloatAggregate) Mismatch("native struct is float-only but managed struct is not");
				return;
			default:
				Mismatch("kind differs");
				return;
		}
	}
}
