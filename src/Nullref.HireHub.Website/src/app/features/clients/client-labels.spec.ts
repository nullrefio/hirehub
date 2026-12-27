import { ClientContactRoleConstants } from '../../api/models/client-contact-role-constants';
import { ClientKindConstants } from '../../api/models/client-kind-constants';
import { CLIENT_KINDS, CONTACT_ROLES, contactName, facilityPlace, kindLabel, roleLabel } from './client-labels';

describe('client labels', () => {
  it('has a plain-words label for every kind and every contact role', () => {
    expect(CLIENT_KINDS.map((k) => k.value).sort()).toEqual(Object.values(ClientKindConstants).sort());
    expect(CONTACT_ROLES.map((r) => r.value).sort()).toEqual(Object.values(ClientContactRoleConstants).sort());
    expect(kindLabel(ClientKindConstants.Msp)).toContain('MSP');
    expect(roleLabel(ClientContactRoleConstants.NurseManager)).toBe('Nurse manager');
  });

  it('writes a contact name and a facility place', () => {
    expect(contactName({ firstName: 'Ann', lastName: 'Lee' })).toBe('Ann Lee');
    expect(facilityPlace({ city: 'Austin', state: 'TX' })).toBe('Austin, TX');
    expect(facilityPlace({ city: null, state: 'TX' })).toBe('TX');
    expect(facilityPlace({ city: null, state: null })).toBe('');
  });
});
