import 'dart:async';

import 'package:flutter/material.dart';

import '../../core/deeplink/deep_link.dart';
import '../../core/models/auth_models.dart';
import '../../core/session/session_service.dart';
import 'routes.dart';

/// Asks whether to switch to [side] before opening something that belongs to it.
typedef SwitchPrompter = Future<bool> Function(AppSide side);

/// Asks whether to switch to another agency of a candidate who is signed in to several.
typedef AgencyPrompter = Future<bool> Function(String agencyName);

/// The one place where deep links and notification taps become navigation
/// (MOBILE-APP-PLAN.md 4.3): a target on the inactive side asks "Switch?" first and never jumps
/// silently; a target on a side with no session explains instead of opening a sign-in. The same
/// sheet pattern asks before a link or push for another *agency* of the candidate switches the
/// active one (MOBILE-APP-PLAN.md 3.5).
class NavigationCoordinator {
  NavigationCoordinator({
    required this.session,
    required this.goTo,
    required this.navigatorKey,
    this._prompter,
    this._notify,
    this._agencyPrompter,
  }) : _lastAgency = session.candidate?.tenantSlug {
    session.addListener(_onSession);
  }

  final SessionService session;
  final void Function(String location) goTo;
  final GlobalKey<NavigatorState> navigatorKey;
  final SwitchPrompter? _prompter;
  final void Function(String message)? _notify;
  final AgencyPrompter? _agencyPrompter;

  /// The agency that was active last time the session changed: when the active agency changes
  /// (a switch, or the active one signing out) the old agency's screens must go, so the app returns
  /// to the new agency's Home.
  String? _lastAgency;

  String? _pendingRoute;
  Uri? _pendingUri;

  /// Handles a universal link, app link or custom-scheme link.
  void handleUri(Uri uri) {
    if (!session.initialized) {
      _pendingUri = uri;
      return;
    }
    final link = parseDeepLink(uri);
    switch (link) {
      case CandidateVerifyLink(:final slug, :final token):
        goTo(Routes.candidateVerify(slug, token));
      case AgencyPrefillLink(:final slug):
        unawaited(_openAgencyLink(slug));
      case BadgeLink(:final code):
        // Only a recruiter who is working right now has anything to do with somebody else's badge.
        if (session.activeSide != AppSide.staff || !session.hasSession(AppSide.staff)) return;
        goTo(Routes.scanBadge(code: code));
      case null:
        break;
    }
  }

  /// `/app/{slug}`: nothing to do for the active agency, a switch offer for another agency this
  /// device is signed in to, otherwise its sign-in (added next to the current agency, never
  /// replacing it).
  Future<void> _openAgencyLink(String slug) async {
    final key = slug.toLowerCase();
    final existing = session.candidateFor(key);
    if (existing == null) {
      goTo(Routes.candidateEmailFor(slug: slug, add: session.activeSide == AppSide.candidate));
      return;
    }
    if (session.activeSide == AppSide.candidate && session.candidate?.tenantSlug == key) return;
    if (!await (_agencyPrompter ?? _showAgencySheet)(existing.tenantName)) return;
    await session.switchCandidateAgency(key);
    goTo(Routes.home);
  }

  /// Opens the target of a notification `route`.
  Future<void> openNotificationRoute(String route) async {
    if (!session.initialized) {
      _pendingRoute = route;
      return;
    }
    final target = mapNotificationRoute(route);
    if (target == null) return;
    if (!session.hasSession(target.side)) {
      _say(target.side == AppSide.staff
          ? 'Sign in to your recruiter account to open this.'
          : 'Sign in to your candidate account to open this.');
      return;
    }
    final slug = target.tenantSlug;
    if (target.side == AppSide.candidate && slug != null && slug.isNotEmpty) {
      final other = session.candidateFor(slug);
      if (other == null) {
        _say('You are not signed in to that agency on this phone. Add it from Profile to open this.');
        return;
      }
      if (session.candidate?.tenantSlug != slug) {
        // Another agency of this candidate: ask first, the same way a side switch does.
        if (!await (_agencyPrompter ?? _showAgencySheet)(other.tenantName)) return;
        await session.switchCandidateAgency(slug);
        goTo(target.location);
        return;
      }
    }
    if (session.activeSide != target.side) {
      final ok = await (_prompter ?? _showSheet)(target.side);
      if (!ok) return;
      await session.switchSide(target.side);
    }
    goTo(target.location);
  }

  /// Runs anything that arrived before the session was restored.
  void flushPending() {
    if (!session.initialized) return;
    final uri = _pendingUri;
    final route = _pendingRoute;
    _pendingUri = null;
    _pendingRoute = null;
    if (uri != null) handleUri(uri);
    if (route != null) openNotificationRoute(route);
  }

  void _onSession() {
    flushPending();
    final now = session.candidate?.tenantSlug;
    final before = _lastAgency;
    _lastAgency = now;
    if (before != null && now != null && before != now && session.activeSide == AppSide.candidate && session.initialized) {
      goTo(Routes.home);
    }
  }

  void dispose() => session.removeListener(_onSession);

  void _say(String message) {
    if (_notify != null) {
      _notify(message);
      return;
    }
    final context = navigatorKey.currentContext;
    if (context != null) ScaffoldMessenger.maybeOf(context)?.showSnackBar(SnackBar(content: Text(message)));
  }

  Future<bool> _showAgencySheet(String agencyName) async {
    final context = navigatorKey.currentContext;
    if (context == null) return false;
    final result = await showModalBottomSheet<bool>(
      context: context,
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(24, 4, 24, 24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text('This is for $agencyName', style: Theme.of(ctx).textTheme.titleLarge),
              const SizedBox(height: 8),
              Text('Switch to $agencyName to open it?', style: Theme.of(ctx).textTheme.bodyMedium),
              const SizedBox(height: 20),
              FilledButton(key: const Key('switch-agency-confirm'), onPressed: () => Navigator.pop(ctx, true), child: Text('Switch to $agencyName')),
              const SizedBox(height: 8),
              TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Not now')),
            ],
          ),
        ),
      ),
    );
    return result ?? false;
  }

  Future<bool> _showSheet(AppSide side) async {
    final context = navigatorKey.currentContext;
    if (context == null) return false;
    final label = side == AppSide.staff ? 'recruiter' : 'candidate';
    final result = await showModalBottomSheet<bool>(
      context: context,
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(24, 4, 24, 24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text('This is for your $label account', style: Theme.of(ctx).textTheme.titleLarge),
              const SizedBox(height: 8),
              Text('Switch to your $label account to open it?', style: Theme.of(ctx).textTheme.bodyMedium),
              const SizedBox(height: 20),
              FilledButton(onPressed: () => Navigator.pop(ctx, true), child: Text('Switch to $label')),
              const SizedBox(height: 8),
              TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Not now')),
            ],
          ),
        ),
      ),
    );
    return result ?? false;
  }
}
