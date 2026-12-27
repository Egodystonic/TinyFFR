using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;
using System;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Egodystonic.TinyFFR.Wpf.Input;

namespace Egodystonic.TinyFFR.Wpf {
	/// <summary>
	/// Extension types specifically for integrating TinyFFR and WPF.
	/// </summary>
	public static class TinyFfrWpfExtensions {
		sealed record UiLoopCompositeDisposable(ApplicationLoop Loop, CancellationTokenSource TokenSource, Action StopTicking, IDisposable? InputSource) : IDisposable {
			public void Dispose() {
				TokenSource.Cancel();
				TokenSource.Dispose();
				StopTicking();
				Loop.Dispose();
				InputSource?.Dispose();
			}
		}

		sealed class CompositionRenderingTickSource {
			readonly ApplicationLoop _loop;
			readonly Action<TimeSpan> _tickCallback;
			readonly CancellationToken _stopToken;
			readonly EventHandler _onRendering;
			TimeSpan? _lastRenderingTime;

			public CompositionRenderingTickSource(ApplicationLoop loop, Action<TimeSpan> tickCallback, CancellationToken stopToken) {
				_loop = loop;
				_tickCallback = tickCallback;
				_stopToken = stopToken;
				_onRendering = OnRendering;
				CompositionTarget.Rendering += _onRendering;
			}

			void OnRendering(object? sender, EventArgs e) {
				if (_stopToken.IsCancellationRequested) return;
				if (e is RenderingEventArgs renderingArgs) {
					if (_lastRenderingTime == renderingArgs.RenderingTime) return;
					_lastRenderingTime = renderingArgs.RenderingTime;
				}
				if (_loop.TryIterateOnce(out var deltaTime)) _tickCallback(deltaTime);
			}

			public void Stop() => CompositionTarget.Rendering -= _onRendering;
		}

		const int DefaultUiLoopTickRateHz = 60;

		/// <summary>
		/// Starts a render/animation loop that ticks from a timer on the WPF dispatcher.
		/// </summary>
		/// <remarks>
		/// <para>
		/// This is the timer-driven alternative to <c>StartWpfUiLoop()</c>, which ticks once per WPF composition frame instead and is usually the better choice.
		/// Use this method where you specifically want a fixed tick rate that is independent of the display's refresh rate.
		/// </para>
		/// <para>
		/// This schedules your tick on WPF's own dispatcher loop rather than creating a TinyFFR application loop that drives itself, which is
		/// what keeps everything on the UI thread and stops TinyFFR's usual input polling from stealing events the framework needs.
		/// </para>
		/// <para>
		/// The callback is invoked on the UI thread, so it is safe to touch both your UI and your TinyFFR objects inside it. Render
		/// your scene there, as you would inside a standalone application loop.
		/// </para>
		/// <para>
		/// Dispose the returned object to stop the loop.
		/// </para>
		/// </remarks>
		/// <param name="this">The application loop builder to create the underlying loop with.</param>
		/// <param name="tickCallback">The callback to invoke on the UI thread each tick. Its argument is the time elapsed since the previous tick.</param>
		/// <param name="tickRateHz">How many times per second to tick. Defaults to <c>60</c>. The framework's own compositor and dispatcher may cap the rate achieved, and the interval between ticks will vary more than in a standalone application. Values of zero or less are treated as the default.</param>
		/// <param name="priority">The dispatcher priority to schedule the tick at.</param>
		/// <param name="name">The name to give the underlying application loop resource. May be left empty.</param>
		public static IDisposable StartWpfUiLoopViaDispatcher(this ILocalApplicationLoopBuilder @this, Action<TimeSpan> tickCallback, int tickRateHz = DefaultUiLoopTickRateHz, DispatcherPriority priority = DispatcherPriority.Normal, ReadOnlySpan<char> name = default) {
			ArgumentNullException.ThrowIfNull(tickCallback);
			return StartWpfDispatcherLoop(@this, tickCallback, null, tickRateHz, priority, name);
		}

