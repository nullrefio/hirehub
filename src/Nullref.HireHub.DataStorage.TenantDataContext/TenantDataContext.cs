using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.DataStorage.TenantDataContext;

/// <summary>
/// Per-tenant business data. One PostgreSQL SCHEMA per tenant, named by the tenant's Guid
/// ("t_{tenantId:N}" - Postgres schema/role identifiers can't start with a digit, so a "t_"
/// prefix is added, see <see cref="SchemaNameFor"/>). Derives from
/// <see cref="Nullref.EFCore.Extensions.TenantContextBase{T}"/> (TenantId, audit fields,
/// tenant-entity guards all come from there for free), exposes each table as a
/// `public virtual DbSet&lt;T&gt; X { get; protected set; }`, and maps every entity via an
/// <see cref="IEntityTypeConfiguration{TEntity}"/> in the sibling Configuration/ folder instead
/// of inline `modelBuilder.Entity&lt;T&gt;()...` calls in OnModelCreating.
///
/// Deliberately schema-agnostic (the reference project's TenantDataContext pattern, copied wholesale):
/// the model never calls <see cref="ModelBuilder.HasDefaultSchema"/>, so generated migrations
/// contain unqualified `CREATE TABLE "x"` with no schema baked in, and the same migration file
/// replays correctly against any tenant. Schema resolution happens entirely at the Postgres
/// connection level instead - InstallerWorker (DataStorage.MigrationBase) sets the connection's
/// SearchPath explicitly while migrating, and at ordinary runtime the role name equals the
/// schema name (both <see cref="SchemaNameFor"/>), so simply connecting as that tenant's role
/// resolves unqualified table references via Postgres's own default `search_path` ("$user",
/// public) - no per-tenant compiled model or model-cache-key factory needed.
/// </summary>
public class TenantDataContext : TenantContextBase<Guid>
{
    public TenantDataContext(IContextStartup<Guid> startup, DbContextOptions options)
        : base(startup, options)
    {
    }

    /// <summary>Convenience factory for call sites that just need "the tenant's context for this
    /// tenant id" without building a <see cref="TenantContextStartup{T}"/> by hand.</summary>
    public static TenantDataContext Create(DbContextOptions options, Guid tenantId)
        => new(new TenantContextStartup<Guid>(null, tenantId), options);

    public virtual DbSet<Company> Company { get; protected set; } = null!;

    public virtual DbSet<UserAccount> UserAccount { get; protected set; } = null!;

    public virtual DbSet<Candidate> Candidate { get; protected set; } = null!;

    public virtual DbSet<Job> Job { get; protected set; } = null!;

    public virtual DbSet<Permission> Permission { get; protected set; } = null!;

    public virtual DbSet<Role> Role { get; protected set; } = null!;

    public virtual DbSet<CustomField> CustomField { get; protected set; } = null!;

    public virtual DbSet<Ticket> Ticket { get; protected set; } = null!;

    public virtual DbSet<Pipeline> Pipeline { get; protected set; } = null!;

    public virtual DbSet<PipelineStage> PipelineStage { get; protected set; } = null!;

    /// <summary>Per-job role grants (TIER0-CHUNK2-SPEC.md) — not append-only, a real delete.</summary>
    public virtual DbSet<JobRoleActor> JobRoleActor { get; protected set; } = null!;

    /// <summary>Append-only stage history. Never update or delete a row here.</summary>
    public virtual DbSet<TicketStageTransition> TicketStageTransition { get; protected set; } = null!;

    /// <summary>Append-only job lifecycle history. Never update or delete a row here.</summary>
    public virtual DbSet<JobEvent> JobEvent { get; protected set; } = null!;

    /// <summary>Append-only, hash-chained audit log (TIER0-CHUNK3-SPEC.md). Never update or
    /// delete a row here - write only through Services.Core's IAuditService, never Add() this
    /// DbSet directly from a feature service.</summary>
    public virtual DbSet<AuditEntry> AuditEntry { get; protected set; } = null!;

