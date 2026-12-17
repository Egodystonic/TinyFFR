// Created on 2024-12-09 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using Egodystonic.TinyFFR.Interop;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Egodystonic.TinyFFR.Environment.Input;

[TestFixture]
class KeyboardOrMouseKeyEventTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	[Test]
	public void ShouldBeCorrectStructSize() => AssertStructLayout<KeyboardOrMouseKeyEvent>(8);

	[Test]
	public void ShouldCorrectlyLayOutFields() {
		ReadOnlySpan<KeyboardOrMouseKeyEvent> eSpan = [
			new(KeyboardOrMouseKey.A, true),
			new(KeyboardOrMouseKey.B, false),
		];

		var byteSpan = MemoryMarshal.AsBytes(eSpan);

		Assert.AreEqual(KeyboardOrMouseKey.A, MemoryMarshal.AsRef<KeyboardOrMouseKey>(byteSpan[0..4]));
		Assert.AreEqual(true, (bool) MemoryMarshal.AsRef<InteropBool>(byteSpan[4..8]));
		Assert.AreEqual(KeyboardOrMouseKey.B, MemoryMarshal.AsRef<KeyboardOrMouseKey>(byteSpan[8..12]));
		Assert.AreEqual(false, (bool) MemoryMarshal.AsRef<InteropBool>(byteSpan[12..16]));
		
		eSpan = [
			new(KeyboardOrMouseKey.A, true, isRepeat: true),
			new(KeyboardOrMouseKey.B, true),
		];

		byteSpan = MemoryMarshal.AsBytes(eSpan);

		Assert.AreEqual(true, (bool) MemoryMarshal.AsRef<InteropBool>(byteSpan[4..5]));
		Assert.AreEqual(true, (bool) MemoryMarshal.AsRef<InteropBool>(byteSpan[5..6]));
		Assert.AreEqual(false, (bool) MemoryMarshal.AsRef<InteropBool>(byteSpan[13..14]));
		Assert.IsTrue(eSpan[0].IsRepeat);
		Assert.IsFalse(eSpan[1].IsRepeat);
	}

	[Test]
	public void ShouldTreatRepeatFlagAsPartOfEquality() {
		var press = new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.A, true);
		var repeat = new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.A, true, isRepeat: true);

		Assert.AreEqual(press, new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.A, true, isRepeat: false));
		Assert.AreNotEqual(press, repeat);
		Assert.IsTrue(press != repeat);
		Assert.AreEqual(repeat, new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.A, true, isRepeat: true));
		Assert.AreEqual(repeat.GetHashCode(), new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.A, true, isRepeat: true).GetHashCode());
	}
}