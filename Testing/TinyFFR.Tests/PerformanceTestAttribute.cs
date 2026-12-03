// Created on 2026-12-03 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.Diagnostics;
using System.Reflection;
using Egodystonic.TinyFFR.Factory.Local;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;

namespace Egodystonic.TinyFFR;

[AttributeUsage(AttributeTargets.Method)]
sealed class PerformanceTestAttribute : NUnitAttribute, IApplyToTest, IWrapTestMethod {
	public const string CategoryName = "Performance";

	public void ApplyToTest(NUnit.Framework.Internal.Test test) => test.Properties.Add(PropertyNames.Category, CategoryName);

	public TestCommand Wrap(TestCommand command) => new OptimizedBuildRequiredCommand(command);

	static bool IsJitOptimizerDisabled(Assembly assembly) => assembly.GetCustomAttribute<DebuggableAttribute>()?.IsJITOptimizerDisabled ?? false;

	sealed class OptimizedBuildRequiredCommand(TestCommand innerCommand) : DelegatingTestCommand(innerCommand) {
		public override TestResult Execute(TestExecutionContext context) {
			var unoptimizedAssemblies = new[] { typeof(LocalTinyFfrFactory).Assembly, typeof(PerformanceTestAttribute).Assembly }
				.Where(IsJitOptimizerDisabled)
				.Select(a => a.GetName().Name)
				.ToArray();
			if (unoptimizedAssemblies.Length == 0) return innerCommand.Execute(context);

			context.CurrentResult.SetResult(
				ResultState.Ignored,
				$"Performance tests only run against an optimised build (e.g. 'dotnet test -c Release' or '-c Optimized'); " +
				$"the JIT optimiser is disabled for: {String.Join(", ", unoptimizedAssemblies)}."
			);
			return context.CurrentResult;
		}
	}
}
