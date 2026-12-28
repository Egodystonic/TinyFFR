// Created on 2026-12-28 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

namespace Egodystonic.TinyFFR;

[AttributeUsage(AttributeTargets.Class)]
sealed class IgnoredOnWebAttribute(string reason) : Attribute {
	public string Reason { get; } = reason;
}
