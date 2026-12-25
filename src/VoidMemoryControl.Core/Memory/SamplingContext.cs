namespace VoidMemoryControl.Core.Memory;

/// <summary>Captured before reading: configured cadence and a boundary generation, never wall-clock identity.</summary>
public readonly record struct SamplingContext(TimeSpan Interval, long Generation);
