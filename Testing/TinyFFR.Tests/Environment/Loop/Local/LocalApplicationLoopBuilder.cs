// Created on 2026-12-07 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Diagnostics;

namespace Egodystonic.TinyFFR.Environment.Local;

[TestFixture]
class LocalApplicationLoopBuilderTest {
	const long PreviousScheduledStart = 1_000_000_000L;
	const long Interval = 16_667L;

	[Test]
	public void ShouldScheduleOnTimeIterationsExactlyOneIntervalApart() {
		var start = PreviousScheduledStart + Interval;
		Assert.AreEqual(start, LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(PreviousScheduledStart, Interval, start));
	}

	[Test]
	public void ShouldCarryLatenessOfUpToOneIntervalIntoTheSchedule() {
		var scheduledStart = PreviousScheduledStart + Interval;
		Assert.AreEqual(scheduledStart, LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(PreviousScheduledStart, Interval, scheduledStart + 1L));
		Assert.AreEqual(scheduledStart, LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(PreviousScheduledStart, Interval, scheduledStart + Interval / 2L));
		Assert.AreEqual(scheduledStart, LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(PreviousScheduledStart, Interval, scheduledStart + Interval));
	}

	[Test]
	public void ShouldCarryAtMostOneIntervalOfLatenessWhenFurtherBehind() {
		var scheduledStart = PreviousScheduledStart + Interval;
		foreach (var start in new[] { scheduledStart + Interval + 1L, scheduledStart + Interval * 10L }) {
			var nextIterationDue = LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(PreviousScheduledStart, Interval, start) + Interval;
			Assert.AreEqual(start, nextIterationDue);
		}
	}

	[Test]
	public void ShouldScheduleFromActualStartWhenUncapped() {
		Assert.AreEqual(PreviousScheduledStart + 123L, LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(PreviousScheduledStart, 0L, PreviousScheduledStart + 123L));
		Assert.AreEqual(PreviousScheduledStart, LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(PreviousScheduledStart, 0L, PreviousScheduledStart));
	}

