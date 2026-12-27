import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:provider/provider.dart';
import 'package:qr_flutter/qr_flutter.dart';

import '../../app/theme/app_tokens.dart';
import '../../core/badge/badge_payload.dart';
import '../../core/session/session_service.dart';
import '../../core/util/format.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/feedback.dart';
import '../../core/widgets/state_views.dart';
import '../models/candidate_models.dart';
import '../services/candidate_api.dart';
import '../services/my_qr_controller.dart';

/// "My QR" (MOBILE-APP-PLAN.md section 11, phase 3): a QR code to show a recruiter at an event. The code is opaque and stands for me in this one
/// agency for 24 hours; the recruiter's app turns it into my name and email. The QR is always dark on white so it scans in dark mode too.
class CandidateMyQrScreen extends StatefulWidget {
  const CandidateMyQrScreen({super.key});

  @override
  State<CandidateMyQrScreen> createState() => _CandidateMyQrScreenState();
}

class _CandidateMyQrScreenState extends State<CandidateMyQrScreen> {
  late final MyQrController _controller = MyQrController(context.read<CandidateApi>())..load();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('My QR')),
      body: ListenableBuilder(
        listenable: _controller,
        builder: (context, _) {
          switch (_controller.status) {
            case LoadStatus.loading:
              return const Center(child: CircularProgressIndicator());
            case LoadStatus.error:
              return ErrorState(message: _controller.error ?? 'We could not make your QR code.', onRetry: _controller.load);
            case LoadStatus.ready:
              return RefreshIndicator(onRefresh: _controller.load, child: _QrBody(qr: _controller.data!));
          }
        },
      ),
    );
  }
}

class _QrBody extends StatelessWidget {
  const _QrBody({required this.qr});

  final CandidateQr qr;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final agency = context.read<SessionService>().candidate?.tenantName;
    return ListView(
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
      children: [
        Text('Show this to a recruiter${agency == null ? '' : ' at $agency'}', style: text.titleLarge),
        const SizedBox(height: 4),
        Text('They scan it with the HireHub app to find you or add you, without typing anything.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
        const SizedBox(height: AppSpacing.xl),
        Center(
          child: Semantics(
            label: 'QR code for a recruiter to scan. The code is ${qr.grouped}.',
            image: true,
            child: Container(
              key: const Key('my-qr-card'),
              padding: const EdgeInsets.all(AppSpacing.xl),
              decoration: BoxDecoration(color: Colors.white, borderRadius: AppRadius.lgAll, border: Border.all(color: t.border)),
              child: ExcludeSemantics(
                child: QrImageView(
                  // The key carries what the QR encodes, so a test can check it.
                  key: ValueKey('qr:${badgeLinkFor(qr.code)}'),
                  data: badgeLinkFor(qr.code),
                  size: 232,
                  padding: EdgeInsets.zero,
                  backgroundColor: Colors.white,
                  errorCorrectionLevel: QrErrorCorrectLevel.M,
                  eyeStyle: const QrEyeStyle(eyeShape: QrEyeShape.square, color: Color(0xFF0B0D12)),
                  dataModuleStyle: const QrDataModuleStyle(dataModuleShape: QrDataModuleShape.square, color: Color(0xFF0B0D12)),
                ),
              ),
            ),
          ),
        ),
        const SizedBox(height: AppSpacing.lg),
        Center(
          child: TextButton.icon(
            key: const Key('my-qr-copy'),
            onPressed: () async {
              var copied = true;
              try {
                await Clipboard.setData(ClipboardData(text: qr.code));
              } catch (_) {
                copied = false;
              }
              if (context.mounted) showInfo(context, copied ? 'Code copied.' : 'Could not copy the code.');
            },
            icon: const Icon(Icons.copy_rounded, size: 18),
            label: Text(qr.grouped, key: const Key('my-qr-code'), style: text.titleMedium?.copyWith(fontFeatures: const [FontFeature.tabularFigures()], letterSpacing: 1)),
          ),
        ),
        Center(child: Text('Valid until ${dateTimeLabel(qr.expiresAt)}', key: const Key('my-qr-expiry'), style: text.bodySmall?.copyWith(color: t.textFaint))),
        const SizedBox(height: AppSpacing.xl),
        _Point(icon: Icons.person_outline_rounded, text: 'The recruiter sees your name and email, nothing else.'),
        const SizedBox(height: AppSpacing.md),
        _Point(icon: Icons.lock_outline_rounded, text: 'The code holds no personal details and only works for ${agency ?? 'this agency'}. It stops working after 24 hours.'),
        const SizedBox(height: AppSpacing.md),
        _Point(icon: Icons.keyboard_alt_outlined, text: 'If their camera cannot scan it, read them the code above.'),
      ],
    );
  }
}

class _Point extends StatelessWidget {
  const _Point({required this.icon, required this.text});

  final IconData icon;
  final String text;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Icon(icon, size: 20, color: t.textMuted),
        const SizedBox(width: AppSpacing.md),
        Expanded(child: Text(text, style: Theme.of(context).textTheme.bodyMedium?.copyWith(color: t.textMuted))),
      ],
    );
  }
}