		/// <summary>
		/// Starts a render/animation loop that ticks from a timer on the WPF dispatcher, supplying TinyFFR input gathered from the given element.
		/// </summary>
		/// <remarks>
		/// <para>
		/// This is the timer-driven alternative to <c>StartWpfUiLoop()</c>, which ticks once per WPF composition frame instead and is usually the better choice.
		/// Use this method where you specifically want a fixed tick rate that is independent of the display's refresh rate.
		/// </para>
		/// <para>
		/// This is the overload to use where you want TinyFFR's own input abstraction. The retriever handed to your callback is fed
		/// from WPF's input events rather than from TinyFFR's usual polling, so the same input-handling code you would write for a
		/// standalone application works unchanged.
		/// </para>
		/// <para>
		/// Input is scoped to the element you nominate: keyboard events are observed only whilst it has focus, and mouse buttons and
		/// the wheel whilst the pointer is over it. Keys and buttons are released automatically when focus or capture is lost, so
		/// switching away from your application never leaves a key stuck down.
		/// </para>
		/// <para>
		/// Game controllers are not supported under UI framework integration, and there is no equivalent of locking the cursor.
		/// </para>
		/// <para>
		/// Dispose the returned object to stop the loop; doing so also unsubscribes from the element's events.
		/// </para>
		/// </remarks>
		/// <param name="this">The application loop builder to create the underlying loop with.</param>
		/// <param name="inputSource">The element whose input events are observed. Usually the scene view itself, though a containing window may be passed to widen the scope. Note that mouse positions are reported relative to this element, so it must be the scene view for those to line up with the rendered image.</param>
		/// <param name="tickCallback">The callback to invoke on the UI thread each tick. Its arguments are the time elapsed since the previous tick and the input accumulated over that time.</param>
		/// <param name="tickRateHz">How many times per second to tick. Defaults to <c>60</c>. The framework's own compositor and dispatcher may cap the rate achieved, and the interval between ticks will vary more than in a standalone application. Values of zero or less are treated as the default.</param>
		/// <param name="priority">The dispatcher priority to schedule the tick at.</param>
		/// <param name="name">The name to give the underlying application loop resource. May be left empty.</param>
		public static IDisposable StartWpfUiLoopViaDispatcher(this ILocalApplicationLoopBuilder @this, UIElement inputSource, Action<TimeSpan, ILatestInputRetriever> tickCallback, int tickRateHz = DefaultUiLoopTickRateHz, DispatcherPriority priority = DispatcherPriority.Normal, ReadOnlySpan<char> name = default) {
			ArgumentNullException.ThrowIfNull(tickCallback);
			ArgumentNullException.ThrowIfNull(inputSource);

			var uiInputSource = new UiInputSource(inputSource);
			try {
				return StartWpfDispatcherLoop(
					@this,
					deltaTime => {
						// ReSharper disable AccessToDisposedClosure Closed-over var is only disposed if loop creation fails anyway
						uiInputSource.Iterate();
						tickCallback(deltaTime, uiInputSource.Retriever);
						// ReSharper restore AccessToDisposedClosure
					},
					uiInputSource,
					tickRateHz,
					priority,
					name
				);
			}
			catch {
				uiInputSource.Dispose();
				throw;
			}
		}

		public static Task StartWpfUiLoopViaDispatcherAsync(this ILocalApplicationLoopBuilder @this, Action<TimeSpan> tickCallback, int tickRateHz = DefaultUiLoopTickRateHz, DispatcherPriority priority = DispatcherPriority.Normal, ReadOnlySpan<char> name = default, CancellationToken cancellationToken = default) {
			ArgumentNullException.ThrowIfNull(tickCallback);
			var runner = new UiLoopTaskRunner(tickCallback, cancellationToken);
			return runner.RunUntilStoppedAsync(@this.StartWpfUiLoopViaDispatcher(runner.Tick, tickRateHz, priority, name));
		}

		public static Task StartWpfUiLoopViaDispatcherAsync(this ILocalApplicationLoopBuilder @this, UIElement inputSource, Action<TimeSpan, ILatestInputRetriever> tickCallback, int tickRateHz = DefaultUiLoopTickRateHz, DispatcherPriority priority = DispatcherPriority.Normal, ReadOnlySpan<char> name = default, CancellationToken cancellationToken = default) {
			ArgumentNullException.ThrowIfNull(tickCallback);
			ArgumentNullException.ThrowIfNull(inputSource);
			var runner = new UiLoopTaskRunner(tickCallback, cancellationToken);
			return runner.RunUntilStoppedAsync(@this.StartWpfUiLoopViaDispatcher(inputSource, runner.Tick, tickRateHz, priority, name));
		}

