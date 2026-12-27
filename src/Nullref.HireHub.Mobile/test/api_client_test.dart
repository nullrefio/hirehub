import 'package:flutter_test/flutter_test.dart';
import 'package:hirehub_mobile/core/api/api_client.dart';
import 'package:hirehub_mobile/core/api/api_exception.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

import 'helpers/fakes.dart';

void main() {
  group('ApiClient', () {
    late String access;
    late int refreshCalls;
    late List<String?> authHeaders;

    ApiClient build(Future<http.Response> Function(http.Request r) handler, {Future<String?> Function()? refresher}) {
      access = 'old';
      refreshCalls = 0;
      authHeaders = [];
      final api = ApiClient(
        baseUrl: baseUrl,
        httpClient: MockClient((r) async {
          authHeaders.add(r.headers['Authorization']);
          return handler(r);
        }),
      );
      api.accessTokenReader = () => access;
      api.tokenRefresher = refresher ??
          () async {
            refreshCalls++;
            await Future<void>.delayed(const Duration(milliseconds: 10));
            access = 'new';
            return access;
          };
      return api;
    }

    test('sends the bearer token and decodes JSON', () async {
      final api = build((r) async => json({'ok': true}));
      final result = await api.get('ping');
      expect(result, {'ok': true});
      expect(authHeaders.single, 'Bearer old');
    });

    test('anonymous calls send no Authorization header', () async {
      final api = build((r) async => json({}));
      await api.post('auth/refresh', body: {'refreshToken': 'x'}, anonymous: true);
      expect(authHeaders.single, isNull);
    });

    test('a 401 refreshes once and retries with the new token', () async {
      final api = build((r) async => r.headers['Authorization'] == 'Bearer new' ? json({'ok': 1}) : http.Response('', 401));
      final result = await api.get('recruiter/me');
      expect(result, {'ok': 1});
      expect(refreshCalls, 1);
      expect(authHeaders, ['Bearer old', 'Bearer new']);
    });

    test('concurrent 401s share a single in-flight refresh', () async {
      final api = build((r) async => r.headers['Authorization'] == 'Bearer new' ? json({'ok': 1}) : http.Response('', 401));
      final results = await Future.wait([api.get('a'), api.get('b'), api.get('c')]);
      expect(results, everyElement({'ok': 1}));
      expect(refreshCalls, 1);
    });

    test('a second 401 after the refresh signals onUnauthorized and throws', () async {
      final api = build((r) async => http.Response('', 401));
      var signalled = 0;
      api.onUnauthorized.listen((_) => signalled++);
      await expectLater(api.get('x'), throwsA(isA<ApiException>().having((e) => e.status, 'status', 401)));
      await Future<void>.delayed(Duration.zero);
      expect(signalled, 1);
      expect(refreshCalls, 1);
    });

    test('a refresher that returns null signals onUnauthorized without retrying', () async {
      var calls = 0;
      final api = build((r) async {
        calls++;
        return http.Response('', 401);
      }, refresher: () async => null);
      var signalled = 0;
      api.onUnauthorized.listen((_) => signalled++);
      await expectLater(api.get('x'), throwsA(isA<ApiException>()));
      await Future<void>.delayed(Duration.zero);
      expect(signalled, 1);
      expect(calls, 1);
    });

    test('an unknown access token (cold start) refreshes before the first call', () async {
      final api = build((r) async => json({'ok': 1}));
      api.accessTokenReader = () => null;
      final result = await api.get('x');
      expect(result, {'ok': 1});
      expect(refreshCalls, 1);
      expect(authHeaders.single, 'Bearer new');
    });

    test('network failure surfaces as ApiException with status 0 and does not sign out', () async {
      final api = build((r) async => throw http.ClientException('offline'));
      var signalled = 0;
      api.onUnauthorized.listen((_) => signalled++);
      await expectLater(api.get('x'), throwsA(isA<ApiException>().having((e) => e.isNetwork, 'isNetwork', true)));
      expect(signalled, 0);
    });

    test('problem details become the exception message', () async {
      final api = build((r) async => json({'title': 'Nope', 'detail': 'Bad thing'}, 422));
      await expectLater(api.get('x'), throwsA(isA<ApiException>().having((e) => e.message, 'message', 'Bad thing')));
    });

    test('an explicit bearer is used as given and never refreshed', () async {
      final api = build((r) async => http.Response('', 401));
      await expectLater(api.post('auth/logout', bearer: 'other'), throwsA(isA<ApiException>()));
      expect(authHeaders.single, 'Bearer other');
      expect(refreshCalls, 0);
    });

    test('query parameters and base url joining', () async {
      late Uri seen;
      final api = build((r) async {
        seen = r.url;
        return json({'items': []});
      });
      await api.get('/notifications', query: {'page': 2, 'skip': null});
      expect(seen.toString(), '$baseUrl/notifications?page=2');
    });
  });
}
