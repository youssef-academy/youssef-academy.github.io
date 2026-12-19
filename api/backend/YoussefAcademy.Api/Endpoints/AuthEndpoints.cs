using Microsoft.EntityFrameworkCore;
using YoussefAcademy.Api.Data;
using YoussefAcademy.Api.Services;

namespace YoussefAcademy.Api.Endpoints;

public record RegisterReq(string Name, string Phone, string Governorate, string University, string College, string Password);
public record PasswordLoginReq(string Phone, string Password);
public record OtpRequestReq(string Phone);
public record OtpVerifyReq(string Phone, string Code);

public static class AuthEndpoints
{
    public static string NormalizePhone(string raw)
    {
        var digits = new string((raw ?? "").Where(char.IsDigit).ToArray());
        if (digits.StartsWith("0020")) digits = digits[4..];
        else if (digits.StartsWith("20") && digits.Length >= 12) digits = digits[2..];
        if (digits.StartsWith("0")) digits = digits[1..];
        return "+20" + digits;
    }

    public static bool ValidPhone(string raw)
    {
        var n = NormalizePhone(raw);
        var local = n[3..];
        return local.Length == 10 && (local[0] == '1') && "0125".Contains(local[1]);
    }

    public static void MapAuth(this WebApplication app)
    {
        var g = app.MapGroup("/api/auth");

        g.MapPost("/register", async (RegisterReq req, AppDbContext db, TokenService tokens, RateStore limits, HttpContext ctx, IConfiguration cfg) => {
            var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "local";
            var perIp = new LimitRule(cfg.GetValue("RateLimit:RegisterPerIp", 20), Limits.OtpPerIp.Window);
            if (!limits.Hit("reg:" + ip, perIp).ok) return Results.StatusCode(429);
            if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Length > 120) return Results.BadRequest(new { error = "الاسم مطلوب" });
            if (!ValidPhone(req.Phone)) return Results.BadRequest(new { error = "رقم فون مصري غير صحيح" });
            if ((req.Password ?? "").Length < 8) return Results.BadRequest(new { error = "الباسورد ٨ حروف على الأقل" });
            var phone = NormalizePhone(req.Phone);
            if (await db.Accounts.AnyAsync(a => a.Phone == phone)) return Results.Conflict(new { error = "الرقم مسجل بالفعل" });

            var acc = new Account {
                Phone = phone, Name = req.Name.Trim(), Governorate = req.Governorate ?? "",
                University = req.University ?? "", College = req.College ?? "",
                PasswordHash = PasswordHasher.Hash(req.Password), Role = Role.Student
            };
            db.Accounts.Add(acc);
            await db.SaveChangesAsync();
            db.Students.Add(new Student { AccountId = acc.Id, Name = acc.Name, Phone = acc.Phone, Governorate = acc.Governorate, University = acc.University, College = acc.College });
            await db.SaveChangesAsync();
            return Results.Ok(new { token = tokens.Issue(acc.Id, "Student", TimeSpan.FromDays(7)), name = acc.Name });
        });

        g.MapPost("/login/password", async (PasswordLoginReq req, AppDbContext db, TokenService tokens, RateStore limits, HttpContext ctx) => {
            var phone = NormalizePhone(req.Phone);
            var locked = limits.Peek("fail:" + phone, Limits.SignInFails);
            if (!locked.ok) return Results.Json(new { error = "الحساب مقفول مؤقتاً", retryAfter = locked.retryAfter }, statusCode: 429);
            var acc = await db.Accounts.FirstOrDefaultAsync(a => a.Phone == phone);
            if (acc is null || !PasswordHasher.Verify(req.Password ?? "", acc.PasswordHash))
            {
                var r = limits.Hit("fail:" + phone, Limits.SignInFails);
                return Results.Json(new { error = "الرقم أو الباسورد غير صحيح", retryAfter = r.retryAfter }, statusCode: 401);
            }
            await LogSession(db, acc.Id, ctx);
            return Results.Ok(new { token = tokens.Issue(acc.Id, acc.Role.ToString(), TimeSpan.FromDays(7)), name = acc.Name, role = acc.Role.ToString() });
        });

        g.MapPost("/otp/request", async (OtpRequestReq req, AppDbContext db, OtpService otp, RateStore limits, HttpContext ctx) => {
            if (!ValidPhone(req.Phone)) return Results.BadRequest(new { error = "رقم فون غير صحيح" });
            var phone = NormalizePhone(req.Phone);
            var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "local";
            foreach (var (key, rule) in new[] { ("otp:" + phone, Limits.OtpPerPhone), ("otpday:" + phone, Limits.OtpPerPhoneDaily), ("otpip:" + ip, Limits.OtpPerIp) })
            {
                var r = limits.Peek(key, rule);
                if (!r.ok) return Results.Json(new { error = "طلبات كتير، استنى شوية", retryAfter = r.retryAfter }, statusCode: 429);
            }
            foreach (var (key, rule) in new[] { ("otp:" + phone, Limits.OtpPerPhone), ("otpday:" + phone, Limits.OtpPerPhoneDaily), ("otpip:" + ip, Limits.OtpPerIp) })
                limits.Hit(key, rule);
            await otp.IssueAsync(phone);
            return Results.Ok(new { sent = true, channel = otp.Channel, devCode = otp.LastCode });
        });

        g.MapPost("/otp/verify", async (OtpVerifyReq req, AppDbContext db, OtpService otp, TokenService tokens, RateStore limits, HttpContext ctx) => {
            var phone = NormalizePhone(req.Phone);
            var locked = limits.Peek("fail:" + phone, Limits.SignInFails);
            if (!locked.ok) return Results.Json(new { error = "الحساب مقفول مؤقتاً", retryAfter = locked.retryAfter }, statusCode: 429);
            if (!await otp.VerifyAsync(phone, (req.Code ?? "").Trim()))
            {
                var r = limits.Hit("fail:" + phone, Limits.SignInFails);
                return Results.Json(new { error = "الكود غير صحيح", retryAfter = r.retryAfter }, statusCode: 401);
            }
            var acc = await db.Accounts.FirstOrDefaultAsync(a => a.Phone == phone);
            if (acc is null) return Results.NotFound(new { error = "الرقم غير مسجل" });
            await LogSession(db, acc.Id, ctx);
            return Results.Ok(new { token = tokens.Issue(acc.Id, acc.Role.ToString(), TimeSpan.FromDays(7)), name = acc.Name, role = acc.Role.ToString() });
        });

        g.MapGet("/me", async (AppDbContext db, TokenService tokens, HttpContext ctx) => {
            var me = ctx.CurrentUser(tokens);
            if (me is null) return Results.Unauthorized();
            var acc = await db.Accounts.FindAsync(me.Value.accountId);
            return acc is null ? Results.NotFound() : Results.Ok(new { acc.Id, acc.Name, acc.Phone, acc.Governorate, acc.University, acc.College, role = acc.Role.ToString() });
        });
    }

    private static async Task LogSession(AppDbContext db, int accountId, HttpContext ctx)
    {
        db.LoginSessions.Add(new LoginSession {
            AccountId = accountId,
            Ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "local",
            UserAgent = ctx.Request.Headers.UserAgent.ToString()
        });
        await db.SaveChangesAsync();
    }
}

public static class UserContextExtensions
{
    public static (int accountId, string role)? CurrentUser(this HttpContext ctx, TokenService tokens)
    {
        var h = ctx.Request.Headers.Authorization.ToString();
        if (!h.StartsWith("Bearer ")) return null;
        return tokens.Read(h[7..]);
    }
}
