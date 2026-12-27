import { BoardCardColorModeConstants } from '../../../api/models/board-card-color-mode-constants';
import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { TicketGridChipConstants } from '../../../api/models/ticket-grid-chip-constants';
import { TicketGridRowModel } from '../../../api/models/ticket-grid-row-model';
import { CustomField } from '../../../shared/models/custom-field';
import {
  DEFAULT_GRID_KEYS,
  DEFAULT_GRID_SORT,
  availabilityText,
  buildGridColumns,
  chipFor,
  customFieldIdOf,
  customFieldKey,
  DUE_FIRST_SORT,
  daysInStageOf,
  dueText,
  effectiveSort,
  isPastTarget,
  orderToSort,
  prefsKey,
  readPrefs,
  readinessText,
  rowAccentFor,
  sortToOrder,
  submittalText,
  writePrefs,
} from './grid-columns';

const row = (over: Partial<TicketGridRowModel> = {}): TicketGridRowModel => ({
  ticketId: 't1',
  title: 'Jo Ortiz',
  candidateId: 'c1',
  candidateName: 'Jo Ortiz',
  jobId: 'j1',
  jobTitle: 'ICU RN',
  pipelineId: 'p1',
  stageId: 's1',
  stageName: 'Interview',
  stageKind: StageKindConstants.Active,
  currentStageEnteredAt: '2026-10-01T00:00:00Z',
  lastActivityAt: '2026-10-02T12:00:00Z',
  integrityFlagged: false,
  customFieldValues: {},
  licenceStates: [],
  ...over,
});

const signals = (over: Record<string, unknown> = {}) =>
  ({ ticketId: 't1', daysInStage: 4, stageTimeState: BoardStageTimeStateConstants.Within, ...over }) as unknown as TicketGridRowModel['signals'];

const fields: CustomField[] = [
  { id: 'f2', name: 'Start date', type: 'Date', isRequired: false, displayOrder: 2 },
  { id: 'f1', name: 'Shift', type: 'Text', isRequired: false, displayOrder: 1 },
  { id: 'f3', name: 'Rate expectation', type: 'Numeric', isRequired: false, displayOrder: 3, isConfidential: true },
  { id: 'f4', name: 'Seen at', type: 'DateTime', isRequired: false, displayOrder: 4 },
];

const ctx = (over: Partial<Parameters<typeof buildGridColumns>[0]> = {}) => ({
  canEdit: true,
  canMoveStage: true,
  stageOptions: () => [{ value: 's1', label: 'Interview' }],
  userOptions: [{ value: 'u1', label: 'Uma User' }],
  customFields: fields,
  now: () => new Date('2026-10-09T00:00:00Z'),
  ...over,
});

