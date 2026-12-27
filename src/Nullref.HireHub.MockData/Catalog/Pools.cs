namespace Nullref.HireHub.MockData.Catalog;

/// <summary>Invented names and text the stories draw from. Nothing here refers to a real person.</summary>
public static class Pools
{
    public static readonly string[] FirstNames =
    [
        "Aaliyah", "Aarav", "Abigail", "Adebayo", "Aiko", "Alejandro", "Amara", "Amir", "Ana", "Andrei", "Anika", "Arjun",
        "Astrid", "Ayesha", "Beatriz", "Bilal", "Caleb", "Camila", "Carmen", "Chidi", "Chloe", "Connor", "Dae-jung", "Daniel",
        "Deepa", "Diego", "Dmitri", "Ebony", "Eduardo", "Elif", "Emeka", "Emily", "Emma", "Esther", "Fatima", "Felix",
        "Fernanda", "Gabriel", "Hana", "Hannah", "Hassan", "Ibrahim", "Imani", "Ines", "Isaac", "Ivan", "Jae", "Jasmine",
        "Javier", "Jin", "Joaquin", "Jonah", "Julia", "Kai", "Kavya", "Keisha", "Kenji", "Khalid", "Kiara", "Laila",
        "Lars", "Leah", "Leila", "Lena", "Liam", "Lucas", "Lucia", "Luis", "Maya", "Mateo", "Mei", "Mia",
        "Miguel", "Mira", "Mohammed", "Naledi", "Nadia", "Naomi", "Nikhil", "Noah", "Nora", "Oliver", "Olivia", "Omari",
        "Oscar", "Paolo", "Rafael", "Rahul", "Rania", "Rebecca", "Rin", "Rohan", "Rosa", "Ruth", "Sakura", "Samuel",
        "Sanjay", "Sara", "Sebastian", "Shreya", "Siddharth", "Simone", "Sofia", "Soo-ah", "Tariq", "Tatiana", "Theo", "Tomas",
        "Uma", "Valentina", "Victor", "Wanjiru", "William", "Xavier", "Yara", "Yusuf", "Zara", "Zhen", "Zoe", "Elijah",
    ];

    public static readonly string[] LastNames =
    [
        "Abara", "Adeyemi", "Ahmed", "Alvarez", "Andersen", "Bauer", "Bennett", "Bhatt", "Boateng", "Brennan", "Castillo", "Chaudhry",
        "Cho", "Costa", "Dang", "Delgado", "Dubois", "Eriksen", "Farouk", "Fischer", "Flores", "Fujita", "Gallagher", "Ghosh",
        "Gonzalez", "Gupta", "Hansen", "Hernandez", "Hoang", "Holloway", "Ibarra", "Ivanova", "Jensen", "Jimenez", "Kamau", "Kapoor",
        "Kato", "Keller", "Khan", "Kim", "Kowalczyk", "Kumar", "Lambert", "Larsen", "Lopez", "Mahlaba", "Marchetti", "Martinez",
        "McCarthy", "Mehta", "Mendoza", "Moreau", "Mwangi", "Nakamura", "Nguyen", "Novak", "Nwosu", "O'Brien", "Okonkwo", "Olsen",
        "Ortega", "Osei", "Park", "Pereira", "Petrov", "Popescu", "Quinn", "Rahman", "Ramirez", "Reddy", "Reyes", "Rossi",
        "Saito", "Salazar", "Santos", "Schmidt", "Shah", "Silva", "Singh", "Sokolov", "Suzuki", "Tanaka", "Torres", "Tran",
        "Van der Berg", "Vargas", "Vasquez", "Wagner", "Walsh", "Watanabe", "Weber", "Williams", "Wright", "Yamamoto", "Yilmaz", "Zhou",
    ];

    /// <summary>Where staff-added candidates come from. Public career-site applications deliberately
    /// get no source - that is what AnonymousApplicationService does.</summary>
    public static readonly (string Source, double Weight)[] Sources =
    [
        ("LinkedIn", 30), ("Referral", 16), ("Indeed", 14), ("Sourced (outbound)", 12), ("Glassdoor", 6),
        ("Agency - Talentbridge", 5), ("University career fair", 4), ("Meetup / community event", 3), ("Rehire / alumni", 2),
    ];

    /// <summary>Professional titles candidates currently hold, by the job family they apply into (adjacent
    /// roles, not the exact requisition title). Drives <c>Person.CurrentTitle</c>, which the board shows as
    /// the card headline.</summary>
    public static readonly Dictionary<JobFamily, string[]> CurrentTitles = new()
    {
        [JobFamily.Engineering] = ["Software Engineer", "Backend Developer", "Platform Engineer", "Full-Stack Developer", "Site Reliability Engineer", "Frontend Developer"],
        [JobFamily.Data] = ["Data Analyst", "Analytics Engineer", "BI Developer", "Data Scientist", "Data Engineer"],
        [JobFamily.Design] = ["Product Designer", "UX Designer", "UX Researcher", "Visual Designer", "Interaction Designer"],
        [JobFamily.Product] = ["Product Manager", "Associate Product Manager", "Technical Product Manager", "Product Owner", "Business Analyst"],
        [JobFamily.Sales] = ["Account Executive", "Sales Development Rep", "Territory Manager", "Business Development Manager", "Inside Sales Representative"],
        [JobFamily.CustomerSuccess] = ["Customer Success Manager", "Support Specialist", "Account Manager", "Onboarding Specialist", "Client Services Lead"],
        [JobFamily.Marketing] = ["Marketing Coordinator", "Content Marketer", "Demand Generation Specialist", "Social Media Manager", "Brand Manager"],
        [JobFamily.Finance] = ["Financial Analyst", "Staff Accountant", "Accounts Payable Specialist", "Assistant Controller", "Revenue Accountant"],
        [JobFamily.Operations] = ["Operations Coordinator", "Office Administrator", "Facilities Coordinator", "Program Manager", "Executive Assistant"],
        [JobFamily.Clinical] = ["Registered Nurse", "Staff Nurse", "Charge Nurse", "Physical Therapist", "Nurse Practitioner"],
        [JobFamily.PatientServices] = ["Patient Access Representative", "Medical Receptionist", "Medical Assistant", "Front Desk Coordinator", "Scheduling Coordinator"],
    };

