import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import 'package:provider/provider.dart';

import '../../app/theme/app_tokens.dart';
import '../../app/theme/status_tones.dart';
import '../../core/util/load_status.dart';
import '../../core/widgets/loading_button.dart';
import '../../core/widgets/state_views.dart';
import '../models/credential_models.dart';
import '../services/credential_api.dart';
import '../services/credentials_controller.dart';
import '../../core/documents/document_capture.dart';
import '../../core/documents/document_files.dart';
import '../../core/widgets/captured_pages_strip.dart';
import '../services/load_controller.dart';
import '../widgets/candidate_widgets.dart';

enum _Step { type, capture, details }

/// Adds a document (pick the type, capture it, fill in the details, upload) or edits one
/// ([credentialId] set: details, and optionally a new file). Pops with the saved [Credential].
class CandidateCredentialFormScreen extends StatefulWidget {
  const CandidateCredentialFormScreen({super.key, this.credentialId, this.startWithFile = false, this.initialTypeId});

  /// The document being edited, or null to add a new one.
  final String? credentialId;

  /// Edit mode only: open on the capture step (the "Replace file" button of the detail screen).
  final bool startWithFile;

  /// Add mode only: the type to start with (tapped on a job's checklist), skipping the type picker.
  final String? initialTypeId;

  @override
  State<CandidateCredentialFormScreen> createState() => _CandidateCredentialFormScreenState();
}

class _CandidateCredentialFormScreenState extends State<CandidateCredentialFormScreen> {
  late final CredentialApi _api = context.read<CredentialApi>();
  late final DocumentCapture _capture = context.read<DocumentCapture>();
  late final CredentialSaveController _save = CredentialSaveController(api: _api, preparer: context.read<DocumentPreparer>());
  late final LoadController<List<CredentialType>> _types = LoadController(_api.types)..load();
  LoadController<Credential>? _existing;

  _Step _step = _Step.type;
  CredentialType? _type;
  Credential? _credential;
  bool _prepared = false;

  final List<CapturedFile> _pages = [];
  bool _capturing = false;
  String? _captureError;
  String _query = '';

  final _number = TextEditingController();
  final _state = TextEditingController();
  DateTime? _issued;
  DateTime? _expires;
  Map<String, String> _errors = {};

  bool get _editing => widget.credentialId != null;

  @override
  void initState() {
    super.initState();
    if (_editing) {
      _existing = LoadController(() => _api.credential(widget.credentialId!))..load();
      _existing!.addListener(_onExisting);
      _types.addListener(_onExisting);
    } else if (widget.initialTypeId != null) {
      _types.addListener(_onInitialType);
    }
  }

  /// Add mode with a preselected type: once the types are in, jump to the capture step (Back returns to the picker).
  void _onInitialType() {
    if (_type != null || _types.status != LoadStatus.ready) return;
    _types.removeListener(_onInitialType);
    final matches = _types.data!.where((x) => x.id == widget.initialTypeId);
    if (matches.isEmpty || !mounted) return;
    setState(() {
      _type = matches.first;
      _step = _Step.capture;
    });
  }

  /// Edit mode: once the document and the type list are in, pre-fill the form.
  void _onExisting() {
    if (_prepared || _existing?.status != LoadStatus.ready || _types.status != LoadStatus.ready) return;
    final c = _existing!.data!;
    final matches = _types.data!.where((x) => x.id == c.credentialTypeId);
    _prepared = true;
    setState(() {
      _credential = c;
      _type = matches.isEmpty ? null : matches.first;
      _number.text = c.number ?? '';
      _state.text = c.issuingState ?? '';
      _issued = c.issuedOn;
      _expires = c.expiresOn;
      _step = widget.startWithFile ? _Step.capture : _Step.details;
    });
  }

  @override
  void dispose() {
    _existing?.dispose();
    _types.dispose();
    _save.dispose();
    _number.dispose();
    _state.dispose();
    super.dispose();
  }

  // ---------- navigation ----------

  bool get _atFirstStep => _editing ? (_step == _Step.details || !_prepared) : _step == _Step.type;

