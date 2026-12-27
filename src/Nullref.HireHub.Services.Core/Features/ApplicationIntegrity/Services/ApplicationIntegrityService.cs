using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Models;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Utilities;

namespace Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;

public interface IApplicationIntegrityService
{
    [QueryMethod]
    Task<ListItemsModel<SpamBlocklistEntryModel>> ListBlocklistEntries();

    [CommandMethod]
    Task<SpamBlocklistEntryModel> AddBlocklistEntry(SaveSpamBlocklistEntryModel model);

    [CommandMethod]
    Task RemoveBlocklistEntry(Guid id);

    /// <summary>Hard-block check (TIER0-CHUNK22-SPEC.md §0 Decisions 8/9). True if email,
    /// email's domain, or ipAddress exactly (case-insensitively) matches a SpamBlocklistEntry.
    /// Plain internal method, no [QueryMethod] — called directly by AnonymousApplicationService,
    /// never REST-callable, the same "internal-caller-only, no attribute" shape
    /// IRetentionPurgeService.PurgeEligibleTickets already established for its own
    /// background-only caller. A null <paramref name="ipAddress"/> skips the IpAddress entries
    /// (Chunk 46e, INTEGRATION-API-SPEC.md 6.5 rule 3: every request from a job board arrives from
    /// the board's server IP, so an IP entry would block or admit the board, not the applicant).</summary>
    Task<bool> IsBlocklisted(string? email, string? ipAddress);

    /// <summary>Soft-flag heuristics only (Decision 4 Tier 2, Decision 5) — never throws, never
    /// blocks. Returns null when nothing crosses a configured threshold. candidateId is the
    /// resolved-or-created Candidate for this submission (used for the cross-job and phone
    /// checks); jobId/ipAddress/email/phone are this submission's own values. A null
    /// <paramref name="ipAddress"/> skips the IP-velocity heuristic only (Chunk 46e: a machine push
    /// from a job board arrives from one server IP); the email-domain, cross-job and phone-reuse
    /// heuristics still run.</summary>
    Task<string?> EvaluateHeuristics(Guid candidateId, Guid jobId, string? email, string? phone, string? ipAddress);

    /// <summary>Set-based <see cref="IsBlocklisted"/> for a bulk push (no IP): returns the subset of <paramref name="emails"/>
    /// (trimmed, lower-cased) whose email or email domain is blocklisted. One query. Blank entries are ignored.</summary>
    Task<HashSet<string>> BlockedEmails(IReadOnlyCollection<string> emails);

    /// <summary>Set-based <see cref="EvaluateHeuristics"/> (ipAddress null) for a bulk push: for every item's Key the reason
    /// (or null) the single-item method would return had the items been submitted one after another in list order, each
    /// committed before the next - an item counts the earlier items of the same batch as it would count their committed
    /// tickets and candidates. A constant number of queries for the whole batch.</summary>
    Task<Dictionary<Guid, string?>> EvaluateHeuristicsBatch(IReadOnlyList<ApplicationHeuristicInput> items);
}

