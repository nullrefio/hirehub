import 'dart:async';

import '../models/candidate_models.dart';
import 'candidate_api.dart';
import 'load_controller.dart';

/// "My QR": loads the code and asks again shortly before it expires, so a QR left open on screen at an event keeps working (the server
/// hands back the same code while it has more than an hour left and a fresh one after that).
class MyQrController extends LoadController<CandidateQr> {
  MyQrController(CandidateApi api, {DateTime Function()? clock})
      : _clock = clock ?? DateTime.now,
        super(api.myQr);

  final DateTime Function() _clock;
  Timer? _renew;

  @override
  Future<void> load() async {
    await super.load();
    _renew?.cancel();
    final expires = data?.expiresAt;
    if (expires == null || disposed) return;
    // 70 minutes before it expires the server will make a new one; never sooner than a minute from now.
    var wait = expires.difference(_clock()) - const Duration(minutes: 70);
    if (wait < const Duration(minutes: 1)) wait = const Duration(minutes: 1);
    _renew = Timer(wait, load);
  }

  @override
  void dispose() {
    _renew?.cancel();
    super.dispose();
  }
}
