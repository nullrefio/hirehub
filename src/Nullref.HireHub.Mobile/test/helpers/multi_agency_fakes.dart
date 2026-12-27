import 'dart:convert';

import 'package:http/http.dart' as http;

import 'candidate_fakes.dart';
import 'fakes.dart';

const multiAgencies = {'acme': 'Acme Staffing', 'beta': 'Beta Health', 'gamma': 'Gamma Care'};

/// Tokens are per agency: access `{slug}-access`, refresh `{slug}.cand-refresh`, rotated to
/// `{slug}.rot{n}`. [revoked] slugs refuse their refresh token (401), [offline] ones time out.
class MultiServer {
  final Set<String> revoked = {};
  final Set<String> offline = {};
  final Map<String, int> unread = {'acme': 0, 'beta': 3};
  final Map<String, int> rotations = {};
  int logins = 0;

  Future<http.Response?> call(http.Request r) async {
    final p = r.url.path;
    if (p.endsWith('auth/candidate/verify-code') || p.endsWith('auth/candidate/verify')) {
      logins++;
      final body = jsonDecode(r.body) as Map<String, dynamic>;
      final slug = body['tenantSlug'] as String;
      return json({
        ...tokensJson(access: '$slug-access', refresh: '$slug.cand-refresh'),
        'tenantSlug': slug,
        'tenantName': multiAgencies[slug] ?? slug,
        'email': 'nora@example.com',
      });
    }
    if (p.endsWith('auth/refresh')) {
      final token = (jsonDecode(r.body) as Map<String, dynamic>)['refreshToken'] as String;
      final slug = token.split('.').first;
      if (offline.contains(slug)) throw Exception('offline');
      if (revoked.contains(slug)) return http.Response('', 401);
      final n = rotations[slug] = (rotations[slug] ?? 0) + 1;
      return json(tokensJson(access: '$slug-fresh$n', refresh: '$slug.rot$n'));
    }
    final slug = _slugOf(r.headers['Authorization']);
    if (p.endsWith('candidate/home')) {
      return json({...homeJson(), 'companyName': multiAgencies[slug] ?? 'Unknown', 'tenantSlug': slug ?? 'acme'});
    }
    if (p.endsWith('candidate/messages/unread-count')) {
      return slug == null ? http.Response('', 401) : json({'count': unread[slug] ?? 0});
    }
    if (p.endsWith('devices/current')) return json({});
    if (p.endsWith('auth/candidate/agencies')) {
      return json({
        'items': [
          {'name': 'Acme Staffing', 'slug': 'acme'},
          {'name': 'Beta Health', 'slug': 'beta'},
          {'name': 'Gamma Care', 'slug': 'gamma'},
        ],
      });
    }
    return null;
  }

  static String? _slugOf(String? authorization) {
    final token = authorization?.replaceFirst('Bearer ', '');
    final slug = token?.split('-').first;
    return multiAgencies.containsKey(slug) ? slug : null;
  }
}

const multiLegacy = {
  'candidate_refresh': 'acme.cand-refresh',
  'candidate_meta': '{"tenantSlug":"acme","tenantName":"Acme Staffing","email":"nora@example.com"}',
  'biometric_enabled': '0',
};

const multiTwoAgencies = {
  'candidate_sessions':
      '[{"tenantSlug":"acme","tenantName":"Acme Staffing","email":"nora@example.com","refreshToken":"acme.cand-refresh"},'
      '{"tenantSlug":"beta","tenantName":"Beta Health","email":"nora@example.com","refreshToken":"beta.cand-refresh"}]',
  'active_candidate': 'acme',
  'biometric_enabled': '0',
};