  void _back() {
    if (_save.busy) return;
    setState(() {
      switch (_step) {
        case _Step.details:
          _step = _Step.capture;
        case _Step.capture:
          if (_editing) {
            _pages.clear();
            _step = _Step.details;
          } else {
            _step = _Step.type;
          }
        case _Step.type:
          break;
      }
    });
  }

  String get _title => switch (_step) {
        _Step.type => 'Add a document',
        _Step.capture => _type?.name ?? 'Add a document',
        _Step.details => _editing ? 'Edit details' : 'Document details',
      };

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
      if (mounted) setState(() => _captureError = 'That did not work. Try another way to add the document.');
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
        if (sniffContentType(file.bytes, file.name) == null) {
          setState(() => _captureError = 'Only PDF, JPEG, PNG and HEIC files can be added.');
          return;
        }
        setState(() => _pages..clear()..add(file));
      });

  // ---------- details ----------

  Future<void> _pickDate({required bool expiry}) async {
    final now = DateTime.now();
    final current = expiry ? _expires : _issued;
    final picked = await showDatePicker(
      context: context,
      initialDate: current ?? (expiry ? now.add(const Duration(days: 365)) : now),
      firstDate: DateTime(expiry ? 1990 : 1930),
      lastDate: expiry ? DateTime(2100, 12, 31) : now.add(const Duration(days: 1)),
      helpText: expiry ? 'Expiry date' : 'Issue date',
    );
    if (picked == null || !mounted) return;
    setState(() {
      if (expiry) {
        _expires = DateTime(picked.year, picked.month, picked.day);
      } else {
        _issued = DateTime(picked.year, picked.month, picked.day);
      }
      _errors = {..._errors}..remove(expiry ? 'expires' : 'issued');
    });
  }

  Map<String, String> _validate() {
    final type = _type;
    final errors = <String, String>{};
    if (type != null) {
      if (type.requiresNumber && _number.text.trim().isEmpty) errors['number'] = 'Enter the number on the document.';
      if (type.requiresIssuingState && _state.text.trim().isEmpty) errors['state'] = 'Enter the state that issued it.';
      if (type.requiresExpiry && _expires == null) errors['expires'] = 'Choose the expiry date.';
    }
    if (_issued != null && _expires != null && _expires!.isBefore(_issued!)) errors['expires'] = 'The expiry date cannot be before the issue date.';
    if (!_editing && _pages.isEmpty) errors['file'] = 'Add the document first.';
    return errors;
  }

  CredentialDetails _details() => CredentialDetails(number: _number.text, issuingState: _state.text, issuedOn: _issued, expiresOn: _expires);

  Future<void> _submit() async {
    final errors = _validate();
    setState(() => _errors = errors);
    if (errors.isNotEmpty) return;
    final Credential? saved;
    if (_editing) {
      saved = await _save.update(credential: _credential!, details: _details(), pages: _pages.isEmpty ? null : List.of(_pages));
    } else {
      saved = await _save.create(type: _type!, details: _details(), pages: List.of(_pages));
    }
    if (saved != null && mounted) context.pop(saved);
  }

  // ---------- build ----------

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: Listenable.merge([_save, _types, ?_existing]),
      builder: (context, _) {
        return PopScope(
          canPop: _atFirstStep && !_save.busy,
          onPopInvokedWithResult: (didPop, _) {
            if (!didPop) _back();
          },
          child: Scaffold(
            appBar: AppBar(
              title: Text(_title),
              leading: BackButton(onPressed: () => _atFirstStep ? (_save.busy ? null : context.pop()) : _back()),
            ),
            body: _body(),
          ),
        );
      },
    );
  }

  Widget _body() {
    if (_types.status == LoadStatus.loading || (_editing && _existing!.status == LoadStatus.loading)) return const SkeletonList(count: 4);
    if (_types.status == LoadStatus.error) return ErrorState(message: _types.error ?? 'We could not load the document types.', onRetry: _types.load);
    if (_editing && _existing!.status == LoadStatus.error) {
      return ErrorState(message: _existing!.error ?? 'We could not load this document.', onRetry: _existing!.load);
    }
    return switch (_step) {
      _Step.type => _typeStep(),
      _Step.capture => _captureStep(),
      _Step.details => _detailsStep(),
    };
  }

  // ---- step 1: type ----

  Widget _typeStep() {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final q = _query.trim().toLowerCase();
    final all = _types.data!.where((x) => q.isEmpty || x.name.toLowerCase().contains(q) || (x.description ?? '').toLowerCase().contains(q)).toList();
    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.sm),
          child: TextField(
            key: const Key('type-search'),
            onChanged: (v) => setState(() => _query = v),
            textInputAction: TextInputAction.search,
            decoration: const InputDecoration(prefixIcon: Icon(Icons.search_rounded), labelText: 'Search document types'),
          ),
        ),
        Expanded(
          child: all.isEmpty
              ? const EmptyState(icon: Icons.search_off_rounded, title: 'No matching document type', message: 'Try a shorter word, or pick "Other".')
              : ListView(
                  padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, 0, AppSpacing.gutter, AppSpacing.xxl),
                  children: [
                    for (final category in CredentialCategory.values)
                      if (all.any((x) => x.category == category)) ...[
                        SectionTitle(category.title),
                        for (final type in all.where((x) => x.category == category))
                          Card(
                            margin: const EdgeInsets.only(bottom: AppSpacing.sm),
                            clipBehavior: Clip.antiAlias,
                            child: ListTile(
                              key: Key('type-${type.id}'),
                              minVerticalPadding: AppSpacing.md,
                              title: Text(type.name),
                              subtitle: (type.description ?? '').isEmpty ? null : Text(type.description!, style: text.bodySmall?.copyWith(color: t.textMuted)),
                              trailing: const Icon(Icons.chevron_right_rounded),
                              onTap: () => setState(() {
                                _type = type;
                                _errors = {};
                                _step = _Step.capture;
                              }),
                            ),
                          ),
                      ],
                  ],
                ),
        ),
      ],
    );
  }

  // ---- step 2: capture ----

  Widget _captureStep() {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final canScan = _capture.canScan;
    final canCamera = _capture.canUseCamera;
    Widget option({required Key key, required IconData icon, required String title, required String subtitle, required VoidCallback onTap, bool primary = false}) => Card(
          margin: const EdgeInsets.only(bottom: AppSpacing.sm),
          color: primary ? t.primarySoft : null,
          clipBehavior: Clip.antiAlias,
          child: ListTile(
            key: key,
            enabled: !_capturing,
            minVerticalPadding: AppSpacing.md,
            leading: Icon(icon, color: t.accent),
            title: Text(title),
            subtitle: Text(subtitle),
            onTap: _capturing ? null : onTap,
          ),
        );
    return ListView(
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
      children: [
        Text(_editing ? 'Choose the new file' : 'Add your ${_type?.name ?? 'document'}', style: text.titleLarge),
        const SizedBox(height: 4),
        Text('Lay it flat in good light so every word can be read.', style: text.bodyMedium?.copyWith(color: t.textMuted)),
        const SizedBox(height: AppSpacing.lg),
        if (_captureError != null) ...[
          NoticeCard(key: const Key('capture-error'), icon: Icons.error_outline_rounded, tone: StatusTone.danger, title: 'Could not add it', message: _captureError!),
          const SizedBox(height: AppSpacing.md),
        ],
        if (canScan) option(key: const Key('capture-scan'), icon: Icons.document_scanner_outlined, title: 'Scan document', subtitle: 'Finds the edges and cleans up the page. Several pages become one PDF.', onTap: _scan, primary: true),
        if (canCamera) option(key: const Key('capture-photo'), icon: Icons.photo_camera_outlined, title: 'Take a photo', subtitle: 'Use the camera. You can add more pages.', onTap: () => _addImage(_capture.takePhoto), primary: !canScan),
        option(key: const Key('capture-library'), icon: Icons.photo_library_outlined, title: 'Choose from photos', subtitle: 'Pick a picture you already took.', onTap: () => _addImage(_capture.chooseImage), primary: !canScan && !canCamera),
        option(key: const Key('capture-file'), icon: Icons.attach_file_rounded, title: 'Choose a file', subtitle: 'A PDF or an image, up to 15 MB.', onTap: _chooseFile),
        if (_capturing) const Padding(padding: EdgeInsets.symmetric(vertical: AppSpacing.md), child: Center(child: CircularProgressIndicator())),
        if (_pages.isNotEmpty) ...[
          SectionTitle(_pages.length == 1 ? 'Ready' : '${_pages.length} pages ready'),
          CapturedPagesStrip(pages: _pages, onRemove: (i) => setState(() => _pages.removeAt(i))),
          const SizedBox(height: AppSpacing.lg),
          FilledButton(key: const Key('capture-next'), onPressed: _capturing ? null : () => setState(() => _step = _Step.details), child: const Text('Continue')),
        ] else if (_editing) ...[
          const SizedBox(height: AppSpacing.md),
          TextButton(key: const Key('keep-file'), onPressed: () => setState(() => _step = _Step.details), child: const Text('Keep the current file')),
        ],
      ],
    );
  }

  // ---- step 3: details ----

  Widget _detailsStep() {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final type = _type;
    final busy = _save.busy;
    final fraction = _save.progress;
    final requiresNumber = type?.requiresNumber ?? false;
    final requiresState = type?.requiresIssuingState ?? false;
    final requiresExpiry = type?.requiresExpiry ?? false;
    final c = _credential;
    return ListView(
      padding: const EdgeInsets.fromLTRB(AppSpacing.gutter, AppSpacing.sm, AppSpacing.gutter, AppSpacing.xxl),
      children: [
        if (type != null) Text(type.name, style: text.titleLarge),
        const SizedBox(height: AppSpacing.md),
        _FileSummary(
          pages: _pages,
          currentName: _pages.isEmpty ? c?.fileName : null,
          error: _errors['file'],
          onChange: busy ? null : () => setState(() => _step = _Step.capture),
        ),
        const SizedBox(height: AppSpacing.lg),
        TextField(
          key: const Key('field-number'),
          controller: _number,
          enabled: !busy,
          textInputAction: TextInputAction.next,
          maxLength: 100,
          decoration: InputDecoration(labelText: requiresNumber ? 'Number' : 'Number (optional)', hintText: 'As printed on the document', errorText: _errors['number'], counterText: ''),
          onChanged: (_) => _errors.remove('number'),
        ),
        const SizedBox(height: AppSpacing.md),
        TextField(
          key: const Key('field-state'),
          controller: _state,
          enabled: !busy,
          textInputAction: TextInputAction.done,
          maxLength: 60,
          textCapitalization: TextCapitalization.characters,
          decoration: InputDecoration(labelText: requiresState ? 'Issued by (state)' : 'Issued by (optional)', hintText: 'For example TX', errorText: _errors['state'], counterText: ''),
          onChanged: (_) => _errors.remove('state'),
        ),
        const SizedBox(height: AppSpacing.md),
        _DateField(key: const Key('field-issued'), label: 'Issue date (optional)', value: _issued, enabled: !busy, onTap: () => _pickDate(expiry: false), onClear: () => setState(() => _issued = null), error: _errors['issued']),
        const SizedBox(height: AppSpacing.md),
        _DateField(
          key: const Key('field-expires'),
          label: requiresExpiry ? 'Expiry date' : 'Expiry date (optional)',
          value: _expires,
          enabled: !busy,
          onTap: () => _pickDate(expiry: true),
          onClear: () => setState(() => _expires = null),
          error: _errors['expires'],
          helper: requiresExpiry ? null : 'Leave empty if it does not expire.',
        ),
        if (_expires != null && _expires!.isBefore(DateTime.now().subtract(const Duration(days: 1))))
          Padding(
            padding: const EdgeInsets.only(top: AppSpacing.sm),
            child: Text('That date has passed, so this will show as expired.', style: text.bodySmall?.copyWith(color: t.warning)),
          ),
        const SizedBox(height: AppSpacing.xl),
        if (_save.error != null) ...[
          NoticeCard(key: const Key('save-error'), icon: Icons.error_outline_rounded, tone: StatusTone.danger, title: 'It was not saved', message: _save.error!),
          const SizedBox(height: AppSpacing.md),
        ],
        if (busy) ...[
          Semantics(
            liveRegion: true,
            label: _save.phase == SavePhase.preparing ? 'Preparing the file' : 'Uploading, ${(fraction * 100).round()} percent',
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                LinearProgressIndicator(key: const Key('upload-progress'), value: _save.phase == SavePhase.uploading ? fraction : null, minHeight: 6, borderRadius: BorderRadius.circular(3)),
                const SizedBox(height: AppSpacing.sm),
                Text(_save.phase == SavePhase.preparing ? 'Preparing the file…' : 'Uploading… ${(fraction * 100).round()}%', style: text.bodySmall?.copyWith(color: t.textMuted)),
              ],
            ),
          ),
          const SizedBox(height: AppSpacing.md),
        ],
        LoadingButton(key: const Key('submit-document'), label: _editing ? 'Save changes' : 'Upload document', icon: Icons.cloud_upload_outlined, loading: busy, onPressed: _submit),
        if (_editing && _credential != null && _credential!.status != CredentialStatus.submitted)
          Padding(
            padding: const EdgeInsets.only(top: AppSpacing.md),
            child: Text('Saving sends it back to your agency to be checked again.', style: text.bodySmall?.copyWith(color: t.textMuted), textAlign: TextAlign.center),
          ),
      ],
    );
  }
}

