// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Linq;
using Egodystonic.TinyFFR.Testing;

namespace TinyFFR.Tests.Integrations.NoesisGui;

static class EntryPoint {
	public static int Main(string[] args) {
		CommonTestSupportFunctions.ResolveNativeAssembliesFromBuildOutputDir();
		NoesisTestSetup.Initialize();
		try {
			if (args.Contains("--headless-check")) return HeadlessCheck.Run();
			return NoesisTestApp.Run(smokeTest: args.Contains("--smoke"));
		}
		finally {
			NoesisTestSetup.Shutdown();
		}
	}
}
