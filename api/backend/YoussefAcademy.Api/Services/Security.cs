using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using YoussefAcademy.Api.Data;

namespace YoussefAcademy.Api.Services;

/* ---------- تشفير الباسورد: PBKDF2-SHA256، ٢١٠ ألف دورة، ملح لكل حساب ---------- */
public static class PasswordHasher
{
    private const int Iterations = 210_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"pbkdf2-sha256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    public static bool Verify(string password, string stored)
    {
        var parts = stored.Split('$');
        if (parts.Length != 4) return false;
        if (!int.TryParse(parts[1], out var iters)) return false;
        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iters, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

/* ---------- توكن الجلسة: HMAC-SHA256 على الحِمل ---------- */
public class TokenService
{
    private readonly byte[] _key;
    public TokenService(string secret) { _key = Encoding.UTF8.GetBytes(secret); }

    public string Issue(int accountId, string role, TimeSpan ttl)
    {
        var exp = DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds();
        var payload = $"{accountId}:{role}:{exp}";
        return Base64Url(payload) + "." + Base64Url(Sign(payload));
    }

    public (int accountId, string role)? Read(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 2) return null;
        var payload = Encoding.UTF8.GetString(FromBase64Url(parts[0]));
        var sig = FromBase64Url(parts[1]);
        if (!CryptographicOperations.FixedTimeEquals(sig, Sign(payload))) return null;
        var bits = payload.Split(':');
        if (bits.Length != 3) return null;
        if (!long.TryParse(bits[2], out var exp) || exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;
        return (int.Parse(bits[0]), bits[1]);
    }

    private byte[] Sign(string payload)
    {
        using var h = new HMACSHA256(_key);
        return h.ComputeHash(Encoding.UTF8.GetBytes(payload));
    }

    private static string Base64Url(string s) => Base64Url(Encoding.UTF8.GetBytes(s));
    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] FromBase64Url(string s)
    {
        var t = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(t.PadRight(t.Length + (4 - t.Length % 4) % 4, '='));
    }
}

/* ---------- أكواد التحقق: مخزّنة مشفّرة، تنتهي بعد ٥ دقايق، وتستخدم مرة واحدة ---------- */
public interface IOtpSender
{
    string Channel { get; }
    Task SendAsync(string phone, string code);
}

public class DevOtpSender : IOtpSender
{
    public string Channel => "dev";
    public Task SendAsync(string phone, string code) => Task.CompletedTask;
}

/* واتساب: نفس الشكل، والتنفيذ بيحتاج توكن ورقم واسم قالب معتمد */
public class WhatsAppOtpSender : IOtpSender
{
    private readonly string _token, _phoneId, _template, _lang;
    public WhatsAppOtpSender(string token, string phoneId, string template, string lang)
    { _token = token; _phoneId = phoneId; _template = template; _lang = lang; }
    public string Channel => "whatsapp";

    public async Task SendAsync(string phone, string code)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _token);
        var body = new
        {
            messaging_product = "whatsapp",
            to = phone.TrimStart('+'),
            type = "template",
            template = new
            {
                name = _template,
                language = new { code = _lang },
                components = new object[]
                {
                    new { type = "body", parameters = new[] { new { type = "text", text = code } } },
                    new { type = "button", sub_type = "url", index = "0", parameters = new[] { new { type = "text", text = code } } }
                }
            }
        };
        var res = await http.PostAsJsonAsync($"https://graph.facebook.com/v21.0/{_phoneId}/messages", body);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException("WhatsApp send failed: " + (int)res.StatusCode);
    }
}

public class OtpService
{
    private readonly AppDbContext _db;
    private readonly IOtpSender _sender;
    public OtpService(AppDbContext db, IOtpSender sender) { _db = db; _sender = sender; }

    public static string NewCode() => RandomNumberGenerator.GetInt32(100000, 999999).ToString();

    public static string HashCode(string phone, string code)
    {
        using var h = SHA256.Create();
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(phone + ":" + code)));
    }

    public async Task IssueAsync(string phone)
    {
        var code = NewCode();
        _db.OtpCodes.Add(new OtpCode { Phone = phone, CodeHash = HashCode(phone, code), ExpiresAt = DateTime.UtcNow.AddMinutes(5) });
        await _db.SaveChangesAsync();
        await _sender.SendAsync(phone, code);
        LastCode = _sender.Channel == "dev" ? code : null;   // بيظهر في الرد في وضع التطوير بس
    }

    public string Channel => _sender.Channel;
    public string? LastCode { get; private set; }

    public async Task<bool> VerifyAsync(string phone, string code)
    {
        var row = await _db.OtpCodes.Where(x => x.Phone == phone && x.UsedAt == null)
            .OrderByDescending(x => x.Id).FirstOrDefaultAsync();
        if (row is null || row.ExpiresAt < DateTime.UtcNow) return false;
        if (row.CodeHash != HashCode(phone, code)) return false;
        row.UsedAt = DateTime.UtcNow;              // استخدام واحد
        await _db.SaveChangesAsync();
        return true;
    }
}

/* ---------- توقيع رابط الفيديو: الخادم بس بيملك المفتاح ---------- */
public interface IVideoSigner
{
    string Provider { get; }
    Task<VideoTicket> SignAsync(int lessonId, int studentId, string studentLabel, TimeSpan ttl);
}

public record VideoTicket(string Url, long ExpiresAt, string Watermark);

public class HmacVideoSigner : IVideoSigner
{
    private readonly byte[] _key;
    private readonly string _baseUrl;
    public HmacVideoSigner(string secret, string baseUrl) { _key = Encoding.UTF8.GetBytes(secret); _baseUrl = baseUrl.TrimEnd('/'); }
    public string Provider => "local-hmac";

    public Task<VideoTicket> SignAsync(int lessonId, int studentId, string studentLabel, TimeSpan ttl)
    {
        var exp = DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds();
        var sig = Convert.ToHexString(Sign($"{lessonId}:{studentId}:{exp}")).ToLowerInvariant();
        var url = $"{_baseUrl}/api/video/stream?lessonId={lessonId}&sid={studentId}&exp={exp}&sig={sig}";
        return Task.FromResult(new VideoTicket(url, exp, studentLabel));
    }

    public bool Validate(int lessonId, int studentId, long exp, string sig)
    {
        if (exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return false;
        var expect = Convert.ToHexString(Sign($"{lessonId}:{studentId}:{exp}")).ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expect), Encoding.UTF8.GetBytes(sig));
    }

    private byte[] Sign(string payload)
    {
        using var h = new HMACSHA256(_key);
        return h.ComputeHash(Encoding.UTF8.GetBytes(payload));
    }
}
