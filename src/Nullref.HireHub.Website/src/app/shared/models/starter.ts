/**
 * The starter wizard's contract (SetupController: GET /setup/starter/options and POST /setup/starter/steps/{step}).
 * Hand-written because it was built alongside the backend; it mirrors StarterOptionsModel / StarterSelectionModel /
 * StarterStepResultModel. Pipelines are not part of the options: they come from GET /pipelines/templates (sector 'medical').
 */

/** A company policy switch the wizard offers on its first step. `key` is the tenant setting's name. */
export interface StarterPolicyOption {
  key: string;
  label: string;
  description: string;
  defaultOn: boolean;
}

/** An extra role the wizard can create. `permissions` are the permission names it grants (read-only detail). */
export interface StarterRoleOption {
  key: string;
  name: string;
  description: string;
  permissions: string[];
  defaultChecked: boolean;
}

/** A group of default content (e-mail templates, custom fields, ...). A `required` group is locked on. */
export interface StarterGroupOption {
  key: string;
  name: string;
  description: string;
  required: boolean;
  defaultChecked: boolean;
}

export interface StarterOptions {
  policies: StarterPolicyOption[];
  roles: StarterRoleOption[];
  groups: StarterGroupOption[];
}

/** Body of every POST /setup/starter/steps/{step}: the whole choice, so each step just reads what it needs. */
export interface StarterSelection {
  policies: Record<string, boolean>;
  roleKeys: string[];
  pipelineKeys: string[];
  defaultPipelineKey: string;
  groupKeys: string[];
}

/** The ten apply steps, in the order the server needs them (reasons need e-mail templates, automations need the
 * "received" template, views need the created stages). */
export const STARTER_APPLY_STEPS = [
  { step: 'policies', label: 'Company settings' },
  { step: 'roles', label: 'Roles' },
  { step: 'emails', label: 'E-mail templates' },
  { step: 'reasons', label: 'Outcome and decline reasons' },
  { step: 'offers', label: 'Offer letter templates' },
  { step: 'fields', label: 'Candidate custom fields' },
  { step: 'credentials', label: 'Candidate document types' },
  { step: 'pipelines', label: 'Hiring pipelines' },
  { step: 'automations', label: 'Automations' },
  { step: 'views', label: 'Board views' },
] as const;

export type StarterApplyStepKey = (typeof STARTER_APPLY_STEPS)[number]['step'];

export interface StarterStepResult {
  step: string;
  created: number;
  skipped: number;
  message?: string | null;
}
