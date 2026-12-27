namespace Nullref.HireHub.MockData.Catalog;

/// <summary>Everything that makes one demo tenant different from another. Pure data - the
/// seeding code (Seeding/TenantSeeder.cs) is identical for every profile.</summary>
public sealed record DemoTenantProfile
{
    public required string TenantName { get; init; }
    public required string CompanyName { get; init; }
    /// <summary>Staff logins are first.last@{EmailDomain}. Reserved ".example" TLD - never a real domain.</summary>
    public required string EmailDomain { get; init; }
    public required string Website { get; init; }
    public required string Address { get; init; }
    public required string Headline { get; init; }
    public required string CareerSiteDescription { get; init; }
    public required string PrimaryColorHex { get; init; }

    /// <summary>How long before "today" the tenant signed up. Everything else happens after this.</summary>
    public required int TenantAgeDays { get; init; }

    public required IReadOnlyList<DemoUser> Users { get; init; }
    public required IReadOnlyList<DemoJob> Jobs { get; init; }

    /// <summary>Chunk 57a: the staffing clients (with facilities and contacts) the tenant's jobs are at. A job's <see cref="DemoJob.Facility"/> text is matched to a facility here by name, so every demo
    /// job and assignment points at a facility record. Empty for a tenant with no facilities.</summary>
    public IReadOnlyList<DemoClient> Clients { get; init; } = [];

    /// <summary>Chunk 68a: where the tenant's candidates live (city, state, real ZIP that exists in the ZCTA gazetteer, weight), picked deterministically per candidate by <see cref="Seeding.GeographyStory"/> (no random numbers). Empty = no home locations.</summary>
    public IReadOnlyList<DemoHomeLocation> HomeLocations { get; init; } = [];

    /// <summary>Chunk 68a: where travelling clinicians live (other states). <see cref="Seeding.GeographyStory"/> draws from this list for 35% of the agency-database candidates (the placed clinicians) and 8% of the rest.</summary>
    public IReadOnlyList<DemoHomeLocation> TravelHomeLocations { get; init; } = [];

    /// <summary>Adds the "Engineering pipeline" (assessment + onsite stages) next to the default one.</summary>
    public bool HasEngineeringPipeline { get; init; }

    /// <summary>A clinical employer: its default pipeline's workflow gets the healthcare-flavoured transitions (fast-track a credentialed
    /// locum, re-verify credentials, re-open after a credential lapse) instead of the general ones. See Seeding/Finishing.cs.</summary>
    public bool IsHealthcare { get; init; }

    /// <summary>Candidates added straight to the talent pool (no ticket): referrals and sourced profiles.</summary>
    public int TalentPoolCandidates { get; init; }

    /// <summary>Candidate e-mail domains (all reserved example domains).</summary>
    public IReadOnlyList<string> CandidateEmailDomains { get; init; } = ["example.com", "example.net", "example.org", "mail.example"];

    /// <summary>US area codes used for candidate phone numbers (always the fictional 555-01xx range).</summary>
    public required IReadOnlyList<string> AreaCodes { get; init; }

    /// <summary>Slack / Teams channels created through ChatChannelService once the history exists (see Seeding/Integrations.cs).</summary>
    public IReadOnlyList<DemoChatChannel> ChatChannels { get; init; } = [];

    /// <summary>Job-board integration clients (each gets one API token) created through IntegrationClientService.</summary>
    public IReadOnlyList<DemoIntegrationClient> IntegrationClients { get; init; } = [];

    /// <summary>The boards' own staff (M20), pushed through IntegrationUserService once their client exists (Seeding/IntegrationUsers.cs).</summary>
    public IReadOnlyList<DemoIntegrationUser> IntegrationUsers { get; init; } = [];

    /// <summary>Recruiter and hiring team of the client-owned jobs, by the boards' own user ids (Seeding/IntegrationUsers.cs).</summary>
    public IReadOnlyList<DemoIntegrationJobPeople> IntegrationJobPeople { get; init; } = [];
}

/// <summary>A demo Slack / Teams channel. <see cref="WebhookUrl"/> must pass ChatWebhookUrlRules for the provider yet point at
/// nothing real (clearly fake ids on the real allowlisted host). Demo channels are created switched OFF (IsActive = false) unless
/// a profile says otherwise, because the allowlisted hosts are real: an active channel would let the RestApi post to Slack/Teams.</summary>
public sealed record DemoChatChannel(
    string Name,
    ChatProviderConstants Provider,
    string WebhookUrl,
    IReadOnlyList<ChatEventKindConstants> Events,
    bool IncludeCandidateNames = true,
    bool IsActive = false);

