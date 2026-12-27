namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 59b: the demo hotlists, created through <see cref="HotlistService"/> after the board configuration. Healthcare tenants only (a hotlist of "hot ICU RNs" is what a staffing recruiter keeps):
/// <list type="bullet">
/// <item>"Hot ICU RNs - available Nov": the admin's list of 15 candidates (those who applied to the ICU job first, then other nursing applicants), shared with the whole team. The ICU job and its nurse
/// manager contact are on it too, so the page shows all three kinds.</item>
/// <item>"Call this week": the admin's private list of a job, two client contacts and three candidates.</item>
/// <item>"Weekend float pool": a recruiter's own list shared with the company, to show a list someone else owns (read-only for the admin).</item>
/// </list>
/// Candidates are picked from the real applications already seeded, so the lists are never empty and never name a candidate who does not exist.
/// </summary>
public static class HotlistStory
{
    public const string HotIcuName = "Hot ICU RNs - available Nov";
    public const string CallThisWeekName = "Call this week";
    public const string FloatPoolName = "Weekend float pool";

    public static async Task Run(SeedContext ctx, DateTime start)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        var t = start;
        DateTime Next()
        {
            var at = ctx.Clamp(t);
            t = t.AddSeconds(3);
            return at;
        }

        var admin = ctx.AdminKey;
        var recruiter = ctx.Profile.Users.FirstOrDefault(x => x.Role == DemoUserRole.Recruiter)?.Key ?? admin;

        await TenantSetup.Step(ctx, Next(), async () =>
        {
            // Candidates by how well they fit "ICU": applicants to an ICU job first, then every other applicant, each once, newest application first.
            // The specialty column is case-insensitive (a non-deterministic collation), which Postgres cannot LIKE: pick the ICU jobs here, not in SQL.
            var jobs = await ctx.TenantContext.Job.AsNoTracking().OrderBy(x => x.CreatedTimestamp).Select(x => new { x.Id, x.Specialty }).ToListAsync();
            var icuJobIds = jobs.Where(x => x.Specialty != null && x.Specialty.Contains("ICU", StringComparison.OrdinalIgnoreCase)).Select(x => x.Id).ToList();
            var applicants = await ctx.TenantContext.Ticket.AsNoTracking()
                .OrderByDescending(x => x.CreatedTimestamp)
                .Select(x => new { x.CandidateId, x.JobId })
                .ToListAsync();
            var ordered = applicants.Where(x => icuJobIds.Contains(x.JobId)).Select(x => x.CandidateId)
                .Concat(applicants.Where(x => !icuJobIds.Contains(x.JobId)).Select(x => x.CandidateId))
                .Distinct()
                .ToList();
            if (ordered.Count == 0)
                return;

            Guid? icuJob = icuJobIds.Count > 0 ? icuJobIds[0] : null;
            var contactRows = await ctx.TenantContext.ClientContact.AsNoTracking().Where(x => x.IsActive).Select(x => new { x.Id, x.Title, x.LastName }).ToListAsync();
            var contacts = contactRows.OrderByDescending(x => x.Title != null && x.Title.Contains("ICU", StringComparison.OrdinalIgnoreCase)).ThenBy(x => x.LastName, StringComparer.OrdinalIgnoreCase).Select(x => x.Id).Take(2).ToList();

            ctx.As(admin);
            var hot = await ctx.Hotlists.Create(new SaveHotlistModel
            {
                Name = HotIcuName,
                Description = "Nurses to call first when an ICU order opens. Reviewed Monday.",
                ShareScope = SavedViewShareScopeConstants.Tenant,
            });
            await ctx.Hotlists.AddItems(hot.Id, new AddHotlistItemsModel
            {
                CandidateIds = ordered.Take(15).ToList(),
                JobIds = icuJob is { } job ? [job] : null,
                ClientContactIds = contacts.Take(1).ToList(),
            });

            var call = await ctx.Hotlists.Create(new SaveHotlistModel { Name = CallThisWeekName, Description = "Follow-ups before Friday.", ShareScope = SavedViewShareScopeConstants.Private });
            await ctx.Hotlists.AddItems(call.Id, new AddHotlistItemsModel
            {
                CandidateIds = ordered.Skip(15).Take(3).ToList(),
                JobIds = icuJob is { } icu ? [icu] : null,
                ClientContactIds = contacts,
            });

            if (ctx.Users.ContainsKey(recruiter) && !string.Equals(recruiter, admin, StringComparison.OrdinalIgnoreCase))
            {
                ctx.As(recruiter);
                var floatPool = await ctx.Hotlists.Create(new SaveHotlistModel { Name = FloatPoolName, Description = "Float nurses who said yes to weekend shifts.", ShareScope = SavedViewShareScopeConstants.Tenant });
                await ctx.Hotlists.AddItems(floatPool.Id, new AddHotlistItemsModel { CandidateIds = ordered.Skip(6).Take(6).ToList() });
            }

            // Read them back the way the Hotlists page does (list, then a searched page of one), so a seed run also proves those queries on PostgreSQL.
            ctx.As(admin);
            var lists = (await ctx.Hotlists.List()).Items;
            var page = await ctx.Hotlists.ListItems(hot.Id, new HotlistItemListQueryModel { Search = "a", PageSize = 5 });
            ctx.Logger.LogInformation("Hotlists: {Lists} visible to the admin ({Items} entries on '{Hot}', {Matching} matching a search)", lists.Count, lists.Sum(x => x.ItemCount), HotIcuName, page.TotalItems);
        });
    }
}
