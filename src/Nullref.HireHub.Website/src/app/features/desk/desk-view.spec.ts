import { DeskMetricConstants } from '../../api/models/desk-metric-constants';
import { DeskTodoKindConstants } from '../../api/models/desk-todo-kind-constants';
import { DeskTrendConstants } from '../../api/models/desk-trend-constants';
import { shortDate } from '../../shared/components/charts/chart-scale';
import { makeMetric, makeModel, WEEK_STARTS } from './desk-fixtures';
import {
  COUNTING_RULES_FOOTER,
  METRIC_ORDER,
  METRIC_TEXT,
  agoText,
  bookedGpTile,
  clearToStartTile,
  credentialsTile,
  spreadTile,
  metricTile,
  metricTiles,
  todoGroups,
  todoHeadline,
  todoItemView,
  trendOf,
  weekSummary,
  weekTable,
} from './desk-view';

describe('spreadTile (Chunk 62a)', () => {
  const spread = { weekStartsOn: '2026-10-05', weekEndsOn: '2026-10-11', mySpread: 1234.6, myAssignmentCount: 4, myThinCount: 1, myAssignmentsWithoutRates: 0, thinBelow: 0.15 };

  it('writes whole dollars, the thin count and the assignments as words', () => {
    expect(spreadTile(spread)).toEqual({ value: '$1,235', caption: 'a week, 4 assignments', note: '1 of 4 deals are thin, under 15% of the bill', progress: null });
  });

  it('says so when there are no thin deals, flags assignments without rates, and adds the team figure when sent', () => {
    const tile = spreadTile({ ...spread, myThinCount: 0, myAssignmentCount: 1, myAssignmentsWithoutRates: 2, teamSpread: 9000, teamAssignmentCount: 8, teamThinCount: 1 });
    expect(tile.caption).toBe('a week, 1 assignment');
    expect(tile.note).toBe('No thin deals; 2 without rates left out; whole team $9,000');
  });
});

describe('bookedGpTile (Chunk 64a)', () => {
  const gp = { weeks: 13, extensionRate: 0.38, myContracted: 41230.4, myUpside: 4810.2, myAssignmentCount: 6, myEndingCount: 2 };

  it('writes whole dollars, the upside as words and a link that opens the Owner tab', () => {
    expect(bookedGpTile(gp)).toEqual({
      label: 'GP booked, next 13 weeks',
      value: '$41,230',
      caption: '+$4,810 if the 2 ending are extended',
      note: '6 assignments',
      link: '/analytics',
      linkParams: { tab: 'owner' },
    });
  });

  it('says so when nothing ends, uses singular words, and adds the team figures when sent', () => {
    const tile = bookedGpTile({ ...gp, myAssignmentCount: 1, myEndingCount: 1, teamContracted: 200000, teamUpside: 30000, teamExpected: 211400 });
    expect(tile.caption).toBe('+$4,810 if the 1 ending is extended');
    expect(tile.note).toBe('1 assignment; whole team $200,000 contracted; $211,400 expected');
    expect(bookedGpTile({ ...gp, myEndingCount: 0, myUpside: 0, teamContracted: 90000 }).caption).toBe('no assignments ending in this time');
  });
});

describe('clearToStartTile (Chunk 64b)', () => {
  it('says how many starts are not clear, with the GP at risk as words only when the server sent it', () => {
    expect(clearToStartTile({ days: 14, myCount: 3, myGpAtRisk: 11400.4 })).toEqual({
      label: 'Starting soon, not clear',
      value: '3 starts not clear',
      caption: '$11,400 GP at risk',
      note: 'Starting in the next 14 days with a required credential missing',
      link: '/queues',
      linkParams: { queue: 'ClearToStart', mine: '1' },
    });
    expect(clearToStartTile({ days: 14, myCount: 2 }).caption).toBe('');
    expect(clearToStartTile({ days: 14, myCount: 2, myGpAtRisk: null }).caption).toBe('');
  });

  it('uses the singular and says so when everything is clear', () => {
    expect(clearToStartTile({ days: 14, myCount: 1 }).value).toBe('1 start not clear');
    expect(clearToStartTile({ days: 14, myCount: 0 }).note).toBe('Every start in the next 14 days is clear');
  });
});

