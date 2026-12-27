import {
  EMPTY_JOB_FILTER,
  JOB_FILTER_NO_SPECIALTY,
  JOB_FILTER_UNKNOWN_STATE,
  US_STATE_CODES,
  describeJobFilter,
  isJobFilterActive,
  jobFilterParams,
  matchesJobFilter,
  parseJobLocationState,
  readJobFilter,
} from './job-filter';

// The same cases as the server's JobLocationStateTests (Services.Core.Tests): keep the two in step.
describe('parseJobLocationState', () => {
  it.each([
    ['Portland, OR', 'OR'],
    ['Austin, TX', 'TX'],
    ['Portland,OR', 'OR'],
    ['  Portland, OR  ', 'OR'],
    ['Portland, OR 97201', 'OR'],
    ['Portland, OR 97201-1234', 'OR'],
    ['Portland, or', 'OR'],
    ['Portland, Or 97201', 'OR'],
    ['Portland OR', 'OR'],
    ['Portland OR 97201', 'OR'],
    ['Washington, DC', 'DC'],
    ['Washington DC', 'DC'],
    ['Washington, DC 20001', 'DC'],
    ['St. Louis, MO', 'MO'],
    ['Austin, TX.', 'TX'],
    ['OR', 'OR'],
    ['Remote, OR', 'OR'],
  ])('reads the state from the end of %j', (location, expected) => {
    expect(parseJobLocationState(location)).toBe(expected);
  });

  it.each([
    [null],
    [undefined],
    [''],
    ['   '],
    ['Remote'],
    ['Remote - US'],
    ['Remote — US'],
    ['Portland, Oregon'],
    ['Portland'],
    ['Portland, ZZ'],
    ['San Juan, PR'],
    ['Washington, D.C.'],
    ['Austin, TX (hybrid)'],
    ['Texas or Oklahoma'],
    ['work from home or'],
    ['Portland, OR 9720'],
    ['Hood River, OR and Portland'],
    ['97201'],
  ])('gives null, never a guess, for %j', (location) => {
    expect(parseJobLocationState(location)).toBeNull();
  });

  it('knows the fifty states and DC', () => {
    expect(US_STATE_CODES.size).toBe(51);
    expect(US_STATE_CODES.has('DC')).toBe(true);
    expect(US_STATE_CODES.has('PR')).toBe(false);
  });
});

describe('readJobFilter and jobFilterParams', () => {
  const from = (params: Record<string, string>) => readJobFilter((name) => params[name] ?? null);

  it('reads nothing as no filter', () => {
    expect(from({})).toEqual(EMPTY_JOB_FILTER);
    expect(isJobFilterActive(from({}))).toBe(false);
    expect(from({ open: '0', specialty: '  ', state: '' })).toEqual(EMPTY_JOB_FILTER);
  });

  it('reads open, specialty and state, normalising the state code', () => {
    expect(from({ open: '1', specialty: ' Critical Care (ICU) ', state: 'tx' })).toEqual({ openOnly: true, specialty: 'Critical Care (ICU)', state: 'TX' });
    expect(from({ state: 'Unknown' }).state).toBe(JOB_FILTER_UNKNOWN_STATE);
    expect(from({ specialty: JOB_FILTER_NO_SPECIALTY }).specialty).toBe(JOB_FILTER_NO_SPECIALTY);
  });

  it('round-trips through the query parameters and leaves unset parts out', () => {
    const filter = { openOnly: true, specialty: 'Med/Surg', state: 'OR' };

    expect(jobFilterParams(filter)).toEqual({ open: '1', specialty: 'Med/Surg', state: 'OR' });
    expect(from(jobFilterParams(filter))).toEqual(filter);
    expect(jobFilterParams(EMPTY_JOB_FILTER)).toEqual({});
    expect(jobFilterParams({ openOnly: false, specialty: null, state: 'WA' })).toEqual({ state: 'WA' });
  });
});

