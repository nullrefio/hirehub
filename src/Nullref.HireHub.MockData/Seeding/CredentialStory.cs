using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Nullref.Common.AwsFakes;
using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Client.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Services;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// The candidate-side credential wallet and availability (MOBILE-PROGRESS.md M13 and M14), so the demo tenants show them. Everything goes through the same services the
/// apps call: the agency's extra credential types (<see cref="CredentialTypeService"/>), each job's required / nice-to-have documents (<see cref="JobCredentialRequirementService"/>,
/// the service behind PUT jobs/{id}/credential-requirements), the candidate's own uploads and edits as that candidate (<see cref="CandidateCredentialService"/>,
/// <see cref="CandidateAvailabilityService"/>, <see cref="NotificationService"/> over <see cref="SeedContext.AsCandidate"/>), and the recruiter's verify / reject
/// (<see cref="StaffCredentialService"/>).
///
/// Like <see cref="MessageStory"/> every step is scheduled on the timeline BEFORE the history runs and looks entities up when it runs, so the audit hash chain stays in time order:
/// "uploaded three weeks ago, verified two weeks ago" is two steps at those instants. No step is later than 12 minutes before "now" (Finishing starts 9 minutes before it).
///
/// Cedar Grove (the healthcare tenant) gets the full treatment: extra types, requirements on every job, about 30 candidates with a deliberate mix of states (complete checklists,
/// partial ones, awaiting review, rejected with a reason, expiring, expired, renewed, nothing) and availability with every freshness. Other tenants only get a handful of
/// availability rows, no documents (a tech candidate has no licences to upload). Uses its own RNG so it never shifts the draw order of the rest of the seed. Nothing here is real:
/// every document is a tiny generated PDF or PNG marked "SAMPLE - fictitious", with obviously fake numbers.
/// </summary>
public static partial class CredentialStory
{
    // ---- Types. The first block are defaults of CredentialTypeCatalog (installed at provisioning); the second block are the agency's own, created below. ----
    private const string StateLicence = "State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)";
    private const string CompactLicence = "Compact (NLC) licence";
    private const string PtPrivilege = "PT Compact privilege";
    private const string OtPrivilege = "OT Compact privilege";
    private const string Dea = "DEA registration";
    private const string Cds = "Controlled substance (CDS) registration";
    private const string Board = "Board certification";
    private const string Bls = "BLS";
    private const string Acls = "ACLS";
    private const string Tb = "TB test (PPD or QuantiFERON)";
    private const string HepB = "Hepatitis B immunisation";
    private const string Flu = "Influenza (flu) vaccination";
    private const string FitTest = "Fit test (N95)";
    private const string DriversLicence = "Driver's licence";
    private const string Coi = "Malpractice certificate of insurance";
    private const string Consent = "Background check consent";
    private const string W9 = "W-9 (independent contractor)";
    private const string MaCert = "Medical Assistant certification (CMA, RMA, CCMA)";
    private const string Orientation = "Hospital orientation completion";
    private const string FacilityTb = "Facility TB screening form";

    /// <summary>What a medical staffing agency tracks that the default catalog lacks. Created only when no type of that name exists.</summary>
    private static readonly SaveCredentialTypeModel[] ExtraTypes =
    [
        new()
        {
            Name = Coi, Description = "Certificate of professional liability (malpractice) insurance showing the policy number and coverage dates.",
            Category = CredentialCategoryConstants.Other, RequiresExpiry = true, RequiresNumber = true, RequiresIssuingState = false,
            ReminderDays = [.. CredentialTypeCatalog.DefaultReminderDays], IsActive = true,
        },
        new()
        {
            Name = MaCert, Description = "CMA, RMA or CCMA certification.",
            Category = CredentialCategoryConstants.Certification, RequiresExpiry = true, RequiresNumber = true, RequiresIssuingState = false,
            ReminderDays = [.. CredentialTypeCatalog.DefaultReminderDays], IsActive = true,
        },
        new()
        {
            Name = Consent, Description = "Signed consent for the agency to run a background check.",
            Category = CredentialCategoryConstants.Other, RequiresExpiry = false, RequiresNumber = false, RequiresIssuingState = false,
            ReminderDays = [], IsActive = true,
        },
        new()
        {
            Name = W9, Description = "IRS Form W-9 for locum and other contract work.",
            Category = CredentialCategoryConstants.Identity, RequiresExpiry = false, RequiresNumber = false, RequiresIssuingState = false,
            ReminderDays = [], IsActive = true,
        },
        new()
        {
            Name = Orientation, Description = "Certificate that the clinician finished the facility's own online orientation (a facility asks for it before the first shift).",
            Category = CredentialCategoryConstants.Other, RequiresExpiry = false, RequiresNumber = false, RequiresIssuingState = false,
            ReminderDays = [], IsActive = true,
        },
        new()
        {
            Name = FacilityTb, Description = "The facility's own TB screening questionnaire, signed by the clinician and their provider.",
            Category = CredentialCategoryConstants.Health, RequiresExpiry = true, RequiresNumber = false, RequiresIssuingState = false,
            ReminderDays = [.. CredentialTypeCatalog.DefaultReminderDays], IsActive = true,
        },
    ];

    /// <summary>How a type's sample document behaves: the number prefix (null = no number), whether it names a state, whether it expires, and the validity term used to
    /// pick an issue date. <c>GapMin/GapMax</c> is how many days before the upload it was issued.</summary>
    private sealed record Spec(string? Prefix, bool UsesState, bool HasExpiry, int TermDays, int GapMin, int GapMax);

    private static readonly Dictionary<string, Spec> Specs = new(StringComparer.OrdinalIgnoreCase)
    {
        [StateLicence] = new("LIC", true, true, 730, 20, 600),
        [CompactLicence] = new("NLC", true, true, 730, 20, 600),
        [PtPrivilege] = new("PTC", true, true, 730, 20, 600),
        [OtPrivilege] = new("OTC", true, true, 730, 20, 600),
        [Dea] = new("DEA", false, true, 1095, 30, 900),
        [Cds] = new("CDS", true, true, 730, 20, 600),
        [Board] = new(null, false, true, 1800, 100, 1500),
        [Bls] = new(null, false, true, 730, 15, 600),
        [Acls] = new(null, false, true, 730, 15, 600),
        [Tb] = new(null, false, true, 365, 10, 300),
        [HepB] = new(null, false, false, 0, 400, 3000),
        [Flu] = new(null, false, true, 300, 10, 150),
        [FitTest] = new(null, false, true, 365, 10, 300),
        [DriversLicence] = new("DL", true, true, 1460, 100, 1200),
        [Coi] = new("COI", false, true, 365, 10, 300),
        [Consent] = new(null, false, false, 0, 1, 40),
        [W9] = new(null, false, false, 0, 1, 40),
        [MaCert] = new("MA", false, true, 730, 60, 650),
        [Orientation] = new(null, false, false, 0, 5, 60),
        [FacilityTb] = new(null, false, true, 365, 10, 200),
    };

    private sealed record JobReqs(string[] Required, string[] NiceToHave);

