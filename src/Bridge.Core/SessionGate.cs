namespace Bridge.Core;

[Flags]
public enum Permission { None=0, Diagnostics=1, Screen=2, Input=4, Files=8, Terminal=16, Adb=32 }

// A lease is granted only by the local UI, never by an incoming action.
public sealed class SessionGate(TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly object sync = new();
    private Permission allowed;
    private long started;
    private TimeSpan ttl;
    private bool active;
    private bool gaming;
    private const Permission Known = Permission.Diagnostics | Permission.Screen | Permission.Input | Permission.Files | Permission.Terminal | Permission.Adb;
    public void GrantLocal(Permission permissions, TimeSpan duration)
    {
        if ((permissions & ~Known) != 0 || permissions == Permission.None || duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(15))
            throw new ArgumentOutOfRangeException(nameof(permissions));
        lock (sync) { if(gaming && (permissions & ~Permission.Diagnostics)!=0) throw new InvalidOperationException("Permission forbidden in gaming mode"); allowed=permissions; started=time.GetTimestamp(); ttl=duration; active=true; }
    }
    public void Stop() { lock(sync) { active=false; allowed=Permission.None; } }
    public void SetGaming(bool value) { lock(sync) { gaming=value; if(value) { active=false; allowed=Permission.None; } } }
    public bool Allows(Permission required)
    {
        lock(sync) {
            if (!active || time.GetElapsedTime(started) >= ttl) { active=false; allowed=Permission.None; return false; }
            return required != Permission.None && (required & ~Known)==0 && (allowed & required)==required && (!gaming || (required & ~Permission.Diagnostics)==0);
        }
    }
}