/// <summary>ManageApplicationIntegrity-gated blocklist CRUD, plus two plain, internal-caller-only
/// methods AnonymousApplicationService calls directly (never REST-callable): IsBlocklisted (a
/// hard block, Decision 8/9) and EvaluateHeuristics (soft-flag-only signals, Decision 4 Tier 2 /
/// Decision 5). Blocklist CRUD mirrors OutcomeReasonService's own shape exactly — confirmed by
/// reading it directly first — except RemoveBlocklistEntry needs no Restrict-style
/// referential-integrity check (nothing else in this schema references SpamBlocklistEntry).</summary>
[ScopedLifetime]
public class ApplicationIntegrityService(IServiceConfiguration serviceConfiguration, IConfiguration configuration)
    : ServiceBase(serviceConfiguration), IApplicationIntegrityService
{
    public async Task<ListItemsModel<SpamBlocklistEntryModel>> ListBlocklistEntries()
        => new ListItemsModel<SpamBlocklistEntryModel>
        {
            Items = await TenantContext.SpamBlocklistEntry.AsNoTracking()
                .OrderBy(x => x.Value)
                .Select(x => x.ToModel())
                .ToListAsync(),
        };

    public async Task<SpamBlocklistEntryModel> AddBlocklistEntry(SaveSpamBlocklistEntryModel model)
    {
        model.Validate();

        var valueLower = model.Value.Trim().ToLowerInvariant();

        // Enforced here, not left to the database: this project's own Chunk 22 Session 1 finding
        // confirmed the generated migration's (Type, Value) index came out non-unique despite the
        // entity's [Indexed(..., isUnique: true)] attributes (the same pre-existing
        // Nullref.EFCore.Extensions composite-index limitation already documented for
        // JobCustomField) — see DuplicateSpamBlocklistEntryException's own doc comment.
        var duplicate = await TenantContext.SpamBlocklistEntry.AsNoTracking()
            .AnyAsync(x => x.Type == model.Type && x.Value == valueLower);
        if (duplicate)
            throw new DuplicateSpamBlocklistEntryException(
                $"A {model.Type} blocklist entry for '{valueLower}' already exists.");

        var entity = new TenantDataContext.Entity.SpamBlocklistEntry
        {
            Type = model.Type,
            Value = valueLower,
            Notes = model.Notes,
            AddedByUserId = UserContextService.UserId,
        };

        TenantContext.SpamBlocklistEntry.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task RemoveBlocklistEntry(Guid id)
    {
        var entity = await TenantContext.SpamBlocklistEntry
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(RemoveBlocklistEntry));

        // Plain delete — unlike OutcomeReasonService.Delete, nothing else in this schema
        // references SpamBlocklistEntry, so no Restrict-style reference check is needed.
        TenantContext.SpamBlocklistEntry.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    public async Task<bool> IsBlocklisted(string? email, string? ipAddress)
    {
        var emailLower = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
        var domainLower = ExtractDomain(emailLower);

        return await TenantContext.SpamBlocklistEntry.AsNoTracking().AnyAsync(x =>
            (emailLower != null && x.Type == SpamBlocklistEntryTypeConstants.Email && x.Value == emailLower) ||
            (domainLower != null && x.Type == SpamBlocklistEntryTypeConstants.EmailDomain && x.Value == domainLower) ||
            (ipAddress != null && x.Type == SpamBlocklistEntryTypeConstants.IpAddress && x.Value == ipAddress));
    }

    public async Task<string?> EvaluateHeuristics(Guid candidateId, Guid jobId, string? email, string? phone, string? ipAddress)
    {
        var windowMinutes = configuration.GetValue("ApplicationIntegrityVelocityWindowMinutes", 60);
        var windowStart = DateTime.UtcNow.AddMinutes(-windowMinutes);

        // 1. IP velocity (Decision 2/5) — AuditEntry already carries this request's IP on every
        // Ticket-create row (Session 0/Decision 2's confirmed finding); no IgnoreQueryFilters
        // needed, AuditEntry has no query filter of its own.
        // Chunk 46e: skipped for a machine push (ipAddress null). The count also ignores every audit row written by an
        // integration client (ActorIntegrationClientId set): those rows carry the board's server IP, so they must not make
        // a person applying on the career site from the same address look like a burst.
        if (ipAddress != null)
        {
            var ipCount = await TenantContext.AuditEntry.AsNoTracking()
                .Where(x => x.SubjectType == AuditSubjectTypeConstants.Ticket
                         && x.Action == AuditActionConstants.Create
                         && x.IpAddress == ipAddress
                         && x.ActorIntegrationClientId == null
                         && x.OccurredAt >= windowStart)
                .CountAsync();

            var ipThreshold = configuration.GetValue("ApplicationIntegrityIpVelocityThreshold", 5);
            if (ipCount >= ipThreshold)
                return $"{ipCount} applications from this IP address in the last {windowMinutes} minutes.";
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            var emailLower = email.Trim().ToLowerInvariant();
            var domain = ExtractDomain(emailLower);

            // 2. Email-domain velocity (Decision 5) — a live query against Ticket/Candidate
            // (domain isn't a captured audit field), with an explicit, self-documented
            // .IgnoreQueryFilters() (the third such call site in this codebase, after
            // RetentionPurgeService's purge worker and RecordKeepingService's comparable-position
            // query) so a batch of spam tickets a recruiter already tombstoned still counts
            // toward the pattern. In-memory suffix match on the already-narrow, window-bounded
            // result set — no SQL-level domain-extraction expression needed.
            if (domain != null)
            {
                var recentEmails = await TenantContext.Ticket.IgnoreQueryFilters().AsNoTracking()
                    .Where(x => x.CreatedTimestamp >= windowStart)
                    .Join(TenantContext.Candidate.IgnoreQueryFilters(), t => t.CandidateId, c => c.Id, (t, c) => c.Email)
                    .ToListAsync();

                var domainCount = recentEmails.Count(x => x != null && x.EndsWith("@" + domain, StringComparison.OrdinalIgnoreCase));

                var domainThreshold = configuration.GetValue("ApplicationIntegrityEmailDomainVelocityThreshold", 10);
                if (domainCount >= domainThreshold)
                    return $"{domainCount} applications from the {domain} email domain in the last {windowMinutes} minutes.";
            }

            // 3. Cross-job duplicate (Decision 4a) — same email (candidateId), more distinct
            // jobs than a genuine job search would produce within the window.
            var distinctJobCount = await TenantContext.Ticket.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.CandidateId == candidateId && x.CreatedTimestamp >= windowStart)
                .Select(x => x.JobId)
                .Distinct()
                .CountAsync();

            var crossJobThreshold = configuration.GetValue("ApplicationIntegrityCrossJobDuplicateThreshold", 3);
            if (distinctJobCount >= crossJobThreshold)
                return $"This candidate has applied to {distinctJobCount} distinct jobs in the last {windowMinutes} minutes.";
        }

        // 4. Phone reuse (Decision 4b) — the same Phone value already recorded against a
        // *different* Candidate row.
        if (!string.IsNullOrWhiteSpace(phone))
        {
            var phoneReused = await TenantContext.Candidate.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(x => x.Id != candidateId && x.Phone == phone);

            if (phoneReused)
                return "This phone number is already associated with a different candidate record.";
        }

        return null;
    }

    public async Task<HashSet<string>> BlockedEmails(IReadOnlyCollection<string> emails)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var normalized = emails
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (normalized.Count == 0)
            return result;

        var domains = normalized.Select(ExtractDomain).Where(x => x != null).Select(x => x!).Distinct(StringComparer.Ordinal).ToList();

        var entries = await TenantContext.SpamBlocklistEntry.AsNoTracking()
            .Where(x => (x.Type == SpamBlocklistEntryTypeConstants.Email && normalized.Contains(x.Value)) ||
                        (x.Type == SpamBlocklistEntryTypeConstants.EmailDomain && domains.Contains(x.Value)))
            .Select(x => new { x.Type, x.Value })
            .ToListAsync();

        var blockedEmails = entries.Where(x => x.Type == SpamBlocklistEntryTypeConstants.Email).Select(x => x.Value).ToHashSet(StringComparer.Ordinal);
        var blockedDomains = entries.Where(x => x.Type == SpamBlocklistEntryTypeConstants.EmailDomain).Select(x => x.Value).ToHashSet(StringComparer.Ordinal);

        foreach (var email in normalized)
        {
            var domain = ExtractDomain(email);
            if (blockedEmails.Contains(email) || (domain != null && blockedDomains.Contains(domain)))
                result.Add(email);
        }

        return result;
    }

    public async Task<Dictionary<Guid, string?>> EvaluateHeuristicsBatch(IReadOnlyList<ApplicationHeuristicInput> items)
    {
        var results = new Dictionary<Guid, string?>(items.Count);
        if (items.Count == 0)
            return results;

        var windowMinutes = configuration.GetValue("ApplicationIntegrityVelocityWindowMinutes", 60);
        var windowStart = DateTime.UtcNow.AddMinutes(-windowMinutes);
        var domainThreshold = configuration.GetValue("ApplicationIntegrityEmailDomainVelocityThreshold", 10);
        var crossJobThreshold = configuration.GetValue("ApplicationIntegrityCrossJobDuplicateThreshold", 3);

        var emailsLower = items.Select(x => string.IsNullOrWhiteSpace(x.Email) ? null : x.Email.Trim().ToLowerInvariant()).ToList();
        var domains = emailsLower.Select(ExtractDomain).ToList();

        // Query 1: the candidate emails of every ticket created in the window (domain velocity), as EvaluateHeuristics reads
        // them; grouped by domain in memory below.
        var recentEmails = new List<string>();
        if (domains.Any(x => x != null))
        {
            recentEmails = (await TenantContext.Ticket.IgnoreQueryFilters().AsNoTracking()
                    .Where(x => x.CreatedTimestamp >= windowStart)
                    .Join(TenantContext.Candidate.IgnoreQueryFilters(), t => t.CandidateId, c => c.Id, (t, c) => c.Email)
                    .ToListAsync())
                .Where(x => x != null).Select(x => x!).ToList();
        }
        var databaseDomainCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var domain in domains.Where(x => x != null).Select(x => x!).Distinct(StringComparer.Ordinal))
            databaseDomainCounts[domain] = recentEmails.Count(x => x.EndsWith("@" + domain, StringComparison.OrdinalIgnoreCase));

        // Query 2: the distinct (candidate, job) pairs of the window's tickets for the batch's candidates (cross-job).
        var databaseJobs = new Dictionary<Guid, HashSet<Guid>>();
        if (emailsLower.Any(x => x != null))
        {
            var candidateIds = items.Where((_, i) => emailsLower[i] != null).Select(x => x.CandidateId).Distinct().ToList();
            var pairs = await TenantContext.Ticket.IgnoreQueryFilters().AsNoTracking()
                .Where(x => candidateIds.Contains(x.CandidateId) && x.CreatedTimestamp >= windowStart)
                .Select(x => new { x.CandidateId, x.JobId })
                .Distinct()
                .ToListAsync();
            foreach (var pair in pairs)
            {
                if (!databaseJobs.TryGetValue(pair.CandidateId, out var jobs))
                    databaseJobs[pair.CandidateId] = jobs = new HashSet<Guid>();
                jobs.Add(pair.JobId);
            }
        }

        // Query 3: the existing candidate rows that carry any of the batch's phone numbers (phone reuse).
        var phones = items.Where(x => !string.IsNullOrWhiteSpace(x.Phone)).Select(x => x.Phone!).Distinct(StringComparer.Ordinal).ToList();
        var phoneOwners = new List<(Guid Id, string Phone)>();
        if (phones.Count > 0)
        {
            phoneOwners = (await TenantContext.Candidate.IgnoreQueryFilters().AsNoTracking()
                    .Where(x => x.Phone != null && phones.Contains(x.Phone))
                    .Select(x => new { x.Id, x.Phone })
                    .ToListAsync())
                .Select(x => (x.Id, x.Phone!)).ToList();
        }

        // Running state of the earlier items of this batch (what their committed tickets/candidates would add).
        var batchDomainEmails = new List<string>();                  // trimmed, lower-cased emails of earlier items
        var batchJobs = new Dictionary<Guid, HashSet<Guid>>();       // candidate -> jobs of earlier items
        var batchPhones = new List<(Guid CandidateId, string Phone)>();

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var emailLower = emailsLower[i];
            var domain = domains[i];
            string? reason = null;

            if (emailLower != null)
            {
                if (domain != null)
                {
                    var domainCount = databaseDomainCounts[domain]
                        + batchDomainEmails.Count(x => x.EndsWith("@" + domain, StringComparison.OrdinalIgnoreCase));
                    if (domainCount >= domainThreshold)
                        reason = $"{domainCount} applications from the {domain} email domain in the last {windowMinutes} minutes.";
                }

                if (reason == null)
                {
                    var jobs = new HashSet<Guid>();
                    if (databaseJobs.TryGetValue(item.CandidateId, out var fromDatabase))
                        jobs.UnionWith(fromDatabase);
                    if (batchJobs.TryGetValue(item.CandidateId, out var fromBatch))
                        jobs.UnionWith(fromBatch);
                    if (jobs.Count >= crossJobThreshold)
                        reason = $"This candidate has applied to {jobs.Count} distinct jobs in the last {windowMinutes} minutes.";
                }
            }

            if (reason == null && !string.IsNullOrWhiteSpace(item.Phone))
            {
                var phone = item.Phone;
                var phoneReused = phoneOwners.Any(x => x.Id != item.CandidateId && x.Phone == phone)
                    || batchPhones.Any(x => x.CandidateId != item.CandidateId && x.Phone == phone);
                if (phoneReused)
                    reason = "This phone number is already associated with a different candidate record.";
            }

            results[item.Key] = reason;

            // This item's ticket and candidate now count for the items after it.
            if (emailLower != null)
                batchDomainEmails.Add(emailLower);
            if (!batchJobs.TryGetValue(item.CandidateId, out var own))
                batchJobs[item.CandidateId] = own = new HashSet<Guid>();
            own.Add(item.JobId);
            if (!string.IsNullOrWhiteSpace(item.Phone))
                batchPhones.Add((item.CandidateId, item.Phone));
        }

        return results;
    }

    private static string? ExtractDomain(string? emailLower)
    {
        if (emailLower == null)
            return null;

        var atIndex = emailLower.IndexOf('@');
        return atIndex >= 0 && atIndex < emailLower.Length - 1 ? emailLower[(atIndex + 1)..] : null;
    }
}