    /// <summary>What each Cedar Grove job asks for. A locum physician needs a licence, DEA, board certification and malpractice cover; a travel RN a licence, BLS, TB test and flu shot (ACLS
    /// and a fit test are nice to have); and so on. Jobs missing from the table (another tenant's) get none.</summary>
    private static readonly Dictionary<string, JobReqs> JobRequirements = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Registered Nurse - ICU"] = new([StateLicence, Bls, Acls, Tb], [Flu, FitTest]),
        ["Medical Assistant"] = new([MaCert, Bls, Tb, Consent], [HepB, Flu]),
        ["Front Desk Coordinator"] = new([Consent, DriversLicence], []),
        ["Physical Therapist"] = new([StateLicence, Bls], [Coi, Tb]),
        ["Locum Family Medicine Physician"] = new([StateLicence, Dea, Board, Coi], [Cds, W9]),
        ["Travel Physical Therapist - Outpatient Orthopedics"] = new([StateLicence, Bls, Tb], [Coi, Flu]),
        ["Travel RN - Med/Surg"] = new([StateLicence, Bls, Tb, Flu], [Acls, FitTest]),
    };

    /// <summary>What a client, or one of its facilities (<c>FacilityName</c> set), asks for on top of its jobs (Chunk 57c). Cedar Grove Health wants a background check consent for everyone and its own orientation and
    /// TB form at Riverside; the managed service provider wants a W-9 for every clinician and the orientation at its Vancouver clinic. Written through ClientCredentialRequirementService; the wallets below are built
    /// from the merged list (<see cref="EffectiveRequirements"/>) so some candidates are ready for them and some are not.</summary>
    private sealed record ClientReqs(string ClientName, string? FacilityName, string[] Required, string[] NiceToHave);

    private static readonly ClientReqs[] ClientRequirements =
    [
        new("Cedar Grove Health", null, [Consent], [HepB]),
        new("Cedar Grove Health", "Cedar Grove Riverside Medical Center", [Orientation, FacilityTb], []),
        new("Columbia Gorge Health Partners", null, [W9], []),
        new("Columbia Gorge Health Partners", "Cedar Grove Vancouver Clinic", [Orientation], []),
    ];

    /// <summary>The job's own requirements plus those of its client and facility that it does not already list (the job's row wins, as in CredentialRequirementRules.Merge).</summary>
    private static JobReqs EffectiveRequirements(SeedContext ctx, string title, string? facility)
    {
        var job = JobRequirements[title];
        var client = facility == null ? null : ctx.Profile.Clients.FirstOrDefault(x => x.Facilities.Any(f => string.Equals(f.Name, facility, StringComparison.OrdinalIgnoreCase)));
        if (client == null) return job;

        var extra = ClientRequirements.Where(x => x.ClientName == client.Name && (x.FacilityName == null || string.Equals(x.FacilityName, facility, StringComparison.OrdinalIgnoreCase))).ToList();
        var listed = job.Required.Concat(job.NiceToHave).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var required = job.Required.Concat(extra.SelectMany(x => x.Required).Where(x => listed.Add(x))).ToArray();
        var nice = job.NiceToHave.Concat(extra.SelectMany(x => x.NiceToHave).Where(x => listed.Add(x))).ToArray();
        return new JobReqs(required, nice);
    }

    /// <summary>How many candidates per job get a wallet (about 30 in all; the job's own applicants permitting).</summary>
    private static readonly (string Title, int Quota)[] Quotas =
    [
        ("Registered Nurse - ICU", 7),
        ("Medical Assistant", 5),
        ("Front Desk Coordinator", 2),
        ("Physical Therapist", 3),
        ("Locum Family Medicine Physician", 4),
        ("Travel Physical Therapist - Outpatient Orthopedics", 4),
        ("Travel RN - Med/Surg", 5),
    ];

    private enum Pattern
    {
        AllVerified, AllSubmitted, AllButOneVerified, PartialVerified, PartialSubmitted,
        RejectedUnreadable, RejectedMismatch, RejectedExpired, RejectedReuploaded,
        ExpiringVerified, ExpiringSubmitted, ExpiredVerified, ExpiredRenewed, ExpiredOldOnly, NiceOnly,
    }

    /// <summary>The mix over ~30 candidates, rarest first so a smaller pool loses the common ones, not the interesting ones.</summary>
    private static readonly (Pattern Pattern, int Count)[] PatternMix =
    [
        (Pattern.ExpiringVerified, 3), (Pattern.ExpiringSubmitted, 2), (Pattern.ExpiredVerified, 2),
        (Pattern.RejectedUnreadable, 2), (Pattern.RejectedMismatch, 1), (Pattern.RejectedExpired, 1), (Pattern.RejectedReuploaded, 2),
        (Pattern.ExpiredRenewed, 1), (Pattern.ExpiredOldOnly, 1), (Pattern.NiceOnly, 1),
        (Pattern.PartialVerified, 2), (Pattern.PartialSubmitted, 2),
        (Pattern.AllSubmitted, 3), (Pattern.AllButOneVerified, 2), (Pattern.AllVerified, 5),
    ];

    internal enum Fate { Verified, Submitted, Rejected }

    internal enum ExpiryClass { Valid, Expiring, ExpiredRecent, ExpiredOld }

    private const string ReasonUnreadable = "The scan is blurry and the number cannot be read. Please upload a clear, well-lit photo or a PDF scan of the whole document.";
    private const string ReasonMismatch = "The name on this document does not match the name on your application. Please upload a document in the name you applied with, or tell your recruiter about the name change.";
    private const string ReasonExpired = "This document had already expired when it was uploaded. Please upload the current, renewed one.";
    private const string ReasonIncomplete = "Only the first page was uploaded. Please upload every page of the document.";

    internal sealed class DocPlan
    {
        public required string TypeName { get; init; }
        public required Fate Fate { get; init; }
        public required ExpiryClass Class { get; init; }
        public string? RejectReason { get; init; }
        /// <summary>After a rejection the candidate fixes it (replaces the file), which puts it back to Submitted.</summary>
        public bool Reupload { get; init; }
        /// <summary>A phone photo (PNG) instead of a PDF.</summary>
        public bool Photo { get; init; }
        public double DelayHours { get; init; }
        public int Digits { get; init; }
        public required string State { get; init; }
        public bool Web { get; init; }
        public DateOnly? ExpiresOn { get; init; }
        public DateOnly IssuedOn { get; set; }
    }

    private sealed class IdHolder
    {
        public Guid Id { get; set; }
    }

    private enum Archetype { Aligned, Flexible, PayTooHigh, WrongState, WrongSpecialty }

    private enum Freshness { Fresh, Mid, Stale, StaleThenConfirmed }

    /// <summary>The services this story composes by hand over the seeder's context, exactly as SeedContext.Create and the Services.Core.Tests TestBase do.</summary>
    internal sealed class Kit
    {
        public required SeedContext Ctx { get; init; }
        public required CredentialTypeService TypeService { get; init; }
        public required JobCredentialRequirementService Requirements { get; init; }
        public required ClientCredentialRequirementService ClientRequirements { get; init; }
        public required CandidateCredentialService Wallet { get; init; }
        public required StaffCredentialService Staff { get; init; }
        public required CandidateAvailabilityService Availability { get; init; }
        public required NotificationService Notifications { get; init; }
        /// <summary>Filled by the first step (every type of the tenant by name).</summary>
        public Dictionary<string, CredentialTypeModel> Types { get; } = new(StringComparer.OrdinalIgnoreCase);

        public CredentialTypeModel TypeOf(string name)
            => Types.TryGetValue(name, out var type) ? type : throw new InvalidOperationException($"Credential type '{name}' does not exist in this tenant (CredentialTypeCatalog changed?).");
    }

    public static void Schedule(SeedContext ctx, IReadOnlyList<ApplicationStory> stories)
    {
        var rng = new Rng(ctx.Options.RandomSeed ^ 0xC12Du ^ Hash(ctx.Profile.TenantName));
        var kit = CreateKit(ctx);
        var today = DateOnly.FromDateTime(ctx.Latest);

        var wallet = new List<ApplicationStory>();
        var documents = 0;
        if (ctx.Profile.IsHealthcare)
        {
            ScheduleTypesAndRequirements(kit);
            wallet = ScheduleWallets(kit, rng, stories, today, out documents);
            documents += ScheduleLicenceSpread(kit, stories, wallet, today);
        }

        var availability = ScheduleAvailability(kit, rng, stories, wallet, today);
        if (ctx.Profile.IsHealthcare)
            availability += ScheduleBench(kit, today);
        ctx.Logger.LogInformation("Credential wallet and availability scheduled: {Candidates} candidates with {Documents} documents, {Availability} availability rows.",
            wallet.Count, documents, availability);
    }

    internal static Kit CreateKit(SeedContext ctx)
    {
        var sc = ctx.ServiceConfig;
        // Same fake S3 folder the resumes use (SeedContext.Create); the RestApi in FakeAws mode reads the same one.
        var storage = new DocumentStorageService(sc, new S3ServiceFake(DocumentStorageSettings.DefaultFakeFolder),
            new DocumentStorageSettings { BucketName = DocumentStorageSettings.DefaultFakeBucket });
        var typeService = new CredentialTypeService(sc);
        // The REAL notification events (they only write inbox rows, never push or e-mail), so "Document verified / needs your attention" show up in the candidate's inbox.
        var events = new NotificationEvents(sc, new NotificationPublisher(sc, ctx.AdminContext), ctx.JobAuth);
        return new Kit
        {
            Ctx = ctx,
            TypeService = typeService,
            Requirements = new JobCredentialRequirementService(sc),
            ClientRequirements = new ClientCredentialRequirementService(sc, ctx.Audit),
            Wallet = new CandidateCredentialService(sc, ctx.CandidateContext, storage, typeService),
            Staff = new StaffCredentialService(sc, storage, ctx.Audit, events),
            Availability = new CandidateAvailabilityService(sc, ctx.CandidateContext),
            Notifications = new NotificationService(sc, ctx.CandidateContext),
        };
    }

    // ------------------------------------------------------------------ types and requirements

    private static void ScheduleTypesAndRequirements(Kit kit)
    {
        var ctx = kit.Ctx;
        var jobs = ctx.Jobs.Where(x => !x.Definition.IsConfidential && JobRequirements.ContainsKey(x.Definition.Title)).ToList();
        if (jobs.Count == 0) return;

        // The agency set up its document types before it posted its first job.
        ctx.Timeline.At(ctx.Jobs.Min(x => x.CreatedAt).AddMinutes(-30), "Credential types: add the agency's own types", async () =>
        {
            ctx.As(ctx.AdminKey);
            var existing = (await kit.TypeService.List(true)).Items;
            foreach (var model in ExtraTypes)
            {
                if (!existing.Any(x => string.Equals(x.Name, model.Name, StringComparison.OrdinalIgnoreCase)))
                    await kit.TypeService.Create(model);
            }
            foreach (var type in (await kit.TypeService.List(true)).Items)
                kit.Types[type.Name] = type;
        });

        // Chunk 57c: what the clients and their facilities ask for, set up by the administrator right after the types exist and before the first job's own list.
        ctx.Timeline.At(ctx.Jobs.Min(x => x.CreatedAt).AddMinutes(-20), "Clients: set credential requirements", async () =>
        {
            ctx.As(ctx.AdminKey);
            var clients = (await ctx.Clients.List(new ClientListQueryModel { PageSize = 200, IncludeInactive = true })).Items;
            foreach (var group in ClientRequirements.GroupBy(x => x.ClientName))
            {
                var client = clients.FirstOrDefault(x => x.Name == group.Key);
                if (client == null) continue;
                var facilities = (await ctx.Clients.ListFacilities(client.Id, true)).Items;
                foreach (var row in group)
                {
                    var facilityId = row.FacilityName == null ? (Guid?)null : facilities.FirstOrDefault(x => x.Name == row.FacilityName)?.Id;
                    if (row.FacilityName != null && facilityId == null) continue;
                    var items = row.Required.Select(x => new ClientCredentialRequirementInputModel { CredentialTypeId = kit.TypeOf(x).Id, IsRequired = true })
                        .Concat(row.NiceToHave.Select(x => new ClientCredentialRequirementInputModel { CredentialTypeId = kit.TypeOf(x).Id, IsRequired = false }))
                        .ToList();
                    await kit.ClientRequirements.Replace(client.Id, new SetClientCredentialRequirementsModel { FacilityId = facilityId, Items = items });
                }
            }
        });

        foreach (var job in jobs)
        {
            var reqs = JobRequirements[job.Definition.Title];
            // A few hours after the requisition exists, set by its recruiter (the PUT needs ManageJobs). The job is still HireHub-native here: the integration ownership that makes it
            // read-only for staff is applied after the whole history (Seeding/Integrations.cs).
            ctx.Timeline.At(job.CreatedAt.AddHours(3), $"{job.Definition.Title}: set credential requirements", async () =>
            {
                ctx.As(job.Definition.RecruiterKey);
                var items = reqs.Required.Select(x => new JobCredentialRequirementInputModel { CredentialTypeId = kit.TypeOf(x).Id, IsRequired = true })
                    .Concat(reqs.NiceToHave.Select(x => new JobCredentialRequirementInputModel { CredentialTypeId = kit.TypeOf(x).Id, IsRequired = false }))
                    .ToList();
                await kit.Requirements.Replace(job.JobId, new SetJobCredentialRequirementsModel { Items = items });
            });
        }
    }

    // ------------------------------------------------------------------ wallets

    private static List<ApplicationStory> ScheduleWallets(Kit kit, Rng rng, IReadOnlyList<ApplicationStory> stories, DateOnly today, out int documentCount)
    {
        var ctx = kit.Ctx;
        var cap = ctx.Latest.AddMinutes(-12);

        // People who applied to a job with requirements, early enough (3+ days) to have uploaded and been reviewed; a candidate rejected right at "Applied" has no reason to.
        var eligible = stories
            .Where(x => !x.Job.Definition.IsConfidential && JobRequirements.ContainsKey(x.Job.Definition.Title)
                && x.Outcome != Outcome.RejectedApplied && x.AppliedAt <= ctx.Latest.AddDays(-3))
            .ToList();

        var chosen = new List<ApplicationStory>();
        var people = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (title, quota) in Quotas)
        {
            var taken = 0;
            // Mostly people still in play (they are the ones who need a wallet); a few finished ones.
            foreach (var story in eligible.Where(x => x.Job.Definition.Title == title).OrderBy(x => rng.NextDouble() + (x.Outcome.IsActive() ? 0 : 0.25)).ToList())
            {
                if (taken >= quota) break;
                if (!people.Add(story.Person.Email)) continue;
                chosen.Add(story);
                taken++;
            }
        }
        foreach (var story in eligible.OrderBy(x => rng.NextDouble()).ToList())
        {
            if (chosen.Count >= 40) break; // 2026-10-20: was 28; the extra wallets are all verified, so more board pills read ready
            if (people.Add(story.Person.Email)) chosen.Add(story);
        }

        // Patterns -> candidates. The patterns that must show on the recruiter's Today "Documents expiring" card go to people still in play.
        bool CanExpire(ApplicationStory story) => EffectiveRequirements(ctx, story.Job.Definition.Title, story.Job.Definition.Facility).Required.Any(x => Specs[x].HasExpiry);
        static bool NeedsActive(Pattern p) => p is Pattern.ExpiringVerified or Pattern.ExpiringSubmitted or Pattern.ExpiredVerified;

        var queue = new List<Pattern>();
        foreach (var (pattern, count) in PatternMix)
            for (var i = 0; i < count; i++) queue.Add(pattern);

        var pool = rng.Shuffle(chosen);
        var assignment = new Dictionary<ApplicationStory, Pattern>();
        foreach (var pattern in queue.Where(NeedsActive).ToList())
        {
            var pick = pool.FirstOrDefault(x => x.Outcome.IsActive() && CanExpire(x)) ?? pool.FirstOrDefault(CanExpire);
            if (pick == null) continue;
            assignment[pick] = pattern;
            pool.Remove(pick);
            queue.Remove(pattern);
        }
        foreach (var story in pool)
        {
            assignment[story] = queue.Count > 0 ? queue[0] : Pattern.AllVerified;
            if (queue.Count > 0) queue.RemoveAt(0);
        }

        // Chunk 54a: a hired nurse with an expiring credential, so the radar can show a credential lapsing inside a live assignment (AssignmentStory places that person). Swap the pattern with
        // an in-play candidate rather than adding one, so the mix and the Today card keep their counts.
        static bool IsExpiringPattern(Pattern p) => p is Pattern.ExpiringVerified or Pattern.ExpiringSubmitted;
        if (!chosen.Any(x => x.Outcome == Outcome.Hired && IsExpiringPattern(assignment[x])))
        {
            var hiredPick = chosen
                .Where(x => x.Outcome == Outcome.Hired && CanExpire(x))
                .OrderBy(x => x.Job.Definition.Title == "Registered Nurse - ICU" ? 0 : 1)
                .FirstOrDefault();
            var donor = chosen.FirstOrDefault(x => x.Outcome != Outcome.Hired && assignment[x] == Pattern.ExpiringVerified);
            if (hiredPick != null && donor != null)
                (assignment[hiredPick], assignment[donor]) = (assignment[donor], assignment[hiredPick]);
        }
        foreach (var story in chosen.Where(x => IsExpiringPattern(assignment[x])))
            ctx.ExpiringWalletEmails.Add(story.Person.Email);

        var total = 0;
        foreach (var story in chosen)
            total += ScheduleWallet(kit, rng, story, assignment[story], today, cap);
        documentCount = total;
        return chosen;
    }

    private static int ScheduleWallet(Kit kit, Rng rng, ApplicationStory story, Pattern pattern, DateOnly today, DateTime cap)
    {
        var ctx = kit.Ctx;
        var person = story.Person;
        var reqs = EffectiveRequirements(ctx, story.Job.Definition.Title, story.Job.Definition.Facility);
        var docs = BuildDocs(pattern, reqs, rng, today);
        if (docs.Count == 0) return 0;

        // One sitting: the candidate adds their documents a few minutes apart, somewhere in the last ~5 weeks (never before the application, and early enough for staff to have looked at them).
        var lo = new[] { story.AppliedAt.AddHours(3), ctx.Latest.AddDays(-34) }.Max();
        var hiAnchor = cap.AddHours(-48);
        var anchor = lo.AddTicks((long)((hiAnchor - lo).Ticks * rng.NextDouble()));

        // Their notification choices: e-mail reminders off for expiring documents (push only). The RestApi's CredentialExpiryBackgroundService falls back to a REAL e-mail when a
        // candidate has no push device and e-mail on; a demo candidate has no device, so without this it would e-mail the (fictitious) address when a date nears.
        if (docs.Any(x => Specs[x.TypeName].HasExpiry))
        {
            ctx.Timeline.At(anchor.AddMinutes(1), $"{person.FullName}: notification choices", async () =>
            {
                ctx.AsCandidate(person.Email);
                await kit.Notifications.UpdatePreferences(new UpdateNotificationPreferencesModel
                {
                    Preferences = [new NotificationPreferenceModel { Type = NotificationTypeConstants.DocumentExpiring, PushEnabled = true, EmailEnabled = false }],
                });
            });
        }

        for (var i = 0; i < docs.Count; i++)
        {
            var doc = docs[i];
            var spec = Specs[doc.TypeName];
            var holder = new IdHolder();
            var uploadAt = anchor.AddHours(doc.DelayHours).AddMinutes(2 + i * 4 + rng.Next(0, 3));
            if (uploadAt > cap) uploadAt = cap;

            var uploadDay = DateOnly.FromDateTime(uploadAt);
            var byGap = uploadDay.AddDays(-rng.Next(spec.GapMin, spec.GapMax + 1));
            if (doc.ExpiresOn is { } expires)
            {
                var byTerm = expires.AddDays(-spec.TermDays);
                doc.IssuedOn = byTerm < byGap ? byTerm : byGap;
            }
            else
            {
                doc.IssuedOn = byGap;
            }

            ctx.Timeline.At(uploadAt, $"{person.FullName}: uploads {doc.TypeName}", async () =>
            {
                var type = kit.TypeOf(doc.TypeName);
                var details = Details(type, doc);
                ctx.AsCandidate(person.Email);
                var created = await kit.Wallet.Create(new CreateCandidateCredentialModel
                {
                    CredentialTypeId = type.Id,
                    Details = details,
                    File = BuildFile(person, type, doc, details, replacement: false),
                    UploadedVia = doc.Web ? CredentialUploadSourceConstants.Web : CredentialUploadSourceConstants.Mobile,
                });
                holder.Id = created.Id;
            });

            if (doc.Fate == Fate.Submitted) continue;

            // Staff look at it within a few working days (the recruiter of the application, in business hours).
            var reviewAt = BusinessHours(rng, uploadAt.AddHours(5 + rng.NextDouble() * 55), cap);
            if (reviewAt < uploadAt) reviewAt = uploadAt;
            ctx.Timeline.At(reviewAt, $"{person.FullName}: {doc.TypeName} {(doc.Fate == Fate.Verified ? "verified" : "rejected")}", async () =>
            {
                ctx.As(story.AssigneeAt(reviewAt));
                if (doc.Fate == Fate.Verified)
                    await kit.Staff.Verify(person.CandidateId, holder.Id);
                else
                    await kit.Staff.Reject(person.CandidateId, holder.Id, new RejectCredentialModel { Reason = doc.RejectReason ?? ReasonUnreadable });
            });

            if (doc.Fate == Fate.Rejected && doc.Reupload)
            {
                var reuploadAt = reviewAt.AddHours(3 + rng.NextDouble() * 37);
                if (reuploadAt > cap) reuploadAt = cap;
                ctx.Timeline.At(reuploadAt, $"{person.FullName}: replaces {doc.TypeName}", async () =>
                {
                    var type = kit.TypeOf(doc.TypeName);
                    var details = Details(type, doc);
                    ctx.AsCandidate(person.Email);
                    await kit.Wallet.Update(holder.Id, new UpdateCandidateCredentialModel { Details = details, File = BuildFile(person, type, doc, details, replacement: true) });
                });
            }
        }

        return docs.Count;
    }

    /// <summary>The documents one pattern puts in a wallet, for the candidate's job. Everything random is drawn here (not when the steps run) so the plan is fixed at scheduling time.</summary>
    // ------------------------------------------------------------------ the licence map (Chunk 53c)

    /// <summary>One verified licence in the deliberate spread: the type, the state (a compact licence names its home state), and days to expiry from today (negative = already expired).</summary>
    private sealed record LicencePlan(string TypeName, string State, int ExpiresInDays);

    /// <summary>What the licence map and the "Licensed in" filter show on the demo tenant: a single state, two single states, a compact licence (hatched across the member states), an expired
    /// licence (outlined only), a compact licence that has expired next to a valid single-state one, and a compact licence beside a single-state licence in a state outside the compact. Anyone
    /// else with no wallet has none. None expires within 60 days, so the expiry radar and its reminders are not touched.</summary>
    private static readonly LicencePlan[][] LicenceSpread =
    [
        [new(StateLicence, "OR", 400)],
        [new(StateLicence, "WA", 260), new(StateLicence, "OR", 330)],
        [new(CompactLicence, "TX", 300)],
        [new(StateLicence, "CA", -45)],
        [new(CompactLicence, "AZ", -20), new(StateLicence, "OR", 220)],
        [new(CompactLicence, "ID", 180), new(StateLicence, "WA", 180)],
        // Chunk 68b: more states for the licence map, appended so the six above keep their people. Compact licences home FL / NC / GA, single states CA / TX / AZ / NY / ID, a PT who holds a WA licence with
        // PT Compact privileges for ID and AZ, an OT with an OH licence and an OT Compact privilege for TN. None expires within 60 days.
        [new(CompactLicence, "FL", 380)],
        [new(CompactLicence, "NC", 300), new(StateLicence, "CA", 260)],
        [new(StateLicence, "TX", 340)],
        [new(StateLicence, "AZ", 290)],
        [new(StateLicence, "WA", 350), new(PtPrivilege, "ID", 350), new(PtPrivilege, "AZ", 350)],
        [new(StateLicence, "OH", 320), new(OtPrivilege, "TN", 320)],
        [new(CompactLicence, "GA", 410), new(StateLicence, "NY", 300)],
        [new(StateLicence, "CA", 420)],
        [new(CompactLicence, "TX", 250), new(StateLicence, "CA", 250)],
        [new(StateLicence, "ID", 310)],
    ];

    /// <summary>Gives up to sixteen Cedar Grove applicants who have no wallet yet one of the <see cref="LicenceSpread"/> shapes: uploaded as the candidate, verified by the application's recruiter, through the same
    /// services as every other document. Deterministic (oldest applications first, then by e-mail) and on its own RNG, so it shifts no other draw. Returns the number of documents.</summary>
    private static int ScheduleLicenceSpread(Kit kit, IReadOnlyList<ApplicationStory> stories, List<ApplicationStory> wallet, DateOnly today)
    {
        var ctx = kit.Ctx;
        var rng = new Rng(ctx.Options.RandomSeed ^ 0x11CEu ^ Hash(ctx.Profile.TenantName));
        var cap = ctx.Latest.AddMinutes(-12);
        var taken = new HashSet<string>(wallet.Select(x => x.Person.Email), StringComparer.OrdinalIgnoreCase);

        var people = new List<ApplicationStory>();
        foreach (var story in stories
                     .Where(x => !x.Job.Definition.IsConfidential && JobRequirements.ContainsKey(x.Job.Definition.Title)
                         && x.Outcome != Outcome.RejectedApplied && x.AppliedAt <= ctx.Latest.AddDays(-25))
                     .OrderBy(x => x.Outcome.IsActive() ? 0 : 1).ThenBy(x => x.AppliedAt).ThenBy(x => x.Person.Email, StringComparer.OrdinalIgnoreCase))
        {
            if (people.Count >= LicenceSpread.Length) break;
            if (taken.Add(story.Person.Email)) people.Add(story);
        }

        var documents = 0;
        for (var i = 0; i < people.Count; i++)
        {
            var story = people[i];
            var person = story.Person;
            var anchor = new[] { story.AppliedAt.AddHours(3), ctx.Latest.AddDays(-30) }.Max().AddHours(2 + i * 5);

            // Their notification choices first (push only), like every wallet above: the reminder job must never e-mail a fictitious address.
            ctx.Timeline.At(anchor.AddMinutes(1), $"{person.FullName}: notification choices", async () =>
            {
                ctx.AsCandidate(person.Email);
                await kit.Notifications.UpdatePreferences(new UpdateNotificationPreferencesModel
                {
                    Preferences = [new NotificationPreferenceModel { Type = NotificationTypeConstants.DocumentExpiring, PushEnabled = true, EmailEnabled = false }],
                });
            });

            for (var j = 0; j < LicenceSpread[i].Length; j++)
            {
                var plan = LicenceSpread[i][j];
                var expiresOn = today.AddDays(plan.ExpiresInDays);
                var doc = new DocPlan
                {
                    TypeName = plan.TypeName, Fate = Fate.Verified, Class = plan.ExpiresInDays < 0 ? ExpiryClass.ExpiredRecent : ExpiryClass.Valid, State = plan.State,
                    Digits = 710000 + i * 1371 + j * 97, ExpiresOn = expiresOn, IssuedOn = expiresOn.AddDays(-730),
                };
                var holder = new IdHolder();
                var uploadAt = anchor.AddMinutes(5 + j * 4);
                if (uploadAt > cap) uploadAt = cap;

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

                var reviewAt = BusinessHours(rng, uploadAt.AddHours(6 + rng.NextDouble() * 20), cap);
                if (reviewAt < uploadAt) reviewAt = uploadAt;
                ctx.Timeline.At(reviewAt, $"{person.FullName}: {doc.TypeName} ({doc.State}) verified", async () =>
                {
                    ctx.As(story.AssigneeAt(reviewAt));
                    await kit.Staff.Verify(person.CandidateId, holder.Id);
                });
                documents++;
            }
        }

        ctx.Logger.LogInformation("Licence spread scheduled: {Candidates} candidates, {Documents} licences.", people.Count, documents);
        return documents;
    }

    private static List<DocPlan> BuildDocs(Pattern pattern, JobReqs reqs, Rng rng, DateOnly today)
    {
        var docs = new List<DocPlan>();
        var required = reqs.Required;

        DocPlan Add(string type, Fate fate, ExpiryClass cls = ExpiryClass.Valid, string? reason = null, bool reupload = false, bool photo = false, double delayHours = 0)
        {
            var spec = Specs[type];
            var doc = new DocPlan
            {
                TypeName = type,
                Fate = fate,
                Class = cls,
                RejectReason = reason,
                Reupload = reupload,
                Photo = photo || rng.Chance(0.25),
                DelayHours = delayHours,
                Digits = rng.Next(100000, 999999),
                State = rng.PickWeighted<string>([("OR", 70), ("WA", 15), ("ID", 8), ("CA", 7)]),
                Web = rng.Chance(0.3),
                ExpiresOn = spec.HasExpiry ? today.AddDays(ExpiryDays(cls, spec, rng)) : null,
            };
            docs.Add(doc);
            return doc;
        }

        // The required type an expiry pattern is about: one that expires, mostly not the licence (a card lapsing is the everyday case).
        string? ExpiryTarget(bool avoidLicence)
        {
            var options = required.Where(x => Specs[x].HasExpiry && (!avoidLicence || x != StateLicence)).ToList();
            if (options.Count == 0) options = required.Where(x => Specs[x].HasExpiry).ToList();
            return options.Count == 0 ? null : rng.Pick(options);
        }

        switch (pattern)
        {
            case Pattern.AllVerified:
                foreach (var type in required) Add(type, Fate.Verified);
                foreach (var type in reqs.NiceToHave.Take(rng.Next(0, 3))) Add(type, rng.Chance(0.6) ? Fate.Verified : Fate.Submitted);
                break;

            case Pattern.AllSubmitted:
                foreach (var type in required) Add(type, Fate.Submitted);
                foreach (var type in reqs.NiceToHave.Take(rng.Next(0, 2))) Add(type, Fate.Submitted);
                break;

            case Pattern.AllButOneVerified:
                for (var i = 0; i < required.Length; i++) Add(required[i], i == required.Length - 1 ? Fate.Submitted : Fate.Verified);
                break;

            case Pattern.PartialVerified:
            {
                var k = Math.Clamp(required.Length / 2, 1, Math.Max(1, required.Length - 1));
                foreach (var type in required.Take(k)) Add(type, Fate.Verified);
                break;
            }

            case Pattern.PartialSubmitted:
            {
                var k = Math.Max(1, Math.Min(2, required.Length - 1));
                foreach (var type in required.Take(k)) Add(type, Fate.Submitted);
                break;
            }

            case Pattern.RejectedUnreadable:
            {
                var target = rng.Pick(required);
                foreach (var type in required)
                {
                    if (type == target) Add(type, Fate.Rejected, reason: ReasonUnreadable, photo: true);
                    else Add(type, rng.Chance(0.7) ? Fate.Verified : Fate.Submitted);
                }
                break;
            }

            case Pattern.RejectedMismatch:
                foreach (var type in required)
                {
                    if (type == required[0]) Add(type, Fate.Rejected, reason: ReasonMismatch);
                    else Add(type, Fate.Submitted);
                }
                break;

            case Pattern.RejectedExpired:
            {
                var target = ExpiryTarget(true) ?? required[0];
                foreach (var type in required)
                {
                    if (type == target) Add(type, Fate.Rejected, ExpiryClass.ExpiredRecent, ReasonExpired);
                    else Add(type, Fate.Verified);
                }
                break;
            }

            case Pattern.RejectedReuploaded:
            {
                var target = rng.Pick(required);
                foreach (var type in required)
                {
                    if (type == target) Add(type, Fate.Rejected, reason: rng.Chance(0.5) ? ReasonIncomplete : ReasonUnreadable, reupload: true);
                    else Add(type, Fate.Verified);
                }
                break;
            }

            case Pattern.ExpiringVerified:
            case Pattern.ExpiringSubmitted:
            {
                var target = ExpiryTarget(rng.Chance(0.75));
                // Chunk 53b demo story: the expiring item is the BLS card whenever the job asks for one, on a candidate who is still in play (NeedsActive), so the radar shows
                // "expiring BLS, active ticket". The draw above stays so the rest of the story's random sequence is unchanged.
                if (required.Contains(Bls)) target = Bls;
                foreach (var type in required)
                {
                    if (type != target) Add(type, Fate.Verified);
                    else Add(type, pattern == Pattern.ExpiringVerified ? Fate.Verified : Fate.Submitted, ExpiryClass.Expiring);
                }
                break;
            }

            case Pattern.ExpiredVerified:
            {
                var target = ExpiryTarget(rng.Chance(0.75));
                foreach (var type in required)
                    Add(type, Fate.Verified, type == target ? ExpiryClass.ExpiredRecent : ExpiryClass.Valid);
                break;
            }

            case Pattern.ExpiredRenewed:
            {
                var target = ExpiryTarget(true);
                foreach (var type in required)
                    Add(type, Fate.Verified, type == target ? ExpiryClass.ExpiredRecent : ExpiryClass.Valid);
                // The renewal is a NEW document of the same type, uploaded a day or so later and not looked at yet.
                if (target != null) Add(target, Fate.Submitted, delayHours: 28);
                break;
            }

            case Pattern.ExpiredOldOnly:
            {
                var target = ExpiryTarget(true);
                if (target != null) Add(target, Fate.Verified, ExpiryClass.ExpiredOld);
                break;
            }

            case Pattern.NiceOnly:
                foreach (var type in reqs.NiceToHave.Take(2)) Add(type, rng.Chance(0.5) ? Fate.Verified : Fate.Submitted);
                if (docs.Count == 0) Add(required[0], Fate.Submitted);
                break;
        }

        return docs;
    }

    private static int ExpiryDays(ExpiryClass cls, Spec spec, Rng rng) => cls switch
    {
        // More than 30 days left, so it is not Expiring. About a third lapse inside the next 31 to 90 days so the expiry radar (Chunk 53b, thirteen weekly bars) is populated in every
        // week, not just the first four; those inside 60 days have reached the first reminder threshold, so the daily job reminds them (LastReminderAt shows on the radar).
        ExpiryClass.Valid => rng.Chance(0.35) ? rng.Next(31, 91) : rng.Next(45, Math.Max(60, spec.TermDays - 15)),
        ExpiryClass.Expiring => rng.Next(2, 29),
        ExpiryClass.ExpiredRecent => -rng.Next(2, 26),
        _ => -rng.Next(45, 220),
    };

    /// <summary>The details form for a document, honouring the type's own Requires* flags (read from the tenant when the step runs).</summary>
    internal static CredentialDetailsModel Details(CredentialTypeModel type, DocPlan doc)
    {
        var spec = Specs[doc.TypeName];
        return new CredentialDetailsModel
        {
            Number = type.RequiresNumber || spec.Prefix != null ? $"{spec.Prefix ?? "DOC"}-{doc.Digits}" : null,
            IssuingState = type.RequiresIssuingState || spec.UsesState ? doc.State : null,
            IssuedOn = doc.IssuedOn,
            ExpiresOn = type.RequiresExpiry || spec.HasExpiry ? doc.ExpiresOn ?? doc.IssuedOn.AddDays(365) : null,
        };
    }

    internal static CredentialFileUploadModel BuildFile(Person person, CredentialTypeModel type, DocPlan doc, CredentialDetailsModel details, bool replacement)
    {
        if (doc.Photo && !replacement)
        {
            return new CredentialFileUploadModel
            {
                FileName = $"IMG_{4000 + doc.Digits % 5000}.png",
                ContentType = "image/png",
                Content = SamplePng.Value,
            };
        }

        var lines = new List<(int Size, string Text)>
        {
            (18, "SAMPLE - fictitious document"),
            (9, "Generated for a HireHub demo. Not a real credential and not a real person's record."),
            (12, ""),
            (14, type.Name),
            (10, $"Holder: {person.FullName}"),
        };
        if (details.Number != null) lines.Add((10, $"Number: {details.Number}"));
        if (details.IssuingState != null) lines.Add((10, $"Issued by: {details.IssuingState}"));
        if (details.IssuedOn != null) lines.Add((10, $"Issued: {details.IssuedOn:yyyy-MM-dd}"));
        if (details.ExpiresOn != null) lines.Add((10, $"Expires: {details.ExpiresOn:yyyy-MM-dd}"));
        if (replacement) lines.Add((10, "Re-scanned: all pages."));

        var slug = new string(type.Name.Split('(')[0].Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray()).Trim().Replace(' ', '-');
        return new CredentialFileUploadModel
        {
            FileName = $"{slug}_{person.LastName}{(replacement ? "_rescan" : string.Empty)}.pdf".Replace(' ', '-'),
            ContentType = "application/pdf",
            Content = BuildPdf(lines),
        };
    }

    // ------------------------------------------------------------------ availability

    private static int ScheduleAvailability(Kit kit, Rng rng, IReadOnlyList<ApplicationStory> stories, List<ApplicationStory> wallet, DateOnly today)
    {
        var ctx = kit.Ctx;
        var entries = new List<(ApplicationStory Story, SaveCandidateAvailabilityModel Model)>();

        if (ctx.Profile.IsHealthcare)
        {
            // The wallet candidates, minus four who never filled it in. Mostly aligned with their job; a few contradict it so some match nothing; two nurses are open to clinic work too and match
            // both native postings (ICU RN and Medical Assistant).
            var people = rng.Shuffle(wallet).Skip(4).ToList();
            var archetypes = new List<Archetype>();
            archetypes.AddRange(Enumerable.Repeat(Archetype.Flexible, 2));
            archetypes.AddRange(Enumerable.Repeat(Archetype.PayTooHigh, 2));
            archetypes.AddRange(Enumerable.Repeat(Archetype.WrongState, 2));
            archetypes.AddRange(Enumerable.Repeat(Archetype.WrongSpecialty, 2));
            var pending = archetypes.ToList();
            foreach (var story in people)
            {
                var title = story.Job.Definition.Title;
                var isNurse = title is "Registered Nurse - ICU" or "Travel RN - Med/Surg";
                var arch = Archetype.Aligned;
                var pick = pending.FirstOrDefault(x => x != Archetype.Flexible || isNurse);
                if (pending.Count > 0 && rng.Chance(0.6))
                {
                    arch = pick;
                    pending.Remove(pick);
                }
                entries.Add((story, ClinicalModel(rng, story, arch, today)));
            }
            // Whatever was not handed out still has to exist: the last aligned ones take the leftovers.
            for (var i = entries.Count - 1; i >= 0 && pending.Count > 0; i--)
            {
                var story = entries[i].Story;
                var isNurse = story.Job.Definition.Title is "Registered Nurse - ICU" or "Travel RN - Med/Surg";
                var arch = pending.FirstOrDefault(x => x != Archetype.Flexible || isNurse);
                if (arch == Archetype.Flexible && !isNurse) continue;
                if (arch == Archetype.WrongSpecialty && story.Job.Definition.Specialty == null) continue;
                entries[i] = (story, ClinicalModel(rng, story, arch, today));
                pending.Remove(arch);
            }
            return SaveAll(kit, rng, entries, stale: 6, staleThenConfirmed: 2, mid: 5);
        }

        // Other tenants: five candidates who applied to an open, posted job. Two on Austin jobs (the one place a state can be told apart in the job-match rules), one of them
        // preferring the other coast; one asking for far more than the job pays.
        var pool = stories.Where(x => !x.Job.Definition.IsConfidential && x.Job.Definition.Lifecycle == DemoJobLifecycle.OpenPosted && x.AppliedAt <= ctx.Latest.AddDays(-3)).ToList();
        var austin = rng.Shuffle(pool.Where(x => x.Job.Definition.Location.Contains("Austin", StringComparison.OrdinalIgnoreCase)));
        var elsewhere = rng.Shuffle(pool.Where(x => !x.Job.Definition.Location.Contains("Austin", StringComparison.OrdinalIgnoreCase)));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var picks = new List<(ApplicationStory Story, Archetype Arch)>();
        void Take(List<ApplicationStory> source, Archetype arch)
        {
            var story = source.FirstOrDefault(x => !seen.Contains(x.Person.Email));
            if (story == null) return;
            seen.Add(story.Person.Email);
            picks.Add((story, arch));
        }
        Take(austin, Archetype.Aligned);
        Take(austin, Archetype.WrongState);
        Take(elsewhere, Archetype.Aligned);
        Take(elsewhere, Archetype.PayTooHigh);
        Take(elsewhere, Archetype.Aligned);
        foreach (var (story, arch) in picks)
            entries.Add((story, GenericModel(rng, story, arch, today)));
        return SaveAll(kit, rng, entries, stale: 1, staleThenConfirmed: 1, mid: 1);
    }

    /// <summary>Schedules the candidates' saves. The people who applied longest ago are the stale ones (a save cannot predate the application); the rest are shuffled into mid-age
    /// (13-29 days, not yet stale) and fresh (under ten days). "Stale then confirmed" saved long ago and tapped "Still accurate" recently, so it is not stale.</summary>
    private static int SaveAll(Kit kit, Rng rng, List<(ApplicationStory Story, SaveCandidateAvailabilityModel Model)> entries, int stale, int staleThenConfirmed, int mid)
    {
        var ctx = kit.Ctx;
        var ordered = entries.OrderByDescending(x => (ctx.Latest - x.Story.AppliedAt).TotalDays).ToList();
        var head = stale + staleThenConfirmed;
        var tail = rng.Shuffle(ordered.Skip(head));

        for (var i = 0; i < ordered.Count; i++)
        {
            var (story, model) = i < head ? ordered[i] : tail[i - head];
            var person = story.Person;
            var maxAge = (ctx.Latest - story.AppliedAt).TotalDays - 1;
            var kind = i < stale ? Freshness.Stale : i < head ? Freshness.StaleThenConfirmed : i - head < mid ? Freshness.Mid : Freshness.Fresh;
            if (kind == Freshness.StaleThenConfirmed && maxAge < 50) kind = Freshness.Stale;
            if (kind == Freshness.Stale && maxAge < 36) kind = Freshness.Mid;

            var age = kind switch
            {
                Freshness.Fresh => Math.Min(maxAge, 0.3 + rng.NextDouble() * 9.7),
                Freshness.Mid => Math.Min(maxAge, 13 + rng.NextDouble() * 16),
                Freshness.Stale => 31.5 + rng.NextDouble() * Math.Min(38, maxAge - 32),
                _ => 46 + rng.NextDouble() * Math.Min(25, maxAge - 47),
            };
            var savedAt = ctx.Latest.AddDays(-age);
            ctx.Timeline.At(savedAt, $"{person.FullName}: saves availability", async () =>
            {
                ctx.AsCandidate(person.Email);
                await kit.Availability.Save(model);
            });

            if (kind == Freshness.StaleThenConfirmed)
            {
                var confirmedAt = ctx.Latest.AddDays(-(2 + rng.NextDouble() * 14));
                ctx.Timeline.At(confirmedAt, $"{person.FullName}: confirms availability is still accurate", async () =>
                {
                    ctx.AsCandidate(person.Email);
                    await kit.Availability.Confirm();
                });
            }
        }

        return ordered.Count;
    }

    private static readonly Dictionary<string, string> SpecialtyAlias = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Critical Care (ICU)"] = "ICU",
        ["Outpatient Orthopedics"] = "Orthopedics",
    };

    private static readonly Dictionary<string, string[]> AdjacentSpecialties = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Registered Nurse - ICU"] = ["Step-down", "Cardiac ICU"],
        ["Medical Assistant"] = ["Primary care", "Urgent care"],
        ["Front Desk Coordinator"] = ["Scheduling"],
        ["Physical Therapist"] = ["Sports medicine", "Geriatrics"],
        ["Locum Family Medicine Physician"] = ["Urgent care", "Occupational medicine"],
        ["Travel Physical Therapist - Outpatient Orthopedics"] = ["Sports medicine"],
        ["Travel RN - Med/Surg"] = ["Telemetry", "Step-down"],
    };

    private static readonly string[] ClinicalNotes =
    [
        "Prefer the Portland metro area.",
        "Can start with two weeks' notice.",
        "Happy to cover holidays.",
        "Need a week off in the summer for a family trip.",
        "No weekends if possible.",
    ];

    /// <summary>A candidate's answers for a Cedar Grove job. Aligned means consistent with the job's own specialty, state, shift, pay, length and start, so the job-match rules keep it;
    /// the other archetypes deliberately contradict one thing (pay, state, specialty) or widen it (a nurse also open to clinic work).</summary>
    private static SaveCandidateAvailabilityModel ClinicalModel(Rng rng, ApplicationStory story, Archetype arch, DateOnly today)
    {
        var job = story.Job.Definition;
        var employment = job.EmploymentType ?? string.Empty;
        var travelJob = employment.Contains("Travel", StringComparison.OrdinalIgnoreCase) || employment.Contains("Locum", StringComparison.OrdinalIgnoreCase);
        var home = StateOf(job.Location) ?? "OR";
        var period = job.CompensationPeriod;
        var model = new SaveCandidateAvailabilityModel();

        // Specialties: the job's own (sometimes the short name a clinician would type), plus an adjacent one.
        if (job.Specialty != null)
            model.Specialties.Add(rng.Chance(0.6) ? job.Specialty : SpecialtyAlias.GetValueOrDefault(job.Specialty, job.Specialty));
        else
            model.Specialties.Add("Patient access");
        if (AdjacentSpecialties.TryGetValue(job.Title, out var extra) && rng.Chance(0.6))
            model.Specialties.Add(rng.Pick(extra));

        // States: where the job is, and neighbours for travellers.
        model.PreferredStates.Add(home);
        if (travelJob)
        {
            model.PreferredStates.Add("WA");
            if (rng.Chance(0.5)) model.PreferredStates.Add(rng.Chance(0.5) ? "ID" : "CA");
        }
        else if (rng.Chance(0.35))
        {
            model.PreferredStates.Add("WA");
        }

        // Shift and travel preference follow the job most of the time.
        var shift = job.Shift ?? string.Empty;
        if (rng.Chance(0.75))
        {
            if (shift.Contains("Night", StringComparison.OrdinalIgnoreCase)) model.Shift = CandidateShiftPreferenceConstants.Night;
            else if (shift.Contains("Day", StringComparison.OrdinalIgnoreCase)) model.Shift = CandidateShiftPreferenceConstants.Day;
        }
        if (travelJob)
        {
            model.TravelPreference = rng.Chance(0.6) ? CandidateTravelPreferenceConstants.Travel : CandidateTravelPreferenceConstants.Both;
            model.MinWeeks = rng.Chance(0.5) ? 8 : 13;
            model.MaxWeeks = rng.Chance(0.5) ? 26 : 16;
        }
        else
        {
            model.TravelPreference = rng.Chance(0.75) ? CandidateTravelPreferenceConstants.Local : CandidateTravelPreferenceConstants.Both;
        }

        // Pay: a little under the top of the job's own range, in the job's own period.
        model.MinRate = RoundPay(job.CompensationMax * (decimal)(0.82 + 0.15 * rng.NextDouble()), period);
        model.RatePeriod = period;

        // Dates: around the assignment's start for travel and locum jobs (never in the past), from a few weeks out for permanent ones.
        if (travelJob && job.StartInDays is { } startIn)
        {
            var start = DateOnly.FromDateTime(story.Job.CreatedAt.Date.AddDays(startIn));
            var begin = start.AddDays(-rng.Next(0, 10));
            if (begin < today) begin = today;
            var end = start.AddDays((job.DurationWeeks ?? 13) * 7 + rng.Next(14, 45));
            model.Windows.Add(new AvailabilityWindowModel { From = begin, To = end });
            if (rng.Chance(0.4)) model.Windows.Add(new AvailabilityWindowModel { From = end.AddDays(30), To = end.AddDays(120) });
        }
        else
        {
            var begin = today.AddDays(rng.Next(7, 45));
            model.Windows.Add(new AvailabilityWindowModel { From = begin, To = begin.AddDays(365) });
        }
        if (rng.Chance(0.5)) model.Notes = rng.Pick(ClinicalNotes);

        switch (arch)
        {
            case Archetype.Flexible:
                // A nurse open to clinic work as well as the ICU: both native postings fit (ICU pays well above 26/h, the Medical Assistant job tops out at 27/h).
                model.Specialties = ["ICU", "Family Medicine"];
                model.PreferredStates = ["OR", "WA"];
                model.Shift = null;
                model.TravelPreference = CandidateTravelPreferenceConstants.Both;
                model.MinWeeks = null;
                model.MaxWeeks = null;
                model.MinRate = 26;
                model.RatePeriod = CompensationPeriodConstants.Hourly;
                var begin = today.AddDays(rng.Next(7, 30));
                model.Windows = [new AvailabilityWindowModel { From = begin, To = begin.AddDays(365) }];
                model.Notes = "Open to clinic work as well as the ICU.";
                break;

            case Archetype.PayTooHigh:
                model.MinRate = RoundPay(job.CompensationMax * 1.4m, period);
                break;

            case Archetype.WrongState:
                model.PreferredStates = ["WA", "ID"];
                break;

            case Archetype.WrongSpecialty:
                if (job.Specialty != null) model.Specialties = ["Pediatrics", "Labor and Delivery"];
                else model.PreferredStates = ["WA", "ID"];
                break;
        }

        return model;
    }

    private static string FamilyLabel(JobFamily family) => family switch
    {
        JobFamily.Engineering => "Software engineering",
        JobFamily.Data => "Data analysis",
        JobFamily.Design => "Product design",
        JobFamily.Product => "Product management",
        JobFamily.Sales => "Sales",
        JobFamily.CustomerSuccess => "Customer success",
        JobFamily.Marketing => "Marketing",
        JobFamily.Finance => "Finance",
        _ => "Operations",
    };

    /// <summary>A candidate's answers for a non-clinical job (Brightwater): preferred state, an annual minimum, a start window after their notice period. The job-match rules have no
    /// specialty or dates to compare for these jobs, so only the state (where the location names one) and the pay can drop a posting.</summary>
    private static SaveCandidateAvailabilityModel GenericModel(Rng rng, ApplicationStory story, Archetype arch, DateOnly today)
    {
        var job = story.Job.Definition;
        var home = StateOf(job.Location);
        var model = new SaveCandidateAvailabilityModel();
        if (home != null) model.PreferredStates.Add(home);
        model.Specialties.Add(FamilyLabel(job.Family));
        var begin = today.AddDays(rng.Next(14, 45));
        model.Windows.Add(new AvailabilityWindowModel { From = begin, To = begin.AddDays(365) });
        model.MinRate = RoundPay(job.CompensationMax * (decimal)(0.85 + 0.12 * rng.NextDouble()), job.CompensationPeriod);
        model.RatePeriod = job.CompensationPeriod;
        if (rng.Chance(0.6)) model.Notes = rng.Chance(0.5) ? "Prefer remote or hybrid." : "Two weeks' notice to give.";

        if (arch == Archetype.PayTooHigh) model.MinRate = RoundPay(job.CompensationMax * 1.5m, job.CompensationPeriod);
        if (arch == Archetype.WrongState) model.PreferredStates = [home == "TX" ? "WA" : "TX"];
        return model;
    }

    private static decimal RoundPay(decimal value, CompensationPeriodConstants period)
    {
        var step = period switch
        {
            CompensationPeriodConstants.Hourly => 1m,
            CompensationPeriodConstants.Daily => 50m,
            CompensationPeriodConstants.Weekly => 25m,
            _ => 500m,
        };
        return Math.Round(value / step, MidpointRounding.AwayFromZero) * step;
    }

    /// <summary>The two-letter state of a "City, ST ..." location; null for "Remote (US)".</summary>
    private static string? StateOf(string location)
    {
        var match = Regex.Match(location, @",\s*([A-Z]{2})\b");
        return match.Success ? match.Groups[1].Value : null;
    }

    // ------------------------------------------------------------------ small helpers

    private static uint Hash(string text)
    {
        unchecked
        {
            var h = 2166136261u;
            foreach (var c in text) h = (h ^ c) * 16777619u;
            return h;
        }
    }

    /// <summary>Next weekday business-hours instant at or after <paramref name="at"/>, from this story's own RNG (SeedContext.Business would draw from the shared one), never after <paramref name="cap"/>.</summary>
    private static DateTime BusinessHours(Rng rng, DateTime at, DateTime cap)
    {
        var t = at;
        if (t.Hour < 16) t = t.Date.AddHours(16).AddMinutes(rng.Next(0, 90));
        if (t.Hour >= 23 && t.Minute > 30) t = t.Date.AddDays(1).AddHours(16).AddMinutes(rng.Next(0, 90));
        while (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            t = t.Date.AddDays(1).AddHours(16).AddMinutes(rng.Next(0, 120));
        return t > cap ? cap : t;
    }

    // ------------------------------------------------------------------ sample files (hand-written, no libraries)

    /// <summary>A one-page PDF 1.4 (Helvetica), the same hand-written format as <see cref="ResumePdf"/>. Plain ASCII; delimiters escaped.</summary>
    private static byte[] BuildPdf(IReadOnlyList<(int Size, string Text)> lines)
    {
        var content = new StringBuilder("BT\n");
        var y = 770;
        foreach (var (size, text) in lines)
        {
            content.Append($"/F1 {size} Tf 1 0 0 1 60 {y} Tm ({EscapePdf(text)}) Tj\n");
            y -= size + 8;
        }
        content.Append("ET\n");
        var stream = content.ToString();

        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}endstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static string EscapePdf(string s)
    {
        var ascii = new string(s.Select(c => c < 128 ? c : '?').ToArray());
        return ascii.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
    }

    private const int PngWidth = 240;
    private const int PngHeight = 120;

    /// <summary>A small phone-photo stand-in: a 240x120 PNG with a striped background and the block letters "SAMPLE" / "FICTITIOUS".</summary>
    private static readonly Lazy<byte[]> SamplePng = new(BuildPng);

    private static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['S'] = [" ### ", "#   #", "#    ", " ### ", "    #", "#   #", " ### "],
        ['A'] = [" ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"],
        ['M'] = ["#   #", "## ##", "# # #", "# # #", "#   #", "#   #", "#   #"],
        ['P'] = ["#### ", "#   #", "#   #", "#### ", "#    ", "#    ", "#    "],
        ['L'] = ["#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####"],
        ['E'] = ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####"],
        ['F'] = ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    "],
        ['I'] = ["#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "#####"],
        ['C'] = [" ### ", "#   #", "#    ", "#    ", "#    ", "#   #", " ### "],
        ['T'] = ["#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  "],
        ['O'] = [" ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### "],
        ['U'] = ["#   #", "#   #", "#   #", "#   #", "#   #", "#   #", " ### "],
    };

    private static bool InLine(string text, int top, int x, int y)
    {
        const int scale = 3, advance = 18, rows = 7;
        if (y < top || y >= top + rows * scale) return false;
        var left = (PngWidth - (text.Length * advance - 3)) / 2;
        var dx = x - left;
        if (dx < 0) return false;
        var index = dx / advance;
        if (index >= text.Length) return false;
        var within = dx % advance;
        if (within >= 5 * scale) return false;
        return Glyphs[text[index]][(y - top) / scale][within / scale] == '#';
    }

    private static byte[] BuildPng()
    {
        var raw = new byte[(PngWidth * 3 + 1) * PngHeight];
        for (var y = 0; y < PngHeight; y++)
        {
            var row = y * (PngWidth * 3 + 1);
            raw[row] = 0; // filter: none
            for (var x = 0; x < PngWidth; x++)
            {
                byte r, g, b;
                if (x < 3 || y < 3 || x >= PngWidth - 3 || y >= PngHeight - 3) { r = 110; g = 110; b = 120; }
                else if (((x + y) / 10) % 2 == 0) { r = 236; g = 240; b = 246; }
                else { r = 248; g = 249; b = 252; }
                if (InLine("SAMPLE", 22, x, y) || InLine("FICTITIOUS", 62, x, y)) { r = 190; g = 50; b = 50; }
                var i = row + 1 + x * 3;
                raw[i] = r;
                raw[i + 1] = g;
                raw[i + 2] = b;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(raw, 0, raw.Length);

        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0, 4), PngWidth);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), PngHeight);
        header[8] = 8; // bit depth
        header[9] = 2; // colour type: RGB

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var typeBytes = Encoding.ASCII.GetBytes(type);
        var buffer = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, (uint)data.Length);
        stream.Write(buffer, 0, 4);
        stream.Write(typeBytes, 0, typeBytes.Length);
        stream.Write(data, 0, data.Length);
        var crcInput = new byte[typeBytes.Length + data.Length];
        Buffer.BlockCopy(typeBytes, 0, crcInput, 0, typeBytes.Length);
        Buffer.BlockCopy(data, 0, crcInput, typeBytes.Length, data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(buffer, Crc32(crcInput));
        stream.Write(buffer, 0, 4);
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    private static uint Crc32(byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFFu] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