describe('target progress on the tiles (Chunk 62b)', () => {
  it('has no progress on any tile when the server sent no target, so the tiles look as they did', () => {
    expect(metricTiles(makeModel()).map((t) => t.progress)).toEqual([null, null, null, null]);
  });

  it('shows this week against the weekly target, naming whose target it is', () => {
    const model = makeModel();
    model.metrics[0] = { ...model.metrics[0], target: 10, targetIsPersonal: true };
    model.metrics[1] = { ...model.metrics[1], target: 5, targetIsPersonal: false };

    const [submittals, interviews, offers] = metricTiles(model);

    expect(submittals.progress).toMatchObject({ figures: '3 / 10', percent: 30, met: false, text: '30% of your weekly target' });
    expect(interviews.progress).toMatchObject({ figures: '1 / 5', percent: 20, text: '20% of the team weekly target' });
    expect(offers.progress).toBeNull();
  });

  it('marks a met target in words', () => {
    const model = makeModel();
    model.metrics[2] = { ...model.metrics[2], target: 1, targetIsPersonal: false };

    expect(metricTiles(model)[2].progress).toMatchObject({ met: true, text: '100% of the team weekly target, met' });
  });

  it('writes the spread tile target in dollars', () => {
    const spread = { weekStartsOn: '2026-10-05', weekEndsOn: '2026-10-11', mySpread: 5240, myAssignmentCount: 5, myThinCount: 0, myAssignmentsWithoutRates: 0, thinBelow: 0.15, target: 4500, targetIsPersonal: true };
    expect(spreadTile(spread).progress).toMatchObject({ figures: '$5,240 / $4,500', met: true, text: '116% of your weekly target, met' });
  });
});

