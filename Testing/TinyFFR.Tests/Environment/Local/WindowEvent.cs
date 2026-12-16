// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Environment.Input.Local;
using Egodystonic.TinyFFR.Factory.Local;

namespace Egodystonic.TinyFFR.Environment.Local;

[TestFixture]
class WindowEventTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	[Test]
	public void EventTypeValuesShouldMatchNativeConstants() {
		Assert.AreEqual(0, (int) WindowEventType.Other);
		Assert.AreEqual(1, (int) WindowEventType.Shown);
		Assert.AreEqual(2, (int) WindowEventType.Hidden);
		Assert.AreEqual(3, (int) WindowEventType.Moved);
		Assert.AreEqual(4, (int) WindowEventType.Resized);
		Assert.AreEqual(5, (int) WindowEventType.Minimized);
		Assert.AreEqual(6, (int) WindowEventType.Maximized);
		Assert.AreEqual(7, (int) WindowEventType.Restored);
		Assert.AreEqual(8, (int) WindowEventType.MouseEntered);
		Assert.AreEqual(9, (int) WindowEventType.MouseLeft);
		Assert.AreEqual(10, (int) WindowEventType.FocusGained);
		Assert.AreEqual(11, (int) WindowEventType.FocusLost);
		Assert.AreEqual(12, (int) WindowEventType.CloseRequested);
		Assert.AreEqual(13, (int) WindowEventType.DisplayChanged);
		Assert.AreEqual(14, Enum.GetValues<WindowEventType>().Length);
	}

	[Test]
	public void DefaultValueShouldHaveOtherTypeAndNoPayload() {
		var e = default(WindowEvent);
		Assert.AreEqual(WindowEventType.Other, e.Type);
		Assert.AreEqual(new WindowEvent(WindowEventType.Other), e);
	}

	[Test]
	public void PayloadConstructorsShouldOnlySetMembersRelevantToTheirType() {
		var move = new WindowEvent(newPosition: (10, 20));
		Assert.AreEqual(WindowEventType.Moved, move.Type);
		Assert.AreEqual(new XYPair<int>(10, 20), move.NewPosition);
		Assert.AreEqual(XYPair<int>.Zero, move.NewSize);
		Assert.AreEqual(XYPair<int>.Zero, move.NewLogicalSize);
		Assert.AreEqual(XYPair<int>.Zero, move.NewViewportDimensions);

		var resize = new WindowEvent(newSize: (800, 600), newLogicalSize: (400, 300), newViewportDimensions: (801, 601));
		Assert.AreEqual(WindowEventType.Resized, resize.Type);
		Assert.AreEqual(XYPair<int>.Zero, resize.NewPosition);
		Assert.AreEqual(new XYPair<int>(800, 600), resize.NewSize);
		Assert.AreEqual(new XYPair<int>(400, 300), resize.NewLogicalSize);
		Assert.AreEqual(new XYPair<int>(801, 601), resize.NewViewportDimensions);

		foreach (var type in Enum.GetValues<WindowEventType>()) {
			if (type is WindowEventType.Moved or WindowEventType.Resized) continue;
			var e = new WindowEvent(type);
			Assert.AreEqual(type, e.Type);
			Assert.AreEqual(XYPair<int>.Zero, e.NewPosition);
			Assert.AreEqual(XYPair<int>.Zero, e.NewSize);
			Assert.AreEqual(XYPair<int>.Zero, e.NewLogicalSize);
			Assert.AreEqual(XYPair<int>.Zero, e.NewViewportDimensions);
		}
	}

	[Test]
	public void FullConstructorShouldSetEveryMember() {
		var e = new WindowEvent(WindowEventType.Resized, (1, 2), (3, 4), (5, 6), (7, 8));
		Assert.AreEqual(WindowEventType.Resized, e.Type);
		Assert.AreEqual(new XYPair<int>(1, 2), e.NewPosition);
		Assert.AreEqual(new XYPair<int>(3, 4), e.NewSize);
		Assert.AreEqual(new XYPair<int>(5, 6), e.NewLogicalSize);
		Assert.AreEqual(new XYPair<int>(7, 8), e.NewViewportDimensions);

		Assert.AreEqual(new WindowEvent(WindowEventType.Moved, (1, 2), default, default, default), new WindowEvent(newPosition: (1, 2)));
		Assert.AreEqual(new WindowEvent(WindowEventType.Resized, default, (3, 4), (5, 6), (7, 8)), new WindowEvent((3, 4), (5, 6), (7, 8)));
	}

	[Test]
	public void ShouldImplementValueEquality() {
		Assert.AreEqual(new WindowEvent(newPosition: (1, 2)), new WindowEvent(newPosition: (1, 2)));
		Assert.AreNotEqual(new WindowEvent(newPosition: (1, 2)), new WindowEvent(newPosition: (2, 1)));
		Assert.AreNotEqual(new WindowEvent(WindowEventType.FocusGained), new WindowEvent(WindowEventType.FocusLost));
	}

	[Test]
	public void ToStringShouldDescribePayloadForMovesAndResizes() {
		StringAssert.Contains(new XYPair<int>(10, 20).ToString(), new WindowEvent(newPosition: (10, 20)).ToString());
		StringAssert.Contains(new XYPair<int>(801, 601).ToString(), new WindowEvent((800, 600), (400, 300), (801, 601)).ToString());
		Assert.AreEqual(nameof(WindowEventType.FocusLost), new WindowEvent(WindowEventType.FocusLost).ToString());
	}

	[Test]
	public void DispatchShouldIgnoreEventsForWindowsThatDoNotExist() {
		using var factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true });
		var builder = (LocalWindowBuilder) factory.WindowBuilder;
		var events = new[] {
			new RawLocalWindowEvent((UIntPtr) 0x1234, (int) WindowEventType.Resized),
			new RawLocalWindowEvent((UIntPtr) 0x1234, 999),
			new RawLocalWindowEvent(UIntPtr.Zero, (int) WindowEventType.CloseRequested)
		};
		Assert.DoesNotThrow(() => builder.HandleNewWindowEvents(events));
	}
}