		/// <summary>
		/// Starts a render/animation loop that ticks once per WPF composition frame.
		/// </summary>
		/// <remarks>
		/// <para>
		/// This ticks once per WPF composition frame (<c>CompositionTarget.Rendering</c>), i.e. at the display's refresh rate, rather than from a timer. It drives a TinyFFR application loop from that clock
		/// rather than letting the loop drive itself, which is what keeps everything on the UI thread and stops TinyFFR's usual input polling from
		/// stealing events the framework needs. Duplicate notifications for the same composition frame are ignored. To tick from a fixed-rate timer instead, use <c>StartWpfUiLoopViaDispatcher()</c>.
		/// </para>
		/// <para>
		/// The callback is invoked on the UI thread, so it is safe to touch both your UI and your TinyFFR objects inside it. Render
		/// your scene there, as you would inside a standalone application loop.
		/// </para>
		/// <para>
		/// If <paramref name="frameRateCapHz"/> is set, composition frames that arrive before the next tick is due are skipped, and the cap is held on average. Because
		/// ticks can only happen on composition frames, a cap that divides evenly into the display's refresh rate gives evenly spaced ticks, whereas any other cap
		/// alternates between gaps of different whole numbers of frames. For example a cap of <c>100</c> on a 144Hz display ticks 100 times per second, alternately one
		/// and two frames apart.
		/// </para>
		/// <para>
		/// Dispose the returned object to stop the loop.
		/// </para>
		/// </remarks>
		/// <param name="this">The application loop builder to create the underlying loop with.</param>
		/// <param name="tickCallback">The callback to invoke on the UI thread each tick. Its argument is the time elapsed since the previous tick.</param>
		/// <param name="frameRateCapHz">An optional maximum number of ticks per second, or <see langword="null"/> (the default) to tick on every WPF composition frame. Must be positive if set.</param>
		/// <param name="name">The name to give the underlying application loop resource. May be left empty.</param>
		public static IDisposable StartWpfUiLoop(this ILocalApplicationLoopBuilder @this, Action<TimeSpan> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default) {
			ArgumentNullException.ThrowIfNull(tickCallback);
			return StartWpfCompositionRenderingLoop(@this, tickCallback, null, frameRateCapHz, name);
		}

		/// <summary>
		/// Starts a render/animation loop that ticks once per WPF composition frame, supplying TinyFFR input gathered from the given element.
		/// </summary>
		/// <remarks>
		/// <para>
		/// This ticks once per WPF composition frame (<c>CompositionTarget.Rendering</c>), i.e. at the display's refresh rate, rather than from a timer. It drives a TinyFFR application loop from that clock
		/// rather than letting the loop drive itself, which is what keeps everything on the UI thread and stops TinyFFR's usual input polling from
		/// stealing events the framework needs. Duplicate notifications for the same composition frame are ignored. To tick from a fixed-rate timer instead, use <c>StartWpfUiLoopViaDispatcher()</c>.
		/// </para>
		/// <para>
		/// The callback is invoked on the UI thread, so it is safe to touch both your UI and your TinyFFR objects inside it. Render
		/// your scene there, as you would inside a standalone application loop.
		/// </para>
		/// <para>
		/// If <paramref name="frameRateCapHz"/> is set, composition frames that arrive before the next tick is due are skipped, and the cap is held on average. Because
		/// ticks can only happen on composition frames, a cap that divides evenly into the display's refresh rate gives evenly spaced ticks, whereas any other cap
		/// alternates between gaps of different whole numbers of frames. For example a cap of <c>100</c> on a 144Hz display ticks 100 times per second, alternately one
		/// and two frames apart.
		/// </para>
		/// <para>
		/// The retriever handed to your callback is fed from WPF's input events rather than from TinyFFR's usual polling, so the same input-handling code you
		/// would write for a standalone application works unchanged. Input is scoped to the element you nominate: keyboard events are observed only whilst it has
		/// focus, and mouse buttons and the wheel whilst the pointer is over it. Game controllers are not supported under UI framework integration, and there is no
		/// equivalent of locking the cursor.
		/// </para>
		/// <para>
		/// Dispose the returned object to stop the loop; doing so also unsubscribes from the element's events.
		/// </para>
		/// </remarks>
		/// <param name="this">The application loop builder to create the underlying loop with.</param>
		/// <param name="inputSource">The element whose input events are observed. Usually the scene view itself, though a containing window may be passed to widen the scope. Note that mouse positions are reported relative to this element, so it must be the scene view for those to line up with the rendered image.</param>
		/// <param name="tickCallback">The callback to invoke on the UI thread each tick. Its arguments are the time elapsed since the previous tick and the input accumulated over that time.</param>
		/// <param name="frameRateCapHz">An optional maximum number of ticks per second, or <see langword="null"/> (the default) to tick on every WPF composition frame. Must be positive if set.</param>
		/// <param name="name">The name to give the underlying application loop resource. May be left empty.</param>
		public static IDisposable StartWpfUiLoop(this ILocalApplicationLoopBuilder @this, UIElement inputSource, Action<TimeSpan, ILatestInputRetriever> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default) {
			ArgumentNullException.ThrowIfNull(tickCallback);
			ArgumentNullException.ThrowIfNull(inputSource);

			var uiInputSource = new UiInputSource(inputSource);
			try {
				return StartWpfCompositionRenderingLoop(@this, CreateUiInputTickCallback(uiInputSource, tickCallback), uiInputSource, frameRateCapHz, name);
			}
			catch {
				uiInputSource.Dispose();
				throw;
			}
		}

