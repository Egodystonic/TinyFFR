// Created on 2026-12-28 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Reflection;

namespace Egodystonic.TinyFFR;

static class IntegrationTestCatalog {
	public static Type[] FindAllForDesktop() => FindAll().Where(t => t.GetCustomAttribute<WebOnlyAttribute>() == null).ToArray();
	public static Type[] FindAllForWeb() => FindAll().ToArray();

	static IEnumerable<Type> FindAll() => typeof(IntegrationTestCatalog).Assembly.GetTypes().Where(t => t.GetCustomAttribute<ExplicitAttribute>() != null);

	public static async Task RunAsync(Type testType) {
		var testInstance = Activator.CreateInstance(testType)!;

		foreach (var method in FindMethods<SetUpAttribute>(testType)) await InvokeAsync(testInstance, method);
		foreach (var method in FindMethods<TestAttribute>(testType)) await InvokeAsync(testInstance, method);
		foreach (var method in FindMethods<TearDownAttribute>(testType)) await InvokeAsync(testInstance, method);
	}

	static MethodInfo[] FindMethods<TAttribute>(Type testType) where TAttribute : Attribute {
		return testType.GetMethods().Where(m => m.GetCustomAttribute<TAttribute>() != null).ToArray();
	}

	static async Task InvokeAsync(object testInstance, MethodInfo method) {
		Console.WriteLine($"> {method.Name}()");
		if (method.Invoke(testInstance, BindingFlags.DoNotWrapExceptions, null, [], null) is Task task) await task;
		Console.WriteLine();
	}
}
