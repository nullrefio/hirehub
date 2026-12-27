import 'package:flutter/material.dart';

/// A short confirmation.
void showInfo(BuildContext context, String message) {
  final messenger = ScaffoldMessenger.maybeOf(context);
  messenger
    ?..clearSnackBars()
    ..showSnackBar(SnackBar(content: Text(message), duration: const Duration(seconds: 3)));
}

/// A failed write: the reason and a Retry action (MOBILE-APP-PLAN.md 9: optimistic with rollback).
void showRetry(BuildContext context, String message, VoidCallback onRetry) {
  final messenger = ScaffoldMessenger.maybeOf(context);
  messenger
    ?..clearSnackBars()
    ..showSnackBar(
      SnackBar(
        key: const Key('retry-snackbar'),
        content: Text(message),
        duration: const Duration(seconds: 8),
        action: SnackBarAction(label: 'Retry', onPressed: onRetry),
      ),
    );
}
