// Created on 2024-08-12 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System;
using Egodystonic.TinyFFR.Environment.Input;

namespace Egodystonic.TinyFFR.Environment.Local;

/// <inheritdoc/>
/// <remarks>
/// Specialization of <see cref="IApplicationLoopBuilder"/> for local factories.
/// </remarks>
public interface ILocalApplicationLoopBuilder : IApplicationLoopBuilder {
	ApplicationLoop IApplicationLoopBuilder.CreateLoop(in ApplicationLoopCreationConfig config) => CreateLoop(new LocalApplicationLoopCreationConfig(config));

	/// <summary>
	/// Creates a new <see cref="ApplicationLoop"/> according to the given <paramref name="config"/>.
	/// </summary>
	/// <param name="config">Configuration for the new application loop, including its name, frame rate cap, and local-only settings.</param>
	ApplicationLoop CreateLoop(in LocalApplicationLoopCreationConfig config);

	void StartDesktopLoop(Func<TimeSpan, bool> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default) {
		ArgumentNullException.ThrowIfNull(tickCallback);
		using var loop = CreateLoop(frameRateCapHz, name);
		while (tickCallback(loop.IterateOnce())) { }
	}
	void StartDesktopLoop(Func<TimeSpan, ILatestInputRetriever, bool> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default) {
		ArgumentNullException.ThrowIfNull(tickCallback);
		using var loop = CreateLoop(frameRateCapHz, name);
		var input = loop.Input;
		while (tickCallback(loop.IterateOnce(), input)) { }
	}
	unsafe void StartDesktopLoop<TContext>(delegate* managed<TimeSpan, TContext, bool> tickCallback, TContext context, int? frameRateCapHz = null, ReadOnlySpan<char> name = default) {
		if (tickCallback == null) throw new ArgumentNullException(nameof(tickCallback));
		using var loop = CreateLoop(frameRateCapHz, name);
		while (tickCallback(loop.IterateOnce(), context)) { }
	}
	unsafe void StartDesktopLoop<TContext>(delegate* managed<TimeSpan, ILatestInputRetriever, TContext, bool> tickCallback, TContext context, int? frameRateCapHz = null, ReadOnlySpan<char> name = default) {
		if (tickCallback == null) throw new ArgumentNullException(nameof(tickCallback));
		using var loop = CreateLoop(frameRateCapHz, name);
		var input = loop.Input;
		while (tickCallback(loop.IterateOnce(), input, context)) { }
	}
}