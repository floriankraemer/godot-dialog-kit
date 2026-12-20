using System;

namespace DialogKit.Core;

/// <summary>
/// <see cref="IRandomSource"/> backed by <see cref="Random"/>. Pass a seed for a reproducible sequence.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "S2245:Make sure that using this pseudorandom number generator is safe here", Justification = "Dialog variation (random lines/branches) and optional reproducible seeds; no security purpose.")]
public sealed class SystemRandomSource : IRandomSource
{
    private readonly Random _random;

    /// <param name="seed">Optional seed; null gives a non-deterministic sequence.</param>
    public SystemRandomSource(int? seed = null)
    {
        _random = seed is null ? new Random() : new Random(seed.Value);
    }

    /// <inheritdoc />
    public double NextDouble() => _random.NextDouble();
}
