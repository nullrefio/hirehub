import { DeskMetricConstants as M } from '../../../api/models/desk-metric-constants';
import { RecruiterConversionReportModel } from '../../../api/models/recruiter-conversion-report-model';
import { RecruiterConversionRowModel } from '../../../api/models/recruiter-conversion-row-model';
import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { layoutFunnelBars } from '../../../shared/components/charts/funnel-bars-model';
import {
  STEP_STYLE,
  TEAM_DEFAULT_PRESET,
  TEAM_PRESETS,
  buildFunnelRows,
  buildFunnelSteps,
  buildTargetRows,
  buildTeamRows,
  describeTeam,
  ratioText,
  rowAriaLabel,
  rowKey,
  speedText,
  trailingRange,
} from './team-conversion-model';

const steps = [M.Submittals, M.Interviews, M.Offers, M.Starts].map((step) => ({ step, name: step, description: `About ${step}` }));

const row = (name: string, counts: number[], over: Partial<RecruiterConversionRowModel> = {}): RecruiterConversionRowModel => ({
  recruiterUserId: `id-${name}`,
  name,
  isUnassigned: false,
  submittalCount: counts[0],
  isSuppressed: false,
  stepCounts: counts,
  placementCount: counts[3],
  submitToInterviewRatio: counts[0] ? Math.round((counts[1] / counts[0]) * 1000) / 1000 : null,
  targets: [],
  speedToSubmitDays: null,
  speedToSubmitCount: 0,
  ...over,
});

const withheld = (name: string, n: number): RecruiterConversionRowModel => ({
  recruiterUserId: `id-${name}`,
  name,
  isUnassigned: false,
  submittalCount: n,
  isSuppressed: true,
  stepCounts: [],
  placementCount: null,
  submitToInterviewRatio: null,
  targets: [],
  speedToSubmitDays: null,
  speedToSubmitCount: 2,
});

const report = (recruiters: RecruiterConversionRowModel[], over: Partial<RecruiterConversionReportModel> = {}): RecruiterConversionReportModel => ({
  reportType: ReportTypeConstants.Activity,
  from: '2026-07-06',
  to: '2026-10-03',
  minimumSampleSize: 5,
  steps,
  teamStepCounts: [34, 15, 6, 4],
  teamSubmitToInterviewRatio: 0.441,
  hasTargets: false,
  recruiters,
  ...over,
});

const full = () => report([row('Ann', [20, 12, 4, 3]), row('Ben', [10, 2, 1, 1]), withheld('Cy', 4)]);

describe('presets and range', () => {
  it('offers 30 and 90 days, 90 by default', () => {
    expect([...TEAM_PRESETS]).toEqual([30, 90]);
    expect(TEAM_DEFAULT_PRESET).toBe(90);
  });

  it('counts the trailing days with both ends included', () => {
    expect(trailingRange('2026-10-03', 30)).toEqual({ from: '2026-09-04', to: '2026-10-03' });
    expect(trailingRange('2026-10-03', 90)).toEqual({ from: '2026-07-06', to: '2026-10-03' });
  });
});

describe('ratioText', () => {
  it('rounds to a whole percent and shows a dash when there is no ratio', () => {
    expect(ratioText(0.4)).toBe('40%');
    expect(ratioText(0.666)).toBe('67%');
    expect(ratioText(0)).toBe('0%');
    expect(ratioText(1.25)).toBe('125%');
    expect(ratioText(null)).toBe('—');
    expect(ratioText(undefined)).toBe('—');
  });
});

describe('buildFunnelSteps', () => {
  it('gives each step its own colour slot and texture, in the report order', () => {
    const built = buildFunnelSteps(full());

    expect(built.map((s) => s.label)).toEqual(['Submittals', 'Interviews', 'Offers', 'Starts']);
    expect(new Set(built.map((s) => s.slot)).size).toBe(4);
    expect(new Set(built.map((s) => s.pattern)).size).toBe(4);
    expect(built[0]).toMatchObject(STEP_STYLE[M.Submittals]);
  });
});

describe('buildFunnelRows', () => {
  it('keeps the server order, prints the ratio at the end of a row, and leaves a withheld row with a note and no counts', () => {
    const rows = buildFunnelRows(full());

    expect(rows.map((r) => r.label)).toEqual(['Ann', 'Ben', 'Cy']);
    expect(rows[0].counts).toEqual([20, 12, 4, 3]);
    expect(rows[0].endText).toBe('60% to interview');
    expect(rows[1].endText).toBe('20% to interview');
    expect(rows[2].counts).toBeNull();
    expect(rows[2].note).toBe('4 submittals: too few to compare');
    expect(rows[2].endText).toBe('withheld');
  });

  it('labels the unassigned row and keys it apart from any recruiter', () => {
    const unassigned = row('Unassigned', [6, 3, 1, 0], { recruiterUserId: null, isUnassigned: true });
    const rows = buildFunnelRows(report([unassigned]));

    expect(rowKey(unassigned)).toBe('unassigned');
    expect(rows[0].label).toBe('Unassigned');
    expect(rows[0].ariaLabel).toContain('Unassigned (no recruiter on record)');
  });

  it('writes the aria-label in words: every count, and the ratio or the reason it is withheld', () => {
    const r = full();

    expect(rowAriaLabel(r.recruiters[0], r)).toBe('Ann: 20 submittals, 12 interviews, 4 offers, 3 starts. Submit-to-interview ratio 60%.');
    expect(rowAriaLabel(r.recruiters[2], r)).toBe('Cy: 4 submittals. Fewer than 5, so the other numbers and the submit-to-interview ratio are withheld.');
    expect(rowAriaLabel(withheld('Di', 1), r)).toContain('1 submittal.');
  });

  it('lays out in the chart without surprises (withheld rows have no bars)', () => {
    const r = full();
    const layout = layoutFunnelBars(buildFunnelSteps(r), buildFunnelRows(r));

    expect(layout.rows.map((x) => x.bars.length)).toEqual([4, 4, 0]);
  });
});

