using System.Collections.Concurrent;

namespace YoussefAcademy.Api.Services;

public record LimitRule(int Max, TimeSpan Window, TimeSpan? Lock = null);

public class RateStore
{
    private sealed class Rec { public List<DateTime> Hits = new(); public DateTime? LockedUntil; }
    private readonly ConcurrentDictionary<string, Rec> _map = new();

    public (bool ok, int retryAfter) Hit(string key, LimitRule rule)
    {
        var rec = _map.GetOrAdd(key, _ => new Rec());
        lock (rec)
        {
            var now = DateTime.UtcNow;
            if (rec.LockedUntil is { } until && until > now)
                return (false, (int)Math.Ceiling((until - now).TotalSeconds));
            rec.Hits.RemoveAll(t => now - t > rule.Window);
            if (rec.Hits.Count >= rule.Max)
            {
                if (rule.Lock is { } lk) { rec.LockedUntil = now + lk; return (false, (int)lk.TotalSeconds); }
                return (false, (int)Math.Ceiling((rule.Window - (now - rec.Hits[0])).TotalSeconds));
            }
            rec.Hits.Add(now);
            return (true, 0);
        }
    }

    public (bool ok, int retryAfter) Peek(string key, LimitRule rule)
    {
        if (!_map.TryGetValue(key, out var rec)) return (true, 0);
        lock (rec)
        {
            var now = DateTime.UtcNow;
            if (rec.LockedUntil is { } until && until > now) return (false, (int)Math.Ceiling((until - now).TotalSeconds));
            rec.Hits.RemoveAll(t => now - t > rule.Window);
            return rec.Hits.Count >= rule.Max ? (false, (int)Math.Ceiling((rule.Window - (now - rec.Hits[0])).TotalSeconds)) : (true, 0);
        }
    }
}

public static class Limits
{
    public static readonly LimitRule OtpPerPhone = new(5, TimeSpan.FromMinutes(10));
    public static readonly LimitRule OtpPerPhoneDaily = new(10, TimeSpan.FromHours(24));
    public static readonly LimitRule OtpPerIp = new(20, TimeSpan.FromMinutes(10));
    public static readonly LimitRule SignInFails = new(5, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(5));
    public static readonly LimitRule RedeemPerStudent = new(10, TimeSpan.FromHours(1));
}
