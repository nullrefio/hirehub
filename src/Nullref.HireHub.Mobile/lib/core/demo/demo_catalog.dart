/// The demo people and agencies behind the "Demo login" screens (`AppConfigDefaults.demoLogin`).
///
/// SOURCE OF TRUTH: `src/Nullref.HireHub.MockData/Catalog/DemoTenants.cs` (the `Users = [ new("key", "First",
/// "Last", "Title", DemoUserRole.X, ...) ]` lists of Brightwater and Cedar Grove). This file is a hand copy
/// and MUST be kept in sync; `test/demo_catalog_test.dart` parses DemoTenants.cs and fails when they drift.
///
/// * Email = `first.last@{EmailDomain}` lowercased, exactly as `MockData/Seeding/SeedContext.Email()`.
/// * Password = `MockDataSeederOptions.Password` default (`test123456`).
/// * Users with `IsActive: false` (Jamie Ortiz, a deactivated recruiter) are left out.
/// * Agency slugs follow the web demo config (RestApi `DemoSite:StaffAccounts`).
///
/// The email and password only travel to `SessionService.signInStaff`; they are never shown.
library;

/// The role label of the web demo personas (Admin / Recruiter / Hiring manager / Interviewer),
/// derived from `DemoUserRole` plus the `IsHiringManager` / `IsInterviewer` flags.
enum DemoStaffRole {
  recruiter('Recruiter'),
  admin('Admin'),
  hiringManager('Hiring manager'),
  interviewer('Interviewer');

  const DemoStaffRole(this.label);

  final String label;
}

class DemoStaffUser {
  const DemoStaffUser(this.key, this.firstName, this.lastName, this.title, this.role);

  /// The `key` of DemoTenants.cs.
  final String key;
  final String firstName;
  final String lastName;
  final String title;
  final DemoStaffRole role;

  String get fullName => '$firstName $lastName';

  /// `first.last` lowercased: the local part of the email and the suffix of the tile keys.
  String get handle => '$firstName.$lastName'.toLowerCase();
}

class DemoAgency {
  const DemoAgency({required this.name, required this.slug, required this.emailDomain, required this.users});

  final String name;
  final String slug;
  final String emailDomain;
  final List<DemoStaffUser> users;

  /// The seeded login of [user] in this agency (never shown in the UI).
  String emailOf(DemoStaffUser user) => '${user.handle}@$emailDomain';

  /// Recruiters first, then admins, hiring managers and interviewers; catalog order within a role.
  List<DemoStaffUser> get usersByRole => [
        for (final role in DemoStaffRole.values) ...users.where((u) => u.role == role),
      ];
}

abstract final class DemoCatalog {
  /// `MockDataSeederOptions.Password` default.
  static const String password = 'test123456';

  static const List<DemoAgency> agencies = [
    DemoAgency(
      name: 'Brightwater Analytics',
      slug: 'brightwater-analytics',
      emailDomain: 'brightwater.example',
      users: [
        DemoStaffUser('alex', 'Alex', 'Morgan', 'Head of People', DemoStaffRole.admin),
        DemoStaffUser('riley', 'Riley', 'Chen', 'Senior Recruiter', DemoStaffRole.recruiter),
        DemoStaffUser('sam', 'Sam', 'Okafor', 'Technical Recruiter', DemoStaffRole.recruiter),
        DemoStaffUser('dana', 'Dana', 'Whitfield', 'Recruiting Coordinator', DemoStaffRole.recruiter),
        // jamie (Jamie Ortiz, "Recruiter (former)") is IsActive: false: not listed.
        DemoStaffUser('jordan', 'Jordan', 'Patel', 'VP of Engineering', DemoStaffRole.hiringManager),
        DemoStaffUser('priya', 'Priya', 'Raman', 'Engineering Manager, Platform', DemoStaffRole.hiringManager),
        DemoStaffUser('marcus', 'Marcus', 'Lee', 'Staff Software Engineer', DemoStaffRole.interviewer),
        DemoStaffUser('wei', 'Wei', 'Zhang', 'Senior Data Scientist', DemoStaffRole.interviewer),
        DemoStaffUser('elena', 'Elena', 'Garcia', 'Head of Design', DemoStaffRole.hiringManager),
        DemoStaffUser('tom', 'Tom', 'Becker', 'VP of Sales', DemoStaffRole.hiringManager),
        DemoStaffUser('nina', 'Nina', 'Kowalski', 'Director of Customer Success', DemoStaffRole.hiringManager),
        DemoStaffUser('omar', 'Omar', 'Haddad', 'Product Director', DemoStaffRole.hiringManager),
        DemoStaffUser('grace', 'Grace', 'Liu', 'Finance Director', DemoStaffRole.hiringManager),
      ],
    ),
    DemoAgency(
      name: 'Cedar Grove Health',
      slug: 'cedar-grove-health',
      emailDomain: 'cedargrove.example',
      users: [
        DemoStaffUser('helen', 'Helen', 'Brooks', 'HR Director', DemoStaffRole.admin),
        DemoStaffUser('luis', 'Luis', 'Ferreira', 'Talent Acquisition Partner', DemoStaffRole.recruiter),
        DemoStaffUser('anita', 'Anita', 'Desai', 'Chief Nursing Officer', DemoStaffRole.hiringManager),
        DemoStaffUser('ben', 'Ben', 'Carter', 'Clinic Operations Manager', DemoStaffRole.hiringManager),
        DemoStaffUser('rosa', 'Rosa', 'Alvarez', 'Charge Nurse', DemoStaffRole.interviewer),
      ],
    ),
  ];

  static DemoAgency? agencyBySlug(String slug) {
    for (final a in agencies) {
      if (a.slug == slug) return a;
    }
    return null;
  }
}
