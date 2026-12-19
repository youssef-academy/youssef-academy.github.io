using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using YoussefAcademy.Api.Data;
using YoussefAcademy.Api.Services;

namespace YoussefAcademy.Api.Endpoints;

public record BatchReq(int? CourseId, int? LessonId, int Count, DateTime? ExpiresAt);
public record RedeemReq(string Code);

public static class VoucherEndpoints
{
    /* ١٦ رقم عشوائي من مولد آمن، مش متسلسل */
    public static string NewCode()
    {
        var digits = new char[16];
        for (var i = 0; i < 16; i++) digits[i] = (char)('0' + RandomNumberGenerator.GetInt32(0, 10));
        var s = new string(digits);
        return $"{s[..4]}-{s[4..8]}-{s[8..12]}-{s[12..]}";
    }

    public static string Normalize(string raw)
    {
        var d = new string((raw ?? "").Where(char.IsDigit).ToArray());
        if (d.Length != 16) return "";
        return $"{d[..4]}-{d[4..8]}-{d[8..12]}-{d[12..]}";
    }

    public static string Hash(string code)
    {
        using var h = SHA256.Create();
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(code)));
    }

    public static void MapVouchers(this WebApplication app)
    {
        var g = app.MapGroup("/api/vouchers");

        /* المدرّس: يولّد دفعة */
        g.MapPost("/batch", async (BatchReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (ctx.CurrentUser(t)?.role != "Teacher") return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (r.Count is < 1 or > 500) return Results.BadRequest(new { error = "العدد بين ١ و ٥٠٠" });
            if (r.CourseId is null && r.LessonId is null) return Results.BadRequest(new { error = "لازم تحدد كورس أو درس" });
            if (r.LessonId is not null && !await db.Lessons.AnyAsync(l => l.Id == r.LessonId)) return Results.BadRequest(new { error = "الدرس مش موجود" });

            var batch = "B" + DateTime.UtcNow.ToString("yyMMddHHmmss");
            var made = new List<Voucher>();
            while (made.Count < r.Count)
            {
                var code = NewCode();
                if (await db.Vouchers.AnyAsync(v => v.Code == code)) continue;
                made.Add(new Voucher { Code = code, CodeHash = Hash(code), Batch = batch, CourseId = r.CourseId, LessonId = r.LessonId, ExpiresAt = r.ExpiresAt });
            }
            db.Vouchers.AddRange(made);
            await db.SaveChangesAsync();
            return Results.Ok(new { batch, count = made.Count, codes = made.Select(v => v.Code) });
        });

        /* المدرّس: يشوف الدفعة وحالة كل كود */
        g.MapGet("", async (AppDbContext db, TokenService t, HttpContext ctx, string? batch, int? courseId) => {
            if (ctx.CurrentUser(t)?.role != "Teacher") return Results.StatusCode(StatusCodes.Status403Forbidden);
            var q = db.Vouchers.AsQueryable();
            if (!string.IsNullOrWhiteSpace(batch)) q = q.Where(v => v.Batch == batch);
            if (courseId is not null) q = q.Where(v => v.CourseId == courseId);
            var rows = await q.OrderByDescending(v => v.Id).Take(1000).ToListAsync();
            var names = await db.Students.ToDictionaryAsync(s => s.Id, s => s.Name);
            return Results.Ok(rows.Select(v => new {
                v.Id, v.Code, v.Batch, v.CourseId, v.LessonId, v.ExpiresAt, v.UsedAt,
                state = v.UsedAt is not null ? "used" : (v.ExpiresAt is { } e && e < DateTime.UtcNow ? "expired" : "unused"),
                usedBy = v.UsedByStudentId is { } sid && names.ContainsKey(sid) ? names[sid] : null
            }));
        });

        /* الطالب: يشحن الكود */
        g.MapPost("/redeem", async (RedeemReq r, AppDbContext db, TokenService t, RateStore limits, HttpContext ctx) => {
            var me = ctx.CurrentUser(t);
            if (me is null) return Results.Unauthorized();
            var student = await db.Students.FirstOrDefaultAsync(s => s.AccountId == me.Value.accountId);
            if (student is null) return Results.StatusCode(StatusCodes.Status403Forbidden);

            var limited = limits.Peek("redeem:" + student.Id, Limits.RedeemPerStudent);
            if (!limited.ok) return Results.Json(new { error = "محاولات كتير، استنى شوية", retryAfter = limited.retryAfter }, statusCode: 429);
            limits.Hit("redeem:" + student.Id, Limits.RedeemPerStudent);

            var code = Normalize(r.Code);
            if (code == "") return Results.BadRequest(new { error = "الكود لازم ١٦ رقم" });

            var v = await db.Vouchers.FirstOrDefaultAsync(x => x.CodeHash == Hash(code));
            if (v is null) return Results.NotFound(new { error = "الكود غير صحيح" });
            if (v.UsedAt is not null) return Results.Conflict(new { error = "الكود مستخدم بالفعل" });
            if (v.ExpiresAt is { } exp && exp < DateTime.UtcNow) return Results.Conflict(new { error = "الكود منتهي" });
            if (v.CourseId is { } cid && student.CourseId is { } mine && mine != cid)
                return Results.Conflict(new { error = "الكود ده لكورس تاني" });

            v.UsedAt = DateTime.UtcNow;
            v.UsedByStudentId = student.Id;
            if (v.CourseId is { } newCourse) student.CourseId = newCourse;
            db.Redemptions.Add(new Redemption { StudentId = student.Id, VoucherId = v.Id, CourseId = v.CourseId, LessonId = v.LessonId });
            await db.SaveChangesAsync();
            return Results.Ok(new { ok = true, courseId = v.CourseId, lessonId = v.LessonId });
        });

        /* سجل الشحن في ملف الطالب */
        g.MapGet("/student/{studentId:int}", async (int studentId, AppDbContext db, TokenService t, HttpContext ctx) => {
            var me = ctx.CurrentUser(t);
            if (me is null) return Results.Unauthorized();
            var student = await db.Students.FindAsync(studentId);
            if (student is null) return Results.NotFound();
            if (me.Value.role != "Teacher" && student.AccountId != me.Value.accountId) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var rows = await db.Redemptions.Where(x => x.StudentId == studentId).OrderByDescending(x => x.At).ToListAsync();
            return Results.Ok(rows);
        });
    }
}
