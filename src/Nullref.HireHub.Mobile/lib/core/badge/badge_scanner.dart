import 'package:flutter/material.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

/// Why the camera cannot scan: the person refused camera access, or the device has no usable camera (or the plugin is missing).
enum ScannerIssue { permissionDenied, unavailable }

/// The camera view behind "Scan badge". It reads QR codes and reports the text of each one; when the camera cannot be used it reports
/// the [ScannerIssue] once and the screen offers manual entry instead. Tests pass a fake that draws buttons.
abstract class BadgeScanner {
  const BadgeScanner();

  Widget build(BuildContext context, {required ValueChanged<String> onCode, required ValueChanged<ScannerIssue> onIssue});
}

/// The real scanner: `mobile_scanner`, QR codes only. The plugin asks for the camera permission itself on the first start (the permission
/// strings are in the Android manifest and Info.plist); a refusal or a device without a camera arrives as an error that becomes a [ScannerIssue].
class PlatformBadgeScanner extends BadgeScanner {
  const PlatformBadgeScanner();

  @override
  Widget build(BuildContext context, {required ValueChanged<String> onCode, required ValueChanged<ScannerIssue> onIssue}) =>
      _PlatformScannerView(onCode: onCode, onIssue: onIssue);
}

class _PlatformScannerView extends StatefulWidget {
  const _PlatformScannerView({required this.onCode, required this.onIssue});

  final ValueChanged<String> onCode;
  final ValueChanged<ScannerIssue> onIssue;

  @override
  State<_PlatformScannerView> createState() => _PlatformScannerViewState();
}

class _PlatformScannerViewState extends State<_PlatformScannerView> {
  late final MobileScannerController _controller = MobileScannerController(formats: const [BarcodeFormat.qrCode], detectionSpeed: DetectionSpeed.noDuplicates);
  bool _reported = false;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  void _report(MobileScannerException error) {
    if (_reported) return;
    _reported = true;
    final issue = error.errorCode == MobileScannerErrorCode.permissionDenied ? ScannerIssue.permissionDenied : ScannerIssue.unavailable;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) widget.onIssue(issue);
    });
  }

  @override
  Widget build(BuildContext context) {
    return MobileScanner(
      controller: _controller,
      onDetect: (capture) {
        for (final barcode in capture.barcodes) {
          final value = barcode.rawValue;
          if (value != null && value.isNotEmpty) {
            widget.onCode(value);
            return;
          }
        }
      },
      errorBuilder: (context, error) {
        _report(error);
        return const SizedBox.shrink();
      },
    );
  }
}
