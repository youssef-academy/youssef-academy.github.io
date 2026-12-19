using Microsoft.EntityFrameworkCore;
using YoussefAcademy.Api.Data;
using YoussefAcademy.Api.Services;

namespace YoussefAcademy.Api.Endpoints;

public record StudentReq(string Name, string Phone, string Governorate, string University, string College, int? CourseId, int Progress, int Result);
public record CourseReq(string Title, string Subject, string Grade, int Price, bool Published);
public record LessonReq(string Title, string Kind, string? FileName, string? VideoAssetId);
public record ExamReq(string Title, int CourseId, int Total, int Duration, string Status);
public record QuestionReq(string Text, int Marks);
public record GradeReq(int SubmissionId, int? Marks);

public static class AdminEndpoints
{
    private static bool IsTeacher(HttpContext ctx, TokenService tokens) => ctx.CurrentUser(tokens)?.role == "Teacher";

    public static void MapAdmin(this WebApplication app)
    {
        /* ---------- students ---------- */
        var s = app.MapGroup("/api/students");
        s.MapGet("", async (AppDbContext db, TokenService t, HttpContext ctx, string? q, string? gov, string? uni, int? courseId) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var query = db.Students.AsQueryable();
            if (!string.IsNullOrWhiteSpace(q)) query = query.Where(x => x.Name.Contains(q) || x.Phone.Contains(q));
            if (!string.IsNullOrWhiteSpace(gov)) query = query.Where(x => x.Governorate == gov);
            if (!string.IsNullOrWhiteSpace(uni)) query = query.Where(x => x.University == uni);
            if (courseId is not null) query = query.Where(x => x.CourseId == courseId);
            return Results.Ok(await query.OrderBy(x => x.Id).Take(500).ToListAsync());
        });

        s.MapGet("/{id:int}", async (int id, AppDbContext db, TokenService t, HttpContext ctx) => {
            var me = ctx.CurrentUser(t);
            if (me is null) return Results.Unauthorized();
            var st = await db.Students.Include(x => x.Sessions).FirstOrDefaultAsync(x => x.Id == id);
            if (st is null) return Results.NotFound();
            if (me.Value.role != "Teacher" && st.AccountId != me.Value.accountId) return Results.StatusCode(StatusCodes.Status403Forbidden);  // IDOR
            return Results.Ok(st);
        });

        s.MapPost("", async (StudentReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (string.IsNullOrWhiteSpace(r.Name)) return Results.BadRequest(new { error = "الاسم مطلوب" });
            var st = new Student { Name = r.Name.Trim(), Phone = AuthEndpoints.NormalizePhone(r.Phone ?? ""), Governorate = r.Governorate, University = r.University, College = r.College, CourseId = r.CourseId, Progress = Math.Clamp(r.Progress, 0, 100), Result = Math.Clamp(r.Result, 0, 100) };
            db.Students.Add(st); await db.SaveChangesAsync();
            return Results.Ok(st);
        });

        s.MapPut("/{id:int}", async (int id, StudentReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var st = await db.Students.FindAsync(id);
            if (st is null) return Results.NotFound();
            st.Name = r.Name.Trim(); st.Governorate = r.Governorate; st.University = r.University; st.College = r.College;
            st.CourseId = r.CourseId; st.Progress = Math.Clamp(r.Progress, 0, 100); st.Result = Math.Clamp(r.Result, 0, 100);
            await db.SaveChangesAsync();
            return Results.Ok(st);
        });

        s.MapDelete("/{id:int}", async (int id, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var st = await db.Students.FindAsync(id);
            if (st is null) return Results.NotFound();
            db.Students.Remove(st); await db.SaveChangesAsync();
            return Results.NoContent();
        });

        /* ---------- courses + lessons ---------- */
        var c = app.MapGroup("/api/courses");
        c.MapGet("", async (AppDbContext db, bool? publishedOnly) => {
            var q = db.Courses.Include(x => x.Lessons).AsQueryable();
            if (publishedOnly == true) q = q.Where(x => x.Published);
            return Results.Ok(await q.OrderBy(x => x.Id).ToListAsync());
        });

        c.MapPost("", async (CourseReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (string.IsNullOrWhiteSpace(r.Title)) return Results.BadRequest(new { error = "اسم الكورس مطلوب" });
            var course = new Course { Title = r.Title.Trim(), Subject = r.Subject, Grade = r.Grade, Price = Math.Max(0, r.Price), Published = r.Published };
            db.Courses.Add(course); await db.SaveChangesAsync();
            return Results.Ok(course);
        });