    public static readonly string[] CurrentCompanies =
    [
        "Northbeam Software", "Quartzline", "Pinecrest Labs", "Veridian Health", "Copperleaf Retail", "Atlas Freight", "Halcyon Bank",
        "Lumenfield", "Orchard Systems", "Silverlake Media", "Tidewater Energy", "Bluebird Logistics", "Summit Ridge Insurance",
        "Kestrel Robotics", "Maple & Main", "Redwood Civic", "Ironbridge Consulting", "Seabright Travel",
    ];

    /// <summary>Employers for the healthcare demo tenant's candidates. Same length as <see cref="CurrentCompanies"/> so the seeded draws do not shift.</summary>
    public static readonly string[] HealthcareCompanies =
    [
        "Riverbend Medical Center", "St. Aurelia Hospital", "Northgate Clinics", "Lakeshore Health", "Pinecrest Medical Group", "Tidewater Regional Hospital",
        "Summit Ridge Surgical", "Willow Creek Senior Care", "Redwood Community Hospital", "Cascade Home Health", "Bluebird Pediatrics", "Maple Grove Rehab",
        "Ironwood Urgent Care", "Seabright Travel Nursing", "Orchard Park Hospital", "Kestrel Staffing", "Copperleaf Care Partners", "Atlas Medical Staffing",
    ];

    public static string[] CompaniesFor(bool healthcare) => healthcare ? HealthcareCompanies : CurrentCompanies;

    public static readonly string[] GeneralTags = ["Silver medalist", "Rehire eligible", "Relocating", "Visa sponsorship needed", "Open to remote", "Diversity event", "Strong referral"];

    public static readonly string[] WorkAuthorization = ["US citizen", "Permanent resident", "H-1B (transfer)", "Requires sponsorship", "TN visa"];
    public static readonly string[] NoticePeriods = ["Immediately", "2 weeks", "3 weeks", "4 weeks", "6 weeks"];

    public static readonly string[] ScreenNotes =
    [
        "Phone screen: clear communicator, motivated by the product space. Comp expectations inside the band.",
        "Recruiter screen went well - currently at {company}, looking for more ownership. Available for interviews next week.",
        "Screened: solid background, some gaps on {skill}. Worth a hiring-manager conversation.",
        "Quick screen - strong interest, has another process at final stage, so we should move quickly.",
        "Screened by phone. Relevant experience at {company}; wants hybrid, fine with the Seattle office twice a week.",
    ];

    public static readonly string[] InterviewPositiveNotes =
    [
        "Debrief: consensus hire. Particularly strong on {skill}.",
        "Panel feedback very positive - thoughtful answers and great questions for us.",
        "Strong interview loop. One mixed signal on {skill}, but others outweighed it.",
    ];

    public static readonly string[] InterviewNegativeNotes =
    [
        "Debrief: not a fit for this level - {skill} depth wasn't there.",
        "Panel leaned no. Good energy but struggled with the practical exercise.",
        "Mixed feedback; hiring manager decided to keep looking.",
    ];

    public static readonly string[] ReferralNotes =
    [
        "Worked with them at {company} for two years - one of the most reliable people I know.",
        "Former teammate, strong on {skill}. Happy to chat more about them.",
        "Met at a community meetup; really impressive talk on {skill}.",
    ];

    public static readonly string[] ScorecardPositive =
    [
        "Structured, clear thinker. Would be happy to work with them.",
        "Excellent depth on {skill}; asked sharp questions about how we work.",
        "Strong across the board. Minor concerns about scope at our scale, but coachable.",
    ];

    public static readonly string[] ScorecardNegative =
    [
        "Struggled to go deeper than surface level on {skill}.",
        "Communication was fine but the practical exercise was well below the bar.",
        "Not convinced about ownership - examples were mostly team-level, hard to see their contribution.",
    ];

    public static readonly string[] Headlines =
    [
        "Candidate from {company} with {years} years of experience",
        "{years} years of experience, most recently at {company}",
    ];

    // Demographic self-identification answers (EEO-1 style categories). Kept as plain JSON the way
    // SubmitDemographicModel accepts it - the aggregates endpoint groups by these top-level keys.
    public static readonly (string Value, double Weight)[] Gender = [("Woman", 44), ("Man", 48), ("Non-binary", 4), ("Prefer not to say", 4)];
    public static readonly (string Value, double Weight)[] RaceEthnicity =
    [
        ("White", 38), ("Asian", 24), ("Hispanic or Latino", 16), ("Black or African American", 12),
        ("Two or more races", 5), ("Native Hawaiian or Other Pacific Islander", 1), ("American Indian or Alaska Native", 1), ("Prefer not to say", 3),
    ];
    public static readonly (string Value, double Weight)[] Veteran = [("Not a protected veteran", 88), ("Protected veteran", 7), ("Prefer not to say", 5)];
    public static readonly (string Value, double Weight)[] Disability = [("No", 82), ("Yes", 9), ("Prefer not to say", 9)];

    public static string Fill(string template, Rng rng, string skill, string? company = null)
        => template.Replace("{skill}", skill).Replace("{company}", company ?? rng.Pick(CurrentCompanies)).Replace("{years}", rng.Next(2, 14).ToString());
}
