using System.Diagnostics;

namespace DiskScope.Scanning;

/// <summary>
/// Çalışan bir taramayı duraklatıp devam ettirmek için kullanılır.
/// Duraklatılan sürede geçen zaman taramanın "geçen süre"sine eklenmez.
/// </summary>
public sealed class ScanPauseToken
{
    private readonly ManualResetEventSlim _gate = new(true);
    private readonly object _lock = new();

    private bool _paused;
    private long _pausedSince;
    private long _pausedTicks;

    public bool IsPaused
    {
        get
        {
            lock (_lock)
            {
                return _paused;
            }
        }
    }

    /// <summary>Şimdiye kadar duraklatılarak geçen toplam süre (şu an duraklatılmışsa o da dahildir).</summary>
    public TimeSpan TotalPaused
    {
        get
        {
            lock (_lock)
            {
                var ticks = _pausedTicks;

                if (_paused)
                {
                    ticks += Stopwatch.GetTimestamp() - _pausedSince;
                }

                return TimeSpan.FromSeconds(ticks / (double)Stopwatch.Frequency);
            }
        }
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (_paused)
            {
                return;
            }

            _paused = true;
            _pausedSince = Stopwatch.GetTimestamp();
            _gate.Reset();
        }
    }

    public void Resume()
    {
        lock (_lock)
        {
            if (!_paused)
            {
                return;
            }

            _pausedTicks += Stopwatch.GetTimestamp() - _pausedSince;
            _paused = false;
            _gate.Set();
        }
    }

    /// <summary>Duraklatılmışsa devam ettirilene (veya iptal edilene) kadar bekler.</summary>
    internal void WaitIfPaused(CancellationToken cancellationToken) => _gate.Wait(cancellationToken);
}