/// <summary>A demo job-board integration client. <see cref="Slug"/> is what jobs name in <c>DemoJob.IntegrationClientSlug</c>;
/// <see cref="Domain"/> is the board's site (used for the jobs' apply URLs). The user settings (M20) are what staff tick on the
/// client: <see cref="CanManageUsers"/> opens <c>/users</c>; <see cref="LinkExistingUsers"/> lets a push adopt an existing HireHub account;
/// <see cref="DefaultUserRole"/> (a role NAME, null = the built-in Manager) is what a user with no roles gets; <see cref="RoleMapping"/> says which
/// HireHub role each of the board's role keys grants. Every role named here must be free of administrative permissions or the service refuses it.
/// Invitations are never sent (the seeder always saves SendUserInvites = false).</summary>
public sealed record DemoIntegrationClient(
    string Slug,
    string Name,
    string SourceLabel,
    string Domain,
    string Description,
    string DefaultRecruiterKey,
    bool CanReadPostings = false,
    string TokenName = "Job board sync",
    bool CanManageUsers = false,
    bool LinkExistingUsers = false,
    string? DefaultUserRole = null,
    IReadOnlyList<DemoIntegrationRoleMapping>? RoleMapping = null);

/// <summary>One line of a client's role mapping: the board's own role key and the NAME of the HireHub role it grants.</summary>
public sealed record DemoIntegrationRoleMapping(string ExternalRole, string HireHubRole);

/// <summary>A staff user of a job board, as the board would push it in an item of <c>POST users:batch</c>. A user with no
/// <see cref="ExternalRoles"/> gets the client's default role. <see cref="Deactivate"/> deactivates the user after the push, as <c>POST users:deactivate</c> would.
/// <see cref="LinksStaffKey"/> names an EXISTING HireHub staff member (a <see cref="DemoUser.Key"/>) whose e-mail the push uses, so the client
/// (which must have LinkExistingUsers) links that account instead of creating one. <see cref="SetKnownPassword"/> gives the new account the
/// seeder's staff password through the real set-password flow (no e-mail), so a demo viewer can sign in as that one external user; all
/// the others have no password, exactly like a real integration-created user before they open their invitation.</summary>
public sealed record DemoIntegrationUser(
    string ClientSlug,
    string ExternalId,
    string FirstName,
    string LastName,
    string? Email,
    string Title,
    string Phone,
    IReadOnlyList<string> ExternalRoles,
    bool Deactivate = false,
    string? LinksStaffKey = null,
    bool SetKnownPassword = false);

/// <summary>The recruiter and hiring team of one client-owned job, by the board's own user ids (<c>externalRecruiterUserId</c> /
/// <c>externalActors</c> of the job push). <see cref="JobExternalId"/> is the job's <see cref="DemoJob.ExternalId"/>.</summary>
public sealed record DemoIntegrationJobPeople(string JobExternalId, string? RecruiterExternalUserId, IReadOnlyList<DemoIntegrationJobActor> Actors);

/// <summary>One member of a job's hiring team: HiringManager, Coordinator, Interviewer, Approver or Observer (never Recruiter).</summary>
public sealed record DemoIntegrationJobActor(string ExternalUserId, JobRoleConstants Role);

public enum DemoUserRole { Admin, Recruiter, Manager }

/// <summary>A staff login. <see cref="Key"/> is how jobs refer to people (recruiter, hiring manager,
/// interviewers). Extra custom roles are granted on top of the built-in one.</summary>
public sealed record DemoUser(
    string Key,
    string FirstName,
    string LastName,
    string JobTitle,
    DemoUserRole Role,
    bool IsHiringManager = false,
    bool IsInterviewer = false,
    bool IsActive = true);

/// <summary>Where a job is at "today". Drives its JobEvent history, its openings and which
/// application outcomes it can have.</summary>
public enum DemoJobLifecycle
{
    /// <summary>Approved, opened and on the career site. The bulk of the demo.</summary>
    OpenPosted,
    /// <summary>Open but deliberately not advertised (internal / confidential search).</summary>
    OpenUnposted,
    /// <summary>Was open and posted, then put on hold a couple of weeks ago - pipeline frozen.</summary>
    OnHold,
    /// <summary>All openings filled; job closed via the Filled event.</summary>
    Filled,
    /// <summary>Requisition cancelled mid-search; the remaining candidates were closed out.</summary>
    Cancelled,
    /// <summary>Just created - kickoff in progress, opening still waiting on approval, no applicants.</summary>
    AwaitingApproval,
}

