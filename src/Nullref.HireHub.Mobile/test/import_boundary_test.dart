import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// MOBILE-APP-PLAN.md 4.2: nothing in candidate/ imports recruiter/ and the reverse. Both sides
/// share only core/, shared_screens/ and app/.
void main() {
  final importPattern = RegExp(r'''^\s*(?:import|export|part)\s+['"]([^'"]+)['"]''', multiLine: true);

  List<File> dartFiles(String dir) => Directory(dir)
      .listSync(recursive: true)
      .whereType<File>()
      .where((f) => f.path.endsWith('.dart'))
      .toList();

  /// The lib-relative path an import points at, or null for packages outside this app.
  String? resolve(File from, String target) {
    if (target.startsWith('dart:')) return null;
    if (target.startsWith('package:hirehub_mobile/')) return target.substring('package:hirehub_mobile/'.length);
    if (target.startsWith('package:')) return null;
    final base = from.parent.uri.resolve(target);
    final libRoot = Directory('lib').absolute.uri;
    final path = base.toString();
    final root = libRoot.toString();
    return path.startsWith(root) ? path.substring(root.length) : null;
  }

  void expectNoImports({required String from, required String forbidden}) {
    final offenders = <String>[];
    for (final file in dartFiles('lib/$from')) {
      final source = file.readAsStringSync();
      for (final match in importPattern.allMatches(source)) {
        final target = resolve(file.absolute, match.group(1)!);
        if (target != null && target.startsWith('$forbidden/')) {
          offenders.add('${file.path} imports $target');
        }
      }
    }
    expect(offenders, isEmpty, reason: '$from/** must not import $forbidden/**:\n${offenders.join('\n')}');
  }

  test('candidate/** never imports recruiter/**', () => expectNoImports(from: 'candidate', forbidden: 'recruiter'));
  test('recruiter/** never imports candidate/**', () => expectNoImports(from: 'recruiter', forbidden: 'candidate'));

  test('core/** and shared_screens/** import neither side', () {
    for (final dir in ['core', 'shared_screens']) {
      expectNoImports(from: dir, forbidden: 'recruiter');
      expectNoImports(from: dir, forbidden: 'candidate');
    }
  });

  test('the boundary check itself sees the files', () {
    expect(dartFiles('lib/recruiter'), isNotEmpty);
    expect(dartFiles('lib/candidate'), isNotEmpty);
    expect(resolve(File('lib/candidate/screens/x.dart').absolute, '../../recruiter/screens/y.dart'), 'recruiter/screens/y.dart');
    expect(resolve(File('lib/candidate/screens/x.dart').absolute, 'package:hirehub_mobile/recruiter/a.dart'), 'recruiter/a.dart');
  });
}
