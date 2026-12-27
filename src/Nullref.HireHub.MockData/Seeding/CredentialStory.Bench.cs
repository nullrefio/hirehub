using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 66a: the bench story. About twenty clinicians who are free to start in the next few weeks, so the supply-vs-demand grid has something to compare with the open openings (Cedar Grove only). Every step goes through the same services
/// as the rest of the story: a recruiter adds the person to the agency database (<c>ctx.Candidate.Create</c>), the person uploads each licence as themselves and a recruiter verifies it (like <see cref="ScheduleLicenceSpread"/>), and the
/// person saves their availability as themselves (fresh: confirmed 1 to 9 days ago, a window starting 3 to 20 days from now). Uses no random numbers for the data (only a private Rng for the business-hours jitter of the reviews), so it shifts
/// no other draw and the figures below are stable.
///
/// <list type="table">
/// <item><term>7 ICU</term><description>"ICU" x4 / "Critical Care (ICU)" x3; four NLC licences home TX, two TX licences, one NLC licence home AZ; prefer TX (5) or TX and AZ (2): ICU x TX is a strong surplus (7 people, no ICU job in TX).</description></item>
/// <item><term>5 Med/Surg</term><description>An Oregon licence each, one of them expired 30 days ago (so that person has no valid state and sits in the Unknown-state column); prefer OR. Med/Surg x WA has open openings and nobody to send: strong unmet.</description></item>
/// <item><term>4 Orthopedics</term><description>"Orthopedics" x2 / "Outpatient Orthopedics" x2; two OR licences, two WA licences; prefer OR and WA; Chunk 66b gives the two WA licensees a Verified "PT Compact privilege" for OR (expiring with the WA licence), so they also count in OR and are the privilege bucket on an Oregon PT job.</description></item>
/// <item><term>2 stale ICU</term><description>NLC licence home TX, availability confirmed 40 days ago: left out and counted as stale.</description></item>
/// <item><term>1 busy</term><description>A Telemetry nurse of the spread story whose live assignment covers her whole window: left out and counted as busy.</description></item>
/// <item><term>1 Med/Surg (NLC)</term><description>Chunk 66b: a compact (NLC) licence home TX as her only licence; prefers OR (outside her licensed states, so counted in the outside-preference figure). Oregon is not an NLC member: on the Oregon Med/Surg job she needs a new licence.</description></item>
/// <item><term>1 Telemetry</term><description>No licence on file; prefers OR: the Unknown-state column and a supply-only row.</description></item>
/// </list>
/// </summary>
public static partial class CredentialStory
{
    private sealed record BenchPlan(string First, string Last, string Specialty, (string Type, string State, int ExpiresInDays)[] Licences, string[] Preferred, int WindowStartInDays, int ConfirmedDaysAgo);

    private static readonly (string Type, string State, int ExpiresInDays)[] NoLicences = [];

