using AccessHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AccessHub.Api.Data;

/// <summary>
/// Seeds the demo users and applications from the assessment brief. Idempotent: running it against
/// an already-seeded database is a no-op, so it is safe to call on every startup.
/// </summary>
public static class Seeder
{
    public const string CurrentPolicyVersion = "v1";

    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct))
        {
            return;
        }

        var bob = new User { Email = "bob@example.local", DisplayName = "Bob (Manager)" };
        var carol = new User { Email = "carol@example.local", DisplayName = "Carol (System Owner, CRM)" };
        var dana = new User { Email = "dana@example.local", DisplayName = "Dana (System Owner, Finance Portal)" };
        var erin = new User { Email = "erin@example.local", DisplayName = "Erin (Auditor)", IsAuditor = true };

        db.Users.AddRange(bob, carol, dana, erin);
        await db.SaveChangesAsync(ct);

        var alice = new User
        {
            Email = "alice@example.local",
            DisplayName = "Alice (Requester)",
            ManagerId = bob.Id
        };
        db.Users.Add(alice);

        db.Applications.AddRange(
            new Application { Name = "CRM", SystemOwnerId = carol.Id },
            new Application { Name = "Finance Portal", SystemOwnerId = dana.Id });

        await db.SaveChangesAsync(ct);
    }
}