        c.MapPut("/{id:int}", async (int id, CourseReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var course = await db.Courses.FindAsync(id);
            if (course is null) return Results.NotFound();
            course.Title = r.Title.Trim(); course.Subject = r.Subject; course.Grade = r.Grade; course.Price = Math.Max(0, r.Price); course.Published = r.Published;
            await db.SaveChangesAsync(); return Results.Ok(course);
        });

        c.MapDelete("/{id:int}", async (int id, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var course = await db.Courses.FindAsync(id);
            if (course is null) return Results.NotFound();
            db.Courses.Remove(course); await db.SaveChangesAsync(); return Results.NoContent();
        });

        c.MapPost("/{id:int}/lessons", async (int id, LessonReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (!await db.Courses.AnyAsync(x => x.Id == id)) return Results.NotFound();
            var order = await db.Lessons.Where(x => x.CourseId == id).CountAsync();
            var lesson = new Lesson { CourseId = id, Title = r.Title.Trim(), Kind = r.Kind, FileName = r.FileName, VideoAssetId = r.VideoAssetId, SortOrder = order };
            db.Lessons.Add(lesson); await db.SaveChangesAsync(); return Results.Ok(lesson);
        });

        c.MapPut("/lessons/{lessonId:int}", async (int lessonId, LessonReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var lesson = await db.Lessons.FindAsync(lessonId);
            if (lesson is null) return Results.NotFound();
            lesson.Title = r.Title.Trim(); lesson.Kind = r.Kind; lesson.FileName = r.FileName; lesson.VideoAssetId = r.VideoAssetId;
            await db.SaveChangesAsync(); return Results.Ok(lesson);
        });

        c.MapPost("/lessons/{lessonId:int}/move", async (int lessonId, string dir, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var lesson = await db.Lessons.FindAsync(lessonId);
            if (lesson is null) return Results.NotFound();
            var siblings = await db.Lessons.Where(x => x.CourseId == lesson.CourseId).OrderBy(x => x.SortOrder).ToListAsync();
            var i = siblings.FindIndex(x => x.Id == lessonId);
            var j = dir == "up" ? i - 1 : i + 1;
            if (j < 0 || j >= siblings.Count) return Results.BadRequest(new { error = "مش ممكن يتحرك أكتر من كده" });
            (siblings[i].SortOrder, siblings[j].SortOrder) = (siblings[j].SortOrder, siblings[i].SortOrder);
            await db.SaveChangesAsync(); return Results.Ok(siblings);
        });

        c.MapDelete("/lessons/{lessonId:int}", async (int lessonId, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var lesson = await db.Lessons.FindAsync(lessonId);
            if (lesson is null) return Results.NotFound();
            db.Lessons.Remove(lesson); await db.SaveChangesAsync(); return Results.NoContent();
        });

        /* ---------- exams ---------- */
        var e = app.MapGroup("/api/exams");
        e.MapGet("", async (AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            return Results.Ok(await db.Exams.Include(x => x.Questions).Include(x => x.Submissions).ToListAsync());
        });

        e.MapPost("", async (ExamReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var exam = new Exam { Title = r.Title.Trim(), CourseId = r.CourseId, Total = Math.Max(1, r.Total), Duration = Math.Max(5, r.Duration), Status = r.Status };
            db.Exams.Add(exam); await db.SaveChangesAsync(); return Results.Ok(exam);
        });

        e.MapPost("/{id:int}/questions", async (int id, QuestionReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var exam = await db.Exams.Include(x => x.Questions).FirstOrDefaultAsync(x => x.Id == id);
            if (exam is null) return Results.NotFound();
            var q = new Question { ExamId = id, Text = r.Text.Trim(), Marks = Math.Max(0, r.Marks), SortOrder = exam.Questions.Count };
            db.Questions.Add(q); await db.SaveChangesAsync(); return Results.Ok(q);
        });

        e.MapPost("/grade", async (GradeReq r, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var sub = await db.Submissions.FindAsync(r.SubmissionId);
            if (sub is null) return Results.NotFound();
            var exam = await db.Exams.FindAsync(sub.ExamId);
            if (r.Marks is < 0 || (exam is not null && r.Marks > exam.Total)) return Results.BadRequest(new { error = "الدرجة أكبر من درجة الامتحان" });
            sub.Marks = r.Marks; await db.SaveChangesAsync();
            return Results.Ok(new { sub.Id, sub.Marks, percent = exam is null || exam.Total == 0 ? 0 : (int)Math.Round(100.0 * (sub.Marks ?? 0) / exam.Total) });
        });

        e.MapDelete("/{id:int}", async (int id, AppDbContext db, TokenService t, HttpContext ctx) => {
            if (!IsTeacher(ctx, t)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var exam = await db.Exams.FindAsync(id);
            if (exam is null) return Results.NotFound();
            db.Exams.Remove(exam); await db.SaveChangesAsync(); return Results.NoContent();
        });
    }
}
