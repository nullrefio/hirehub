import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:provider/provider.dart';

import '../../app/routing/routes.dart';
import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/documents/document_capture.dart';
import '../../core/documents/document_files.dart';
import '../../core/widgets/captured_pages_strip.dart';
import '../../core/widgets/loading_button.dart';
import '../models/capture_models.dart';
import '../models/recruiter_models.dart';
import '../services/capture_controller.dart';
import '../services/recruiter_api.dart';

/// Event CV capture (MOBILE-APP-PLAN.md section 11): scan or photograph a paper CV, check what the
/// parsing engine read, and create the candidate, optionally with an application for a job.
class RecruiterCaptureCvScreen extends StatefulWidget {
  const RecruiterCaptureCvScreen({super.key, this.prefill});

  /// Set when the screen is opened from a scanned badge: it starts at the review form with these details and no document.
  final BadgePrefill? prefill;

  @override
  State<RecruiterCaptureCvScreen> createState() => _RecruiterCaptureCvScreenState();
}

class _RecruiterCaptureCvScreenState extends State<RecruiterCaptureCvScreen> {
  late final DocumentCapture _capture = context.read<DocumentCapture>();
  late final CaptureCvController _controller = CaptureCvController(api: context.read<RecruiterApi>(), preparer: context.read<DocumentPreparer>());
  final List<CapturedFile> _pages = [];
  bool _capturing = false;
  String? _captureError;

  final _formKey = GlobalKey<FormState>();
  final _first = TextEditingController();
  final _last = TextEditingController();
  final _email = TextEditingController();
  final _phone = TextEditingController();
  final _specialty = TextEditingController();
  final _note = TextEditingController();
  String? _jobId;
  String? _useExistingId;
  List<RecruiterJob>? _jobs;

  @override
  void initState() {
    super.initState();
    _controller.addListener(_onPhase);
    final prefill = widget.prefill;
    if (prefill != null) _controller.startFromBadge(prefill);
  }

  bool get _fromBadge => widget.prefill != null;

  @override
  void dispose() {
    _controller.removeListener(_onPhase);
    _controller.dispose();
    for (final c in [_first, _last, _email, _phone, _specialty, _note]) {
      c.dispose();
    }
    super.dispose();
  }

  CapturePhase? _lastPhase;

  /// The review form is filled from the draft once, when the draft arrives.
  void _onPhase() {
    final draft = _controller.draft;
    if (_controller.phase == CapturePhase.review && _lastPhase != CapturePhase.review && _lastPhase != CapturePhase.saving && draft != null) {
      _first.text = draft.firstName ?? '';
      _last.text = draft.lastName ?? '';
      _email.text = draft.email ?? '';
      _phone.text = draft.phone ?? '';
      _specialty.text = draft.specialty ?? '';
      _useExistingId = null;
      _loadJobs();
    }
    _lastPhase = _controller.phase;
  }

  Future<void> _loadJobs() async {
    if (_jobs != null) return;
    try {
      final jobs = await context.read<RecruiterApi>().jobs();
      if (mounted) setState(() => _jobs = jobs);
    } catch (_) {
      // The job is optional: without the list the form simply has no job field.
    }
  }

  // ---------- capture ----------

  Future<void> _run(Future<void> Function() job) async {
    if (_capturing) return;
    setState(() {
      _capturing = true;
      _captureError = null;
    });
    try {
      await job();
    } on DocumentFileException catch (e) {
      if (mounted) setState(() => _captureError = e.message);
    } catch (_) {
      if (mounted) setState(() => _captureError = 'That did not work. Try another way to add the CV.');
    } finally {
      if (mounted) setState(() => _capturing = false);
    }
  }

  bool get _hasPdf => _pages.any((p) => sniffContentType(p.bytes, p.name) == 'application/pdf');

  Future<void> _scan() => _run(() async {
        final pages = await _capture.scan();
        if (pages.isNotEmpty && mounted) setState(() => _pages..clear()..addAll(pages));
      });

  Future<void> _addImage(Future<CapturedFile?> Function() source) => _run(() async {
        final file = await source();
        if (file == null || !mounted) return;
        setState(() {
          if (_hasPdf) _pages.clear();
          _pages.add(file);
        });
      });

  Future<void> _chooseFile() => _run(() async {
        final file = await _capture.chooseFile();
        if (file == null || !mounted) return;
        final type = sniffContentType(file.bytes, file.name);
        if (type == null) {
          setState(() => _captureError = 'Only PDF, JPEG, PNG and HEIC files can be added.');
          return;
        }
        setState(() => _pages..clear()..add(file));
      });

  // ---------- review ----------

