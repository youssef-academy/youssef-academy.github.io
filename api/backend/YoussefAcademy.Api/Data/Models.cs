namespace YoussefAcademy.Api.Data;

public enum Role { Student = 0, Teacher = 1 }

public class Account
{
    public int Id { get; set; }
    public string Phone { get; set; } = "";          // +20xxxxxxxxxx
    public string Name { get; set; } = "";
    public string Governorate { get; set; } = "";
    public string University { get; set; } = "";
    public string College { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public Role Role { get; set; } = Role.Student;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<LoginSession> Sessions { get; set; } = new();
}

public class LoginSession
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public string Ip { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class Student
{
    public int Id { get; set; }
    public int? AccountId { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Governorate { get; set; } = "";
    public string University { get; set; } = "";
    public string College { get; set; } = "";
    public int? CourseId { get; set; }
    public int Progress { get; set; }
    public int LessonsDone { get; set; }
    public int Result { get; set; }
    public DateTime EnrolledAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSignInAt { get; set; }
    public List<LoginSession> Sessions { get; set; } = new();
}

public class Course
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Grade { get; set; } = "";
    public int Price { get; set; }
    public bool Published { get; set; }
    public List<Lesson> Lessons { get; set; } = new();
}

public class Lesson
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "video";       // video | file | exam
    public string? FileName { get; set; }
    public string? VideoAssetId { get; set; }
    public int SortOrder { get; set; }
}

public class Exam
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public string Title { get; set; } = "";
    public int Total { get; set; }
    public int Duration { get; set; }
    public string Status { get; set; } = "draft";     // draft | published
    public List<Question> Questions { get; set; } = new();
    public List<Submission> Submissions { get; set; } = new();
}

public class Question
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public string Text { get; set; } = "";
    public int Marks { get; set; }
    public int SortOrder { get; set; }
}

public class Submission
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public int StudentId { get; set; }
    public int? Marks { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
}

public class Payment
{
    public int Id { get; set; }
    public int StudentId { get; set; }
    public int CourseId { get; set; }
    public int Amount { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Method { get; set; } = "";
    public string Status { get; set; } = "paid";      // paid | refunded
}

public class OtpCode
{
    public int Id { get; set; }
    public string Phone { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/* كود شحن: ١٦ رقم في أربع مجموعات، مربوط بكورس أو بدرس واحد */
public class Voucher
{
    public int Id { get; set; }
    public string Code { get; set; } = "";          // بالشكل اللي بيتطبع: XXXX-XXXX-XXXX-XXXX
    public string CodeHash { get; set; } = "";      // للبحث السريع والتحقق
    public string Batch { get; set; } = "";
    public int? CourseId { get; set; }
    public int? LessonId { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int? UsedByStudentId { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Redemption
{
    public int Id { get; set; }
    public int StudentId { get; set; }
    public int VoucherId { get; set; }
    public int? CourseId { get; set; }
    public int? LessonId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

/* جهاز معروف لحساب: الحد جهازين، وأي جهاز جديد محتاج كود */
public class Device
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public string Fingerprint { get; set; } = "";
    public string Label { get; set; } = "";
    public string FirstIp { get; set; } = "";
    public bool Trusted { get; set; } = true;
    public DateTime FirstSeenAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
}

public class DeviceChallenge
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public string Fingerprint { get; set; } = "";
    public string Label { get; set; } = "";
    public string Ip { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/* سجل تدقيق: دخول، أجهزة، تشغيل فيديو — وعلامة سلوك غير طبيعي */
public class AuditEvent
{
    public int Id { get; set; }
    public int? AccountId { get; set; }
    public string Phone { get; set; } = "";
    public string Kind { get; set; } = "";      // signin_password | signin_otp | signin_fail | device_new | device_refused | playback_start | playback_denied | voucher_redeem
    public string Ip { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public string Detail { get; set; } = "";
    public bool Abnormal { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

/* جلسة تشغيل فيديو: سقف تشغيلين متزامنين للحساب */
public class PlaybackSession
{
    public int Id { get; set; }
    public int AccountId { get; set; }
    public int StudentId { get; set; }
    public int LessonId { get; set; }
    public string Ip { get; set; } = "";
    public string DeviceFingerprint { get; set; } = "";
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }
}

/* أوردر دفع: بيتعمل قبل ما الطالب يروح لبوابة الدفع، ويتأكد من الـwebhook */
public class Order
{
    public int Id { get; set; }
    public string Ref { get; set; } = "";              // مرجع فريد بنبعته للمزوّد ونستقبله في الـwebhook
    public int StudentId { get; set; }
    public int CourseId { get; set; }
    public int Amount { get; set; }                    // بالجنيه، بيتحدد من سعر الكورس مش من العميل
    public string Provider { get; set; } = "sandbox";  // sandbox | paymob | fawry
    public string Method { get; set; } = "card";       // card | wallet | fawry
    public string Status { get; set; } = "pending";    // pending | paid | failed | expired | refunded
    public string? ProviderRef { get; set; }           // رقم العملية عند المزوّد
    public string? ReceiptNo { get; set; }             // رقم إيصال بيتطبع للطالب بعد الدفع
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
}

/* مفاتيح المزوّد: بتتظبط من لوحة التحكم، ومابترجعش للعميل أبدًا */
public class PaymentSetting
{
    public int Id { get; set; }
    public string Provider { get; set; } = "";         // paymob | fawry
    public string ApiKey { get; set; } = "";
    public string IntegrationId { get; set; } = "";
    public string HmacSecret { get; set; } = "";
    public bool Enabled { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/* كل نداء webhook بيتسجل: للتشخيص وللتحقق من التكرار */
public class WebhookLog
{
    public int Id { get; set; }
    public string Provider { get; set; } = "";
    public string? Ref { get; set; }
    public bool SignatureOk { get; set; }
    public bool Accepted { get; set; }
    public string Body { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}
