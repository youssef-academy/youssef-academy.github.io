using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using YoussefAcademy.Api.Data;
using YoussefAcademy.Api.Endpoints;
using YoussefAcademy.Api.Services;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
var env = builder.Environment;

/* ---------- الأسرار: من الإعدادات أو البيئة، مش من الكود ---------- */
string RequireSecret(string name, string devFallback)
{
    var v = cfg[name] ?? Environment.GetEnvironmentVariable(name.Replace(":", "_").ToUpperInvariant());
    if (!string.IsNullOrWhiteSpace(v)) return v;
    if (env.IsDevelopment()) return devFallback;
    throw new InvalidOperationException($"Missing secret {name}. Set it in configuration or environment variables.");
}
var tokenSecret = RequireSecret("Security:TokenSecret", "dev-token-secret-change-me");
var videoSecret = RequireSecret("Security:VideoSecret", "dev-video-secret-change-me");

/* قاعدة البيانات: Postgres لو الاتصال بستartsWith postgres، وإلا SQLite (للتطوير والتست) */
var conn = cfg.GetConnectionString("Default") ?? "Data Source=academy.db";
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (conn.StartsWith("postgres", StringComparison.OrdinalIgnoreCase) ||
        conn.Contains("Host=", StringComparison.OrdinalIgnoreCase))
        o.UseNpgsql(conn);
    else
        o.UseSqlite(conn);
});

builder.Services.AddSingleton(new TokenService(tokenSecret));
builder.Services.AddSingleton(new HmacVideoSigner(videoSecret, cfg["Video:BaseUrl"] ?? "http://localhost:5080"));
builder.Services.AddSingleton<IVideoSigner>(sp => sp.GetRequiredService<HmacVideoSigner>());
builder.Services.AddSingleton<RateStore>();
builder.Services.AddScoped<IOtpSender>(_ =>
{
    var token = cfg["WhatsApp:Token"];
    var phoneId = cfg["WhatsApp:PhoneNumberId"];
    var template = cfg["WhatsApp:TemplateName"] ?? "academy_login_code";
    if (!string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(phoneId))
        return new WhatsAppOtpSender(token!, phoneId!, template, cfg["WhatsApp:Language"] ?? "ar");
    return new DevOtpSender();
});
builder.Services.AddScoped<OtpService>();

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins((cfg["Cors:Origins"] ?? "http://localhost:5199").Split(',', StringSplitOptions.RemoveEmptyEntries))
    .AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddRateLimiter(o =>
{
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "local",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = cfg.GetValue("RateLimit:PermitPerMinute", 120), Window = TimeSpan.FromMinutes(1) }));
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

builder.Services.AddProblemDetails();
var app = builder.Build();

/* ---------- قاعدة البيانات ---------- */
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    if (!db.Accounts.Any())
    {
        var teacher = new Account {
            Phone = "+201000000000", Name = "أ. محمود سليم", Governorate = "الجيزة",
            University = "جامعة القاهرة", College = "علوم",
            PasswordHash = PasswordHasher.Hash("Teacher#2026"), Role = Role.Teacher
        };
        db.Accounts.Add(teacher);
        db.Courses.AddRange(
            new Course { Title = "كيمياء ٣ ثانوي — المنهج كامل", Subject = "كيمياء", Grade = "الثالث الثانوي", Price = 450, Published = true },
            new Course { Title = "كيمياء ٢ ثانوي — الأساسيات", Subject = "كيمياء", Grade = "الثاني الثانوي", Price = 320, Published = true });
        db.SaveChanges();
    }
}

app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    h["Cross-Origin-Opener-Policy"] = "same-origin";
    h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
    h["Cache-Control"] = "no-store";
    await next();
});
if (!app.Environment.IsDevelopment()) { app.UseHsts(); app.UseHttpsRedirection(); }
app.UseCors();
app.UseRateLimiter();
app.UseExceptionHandler();     // مفيش stack trace للعميل
app.UseStatusCodePages();

app.MapGet("/api/health", () => Results.Ok(new { ok = true, at = DateTime.UtcNow }));
app.MapAuth();
app.MapAdmin();
app.MapVideo();
app.MapVouchers();
app.MapPayments();

app.Run();

public partial class Program { }