/// What will be uploaded: the captured pages, or the current file when only the details change.
class _FileSummary extends StatelessWidget {
  const _FileSummary({required this.pages, required this.currentName, required this.error, required this.onChange});

  final List<CapturedFile> pages;
  final String? currentName;
  final String? error;
  final VoidCallback? onChange;

  @override
  Widget build(BuildContext context) {
    final t = context.tokens;
    final text = Theme.of(context).textTheme;
    final String label;
    if (pages.isEmpty) {
      label = currentName == null ? 'No file yet' : currentName!;
    } else if (pages.length == 1) {
      label = pages.single.name;
    } else {
      label = '${pages.length} pages, saved as one PDF';
    }
    return Container(
      key: const Key('file-summary'),
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(color: t.bgElevated, borderRadius: BorderRadius.circular(AppRadius.md), border: Border.all(color: error == null ? t.border : t.danger)),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(Icons.insert_drive_file_outlined, color: t.accent),
              const SizedBox(width: AppSpacing.md),
              Expanded(child: Text(label, style: text.bodyMedium, maxLines: 2, overflow: TextOverflow.ellipsis)),
              TextButton(key: const Key('change-file'), onPressed: onChange, child: Text(pages.isEmpty && currentName != null ? 'Replace' : 'Change')),
            ],
          ),
          if (error != null) Text(error!, style: text.bodySmall?.copyWith(color: t.danger)),
        ],
      ),
    );
  }
}

