import '../../core/models/auth_models.dart';

/// Names of `PermissionConstants` the recruiter UI looks at (the server enforces them all).
abstract final class RecruiterPermissions {
  static const viewKanbanBoard = 'ViewKanbanBoard';
  static const moveTicketStage = 'MoveTicketStage';
  static const viewCandidates = 'ViewCandidates';
  static const editCandidates = 'EditCandidates';
}

/// Hiring-manager mode (MOBILE-APP-PLAN.md 5.3): a staff user with neither `ViewKanbanBoard` nor
/// `MoveTicketStage` gets the short "review, score, approve" shell. Driven by the permission list
/// returned at sign-in, so no separate role type is needed.
bool isHiringManagerMode(StaffProfile? profile) =>
    profile != null && !profile.can(RecruiterPermissions.viewKanbanBoard) && !profile.can(RecruiterPermissions.moveTicketStage);

/// Whether the person can message candidates (the web's `EditCandidates`).
bool canMessageCandidates(StaffProfile? profile) => profile != null && profile.can(RecruiterPermissions.editCandidates);

/// Whether move and reject actions are offered at all.
bool canMoveStages(StaffProfile? profile) => profile != null && profile.can(RecruiterPermissions.moveTicketStage);

/// Whether the person can create candidates (the web's `EditCandidates`): event CV capture.
bool canCaptureCandidates(StaffProfile? profile) => profile != null && profile.can(RecruiterPermissions.editCandidates);

/// Whether the person can look a candidate up from a scanned badge (the web's tenant-wide `ViewCandidates`; the server enforces it).
bool canScanBadges(StaffProfile? profile) => profile != null && profile.can(RecruiterPermissions.viewCandidates);
