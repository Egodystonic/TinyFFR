using System.Diagnostics;

namespace Egodystonic.TinyFFR;

[TestFixture]
class MiscExtensionsTest {
	const float TestTolerance = 0.001f;

	[Test]
	public void ShouldCorrectlyConvertTimeSpanToDeltaTime() {
		AssertToleranceEquals(1f, TimeSpan.FromSeconds(1).AsDeltaTime(), TestTolerance);
		AssertToleranceEquals(0.016f, TimeSpan.FromMilliseconds(16).AsDeltaTime(), TestTolerance);
		AssertToleranceEquals(60f, TimeSpan.FromMinutes(1).AsDeltaTime(), TestTolerance);
		AssertToleranceEquals(0f, TimeSpan.Zero.AsDeltaTime(), TestTolerance);
		AssertToleranceEquals(0.5f, TimeSpan.FromSeconds(0.5).AsDeltaTime(), TestTolerance);
		AssertToleranceEquals(-1.0f, TimeSpan.FromSeconds(-1).AsDeltaTime(), TestTolerance);
	}

	[Test]
	public void ShouldCorrectlyConvertTimeSpanToStopwatchTicks() {
		foreach (var duration in new[] { TimeSpan.Zero, TimeSpan.FromMilliseconds(1d), TimeSpan.FromSeconds(1d) / 60d, TimeSpan.FromSeconds(1d) / 144d, TimeSpan.FromHours(1d) }) {
			Assert.AreEqual(duration.Ticks, Stopwatch.GetElapsedTime(0L, duration.ToStopwatchTicks()).Ticks, 1L);
		}
		
		var converted = TimeSpan.MaxValue.ToStopwatchTicks();
		Assert.Greater(converted, 0L);
		Assert.Greater(Stopwatch.GetTimestamp() + converted, Stopwatch.GetTimestamp());
	}
}
