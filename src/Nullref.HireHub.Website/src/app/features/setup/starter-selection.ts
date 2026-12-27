import { PipelineTemplate } from '../../shared/models/pipeline';
import { StarterGroupOption, StarterPolicyOption, StarterSelection } from '../../shared/models/starter';

/** The wizard shows only the medical-staffing pipelines; the older general ones stay on Admin > Pipelines. */
export function medicalTemplates(templates: readonly PipelineTemplate[]): PipelineTemplate[] {
  return templates.filter((t) => t.sector === 'medical');
}

/** Which templates start ticked: the ones the server flags `preselected`. */
export function preselectedKeys(templates: readonly PipelineTemplate[]): string[] {
  return templates.filter((t) => t.preselected).map((t) => t.key);
}

/**
 * The pipeline that becomes the tenant's default: the person's radio choice while it is still ticked, otherwise the first
 * ticked pipeline in list order (so the radio "starts on the first ticked" and never points at an unticked one).
 * Null when nothing is ticked.
 */
export function effectiveDefaultKey(orderedKeys: readonly string[], ticked: readonly string[], chosen: string | null): string | null {
  const tickedInOrder = orderedKeys.filter((k) => ticked.includes(k));
  if (chosen && tickedInOrder.includes(chosen)) {
    return chosen;
  }
  return tickedInOrder[0] ?? null;
}

/** The Pipelines step's Next button: at least one pipeline must be ticked (a default always follows from that). */
export function canContinueFromPipelines(orderedKeys: readonly string[], ticked: readonly string[], chosen: string | null): boolean {
  return effectiveDefaultKey(orderedKeys, ticked, chosen) !== null;
}

/** Ticked keys in list order, dropping anything the list does not know (a stale key after the options reloaded). */
export function inListOrder(orderedKeys: readonly string[], ticked: readonly string[]): string[] {
  return orderedKeys.filter((k) => ticked.includes(k));
}

/** Groups that start ticked: the required ones (locked on) and those the server says are on by default. */
export function initialGroupKeys(groups: readonly StarterGroupOption[]): string[] {
  return groups.filter((g) => g.required || g.defaultChecked).map((g) => g.key);
}

/** The ticked groups plus every required one, in list order. */
export function effectiveGroupKeys(groups: readonly StarterGroupOption[], ticked: readonly string[]): string[] {
  return groups.filter((g) => g.required || ticked.includes(g.key)).map((g) => g.key);
}

export function defaultPolicies(policies: readonly StarterPolicyOption[]): Record<string, boolean> {
  return Object.fromEntries(policies.map((p) => [p.key, p.defaultOn]));
}

export interface StarterChoices {
  policies: Record<string, boolean>;
  roleKeys: readonly string[];
  pipelineKeys: readonly string[];
  defaultPipelineKey: string | null;
  groupKeys: readonly string[];
}

/** The POST body of every apply step. Null when there is no pipeline to make the default (the UI prevents that). */
export function buildSelection(choices: StarterChoices): StarterSelection | null {
  if (choices.defaultPipelineKey === null || !choices.pipelineKeys.includes(choices.defaultPipelineKey)) {
    return null;
  }
  return {
    policies: choices.policies,
    roleKeys: [...choices.roleKeys],
    pipelineKeys: [...choices.pipelineKeys],
    defaultPipelineKey: choices.defaultPipelineKey,
    groupKeys: [...choices.groupKeys],
  };
}
