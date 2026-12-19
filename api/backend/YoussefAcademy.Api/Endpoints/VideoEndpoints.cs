using Microsoft.EntityFrameworkCore;
using YoussefAcademy.Api.Data;
using YoussefAcademy.Api.Services;

namespace YoussefAcademy.Api.Endpoints;

public static class VideoEndpoints
{
    public static void MapVideo(this WebApplication app)
    {
        var g = app.MapGroup("/api/video");

        /* بيدي الطالب رابط موقّع قصير الصلاحية لدرس هو مشترك فيه */
        g.MapGet("/{lessonId:int}/token", async (int lessonId, AppDbContext db, TokenService t, IVideoSigner signer, HttpContext ctx) => {
            var me = ctx.CurrentUser(t);
            if (me is null) return Results.Unauthorized();
            var lesson = await db.Lessons.FirstOrDefaultAsync(l => l.Id == lessonId);
            if (lesson is null) return Results.NotFound();
            var student = await db.Students.FirstOrDefaultAsync(s => s.AccountId == me.Value.accountId);
            var isTeacher = me.Value.role == "Teacher";
            if (!isTeacher && student is null) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (!isTeacher && student!.CourseId != lesson.CourseId) return Results.StatusCode(StatusCodes.Status403Forbidden);   // access control
            var label = isTeacher ? "معاينة المدرّس" : student!.Name + " · " + student.Phone;
            var sid = student?.Id ?? 0;
            var ticket = await signer.SignAsync(lessonId, sid, label, TimeSpan.FromMinutes(5));
            return Results.Ok(new { ticket.Url, ticket.ExpiresAt, ticket.Watermark, provider = signer.Provider });
        });

        /* التنفيذ المحلي: بيتحقق من التوقيع والصلاحية، وبيرجّع مانيفست تجريبي */
        g.MapGet("/stream", async (int lessonId, int sid, long exp, string sig, HmacVideoSigner signer) => {
            if (!signer.Validate(lessonId, sid, exp, sig)) return Results.StatusCode(403);
            var body = "#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:6\n# local dev stream placeholder — استبدله بمزوّد DRM في الإنتاج\n#EXT-X-ENDLIST\n";
            return Results.Text(body, "application/vnd.apple.mpegurl");
        });
    }
}
