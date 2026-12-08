using AccessHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccessHub.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Application> Applications => Set<Application>();
    public DbSet<AccessRequest> AccessRequests => Set<AccessRequest>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Email).HasMaxLength(256).IsRequired();
            e.Property(u => u.DisplayName).HasMaxLength(128).IsRequired();

            e.HasOne(u => u.Manager)
                .WithMany()
                .HasForeignKey(u => u.ManagerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Application>(e =>
        {
            e.ToTable("applications");
            e.HasIndex(a => a.Name).IsUnique();
            e.Property(a => a.Name).HasMaxLength(128).IsRequired();

            e.HasOne(a => a.SystemOwner)
                .WithMany(u => u.OwnedApplications)
                .HasForeignKey(a => a.SystemOwnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AccessRequest>(e =>
        {
            // Value invariants live in the database too, so a bug in the application layer
            // cannot write a row that violates them.
            e.ToTable("access_requests", t =>
            {
                t.HasCheckConstraint("ck_access_requests_environment",
                    "environment IN ('NonProduction','Production')");
                t.HasCheckConstraint("ck_access_requests_access_level",
                    "access_level IN ('Read','Admin')");
                t.HasCheckConstraint("ck_access_requests_status",
                    "status IN ('PendingManager','PendingSystemOwner','Approved','Rejected')");
                t.HasCheckConstraint("ck_access_requests_justification_not_blank",
                    "length(trim(justification)) > 0");
                t.HasCheckConstraint("ck_access_requests_version_positive", "version > 0");
                // A rejection must carry a reason; nothing else may.
                t.HasCheckConstraint("ck_access_requests_reject_reason",
                    "(status <> 'Rejected') OR (decision_reason IS NOT NULL AND length(trim(decision_reason)) > 0)");
            });

            // The idempotency guarantee lives here, not in application code. The key is scoped to
            // its submitter: one user's retry can never collide with, or expose, another user's request.
            e.HasIndex(r => new { r.RequesterId, r.ClientRequestId }).IsUnique();
            e.Property(r => r.ClientRequestId).HasMaxLength(128).IsRequired();
            e.Property(r => r.Justification).HasMaxLength(2000).IsRequired();
            e.Property(r => r.PolicyVersion).HasMaxLength(16).IsRequired();
            e.Property(r => r.DecisionReason).HasMaxLength(2000);

            // Enums are stored as text so the database can constrain them and a human can read them.
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            e.Property(r => r.Environment).HasConversion<string>().HasMaxLength(32).IsRequired();
            e.Property(r => r.AccessLevel).HasConversion<string>().HasMaxLength(32).IsRequired();

            e.Property(r => r.Version).IsConcurrencyToken();

            e.HasOne(r => r.Requester)
                .WithMany()
                .HasForeignKey(r => r.RequesterId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(r => r.Application)
                .WithMany()
                .HasForeignKey(r => r.ApplicationId)
                .OnDelete(DeleteBehavior.Restrict);

            e.Ignore(r => r.IsHighRisk);
            e.Ignore(r => r.IsTerminal);
        });

        b.Entity<AuditEvent>(e =>
        {
            e.ToTable("audit_events", t => t.HasCheckConstraint(
                "ck_audit_events_to_status",
                "to_status IN ('PendingManager','PendingSystemOwner','Approved','Rejected')"));
            e.Property(a => a.EventType).HasMaxLength(64).IsRequired();
            e.Property(a => a.Reason).HasMaxLength(2000);
            e.Property(a => a.FromStatus).HasConversion<string>().HasMaxLength(32);
            e.Property(a => a.ToStatus).HasConversion<string>().HasMaxLength(32).IsRequired();

            e.HasOne(a => a.AccessRequest)
                .WithMany(r => r.AuditEvents)
                .HasForeignKey(a => a.AccessRequestId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(a => a.Actor)
                .WithMany()
                .HasForeignKey(a => a.ActorId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(a => new { a.AccessRequestId, a.CreatedAt });
        });

        // Columns are snake_case so the hand-written CHECK constraints above and any ad-hoc SQL
        // read the same way as the schema.
        foreach (var property in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
        {
            property.SetColumnName(ToSnakeCase(property.Name));
        }
    }

    private static string ToSnakeCase(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0)
            {
                sb.Append('_');
            }

            sb.Append(char.ToLowerInvariant(name[i]));
        }

        return sb.ToString();
    }
}
