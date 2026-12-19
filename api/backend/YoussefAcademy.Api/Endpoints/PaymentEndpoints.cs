using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YoussefAcademy.Api.Data;
using YoussefAcademy.Api.Services;

namespace YoussefAcademy.Api.Endpoints;

public record CreateOrderReq(int CourseId, string? Method);
public record SettingsReq(string Provider, string? ApiKey, string? IntegrationId, string? HmacSecret, bool Enabled);

public static class PaymentEndpoints
{
    public const string Sandbox = "sandbox";

    public static string NewRef() => "ACD-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6));

    public static string Receipt(int orderId) => $"RC-{DateTime.UtcNow:yyMM}-{orderId:D5}";

    /* في وضع الـsandbox مفيش بوابة حقيقية: الأوردر بيتعمل وبيتدفع من شاشة تجريبية.
       لما مفاتيح Paymob/Fawry تتظبط من اللوحة، الأوردر بيتحوّل على البوابة. */
    public static (string provider, string? checkoutUrl) ResolveProvider(PaymentSetting? paymob, PaymentSetting? fawry, Order order, string baseUrl)
    {
        if (fawry is { Enabled: true } && !string.IsNullOrWhiteSpace(fawry.ApiKey))
            return ("fawry", $"{baseUrl}/api/payments/checkout/{order.Ref}");
        if (paymob is { Enabled: true } && !string.IsNullOrWhiteSpace(paymob.ApiKey) && !string.IsNullOrWhiteSpace(paymob.IntegrationId))
            return ("paymob", $"{baseUrl}/api/payments/checkout/{order.Ref}");
        return (Sandbox, null);
    }

