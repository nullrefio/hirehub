using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Job.Utilities;

/// <summary>
/// Sample jobs of the first-run setup wizard (NEW-FEATURES-PLAN.md Chunk 48), two or three per pipeline-template industry.
/// Static text the user edits before saving. Descriptions are plain text (Job.Description has no rich text) and say only
/// what a generic posting would; nothing here names pay, benefits or a location, all of which the user fills in.
/// </summary>
public static class JobTemplateCatalog
{
    private static JobTemplateModel Sample(string key, string industry, string title, string employmentType, string summary, string description) =>
        new()
        {
            Key = key,
            PipelineTemplateKey = industry,
            Title = title,
            EmploymentType = employmentType,
            Summary = summary,
            Description = description.Replace("\r\n", "\n").Trim(),
        };

    private static readonly IReadOnlyList<JobTemplateModel> Templates =
    [
        Sample("general-office-coordinator", PipelineTemplateCatalog.General, "Office Coordinator", "Full-time",
            "Keep the office running smoothly and support the team day to day.",
            """
            About the role
            We are looking for an Office Coordinator to keep our workplace organised and our team supported.

            What you will do
            - Welcome visitors and handle incoming calls and mail
            - Order supplies and keep shared spaces tidy and stocked
            - Schedule meetings, travel and events
            - Help new colleagues get set up on their first day

            What we are looking for
            - Clear, friendly communication
            - Good organisation and attention to detail
            - Comfort with everyday office software
            """),
        Sample("general-customer-support", PipelineTemplateCatalog.General, "Customer Support Specialist", "Full-time",
            "Help our customers get the most out of what we do.",
            """
            About the role
            You will be the first point of contact for our customers, answering questions and solving problems.

            What you will do
            - Reply to customer questions by email, chat and phone
            - Find the cause of problems and follow them through to a fix
            - Share what customers tell you with the rest of the team
            - Keep our help articles accurate

            What we are looking for
            - Patience, empathy and clear writing
            - A habit of following up until the problem is solved
            - Comfort learning new tools
            """),
        Sample("general-marketing-associate", PipelineTemplateCatalog.General, "Marketing Associate", "Full-time",
            "Help tell our story and bring in the right people.",
            """
            About the role
            You will support our marketing plans across content, events and campaigns.

            What you will do
            - Write and schedule posts, emails and web updates
            - Help plan and run campaigns and events
            - Track results and report what worked
            - Work with colleagues across the company

            What we are looking for
            - Strong writing
            - Curiosity about what makes people act
            - Good organisation across several small projects
            """),

        Sample("healthcare-registered-nurse", PipelineTemplateCatalog.Healthcare, "Registered Nurse", "Full-time",
            "Deliver safe, compassionate patient care as part of a supportive clinical team.",
            """
            About the role
            We are hiring a Registered Nurse to provide direct patient care and work closely with our clinical team.

            What you will do
            - Assess, plan and deliver patient care
            - Give medications and treatments as ordered
            - Keep accurate, timely patient records
            - Support patients and their families with clear communication

            What we are looking for
            - A current nursing licence in good standing
            - Relevant clinical experience
            - Calm judgement and good teamwork

            We check licences, certifications and references before an offer is made.
            """),
        Sample("healthcare-medical-assistant", PipelineTemplateCatalog.Healthcare, "Medical Assistant", "Full-time",
            "Support clinicians and welcome patients with care.",
            """
            About the role
            You will help our clinicians and front desk so that every patient visit runs smoothly.

            What you will do
            - Room patients and record vital signs
            - Prepare exam rooms and supplies
            - Help clinicians during visits and procedures
            - Keep patient records accurate and private

            What we are looking for
            - Medical assistant training or equivalent experience
            - A warm, professional manner with patients
            - Respect for patient privacy

            We check certifications and references before an offer is made.
            """),
        Sample("healthcare-front-desk", PipelineTemplateCatalog.Healthcare, "Patient Services Coordinator", "Full-time",
            "Be the welcoming first face of our clinic.",
            """
            About the role
            You will greet patients, manage appointments and keep the front desk running.

            What you will do
            - Check patients in and out
            - Schedule and confirm appointments
            - Answer questions and direct calls
            - Help with insurance and billing questions

            What we are looking for
            - Friendly, clear communication
            - Careful handling of private information
            - Comfort with scheduling and records software
            """),

        Sample("hourly-server", PipelineTemplateCatalog.Hourly, "Server", "Part-time",
            "Give guests a great meal and a warm welcome.",
            """
            About the role
            We are looking for a Server to look after our guests and work well with the kitchen and the rest of the floor.

            What you will do
            - Greet guests, take orders and serve food and drinks
            - Answer questions about the menu
            - Keep your section clean and ready
            - Work as part of the team through busy times

            What we are looking for
            - A friendly, reliable attitude
            - Willingness to work evenings and weekends
            - Experience is welcome but we will train the right person
            """),
        Sample("hourly-retail-associate", PipelineTemplateCatalog.Hourly, "Retail Sales Associate", "Part-time",
            "Help customers find what they need and keep the shop looking its best.",
            """
            About the role
            You will help customers, run the till and keep the shop tidy and stocked.

            What you will do
            - Welcome customers and help them find what they need
            - Run the till and handle payments carefully
            - Restock shelves and keep displays neat
            - Open or close the shop when scheduled

            What we are looking for
            - A friendly, helpful manner
            - Reliability and good timekeeping
            - Flexibility with shifts, including weekends
            """),
        Sample("hourly-delivery-driver", PipelineTemplateCatalog.Hourly, "Delivery Driver", "Full-time",
            "Get orders to customers safely and on time.",
            """
            About the role
            You will deliver orders to our customers and represent us on the road.

            What you will do
            - Load, check and deliver orders
            - Plan an efficient route
            - Be courteous with customers and take care of what you carry
            - Keep your vehicle and paperwork in order

            What we are looking for
            - A valid driving licence and a clean record
            - Reliability and good time management
            - Comfort lifting and carrying
            """),

        Sample("engineering-software-engineer", PipelineTemplateCatalog.Engineering, "Software Engineer", "Full-time",
            "Build and ship reliable software with a small, collaborative team.",
            """
            About the role
            We are hiring a Software Engineer to design, build and maintain the product our customers use every day.

            What you will do
            - Turn product needs into well-tested, maintainable code
            - Review code and share what you know
            - Work with design and product to shape what we build
            - Help keep our systems reliable

            What we are looking for
            - Solid experience building software in a team
            - Good judgement about simplicity and trade-offs
            - Clear communication in writing and in conversation
            """),
        Sample("engineering-frontend-engineer", PipelineTemplateCatalog.Engineering, "Front-end Engineer", "Full-time",
            "Build fast, accessible interfaces people enjoy using.",
            """
            About the role
            You will build the screens our customers work in, with a focus on quality and accessibility.

            What you will do
            - Build and test user interfaces
            - Work closely with design to get the details right
            - Keep the interface fast and accessible
            - Improve our shared components

            What we are looking for
            - Strong experience with modern web front-end development
            - Care for accessibility and usability
            - A habit of testing what you build
            """),
        Sample("engineering-devops-engineer", PipelineTemplateCatalog.Engineering, "DevOps Engineer", "Full-time",
            "Keep our delivery pipeline and infrastructure dependable.",
            """
            About the role
            You will look after how we build, deploy and run our software.

            What you will do
            - Maintain build and release pipelines
            - Manage cloud infrastructure as code
            - Improve monitoring and respond to incidents
            - Help the team ship safely and often

            What we are looking for
            - Experience running production systems
            - Comfort with automation and scripting
            - A calm approach when things go wrong
            """),

        Sample("medical-physician-hospitalist", PipelineTemplateCatalog.MedicalPhysician, "Hospitalist Physician", "Full-time",
            "Provide inpatient care as part of a collaborative hospital medicine team.",
            """
            About the role
            We are recruiting a Hospitalist Physician to care for admitted adult patients alongside a team of physicians, advanced practice providers and nurses.

            What you will do
            - Admit, manage and discharge adult inpatients
            - Coordinate care with specialists, nursing and case management
            - Document clearly and complete records on time
            - Take part in the team's shift and call schedule

            What we are looking for
            - Current medical license and board certification or eligibility in internal medicine or family medicine
            - Strong communication with patients, families and colleagues
            - Comfort making decisions in a fast-moving inpatient setting
            """),
        Sample("medical-physician-nurse-practitioner", PipelineTemplateCatalog.MedicalPhysician, "Nurse Practitioner (Primary Care)", "Full-time",
            "See a panel of primary care patients as a valued member of a clinical team.",
            """
            About the role
            You will provide primary care to patients across a range of ages, working closely with physicians and clinic staff.

            What you will do
            - Evaluate, diagnose and treat acute and chronic conditions
            - Order and interpret tests and prescribe within your scope of practice
            - Educate patients on prevention and self-management
            - Collaborate with the care team on complex cases

            What we are looking for
            - Active NP license and national certification
            - Prescriptive authority and a current DEA registration, where applicable
            - A patient-centered approach and clear documentation
            """),
        Sample("medical-locum-anesthesiologist", PipelineTemplateCatalog.MedicalLocum, "Locum Tenens Anesthesiologist", "Contract",
            "Cover anesthesia assignments for facilities that need short-term clinicians.",
            """
            About the role
            We place anesthesiologists on locum tenens assignments of varying length. You bring flexibility and strong clinical skills, and we handle the logistics.

            What you will do
            - Provide anesthesia care for surgical and procedural cases
            - Adapt quickly to each facility's workflow and systems
            - Communicate with surgeons, nurses and the facility's team
            - Complete assignments for the agreed dates and shifts

            What we are looking for
            - Board certification or eligibility in anesthesiology
            - Active licenses, or willingness to obtain additional state licenses
            - Availability for travel and assignments of varying length
            """),
        Sample("medical-locum-per-diem-np", PipelineTemplateCatalog.MedicalLocum, "Per-Diem Nurse Practitioner", "Per diem",
            "Pick up shifts when it suits you and help clinics keep their schedules covered.",
            """
            About the role
            Our per-diem nurse practitioners fill open shifts at partner clinics and care settings, on a schedule they choose.

            What you will do
            - Provide care for scheduled patients during the shifts you accept
            - Follow each site's protocols and documentation standards
            - Hand off clearly to the regular care team
            - Let us know your availability in advance

            What we are looking for
            - Active NP license and national certification
            - Recent clinical experience in your specialty
            - Flexibility and the ability to get up to speed quickly at a new site
            """),
        Sample("medical-nursing-travel-icu", PipelineTemplateCatalog.MedicalNursing, "Travel Registered Nurse (ICU)", "Contract",
            "Bring your critical care skills to a new hospital team on a fixed-term assignment.",
            """
            About the role
            Travel nurses join partner hospitals for assignments of several weeks, supporting units that need experienced critical care nurses.

            What you will do
            - Care for critically ill patients and monitor their condition closely
            - Work with physicians, respiratory therapists and the wider team
            - Document assessments and interventions accurately
            - Adapt to the routines of each unit you join

            What we are looking for
            - Active RN license, with compact or multi-state eligibility if applicable
            - BLS and ACLS certification
            - At least two years of recent ICU experience
            """),
        Sample("medical-nursing-lpn", PipelineTemplateCatalog.MedicalNursing, "Licensed Practical Nurse", "Full-time",
            "Provide hands-on patient care as part of a supportive nursing team.",
            """
            About the role
            We are looking for a Licensed Practical Nurse to deliver day-to-day nursing care under the direction of registered nurses and physicians.

            What you will do
            - Take vital signs and record observations
            - Administer medications and treatments as directed
            - Help patients with daily needs and answer their questions
            - Keep accurate records and report changes in condition

            What we are looking for
            - Active LPN license
            - Current BLS certification
            - Kindness, reliability and good teamwork
            """),
        Sample("medical-behavioral-lcsw", PipelineTemplateCatalog.MedicalBehavioral, "Licensed Clinical Social Worker", "Full-time",
            "Support clients with therapy and care coordination in a collaborative setting.",
            """
            About the role
            You will provide individual and group therapy and help clients connect with the services they need.

            What you will do
            - Assess client needs and develop treatment plans
            - Provide individual, family and group therapy
            - Coordinate care with psychiatrists, primary care and community resources
            - Maintain timely, confidential clinical records

            What we are looking for
            - Active LCSW license
            - Experience with evidence-based therapy approaches
            - Compassion and strong boundaries
            """),
        Sample("medical-behavioral-pmhnp", PipelineTemplateCatalog.MedicalBehavioral, "Psychiatric Mental Health Nurse Practitioner", "Full-time",
            "Evaluate and treat patients with mental health needs as part of an integrated care team.",
            """
            About the role
            You will assess patients, manage medications and work with therapists and physicians to support each patient's recovery.

            What you will do
            - Conduct psychiatric evaluations and diagnostic assessments
            - Prescribe and monitor medications within your scope of practice
            - Work with therapists and primary care on shared patients
            - Document care clearly and follow safety protocols

            What we are looking for
            - Active NP license with psychiatric mental health certification
            - Prescriptive authority and a current DEA registration, where applicable
            - Calm, respectful communication in sensitive situations
            """),
        Sample("medical-allied-physical-therapist", PipelineTemplateCatalog.MedicalAllied, "Physical Therapist", "Full-time",
            "Help patients regain movement and strength through personalised treatment.",
            """
            About the role
            You will evaluate patients, design treatment plans and guide them through their recovery.

            What you will do
            - Evaluate movement, strength and function
            - Design and deliver individual treatment plans
            - Teach patients exercises to continue at home
            - Document progress and coordinate with referring providers

            What we are looking for
            - Active physical therapist license
            - Doctor of Physical Therapy degree or equivalent
            - Encouraging, clear communication with patients
            """),
        Sample("medical-allied-radiologic-technologist", PipelineTemplateCatalog.MedicalAllied, "Radiologic Technologist", "Full-time",
            "Produce high-quality diagnostic images with care for patient comfort and safety.",
            """
            About the role
            You will perform imaging exams and work with radiologists and clinicians to support accurate diagnoses.

            What you will do
            - Position patients and perform diagnostic imaging exams
            - Follow radiation safety practices
            - Check image quality and repeat exams when needed
            - Keep equipment and records in order

            What we are looking for
            - Radiologic technologist certification and state license, where required
            - Current BLS certification
            - Attention to detail and a calm manner with patients
            """),
        Sample("medical-office-front-desk", PipelineTemplateCatalog.MedicalOffice, "Medical Front Desk Coordinator", "Full-time",
            "Be the welcoming first face of the practice for patients and visitors.",
            """
            About the role
            You will greet patients, manage the schedule and keep the front office running smoothly.

            What you will do
            - Check patients in and out and verify their details
            - Answer phones and schedule appointments
            - Collect forms and co-pays and help with insurance questions
            - Keep patient information private and organised

            What we are looking for
            - Front office or customer service experience
            - Comfort with scheduling and practice management software
            - Warmth, patience and discretion
            """),
        Sample("medical-office-billing-specialist", PipelineTemplateCatalog.MedicalOffice, "Medical Billing Specialist", "Full-time",
            "Keep claims accurate and payments moving for a busy clinical practice.",
            """
            About the role
            You will prepare and follow up on claims so the practice is paid correctly and patients get clear statements.

            What you will do
            - Prepare and submit insurance claims
            - Follow up on denials and unpaid claims
            - Post payments and reconcile accounts
            - Answer patient billing questions with care

            What we are looking for
            - Experience with medical billing and coding basics
            - Attention to detail and comfort with numbers
            - Clear, courteous communication
            """),
    ];

    public static IReadOnlyList<JobTemplateModel> All => Templates;

    public static JobTemplateModel? Find(string? key) =>
        Templates.FirstOrDefault(x => string.Equals(x.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));
}