/// A read-only field that opens the date picker, with a clear button when it has a value.
class _DateField extends StatelessWidget {
  const _DateField({super.key, required this.label, required this.value, required this.enabled, required this.onTap, required this.onClear, this.error, this.helper});

  final String label;
  final DateTime? value;
  final bool enabled;
  final VoidCallback onTap;
  final VoidCallback onClear;
  final String? error;
  final String? helper;

  @override
  Widget build(BuildContext context) {
    final shown = value == null ? '' : DateFormat.yMMMd().format(value!);
    return Semantics(
      button: true,
      label: '$label, ${shown.isEmpty ? 'not set' : shown}',
      excludeSemantics: true,
      onTap: enabled ? onTap : null,
      child: InkWell(
        onTap: enabled ? onTap : null,
        borderRadius: BorderRadius.circular(AppRadius.md),
        child: InputDecorator(
          decoration: InputDecoration(
            labelText: label,
            errorText: error,
            helperText: helper,
            suffixIcon: value == null
                ? const Icon(Icons.calendar_today_outlined)
                : IconButton(tooltip: 'Clear', icon: const Icon(Icons.close_rounded), onPressed: enabled ? onClear : null),
          ),
          child: Text(shown.isEmpty ? ' ' : shown),
        ),
      ),
    );
  }
}