describe('grid columns', () => {
  it('offers the built-in columns, then the custom fields in the company\'s order', () => {
    const keys = buildGridColumns(ctx()).map((c) => c.key);
    expect(keys.slice(0, 15)).toEqual([
      'candidate', 'job', 'client', 'facility', 'stage', 'daysInStage', 'due', 'assignee', 'readiness', 'submittal', 'availability', 'licenceStates', 'blocked', 'lastActivity', 'source',
    ]);
    expect(keys.slice(15)).toEqual(['cf:f1', 'cf:f2', 'cf:f3', 'cf:f4']);
    for (const key of DEFAULT_GRID_KEYS) expect(keys).toContain(key);
  });

  it('only the columns the server can sort are sortable, and the candidate column cannot be hidden', () => {
    const columns = buildGridColumns(ctx());
    expect(columns.filter((c) => c.sortable).map((c) => c.key)).toEqual(['candidate', 'job', 'client', 'facility', 'stage', 'daysInStage', 'due', 'assignee', 'blocked', 'lastActivity']);
    expect(columns.filter((c) => c.required).map((c) => c.key)).toEqual(['candidate']);
  });

  it('is editable only where the allow-list lets it be, and only with the permission', () => {
    const editors = (c: ReturnType<typeof ctx>) => Object.fromEntries(buildGridColumns(c).filter((x) => x.editor && x.editor !== 'none').map((x) => [x.key, x.editor]));
    expect(editors(ctx())).toEqual({ stage: 'select', assignee: 'select', blocked: 'text', 'cf:f1': 'text', 'cf:f2': 'date' });
    expect(editors(ctx({ canEdit: false }))).toEqual({ stage: 'select' });
    expect(editors(ctx({ canMoveStage: false }))).toEqual({ assignee: 'select', blocked: 'text', 'cf:f1': 'text', 'cf:f2': 'date' });
    expect(editors(ctx({ canEdit: false, canMoveStage: false }))).toEqual({});
  });

  it('never offers an editor for a confidential field or a date-and-time', () => {
    const columns = buildGridColumns(ctx());
    expect(columns.find((c) => c.key === 'cf:f3')?.editor).toBe('none');
    expect(columns.find((c) => c.key === 'cf:f4')?.editor).toBe('none');
  });

  it('the assignee editor starts with Unassigned and then the users', () => {
    const assignee = buildGridColumns(ctx()).find((c) => c.key === 'assignee');
    expect(assignee?.options?.(row())).toEqual([{ value: '', label: 'Unassigned' }, { value: 'u1', label: 'Uma User' }]);
  });

  it('reads the cell text from the row', () => {
    const r = row({
      clientName: 'Mercy Health',
      facilityName: 'Mercy North',
      assignedToName: 'Uma User',
      blockedReason: 'Waiting on licence',
      licenceStates: ['TX', 'CA'],
      customFieldValues: { f1: 'Nights', f2: '2026-11-03' },
      signals: signals({ readiness: { required: 3, satisfied: 2, missing: [] } }),
    });
    const text = (key: string) => buildGridColumns(ctx()).find((c) => c.key === key)?.value(r);
    expect(text('candidate')).toBe('Jo Ortiz');
    expect(text('client')).toBe('Mercy Health');
    expect(text('facility')).toBe('Mercy North');
    expect(text('stage')).toBe('Interview');
    expect(text('daysInStage')).toBe('4d');
    expect(text('assignee')).toBe('Uma User');
    expect(text('readiness')).toBe('2 of 3');
    expect(text('blocked')).toBe('Waiting on licence');
    expect(text('licenceStates')).toBe('TX, CA');
    expect(text('cf:f1')).toBe('Nights');
    expect(text('cf:f2')).toMatch(/2026/);
    expect(text('cf:f3')).toBe('');
  });

  it('the Due column reads the SLA clock in words, and is blank for a stage with no clock', () => {
    const due = buildGridColumns(ctx()).find((c) => c.key === 'due');
    expect(due?.sortable).toBe(true);
    const at = (iso: string | null) => row({ signals: signals({ dueAt: iso }) });
    // ctx().now is 2026-10-09T00:00:00Z
    expect(due?.value(at('2026-10-09T05:00:00Z'))).toBe('Due in 5h');
    expect(due?.value(at('2026-10-06T23:00:00Z'))).toBe('Late 2d');
    expect(due?.value(at('2026-10-13T00:00:00Z'))).toBe('Due in 4d');
    expect(due?.value(at(null))).toBe('');
    expect(dueText(row(), new Date('2026-10-09T00:00:00Z'))).toBe('');
    expect(DUE_FIRST_SORT).toEqual({ key: 'due', direction: 'asc' });
    expect(sortToOrder(DUE_FIRST_SORT)).toBe('due:asc');
  });

  it('shows no readiness for a job that requires nothing, never "0 of 0"', () => {
    expect(readinessText(row())).toBe('');
    expect(readinessText(row({ signals: signals({ readiness: { required: 0, satisfied: 0, missing: [] } }) }))).toBe('');
  });

  it('counts the days from the stage entry time when there are no signals', () => {
    expect(daysInStageOf(row(), new Date('2026-10-09T12:00:00Z'))).toBe(8);
    expect(daysInStageOf(row({ currentStageEnteredAt: '2030-01-01T00:00:00Z' }), new Date('2026-10-09T12:00:00Z'))).toBe(0);
    expect(daysInStageOf(row({ signals: signals({ daysInStage: 11 }) }), new Date())).toBe(11);
  });

  it('flags a ticket as past target only at or over the target', () => {
    expect(isPastTarget(row())).toBe(false);
    expect(isPastTarget(row({ signals: signals() }))).toBe(false);
    expect(isPastTarget(row({ signals: signals({ stageTimeState: BoardStageTimeStateConstants.AtTarget }) }))).toBe(true);
    expect(isPastTarget(row({ signals: signals({ stageTimeState: BoardStageTimeStateConstants.Over }) }))).toBe(true);
  });

  it('writes the latest submittal as the card does, and availability as "From <date>"', () => {
    const r = row({ signals: signals({ latestSubmittal: { status: 'Sent', contactName: 'Jo Ortiz', submittedAt: '2026-10-06T00:00:00Z' } }) });
    expect(submittalText(r, new Date('2026-10-09T00:00:00Z'))).toBe('Sent to J. Ortiz · 3d');
    expect(submittalText(row(), new Date())).toBe('');
    expect(availabilityText(row({ availableFrom: '2026-11-03' }))).toMatch(/^From .*2026/);
    expect(availabilityText(row())).toBe('');
  });

  it('finds the custom field behind a column key', () => {
    expect(customFieldKey('abc')).toBe('cf:abc');
    expect(customFieldIdOf('cf:abc')).toBe('abc');
    expect(customFieldIdOf('job')).toBeNull();
  });

  it('converts the sort to the server\'s text and back, and defaults to the longest in stage', () => {
    expect(sortToOrder({ key: 'job', direction: 'desc' })).toBe('job:desc');
    expect(sortToOrder(null)).toBeNull();
    expect(orderToSort('job:desc')).toEqual({ key: 'job', direction: 'desc' });
    expect(orderToSort('job')).toEqual({ key: 'job', direction: 'asc' });
    expect(orderToSort('')).toBeNull();
    expect(orderToSort(null)).toBeNull();
    expect(effectiveSort(null)).toEqual(DEFAULT_GRID_SORT);
    expect(effectiveSort({ key: 'job', direction: 'asc' })).toEqual({ key: 'job', direction: 'asc' });
  });

  it('maps each board chip to the server\'s chip', () => {
    expect(chipFor('my-tickets')).toBe(TicketGridChipConstants.MyTickets);
    expect(chipFor('past-target')).toBe(TicketGridChipConstants.PastTarget);
    expect(chipFor('waiting-on-me')).toBe(TicketGridChipConstants.WaitingOnMe);
    expect(chipFor('feedback-due')).toBe(TicketGridChipConstants.FeedbackDue);
    expect(chipFor(null)).toBeNull();
  });

  describe('row accent', () => {
    const colour = (mode: BoardCardColorModeConstants) => ({ mode, rules: [], clientIds: [] });

    it('says the stage time state in words, with its colour', () => {
      const over = row({ signals: signals({ stageTimeState: BoardStageTimeStateConstants.Over }) });
      expect(rowAccentFor(over, colour(BoardCardColorModeConstants.StageTime), undefined)).toEqual({ css: 'var(--color-danger)', label: 'Over target' });
      const within = row({ signals: signals() });
      expect(rowAccentFor(within, colour(BoardCardColorModeConstants.StageTime), undefined)?.label).toBe('Within target');
      expect(rowAccentFor(row(), colour(BoardCardColorModeConstants.StageTime), undefined)).toBeNull();
      const none = row({ signals: signals({ stageTimeState: BoardStageTimeStateConstants.NoTarget }) });
      expect(rowAccentFor(none, colour(BoardCardColorModeConstants.StageTime), undefined)).toBeNull();
    });

    it('uses the card colour and its label in the other modes, and nothing in None mode', () => {
      const r = row({ assignedToUserId: 'u1', assignedToName: 'Uma User' });
      expect(rowAccentFor(r, colour(BoardCardColorModeConstants.Recruiter), '#0c66e4')).toEqual({ css: '#0c66e4', label: 'Uma User' });
      expect(rowAccentFor(r, colour(BoardCardColorModeConstants.None), '#0c66e4')).toBeNull();
      expect(rowAccentFor(row({ signals: signals({ isReferral: true }) }), colour(BoardCardColorModeConstants.Source), undefined)?.label).toBe('Referral');
    });
  });

  describe('what is remembered on this device', () => {
    const store = (initial: Record<string, string> = {}) => {
      const data = { ...initial };
      return { data, getItem: (k: string) => data[k] ?? null, setItem: (k: string, v: string) => void (data[k] = v) };
    };

    it('round-trips the columns and sort, per view', () => {
      const s = store();
      writePrefs('v1', { columns: ['candidate', 'job'], sort: 'job:asc' }, s);
      writePrefs(null, { columns: null, sort: 'stage:desc' }, s);
      expect(readPrefs('v1', s)).toEqual({ columns: ['candidate', 'job'], sort: 'job:asc' });
      expect(readPrefs(null, s)).toEqual({ columns: null, sort: 'stage:desc' });
      expect(readPrefs('v2', s)).toEqual({ columns: null, sort: null });
      expect(prefsKey(null)).not.toBe(prefsKey('v1'));
    });

    it('treats damaged or blocked storage as nothing remembered', () => {
      expect(readPrefs('v1', store({ [prefsKey('v1')]: '{not json' }))).toEqual({ columns: null, sort: null });
      expect(readPrefs('v1', store({ [prefsKey('v1')]: JSON.stringify({ columns: [1, 2], sort: 5 }) }))).toEqual({ columns: null, sort: null });
      expect(readPrefs('v1', { getItem: () => { throw new Error('blocked'); } })).toEqual({ columns: null, sort: null });
      expect(readPrefs('v1', null)).toEqual({ columns: null, sort: null });
      expect(() => writePrefs('v1', { columns: null, sort: null }, { setItem: () => { throw new Error('full'); } })).not.toThrow();
    });
  });
});
