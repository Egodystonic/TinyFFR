// Created on 2026-12-28 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Resources;
using NSubstitute;

namespace Egodystonic.TinyFFR.Environment.Local;

[TestFixture]
unsafe class ILocalApplicationLoopBuilderTest {
	sealed class StubLoopBuilder(IApplicationLoopImplProvider impl) : ILocalApplicationLoopBuilder {
		public int NumLoopsCreated { get; private set; }
		public int? LastFrameRateCapHz { get; private set; }
		public string? LastName { get; private set; }

		public ApplicationLoop CreateLoop(in LocalApplicationLoopCreationConfig config) {
			NumLoopsCreated++;
			LastFrameRateCapHz = config.FrameRateCapHz;
			LastName = config.Name.ToString();
			return new ApplicationLoop(TestHandle, impl);
		}
	}

	sealed class TickRecorder {
		public List<TimeSpan> DeltaTimes { get; } = new();
		public List<ApplicationLoop> Loops { get; } = new();
	}

	const int NumTicksToRun = 3;
	static readonly ResourceHandle<ApplicationLoop> TestHandle = new(1);

	IApplicationLoopImplProvider _impl = null!;
	StubLoopBuilder _stubBuilder = null!;
	ILocalApplicationLoopBuilder _builder = null!;
	int _numIterations;

	static TimeSpan[] ExpectedDeltaTimes => Enumerable.Range(1, NumTicksToRun).Select(i => TimeSpan.FromMilliseconds(i)).ToArray();

	[SetUp]
	public void SetUpTest() {
		_numIterations = 0;
		_impl = Substitute.For<IApplicationLoopImplProvider>();
		_impl.IterateOnce(TestHandle, Arg.Any<bool>()).Returns(_ => TimeSpan.FromMilliseconds(++_numIterations));
		_stubBuilder = new StubLoopBuilder(_impl);
		_builder = _stubBuilder;
	}

	[TearDown]
	public void TearDownTest() { }

	void AssertLoopWasRunAndDisposed(TickRecorder recorder) {
		Assert.AreEqual(1, _stubBuilder.NumLoopsCreated);
		Assert.AreEqual(NumTicksToRun, _numIterations);
		Assert.AreEqual(ExpectedDeltaTimes, recorder.DeltaTimes);
		_impl.Received(1).Dispose(TestHandle);
	}

	[Test]
	public void DesktopLoopShouldRunUntilCallbackReturnsFalse() {
		var recorder = new TickRecorder();
		_builder.StartDesktopLoop(deltaTime => {
			recorder.DeltaTimes.Add(deltaTime);
			return recorder.DeltaTimes.Count < NumTicksToRun;
		});
		AssertLoopWasRunAndDisposed(recorder);

		_numIterations = 0;
		_impl.ClearReceivedCalls();
		_stubBuilder = new StubLoopBuilder(_impl);
		_builder = _stubBuilder;
		var functionPointerRecorder = new TickRecorder();
		_builder.StartDesktopLoop(&RecordTick, functionPointerRecorder);
		AssertLoopWasRunAndDisposed(functionPointerRecorder);

		static bool RecordTick(TimeSpan deltaTime, TickRecorder recorder) {
			recorder.DeltaTimes.Add(deltaTime);
			return recorder.DeltaTimes.Count < NumTicksToRun;
		}
	}

	[Test]
	public void DesktopLoopShouldPassLoopToDelegateCallback() {
		var recorder = new TickRecorder();
		_builder.StartDesktopLoop((deltaTime, loop) => {
			_impl.DidNotReceive().Dispose(TestHandle);
			recorder.DeltaTimes.Add(deltaTime);
			recorder.Loops.Add(loop);
			return recorder.DeltaTimes.Count < NumTicksToRun;
		});

		AssertLoopWasRunAndDisposed(recorder);
		Assert.AreEqual(Enumerable.Repeat(new ApplicationLoop(TestHandle, _impl), NumTicksToRun), recorder.Loops);
		_impl.DidNotReceive().GetInputStateProvider(Arg.Any<ResourceHandle<ApplicationLoop>>());
	}

	[Test]
	public void DesktopLoopShouldPassLoopToFunctionPointerCallback() {
		var recorder = new TickRecorder();
		_builder.StartDesktopLoop(&RecordTick, recorder);

		AssertLoopWasRunAndDisposed(recorder);
		Assert.AreEqual(Enumerable.Repeat(new ApplicationLoop(TestHandle, _impl), NumTicksToRun), recorder.Loops);
		_impl.DidNotReceive().GetInputStateProvider(Arg.Any<ResourceHandle<ApplicationLoop>>());

		static bool RecordTick(TimeSpan deltaTime, ApplicationLoop loop, TickRecorder recorder) {
			recorder.DeltaTimes.Add(deltaTime);
			recorder.Loops.Add(loop);
			return recorder.DeltaTimes.Count < NumTicksToRun;
		}
	}

	[Test]
	public void DesktopLoopShouldForwardFrameRateCapAndName() {
		_builder.StartDesktopLoop((_, _) => false, 144, "Test Loop");
		Assert.AreEqual(144, _stubBuilder.LastFrameRateCapHz);
		Assert.AreEqual("Test Loop", _stubBuilder.LastName);

		_builder.StartDesktopLoop((_, _) => false);
		Assert.AreEqual(null, _stubBuilder.LastFrameRateCapHz);
		Assert.AreEqual("", _stubBuilder.LastName);
	}

	[Test]
	public void DesktopLoopShouldBeDisposedWhenCallbackThrows() {
		Assert.Throws<InvalidOperationException>(() => _builder.StartDesktopLoop((TimeSpan _, ApplicationLoop _) => throw new InvalidOperationException()));
		_impl.Received(1).Dispose(TestHandle);
	}

	[Test]
	public void DesktopLoopShouldRejectNullCallbacks() {
		Assert.Throws<ArgumentNullException>(() => _builder.StartDesktopLoop((Func<TimeSpan, bool>) null!));
		Assert.Throws<ArgumentNullException>(() => _builder.StartDesktopLoop((Func<TimeSpan, ApplicationLoop, bool>) null!));
		Assert.Throws<ArgumentNullException>(() => _builder.StartDesktopLoop((delegate* managed<TimeSpan, int, bool>) null, 0));
		Assert.Throws<ArgumentNullException>(() => _builder.StartDesktopLoop((delegate* managed<TimeSpan, ApplicationLoop, int, bool>) null, 0));
		Assert.AreEqual(0, _stubBuilder.NumLoopsCreated);
	}
}