    /// <summary>A single authorised headcount slot on a Job (TIER0-CHUNK4-SPEC.md). A Ticket is
    /// never linked to an Opening during the pipeline - only FilledByTicketId at hire time.</summary>
    public virtual DbSet<Opening> Opening { get; protected set; } = null!;

    /// <summary>Effective-dated history of Job.RecruiterUserId (TIER0-CHUNK4-SPEC.md §3.5). At
    /// most one row per Job has ValidTo == null (the current row) - write only through
    /// JobService.SetRecruiter, which also updates Job.RecruiterUserId in the same
    /// SaveChanges.</summary>
    public virtual DbSet<JobRecruiterHistory> JobRecruiterHistory { get; protected set; } = null!;

    /// <summary>Effective-dated history of Candidate.Source (TIER0-CHUNK4-SPEC.md §3.5). Same
    /// shape as JobRecruiterHistory - write only through CandidateService.SetSource.</summary>
    public virtual DbSet<CandidateSourceHistory> CandidateSourceHistory { get; protected set; } = null!;

    public virtual DbSet<CandidateNote> CandidateNote { get; protected set; } = null!;

    /// <summary>A named, storable structured filter (TIER0-CHUNK5-SPEC.md). FilterAst is the
    /// same FilterNodeModel shape TicketListQueryModel.FilterAst uses for an ad-hoc, unsaved filter -
    /// write only through ISavedViewService, which enforces the OwnerUserId check on
    /// Update/Delete.</summary>
    public virtual DbSet<SavedView> SavedView { get; protected set; } = null!;

    /// <summary>Chunk 52d: the ordered saved-view rules that colour board cards when Company.BoardCardColorMode is Rules. Max 10 rows, only
    /// Tenant-shared saved views - write only through IBoardColorRuleService.</summary>
    public virtual DbSet<BoardCardColorRule> BoardCardColorRule { get; protected set; } = null!;

    /// <summary>Per-job screener questions (TIER0-CHUNK7-SPEC.md §0 Decision 1) — a join over
    /// the tenant-wide CustomField, capped at 25 rows per Job, write only through
    /// IJobQuestionService.</summary>
    public virtual DbSet<JobCustomField> JobCustomField { get; protected set; } = null!;

    /// <summary>Append-only per-question drop-off telemetry for the anonymous public
    /// application flow (TIER0-CHUNK7-SPEC.md §0 Decision 9). Never update or delete a row
    /// here.</summary>
    public virtual DbSet<ApplicationFunnelEvent> ApplicationFunnelEvent { get; protected set; } = null!;

    /// <summary>Validator-enforced reasons for a ticket exiting the pipeline
    /// (TIER0-CHUNK9-SPEC.md §0 Decision 1/2) — write only through IOutcomeReasonService.</summary>
    public virtual DbSet<OutcomeReason> OutcomeReason { get; protected set; } = null!;

    /// <summary>General-purpose, tenant-configurable email catalog (TIER0-CHUNK9-SPEC.md §0
    /// Decision 4) — write only through IEmailTemplateService.</summary>
    public virtual DbSet<EmailTemplate> EmailTemplate { get; protected set; } = null!;

    /// <summary>Append-only log of candidate-facing emails actually sent from a Ticket
    /// (TIER0-CHUNK9-SPEC.md §0 Decisions 7-9). Never update or delete a row here — write only
    /// through ITicketEmailService.Send.</summary>
    public virtual DbSet<TicketEmail> TicketEmail { get; protected set; } = null!;

    /// <summary>Confirmed interview time blocks (TIER0-CHUNK10-SPEC.md §0 Decision 1) — write
    /// only through IInterviewSchedulingService.</summary>
    public virtual DbSet<InterviewPanel> InterviewPanel { get; protected set; } = null!;

