namespace Nullref.HireHub.MockData;

public sealed class MockDataSeederOptions
{
    /// <summary>Postgres connection string with rights to create schemas and roles (the same one
    /// DataStorage.Migrations uses). The admin schema must already be migrated.</summary>
    public required string ConnectionString { get; init; }

    /// <summary>
    /// true (default): delete every demo tenant this seeder owns (see <see cref="DemoTenants"/>, plus
    /// <see cref="DemoTenants.LegacyTenantNames"/>) - their admin-DB rows, both Postgres schemas and
    /// both roles - and re-create them from scratch. Other tenants in the database are never touched.
    /// false: a demo tenant that already exists is left exactly as it is and skipped.
    /// Dates are relative to the run, so re-seeding (purge) is how you get fresh "3 days ago" data.
    /// </summary>
    public bool Purge { get; init; } = true;

    /// <summary>Seed for the one RNG threaded through the whole run. Same seed = same shape of data.</summary>
    public uint RandomSeed { get; init; } = 20260926;

    /// <summary>Switch for seeding generated PDF resumes: any non-empty value turns it on, null or empty skips
    /// resumes entirely (candidates simply have none). The files themselves go through DocumentStorage into the Nullref
    /// S3 fake (default fake folder), so they only open in a RestApi running with "FakeAws": true on this machine.</summary>
    public string? ResumeStoragePath { get; init; }

    /// <summary>Where LoggingEmailSender writes the candidate e-mails the stories send (the
    /// TicketEmail rows are what the app shows; these files are just the sender's side effect).
    /// Defaults to a temp folder.</summary>
    public string? EmailOutboxPath { get; init; }

    /// <summary>Directory of the ASP.NET Data Protection key ring the seeded chat webhook addresses are encrypted with. Set it to the
    /// RestApi's <c>DataProtection:KeysPath</c> so the RestApi can decrypt them; blank = the machine's default ring (what a RestApi on the
    /// same machine and user without a KeysPath uses).</summary>
    public string? DataProtectionKeysPath { get; init; }

    /// <summary>Only seed the tenants whose TenantName is listed (case-insensitive). Empty = all.</summary>
    public IReadOnlyList<string> OnlyTenants { get; init; } = [];

    /// <summary>Staff password for every seeded login. PasswordPolicy (>= 10 chars, a letter and a
    /// digit) is enforced by the real services, so plain "test" is not possible.</summary>
    public string Password { get; init; } = "test123456";
}