    /// <summary>The bench, in a fixed order; the first 17 are on the bench, the next 2 stale, the last (Chunk 66b) on the bench again. The busy nurse is separate. Window starts and confirmation ages are spread by position (3 to 20 days, 1 to 9 days).</summary>
    private static readonly BenchPlan[] BenchPlans =
    [
        // ICU: 7 people, all counted in TX.
        new("Marisol", "Whitcombe", "ICU", [(CompactLicence, "TX", 410)], ["TX", "AZ"], 3, 1),
        new("Dwayne", "Kessler", "ICU", [(CompactLicence, "TX", 520)], ["TX", "AZ"], 5, 2),
        new("Priyanka", "Venkataraman", "Critical Care (ICU)", [(CompactLicence, "TX", 365)], ["TX"], 7, 3),
        new("Tobias", "Lindqvist", "ICU", [(CompactLicence, "TX", 610)], ["TX"], 9, 4),
        new("Genevieve", "Okafor", "Critical Care (ICU)", [(StateLicence, "TX", 300)], ["TX"], 11, 5),
        new("Rafael", "Montenegro", "ICU", [(StateLicence, "TX", 450)], ["TX"], 13, 6),
        new("Annika", "Sorensen", "Critical Care (ICU)", [(CompactLicence, "AZ", 380)], ["TX"], 15, 7),
        // Med/Surg: 5 people, the last one's Oregon licence expired 30 days ago.
        new("Charlotte", "Abernathy", "Med/Surg", [(StateLicence, "OR", 500)], ["OR"], 4, 1),
        new("Jamal", "Whitfield-Reyes", "Med/Surg", [(StateLicence, "OR", 420)], ["OR"], 6, 3),
        new("Noor", "Hashemi", "Med/Surg", [(StateLicence, "OR", 330)], ["OR"], 8, 5),
        new("Elliot", "Brandvold", "Med/Surg", [(StateLicence, "OR", 270)], ["OR"], 10, 7),
        new("Rosalind", "Tavares", "Med/Surg", [(StateLicence, "OR", -30)], ["OR"], 12, 9),
        // Orthopedics: 4 people.
        new("Kenji", "Matsuoka", "Orthopedics", [(StateLicence, "OR", 480)], ["OR", "WA"], 14, 2),
        new("Beatrice", "Lundgren", "Outpatient Orthopedics", [(StateLicence, "OR", 390)], ["OR", "WA"], 16, 4),
        // The two WA physical therapists also hold a verified PT Compact privilege for OR, expiring with their WA licence (Chunk 66b).
        new("Omar", "Haddad-Nelson", "Orthopedics", [(StateLicence, "WA", 360), (PtPrivilege, "OR", 360)], ["OR", "WA"], 18, 6),
        new("Priscilla", "Okonkwo", "Outpatient Orthopedics", [(StateLicence, "WA", 340), (PtPrivilege, "OR", 340)], ["OR", "WA"], 20, 8),
        // Telemetry: no licence on file.
        new("Hiroshi", "Castellanos", "Telemetry", NoLicences, ["OR"], 17, 9),
        // Stale: availability confirmed 40 days ago.
        new("Delphine", "Arsenault", "ICU", [(CompactLicence, "TX", 470)], ["TX"], 6, 40),
        new("Wendell", "Pruitt", "ICU", [(CompactLicence, "TX", 540)], ["TX"], 10, 40),
        // Chunk 66b: a Med/Surg nurse whose only licence is a compact (NLC) licence home TX. Oregon is not an NLC member, so on the Oregon Med/Surg job she "would need a new licence". Last in the list so no other person's figures move.
        new("Ingrid", "Halvorsen", "Med/Surg", [(CompactLicence, "TX", 450)], ["OR"], 19, 8),
    ];

    /// <summary>The busy nurse: one of the spread story's Telemetry hires (started 35 days ago for 13 weeks), so her live assignment runs 55 days from today and covers the whole window she gives.</summary>
    private const string BusyEmail = "hannah.brandt.spread@example.com";