    /// <summary>Per-panel interviewer/hiring-manager rows — a real, deletable child of
    /// InterviewPanel, not append-only.</summary>
    public virtual DbSet<InterviewPanelParticipant> InterviewPanelParticipant { get; protected set; } = null!;

    /// <summary>A candidate self-scheduling invitation (TIER0-CHUNK10-SPEC.md §0 Decision 4)
    /// secured by an opaque Token — write only through IInterviewSlotOfferService.</summary>
    public virtual DbSet<InterviewSlotOffer> InterviewSlotOffer { get; protected set; } = null!;

    /// <summary>Per-offer candidate-facing time windows — a real, deletable child of
    /// InterviewSlotOffer, cascades with it.</summary>
    public virtual DbSet<InterviewSlotOption> InterviewSlotOption { get; protected set; } = null!;

    /// <summary>A Job's scorecard definition — at most one per Job (TIER0-CHUNK11-SPEC.md §0
    /// Decision 1), schema-enforced. Write only through IScorecardService.</summary>
    public virtual DbSet<Scorecard> Scorecard { get; protected set; } = null!;

    /// <summary>The kickoff alignment artifact for a Job (TIER0-CHUNK19-SPEC.md §0
    /// Decision 1) — at most one per Job, schema-enforced. Non-blocking: nothing else reads it.
    /// Write only through IJobKickoffService.</summary>
    public virtual DbSet<JobKickoff> JobKickoff { get; protected set; } = null!;

    /// <summary>A grouping section on a Scorecard, capped at 4 per Scorecard (service-enforced).</summary>
    public virtual DbSet<ScorecardCategory> ScorecardCategory { get; protected set; } = null!;

    /// <summary>A rateable attribute within a ScorecardCategory, capped at 6 per category
    /// (service-enforced).</summary>
    public virtual DbSet<ScorecardAttribute> ScorecardAttribute { get; protected set; } = null!;

    /// <summary>What one InterviewPanel's interviewers see and fill out — 1:1 with an
    /// InterviewPanel (TIER0-CHUNK11-SPEC.md §0 Decision 3), schema-enforced. Write only through
    /// IInterviewKitService.</summary>
    public virtual DbSet<InterviewKit> InterviewKit { get; protected set; } = null!;

    /// <summary>Join: one ScorecardAttribute an InterviewKit focuses on, capped at 6 per kit
    /// (service-enforced) — a real, deletable row, not append-only.</summary>
    public virtual DbSet<InterviewKitFocusAttribute> InterviewKitFocusAttribute { get; protected set; } = null!;

    /// <summary>A free-form question attached to an InterviewKit, optionally linked to one
    /// ScorecardAttribute (TIER0-CHUNK11-SPEC.md §0 Decision 10).</summary>
    public virtual DbSet<CustomQuestion> CustomQuestion { get; protected set; } = null!;

    /// <summary>One interviewer's feedback form for one InterviewKit — one row per
    /// (InterviewKit, InterviewerUserId), schema-enforced (TIER0-CHUNK11-SPEC.md §0 Decision 6).
    /// Draft until Submitted; immutable once Submitted. Write only through
    /// IScorecardSubmissionService.</summary>
    public virtual DbSet<ScorecardSubmission> ScorecardSubmission { get; protected set; } = null!;

    /// <summary>One rated ScorecardAttribute within a ScorecardSubmission — a real historical
    /// fact, FK to ScorecardAttribute is Restrict.</summary>
    public virtual DbSet<ScorecardSubmissionRating> ScorecardSubmissionRating { get; protected set; } = null!;

    /// <summary>One answered CustomQuestion within a ScorecardSubmission — a real historical
    /// fact, FK to CustomQuestion is Restrict.</summary>
    public virtual DbSet<ScorecardSubmissionAnswer> ScorecardSubmissionAnswer { get; protected set; } = null!;

