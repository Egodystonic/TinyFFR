using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Resources;
using NSubstitute;

namespace Egodystonic.TinyFFR.Environment.Local;

[TestFixture]
unsafe class ILocalApplicationLoopBuilderTest {
	sealed class StubLoopBuilder(IApplicationLoopImplProvider impl) : ILocalApplicationLoopBuilder {
		public int NumLoopsCreated { get; private set; }
		public int? LastFrameRateCapHz { get; private set; }
		public string? LastName { get; private set; }
		public bool? LastPumpSetting { get; private set; }

		public ApplicationLoop CreateLoop(in LocalApplicationLoopCreationConfig config) {
			NumLoopsCreated++;
			LastFrameRateCapHz = config.FrameRateCapHz;
			LastName = new String(config.Name);
			LastPumpSetting = config.IterationShouldPumpSystemEventQueue;
			return new ApplicationLoop(TestHandle, impl);
		}
	}

	sealed class TickLog {
		public List<TimeSpan> DeltaTimes { get; } = new();
		public List<ILatestInputRetriever> Inputs { get; } = new();
	}

	const int NumTicks = 4;
	const int TestFrameRateCapHz = 72;
	const string TestLoopName = "Test Loop";
	static readonly ResourceHandle<ApplicationLoop> TestHandle = new(1);

	IApplicationLoopImplProvider _impl = null!;
	ILatestInputRetriever _input = null!;
	StubLoopBuilder _stub = null!;
	ILocalApplicationLoopBuilder _builder = null!;
	TickLog _log = null!;
	int _numIterations;
	bool _isDisposed;

	[SetUp]
	public void SetUpTest() {
		_numIterations = 0;
		_isDisposed = false;
		_log = new TickLog();
		_input = Substitute.For<ILatestInputRetriever>();
		_impl = Substitute.For<IApplicationLoopImplProvider>();
		_impl.IsDisposed(Arg.Any<ResourceHandle<ApplicationLoop>>()).Returns(_ => _isDisposed);
		_impl.When(x => x.Dispose(Arg.Any<ResourceHandle<ApplicationLoop>>())).Do(_ => _isDisposed = true);
		_impl.GetInputStateProvider(Arg.Any<ResourceHandle<ApplicationLoop>>()).Returns(_input);
		_impl.IterateOnce(Arg.Any<ResourceHandle<ApplicationLoop>>(), Arg.Any<bool>()).Returns(_ => TimeSpan.FromMilliseconds(++_numIterations));
		_stub = new StubLoopBuilder(_impl);
		_builder = _stub;
	}

	static bool TickWithContext(TimeSpan deltaTime, TickLog log) {
		log.DeltaTimes.Add(deltaTime);
		return log.DeltaTimes.Count < NumTicks;
	}
	static bool TickWithInputAndContext(TimeSpan deltaTime, ILatestInputRetriever input, TickLog log) {
		log.Inputs.Add(input);
		return TickWithContext(deltaTime, log);
	}
	static bool ThrowingTick(TimeSpan deltaTime, TickLog log) => throw new InvalidOperationException();

	void AssertCompletedLoop(bool expectInput) {
		Assert.IsTrue(_log.DeltaTimes.SequenceEqual(Enumerable.Range(1, NumTicks).Select(i => TimeSpan.FromMilliseconds(i))));
		Assert.AreEqual(NumTicks, _numIterations);
		Assert.AreEqual(expectInput ? NumTicks : 0, _log.Inputs.Count);
		Assert.IsTrue(_log.Inputs.All(i => ReferenceEquals(i, _input)));
		Assert.AreEqual(1, _stub.NumLoopsCreated);
		Assert.AreEqual(TestFrameRateCapHz, _stub.LastFrameRateCapHz);
		Assert.AreEqual(TestLoopName, _stub.LastName);
		Assert.AreEqual(null, _stub.LastPumpSetting);
		Assert.IsTrue(_isDisposed);
	}

	[Test]
	public void StartDesktopLoopShouldTickUntilCallbackReturnsFalse() {
		_builder.StartDesktopLoop(deltaTime => TickWithContext(deltaTime, _log), TestFrameRateCapHz, TestLoopName);
		AssertCompletedLoop(expectInput: false);
	}

	[Test]
	public void StartDesktopLoopShouldSupplyInputToCallback() {
		_builder.StartDesktopLoop((deltaTime, input) => TickWithInputAndContext(deltaTime, input, _log), TestFrameRateCapHz, TestLoopName);
		AssertCompletedLoop(expectInput: true);
	}

	[Test]
	public void StartDesktopLoopShouldSupplyContextToFunctionPointerCallback() {
		_builder.StartDesktopLoop(&TickWithContext, _log, TestFrameRateCapHz, TestLoopName);
		AssertCompletedLoop(expectInput: false);
	}

	[Test]
	public void StartDesktopLoopShouldSupplyInputAndContextToFunctionPointerCallback() {
		_builder.StartDesktopLoop(&TickWithInputAndContext, _log, TestFrameRateCapHz, TestLoopName);
		AssertCompletedLoop(expectInput: true);
	}

	[Test]
	public void StartDesktopLoopShouldOnlyRequireInputWhenCallbackUsesIt() {
		_impl.GetInputStateProvider(Arg.Any<ResourceHandle<ApplicationLoop>>()).Returns(_ => throw new InvalidOperationException());

		Assert.DoesNotThrow(() => _builder.StartDesktopLoop(_ => false));
		_isDisposed = false;
		Assert.DoesNotThrow(() => _builder.StartDesktopLoop(&TickWithContext, _log));
		_isDisposed = false;
		Assert.Throws<InvalidOperationException>(() => _builder.StartDesktopLoop((_, _) => false));
		Assert.IsTrue(_isDisposed);
		_isDisposed = false;
		Assert.Throws<InvalidOperationException>(() => _builder.StartDesktopLoop(&TickWithInputAndContext, _log));
		Assert.IsTrue(_isDisposed);
	}

	[Test]
	public void StartDesktopLoopShouldDisposeLoopAndRethrowWhenCallbackThrows() {
		Assert.Throws<InvalidOperationException>(() => _builder.StartDesktopLoop(deltaTime => ThrowingTick(deltaTime, _log)));
		Assert.IsTrue(_isDisposed);
		_isDisposed = false;
		Assert.Throws<InvalidOperationException>(() => _builder.StartDesktopLoop(&ThrowingTick, _log));
		Assert.IsTrue(_isDisposed);
	}

	[Test]
	public void StartDesktopLoopShouldRejectNullCallbacksWithoutCreatingALoop() {
		Assert.Throws<ArgumentNullException>(() => _builder.StartDesktopLoop((Func<TimeSpan, bool>) null!));
		Assert.Throws<ArgumentNullException>(() => _builder.StartDesktopLoop((Func<TimeSpan, ILatestInputRetriever, bool>) null!));
		Assert.Throws<ArgumentNullException>(() => _builder.StartDesktopLoop((delegate* managed<TimeSpan, TickLog, bool>) null, _log));
		Assert.Throws<ArgumentNullException>(() => _builder.StartDesktopLoop((delegate* managed<TimeSpan, ILatestInputRetriever, TickLog, bool>) null, _log));
		Assert.AreEqual(0, _stub.NumLoopsCreated);
	}
}
