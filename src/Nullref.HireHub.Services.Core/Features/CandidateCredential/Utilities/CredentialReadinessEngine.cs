using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>The facts about one ticket that readiness needs. Callers that already loaded the ticket (the board signals) pass these in so no extra ticket query runs.</summary>
public sealed class ReadinessTicket
{
    public Guid TicketId { get; init; }

    public Guid JobId { get; init; }

    /// <summary>The candidate's email; the wallet is found by it (decision D4 of MOBILE-APP-PLAN.md: credentials belong to the person, keyed by email). Null or blank means no wallet.</summary>
    public string? CandidateEmail { get; init; }

    public DateTime? JobStartDate { get; init; }

    public int? JobDurationWeeks { get; init; }

    /// <summary>The last day of the assignment when the check is for a placement (Chunk 64b): a credential must be valid through this day (it may expire on it). Null (the default, and what every board, workflow and
    /// drawer caller leaves) means the job's start plus its duration.</summary>
    public DateOnly? EndsOn { get; init; }
}

/// <summary>One requirement of a ticket's job, judged. <see cref="Verdict"/> carries the reason it is not ready, or null. <see cref="Source"/> says whether the job, its facility or its client asks for it (Chunk 57c).</summary>
public sealed record EvaluatedRequirement(Guid TypeId, string Name, bool IsRequired, int SortOrder, ReadinessVerdict Verdict, CredentialRequirementSourceConstants Source = CredentialRequirementSourceConstants.Job);

/// <summary>
/// Chunk 53a: reads the job requirements and the candidates' wallets for a whole batch of tickets and judges each requirement with <see cref="CredentialReadinessRules"/>.
/// Chunk 57c: a job's requirements are its own plus those of its client and its facility (<c>ClientCredentialRequirement</c>), merged by <see cref="CredentialRequirementRules.Merge"/>
/// (the job's row wins, then the facility's, then the client's), so every consumer (pills, warning, block, drawer, desk tile) gets them. Three queries however many tickets there
/// are: the jobs' own requirements, the client and facility requirements of the jobs' facilities, then the wallet credentials of the required types for the candidates' emails (the
/// wallet query is skipped when no job has a requirement, and the requirement queries when there is no ticket). It takes the context rather than being a service so the
/// board signals and the workflow's transition-rule check can use the very same code without a new constructor dependency (like <see cref="CredentialChecklists"/>).
/// It does no permission check: the caller must already have established that the viewer may see the tickets.
/// </summary>
public static class CredentialReadinessEngine
{
    /// <summary>Every requirement (required, and nice-to-have when <paramref name="includeOptional"/>) of each ticket's job, judged; tickets whose job has none are absent.
    /// Within a ticket the required items come first, then by the type's sort order and name.</summary>
    public static async Task<Dictionary<Guid, List<EvaluatedRequirement>>> Evaluate(
        TenantDataContextType context, IReadOnlyCollection<ReadinessTicket> tickets, DateOnly today, bool includeOptional)
    {
        var result = new Dictionary<Guid, List<EvaluatedRequirement>>();
        if (tickets.Count == 0)
            return result;

        var jobIds = tickets.Select(x => x.JobId).Distinct().ToList();
        // Every row is read, nice-to-have ones too: the precedence (a job's "nice to have" overrides its client's "required") must be decided before the optional ones are dropped.
        var requirements = MergeByJob(await LoadRequirementRows(context, jobIds)).Where(x => includeOptional || x.IsRequired).ToList();
        if (requirements.Count == 0)
            return result;

        var requirementsByJob = requirements.ToLookup(x => x.JobId);
        var withRequirements = tickets.Where(x => requirementsByJob.Contains(x.JobId)).ToList();
        var emails = withRequirements.Select(x => NormalizeEmail(x.CandidateEmail)).Where(x => x != null).Select(x => x!).Distinct().ToList();
        var typeIds = requirements.Select(x => x.TypeId).Distinct().ToList();

        var wallet = await LoadWallet(context, emails, typeIds);
        var walletByPersonAndType = wallet.ToLookup(x => (x.Email, x.TypeId), x => new ReadinessCredential(x.Status, x.ExpiresOn));

        foreach (var ticket in withRequirements)
        {
            var checkDate = CredentialReadinessRules.CheckDate(ticket.JobStartDate, today);
            var jobEnd = ticket.EndsOn ?? CredentialReadinessRules.JobEnd(checkDate, ticket.JobDurationWeeks);
            var email = NormalizeEmail(ticket.CandidateEmail);

            result[ticket.TicketId] = requirementsByJob[ticket.JobId]
                .OrderByDescending(x => x.IsRequired)
                .ThenBy(x => x.SortOrder)
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => new EvaluatedRequirement(
                    x.TypeId,
                    x.Name,
                    x.IsRequired,
                    x.SortOrder,
                    CredentialReadinessRules.Evaluate(email == null ? [] : walletByPersonAndType[(email, x.TypeId)], checkDate, jobEnd),
                    x.Source))
                .ToList();
        }