    private static int ScheduleBench(Kit kit, DateOnly today)
    {
        var ctx = kit.Ctx;
        var rng = new Rng(ctx.Options.RandomSeed ^ 0xBE4Cu ^ Hash(ctx.Profile.TenantName));
        var cap = ctx.Latest.AddMinutes(-12);
        var recruiters = new[] { "luis", "mara", "devon" };
        var documents = 0;

        for (var i = 0; i < BenchPlans.Length; i++)
        {
            var plan = BenchPlans[i];
            var stale = plan.ConfirmedDaysAgo >= 40;
            var person = new Person
            {
                FirstName = plan.First,
                LastName = plan.Last,
                Email = $"{plan.First}.{plan.Last}.bench@example.com".ToLowerInvariant().Replace(" ", string.Empty),
                Phone = $"+1-503-555-{0100 + i:0000}",
                CurrentCompany = "Agency database",
                CurrentTitle = plan.Specialty,
                YearsExperience = 4 + i % 9,
            };
            var recruiter = recruiters[i % recruiters.Length];

            // Added to the agency database a couple of months before "now" (a stale one earlier still), then licences and availability in order.
            var addedAt = ctx.Latest.AddDays(stale ? -75 : -56).AddHours(i);
            ctx.Timeline.At(addedAt, $"{person.FullName}: added to the agency database", async () =>
            {
                ctx.As(recruiter);
                person.CandidateId = (await ctx.Candidate.Create(new CreateCandidateModel
                {
                    FirstName = person.FirstName, LastName = person.LastName, Email = person.Email, Phone = person.Phone, Source = "Agency database",
                })).Id;
            });

            var anchor = addedAt.AddDays(2).AddHours(1);
            if (plan.Licences.Length > 0)
            {
                // Push only, like every wallet above: the expiry reminder job must never e-mail a fictitious address.
                ctx.Timeline.At(anchor, $"{person.FullName}: notification choices", async () =>
                {
                    ctx.AsCandidate(person.Email);
                    await kit.Notifications.UpdatePreferences(new UpdateNotificationPreferencesModel
                    {
                        Preferences = [new NotificationPreferenceModel { Type = NotificationTypeConstants.DocumentExpiring, PushEnabled = true, EmailEnabled = false }],
                    });
                });
            }

            for (var j = 0; j < plan.Licences.Length; j++)
            {
                var (typeName, state, expiresInDays) = plan.Licences[j];
                var expiresOn = today.AddDays(expiresInDays);
                var doc = new DocPlan
                {
                    TypeName = typeName, Fate = Fate.Verified, Class = expiresInDays < 0 ? ExpiryClass.ExpiredRecent : ExpiryClass.Valid, State = state,
                    Digits = 830000 + i * 1523 + j * 89, ExpiresOn = expiresOn, IssuedOn = expiresOn.AddDays(-730),
                };
                var holder = new IdHolder();
                var uploadAt = anchor.AddMinutes(5 + j * 4);
                ctx.Timeline.At(uploadAt, $"{person.FullName}: uploads {doc.TypeName} ({doc.State})", async () =>
                {
                    var type = kit.TypeOf(doc.TypeName);
                    var details = Details(type, doc);
                    ctx.AsCandidate(person.Email);
                    var created = await kit.Wallet.Create(new CreateCandidateCredentialModel
                    {
                        CredentialTypeId = type.Id,
                        Details = details,
                        File = BuildFile(person, type, doc, details, replacement: false),
                        UploadedVia = CredentialUploadSourceConstants.Mobile,
                    });
                    holder.Id = created.Id;
                });

                var reviewAt = BusinessHours(rng, uploadAt.AddHours(6 + j), cap);
                ctx.Timeline.At(reviewAt, $"{person.FullName}: {doc.TypeName} ({doc.State}) verified", async () =>
                {
                    ctx.As(recruiter);
                    await kit.Staff.Verify(person.CandidateId, holder.Id);
                });
                documents++;
            }

            // The availability, saved by the candidate: a window from 3 to 20 days away running 12 weeks.
            var savedAt = ctx.Latest.AddDays(-plan.ConfirmedDaysAgo);
            var from = today.AddDays(plan.WindowStartInDays);
            SaveBenchAvailability(kit, person, savedAt, new SaveCandidateAvailabilityModel
            {
                Windows = [new AvailabilityWindowModel { From = from, To = from.AddDays(84) }],
                PreferredStates = [.. plan.Preferred],
                Specialties = [plan.Specialty],
                MinWeeks = 8,
                MaxWeeks = 13,
            });
        }

        // The busy nurse: a window of 20 days that her assignment (to day 55) covers entirely.
        var busy = new Person
        {
            FirstName = "Hannah", LastName = "Brandt", Email = BusyEmail, Phone = "+1-503-555-0199", CurrentCompany = "Agency database", CurrentTitle = "Telemetry", YearsExperience = 8,
        };
        SaveBenchAvailability(kit, busy, ctx.Latest.AddDays(-3), new SaveCandidateAvailabilityModel
        {
            Windows = [new AvailabilityWindowModel { From = today.AddDays(5), To = today.AddDays(25) }],
            PreferredStates = ["OR"],
            Specialties = ["Telemetry"],
        });

        ctx.Logger.LogInformation("Bench scheduled: {Candidates} candidates ({OnBench} meant to be on the bench, 2 stale, 1 busy), {Documents} licences and privileges.", BenchPlans.Length + 1, BenchPlans.Count(x => x.ConfirmedDaysAgo < 40), documents);
        return BenchPlans.Length + 1;
    }

    private static void SaveBenchAvailability(Kit kit, Person person, DateTime savedAt, SaveCandidateAvailabilityModel model)
    {
        var ctx = kit.Ctx;
        ctx.Timeline.At(savedAt, $"{person.FullName}: saves availability", async () =>
        {
            ctx.AsCandidate(person.Email);
            await kit.Availability.Save(model);
        });
    }
}
