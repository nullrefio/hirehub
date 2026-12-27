import { ClientContactModel } from '../../api/models/client-contact-model';
import { ClientContactRoleConstants } from '../../api/models/client-contact-role-constants';
import { ClientKindConstants } from '../../api/models/client-kind-constants';
import { FacilityModel } from '../../api/models/facility-model';

/** The words for the client kinds, in the order the dialog offers them. Pure, so the page text is unit-tested without a component. */
export const CLIENT_KINDS: { value: ClientKindConstants; label: string }[] = [
  { value: ClientKindConstants.HealthSystem, label: 'Health system' },
  { value: ClientKindConstants.Hospital, label: 'Hospital' },
  { value: ClientKindConstants.Clinic, label: 'Clinic' },
  { value: ClientKindConstants.Msp, label: 'MSP (managed service provider)' },
  { value: ClientKindConstants.Other, label: 'Other' },
];

export const CONTACT_ROLES: { value: ClientContactRoleConstants; label: string }[] = [
  { value: ClientContactRoleConstants.HiringManager, label: 'Hiring manager' },
  { value: ClientContactRoleConstants.NurseManager, label: 'Nurse manager' },
  { value: ClientContactRoleConstants.MedicalDirector, label: 'Medical director' },
  { value: ClientContactRoleConstants.Credentialing, label: 'Credentialing' },
  { value: ClientContactRoleConstants.Billing, label: 'Billing' },
  { value: ClientContactRoleConstants.MspCoordinator, label: 'MSP coordinator' },
  { value: ClientContactRoleConstants.Other, label: 'Other' },
];

export function kindLabel(kind: ClientKindConstants): string {
  return CLIENT_KINDS.find((k) => k.value === kind)?.label ?? String(kind);
}

export function roleLabel(role: ClientContactRoleConstants): string {
  return CONTACT_ROLES.find((r) => r.value === role)?.label ?? String(role);
}

export function contactName(contact: Pick<ClientContactModel, 'firstName' | 'lastName'>): string {
  return `${contact.firstName} ${contact.lastName}`.trim();
}

/** "Austin, TX" or whichever part of the place is known; empty when none is. */
export function facilityPlace(facility: Pick<FacilityModel, 'city' | 'state'>): string {
  return [facility.city, facility.state].filter((x) => !!x && x.trim()).join(', ');
}