describe('matchesJobFilter', () => {
  const job = (over: Partial<{ isOpen: boolean; specialty: string | null; location: string | null }> = {}) => ({ isOpen: true, specialty: 'ICU', location: 'Portland, OR', ...over });

  it('matches everything when no filter is set', () => {
    expect(matchesJobFilter(job({ specialty: null, location: null, isOpen: false }), EMPTY_JOB_FILTER)).toBe(true);
  });

  it('keeps only open jobs when asked', () => {
    expect(matchesJobFilter(job({ isOpen: false }), { ...EMPTY_JOB_FILTER, openOnly: true })).toBe(false);
    expect(matchesJobFilter(job(), { ...EMPTY_JOB_FILTER, openOnly: true })).toBe(true);
  });

  it('matches a specialty ignoring case and surrounding spaces', () => {
    const filter = { ...EMPTY_JOB_FILTER, specialty: 'icu' };

    expect(matchesJobFilter(job({ specialty: ' ICU ' }), filter)).toBe(true);
    expect(matchesJobFilter(job({ specialty: 'Med/Surg' }), filter)).toBe(false);
    expect(matchesJobFilter(job({ specialty: null }), filter)).toBe(false);
  });

  it('matches "no specialty" to blank or missing specialties only', () => {
    const filter = { ...EMPTY_JOB_FILTER, specialty: JOB_FILTER_NO_SPECIALTY };

    expect(matchesJobFilter(job({ specialty: null }), filter)).toBe(true);
    expect(matchesJobFilter(job({ specialty: '  ' }), filter)).toBe(true);
    expect(matchesJobFilter(job({ specialty: 'ICU' }), filter)).toBe(false);
  });

  it('matches a state read from the location, and "unknown" to locations with no state', () => {
    expect(matchesJobFilter(job({ location: 'Austin, TX 78701' }), { ...EMPTY_JOB_FILTER, state: 'TX' })).toBe(true);
    expect(matchesJobFilter(job({ location: 'Austin, TX' }), { ...EMPTY_JOB_FILTER, state: 'OR' })).toBe(false);
    expect(matchesJobFilter(job({ location: 'Remote - US' }), { ...EMPTY_JOB_FILTER, state: JOB_FILTER_UNKNOWN_STATE })).toBe(true);
    expect(matchesJobFilter(job({ location: null }), { ...EMPTY_JOB_FILTER, state: JOB_FILTER_UNKNOWN_STATE })).toBe(true);
    expect(matchesJobFilter(job({ location: 'Portland, OR' }), { ...EMPTY_JOB_FILTER, state: JOB_FILTER_UNKNOWN_STATE })).toBe(false);
  });

  it('needs every part to match', () => {
    const filter = { openOnly: true, specialty: 'ICU', state: 'OR' };

    expect(matchesJobFilter(job(), filter)).toBe(true);
    expect(matchesJobFilter(job({ location: 'Seattle, WA' }), filter)).toBe(false);
    expect(matchesJobFilter(job({ isOpen: false }), filter)).toBe(false);
  });
});

describe('describeJobFilter', () => {
  it('names what the list is narrowed to', () => {
    expect(describeJobFilter({ openOnly: true, specialty: 'ICU', state: 'OR' })).toBe('open jobs, ICU, OR');
    expect(describeJobFilter({ openOnly: true, specialty: JOB_FILTER_NO_SPECIALTY, state: JOB_FILTER_UNKNOWN_STATE })).toBe('open jobs, no specialty, unknown state');
    expect(describeJobFilter(EMPTY_JOB_FILTER)).toBe('');
  });
});

describe('client and facility scope (Chunk 57b)', () => {
  it('reads and writes the ids and the name for the banner', () => {
    const read = readJobFilter((k) => ({ clientId: 'c1', facilityId: 'f1', clientName: 'Mercy Health' })[k as 'clientId'] ?? null);
    expect(read).toMatchObject({ clientId: 'c1', facilityId: 'f1', clientName: 'Mercy Health' });
    expect(jobFilterParams(read)).toMatchObject({ clientId: 'c1', facilityId: 'f1' });
    expect(isJobFilterActive({ ...EMPTY_JOB_FILTER, clientId: 'c1' })).toBe(true);
  });

  it('keeps only the jobs of that client or facility', () => {
    expect(matchesJobFilter({ isOpen: true, specialty: 'ICU', location: null, clientId: 'c1', facilityId: 'f1' }, { ...EMPTY_JOB_FILTER, clientId: 'c1' })).toBe(true);
    expect(matchesJobFilter({ isOpen: true, specialty: 'ICU', location: null, clientId: 'c2' }, { ...EMPTY_JOB_FILTER, clientId: 'c1' })).toBe(false);
    expect(matchesJobFilter({ isOpen: true, specialty: 'ICU', location: null, clientId: 'c1', facilityId: 'f2' }, { ...EMPTY_JOB_FILTER, facilityId: 'f1' })).toBe(false);
  });

  it('names the client in the banner text', () => {
    expect(describeJobFilter({ ...EMPTY_JOB_FILTER, clientId: 'c1', clientName: 'Mercy Health' })).toBe('at Mercy Health');
    expect(describeJobFilter({ ...EMPTY_JOB_FILTER, clientId: 'c1' })).toBe('at one client');
  });
});