    public static bool SignatureOk(string body, string? signature, string secret)
    {
        if (string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(secret)) return false;
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var mac = Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
        var got = signature.Trim().ToLowerInvariant();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(mac), Encoding.UTF8.GetBytes(got));
    }

    /* التفعيل: مرة واحدة بس، سواء من الـwebhook أو من الشاشة التجريبية */
    public static async Task<bool> ActivateAsync(AppDbContext db, Order order)
    {
        if (order.Status == "paid") return false;
        order.Status = "paid";
        order.PaidAt = DateTime.UtcNow;
        order.ReceiptNo ??= Receipt(order.Id);
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == order.StudentId);
        if (student is not null && student.CourseId is null) student.CourseId = order.CourseId;
        db.Payments.Add(new Payment {
            StudentId = order.StudentId, CourseId = order.CourseId, Amount = order.Amount,
            Method = order.Provider, Status = "paid", At = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return true;
    }

    public static void MapPayments(this WebApplication app)
    {
        var g = app.MapGroup("/api/payments");

        g.MapPost("/orders", async (CreateOrderReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            var me = ctx.CurrentUser(t);
            if (me is null) return Results.Unauthorized();
            var student = await db.Students.FirstOrDefaultAsync(s => s.AccountId == me.Value.accountId);
            if (student is null) return Results.BadRequest(new { error = "مفيش ملف طالب للحساب ده" });
            var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == r.CourseId && c.Published);
            if (course is null) return Results.NotFound(new { error = "الكورس مش موجود" });
            if (student.CourseId == course.Id) return Results.BadRequest(new { error = "انت مشترك في الكورس ده بالفعل" });

            var paymob = await db.PaymentSettings.FirstOrDefaultAsync(p => p.Provider == "paymob");
            var fawry = await db.PaymentSettings.FirstOrDefaultAsync(p => p.Provider == "fawry");
            var order = new Order { Ref = NewRef(), StudentId = student.Id, CourseId = course.Id, Amount = course.Price, Method = r.Method ?? "card" };
            var resolved = ResolveProvider(paymob, fawry, order, $"{ctx.Request.Scheme}://{ctx.Request.Host}");
            order.Provider = resolved.provider;
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            return Results.Ok(new { order.Ref, order.Amount, order.Provider, order.Status, checkoutUrl = resolved.checkoutUrl });
        });

        g.MapGet("/orders/{ref}", async (string @ref, AppDbContext db, TokenService t, HttpContext ctx) => {
            var me = ctx.CurrentUser(t);
            if (me is null) return Results.Unauthorized();
            var o = await db.Orders.FirstOrDefaultAsync(x => x.Ref == @ref);
            if (o is null) return Results.NotFound();
            if (me.Value.role != "Teacher") {
                var mine = await db.Students.AnyAsync(s => s.Id == o.StudentId && s.AccountId == me.Value.accountId);
                if (!mine) return Results.StatusCode(StatusCodes.Status403Forbidden);
            }
            return Results.Ok(new { o.Ref, o.Amount, o.Provider, o.Status, o.ReceiptNo, o.CreatedAt, o.PaidAt, o.ProviderRef });
        });

        g.MapGet("/orders", async (AppDbContext db, TokenService t, HttpContext ctx, string? status) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var q = db.Orders.AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(x => x.Status == status);
            return Results.Ok(await q.OrderByDescending(x => x.Id).Take(300).ToListAsync());
        });

        /* الشاشة التجريبية: بتعمل اللي الـwebhook بيعمله، ومتاحة في وضع الـsandbox بس */
        g.MapPost("/sandbox/{ref}/pay", async (string @ref, AppDbContext db, TokenService t, HttpContext ctx) => {
            var me = ctx.CurrentUser(t);
            if (me is null) return Results.Unauthorized();
            var o = await db.Orders.FirstOrDefaultAsync(x => x.Ref == @ref);
            if (o is null) return Results.NotFound();
            if (o.Provider != Sandbox) return Results.BadRequest(new { error = "الأوردر ده على بوابة حقيقية، بيتأكد من الـwebhook" });
            var mine = await db.Students.AnyAsync(s => s.Id == o.StudentId && s.AccountId == me.Value.accountId);
            if (me.Value.role != "Teacher" && !mine) return Results.StatusCode(StatusCodes.Status403Forbidden);
            await ActivateAsync(db, o);
            return Results.Ok(new { o.Ref, o.Status, o.ReceiptNo });
        });

        /* webhook المزوّد: توقيع HMAC على الجسم الخام، ومبلغ مطابق، وتكرار آمن */
        g.MapPost("/webhook/{provider}", async (string provider, HttpContext ctx, AppDbContext db) => {
            using var reader = new StreamReader(ctx.Request.Body);
            var body = await reader.ReadToEndAsync();
            var setting = await db.PaymentSettings.FirstOrDefaultAsync(p => p.Provider == provider);
            var ok = setting is not null && SignatureOk(body, ctx.Request.Headers["X-Signature"], setting.HmacSecret);
            string? orderRef = null;
            var accepted = false;
            if (ok) {
                try {
                    using var doc = JsonDocument.Parse(body);
                    var root = doc.RootElement;
                    orderRef = root.TryGetProperty("ref", out var r) ? r.GetString() : null;
                    var status = root.TryGetProperty("status", out var st) ? st.GetString() : null;
                    var amount = root.TryGetProperty("amount", out var am) && am.TryGetInt32(out var a) ? a : (int?)null;
                    var providerRef = root.TryGetProperty("providerRef", out var pr) ? pr.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(orderRef)) {
                        var o = await db.Orders.FirstOrDefaultAsync(x => x.Ref == orderRef);
                        if (o is not null && amount == o.Amount && status == "paid") {
                            o.ProviderRef = providerRef;
                            var first = await ActivateAsync(db, o);
                            accepted = true;                 // تكرار مقبول كمان
                            if (!first) await db.SaveChangesAsync();
                        }
                    }
                } catch (JsonException) { accepted = false; }
            }
            var log = new WebhookLog { Provider = provider, Ref = orderRef, SignatureOk = ok, Accepted = accepted, Body = body.Length > 4000 ? body[..4000] : body };
            db.WebhookLogs.Add(log);
            await db.SaveChangesAsync();
            if (!ok) return Results.StatusCode(StatusCodes.Status401Unauthorized);
            return Results.Ok(new { accepted });
        });

        /* إعدادات المزوّد: قراءة وكتابة للمدرّس. المفاتيح مابترجعش، بس هل متظبطة ولا لأ */
        var s = app.MapGroup("/api/settings/payment");
        s.MapGet("", async (AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var rows = await db.PaymentSettings.ToListAsync();
            var list = new List<object>();
            foreach (var name in new[] { "paymob", "fawry" }) {
                var r = rows.FirstOrDefault(x => x.Provider == name);
                var key = r?.ApiKey ?? "";
                list.Add(new {
                    provider = name,
                    configured = !string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(r?.HmacSecret),
                    enabled = r?.Enabled ?? false,
                    integrationId = r?.IntegrationId ?? "",
                    apiKeyHint = key.Length >= 4 ? "••••" + key[^4..] : "",
                    updatedAt = r?.UpdatedAt
                });
            }
            return Results.Ok(new { providers = list });
        });

        s.MapPut("", async (SettingsReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (r.Provider is not ("paymob" or "fawry")) return Results.BadRequest(new { error = "مزوّد غير معروف" });
            var row = await db.PaymentSettings.FirstOrDefaultAsync(x => x.Provider == r.Provider);
            if (row is null) { row = new PaymentSetting { Provider = r.Provider }; db.PaymentSettings.Add(row); }
            if (!string.IsNullOrWhiteSpace(r.ApiKey)) row.ApiKey = r.ApiKey!.Trim();        // فاضي = سيب القديم
            if (!string.IsNullOrWhiteSpace(r.HmacSecret)) row.HmacSecret = r.HmacSecret!.Trim();
            if (r.IntegrationId is not null) row.IntegrationId = r.IntegrationId.Trim();
            row.Enabled = r.Enabled;
            row.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { row.Provider, row.Enabled, configured = !string.IsNullOrWhiteSpace(row.ApiKey) && !string.IsNullOrWhiteSpace(row.HmacSecret) });
        });
    }

    static bool IsTeacher(HttpContext ctx, TokenService t)
        => ctx.CurrentUser(t) is { role: "Teacher" };
}
