import { SpamBlocklistEntryTypeConstants } from '../../api/models/spam-blocklist-entry-type-constants';

/**
 * Mirrors SpamBlocklistEntryModel/SaveSpamBlocklistEntryModel
 * (Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Models,
 * TIER0-CHUNK22-SPEC.md), member-for-member -- confirmed directly against the real generated
 * api/models/spam-blocklist-entry-model.ts / save-spam-blocklist-entry-model.ts before writing
 * this file, not assumed. There is no "added-when" timestamp field on SpamBlocklistEntryModel
 * despite Website/AGENTS.md's Chunk 22 design note describing one (AuditableEntityBase's
 * CreatedTimestamp etc. are not exposed on this wire model) -- not invented here.
 *
 * SpamBlocklistEntryTypeConstants is imported directly from api/models/ rather than redeclared,
 * the same precedented exception shared/models/record-keeping.ts's own top doc comment
 * establishes for this app (LegalHoldScopeConstants/RecordClassConstants there,
 * StageKindConstants in shared/models/pipeline.ts, AutomationTriggerKindConstants/
 * AutomationActionKindConstants in shared/models/automation.ts).
 */

/** Mirrors SpamBlocklistEntryModel -- the shape ListBlocklistEntries/AddBlocklistEntry return. */
export interface SpamBlocklistEntry {
  id: string;
  type: SpamBlocklistEntryTypeConstants;
  value: string;
  notes?: string | null;
  addedByUserId: string;
}

/** Body for POST /application-integrity/blocklist. Mirrors SaveSpamBlocklistEntryModel
 * field-for-field. */
export interface SaveSpamBlocklistEntryPayload {
  type: SpamBlocklistEntryTypeConstants;
  value: string;
  notes?: string | null;
}
