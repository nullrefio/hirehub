import 'dart:convert';
import 'dart:typed_data';

import 'package:http/http.dart' as http;

/// The file part of a [FormPayload].
class FormFile {
  const FormFile({required this.field, required this.fileName, required this.contentType, required this.bytes});

  final String field;
  final String fileName;
  final String contentType;
  final Uint8List bytes;
}

/// A `multipart/form-data` body: plain fields plus at most one file. Built in memory (the app
/// only sends compressed documents of at most 15 MB), so a request that must be repeated after a
/// token refresh can send the very same bytes again.
class FormPayload {
  const FormPayload({this.fields = const {}, this.file});

  final Map<String, String> fields;
  final FormFile? file;

  /// The encoded body for [boundary].
  Uint8List encode(String boundary) {
    final out = BytesBuilder(copy: false);
    void text(String s) => out.add(utf8.encode(s));
    for (final e in fields.entries) {
      text('--$boundary\r\nContent-Disposition: form-data; name="${_quote(e.key)}"\r\n\r\n${e.value}\r\n');
    }
    final f = file;
    if (f != null) {
      text('--$boundary\r\nContent-Disposition: form-data; name="${_quote(f.field)}"; filename="${_quote(f.fileName)}"\r\nContent-Type: ${f.contentType}\r\n\r\n');
      out.add(f.bytes);
      text('\r\n');
    }
    text('--$boundary--\r\n');
    return out.takeBytes();
  }

  static String _quote(String s) => s.replaceAll('"', '%22').replaceAll('\r', '').replaceAll('\n', '');
}

/// Reports how much of a request body has been handed to the network, as a fraction from 0 to 1.
typedef UploadProgress = void Function(double fraction);

/// A request whose body is streamed in chunks as the connection takes them (so the progress is
/// the real pace of the upload, not of a buffer).
class ProgressRequest extends http.BaseRequest {
  ProgressRequest(super.method, super.url, this._body, this._onProgress) {
    contentLength = _body.length;
  }

  static const chunkSize = 32 * 1024;

  final Uint8List _body;
  final UploadProgress? _onProgress;

  @override
  http.ByteStream finalize() {
    super.finalize();
    return http.ByteStream(_chunks());
  }

  Stream<List<int>> _chunks() async* {
    final total = _body.length;
    _onProgress?.call(0);
    for (var start = 0; start < total; start += chunkSize) {
      final end = start + chunkSize < total ? start + chunkSize : total;
      yield Uint8List.sublistView(_body, start, end);
      _onProgress?.call(end / total);
    }
  }
}
