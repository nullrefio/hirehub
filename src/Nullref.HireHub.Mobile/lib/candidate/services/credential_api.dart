import 'dart:typed_data';

import '../../core/api/api_client.dart';
import '../../core/api/form_payload.dart';
import '../../core/documents/upload_file.dart';
import '../models/credential_models.dart';

Map<String, dynamic> _map(dynamic json) => json as Map<String, dynamic>;

List<T> _items<T>(dynamic json, T Function(Map<String, dynamic>) map) =>
    [for (final i in (_map(json)['items'] as List<dynamic>? ?? const [])) map(i as Map<String, dynamic>)];

/// The details of a document as the form collects them.
class CredentialDetails {
  const CredentialDetails({this.number, this.issuingState, this.issuedOn, this.expiresOn});

  final String? number;
  final String? issuingState;
  final DateTime? issuedOn;
  final DateTime? expiresOn;

  /// `yyyy-MM-dd`, the wire format of a calendar date.
  static String dateWire(DateTime d) =>
      '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

  Map<String, String> toFields() => {
        if (number != null && number!.trim().isNotEmpty) 'number': number!.trim(),
        if (issuingState != null && issuingState!.trim().isNotEmpty) 'issuingState': issuingState!.trim(),
        if (issuedOn != null) 'issuedOn': dateWire(issuedOn!),
        if (expiresOn != null) 'expiresOn': dateWire(expiresOn!),
      };
}

/// The `candidate/credential*` endpoints of the MobileApi (openapi-v1.json). Hand-written like the rest.
class CredentialApi {
  CredentialApi(this._api);

  final ApiClient _api;

  Future<List<CredentialType>> types() async => _items(await _api.get('candidate/credential-types'), CredentialType.fromJson);

  Future<List<Credential>> credentials() async => _items(await _api.get('candidate/credentials'), Credential.fromJson);

  Future<Credential> credential(String id) async =>
      Credential.fromJson(_map(await _api.get('candidate/credentials/${Uri.encodeComponent(id)}')));

  Future<Credential> create({
    required String typeId,
    required CredentialDetails details,
    required UploadFile file,
    UploadProgress? onProgress,
  }) async =>
      Credential.fromJson(
        _map(await _api.postForm(
          'candidate/credentials',
          FormPayload(fields: {'credentialTypeId': typeId, ...details.toFields()}, file: file.toForm()),
          onProgress: onProgress,
        )),
      );

  /// Changes the details and, when [file] is given, replaces the file. Any change sends the
  /// document back to "Submitted" for review.
  Future<Credential> update(String id, {required CredentialDetails details, UploadFile? file, UploadProgress? onProgress}) async =>
      Credential.fromJson(
        _map(await _api.putForm(
          'candidate/credentials/${Uri.encodeComponent(id)}',
          FormPayload(fields: details.toFields(), file: file?.toForm()),
          onProgress: onProgress,
        )),
      );

  Future<void> delete(String id) async {
    await _api.delete('candidate/credentials/${Uri.encodeComponent(id)}');
  }

  /// The stored file; only ever fetched through the authenticated route.
  Future<Uint8List> file(String id) async => Uint8List.fromList(await _api.getBytes('candidate/credentials/${Uri.encodeComponent(id)}/file'));
}
