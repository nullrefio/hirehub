namespace Nullref.HireHub.MockData.Catalog;

/// <summary>
/// The demo tenants. Two on purpose: a busy product company that exercises every feature, and a
/// small clinic network so a demo can show that one tenant never sees the other's data. Company
/// names, people and domains are invented; every domain uses the reserved ".example" TLD.
/// </summary>
public static class DemoTenants
{
    /// <summary>Tenant names an earlier version of the TestHarness created. Purge removes them too,
    /// so an old dev database converges on the current demo set.</summary>
    public static readonly IReadOnlyList<string> LegacyTenantNames = ["TestTenant"];

    public static IReadOnlyList<DemoTenantProfile> All => [Brightwater, CedarGrove];

    // NOTE (2026-09-29): the engineering-family requisitions (Senior Backend Engineer, Frontend Engineer,
    // Engineering Manager Data Platform, Machine Learning Engineer) use the "Engineering pipeline"
    // (Applied > Recruiter screen > Technical assessment > Onsite loop > Offer), so the board shows
    // both pipelines with data. Data Analyst and every other family stay on the default pipeline.

    private static readonly (string, string[])[] EngineeringScorecard =
    [
        ("Technical ability", ["System design", "Code quality", "Problem solving", "Debugging"]),
        ("Collaboration", ["Communication", "Code review etiquette", "Mentoring"]),
        ("Ownership", ["Delivery track record", "Operational maturity"]),
    ];

    private static readonly (string, string[])[] DesignScorecard =
    [
        ("Craft", ["Visual design", "Interaction design", "Prototyping"]),
        ("Process", ["User research", "Design critique", "Working with engineering"]),
        ("Impact", ["Portfolio outcomes", "Product thinking"]),
    ];

    private static readonly (string, string[])[] GoToMarketScorecard =
    [
        ("Commercial skills", ["Discovery", "Objection handling", "Pipeline management", "Negotiation"]),
        ("Customer focus", ["Empathy", "Account planning", "Written communication"]),
        ("Drive", ["Coachability", "Resilience"]),
    ];

    private static readonly (string, string[])[] GeneralScorecard =
    [
        ("Role skills", ["Domain knowledge", "Attention to detail", "Tools proficiency"]),
        ("Working style", ["Communication", "Prioritisation", "Team fit"]),
    ];

    private static readonly (string, string[])[] ClinicalScorecard =
    [
        ("Clinical practice", ["Clinical judgement", "Patient safety", "Documentation"]),
        ("Patient care", ["Bedside manner", "Communication with families", "Teamwork"]),
    ];

