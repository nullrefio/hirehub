namespace Nullref.HireHub.MockData.Seeding;

/// <summary>An invented candidate. <see cref="CandidateId"/> is filled in by whichever step creates
/// the Candidate row; a later application by the same person (a second job) reuses it.</summary>
public sealed class Person
{
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string Email { get; init; }
    public required string Phone { get; set; }
    public required string CurrentCompany { get; init; }
    /// <summary>Their current professional title (e.g. "Senior Data Analyst").</summary>
    public required string CurrentTitle { get; init; }
    public required int YearsExperience { get; init; }
    public Guid CandidateId { get; set; }
    public string FullName => $"{FirstName} {LastName}";
    /// <summary>The ticket/board-card headline: what they do and where ("Senior Data Analyst at Quartzline").</summary>
    public string Headline => $"{CurrentTitle} at {CurrentCompany}";

    public static Person Create(SeedContext ctx, JobFamily? family = null)
    {
        var rng = ctx.Rng;
        var first = rng.Pick(Pools.FirstNames);
        var last = rng.Pick(Pools.LastNames);
        var local = $"{first}.{last}".ToLowerInvariant().Replace(" ", "").Replace("'", "").Replace("-", "");
        string email;
        var n = 0;
        do
        {
            var suffix = n == 0 ? "" : rng.Next(2, 99).ToString();
            email = $"{local}{suffix}@{rng.Pick(ctx.Profile.CandidateEmailDomains)}";
            n++;
        } while (!ctx.UsedEmails.Add(email));

        string phone;
        do phone = $"+1 {rng.Pick(ctx.Profile.AreaCodes)}-555-01{rng.Next(0, 100):00}";
        while (!ctx.UsedPhones.Add(phone));

        var years = rng.Next(1, 15);
        var titleFamily = family ?? rng.Pick(ctx.Profile.Jobs).Family;
        var title = rng.Pick(Pools.CurrentTitles[titleFamily]);
        var seniorityApplies = years >= 8 && titleFamily is not (JobFamily.Clinical or JobFamily.PatientServices)
            && !new[] { "Manager", "Lead", "Controller", "Associate", "Senior", "Assistant" }.Any(title.Contains);
        if (seniorityApplies) title = "Senior " + title;

        return new Person
        {
            FirstName = first,
            LastName = last,
            Email = email,
            Phone = phone,
            CurrentCompany = rng.Pick(Pools.CompaniesFor(ctx.Profile.IsHealthcare)),
            CurrentTitle = title,
            YearsExperience = years,
        };
    }
}
