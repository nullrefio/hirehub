import '../../core/api/api_exception.dart';
import '../../core/badge/badge_payload.dart';
import '../../core/util/load_status.dart';
import '../models/capture_models.dart';
import 'recruiter_api.dart';

/// What a scanned badge led to.
sealed class BadgeOutcome {
  const BadgeOutcome();
}

/// The person is a candidate of the agency: open their card.
class OpenCandidate extends BadgeOutcome {
  const OpenCandidate(this.candidateId, this.fullName);
  final String candidateId;
  final String? fullName;
}

/// The person is not a candidate yet: the capture form, filled with what the badge said.
class StartCapture extends BadgeOutcome {
  const StartCapture(this.prefill);
  final BadgePrefill prefill;
}

/// Nothing to open; [message] says why in plain words.
class BadgeFailure extends BadgeOutcome {
  const BadgeFailure(this.message);
  final String message;
}

/// Turns a scanned payload into an outcome: a HireHub code goes to the server, a contact card is looked up by its email in the candidate
/// search (the same visibility as the Candidates tab) and, when nobody has that email, becomes the prefilled capture form.
class BadgeScanController {
  BadgeScanController({required this.api});

  final RecruiterApi api;

  Future<BadgeOutcome> resolve(BadgePayload payload) => switch (payload) {
        BadgeCodePayload(:final code) => _resolveCode(code),
        BadgeContactPayload() => _resolveContact(payload),
      };

  Future<BadgeOutcome> _resolveCode(String code) async {
    try {
      final result = await api.scanBadge(code);
      final id = result.candidateId;
      if (id != null) return OpenCandidate(id, result.fullName);
      return StartCapture(BadgePrefill(email: result.email));
    } on ApiException catch (e) {
      return BadgeFailure(switch (e.status) {
        404 => 'This code is not valid. It may have expired, or it is from another agency. Ask them to open My QR again.',
        403 => 'Your role cannot look people up from a badge.',
        429 => 'Too many scans. Wait a minute and try again.',
        _ => errorText(e),
      });
    } catch (_) {
      return const BadgeFailure('We could not look that code up. Check your connection and try again.');
    }
  }

  Future<BadgeOutcome> _resolveContact(BadgeContactPayload contact) async {
    final email = contact.email?.trim();
    if (email != null && email.isNotEmpty) {
      try {
        final found = await api.candidates(q: email);
        for (final c in found.items) {
          if (c.email?.trim().toLowerCase() == email.toLowerCase()) return OpenCandidate(c.id, c.fullName);
        }
      } catch (_) {
        // Without the lookup the form still opens; saving checks for the same email on the server (409 duplicate_candidate).
      }
    }
    return StartCapture(BadgePrefill(firstName: contact.firstName, lastName: contact.lastName, email: email, phone: contact.phone));
  }
}