    public static readonly DemoTenantProfile Brightwater = new()
    {
        TenantName = "Brightwater Analytics",
        CompanyName = "Brightwater Analytics",
        EmailDomain = "brightwater.example",
        Website = "https://www.brightwater.example",
        Address = "410 Harbor Street, Suite 900, Seattle, WA 98101",
        Headline = "Help 4,000 teams turn their data into decisions",
        CareerSiteDescription = "Brightwater builds the analytics platform operations teams actually enjoy using. "
            + "We are 180 people across Seattle, Austin and remote, and we are hiring across engineering, design and go-to-market.",
        PrimaryColorHex = "#0F6CBD",
        TenantAgeDays = 160,
        HasEngineeringPipeline = true,
        TalentPoolCandidates = 18,
        AreaCodes = ["206", "425", "512", "737", "415", "646", "312", "303"],
        // Chunk 68a: a small spread for the tech tenant (it has no facilities, so these only fill the candidate home block).
        HomeLocations =
        [
            new("Seattle", "WA", "98101", 5), new("Bellevue", "WA", "98004", 3), new("Austin", "TX", "78701", 4), new("San Francisco", "CA", "94110", 3), new("New York", "NY", "10001", 3),
            new("Chicago", "IL", "60601", 2), new("Denver", "CO", "80202", 2), new("Portland", "OR", "97201", 2),
        ],
        // Fake webhooks: rule-compliant (ChatWebhookUrlRules) but the ids are obviously not real, and every channel is created
        // switched off so nothing can ever be posted to the real hooks.slack.com / logic.azure.com. Suffixes are unique so the
        // "last six characters" hint the UI shows tells the channels apart.
        ChatChannels =
        [
            new("#recruiting", ChatProviderConstants.Slack, "https://hooks.slack.com/services/T0DEMOBW0/B0DEMOREC/notarealwebhook-fake01",
                [ChatEventKindConstants.NewApplication, ChatEventKindConstants.FeedbackOverdue, ChatEventKindConstants.OfferAwaitingApproval]),
            new("#hiring-managers", ChatProviderConstants.Slack, "https://hooks.slack.com/services/T0DEMOBW0/B0DEMOHMG/notarealwebhook-fake02",
                [ChatEventKindConstants.FeedbackOverdue, ChatEventKindConstants.CandidateHired]),
            new("#offers", ChatProviderConstants.Slack, "https://hooks.slack.com/services/T0DEMOBW0/B0DEMOOFR/notarealwebhook-fake03",
                [ChatEventKindConstants.OfferAwaitingApproval, ChatEventKindConstants.OfferAccepted, ChatEventKindConstants.OfferDeclined]),
            new("#new-applications-eng", ChatProviderConstants.Slack, "https://hooks.slack.com/services/T0DEMOBW0/B0DEMOENG/notarealwebhook-fake04",
                [ChatEventKindConstants.NewApplication], IncludeCandidateNames: false),
            new("People Team (Teams)", ChatProviderConstants.Teams,
                "https://demo-00.westus.logic.azure.com:443/workflows/00000000000000000000000000000001/triggers/manual/paths/invoke?api-version=2016-06-01&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0&sig=NOT-A-REAL-SIGNATURE-fake05",
                [ChatEventKindConstants.OfferAccepted, ChatEventKindConstants.CandidateHired]),
        ],
        Users =
        [
            new("alex", "Alex", "Morgan", "Head of People", DemoUserRole.Admin),
            new("riley", "Riley", "Chen", "Senior Recruiter", DemoUserRole.Recruiter),
            new("sam", "Sam", "Okafor", "Technical Recruiter", DemoUserRole.Recruiter),
            new("dana", "Dana", "Whitfield", "Recruiting Coordinator", DemoUserRole.Recruiter),
            new("jamie", "Jamie", "Ortiz", "Recruiter (former)", DemoUserRole.Recruiter, IsActive: false),
            new("jordan", "Jordan", "Patel", "VP of Engineering", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
            new("priya", "Priya", "Raman", "Engineering Manager, Platform", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
            new("marcus", "Marcus", "Lee", "Staff Software Engineer", DemoUserRole.Manager, IsInterviewer: true),
            new("wei", "Wei", "Zhang", "Senior Data Scientist", DemoUserRole.Manager, IsInterviewer: true),
            new("elena", "Elena", "Garcia", "Head of Design", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
            new("tom", "Tom", "Becker", "VP of Sales", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
            new("nina", "Nina", "Kowalski", "Director of Customer Success", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
            new("omar", "Omar", "Haddad", "Product Director", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
            new("grace", "Grace", "Liu", "Finance Director", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
        ],
        Jobs =
        [
            new()
            {
                Title = "Senior Backend Engineer", Family = JobFamily.Engineering, Location = "Seattle, WA (Hybrid)",
                CompensationMin = 165000, CompensationMax = 205000, Lifecycle = DemoJobLifecycle.OpenPosted, UseEngineeringPipeline = true,
                RecruiterKey = "riley", HiringManagerKey = "priya", InterviewerKeys = ["marcus", "jordan", "wei"], CoordinatorKey = "dana",
                CreatedDaysAgo = 96, Openings = 2, Applicants = 26,
                Summary = "Own the services that ingest and model billions of events a day for our customers' dashboards.",
                Responsibilities = ["Design and ship reliable, well-tested services in C# and Go", "Lead technical design reviews for the ingestion platform", "Improve on-call health and observability"],
                Requirements = ["6+ years building production backend systems", "Deep experience with PostgreSQL or another relational database", "Comfortable owning services end to end, including on-call"],
                Skills = ["C#", ".NET", "PostgreSQL", "Go", "Distributed systems", "Kafka", "AWS"],
                Scorecard = EngineeringScorecard,
            },
            new()
            {
                Title = "Frontend Engineer (Angular)", Family = JobFamily.Engineering, Location = "Remote (US)",
                CompensationMin = 135000, CompensationMax = 170000, Lifecycle = DemoJobLifecycle.OpenPosted, UseEngineeringPipeline = true,
                RecruiterKey = "sam", PreviousRecruiterKey = "jamie", HiringManagerKey = "priya", InterviewerKeys = ["marcus", "elena"], CoordinatorKey = "dana",
                CreatedDaysAgo = 82, Openings = 1, Applicants = 22,
                Summary = "Build the dashboard editor thousands of analysts live in every day.",
                Responsibilities = ["Ship features across our Angular front end", "Partner with design on interaction details", "Raise the bar on accessibility and performance"],
                Requirements = ["4+ years of professional front-end development", "Strong TypeScript and Angular (or React with willingness to learn Angular)", "An eye for detail and usability"],
                Skills = ["TypeScript", "Angular", "RxJS", "CSS", "Accessibility", "Playwright"],
                Scorecard = EngineeringScorecard,
            },
            new()
            {
                Title = "Data Analyst", Family = JobFamily.Data, Location = "Austin, TX",
                CompensationMin = 88000, CompensationMax = 112000, Lifecycle = DemoJobLifecycle.OpenPosted,
                RecruiterKey = "sam", HiringManagerKey = "omar", InterviewerKeys = ["wei", "grace"],
                CreatedDaysAgo = 54, Openings = 1, Applicants = 18,
                Summary = "Turn product usage data into the insights that shape our roadmap.",
                Responsibilities = ["Build and maintain core product metrics", "Run analyses that answer the product team's biggest questions", "Present findings to leadership"],
                Requirements = ["2+ years in an analytics role", "Fluent SQL; Python or R a plus", "Clear written and visual communication"],
                Skills = ["SQL", "Python", "dbt", "Looker", "Statistics"],
                Scorecard = GeneralScorecard,
            },
            new()
            {
                Title = "Senior Product Designer", Family = JobFamily.Design, Location = "Seattle, WA (Hybrid)",
                CompensationMin = 140000, CompensationMax = 175000, Lifecycle = DemoJobLifecycle.OpenPosted,
                RecruiterKey = "riley", HiringManagerKey = "elena", InterviewerKeys = ["omar", "priya"],
                CreatedDaysAgo = 71, Openings = 1, Applicants = 17,
                Summary = "Lead design for our collaboration features, from research to polished UI.",
                Responsibilities = ["Own the end-to-end design of major features", "Run lightweight research with customers", "Contribute to our design system"],
                Requirements = ["5+ years of product design experience", "A portfolio showing shipped, complex product work", "Experience with B2B or data-heavy products"],
                Skills = ["Figma", "Prototyping", "User research", "Design systems", "Data visualisation"],
                Scorecard = DesignScorecard,
            },
            new()
            {
                Title = "Account Executive, Mid-Market", Family = JobFamily.Sales, Location = "Austin, TX",
                CompensationMin = 90000, CompensationMax = 110000, Lifecycle = DemoJobLifecycle.OpenPosted,
                RecruiterKey = "riley", HiringManagerKey = "tom", InterviewerKeys = ["nina", "omar"],
                CreatedDaysAgo = 64, Openings = 3, Applicants = 24,
                Summary = "Run full-cycle sales for mid-market customers adopting Brightwater across their operations teams.",
                Responsibilities = ["Own a quota and a book of mid-market prospects", "Run discovery, demos and negotiations", "Partner with Customer Success on expansion"],
                Requirements = ["3+ years of closing experience in SaaS", "Consistent quota attainment", "Comfort with technical buyers"],
                Skills = ["SaaS sales", "Salesforce", "MEDDICC", "Negotiation", "Forecasting"],
                Scorecard = GoToMarketScorecard,
            },
            new()
            {
                Title = "Customer Success Manager", Family = JobFamily.CustomerSuccess, Location = "Remote (US)",
                CompensationMin = 85000, CompensationMax = 105000, Lifecycle = DemoJobLifecycle.OpenPosted,
                RecruiterKey = "sam", HiringManagerKey = "nina", InterviewerKeys = ["tom", "omar"],
                CreatedDaysAgo = 40, Openings = 1, Applicants = 15,
                Summary = "Be the trusted partner for a portfolio of our fastest-growing customers.",
                Responsibilities = ["Onboard and grow a portfolio of 30-40 accounts", "Run quarterly business reviews", "Turn customer feedback into product input"],
                Requirements = ["2+ years in customer success or account management", "Excellent written communication", "Experience with analytics or BI tools a plus"],
                Skills = ["Customer success", "Gainsight", "Onboarding", "Renewals", "SQL"],
                Scorecard = GoToMarketScorecard,
            },
            new()
            {
                Title = "Engineering Manager, Data Platform", Family = JobFamily.Engineering, Location = "Seattle, WA (Hybrid)",
                CompensationMin = 195000, CompensationMax = 235000, Lifecycle = DemoJobLifecycle.OpenUnposted, IsConfidential = true, UseEngineeringPipeline = true,
                RecruiterKey = "riley", HiringManagerKey = "jordan", InterviewerKeys = ["priya", "marcus"], CoordinatorKey = "dana",
                CreatedDaysAgo = 45, Openings = 1, Applicants = 8,
                Summary = "Confidential search: lead the team that owns our storage and query engine.",
                Responsibilities = ["Lead and grow a team of 7 engineers", "Own the data platform roadmap", "Partner with product on reliability and cost"],
                Requirements = ["3+ years managing engineering teams", "Background in data infrastructure", "Track record of hiring and developing engineers"],
                Skills = ["Engineering management", "Data infrastructure", "PostgreSQL", "Hiring"],
                Scorecard = EngineeringScorecard,
            },
            new()
            {
                Title = "Financial Controller", Family = JobFamily.Finance, Location = "Seattle, WA",
                CompensationMin = 150000, CompensationMax = 180000, Lifecycle = DemoJobLifecycle.OpenUnposted, IsConfidential = true,
                RecruiterKey = "riley", HiringManagerKey = "grace", InterviewerKeys = ["omar"],
                CreatedDaysAgo = 33, Openings = 1, Applicants = 6,
                Summary = "Confidential search: own accounting operations and the monthly close.",
                Responsibilities = ["Run a 5-day monthly close", "Own revenue recognition and audit readiness", "Build out the accounting team"],
                Requirements = ["CPA", "7+ years of progressive accounting experience, SaaS preferred", "Experience leading audits"],
                Skills = ["CPA", "ASC 606", "NetSuite", "Audit"],
                Scorecard = GeneralScorecard,
            },
            new()
            {
                Title = "Marketing Coordinator", Family = JobFamily.Marketing, Location = "Austin, TX",
                CompensationMin = 58000, CompensationMax = 70000, Lifecycle = DemoJobLifecycle.OnHold,
                RecruiterKey = "sam", HiringManagerKey = "omar", InterviewerKeys = ["nina"],
                CreatedDaysAgo = 75, Openings = 1, Applicants = 12,
                Summary = "Keep our campaigns, events and content calendar running smoothly.",
                Responsibilities = ["Coordinate campaigns and webinars", "Manage the content calendar", "Report on campaign performance"],
                Requirements = ["1-3 years in a marketing role", "Organised and detail-oriented", "Comfortable with HubSpot or similar"],
                Skills = ["HubSpot", "Content marketing", "Events", "Copywriting"],
                Scorecard = GeneralScorecard,
            },
            new()
            {
                Title = "Sales Development Representative", Family = JobFamily.Sales, Location = "Austin, TX",
                CompensationMin = 55000, CompensationMax = 65000, Lifecycle = DemoJobLifecycle.Filled,
                RecruiterKey = "riley", HiringManagerKey = "tom", InterviewerKeys = ["nina"],
                CreatedDaysAgo = 128, Openings = 2, Applicants = 20,
                Summary = "Start your sales career booking meetings for our Account Executive team.",
                Responsibilities = ["Prospect into mid-market accounts", "Qualify inbound leads", "Book meetings for Account Executives"],
                Requirements = ["Strong written and verbal communication", "Resilience and curiosity", "Some customer-facing experience"],
                Skills = ["Prospecting", "Cold calling", "Outreach", "Salesforce"],
                Scorecard = GoToMarketScorecard,
            },
            new()
            {
                Title = "Support Engineer", Family = JobFamily.CustomerSuccess, Location = "Austin, TX",
                CompensationMin = 80000, CompensationMax = 98000, Lifecycle = DemoJobLifecycle.Filled,
                RecruiterKey = "sam", HiringManagerKey = "nina", InterviewerKeys = ["marcus", "tom"],
                CreatedDaysAgo = 118, ClosedDaysAgo = 45, Openings = 2, Applicants = 16,
                Summary = "Solve our customers' trickiest technical problems and feed what you learn back to engineering.",
                Responsibilities = ["Own escalated technical support cases", "Write and maintain help-centre content", "Partner with engineering on bug triage"],
                Requirements = ["2+ years in technical support for a SaaS product", "Comfortable with SQL and reading logs", "Calm, clear communicator"],
                Skills = ["Technical support", "SQL", "Zendesk", "APIs", "Troubleshooting"],
                Scorecard = GoToMarketScorecard,
            },
            new()
            {
                Title = "Product Manager, Integrations", Family = JobFamily.Product, Location = "Seattle, WA (Hybrid)",
                CompensationMin = 150000, CompensationMax = 180000, Lifecycle = DemoJobLifecycle.Filled,
                RecruiterKey = "sam", HiringManagerKey = "omar", InterviewerKeys = ["elena", "priya"],
                CreatedDaysAgo = 100, ClosedDaysAgo = 30, Openings = 1, Applicants = 14,
                Summary = "Own the integrations that connect Brightwater to the rest of our customers' stack.",
                Responsibilities = ["Own the integrations roadmap", "Work with partners on joint launches", "Define and track integration adoption"],
                Requirements = ["4+ years of B2B product management", "Experience with APIs and technical partners", "Strong written communication"],
                Skills = ["Product management", "APIs", "Roadmapping", "Partnerships"],
                Scorecard = GeneralScorecard,
            },
            new()
            {
                Title = "Office Manager", Family = JobFamily.Operations, Location = "Seattle, WA",
                CompensationMin = 62000, CompensationMax = 74000, Lifecycle = DemoJobLifecycle.Cancelled,
                RecruiterKey = "riley", HiringManagerKey = "grace", InterviewerKeys = ["omar"],
                CreatedDaysAgo = 110, Openings = 1, Applicants = 10,
                Summary = "Keep our Seattle office running (cancelled when we moved to a flexible-space lease).",
                Responsibilities = ["Run day-to-day office operations", "Coordinate vendors and facilities", "Support onsite events"],
                Requirements = ["2+ years of office or facilities management", "Highly organised", "Friendly and service-minded"],
                Skills = ["Facilities", "Vendor management", "Event planning"],
                Scorecard = GeneralScorecard,
            },
            new()
            {
                Title = "Machine Learning Engineer", Family = JobFamily.Data, Location = "Remote (US)",
                CompensationMin = 170000, CompensationMax = 210000, Lifecycle = DemoJobLifecycle.AwaitingApproval, UseEngineeringPipeline = true,
                RecruiterKey = "sam", HiringManagerKey = "jordan", InterviewerKeys = ["wei", "marcus"], CoordinatorKey = "dana",
                CreatedDaysAgo = 4, Openings = 1, Applicants = 0,
                Summary = "Build the forecasting models behind our new anomaly-detection product.",
                Responsibilities = ["Design, train and ship forecasting models", "Build the evaluation and monitoring pipeline", "Work with product on model-driven features"],
                Requirements = ["3+ years shipping ML to production", "Strong Python", "Time-series experience a plus"],
                Skills = ["Python", "PyTorch", "Time series", "MLOps"],
                Scorecard = EngineeringScorecard,
            },
        ],
    };

    /// <summary>What each job-board role key grants in Cedar Grove's HireHub. Only roles WITHOUT administrative permissions are allowed
    /// (IntegrationUserRoleRules): Hiring Manager, Recruiter, Manager and Interviewer qualify; Admin and Offer Management (it manages
    /// outcome reasons) do not.</summary>
    private static readonly IReadOnlyList<DemoIntegrationRoleMapping> BoardRoleMapping =
    [
        new("owner", "Hiring Manager"),
        new("editor", "Recruiter"),
        new("recruiter", "Recruiter"),
        new("viewer", "Manager"),
        new("interviewer", "Interviewer"),
    ];

    public static readonly DemoTenantProfile CedarGrove = new()
    {
        TenantName = "Cedar Grove Health",
        IsHealthcare = true,
        CompanyName = "Cedar Grove Health",
        EmailDomain = "cedargrove.example",
        Website = "https://careers.cedargrove.example",
        Address = "2200 Riverside Drive, Portland, OR 97201",
        Headline = "Community care, close to home",
        CareerSiteDescription = "Cedar Grove Health runs six community clinics and a rehabilitation centre across the Portland metro area.",
        PrimaryColorHex = "#2E7D32",
        TenantAgeDays = 120,
        TalentPoolCandidates = 5,
        AreaCodes = ["503", "971", "360"],
        // Fake webhooks, switched off: see the note on Brightwater's ChatChannels.
        ChatChannels =
        [
            new("Talent Acquisition", ChatProviderConstants.Teams,
                "https://demo-01.westus.logic.azure.com:443/workflows/00000000000000000000000000000011/triggers/manual/paths/invoke?api-version=2016-06-01&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0&sig=NOT-A-REAL-SIGNATURE-fake11",
                [ChatEventKindConstants.NewApplication, ChatEventKindConstants.FeedbackOverdue, ChatEventKindConstants.OfferAwaitingApproval]),
            new("Nursing Leadership", ChatProviderConstants.Teams,
                "https://demo-02.westus.logic.azure.com:443/workflows/00000000000000000000000000000012/triggers/manual/paths/invoke?api-version=2016-06-01&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0&sig=NOT-A-REAL-SIGNATURE-fake12",
                [ChatEventKindConstants.FeedbackOverdue, ChatEventKindConstants.CandidateHired]),
            new("Offers and Onboarding", ChatProviderConstants.Teams,
                "https://cedargrovedemo.webhook.office.com/webhookb2/00000000-0000-0000-0000-000000000013@00000000-0000-0000-0000-000000000000/IncomingWebhook/00000000000000000000000000000013/00000000-0000-0000-0000-fake00000013",
                [ChatEventKindConstants.OfferAwaitingApproval, ChatEventKindConstants.OfferAccepted, ChatEventKindConstants.OfferDeclined]),
            new("#clinic-ops-hiring", ChatProviderConstants.Slack, "https://hooks.slack.com/services/T0DEMOCGH/B0DEMOCLN/notarealwebhook-fake14",
                [ChatEventKindConstants.NewApplication, ChatEventKindConstants.CandidateHired], IncludeCandidateNames: false),
            new("#travel-and-locum-hiring", ChatProviderConstants.Slack, "https://hooks.slack.com/services/T0DEMOCGH/B0DEMOTRV/notarealwebhook-fake15",
                [ChatEventKindConstants.NewApplication, ChatEventKindConstants.OfferAccepted, ChatEventKindConstants.OfferDeclined]),
        ],
        // The four job boards (northwindtherapy.example etc.) push their own jobs into HireHub through the Integration API.
        IntegrationClients =
        [
            new("northwindtherapy", "Northwind Therapy (northwindtherapy.example)", "Northwind Therapy", "northwindtherapy.example",
                "Therapy job board (physical, occupational and speech therapy). Pushes its jobs and pulls applications.", "luis",
                CanManageUsers: true, DefaultUserRole: "Interviewer", RoleMapping: BoardRoleMapping),
            new("harborsidenursing", "Harborside Nursing (harborsidenursing.example)", "Harborside Nursing", "harborsidenursing.example",
                "Nursing job board (travel and permanent RN roles). Pushes its jobs and pulls applications.", "luis",
                CanManageUsers: true, DefaultUserRole: "Interviewer", RoleMapping: BoardRoleMapping),
            new("summitphysicians", "Summit Physicians (summitphysicians.example)", "Summit Physicians", "summitphysicians.example",
                "Allied-health and physician-extender job board. No jobs seeded for it yet; it can read the public postings.", "luis", CanReadPostings: true,
                CanManageUsers: true, DefaultUserRole: "Interviewer", RoleMapping: BoardRoleMapping),
            new("locumbridge", "Locum Tenens (locumbridge.example)", "Locum Tenens", "locumbridge.example",
                "Locum tenens physician job board. Pushes its jobs and pulls applications.", "luis",
                CanManageUsers: true, LinkExistingUsers: true, DefaultUserRole: "Interviewer", RoleMapping: BoardRoleMapping),
        ],
        // The boards' own staff (invented, reserved .example addresses). None is e-mailed (SendUserInvites is off) and none has a password
        // except the northwindtherapy owner (SetKnownPassword), see DemoIntegrationUser. Phone numbers are in the fictional 555-01xx range.
        IntegrationUsers =
        [
            new("northwindtherapy", "jt-u-100", "Priya", "Raman", "priya.raman@northwindtherapy.example", "Owner and Publisher", "+1 503 555 0141", ["owner"], SetKnownPassword: true),
            new("northwindtherapy", "jt-u-101", "Marcus", "Hale", "marcus.hale@northwindtherapy.example", "Senior Recruiter", "+1 503 555 0142", ["editor", "recruiter"]),
            new("northwindtherapy", "jt-u-102", "Dana", "Whitfield", "dana.whitfield@northwindtherapy.example", "Content Editor", "+1 503 555 0143", ["editor"]),
            new("northwindtherapy", "jt-u-103", "Theo", "Lindqvist", "theo.lindqvist@northwindtherapy.example", "Account Coordinator", "+1 503 555 0144", ["viewer"]),
            new("northwindtherapy", "jt-u-104", "Noor", "Haddad", "noor.haddad@northwindtherapy.example", "Recruiter (left the board)", "+1 503 555 0145", ["recruiter"], Deactivate: true),

            new("harborsidenursing", "jn-u-100", "Elena", "Marsh", "elena.marsh@harborsidenursing.example", "Owner", "+1 971 555 0151", ["owner"]),
            new("harborsidenursing", "jn-u-101", "Kofi", "Mensah", "kofi.mensah@harborsidenursing.example", "Nurse Recruiter", "+1 971 555 0152", ["recruiter"]),
            new("harborsidenursing", "jn-u-102", "Alma", "Reyes", "alma.reyes@harborsidenursing.example", "Content Editor", "+1 971 555 0153", ["editor", "viewer"]),
            // No role keys sent: gets the client's default role (Interviewer).
            new("harborsidenursing", "jn-u-103", "Jonas", "Bright", "jonas.bright@harborsidenursing.example", "Intern", "+1 971 555 0154", []),
            new("harborsidenursing", "jn-u-104", "Tamsin", "Rowe", "tamsin.rowe@harborsidenursing.example", "Recruiter (on leave)", "+1 971 555 0155", ["recruiter"], Deactivate: true),

            new("summitphysicians", "jc-u-100", "Victor", "Anselm", "victor.anselm@summitphysicians.example", "Owner", "+1 360 555 0161", ["owner"]),
            new("summitphysicians", "jc-u-101", "Imani", "Okoye", "imani.okoye@summitphysicians.example", "Editor", "+1 360 555 0162", ["editor"]),
            new("summitphysicians", "jc-u-102", "Sasha", "Petrov", "sasha.petrov@summitphysicians.example", "Recruiter", "+1 360 555 0163", ["recruiter"]),

            new("locumbridge", "lt-u-100", "Gideon", "Strand", "gideon.strand@locumbridge.example", "Owner", "+1 503 555 0171", ["owner"]),
            new("locumbridge", "lt-u-101", "Leila", "Farouk", "leila.farouk@locumbridge.example", "Locum Recruiter", "+1 503 555 0172", ["recruiter"]),
            // Rosa Alvarez is a Cedar Grove charge nurse who already has a HireHub login: this client has LinkExistingUsers, so her account is
            // linked (e-mail taken from the staff profile). "viewer" maps to Manager, which she already holds, so the link adds no permission.
            new("locumbridge", "lt-u-102", "Rosa", "Alvarez", null, "Charge Nurse, clinic liaison", "+1 503 555 0173", ["viewer"], LinksStaffKey: "rosa"),
            new("locumbridge", "lt-u-103", "Mireille", "Caron", "mireille.caron@locumbridge.example", "Credentialing Specialist", "+1 503 555 0174", ["editor", "interviewer"]),
        ],
        // People on the three client-owned jobs. The recruiter becomes the job's recruiter in HireHub (Luis stays on it as a recruiter actor);
        // the others join the hiring team next to HireHub's own hiring manager and interviewer.
        IntegrationJobPeople =
        [
            new("8f6c2b1e-4d3a-4b7f-9a52-1c0e7d5a3b91", "lt-u-101",
                [new("lt-u-100", JobRoleConstants.Approver), new("lt-u-102", JobRoleConstants.Interviewer), new("lt-u-103", JobRoleConstants.Coordinator)]),
            new("c41e9d70-2a86-4f3b-b8d5-6e7a09f2c418", "jt-u-101",
                [new("jt-u-100", JobRoleConstants.Approver), new("jt-u-102", JobRoleConstants.Observer)]),
            new("e07a35c2-91bd-4c68-a1f4-3d5b8e2f7a06", "jn-u-101",
                [new("jn-u-100", JobRoleConstants.Approver), new("jn-u-102", JobRoleConstants.Coordinator)]),
        ],
        Users =
        [
            new("helen", "Helen", "Brooks", "HR Director", DemoUserRole.Admin),
            new("luis", "Luis", "Ferreira", "Talent Acquisition Partner", DemoUserRole.Recruiter),
            // Chunk 55b: two more recruiters so the Team tab has a leaderboard to show. Jobs are split between the three below; Devon holds only the on-hold
            // Physical Therapist search, so his few submittals show as N only (small-N withheld).
            new("mara", "Mara", "Ellison", "Senior Recruiter", DemoUserRole.Recruiter),
            new("devon", "Devon", "Pike", "Recruiter", DemoUserRole.Recruiter),
            new("anita", "Anita", "Desai", "Chief Nursing Officer", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
            new("ben", "Ben", "Carter", "Clinic Operations Manager", DemoUserRole.Manager, IsHiringManager: true, IsInterviewer: true),
            new("rosa", "Rosa", "Alvarez", "Charge Nurse", DemoUserRole.Manager, IsInterviewer: true),
        ],
        // Chunk 57a: three clients, as an agency would hold them. The health system owns three facilities, the managed service provider two, and the rehabilitation centre
        // stands alone. Every job below names one of these facilities, so every demo job and assignment points at a facility record.
        Clients =
        [
            new("Cedar Grove Health", ClientKindConstants.HealthSystem, "https://cedargrovehealth.example", "503-555-0100",
                "Our largest account. Orders go through each unit's nurse manager; credentialing runs through the system's medical staff office.",
                [
                    new("Cedar Grove Riverside Medical Center", "1200 SW River Parkway", "Portland", "OR", "97201", "503-555-0110"),
                    new("Cedar Grove Gresham Medical Center", "450 NE Burnside Road", "Gresham", "OR", "97030", "503-555-0120"),
                    new("Cedar Grove Beaverton Family Clinic", "8800 SW Canyon Road", "Beaverton", "OR", "97005", "503-555-0130"),
                ],
                [
                    new("Daniel", "Reyes", "Director of Nursing", ClientContactRoleConstants.HiringManager, "daniel.reyes@cedargrovehealth.example", "503-555-0101", IsPrimary: true,
                        Notes: "Signs off every travel order. Prefers a call before 10am."),
                    new("Maya", "Okafor", "ICU Nurse Manager", ClientContactRoleConstants.NurseManager, "maya.okafor@cedargrovehealth.example", "503-555-0111",
                        FacilityName: "Cedar Grove Riverside Medical Center", IsPrimary: true),
                    new("Priscilla", "Hartman", "Medical Staff Office", ClientContactRoleConstants.Credentialing, "credentialing@cedargrovehealth.example", "503-555-0105"),
                    new("Tom", "Whitfield", "Clinic Manager", ClientContactRoleConstants.NurseManager, "tom.whitfield@cedargrovehealth.example", "503-555-0131",
                        FacilityName: "Cedar Grove Beaverton Family Clinic", IsPrimary: true),
                ]),
            new("Columbia Gorge Health Partners", ClientKindConstants.Msp, "https://columbiagorgehp.example", "541-555-0200",
                "A managed service provider that orders locum and travel staff for two independent clinics. Submittals go to the coordinator, never to the clinic directly.",
                [
                    new("Cedar Grove Hood River Clinic", "300 Oak Street", "Hood River", "OR", "97031", "541-555-0210"),
                    new("Cedar Grove Vancouver Clinic", "2100 Main Street", "Vancouver", "WA", "98660", "360-555-0220"),
                ],
                [
                    new("Lena", "Marsh", "Vendor Coordinator", ClientContactRoleConstants.MspCoordinator, "lena.marsh@columbiagorgehp.example", "541-555-0201", IsPrimary: true),
                    new("Omar", "Haddad", "Accounts Payable", ClientContactRoleConstants.Billing, "ap@columbiagorgehp.example", "541-555-0202"),
                    new("Sofia", "Bianchi", "Nurse Manager", ClientContactRoleConstants.NurseManager, "sofia.bianchi@columbiagorgehp.example", "360-555-0221",
                        FacilityName: "Cedar Grove Vancouver Clinic", IsPrimary: true),
                ]),
            new("Cedar Grove Rehabilitation Centre", ClientKindConstants.Clinic, null, "503-555-0300",
                "A standalone outpatient rehabilitation clinic. One facility, two decision makers.",
                [
                    new("Cedar Grove Rehabilitation Centre", "77 NW Hawthorne Avenue", "Portland", "OR", "97209", "503-555-0300"),
                ],
                [
                    new("Grace", "Lindholm", "Medical Director", ClientContactRoleConstants.MedicalDirector, "grace.lindholm@cedargroverehab.example", "503-555-0301", IsPrimary: true),
                    new("Ravi", "Menon", "Clinic Manager", ClientContactRoleConstants.HiringManager, "ravi.menon@cedargroverehab.example", "503-555-0302"),
                ]),
            // Chunk 68a (D12): a travel client whose facilities are all out of state, so the placement map has more than one cluster. Names are invented. "Summit Mobile Clinic Unit" has no ZIP on purpose (no point: the unmapped list).
            // Nobody is staffed here yet and no job points at these facilities, so every earlier read-back is unchanged.
            new("Summit Travel Health Network", ClientKindConstants.Msp, "https://summittravelhealth.example", "206-555-0400",
                "A national travel-nursing network that orders for five hospitals outside Oregon. Submittals go to the network coordinator.",
                [
                    new("Cascade Sound Medical Center", "900 Pine Street", "Seattle", "WA", "98104", "206-555-0410"),
                    new("Owyhee Ridge Regional Hospital", "1500 W Main Street", "Boise", "ID", "83712", "208-555-0420"),
                    new("Delta Oaks Medical Center", "2300 Stockton Boulevard", "Sacramento", "CA", "95817", "916-555-0430"),
                    new("Saguaro Flats Hospital", "700 E Roosevelt Street", "Phoenix", "AZ", "85006", "602-555-0440"),
                    new("Barton Bluff Medical Center", "1100 Lavaca Street", "Austin", "TX", "78701", "512-555-0450"),
                    new("Summit Mobile Clinic Unit", null, null, null, null, null),
                ],
                [
                    new("Nadia", "Karimi", "Network Coordinator", ClientContactRoleConstants.MspCoordinator, "nadia.karimi@summittravelhealth.example", "206-555-0401", IsPrimary: true),
                ]),
        ],
        // Chunk 68a: candidate home locations (real ZIPs; GeographyStory picks per candidate from these lists, no random numbers). Most live near the Portland/Vancouver facilities (a bit over half within 15 miles, then 60, then 150); the rest further away. The travel list below adds the other states.
        HomeLocations =
        [
            new("Portland", "OR", "97201", 6), new("Portland", "OR", "97209", 4), new("Portland", "OR", "97214", 6), new("Portland", "OR", "97232", 3), new("Portland", "OR", "97217", 3),
            new("Beaverton", "OR", "97005", 4), new("Beaverton", "OR", "97006", 3), new("Gresham", "OR", "97030", 4), new("Milwaukie", "OR", "97222", 3), new("Lake Oswego", "OR", "97035", 3),
            new("Hillsboro", "OR", "97123", 4), new("Tigard", "OR", "97223", 3), new("Vancouver", "WA", "98660", 4), new("Vancouver", "WA", "98661", 3), new("Vancouver", "WA", "98683", 3),
            new("Salem", "OR", "97301", 6), new("Molalla", "OR", "97038", 3), new("Woodland", "WA", "98674", 3), new("Longview", "WA", "98632", 3), new("Newberg", "OR", "97132", 3),
            new("Corvallis", "OR", "97330", 3), new("Eugene", "OR", "97401", 4), new("Bend", "OR", "97701", 2), new("Olympia", "WA", "98501", 1), new("Seattle", "WA", "98104", 2),
            new("Boise", "ID", "83712", 2), new("Sacramento", "CA", "95817", 2), new("Phoenix", "AZ", "85006", 1), new("Austin", "TX", "78701", 1), new("Los Angeles", "CA", "90012", 1),
        ],
        TravelHomeLocations =
        [
            new("Austin", "TX", "78701", 8), new("Houston", "TX", "77002", 6), new("Dallas", "TX", "75201", 5), new("Tampa", "FL", "33602", 7), new("Orlando", "FL", "32801", 5), new("Miami", "FL", "33101", 4),
            new("Los Angeles", "CA", "90012", 6), new("San Diego", "CA", "92101", 5), new("Sacramento", "CA", "95817", 5), new("Charlotte", "NC", "28202", 7), new("Raleigh", "NC", "27601", 5),
            new("Phoenix", "AZ", "85006", 7), new("Tucson", "AZ", "85701", 4), new("New York", "NY", "10001", 5), new("Atlanta", "GA", "30303", 5), new("Denver", "CO", "80202", 4),
            new("Boise", "ID", "83712", 3), new("Las Vegas", "NV", "89101", 4), new("Chicago", "IL", "60601", 5),
        ],
        Jobs =
        [
            new()
            {
                Title = "Registered Nurse - ICU", Family = JobFamily.Clinical, Location = "Portland, OR",
                Specialty = "Critical Care (ICU)", Facility = "Cedar Grove Riverside Medical Center", EmploymentType = "Permanent", Shift = "Nights, 12-hour shifts",
                CompensationMin = 48, CompensationMax = 62, CompensationPeriod = CompensationPeriodConstants.Hourly, Lifecycle = DemoJobLifecycle.OpenPosted,
                RecruiterKey = "luis", HiringManagerKey = "anita", InterviewerKeys = ["rosa"],
                CreatedDaysAgo = 70, Openings = 3, Applicants = 16,
                Summary = "Provide critical care in our 14-bed intensive care unit.",
                Responsibilities = ["Deliver high-acuity patient care", "Coordinate with physicians and families", "Precept newer nurses"],
                Requirements = ["Active Oregon RN licence", "2+ years ICU experience", "BLS and ACLS"],
                Skills = ["ICU", "ACLS", "Epic", "Critical care"],
                Scorecard = ClinicalScorecard,
            },
            new()
            {
                Title = "Medical Assistant", Family = JobFamily.Clinical, Location = "Beaverton, OR",
                Specialty = "Family Medicine", Facility = "Cedar Grove Beaverton Family Clinic", EmploymentType = "Permanent", Shift = "Days, Monday-Friday",
                CompensationMin = 22, CompensationMax = 27, CompensationPeriod = CompensationPeriodConstants.Hourly, Lifecycle = DemoJobLifecycle.OpenPosted,
                RecruiterKey = "luis", HiringManagerKey = "ben", InterviewerKeys = ["rosa"],
                CreatedDaysAgo = 48, Openings = 2, Applicants = 12,
                Summary = "Support providers and patients in a busy family-medicine clinic.",
                Responsibilities = ["Room patients and take vitals", "Assist with procedures", "Keep the clinic stocked and ready"],
                Requirements = ["Medical Assistant certification", "1+ year clinic experience", "Bilingual English/Spanish a plus"],
                Skills = ["Vitals", "Phlebotomy", "EHR", "Spanish"],
                Scorecard = ClinicalScorecard,
            },
            new()
            {
                Title = "Front Desk Coordinator", Family = JobFamily.PatientServices, Location = "Gresham, OR",
                Facility = "Cedar Grove Gresham Medical Center", EmploymentType = "Permanent", Shift = "Days, Monday-Friday",
                CompensationMin = 19, CompensationMax = 23, CompensationPeriod = CompensationPeriodConstants.Hourly, Lifecycle = DemoJobLifecycle.Filled,
                RecruiterKey = "mara", HiringManagerKey = "ben", InterviewerKeys = ["ben"],
                CreatedDaysAgo = 95, Openings = 1, Applicants = 9,
                Summary = "Be the first friendly face our patients meet.",
                Responsibilities = ["Check patients in and out", "Manage scheduling", "Verify insurance"],
                Requirements = ["Customer service experience", "Comfort with scheduling software"],
                Skills = ["Scheduling", "Insurance verification", "Customer service"],
                Scorecard = GeneralScorecard,
            },
            new()
            {
                Title = "Physical Therapist", Family = JobFamily.Clinical, Location = "Portland, OR",
                Specialty = "Outpatient Orthopedics", Facility = "Cedar Grove Rehabilitation Centre", EmploymentType = "Permanent",
                CompensationMin = 92000, CompensationMax = 108000, Lifecycle = DemoJobLifecycle.OnHold,
                RecruiterKey = "devon", HiringManagerKey = "anita", InterviewerKeys = ["rosa"],
                CreatedDaysAgo = 60, Openings = 1, Applicants = 6,
                Summary = "Outpatient orthopaedic and post-surgical rehabilitation.",
                Responsibilities = ["Evaluate and treat outpatients", "Design home exercise programmes", "Document in Epic"],
                Requirements = ["DPT and Oregon PT licence", "Outpatient ortho experience"],
                Skills = ["Orthopaedics", "Manual therapy", "Epic"],
                Scorecard = ClinicalScorecard,
            },
            // Jobs that look copied across from a child job board (locum tenens, therapy, nursing):
            // pay quoted per day or per week, a specialty and facility as plain strings, and the
            // board's own job id as ExternalId.
            new()
            {
                Title = "Locum Family Medicine Physician", Family = JobFamily.Clinical, Location = "Hood River, OR",
                CompensationMin = 1800, CompensationMax = 2200, CompensationPeriod = CompensationPeriodConstants.Daily, Lifecycle = DemoJobLifecycle.OpenPosted,
                ExternalId = "8f6c2b1e-4d3a-4b7f-9a52-1c0e7d5a3b91", IntegrationClientSlug = "locumbridge", Specialty = "Family Medicine", Facility = "Cedar Grove Hood River Clinic",
                EmploymentType = "Locum Tenens", StartInDays = 45, DurationWeeks = 13, Shift = "Days, Monday-Friday, no call",
                RecruiterKey = "luis", HiringManagerKey = "anita", InterviewerKeys = ["rosa"],
                CreatedDaysAgo = 34, Openings = 1, Applicants = 5,
                Summary = "Cover a full-scope family medicine panel at our Hood River clinic for one quarter.",
                Responsibilities = ["See a full-scope adult and paediatric clinic panel", "Manage chronic conditions and acute visits", "Document in Epic"],
                Requirements = ["Board certified in Family Medicine", "Active Oregon medical licence", "Locum or recent clinic experience"],
                Skills = ["Family medicine", "Chronic disease management", "Epic"],
                Scorecard = ClinicalScorecard,
            },
            new()
            {
                Title = "Travel Physical Therapist - Outpatient Orthopedics", Family = JobFamily.Clinical, Location = "Portland, OR",
                CompensationMin = 2100, CompensationMax = 2400, CompensationPeriod = CompensationPeriodConstants.Weekly, Lifecycle = DemoJobLifecycle.OpenPosted,
                ExternalId = "c41e9d70-2a86-4f3b-b8d5-6e7a09f2c418", IntegrationClientSlug = "northwindtherapy", Specialty = "Outpatient Orthopedics", Facility = "Cedar Grove Rehabilitation Centre",
                EmploymentType = "Travel Contract", StartInDays = 28, DurationWeeks = 13, Shift = "Days, 8-hour shifts, 40 hours",
                RecruiterKey = "mara", HiringManagerKey = "anita", InterviewerKeys = ["rosa"],
                CreatedDaysAgo = 26, Openings = 2, Applicants = 6,
                Summary = "A 13-week travel contract covering leave in our outpatient orthopaedic rehab team.",
                Responsibilities = ["Evaluate and treat outpatients", "Progress home exercise programmes", "Document in Epic"],
                Requirements = ["DPT and Oregon PT licence (or compact privilege)", "1+ year outpatient ortho experience"],
                Skills = ["Orthopaedics", "Manual therapy", "Epic"],
                Scorecard = ClinicalScorecard,
            },
            new()
            {
                Title = "Travel RN - Med/Surg", Family = JobFamily.Clinical, Location = "Portland, OR",
                CompensationMin = 2200, CompensationMax = 2650, CompensationPeriod = CompensationPeriodConstants.Weekly, Lifecycle = DemoJobLifecycle.OpenPosted,
                ExternalId = "e07a35c2-91bd-4c68-a1f4-3d5b8e2f7a06", IntegrationClientSlug = "harborsidenursing", Specialty = "Med/Surg", Facility = "Cedar Grove Riverside Medical Center",
                EmploymentType = "Travel Contract", StartInDays = 21, DurationWeeks = 13, Shift = "Nights, 12-hour shifts, 36 hours",
                RecruiterKey = "mara", HiringManagerKey = "anita", InterviewerKeys = ["rosa"],
                CreatedDaysAgo = 19, Openings = 3, Applicants = 7,
                Summary = "Night-shift med/surg coverage on a busy 28-bed unit for 13 weeks.",
                Responsibilities = ["Deliver bedside care to a 1:5 patient load", "Administer medications and monitor patients", "Hand off to the day team"],
                Requirements = ["Active Oregon RN licence (or compact privilege)", "1+ year med/surg experience", "BLS"],
                Skills = ["Med/Surg", "Epic", "Medication administration"],
                Scorecard = ClinicalScorecard,
            },
            // Chunk 55d: two more requisitions so the Demand tab has a spread. Cedar Grove stays under ten jobs on purpose, because several stories
            // switch to their "big tenant" shape at ten. Med/Surg now has an older Vancouver search (three of its four openings already filled) plus the
            // young Portland travel search above, so its open backlog is the one that is growing. The remote role has no state in its location and
            // lands in the Unknown state column.
            new()
            {
                Title = "Registered Nurse - Med/Surg", Family = JobFamily.Clinical, Location = "Vancouver, WA",
                Specialty = "Med/Surg", Facility = "Cedar Grove Vancouver Clinic", EmploymentType = "Permanent", Shift = "Days, 12-hour shifts",
                CompensationMin = 44, CompensationMax = 57, CompensationPeriod = CompensationPeriodConstants.Hourly, Lifecycle = DemoJobLifecycle.OpenPosted,
                RecruiterKey = "mara", HiringManagerKey = "anita", InterviewerKeys = ["rosa"],
                CreatedDaysAgo = 150, Openings = 4, Applicants = 18,
                Summary = "Bedside care on a 24-bed medical-surgical unit across the river from Portland.",
                Responsibilities = ["Deliver bedside care to a 1:5 patient load", "Administer medications and monitor patients", "Coordinate discharges with case management"],
                Requirements = ["Active Washington RN licence (or compact privilege)", "1+ year med/surg experience", "BLS"],
                Skills = ["Med/Surg", "Epic", "Medication administration"],
                Scorecard = ClinicalScorecard,
            },
            new()
            {
                Title = "Home Health Care Coordinator", Family = JobFamily.PatientServices, Location = "Remote - US",
                Specialty = "Home Health", Facility = "Cedar Grove Riverside Medical Center", EmploymentType = "Permanent", Shift = "Days, Monday-Friday",
                CompensationMin = 62000, CompensationMax = 74000, Lifecycle = DemoJobLifecycle.OpenPosted,
                RecruiterKey = "luis", HiringManagerKey = "ben", InterviewerKeys = ["ben"],
                CreatedDaysAgo = 110, Openings = 2, Applicants = 10,
                Summary = "Coordinate visits, referrals and paperwork for our home-health nurses from wherever you work best.",
                Responsibilities = ["Schedule and track patient visits", "Manage referrals and authorisations", "Keep records complete in Epic"],
                Requirements = ["2+ years care coordination or scheduling experience", "Comfort with EHR software"],
                Skills = ["Care coordination", "Scheduling", "Epic"],
                Scorecard = GeneralScorecard,
            },
        ],
    };
}