        return result;
    }

    /// <summary>The readiness of each ticket whose job has at least one REQUIRED credential; tickets without one are absent (the card shows no pill for them).</summary>
    public static async Task<Dictionary<Guid, CredentialReadinessModel>> ForTickets(
        TenantDataContextType context, IReadOnlyCollection<ReadinessTicket> tickets, DateOnly today)
    {
        var evaluated = await Evaluate(context, tickets, today, includeOptional: false);
        return evaluated.ToDictionary(x => x.Key, x => ToModel(x.Value));
    }

    /// <summary>Chunk 70: the requirement rows of the given jobs, unmerged and with the nice-to-have ones: the jobs' own, then those of the jobs' clients and facilities (<c>ClientCredentialRequirement</c>). Two queries, none when
    /// <paramref name="jobIds"/> is empty. Feed the rows (optionally filtered by <see cref="RequirementRow.CreatedTimestamp"/>) to <see cref="MergeByJob"/>.</summary>
    public static async Task<List<RequirementRow>> LoadRequirementRows(TenantDataContextType context, IReadOnlyCollection<Guid> jobIds)
    {
        if (jobIds.Count == 0)
            return [];

        var requirements = await context.JobCredentialRequirement.AsNoTracking()
            .Where(x => jobIds.Contains(x.JobId))
            .Select(x => new RequirementRow
            {
                JobId = x.JobId,
                TypeId = x.CredentialTypeId,
                Name = x.CredentialType!.Name,
                SortOrder = x.CredentialType!.SortOrder,
                IsRequired = x.IsRequired,
                Source = CredentialRequirementSourceConstants.Job,
                CreatedTimestamp = x.CreatedTimestamp,
            })
            .ToListAsync();
        requirements.AddRange(await (
                from job in context.Job.AsNoTracking()
                where jobIds.Contains(job.Id) && job.FacilityId != null
                from row in context.ClientCredentialRequirement.AsNoTracking()
                where row.ClientId == job.ClientFacility!.ClientId && (row.FacilityId == null || row.FacilityId == job.FacilityId)
                select new RequirementRow
                {
                    JobId = job.Id,
                    TypeId = row.CredentialTypeId,
                    Name = row.CredentialType!.Name,
                    SortOrder = row.CredentialType!.SortOrder,
                    IsRequired = row.IsRequired,
                    Source = row.FacilityId == null ? CredentialRequirementSourceConstants.Client : CredentialRequirementSourceConstants.Facility,
                    CreatedTimestamp = row.CreatedTimestamp,
                })
            .ToListAsync());
        return requirements;
    }

    /// <summary>Chunk 70: the wallet credentials of the given types held by the given candidates (<paramref name="emails"/> are normalised, see <see cref="NormalizeEmail"/>). One query; none when there is no email or no type.</summary>
    public static async Task<List<WalletRow>> LoadWallet(TenantDataContextType context, IReadOnlyCollection<string> emails, IReadOnlyCollection<Guid> typeIds)
        => emails.Count == 0 || typeIds.Count == 0
            ? []
            : await context.CandidateCredential.AsNoTracking()
                .Where(x => typeIds.Contains(x.CredentialTypeId) && emails.Contains(x.Party!.CandidateEmail!))
                .Select(x => new WalletRow
                {
                    Email = x.Party!.CandidateEmail!,
                    TypeId = x.CredentialTypeId,
                    Status = x.Status,
                    ExpiresOn = x.ExpiresOn,
                    CreatedTimestamp = x.CreatedTimestamp,
                    ReviewedAt = x.ReviewedAt,
                })
                .ToListAsync();

    /// <summary>Per job, one row per credential type: the job's own row, else its facility's, else its client's (<see cref="CredentialRequirementRules.Merge"/>).</summary>
    public static IEnumerable<RequirementRow> MergeByJob(IEnumerable<RequirementRow> rows)
    {
        foreach (var job in rows.GroupBy(x => x.JobId))
        {
            var winners = CredentialRequirementRules.Merge(job.Select(x => new RequirementClaim(x.TypeId, x.IsRequired, x.Source)));
            foreach (var winner in winners)
                yield return job.First(x => x.TypeId == winner.TypeId && x.Source == winner.Source);
        }
    }

    /// <summary>The counts and the missing list from judged requirements; only the required ones count.</summary>
    public static CredentialReadinessModel ToModel(IEnumerable<EvaluatedRequirement> requirements)
    {
        var required = requirements.Where(x => x.IsRequired).ToList();
        var missing = required
            .Where(x => x.Verdict.Reason != null)
            .Select(x => new CredentialReadinessMissingModel { TypeId = x.TypeId, Name = x.Name, Reason = x.Verdict.Reason!.Value })
            .ToList();

        return new CredentialReadinessModel { Required = required.Count, Satisfied = required.Count - missing.Count, Missing = missing };
    }

    /// <summary>The wallet owner key: the trimmed lower-case email (what <c>Party.CandidateEmail</c> stores), or null for none.</summary>
    public static string? NormalizeEmail(string? email) => string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    /// <summary>One requirement of a job as one source (the job, its facility or its client) states it, before the merge.</summary>
    public sealed class RequirementRow
    {
        public Guid JobId { get; init; }
        public Guid TypeId { get; init; }
        public string Name { get; init; } = string.Empty;
        public int SortOrder { get; init; }
        public bool IsRequired { get; init; }
        public CredentialRequirementSourceConstants Source { get; init; }

        /// <summary>When the requirement row was created (Chunk 70: a requirement applies to the days from then on).</summary>
        public DateTime CreatedTimestamp { get; init; }
    }

    /// <summary>One wallet credential of one candidate, as the readiness and completeness reports read it.</summary>
    public sealed class WalletRow
    {
        public string Email { get; init; } = string.Empty;
        public Guid TypeId { get; init; }
        public CandidateCredentialStatusConstants Status { get; init; }
        public DateOnly? ExpiresOn { get; init; }

        /// <summary>When the credential was uploaded (Chunk 70).</summary>
        public DateTime CreatedTimestamp { get; init; }

        /// <summary>When staff last reviewed it (verified or rejected); null while unreviewed (Chunk 70).</summary>
        public DateTime? ReviewedAt { get; init; }
    }
}
