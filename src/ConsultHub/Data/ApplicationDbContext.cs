using ConsultHub.Models.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ConsultHub.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<ExpertProfile> ExpertProfiles => Set<ExpertProfile>();
    public DbSet<ConsultationSession> ConsultationSessions => Set<ConsultationSession>();
    public DbSet<ConsultationMessage> ConsultationMessages => Set<ConsultationMessage>();
    public DbSet<CommunityQuestion> CommunityQuestions => Set<CommunityQuestion>();
    public DbSet<CommunityAnswer> CommunityAnswers => Set<CommunityAnswer>();
    public DbSet<ExpertReview> ExpertReviews => Set<ExpertReview>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Category>(entity =>
        {
            entity.HasIndex(c => c.Slug).IsUnique();
            entity.Property(c => c.Name).IsRequired().HasMaxLength(100);
            entity.Property(c => c.Slug).IsRequired().HasMaxLength(120);
        });

        builder.Entity<ExpertProfile>(entity =>
        {
            entity.HasIndex(e => e.UserId).IsUnique();
            entity.Property(e => e.ConsultationFee).HasPrecision(18, 2);

            entity.HasOne(e => e.User)
                .WithOne(u => u.ExpertProfile)
                .HasForeignKey<ExpertProfile>(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Category)
                .WithMany(c => c.Experts)
                .HasForeignKey(e => e.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ConsultationSession>(entity =>
        {
            entity.HasIndex(s => s.Code).IsUnique();

            entity.HasOne(s => s.User)
                .WithMany(u => u.ConsultationSessions)
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.ExpertProfile)
                .WithMany(e => e.ConsultationSessions)
                .HasForeignKey(s => s.ExpertProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Category)
                .WithMany(c => c.ConsultationSessions)
                .HasForeignKey(s => s.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ConsultationMessage>(entity =>
        {
            entity.HasIndex(m => new { m.SessionId, m.SentAt, m.Id });
            var filterSql = Database.IsNpgsql()
                ? "\"ClientMessageId\" IS NOT NULL"
                : "[ClientMessageId] IS NOT NULL";
            entity.HasIndex(m => new { m.SessionId, m.ClientMessageId })
                .IsUnique()
                .HasFilter(filterSql);

            entity.HasOne(m => m.Session)
                .WithMany(s => s.Messages)
                .HasForeignKey(m => m.SessionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(m => m.Sender)
                .WithMany(u => u.ConsultationMessages)
                .HasForeignKey(m => m.SenderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CommunityQuestion>(entity =>
        {
            entity.HasOne(q => q.Author)
                .WithMany(u => u.CommunityQuestions)
                .HasForeignKey(q => q.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(q => q.Category)
                .WithMany(c => c.CommunityQuestions)
                .HasForeignKey(q => q.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CommunityAnswer>(entity =>
        {
            entity.HasOne(a => a.Question)
                .WithMany(q => q.Answers)
                .HasForeignKey(a => a.QuestionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.Author)
                .WithMany(u => u.CommunityAnswers)
                .HasForeignKey(a => a.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExpertReview>(entity =>
        {
            entity.HasIndex(r => r.SessionId).IsUnique();

            entity.HasOne(r => r.Session)
                .WithOne(s => s.Review)
                .HasForeignKey<ExpertReview>(r => r.SessionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.User)
                .WithMany(u => u.ExpertReviews)
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.ExpertProfile)
                .WithMany(e => e.Reviews)
                .HasForeignKey(r => r.ExpertProfileId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        if (Database.IsNpgsql())
        {
            var utcConverter = new ValueConverter<DateTime, DateTime>(
                v => v.Kind == DateTimeKind.Utc
                    ? v
                    : (v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc)),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

            var nullableUtcConverter = new ValueConverter<DateTime?, DateTime?>(
                v => v == null
                    ? null
                    : (v.Value.Kind == DateTimeKind.Utc
                        ? v.Value
                        : (v.Value.Kind == DateTimeKind.Local ? v.Value.ToUniversalTime() : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc))),
                v => v == null ? null : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));

            foreach (var entityType in builder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTime))
                    {
                        property.SetValueConverter(utcConverter);
                    }
                    else if (property.ClrType == typeof(DateTime?))
                    {
                        property.SetValueConverter(nullableUtcConverter);
                    }
                }
            }
        }
    }
}
