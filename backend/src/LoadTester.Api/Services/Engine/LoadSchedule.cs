namespace LoadTester.Api.Services.Engine;

/// <summary>
/// Open-loop send schedule: a linear ramp from 0 to <c>rate</c> over <c>rampUp</c> seconds,
/// then a constant rate until <c>duration</c>. Requests are sent on this schedule whether
/// or not earlier responses have returned.
/// </summary>
internal sealed class LoadSchedule
{
    private const double Epsilon = 1e-9;
    private readonly double _rate;
    private readonly double _rampUp;
    private readonly double _duration;

    public LoadSchedule(double ratePerSecond, double durationSeconds, double rampUpSeconds)
    {
        _rate = ratePerSecond;
        _duration = durationSeconds;
        _rampUp = Math.Clamp(rampUpSeconds, 0, durationSeconds);
        TotalRequests = (long)Math.Floor(CountAt(durationSeconds) + Epsilon);
    }

    public long TotalRequests { get; }
    public double DurationSeconds => _duration;

    /// <summary>Instantaneous target rate at time t.</summary>
    public double RateAt(double t)
    {
        if (t <= 0) return _rampUp > 0 ? 0 : _rate;
        if (t < _rampUp) return _rate * t / _rampUp;
        return t > _duration ? 0 : _rate;
    }

    /// <summary>Requests that should have been sent by time t (fractional).</summary>
    public double CountAt(double t)
    {
        t = Math.Clamp(t, 0, _duration);
        if (_rampUp <= 0) return _rate * t;
        if (t <= _rampUp) return _rate * t * t / (2 * _rampUp);
        return _rate * _rampUp / 2 + _rate * (t - _rampUp);
    }

    /// <summary>
    /// Requests due by time t (whole number). Request k (1-based) is due at
    /// <see cref="TimeOf"/>(k - 1), so the first one goes out at t = 0.
    /// </summary>
    public long DueAt(double t) => Math.Min(TotalRequests, (long)Math.Floor(CountAt(t) + Epsilon) + 1);

    /// <summary>The time by which <paramref name="k"/> requests should have been sent. Inverse of <see cref="CountAt"/>.</summary>
    public double TimeOf(long k)
    {
        if (_rampUp <= 0) return k / _rate;
        double rampCount = _rate * _rampUp / 2;
        if (k <= rampCount) return Math.Sqrt(2 * _rampUp * k / _rate);
        return _rampUp + (k - rampCount) / _rate;
    }
}