    /// <summary>General-purpose, tenant-configurable offer-letter-template catalog
    /// (TIER0-CHUNK11B-SPEC.md § 4) — write only through IOfferLetterTemplateService.</summary>
    public virtual DbSet<OfferLetterTemplate> OfferLetterTemplate { get; protected set; } = null!;

    /// <summary>A plain tenant catalog of offer-decline reasons (TIER0-CHUNK11B-SPEC.md § 4)
    /// — write only through IOfferDeclineReasonService.</summary>
    public virtual DbSet<OfferDeclineReason> OfferDeclineReason { get; protected set; } = null!;

    /// <summary>One offer extended (or in progress toward being extended) on a Ticket
    /// (TIER0-CHUNK11B-SPEC.md § 4) — at most one LIVE offer per ticket, enforced by
    /// IOfferService, not by the schema. Write only through IOfferService.</summary>
    public virtual DbSet<Offer> Offer { get; protected set; } = null!;

    /// <summary>A configured move between two stages of a Pipeline (TIER0-CHUNK16-SPEC.md
    /// §4) — pure configuration, may be deleted freely, never referenced by
    /// TicketStageTransition history. Write only through IWorkflowService.</summary>
    public virtual DbSet<StageTransition> StageTransition { get; protected set; } = null!;

    /// <summary>One predicate a StageTransition must satisfy before MoveStage allows the
    /// move (TIER0-CHUNK16-SPEC.md §4/§5). Cascades with its parent StageTransition. Write
    /// only through IWorkflowService.</summary>
    public virtual DbSet<TransitionRule> TransitionRule { get; protected set; } = null!;

    /// <summary>One best-effort action a StageTransition runs after the move commits
    /// (TIER0-CHUNK16-SPEC.md §4/§6). Cascades with its parent StageTransition. Write only
    /// through IWorkflowService.</summary>
    public virtual DbSet<TransitionEffect> TransitionEffect { get; protected set; } = null!;

    /// <summary>A tenant-configured "when X happens, do Y" policy (TIER0-CHUNK17-SPEC.md §4) —
    /// trigger + optional Condition + ordered Actions. Write only through IAutomationService.</summary>
    public virtual DbSet<AutomationRule> AutomationRule { get; protected set; } = null!;

    /// <summary>One ordered action an AutomationRule runs (TIER0-CHUNK17-SPEC.md §4/§6).
    /// Cascades with its parent AutomationRule. Write only through IAutomationService.</summary>
    public virtual DbSet<AutomationAction> AutomationAction { get; protected set; } = null!;

    /// <summary>The per-execution audit log of one AutomationRule firing
    /// (TIER0-CHUNK17-SPEC.md §4/§0 Decision 8) — also the time-based-trigger dedupe ledger.
    /// Write only through IAutomationTriggerService.</summary>
    public virtual DbSet<AutomationRun> AutomationRun { get; protected set; } = null!;

    /// <summary>A litigation/charge hold protecting a Ticket or an entire Job's tickets from
    /// purge (TIER0-CHUNK21-SPEC.md §0 Decisions 6-9) — not append-only, has exactly one
    /// legitimate mutation (closing). Write only through IRecordKeepingService.</summary>
    public virtual DbSet<LegalHold> LegalHold { get; protected set; } = null!;

    /// <summary>Effective-dated retention duration per RecordClassConstants
    /// (TIER0-CHUNK21-SPEC.md §0 Decision 10/11) — same ValidFrom/ValidTo shape as
    /// JobRecruiterHistory. Write only through IRecordKeepingService.SetRetentionPolicy.</summary>
    public virtual DbSet<RetentionPolicy> RetentionPolicy { get; protected set; } = null!;

    /// <summary>A point-in-time capture of a Job's public-facing content, taken when a Posted
    /// JobEvent fires (TIER0-CHUNK21-SPEC.md §0 Decision 17). Append-only. Write only through
    /// JobService.RecordEvent.</summary>
    public virtual DbSet<JobPostingSnapshot> JobPostingSnapshot { get; protected set; } = null!;