	[Test]
	public void ShouldHoldExactAverageRateWhenEveryIterationStartsLate() {
		const int NumIterations = 6000;
		var interval = LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromSeconds(1d) / 60d);
		var maxWakeOvershoot = LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromMilliseconds(1.5d));
		var maxWork = LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromMilliseconds(12d));
		var rng = new Random(1234);

		var scheduledStart = 0L;
		var now = 0L;
		var firstStart = 0L;
		var lastStart = 0L;
		var minInterval = Int64.MaxValue;
		for (var i = 0; i <= NumIterations; ++i) {
			var start = Math.Max(now, scheduledStart + interval) + rng.NextInt64(maxWakeOvershoot);
			if (i == 0) firstStart = start;
			else minInterval = Math.Min(minInterval, start - lastStart);
			lastStart = start;
			scheduledStart = LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(scheduledStart, interval, start);
			now = start + rng.NextInt64(maxWork);
		}

		var averageInterval = (lastStart - firstStart) / (double) NumIterations;
		Assert.AreEqual(interval, averageInterval, interval * 0.0001d);
		Assert.GreaterOrEqual(minInterval, interval - maxWakeOvershoot);
	}

	[Test]
	public void ShouldAllowOnlyOneCatchUpIterationAfterAStall() {
		var interval = LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromSeconds(1d) / 60d);
		var stalledStart = PreviousScheduledStart + interval * 30L;
		var catchUpStart = stalledStart + interval / 10L;

		var scheduledStart = LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(PreviousScheduledStart, interval, stalledStart);
		Assert.LessOrEqual(scheduledStart + interval, catchUpStart);
		scheduledStart = LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(scheduledStart, interval, catchUpStart);

		Assert.AreEqual(stalledStart + interval, scheduledStart + interval);
	}

	[TestCase(59.94d, 60d, 59.94d)]
	[TestCase(60d, 60d, 60d)]
	[TestCase(60.05d, 60d, 60d)]
	[TestCase(164.8d, 165d, 164.8d)]
	[TestCase(165d, 60d, 60d)]
	[TestCase(144d, 60d, 60d)]
	[TestCase(60d, 30d, 30d)]
	[TestCase(50d, 60d, 50d)]
	public void ShouldTickAtTheLowerOfPollRateAndCapWhenPolledWithJitter(double pollRateHz, double capHz, double expectedTickRateHz) {
		const int NumPolls = 20_000;
		var pollInterval = TimeSpan.FromSeconds(1d) / pollRateHz;
		var interval = LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromSeconds(1d) / capHz);
		var maxJitter = LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromMilliseconds(0.5d));
		var tickedPolls = SimulatePolledTicks(interval, i => LocalApplicationLoopBuilder.ConvertToStopwatchTicks(pollInterval * i), maxJitter, NumPolls);

		var tickRateHz = tickedPolls.Count / (pollInterval * NumPolls).TotalSeconds;
		Assert.AreEqual(expectedTickRateHz, tickRateHz, expectedTickRateHz * 0.002d);
	}

	[TestCase(60d, 1)]
	[TestCase(30d, 2)]
	[TestCase(60d, 2)]
	[TestCase(72d, 2)]
	[TestCase(60d, 3)]
	[TestCase(60d, 4)]
	[TestCase(10d, 6)]
	[TestCase(30d, 8)]
	[TestCase(60d, 8)]
	[TestCase(12d, 20)]
	public void ShouldTickEvenlyWhenPolledAtAWholeMultipleOfTheCapWithJitter(double capHz, int pollsPerTick) {
		var interval = LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromSeconds(1d) / capHz);
		var tickedPolls = SimulatePolledTicks(interval, i => interval * i / pollsPerTick, interval / pollsPerTick / 8L, 20_000);

		Assert.Greater(tickedPolls.Count, 100);
		for (var i = 1; i < tickedPolls.Count; ++i) {
			Assert.AreEqual(pollsPerTick, tickedPolls[i] - tickedPolls[i - 1]);
		}
	}

	[Test]
	public void PolledIterationShouldBeDueAtOrAfterItsScheduledStart() {
		var nextScheduledStart = PreviousScheduledStart + Interval;
		foreach (var smoothedPollInterval in new[] { 0L, Interval / 4L, Interval * 50L }) {
			Assert.IsTrue(LocalApplicationLoopBuilder.IsPolledIterationDue(nextScheduledStart, Interval, smoothedPollInterval, nextScheduledStart));
			Assert.IsTrue(LocalApplicationLoopBuilder.IsPolledIterationDue(nextScheduledStart, Interval, smoothedPollInterval, nextScheduledStart + Interval * 3L));
		}
	}

	[Test]
	public void PolledIterationShouldBeDueWithinHalfASmoothedPollIntervalOfItsScheduledStart() {
		var nextScheduledStart = PreviousScheduledStart + Interval;
		var smoothedPollInterval = Interval / 4L;
		var earliestDuePoll = nextScheduledStart - smoothedPollInterval / 2L;

		Assert.IsTrue(LocalApplicationLoopBuilder.IsPolledIterationDue(nextScheduledStart, Interval, smoothedPollInterval, earliestDuePoll));
		Assert.IsFalse(LocalApplicationLoopBuilder.IsPolledIterationDue(nextScheduledStart, Interval, smoothedPollInterval, earliestDuePoll - 1L));
		Assert.IsFalse(LocalApplicationLoopBuilder.IsPolledIterationDue(nextScheduledStart, Interval, 0L, nextScheduledStart - 1L));
	}

	[Test]
	public void PolledIterationShouldNeverBeDueMoreThanHalfAnIntervalEarly() {
		var nextScheduledStart = PreviousScheduledStart + Interval;
		var halfAnIntervalEarly = nextScheduledStart - Interval / 2L;

		Assert.IsTrue(LocalApplicationLoopBuilder.IsPolledIterationDue(nextScheduledStart, Interval, Interval * 100L, halfAnIntervalEarly));
		Assert.IsFalse(LocalApplicationLoopBuilder.IsPolledIterationDue(nextScheduledStart, Interval, Interval * 100L, halfAnIntervalEarly - 1L));
	}

	[Test]
	public void PolledIterationShouldAlwaysBeDueWhenUncapped() {
		Assert.IsTrue(LocalApplicationLoopBuilder.IsPolledIterationDue(PreviousScheduledStart, 0L, 0L, PreviousScheduledStart));
		Assert.IsTrue(LocalApplicationLoopBuilder.IsPolledIterationDue(PreviousScheduledStart, 0L, Interval, PreviousScheduledStart + 5L));
	}

	[Test]
	public void SmoothedPollIntervalShouldStartFromTheFirstPollInterval() {
		var pollInterval = Interval / 3L;
		Assert.AreEqual(pollInterval, LocalApplicationLoopBuilder.CalculateSmoothedIterationPollInterval(0L, Interval, PreviousScheduledStart, PreviousScheduledStart + pollInterval));
	}

	[Test]
	public void SmoothedPollIntervalShouldSettleOnTheAveragePollIntervalWhenPollsAreUneven() {
		var smoothedPollInterval = 0L;
		var pollTime = PreviousScheduledStart;
		for (var i = 0; i < 1000; ++i) {
			var nextPollTime = pollTime + (i % 2 == 0 ? Interval / 10L : Interval * 7L / 10L);
			smoothedPollInterval = LocalApplicationLoopBuilder.CalculateSmoothedIterationPollInterval(smoothedPollInterval, Interval, pollTime, nextPollTime);
			pollTime = nextPollTime;
		}

		// ReSharper disable once PossibleLossOfFraction Truncation is deliberate
		Assert.AreEqual(Interval * 4L / 10L, smoothedPollInterval, Interval * 0.05d);
	}

	[Test]
	public void SmoothedPollIntervalShouldLimitEachPollIntervalToTheIterationInterval() {
		var smoothedPollInterval = LocalApplicationLoopBuilder.CalculateSmoothedIterationPollInterval(Interval / 4L, Interval, PreviousScheduledStart, PreviousScheduledStart + Interval * 1000L);
		Assert.AreEqual(Interval / 4L + (Interval - Interval / 4L) / 8L, smoothedPollInterval);
		Assert.AreEqual(Interval, LocalApplicationLoopBuilder.CalculateSmoothedIterationPollInterval(0L, Interval, PreviousScheduledStart, PreviousScheduledStart + Interval * 1000L));
		Assert.AreEqual(0L, LocalApplicationLoopBuilder.CalculateSmoothedIterationPollInterval(0L, 0L, PreviousScheduledStart, PreviousScheduledStart + Interval));
	}

	static List<int> SimulatePolledTicks(long interval, Func<int, long> getNominalPollTime, long maxJitter, int numPolls) {
		var rng = new Random(1234);

		var scheduledStart = 0L;
		var previousPoll = 0L;
		var smoothedPollInterval = 0L;
		var result = new List<int>();
		for (var i = 1; i <= numPolls; ++i) {
			var pollTime = getNominalPollTime(i) + rng.NextInt64(-maxJitter, maxJitter + 1L);
			smoothedPollInterval = LocalApplicationLoopBuilder.CalculateSmoothedIterationPollInterval(smoothedPollInterval, interval, previousPoll, pollTime);
			var isDue = LocalApplicationLoopBuilder.IsPolledIterationDue(scheduledStart + interval, interval, smoothedPollInterval, pollTime);
			previousPoll = pollTime;
			if (!isDue) continue;
			scheduledStart = LocalApplicationLoopBuilder.CalculateIterationScheduledStartTimestamp(scheduledStart, interval, pollTime);
			result.Add(i);
		}
		return result;
	}

	[Test]
	public void ShouldConvertDurationsToStopwatchTicks() {
		foreach (var duration in new[] { TimeSpan.Zero, TimeSpan.FromMilliseconds(1d), TimeSpan.FromSeconds(1d) / 60d, TimeSpan.FromSeconds(1d) / 144d, TimeSpan.FromHours(1d) }) {
			Assert.AreEqual(duration.Ticks, Stopwatch.GetElapsedTime(0L, LocalApplicationLoopBuilder.ConvertToStopwatchTicks(duration)).Ticks, 1L);
		}
	}

	[Test]
	public void ShouldSaturateHugeDurationsWithoutOverflowingTimestamps() {
		var converted = LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.MaxValue);
		Assert.Greater(converted, 0L);
		Assert.Greater(Stopwatch.GetTimestamp() + converted, Stopwatch.GetTimestamp());
	}

	[Test]
	public void WaitUntilTimestampShouldNeverReturnBeforeTarget() {
		foreach (var maxBusyWait in new[] { TimeSpan.Zero, TimeSpan.FromMilliseconds(1d), TimeSpan.FromMilliseconds(5d) }) {
			for (var i = 0; i < 8; ++i) {
				var target = Stopwatch.GetTimestamp() + LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromMilliseconds(2.7d));
				LocalApplicationLoopBuilder.WaitUntilTimestamp(target, maxBusyWait);
				Assert.GreaterOrEqual(Stopwatch.GetTimestamp(), target);
			}
		}
	}

	[Test]
	public void WaitUntilTimestampShouldReturnImmediatelyForPastTargets() {
		var before = Stopwatch.GetTimestamp();
		LocalApplicationLoopBuilder.WaitUntilTimestamp(before - LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromSeconds(1d)), TimeSpan.FromMilliseconds(1d));
		LocalApplicationLoopBuilder.WaitUntilTimestamp(before - LocalApplicationLoopBuilder.ConvertToStopwatchTicks(TimeSpan.FromSeconds(1d)), TimeSpan.Zero);
		Assert.Less(Stopwatch.GetElapsedTime(before), TimeSpan.FromMilliseconds(100d));
	}
}