  Future<void> _save() async {
    if (_controller.busy || !(_formKey.currentState?.validate() ?? false)) return;
    final draft = _controller.draft!;
    final ok = await _controller.confirm(CaptureConfirm(
      captureKey: draft.captureKey.isEmpty ? null : draft.captureKey,
      fileName: draft.fileName.isEmpty ? null : draft.fileName,
      firstName: _first.text,
      lastName: _last.text,
      email: _email.text,
      phone: _phone.text,
      specialty: _specialty.text,
      note: _note.text,
      jobId: _jobId,
      existingCandidateId: _useExistingId,
    ));
    if (!ok && mounted) setState(() {});
  }

  String get _title => switch (_controller.phase) {
        CapturePhase.review || CapturePhase.saving => 'Check the details',
        CapturePhase.done => 'Candidate added',
        _ => 'Capture CV',
      };

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: _controller,
      builder: (context, _) => PopScope(
        canPop: !_controller.busy,
        child: Scaffold(
          appBar: AppBar(title: Text(_title)),
          body: switch (_controller.phase) {
            CapturePhase.capture || CapturePhase.preparing || CapturePhase.uploading => _captureStep(context),
            CapturePhase.review || CapturePhase.saving => _reviewStep(context),
            CapturePhase.done => _doneStep(context),
          },
        ),
      ),
    );
  }

  Widget _captureStep(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final reading = _controller.phase == CapturePhase.preparing || _controller.phase == CapturePhase.uploading;
    final disabled = _capturing || reading;
    final canScan = _capture.canScan;
    final canCamera = _capture.canUseCamera;
    Widget option({required Key key, required IconData icon, required String title, required String subtitle, required VoidCallback onTap, bool primary = false}) => Card(
          margin: const EdgeInsets.only(bottom: AppSpacing.sm),
          color: primary ? t.primarySoft : null,
          clipBehavior: Clip.antiAlias,
          child: ListTile(key: key, enabled: !disabled, minVerticalPadding: AppSpacing.md, leading: Icon(icon, color: t.accent), title: Text(title), subtitle: Text(subtitle), onTap: disabled ? null : onTap),
        );
    final error = _captureError ?? _controller.error;
    return ListView(
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
      children: [
        Text('Scan a paper CV', style: text.titleLarge),
        const SizedBox(height: 4),
        Text('Lay it flat in good light. We read the name and contact details for you to check.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
        const SizedBox(height: AppSpacing.lg),
        if (error != null) ...[
          _Notice(key: const Key('capture-error'), tone: StatusTone.danger, icon: Icons.error_outline_rounded, title: 'Could not read the CV', message: error),
          const SizedBox(height: AppSpacing.md),
        ],
        if (canScan) option(key: const Key('capture-scan'), icon: Icons.document_scanner_outlined, title: 'Scan CV', subtitle: 'Finds the edges and cleans up the page. Several pages become one PDF.', onTap: _scan, primary: true),
        if (canCamera) option(key: const Key('capture-photo'), icon: Icons.photo_camera_outlined, title: 'Take a photo', subtitle: 'Use the camera. You can add more pages.', onTap: () => _addImage(_capture.takePhoto), primary: !canScan),
        option(key: const Key('capture-library'), icon: Icons.photo_library_outlined, title: 'Choose from photos', subtitle: 'Pick a picture you already took.', onTap: () => _addImage(_capture.chooseImage), primary: !canScan && !canCamera),
        option(key: const Key('capture-file'), icon: Icons.attach_file_rounded, title: 'Choose a file', subtitle: 'A PDF or an image of the CV.', onTap: _chooseFile),
        if (_pages.isNotEmpty) ...[
          const SizedBox(height: AppSpacing.md),
          CapturedPagesStrip(key: const Key('capture-pages'), pages: _pages, onRemove: reading ? (_) {} : (i) => setState(() => _pages.removeAt(i))),
          const SizedBox(height: AppSpacing.lg),
          if (reading) ...[
            LinearProgressIndicator(
              key: const Key('capture-progress'),
              value: _controller.phase == CapturePhase.uploading ? _controller.progress : null,
              minHeight: 6,
              borderRadius: BorderRadius.circular(3),
            ),
            const SizedBox(height: AppSpacing.sm),
            Text(_controller.phase == CapturePhase.uploading ? 'Reading the CV...' : 'Getting the pages ready...', style: text.bodySmall?.copyWith(color: t.textMuted)),
          ] else
            LoadingButton(key: const Key('capture-read'), label: 'Read CV', icon: Icons.auto_awesome_outlined, onPressed: () => _controller.read(List.of(_pages))),
        ],
      ],
    );
  }

  Widget _reviewStep(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final draft = _controller.draft!;
    final saving = _controller.phase == CapturePhase.saving;
    final dup = _controller.duplicate;
    final usingExisting = _useExistingId != null && dup != null;
    final jobs = _jobs ?? const <RecruiterJob>[];
    final summary = _fromBadge
        ? 'From the badge you scanned'
        : [
      if (draft.yearsExperience != null) '${draft.yearsExperience} years of experience',
      draft.fileName,
    ].where((s) => s.isNotEmpty).join('  ·  ');
    return Form(
      key: _formKey,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
        children: [
          if (!draft.parsed && !_fromBadge)
            const _Notice(key: Key('capture-unparsed'), tone: StatusTone.warning, icon: Icons.info_outline_rounded, title: 'We could not read this CV', message: 'Fill the details in yourself. The scan is still kept as the resume.')
          else
            Text(_fromBadge ? 'This is what the badge says. Check it, then save.' : 'Here is what we read. Fix anything that is off before you save.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
          if (summary.isNotEmpty) Padding(padding: const EdgeInsets.only(top: 4), child: Text(summary, style: text.bodySmall?.copyWith(color: t.textFaint))),
          const SizedBox(height: AppSpacing.lg),
          if (_controller.error != null) ...[
            _Notice(key: const Key('capture-save-error'), tone: StatusTone.danger, icon: Icons.error_outline_rounded, title: 'Could not save', message: _controller.error!),
            const SizedBox(height: AppSpacing.md),
          ],
          if (dup != null) ...[
            _DuplicateNotice(
              duplicate: dup,
              using: usingExisting,
              enabled: !saving,
              onUse: () => setState(() => _useExistingId = dup.candidateId),
              onUndo: () => setState(() => _useExistingId = null),
              onOpen: () => context.push<void>(Routes.candidateCard(dup.candidateId)),
            ),
            const SizedBox(height: AppSpacing.lg),
          ],
          TextFormField(
            key: const Key('field-first'),
            controller: _first,
            enabled: !saving,
            textCapitalization: TextCapitalization.words,
            textInputAction: TextInputAction.next,
            decoration: const InputDecoration(labelText: 'First name'),
            validator: (v) => (v ?? '').trim().isEmpty ? 'Enter a first name.' : null,
          ),
          const SizedBox(height: AppSpacing.md),
          TextFormField(
            key: const Key('field-last'),
            controller: _last,
            enabled: !saving,
            textCapitalization: TextCapitalization.words,
            textInputAction: TextInputAction.next,
            decoration: const InputDecoration(labelText: 'Last name'),
            validator: (v) => (v ?? '').trim().isEmpty ? 'Enter a last name.' : null,
          ),
          const SizedBox(height: AppSpacing.md),
          TextFormField(
            key: const Key('field-email'),
            controller: _email,
            enabled: !saving,
            keyboardType: TextInputType.emailAddress,
            textInputAction: TextInputAction.next,
            decoration: const InputDecoration(labelText: 'Email'),
            validator: (v) {
              final value = (v ?? '').trim();
              if (value.isEmpty) return null;
              return RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$').hasMatch(value) ? null : 'Enter a valid email.';
            },
          ),
          const SizedBox(height: AppSpacing.md),
          TextFormField(
            key: const Key('field-phone'),
            controller: _phone,
            enabled: !saving,
            keyboardType: TextInputType.phone,
            textInputAction: TextInputAction.next,
            decoration: const InputDecoration(labelText: 'Phone'),
          ),
          const SizedBox(height: AppSpacing.md),
          TextFormField(
            key: const Key('field-specialty'),
            controller: _specialty,
            enabled: !saving,
            textCapitalization: TextCapitalization.words,
            textInputAction: TextInputAction.next,
            decoration: const InputDecoration(labelText: 'Specialty', helperText: 'Saved as a tag on the candidate.'),
          ),
          const SizedBox(height: AppSpacing.md),
          if (jobs.isNotEmpty) ...[
            DropdownButtonFormField<String?>(
              key: const Key('field-job'),
              initialValue: _jobId,
              isExpanded: true,
              decoration: const InputDecoration(labelText: 'Add to a job (optional)'),
              items: [
                const DropdownMenuItem<String?>(value: null, child: Text('No job')),
                for (final j in jobs) DropdownMenuItem<String?>(value: j.jobId, child: Text(j.title, overflow: TextOverflow.ellipsis)),
              ],
              onChanged: saving ? null : (v) => setState(() => _jobId = v),
            ),
            const SizedBox(height: AppSpacing.md),
          ],
          TextFormField(
            key: const Key('field-note'),
            controller: _note,
            enabled: !saving,
            maxLines: 3,
            maxLength: 1000,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(labelText: 'Where you met (optional)', hintText: 'Nurse expo, Dallas'),
          ),
          const SizedBox(height: AppSpacing.lg),
          LoadingButton(
            key: const Key('capture-save'),
            label: usingExisting ? 'Use ${dup.fullName}' : (_jobId == null ? 'Create candidate' : 'Create and add to job'),
            loading: saving,
            onPressed: _save,
          ),
          const SizedBox(height: AppSpacing.sm),
          if (!_fromBadge) TextButton(key: const Key('capture-rescan'), onPressed: saving ? null : _controller.rescan, child: const Text('Scan the CV again')),
        ],
      ),
    );
  }

  Widget _doneStep(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final r = _controller.result!;
    final message = [
      r.candidateCreated ? (_fromBadge ? '${r.fullName} is now a candidate.' : '${r.fullName} is now a candidate with the scan as their resume.') : '${r.fullName} was already a candidate. Their details were not changed.',
      if (r.applicationId != null) (r.alreadyApplied ? 'They already had a live application for that job.' : 'They were added to the job.'),
    ].join(' ');
    return ListView(
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.xl, AppSpacing.gutter, AppSpacing.xxl),
      children: [
        _Notice(key: const Key('capture-done'), tone: StatusTone.success, icon: Icons.check_circle_outline_rounded, title: r.candidateCreated ? 'Candidate added' : 'Candidate found', message: message),
        const SizedBox(height: AppSpacing.xl),
        FilledButton(key: const Key('capture-open'), onPressed: () => context.pushReplacement(Routes.candidateCard(r.candidateId)), child: const Text('Open candidate')),
        const SizedBox(height: AppSpacing.sm),
        if (_fromBadge)
          OutlinedButton(key: const Key('capture-back-to-scan'), onPressed: () => context.pop(), child: const Text('Back to scanning'))
        else
          OutlinedButton(
          key: const Key('capture-another'),
          onPressed: () {
            setState(() {
              _pages.clear();
              _jobId = null;
              _useExistingId = null;
              for (final c in [_first, _last, _email, _phone, _specialty, _note]) {
                c.clear();
              }
            });
            _controller.reset();
          },
          child: const Text('Capture another CV'),
        ),
        const SizedBox(height: AppSpacing.lg),
        Text('The candidate shows up in the Candidates tab.', style: text.bodySmall?.copyWith(color: t.textFaint)),
      ],
    );
  }
}

