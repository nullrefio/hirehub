import 'dart:typed_data';

import '../api/form_payload.dart';

/// A file ready to upload: the bytes the server stores (already compressed) with its name and type.
class UploadFile {
  const UploadFile({required this.fileName, required this.contentType, required this.bytes});

  final String fileName;
  final String contentType;
  final Uint8List bytes;

  FormFile toForm() => FormFile(field: 'file', fileName: fileName, contentType: contentType, bytes: bytes);
}
