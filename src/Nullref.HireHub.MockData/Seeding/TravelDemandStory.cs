namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 68b: open orders at the Summit Travel Health Network facilities (the 68a travel client), so the demand and supply-vs-demand maps colour states outside the Pacific Northwest. A late post-pass
/// (runs from <see cref="Finishing"/> right after <see cref="GeographyStory"/>), through the real <c>JobService</c> as the job's recruiter and the administrator (create, request openings, approve, open, post), with
/// no applicants and no random numbers, so it shifts no draw of the shared Rng and no earlier read-back. Cedar Grove only (the tenant that has the client).
/// <list type="bullet">
/// <item>Seattle WA: Outpatient Orthopedics x2 (the two WA physical therapists on the bench are the only supply: a small-N cell).</item>
/// <item>Boise ID: Med/Surg x1, Sacramento CA: Telemetry x2, Austin TX: Med/Surg x1, Phoenix AZ: Critical Care (ICU) x3 (nobody on the bench is counted there: gaps).</item>
/// </list>
/// </summary>
public static class TravelDemandStory
{
    private sealed record Order(string Title, string Specialty, string Facility, string Location, int Openings, string RecruiterKey, int CompMin, int CompMax);

    private static readonly Order[] Orders =
    [
        new("Travel PT - Outpatient Orthopedics", "Outpatient Orthopedics", "Cascade Sound Medical Center", "Seattle, WA", 2, "mara", 2100, 2400),
        new("Travel RN - Med/Surg", "Med/Surg", "Owyhee Ridge Regional Hospital", "Boise, ID", 1, "mara", 2000, 2300),
        new("Travel RN - Telemetry", "Telemetry", "Delta Oaks Medical Center", "Sacramento, CA", 2, "luis", 2400, 2800),
        new("Travel RN - Critical Care (ICU)", "Critical Care (ICU)", "Saguaro Flats Hospital", "Phoenix, AZ", 3, "luis", 2500, 2900),
        new("Travel RN - Med/Surg", "Med/Surg", "Barton Bluff Medical Center", "Austin, TX", 1, "mara", 2100, 2450),
    ];

    public static async Task Run(SeedContext ctx, DateTime at)
    {
        var orders = Orders.Where(x => ctx.FacilityIdFor(x.Facility) != null && ctx.Users.ContainsKey(x.RecruiterKey)).ToList();
        if (orders.Count == 0)
            return;

        await TenantSetup.Step(ctx, ctx.Clamp(at), async () =>
        {
            var pipelineId = ctx.Pipelines["default"].PipelineId;
            foreach (var order in orders)
            {
                ctx.As(order.RecruiterKey);
                var created = await ctx.Job.Create(new CreateJobModel
                {
                    Title = order.Title,
                    PipelineId = pipelineId,
                    Description = $"A 13-week travel contract at {order.Facility}, {order.Location}.\n\nWhat you'll do\n- Cover the unit as part of the care team\n- Document in the hospital's EHR",
                    Location = order.Location,
                    CompensationMin = order.CompMin,
                    CompensationMax = order.CompMax,
                    CompensationCurrency = "USD",
                    CompensationPeriod = CompensationPeriodConstants.Weekly,
                    Specialty = order.Specialty,
                    Facility = order.Facility,
                    FacilityId = ctx.FacilityIdFor(order.Facility),
                    Summary = $"13-week travel contract, {order.Specialty}, {order.Location}.",
                    EmploymentType = "Travel Contract",
                    DurationWeeks = 13,
                    Shift = "Nights, 12-hour shifts, 36 hours",
                });
                await ctx.Job.SetRecruiter(created.Id, new SetJobRecruiterModel { RecruiterUserId = ctx.Users[order.RecruiterKey] });
                for (var i = 0; i < order.Openings; i++)
                    await ctx.Job.CreateOpening(created.Id, new CreateOpeningModel());

                ctx.As(ctx.AdminKey);
                foreach (var opening in (await ctx.Job.ListOpenings(created.Id)).Items)
                    await ctx.Job.ApproveOpening(created.Id, new ApproveOpeningJobModel { OpeningId = opening.Id });
                await ctx.Job.RecordEvent(created.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Approved, Note = "Order confirmed by the network coordinator." });

                ctx.As(order.RecruiterKey);
                await ctx.Job.RecordEvent(created.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Opened });
                await ctx.Job.RecordEvent(created.Id, new RecordEventJobModel { EventType = JobEventTypeConstants.Posted, Note = "Posted to the career site and job boards." });
            }

            ctx.Logger.LogInformation("Travel demand: {Jobs} open orders at Summit Travel Health Network facilities ({Openings} openings).", orders.Count, orders.Sum(x => x.Openings));
        });
    }
}