    /// <summary>Admin-curated denylist of Email/EmailDomain/IpAddress entries that hard-block
    /// the anonymous public application path (TIER0-CHUNK22-SPEC.md §0 Decisions 8/9). Write
    /// only through IApplicationIntegrityService.</summary>
    public virtual DbSet<SpamBlocklistEntry> SpamBlocklistEntry { get; protected set; } = null!;

    /// <summary>Emailed magic-link sign-in tokens for the candidate hub (CANDIDATE-HUB-PLAN.md
    /// §2.2); stores only the SHA-256 of each token. Write only through ICandidateAuthService.</summary>
    public virtual DbSet<CandidateLoginToken> CandidateLoginToken { get; protected set; } = null!;

    /// <summary>Emailed one-click action links for staff (approve or reject an offer, advance a ticket; Chunk 51); stores only
    /// the SHA-256 of each token. Write only through IStaffActionTokenService / IStaffActionNotifier.</summary>
    public virtual DbSet<StaffActionToken> StaffActionToken { get; protected set; } = null!;

    /// <summary>Idempotency record of the overdue-interview-feedback reminders that were sent (Chunk 50a). Write only through
    /// IFeedbackReminderService.</summary>
    public virtual DbSet<FeedbackReminder> FeedbackReminder { get; protected set; } = null!;

    /// <summary>Slack / Microsoft Teams webhook channels notifications are posted to (Chunk 50b). The URL is stored encrypted. Write only
    /// through IChatChannelService / IChatDeliveryService.</summary>
    public virtual DbSet<ChatChannel> ChatChannel { get; protected set; } = null!;

    /// <summary>Messaging identity of a recruiter or a candidate email (see Party). Write only
    /// through the Message feature services.</summary>
    public virtual DbSet<Party> Party { get; protected set; } = null!;

    /// <summary>One link of a mobile refresh-token chain (MOBILE-APP-PLAN.md section 3.4); stores only the SHA-256 of each token.
    /// Write only through IMobileSessionService / IMobileAuthService.</summary>
    public virtual DbSet<MobileSession> MobileSession { get; protected set; } = null!;

    /// <summary>A phone a party uses the mobile app on, with its push token. Write only through IDeviceService.</summary>
    public virtual DbSet<DeviceRegistration> DeviceRegistration { get; protected set; } = null!;

    /// <summary>An in-app notification of a mobile user, which doubles as the push outbox. Write only through INotificationPublisher / INotificationService.</summary>
    public virtual DbSet<Notification> Notification { get; protected set; } = null!;

    /// <summary>A mobile user's push / email / quiet-hours choice for one notification type. Write only through INotificationService.</summary>
    public virtual DbSet<NotificationPreference> NotificationPreference { get; protected set; } = null!;

    /// <summary>A candidate's request, from the mobile app, to have their data deleted; staff action it. Write only through ICandidateProfileService / IRecordKeepingService.</summary>
    public virtual DbSet<CandidateDataDeletionRequest> CandidateDataDeletionRequest { get; protected set; } = null!;

    /// <summary>A kind of document the credential wallet accepts (state licence, BLS, ...), a tenant lookup seeded with the medical defaults. Write only through ICredentialTypeService.</summary>
    public virtual DbSet<CredentialType> CredentialType { get; protected set; } = null!;

    /// <summary>A document in a candidate's credential wallet; the file is in the document store. Write only through ICandidateCredentialService.</summary>
    public virtual DbSet<CandidateCredential> CandidateCredential { get; protected set; } = null!;

    /// <summary>When and how a candidate wants to work (windows, states, shift, pay, specialties), one row per candidate Party. Write only through ICandidateAvailabilityService.</summary>
    public virtual DbSet<CandidateAvailability> CandidateAvailability { get; protected set; } = null!;