describe('desk-view', () => {
  it('shows the four tiles in a fixed order whatever order the server sent', () => {
    const model = makeModel();
    model.metrics.reverse();
    expect(metricTiles(model).map((t) => t.metric)).toEqual(METRIC_ORDER);
  });

  it('leaves out a tile the server did not send', () => {
    const model = makeModel();
    model.metrics = model.metrics.filter((m) => m.metric !== DeskMetricConstants.Offers);
    expect(metricTiles(model).map((t) => t.label)).toEqual(['Submittals', 'Interviews', 'Starts']);
  });

  it('builds a tile with counts only, a worded trend and a 12-point series', () => {
    const tile = metricTile(makeModel().metrics[0]);
    expect(tile.value).toBe(3);
    expect(tile.caption).toBe('this week');
    expect(tile.trend.text).toBe('Up 2 on last week at this point');
    expect(tile.series).toHaveLength(12);
    expect(tile.seriesLabels[0]).toBe(shortDate(WEEK_STARTS[0]));
    expect(tile.note).toBe('2 submittals in all of last week');
    expect(JSON.stringify(tile)).not.toContain('%');
  });

  it('maps the server trend onto the tile trend', () => {
    expect([trendOf(DeskTrendConstants.Up), trendOf(DeskTrendConstants.Down), trendOf(DeskTrendConstants.Level)]).toEqual(['up', 'down', 'level']);
  });

  it('summarises the week in words with the right singular', () => {
    expect(weekSummary(makeModel())).toBe('This week so far: 3 submittals, 1 interview, 1 offer, 0 starts.');
    expect(weekSummary(makeModel({ metrics: [] }))).toBe('');
  });

  it('states every rule, and the Submittals rule is honest that there is no submit stage', () => {
    for (const key of METRIC_ORDER) expect(METRIC_TEXT[key].rule.length).toBeGreaterThan(20);
    expect(METRIC_TEXT[DeskMetricConstants.Submittals].rule).toContain('first move into a "Submitted to client" stage');
    expect(METRIC_TEXT[DeskMetricConstants.Starts].rule).toContain('not the first day on the job');
    expect(COUNTING_RULES_FOOTER).toContain('counted once');
  });

  it('words the credentials tile', () => {
    expect(credentialsTile({ expiringSoon: 3, alreadyExpired: 1, days: 30 })).toEqual({
      value: 3,
      caption: 'in the next 30 days',
      note: '1 already expired and not renewed',
    });
    expect(credentialsTile({ expiringSoon: 0, alreadyExpired: 0, days: 30 }).note).toBe('None already expired');
  });

  it('writes the to-do headline', () => {
    expect(todoHeadline(0)).toBe('Nothing on your to-do list.');
    expect(todoHeadline(1)).toBe('1 thing to do.');
    expect(todoHeadline(14)).toBe('14 things to do.');
  });

  it('counts calendar days ago', () => {
    const now = '2026-10-06T09:00:00Z';
    expect(agoText('2026-10-06T01:00:00Z', now)).toBe('today');
    expect(agoText('2026-10-05T23:00:00Z', now)).toBe('yesterday');
    expect(agoText('2026-10-01T10:00:00Z', now)).toBe('5 days ago');
    expect(agoText(null, now)).toBe('');
  });

  it('builds the to-do groups with their links and a "showing N of M" line only when cut', () => {
    const groups = todoGroups(makeModel());
    expect(groups.map((g) => g.kind)).toEqual([
      DeskTodoKindConstants.Stalled,
      DeskTodoKindConstants.ScorecardOwed,
      DeskTodoKindConstants.UnreadMessage,
      DeskTodoKindConstants.EndingSoon,
      DeskTodoKindConstants.AwaitingClient,
    ]);
    const stalled = groups[0];
    expect(stalled.more).toBe('Showing 1 of 12.');
    expect(stalled.items[0].route).toEqual(['/tickets', 't1']);
    expect(stalled.items[0].detail).toBe('ICU RN · Screen: 9 days in the stage, target 5');
    expect(stalled.seeAll).toEqual({ label: 'Open the past-target queue', route: ['/queues'], queryParams: { queue: 'PastTarget', mine: '1' } });
    expect(groups[1].seeAll).toEqual({ label: 'Open the feedback-owed queue', route: ['/queues'], queryParams: { queue: 'FeedbackOwed', mine: '1' } });
    expect(groups[2].seeAll).toEqual({ label: 'Open messages', route: ['/messages'] });
    expect(groups[3].seeAll).toEqual({ label: 'Open the ending-soon queue', route: ['/queues'], queryParams: { queue: 'EndingSoon', mine: '1' } });
    expect(groups[1].items).toEqual([]);
    expect(groups[1].more).toBeNull();
    expect(groups[2].items[0].detail).toBe('2 unread messages, latest yesterday');
    expect(groups[2].items[0].route).toEqual(['/messages', 'c1']);
    expect(groups[3].items[0].detail).toContain('1 day left');
    expect(groups[3].items[0].detail).toContain(`last day ${shortDate('2026-10-07')}`);
    expect(groups[4].title).toBe('Awaiting client');
    expect(groups[4].items[0].detail).toBe('ICU RN · sent to Jo Ortiz 4 days ago: No reply 4d');
    expect(groups[4].items[0].route).toEqual(['/tickets', 't2']);
    expect(groups[4].seeAll).toEqual({ label: 'Open the awaiting-client queue', route: ['/queues'], queryParams: { queue: 'AwaitingClient', mine: '1' } });
  });

  it('writes an awaiting-client line without a contact or a link when the server sent neither', () => {
    const line = todoItemView(DeskTodoKindConstants.AwaitingClient, { title: 'Di', at: '2026-10-05T09:00:00Z', days: 2 }, '2026-10-06T09:00:00Z', 3);
    expect(line.detail).toBe('sent yesterday: No reply 2d');
    expect(line.route).toBeNull();
    expect(line.key).toBe('awaiting-3');
  });

  it('links a scorecard to its submission page only when both ids are known', () => {
    const full = todoItemView(DeskTodoKindConstants.ScorecardOwed, { title: 'Dee', ticketId: 't', interviewPanelId: 'p', at: '2026-10-04T10:00:00Z' }, '2026-10-06T09:00:00Z', 0);
    expect(full.route).toEqual(['/tickets', 't', 'interview-panels', 'p', 'kit', 'submission']);
    expect(full.detail).toBe('interview ended 2 days ago');
    const partial = todoItemView(DeskTodoKindConstants.ScorecardOwed, { title: 'Dee', ticketId: 't' }, '2026-10-06T09:00:00Z', 0);
    expect(partial.route).toBeNull();
  });

  it('turns the 12 weeks into a table with the current week flagged', () => {
    const rows = weekTable(makeModel());
    expect(rows).toHaveLength(12);
    expect(rows[11]).toMatchObject({ startsOn: '2026-10-05', isCurrentWeek: true, counts: [3, 1, 1, 0] });
    expect(rows[0].isCurrentWeek).toBe(false);
    expect(weekTable(makeModel({ metrics: [] }))).toEqual([]);
    expect(makeMetric(DeskMetricConstants.Offers, [1]).weeks[11].count).toBe(1);
  });
});
