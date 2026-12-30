namespace ScreenAdditions.Core;

/// <summary>Menü içi görünümün bu Windows sürümünde güvenilir çalışıp çalışmadığını izler.</summary>
public sealed class HookHealth(int maxMisses = 3, int maxCrashes = 2)
{
    private int _misses, _crashes;

    public bool ShouldFallBack => _misses >= maxMisses || _crashes >= maxCrashes;

    public void Success() => _misses = 0;
    public void Miss() => _misses++;
    public void Crash() => _crashes++;
    public void Reset() => _misses = _crashes = 0;
}