    /// <summary>A credential type a job asks for (a checklist item on the application). Write only through IJobCredentialRequirementService.</summary>
    public virtual DbSet<JobCredentialRequirement> JobCredentialRequirement { get; protected set; } = null!;

    /// <summary>The short-lived opaque code behind a candidate's "My QR" that a recruiter scans at an event. Write only through ICandidateQrService.</summary>
    public virtual DbSet<CandidateQrCode> CandidateQrCode { get; protected set; } = null!;

    /// <summary>A candidate's referral link (to one job or the whole career site) and the application it led to. Write only through ICandidateReferralService and IReferralTrackingService.</summary>
    public virtual DbSet<Referral> Referral { get; protected set; } = null!;

    /// <summary>A recruiter &lt;-&gt; candidate thread about one ticket. Write only through
    /// IMessageService/ICandidateMessageService.</summary>
    public virtual DbSet<Conversation> Conversation { get; protected set; } = null!;

    public virtual DbSet<ConversationParticipant> ConversationParticipant { get; protected set; } = null!;

    public virtual DbSet<Message> Message { get; protected set; } = null!;

    /// <summary>An outside system that talks to the tenant through the IntegrationApi host (Chunk 46b,
    /// INTEGRATION-API-SPEC.md section 4) - write only through IIntegrationClientService.</summary>
    public virtual DbSet<IntegrationClient> IntegrationClient { get; protected set; } = null!;

    /// <summary>A client's own id for a candidate (later an application) mapped to the HireHub row (Chunk 46d,
    /// INTEGRATION-API-SPEC.md 5.4) - write only through IIntegrationCandidateService.</summary>
    public virtual DbSet<ExternalReference> ExternalReference { get; protected set; } = null!;

    /// <summary>A staffing client: a health system, hospital, clinic or MSP the agency places clinicians with (Chunk 57a). Write only through IClientService.</summary>
    public virtual DbSet<Client> Client { get; protected set; } = null!;

    /// <summary>A client's facility: what a job and an assignment point at (Chunk 57a). Write only through IClientService.</summary>
    public virtual DbSet<Facility> Facility { get; protected set; } = null!;

    /// <summary>A business contact at a client, optionally tied to a facility (Chunk 57a). Not a candidate. Write only through IClientService.</summary>
    public virtual DbSet<ClientContact> ClientContact { get; protected set; } = null!;

    /// <summary>A credential type a client (or one of its facilities) asks for, added to the requirements of its jobs (Chunk 57c). Write only through IClientCredentialRequirementService.</summary>
    public virtual DbSet<ClientCredentialRequirement> ClientCredentialRequirement { get; protected set; } = null!;

    /// <summary>A candidate sent to a client for a job, with the client's answer (Chunk 58a). Write only through ISubmittalService.</summary>
    public virtual DbSet<Submittal> Submittal { get; protected set; } = null!;

    /// <summary>A named, hand-kept list of candidates, jobs or client contacts (Chunk 59b). Write only through IHotlistService.</summary>
    public virtual DbSet<Hotlist> Hotlist { get; protected set; } = null!;

    /// <summary>One candidate, job or client contact on a hotlist, in order (Chunk 59b). Write only through IHotlistService.</summary>
    public virtual DbSet<HotlistItem> HotlistItem { get; protected set; } = null!;

    /// <summary>What the agency spent on one application source in one month (Chunk 69), matched to the Source yield report by <c>SourceKey</c>. Write only through ISourceSpendService.</summary>
    public virtual DbSet<SourceSpend> SourceSpend { get; protected set; } = null!;

    /// <summary>A weekly target (a count, or spread) for one recruiter or the team default, effective-dated (Chunk 62b). Write only through IRecruiterTargetService.</summary>
    public virtual DbSet<RecruiterTarget> RecruiterTarget { get; protected set; } = null!;

    /// <summary>A weekly digest a staff user asked for: day, hour, e-mail or chat channel, and the sections it holds (Chunk 63d). Write only through IScheduledDigestService.</summary>
    public virtual DbSet<ScheduledDigest> ScheduledDigest { get; protected set; } = null!;

