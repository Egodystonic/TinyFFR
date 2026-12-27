using System.Threading;
using System.Threading.Tasks;
using Egodystonic.TinyFFR.Environment.Input;
using NSubstitute;

namespace Egodystonic.TinyFFR.Environment;

[TestFixture]
class UiLoopTaskRunnerTest {
	sealed class QueueingSyncContext : SynchronizationContext {
		readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();
		public int NumQueued => _queue.Count;
		public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));
		public void RunQueued() {
			while (_queue.TryDequeue(out var item)) item.Callback(item.State);
		}
	}

	sealed class CountingDisposable : IDisposable {
		public Thread? DisposingThread { get; private set; }
		public int NumDisposals { get; private set; }
		public bool IsDisposed => NumDisposals > 0;
		public void Dispose() {
			NumDisposals++;
			DisposingThread = Thread.CurrentThread;
		}
	}

	static readonly TimeSpan TestDeltaTime = TimeSpan.FromMilliseconds(16d);
	SynchronizationContext? _previousSyncContext;
	QueueingSyncContext _syncContext = null!;
	CountingDisposable _loop = null!;
	CancellationTokenSource _tokenSource = null!;

	[SetUp]
	public void SetUpTest() {
		_previousSyncContext = SynchronizationContext.Current;
		_syncContext = new QueueingSyncContext();
		SynchronizationContext.SetSynchronizationContext(_syncContext);
		_loop = new CountingDisposable();
		_tokenSource = new CancellationTokenSource();
	}

	[TearDown]
	public void TearDownTest() {
		SynchronizationContext.SetSynchronizationContext(_previousSyncContext);
		_tokenSource.Dispose();
		var numDisposals = _loop.NumDisposals;
		_loop.Dispose();
		Assert.LessOrEqual(numDisposals, 1);
	}

	void CancelFromOtherThread() {
		var thread = new Thread(_tokenSource.Cancel);
		thread.Start();
		thread.Join();
	}

	[Test]
	public void ShouldForwardTicksUntilCancelled() {
		var input = Substitute.For<ILatestInputRetriever>();
		var ticks = new List<TimeSpan>();
		var inputs = new List<ILatestInputRetriever>();

		var runner = new UiLoopTaskRunner(ticks.Add, _tokenSource.Token);
		var task = runner.RunUntilStoppedAsync(_loop);
		runner.Tick(TestDeltaTime);
		runner.Tick(TestDeltaTime * 2d);
		Assert.IsTrue(ticks.SequenceEqual([TestDeltaTime, TestDeltaTime * 2d]));

		var inputRunner = new UiLoopTaskRunner((_, i) => inputs.Add(i), CancellationToken.None);
		var inputTask = inputRunner.RunUntilStoppedAsync(new CountingDisposable());
		inputRunner.Tick(TestDeltaTime, input);
		Assert.AreSame(input, inputs.Single());

		Assert.IsFalse(task.IsCompleted);
		Assert.IsFalse(inputTask.IsCompleted);
		Assert.IsFalse(_loop.IsDisposed);
	}

	[Test]
	public void ShouldStopImmediatelyWhenCancelledOnUiThread() {
		var numTicks = 0;
		var runner = new UiLoopTaskRunner(_ => ++numTicks, _tokenSource.Token);
		var task = runner.RunUntilStoppedAsync(_loop);

		_tokenSource.Cancel();
		Assert.IsTrue(task.IsCompletedSuccessfully);
		Assert.IsTrue(_loop.IsDisposed);

		runner.Tick(TestDeltaTime);
		Assert.AreEqual(0, numTicks);
	}

	[Test]
	public void ShouldStopOnUiThreadWhenCancelledFromOtherThread() {
		var runner = new UiLoopTaskRunner(_ => { }, _tokenSource.Token);
		var task = runner.RunUntilStoppedAsync(_loop);

		CancelFromOtherThread();
		Assert.IsFalse(_loop.IsDisposed);
		Assert.IsFalse(task.IsCompleted);
		Assert.AreEqual(1, _syncContext.NumQueued);

		_syncContext.RunQueued();
		Assert.AreSame(Thread.CurrentThread, _loop.DisposingThread);
		Assert.IsTrue(task.IsCompletedSuccessfully);
	}

	[Test]
	public void ShouldNotInvokeCallbackAfterCancellationFromOtherThread() {
		var numTicks = 0;
		var runner = new UiLoopTaskRunner(_ => ++numTicks, _tokenSource.Token);
		var task = runner.RunUntilStoppedAsync(_loop);

		CancelFromOtherThread();
		runner.Tick(TestDeltaTime);
		Assert.AreEqual(0, numTicks);
		Assert.IsTrue(_loop.IsDisposed);
		Assert.IsTrue(task.IsCompletedSuccessfully);
		Assert.DoesNotThrow(_syncContext.RunQueued);
	}

	[Test]
	public void ShouldStopOnNextTickWhenThereIsNoSyncContext() {
		SynchronizationContext.SetSynchronizationContext(null);
		var runner = new UiLoopTaskRunner(_ => { }, _tokenSource.Token);
		var task = runner.RunUntilStoppedAsync(_loop);

		CancelFromOtherThread();
		Assert.IsFalse(_loop.IsDisposed);
		runner.Tick(TestDeltaTime);
		Assert.AreSame(Thread.CurrentThread, _loop.DisposingThread);
		Assert.IsTrue(task.IsCompletedSuccessfully);
	}

	[Test]
	public void ShouldCompleteStraightAwayWhenTokenIsAlreadyCancelled() {
		_tokenSource.Cancel();
		var task = new UiLoopTaskRunner(_ => { }, _tokenSource.Token).RunUntilStoppedAsync(_loop);
		Assert.IsTrue(task.IsCompletedSuccessfully);
		Assert.IsTrue(_loop.IsDisposed);
	}

	[Test]
	public void ShouldStopAndFaultTaskWhenCallbackThrows() {
		var exception = new InvalidOperationException();
		var runner = new UiLoopTaskRunner(_ => throw exception, _tokenSource.Token);
		var task = runner.RunUntilStoppedAsync(_loop);

		Assert.DoesNotThrow(() => runner.Tick(TestDeltaTime));
		Assert.IsTrue(_loop.IsDisposed);
		Assert.IsTrue(task.IsFaulted);
		Assert.AreSame(exception, task.Exception!.InnerException);
		Assert.DoesNotThrow(_tokenSource.Cancel);
	}

	[Test]
	public void ShouldAllowCancellationFromWithinCallback() {
		var runner = new UiLoopTaskRunner(_ => _tokenSource.Cancel(), _tokenSource.Token);
		var task = runner.RunUntilStoppedAsync(_loop);
		runner.Tick(TestDeltaTime);
		Assert.IsTrue(_loop.IsDisposed);
		Assert.IsTrue(task.IsCompletedSuccessfully);
	}

	[Test]
	public void ShouldNotSwallowExceptionsThrownAfterCancellation() {
		var runner = new UiLoopTaskRunner(_ => {
			_tokenSource.Cancel();
			throw new InvalidOperationException();
		}, _tokenSource.Token);
		var task = runner.RunUntilStoppedAsync(_loop);
		Assert.Throws<InvalidOperationException>(() => runner.Tick(TestDeltaTime));
		Assert.IsTrue(task.IsCompletedSuccessfully);
	}
}