		public static Task StartWpfUiLoopAsync(this ILocalApplicationLoopBuilder @this, Action<TimeSpan> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default, CancellationToken cancellationToken = default) {
			ArgumentNullException.ThrowIfNull(tickCallback);
			var runner = new UiLoopTaskRunner(tickCallback, cancellationToken);
			return runner.RunUntilStoppedAsync(@this.StartWpfUiLoop(runner.Tick, frameRateCapHz, name));
		}

		public static Task StartWpfUiLoopAsync(this ILocalApplicationLoopBuilder @this, UIElement inputSource, Action<TimeSpan, ILatestInputRetriever> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default, CancellationToken cancellationToken = default) {
			ArgumentNullException.ThrowIfNull(tickCallback);
			ArgumentNullException.ThrowIfNull(inputSource);
			var runner = new UiLoopTaskRunner(tickCallback, cancellationToken);
			return runner.RunUntilStoppedAsync(@this.StartWpfUiLoop(inputSource, runner.Tick, frameRateCapHz, name));
		}

		static Action<TimeSpan> CreateUiInputTickCallback(UiInputSource uiInputSource, Action<TimeSpan, ILatestInputRetriever> tickCallback) {
			return deltaTime => {
				uiInputSource.Iterate();
				tickCallback(deltaTime, uiInputSource.Retriever);
			};
		}

		static ApplicationLoop CreateUiDrivenLoop(ILocalApplicationLoopBuilder builder, int? frameRateCapHz, ReadOnlySpan<char> name) {
			return builder.CreateLoop(new LocalApplicationLoopCreationConfig {
				FrameRateCapHz = frameRateCapHz,
				IterationShouldPumpSystemEventQueue = false,
				Name = name,
				FrameTimingPrecisionBusyWaitTime = TimeSpan.Zero
			});
		}

		static IDisposable StartWpfCompositionRenderingLoop(ILocalApplicationLoopBuilder builder, Action<TimeSpan> tickCallback, IDisposable? inputSource, int? frameRateCapHz, ReadOnlySpan<char> name) {
			var loop = CreateUiDrivenLoop(builder, frameRateCapHz, name);
			var cancellationTokenSource = new CancellationTokenSource();
			var tickSource = new CompositionRenderingTickSource(loop, tickCallback, cancellationTokenSource.Token);
			return new UiLoopCompositeDisposable(loop, cancellationTokenSource, tickSource.Stop, inputSource);
		}

		static IDisposable StartWpfDispatcherLoop(ILocalApplicationLoopBuilder builder, Action<TimeSpan> tickCallback, IDisposable? inputSource, int tickRateHz, DispatcherPriority priority, ReadOnlySpan<char> name) {
			if (tickRateHz <= 0) tickRateHz = DefaultUiLoopTickRateHz;

			var loop = CreateUiDrivenLoop(builder, null, name);
			var dispatcherTimerCancellationTokenSource = new CancellationTokenSource();
			var stopToken = dispatcherTimerCancellationTokenSource.Token;

			var dispatcherTimerDisposable = new DispatcherTimer(
				interval: TimeSpan.FromSeconds(1d / tickRateHz),
				priority,
				callback: (_, __) => {
					if (stopToken.IsCancellationRequested) return;
					tickCallback(loop.IterateOnce());
				},
				dispatcher: Application.Current.Dispatcher
			);

			return new UiLoopCompositeDisposable(loop, dispatcherTimerCancellationTokenSource, dispatcherTimerDisposable.Stop, inputSource);
		}


		/// <summary>
		/// Converts a framework size to an <see cref="XYPair{T}"/>.
		/// </summary>
		/// <param name="this">The size to convert.</param>
		public static XYPair<double> AsXyPair(this Size @this) => new(@this.Width, @this.Height);
		/// <summary>
		/// Converts an <see cref="XYPair{T}"/> to a framework size.
		/// </summary>
		/// <typeparam name="T">The numeric type of the pair's components.</typeparam>
		/// <param name="this">The pair to convert.</param>
		public static Size AsSize<T>(this XYPair<T> @this) where T : unmanaged, INumber<T> {
			var thisAsV2 = @this.ToVector2();
			return new Size(thisAsV2.X, thisAsV2.Y);
		}
	}
}