    /// <summary>A placement after Hired: where a hired clinician works and for which dates (Chunk 54a). Write only through IAssignmentService.</summary>
    public virtual DbSet<Assignment> Assignment { get; protected set; } = null!;

    /// <summary>A tenant's reason for calling a placement off (Chunk 67a): a catalog that is retired, never deleted. Write only through IAssignmentCancellationReasonService.</summary>
    public virtual DbSet<AssignmentCancellationReason> AssignmentCancellationReason { get; protected set; } = null!;

    /// <summary>How a placement went as the facility saw it, and any Do Not Return (Chunk 67b): one row per assignment and source. Staff-only. Write only through IAssignmentEvaluationService.</summary>
    public virtual DbSet<AssignmentEvaluation> AssignmentEvaluation { get; protected set; } = null!;

    /// <summary>One recorded extension of an assignment's end date (Chunk 54a). Write only through IAssignmentService.</summary>
    public virtual DbSet<AssignmentExtension> AssignmentExtension { get; protected set; } = null!;

    /// <summary>What came of asking an ending assignment's clinician what is next: not interested, extending, placed elsewhere (Chunk 54c). Append-only. Write only through IAssignmentRedeploymentService.</summary>
    public virtual DbSet<AssignmentRedeployOutcome> AssignmentRedeployOutcome { get; protected set; } = null!;

    public virtual DbSet<Migration> __DataMigration { get; protected set; } = null!;

    /// <summary>Postgres schema (and matching role) name for a tenant. Schema identifiers can't
    /// start with a digit, hence the "t_" prefix - see DataStorage.MigrationBase's
    /// InstallerWorker, which creates both the schema and a same-named role scoped to it.</summary>
    public static string SchemaNameFor(Guid tenantId) => $"t_{tenantId:N}";

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseLazyLoadingProxies(false);
        optionsBuilder.UseSnakeCaseNamingConvention();
        base.OnConfiguring(optionsBuilder);
    }

    protected override void OnModelCreatingFieldDateDefault(ModelPropertyEventArgs e)
        => e.Property.HasDefaultValueSql("CURRENT_TIMESTAMP");

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<string>().UseCollation(DatabaseConstantValues.CollationName);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasCollation(DatabaseConstantValues.CollationName, locale: DatabaseConstantValues.CollationLocale, provider: "icu", deterministic: false);
        modelBuilder.UseCollation(DatabaseConstantValues.CollationName);

        modelBuilder.ApplyIgnoreConfigurations([System.Reflection.Assembly.GetExecutingAssembly()]);

        // Entity.FilterNode/Entity.TransitionRuleConfig/Entity.TransitionEffectConfig (this
        // project's own Entity/ folder, CONVENTIONS.md A11) are each [ModelIgnore]-attributed, so
        // ApplyIgnoreConfigurations above already excludes them from entity discovery — no manual
        // modelBuilder.Ignore<T>() needed. That used to be required for their old Infrastructure
        // counterparts (a different assembly than the one ApplyIgnoreConfigurations scans); moving
        // them into this project's own source, per A11, removed the need for it too.

        modelBuilder.ApplyConfigurationsFromAssembly(System.Reflection.Assembly.GetExecutingAssembly());
        base.OnModelCreating(modelBuilder);
    }
}

public static class TenantDataContextOptionsExtensions
{
    public const string MigrationsAssembly = "Nullref.HireHub.DataStorage.TenantDataContext.Migrations";

    public static DbContextOptionsBuilder<T> UseHireHubTenantNpgsql<T>(
        this DbContextOptionsBuilder<T> builder, string connectionString)
        where T : DbContext
        => (DbContextOptionsBuilder<T>)((DbContextOptionsBuilder)builder)
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(MigrationsAssembly))
            .UseSnakeCaseNamingConvention();
}
