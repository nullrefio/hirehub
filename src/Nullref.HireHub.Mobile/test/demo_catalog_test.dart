import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/demo/demo_catalog.dart';

/// Where the C# source of truth lives relative to the Mobile project (tests run from its root).
const _sourcePath = '../Nullref.HireHub.MockData/Catalog/DemoTenants.cs';

void main() {
  group('catalog sanity', () {
    test('two agencies with the web demo slugs, unique logins and the seeder password', () {
      expect(DemoCatalog.agencies.map((a) => a.slug), ['brightwater-analytics', 'cedar-grove-health']);
      expect(DemoCatalog.password, 'test123456');
      final emails = [for (final a in DemoCatalog.agencies) for (final u in a.users) a.emailOf(u)];
      expect(emails.toSet(), hasLength(emails.length));
      expect(DemoCatalog.agencies.first.emailOf(DemoCatalog.agencies.first.users.first), 'alex.morgan@brightwater.example');
      expect(emails, contains('luis.ferreira@cedargrove.example'));
      expect(emails, isNot(contains('jamie.ortiz@brightwater.example')), reason: 'deactivated');
    });

    test('recruiters are listed first, then admins, hiring managers and interviewers', () {
      final bw = DemoCatalog.agencies.first.usersByRole;
      expect(bw.take(3).map((u) => u.handle), ['riley.chen', 'sam.okafor', 'dana.whitfield']);
      expect(bw.first.role, DemoStaffRole.recruiter);
      expect(bw.map((u) => u.role.index), orderedEquals([...bw.map((u) => u.role.index)]..sort()));
      expect(DemoStaffRole.values.map((r) => r.label), ['Recruiter', 'Admin', 'Hiring manager', 'Interviewer']);
    });
  });

  test('stays in sync with MockData/Catalog/DemoTenants.cs', () {
    final file = File(_sourcePath);
    if (!file.existsSync()) {
      markTestSkipped('DemoTenants.cs not found next to the Mobile project');
      return;
    }
    final source = file.readAsStringSync();
    final tenant = RegExp(r'TenantName = "([^"]+)"');
    final domain = RegExp(r'EmailDomain = "([^"]+)"');
    final user = RegExp(
      r'new\("(\w+)", "([^"]+)", "([^"]+)", "([^"]+)", DemoUserRole\.(\w+)((?:, \w+: \w+)*)\)',
    );

    // Each profile starts at its `TenantName =`; users of the profile are between it and the next one.
    final starts = tenant.allMatches(source).toList();
    expect(starts.map((m) => m.group(1)), DemoCatalog.agencies.map((a) => a.name), reason: 'agencies and order');
    for (var i = 0; i < starts.length; i++) {
      final block = source.substring(starts[i].start, i + 1 < starts.length ? starts[i + 1].start : source.length);
      final agency = DemoCatalog.agencies[i];
      expect(domain.firstMatch(block)!.group(1), agency.emailDomain, reason: '${agency.name} email domain');

      final expected = <String>[];
      for (final m in user.allMatches(block)) {
        final flags = m.group(6)!;
        if (flags.contains('IsActive: false')) continue;
        final role = switch (m.group(5)!) {
          'Admin' => DemoStaffRole.admin,
          'Recruiter' => DemoStaffRole.recruiter,
          _ => flags.contains('IsHiringManager: true') ? DemoStaffRole.hiringManager : DemoStaffRole.interviewer,
        };
        expected.add('${m.group(1)}|${m.group(2)}|${m.group(3)}|${m.group(4)}|${role.name}');
      }
      final actual = [for (final u in agency.users) '${u.key}|${u.firstName}|${u.lastName}|${u.title}|${u.role.name}'];
      expect(expected, isNotEmpty, reason: 'the parser found the users of ${agency.name}');
      expect(actual, expected, reason: '${agency.name} users: update lib/core/demo/demo_catalog.dart');
    }
  });
}