describe('speedText', () => {
  it('prints one decimal and the unit, <5 when some but too few, and a dash when none', () => {
    expect(speedText(1.46, 12, 5)).toBe('1.5 days');
    expect(speedText(0, 6, 5)).toBe('0 days');
    expect(speedText(null, 3, 5)).toBe('<5');
    expect(speedText(null, 0, 5)).toBe('—');
    expect(speedText(undefined, 0, 0)).toBe('—');
  });

  it('is on the table rows, with a withheld recruiter showing a dash', () => {
    const rows = buildTeamRows(report([row('Ann', [20, 12, 4, 3], { speedToSubmitDays: 0.94, speedToSubmitCount: 9 }), withheld('Cy', 4)]));
    expect(rows.map((r) => r.speedToSubmit)).toEqual(['0.9 days', '—']);
  });
});

describe('buildTeamRows', () => {
  it('fills counts and placements for a judged row and only N for a withheld one', () => {
    const rows = buildTeamRows(full());

    expect(rows[0]).toMatchObject({ name: 'Ann', submittals: 20, suppressed: false, counts: [20, 12, 4, 3], placements: 3, ratio: 0.6 });
    expect(rows[2]).toMatchObject({ name: 'Cy', submittals: 4, suppressed: true, counts: null, placements: null, ratio: null });
  });

  it('names the unassigned row in full', () => {
    const rows = buildTeamRows(report([row('Unassigned', [6, 3, 1, 0], { recruiterUserId: null, isUnassigned: true })]));

    expect(rows[0].name).toBe('Unassigned (no recruiter on record)');
    expect(rows[0].unassigned).toBe(true);
  });
});

describe('describeTeam', () => {
  it('states the team ratio and names the highest and lowest among recruiters big enough to judge', () => {
    const sentence = describeTeam(full());

    expect(sentence).toContain('34 submittals between');
    expect(sentence).toContain('15 of them reaching an interview (44%)');
    expect(sentence).toContain('Ann has the highest submit-to-interview ratio (60%) and Ben the lowest (20%)');
    expect(sentence).toContain('1 recruiter has fewer than 5 submittals and shows only that number');
    expect(sentence.endsWith('.')).toBe(true);
  });

  it('never names or quotes a ratio for a recruiter below the minimum sample', () => {
    const sentence = describeTeam(report([row('Ann', [20, 12, 4, 3]), withheld('Cy', 4)]));

    expect(sentence).not.toContain('Cy');
    expect(sentence).toContain('1 recruiter has fewer than 5 submittals');
    // One judged recruiter alone is neither highest nor lowest.
    expect(sentence).not.toContain('highest');
  });

  it('does not rank when the judged recruiters tie', () => {
    const sentence = describeTeam(report([row('Ann', [10, 5, 0, 0]), row('Ben', [20, 10, 0, 0])]));

    expect(sentence).not.toContain('highest');
  });

  it('leaves the unassigned row out of highest and lowest', () => {
    const sentence = describeTeam(report([row('Ann', [10, 5, 0, 0]), row('Ben', [10, 3, 0, 0]), row('Unassigned', [10, 9, 0, 0], { recruiterUserId: null, isUnassigned: true })]));

    expect(sentence).toContain('Ann has the highest');
    expect(sentence).toContain('Ben the lowest');
    expect(sentence).not.toContain('90%');
  });

  it('says the team is too small for a ratio when it is', () => {
    const sentence = describeTeam(report([withheld('Cy', 3)], { teamStepCounts: [3, 1, 0, 0], teamSubmitToInterviewRatio: null }));

    expect(sentence).toContain('3 submittals between');
    expect(sentence).toContain('too few for a team ratio');
  });

  it('says so when nothing happened', () => {
    const sentence = describeTeam(report([], { teamStepCounts: [0, 0, 0, 0], teamSubmitToInterviewRatio: null }));

    expect(sentence).toMatch(/^No submittals, interviews, offers or starts between /);
  });
});

