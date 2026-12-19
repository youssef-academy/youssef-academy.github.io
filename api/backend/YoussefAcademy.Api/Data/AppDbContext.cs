using Microsoft.EntityFrameworkCore;

namespace YoussefAcademy.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<LoginSession> LoginSessions => Set<LoginSession>();
    public DbSet<Voucher> Vouchers => Set<Voucher>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<PaymentSetting> PaymentSettings => Set<PaymentSetting>();
    public DbSet<WebhookLog> WebhookLogs => Set<WebhookLog>();
    public DbSet<Redemption> Redemptions => Set<Redemption>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<DeviceChallenge> DeviceChallenges => Set<DeviceChallenge>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<PlaybackSession> PlaybackSessions => Set<PlaybackSession>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Account>().HasIndex(x => x.Phone).IsUnique();
        b.Entity<Account>().HasMany(x => x.Sessions).WithOne().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Course>().HasMany(x => x.Lessons).WithOne().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Exam>().HasMany(x => x.Questions).WithOne().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Exam>().HasMany(x => x.Submissions).WithOne().HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<OtpCode>().HasIndex(x => new { x.Phone, x.CreatedAt });
        b.Entity<Order>().HasIndex(x => x.Ref).IsUnique();
        b.Entity<Order>().HasIndex(x => x.StudentId);
        b.Entity<PaymentSetting>().HasIndex(x => x.Provider).IsUnique();
        b.Entity<Voucher>().HasIndex(x => x.Code).IsUnique();
        b.Entity<Voucher>().HasIndex(x => x.CodeHash);
        b.Entity<Voucher>().HasIndex(x => x.Batch);
        b.Entity<Redemption>().HasIndex(x => x.StudentId);
        b.Entity<Device>().HasIndex(x => new { x.AccountId, x.Fingerprint }).IsUnique();
        b.Entity<DeviceChallenge>().HasIndex(x => x.AccountId);
        b.Entity<AuditEvent>().HasIndex(x => new { x.AccountId, x.At });
        b.Entity<PlaybackSession>().HasIndex(x => new { x.AccountId, x.EndedAt });
    }
}
