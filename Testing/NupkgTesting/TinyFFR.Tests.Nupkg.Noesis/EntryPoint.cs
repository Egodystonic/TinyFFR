// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Linq;

namespace TinyFFR.Tests.Nupkg.NoesisGui;

static class EntryPoint {
	public static int Main(string[] args) {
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