describe('buildTargetRows (Chunk 62b)', () => {
  const progress = (metric: M, target: number, actual: number | null, over = {}) => ({
    metric,
    perWeek: 14,
    target,
    isPersonal: false,
    actual,
    percentOfTarget: actual === null ? null : Math.round((actual * 100) / target),
    ...over,
  });

  it('draws nothing when no target is set, so the tab looks as it did', () => {
    expect(buildTargetRows(full())).toEqual([]);
    // Even a stray list on a row is ignored while the report says it has no targets.
    expect(buildTargetRows(report([row('Ann', [20, 12, 4, 3], { targets: [progress(M.Submittals, 42, 20)] })]))).toEqual([]);
  });

  it('writes result / target and the percent of target, in the order of the steps', () => {
    const ann = row('Ann', [20, 12, 4, 3], { targets: [progress(M.Submittals, 42.86, 20), progress(M.Interviews, 21, 12, { isPersonal: true })] });
    const [first] = buildTargetRows(report([ann], { hasTargets: true }));

    expect(first.name).toBe('Ann');
    expect(first.cells).toHaveLength(4);
    expect(first.cells[0]).toMatchObject({ hasTarget: true, figures: '20 / 42.86', percentText: '47% of target', met: false });
    expect(first.cells[0].ariaLabel).toBe('Ann, submittals: 20 of a target of 42.86 for the range, 47% of target (the team target).');
    expect(first.cells[1]).toMatchObject({ figures: '12 / 21', percentText: '57% of target' });
    expect(first.cells[1].ariaLabel).toContain('(their own target)');
    expect(first.cells[2]).toMatchObject({ hasTarget: false, figures: '—', percentText: '' });
    expect(first.cells[2].ariaLabel).toBe('Ann, offers: no target.');
  });

  it('marks a met target in words', () => {
    const ann = row('Ann', [20, 12, 4, 3], { targets: [progress(M.Starts, 2, 3)] });
    const cell = buildTargetRows(report([ann], { hasTargets: true }))[0].cells[3];

    expect(cell.met).toBe(true);
    expect(cell.percentText).toBe('150% of target');
  });

  it('keeps a withheld row\'s target but shows neither its result nor its percent', () => {
    const cy = withheld('Cy', 4);
    cy.targets = [progress(M.Submittals, 42, null)];
    const cell = buildTargetRows(report([row('Ann', [20, 12, 4, 3], { targets: [progress(M.Submittals, 42, 20)] }), cy], { hasTargets: true }))[1].cells[0];

    expect(cell.figures).toBe('target 42');
    expect(cell.percentText).toBe('');
    expect(cell.ariaLabel).toContain('Result withheld: fewer than 5 submittals');
  });

  it('leaves the Unassigned row out', () => {
    const unassigned = { ...row('Unassigned', [6, 3, 1, 0]), recruiterUserId: null, isUnassigned: true };
    const rows = buildTargetRows(report([row('Ann', [20, 12, 4, 3], { targets: [progress(M.Submittals, 42, 20)] }), unassigned], { hasTargets: true }));

    expect(rows.map((r) => r.name)).toEqual(['Ann']);
  });

describe('goals on the funnel (Chunk 62c)', () => {
  const progress = (metric: M, target: number) => ({ metric, perWeek: 14, target, isPersonal: false, actual: 5, percentOfTarget: 10 });

  it('gives each step its own tick, in step order, with the target in words', () => {
    const ann = row('Ann', [20, 12, 4, 3], { targets: [progress(M.Interviews, 21), progress(M.Submittals, 42.857)] });
    const [funnel] = buildFunnelRows(report([ann], { hasTargets: true }));

    expect(funnel.goals).toEqual([{ value: 42.857, label: 'target 42.86' }, { value: 21, label: 'target 21' }, null, null]);
  });

  it('adds the targets to the row\'s accessible name', () => {
    const ann = row('Ann', [20, 12, 4, 3], { targets: [progress(M.Submittals, 42.857), progress(M.Starts, 2)] });
    expect(rowAriaLabel(ann, report([ann], { hasTargets: true }))).toContain('Targets for the range: submittals 42.86, starts 2.');
    expect(rowAriaLabel(row('Bo', [20, 12, 4, 3]), report([]))).not.toContain('Targets');
  });

  it('gives a row with no target, a withheld row and the Unassigned row no ticks', () => {
    const cy = withheld('Cy', 4);
    cy.targets = [progress(M.Submittals, 42)];
    const unassigned = { ...row('Unassigned', [6, 3, 1, 0], { targets: [progress(M.Submittals, 42)] }), recruiterUserId: null, isUnassigned: true };
    const rows = buildFunnelRows(report([row('Ann', [20, 12, 4, 3]), cy, unassigned], { hasTargets: true }));

    expect(rows.map((r) => r.goals)).toEqual([[], [], []]);
  });

  it('says in the summary what the ticks are, only when targets exist', () => {
    expect(describeTeam(report([row('Ann', [20, 12, 4, 3]), row('Bo', [10, 4, 2, 1])], { hasTargets: true }))).toContain('Dashed ticks on the bars mark');
    expect(describeTeam(report([row('Ann', [20, 12, 4, 3]), row('Bo', [10, 4, 2, 1])]))).not.toContain('Dashed');
  });
});
});