/// <summary>A demo staffing client. <see cref="Facilities"/> are matched to jobs by <see cref="DemoFacility.Name"/>.</summary>
public sealed record DemoClient(string Name, ClientKindConstants Kind, string? Website, string? Phone, string? Notes, IReadOnlyList<DemoFacility> Facilities, IReadOnlyList<DemoClientContact> Contacts);

/// <summary>A candidate home location: city, two-letter state, ZIP and a relative <see cref="Weight"/> in its list (Chunk 68a).</summary>
public sealed record DemoHomeLocation(string City, string State, string Zip, int Weight);

public sealed record DemoFacility(string Name, string? AddressLine1, string? City, string? State, string? PostalCode, string? Phone);

/// <summary>A business contact. <see cref="FacilityName"/> null means the contact belongs to the client as a whole.</summary>
public sealed record DemoClientContact(string FirstName, string LastName, string? Title, ClientContactRoleConstants Role, string? Email, string? Phone, string? FacilityName = null, bool IsPrimary = false, string? Notes = null);

public enum JobFamily { Engineering, Data, Design, Product, Sales, CustomerSuccess, Marketing, Finance, Operations, Clinical, PatientServices }

public sealed record DemoJob
{
    public required string Title { get; init; }
    public required JobFamily Family { get; init; }
    public required string Location { get; init; }
    public required decimal CompensationMin { get; init; }
    public required decimal CompensationMax { get; init; }
    public CompensationPeriodConstants CompensationPeriod { get; init; } = CompensationPeriodConstants.Annual;
    // Job-board fields (2026-09-29): what a job copied across from a child job board (therapy,
    // nursing, locum tenens) carries. All optional - a plain HireHub-native job leaves them null.
    /// <summary>The job's primary key in the foreign system it was "copied from". Null = HireHub-native.</summary>
    public string? ExternalId { get; init; }
    /// <summary>Slug of the <see cref="DemoIntegrationClient"/> that "owns" this job (needs <see cref="ExternalId"/>). Ownership is applied
    /// after the whole history ran (Seeding/Integrations.cs): a client-owned job is read-only for staff.</summary>
    public string? IntegrationClientSlug { get; init; }
    public string? Specialty { get; init; }
    /// <summary>The facility or employer the job is at, when that differs from the tenant itself.</summary>
    public string? Facility { get; init; }
    public string? EmploymentType { get; init; }
    /// <summary>Days after the requisition was created that the assignment starts. Null = no start date.</summary>
    public int? StartInDays { get; init; }
    public int? DurationWeeks { get; init; }
    public string? Shift { get; init; }
    public required DemoJobLifecycle Lifecycle { get; init; }
    public bool IsConfidential { get; init; }
    /// <summary>Uses the Engineering pipeline (profile must have one) instead of the default.</summary>
    public bool UseEngineeringPipeline { get; init; }
    public required string RecruiterKey { get; init; }
    /// <summary>Set when the requisition changed hands mid-search (shows JobRecruiterHistory).</summary>
    public string? PreviousRecruiterKey { get; init; }
    public required string HiringManagerKey { get; init; }
    public required IReadOnlyList<string> InterviewerKeys { get; init; }
    public string? CoordinatorKey { get; init; }
    /// <summary>Days before today the requisition was created.</summary>
    public required int CreatedDaysAgo { get; init; }
    /// <summary>For OnHold/Filled/Cancelled: days before today it happened. Null = a recent default.</summary>
    public int? ClosedDaysAgo { get; init; }
    public required int Openings { get; init; }
    /// <summary>Roughly how many applications the job has received. The actual count varies a little.</summary>
    public required int Applicants { get; init; }
    public required string Summary { get; init; }
    public required IReadOnlyList<string> Responsibilities { get; init; }
    public required IReadOnlyList<string> Requirements { get; init; }
    /// <summary>Skill tags applicants get.</summary>
    public required IReadOnlyList<string> Skills { get; init; }
    /// <summary>Scorecard: category -> attributes. Jobs without one get no interview kits/scorecards.</summary>
    public IReadOnlyList<(string Category, string[] Attributes)> Scorecard { get; init; } = [];
}
