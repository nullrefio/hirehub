import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { STATUS_OPTIONS, contactLabel, isAwaitingClient, money, parseRate, statusView } from './submittal-view';

describe('submittal-view', () => {
  it('gives every status a label, an icon and a hint', () => {
    for (const status of Object.values(SubmittalStatusConstants)) {
      const view = statusView(status);
      expect(view.label.length).toBeGreaterThan(0);
      expect(view.icon).toBeTruthy();
      expect(view.hint.length).toBeGreaterThan(0);
    }
  });

  it('offers every status once, Sent first', () => {
    expect(STATUS_OPTIONS[0]).toBe(SubmittalStatusConstants.Sent);
    expect(new Set(STATUS_OPTIONS).size).toBe(Object.values(SubmittalStatusConstants).length);
  });

  it('is awaiting the client only while Sent or reviewing', () => {
    expect(Object.values(SubmittalStatusConstants).filter(isAwaitingClient)).toEqual([SubmittalStatusConstants.Sent, SubmittalStatusConstants.ClientReviewing]);
  });

  it('labels a contact with title, facility and primary', () => {
    expect(contactLabel({ firstName: 'Jo', lastName: 'Ortiz', title: 'Nurse Manager', facilityName: 'Cedar Grove', isPrimary: true })).toBe('Jo Ortiz, Nurse Manager, Cedar Grove (primary)');
    expect(contactLabel({ firstName: 'Pat', lastName: 'Lee', title: null, facilityName: null, isPrimary: false })).toBe('Pat Lee');
  });

  it('formats money and parses an optional rate', () => {
    expect(money(92.5)).toBe('$92.50');
    expect(money(null)).toBe('—');
    expect(parseRate('')).toEqual({ value: null, invalid: false });
    expect(parseRate('61.5')).toEqual({ value: 61.5, invalid: false });
    expect(parseRate('-1')).toEqual({ value: null, invalid: true });
    expect(parseRate('abc')).toEqual({ value: null, invalid: true });
  });
});