class _DuplicateNotice extends StatelessWidget {
  const _DuplicateNotice({required this.duplicate, required this.using, required this.enabled, required this.onUse, required this.onUndo, required this.onOpen});

  final CaptureDuplicate duplicate;
  final bool using;
  final bool enabled;
  final VoidCallback onUse;
  final VoidCallback onUndo;
  final VoidCallback onOpen;

  @override
  Widget build(BuildContext context) {
    return _Notice(
      key: const Key('capture-duplicate'),
      tone: using ? StatusTone.brand : StatusTone.warning,
      icon: Icons.people_alt_outlined,
      title: using ? 'Using ${duplicate.fullName}' : 'Already a candidate',
      message: using
          ? 'This CV goes to the candidate you already have. Their details are not changed.'
          : '${duplicate.fullName} already has this email. Use them, or change the email to add someone new.',
      child: Wrap(
        spacing: AppSpacing.sm,
        runSpacing: AppSpacing.sm,
        children: [
          if (using)
            OutlinedButton(key: const Key('duplicate-undo'), onPressed: enabled ? onUndo : null, child: const Text('Undo'))
          else
            FilledButton(key: const Key('duplicate-use'), onPressed: enabled ? onUse : null, child: const Text('Use this candidate')),
          OutlinedButton(key: const Key('duplicate-open'), onPressed: enabled ? onOpen : null, child: const Text('View them')),
        ],
      ),
    );
  }
}

/// A tinted card with an icon, a title and a message (the candidate side's `NoticeCard` lives in
/// candidate/, which this side may not import).
class _Notice extends StatelessWidget {
  const _Notice({super.key, required this.tone, required this.icon, required this.title, required this.message, this.child});

  final StatusTone tone;
  final IconData icon;
  final String title;
  final String message;
  final Widget? child;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final c = tone.colors(t);
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(AppSpacing.lg),
      decoration: BoxDecoration(color: c.background, borderRadius: AppRadius.lgAll),
      child: Semantics(
        container: true,
        liveRegion: true,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Icon(icon, color: c.foreground),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(title, style: text.titleSmall?.copyWith(color: c.foreground)),
                      const SizedBox(height: 2),
                      Text(message, style: text.bodyMedium?.copyWith(color: t.text)),
                    ],
                  ),
                ),
              ],
            ),
            if (child != null) ...[const SizedBox(height: AppSpacing.md), child!],
          ],
        ),
      ),
    );
  }
}
