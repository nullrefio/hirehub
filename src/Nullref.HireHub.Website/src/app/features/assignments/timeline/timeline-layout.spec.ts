import { MarginBandConstants } from '../../../api/models/margin-band-constants';
import { AssignmentCancelledByConstants } from '../../../api/models/assignment-cancelled-by-constants';
import { AssignmentMarkerKindConstants } from '../../../api/models/assignment-marker-kind-constants';
import { AssignmentStatusConstants } from '../../../api/models/assignment-status-constants';
import { makeBar, makeMarker, makeRow, makeStory, makeTimeline, TODAY } from './timeline-fixtures';
import {
  PX_PER_DAY,
  TRACK_HEIGHT,
  addMonths,
  assignTracks,
  barAriaLabel,
  beforeEndPhrase,
  buildTableRows,
  buildTimelineLayout,
  buildWindow,
  dayNumber,
  describeTimeline,
  draggedEndDate,
  filterCancelled,
  isoOfDay,
  markerText,
  navigateBars,
  tailStart,
} from './timeline-layout';

const month = { zoom: 'month', group: 'none', colour: 'facility' } as const;

describe('timeline dates', () => {
  it('converts between ISO dates and day numbers without drifting', () => {
    expect(isoOfDay(dayNumber('2026-03-29'))).toBe('2026-03-29');
    expect(dayNumber('2026-10-26') - dayNumber('2026-10-25')).toBe(1);
  });

  it('adds months clamped to the length of the target month', () => {
    expect(addMonths('2026-10-31', 1)).toBe('2026-11-30');
    expect(addMonths('2026-03-15', -1)).toBe('2026-02-15');
    expect(addMonths('2026-12-05', 1)).toBe('2027-01-05');
  });

  it('builds the request window from one month before today', () => {
    expect(buildWindow('2026-10-05', 9)).toEqual({ from: '2026-09-05', to: '2027-06-05' });
    expect(buildWindow('2026-10-05', 18)).toEqual({ from: '2026-09-05', to: '2028-03-05' });
  });
});

describe('wording', () => {
  it('says how long before the end in the right unit', () => {
    expect(beforeEndPhrase(0)).toBe('on the last day');
    expect(beforeEndPhrase(1)).toBe('1 day before end');
    expect(beforeEndPhrase(13)).toBe('13 days before end');
    expect(beforeEndPhrase(45)).toBe('6 weeks before end');
  });

  it('words the credential diamond like the tooltip in the plan', () => {
    expect(markerText(makeMarker())).toBe('BLS expires 20 Nov — 6 weeks before end');
    expect(markerText(makeMarker({ isExpired: true, date: '2026-10-01', daysBeforeEnd: 95 }))).toBe('BLS expired 1 Oct — 14 weeks before end');
    expect(markerText(makeMarker({ kind: AssignmentMarkerKindConstants.JobStart, date: '2026-10-26', daysBeforeEnd: null }))).toBe('Job start 26 Oct');
  });

  it('starts the extension tail the day after the original end, and has none otherwise', () => {
    expect(tailStart('2026-12-21', '2027-01-04')).toBe('2026-12-22');
    expect(tailStart(null, '2027-01-04')).toBeNull();
    expect(tailStart('2027-01-04', '2027-01-04')).toBeNull();
    expect(tailStart('2027-02-01', '2027-01-04')).toBeNull();
  });

  it('reads a bar out in one sentence with its status, dates and markers', () => {
    const bar = makeBar({ extensionCount: 2, originalEndDate: '2026-12-21', markers: [makeMarker()] });
    const label = barAriaLabel('Ada Nurse', bar, [markerText(makeMarker())]);
    expect(label).toContain('Ada Nurse');
    expect(label).toContain('Cedar Grove');
    expect(label).toContain('Active');
    expect(label).toMatch(/21 Sep\w* to 4 Jan/);
    expect(label).toContain('extended 2 times');
    expect(label).toContain('BLS expires 20 Nov');
  });
});

describe('buildTimelineLayout geometry', () => {
  it('places a bar from its first day to the end of its last day', () => {
    const layout = buildTimelineLayout(makeTimeline(), month);
    const ppd = PX_PER_DAY.month;
    const bar = layout.bars[0];
    expect(bar.x).toBe((dayNumber('2026-09-21') - dayNumber('2026-09-05')) * ppd);
    expect(bar.width).toBe((dayNumber('2027-01-04') - dayNumber('2026-09-21') + 1) * ppd);
    expect(layout.width).toBe(layout.dayCount * ppd);
  });

  it('scales with the zoom', () => {
    const quarter = buildTimelineLayout(makeTimeline(), { ...month, zoom: 'quarter' });
    expect(quarter.pxPerDay).toBe(PX_PER_DAY.quarter);
    expect(quarter.width).toBeLessThan(buildTimelineLayout(makeTimeline(), month).width);
  });

  it('draws the today line in the middle of today, or not at all outside the window', () => {
    const layout = buildTimelineLayout(makeTimeline(), month);
    expect(layout.todayX).toBe((dayNumber(TODAY) - dayNumber('2026-09-05')) * 8 + 4);
    expect(buildTimelineLayout(makeTimeline({ today: '2030-01-01' }), month).todayX).toBeNull();
  });

  it('clips a bar that starts before or ends after the window and says so', () => {
    const layout = buildTimelineLayout(makeTimeline({ rows: [makeRow({ bars: [makeBar({ startDate: '2026-08-01', endDate: '2027-08-01' })] })] }), month);
    const bar = layout.bars[0];
    expect(bar.x).toBe(0);
    expect(bar.width).toBe(layout.width);
    expect(bar.clippedStart).toBe(true);
    expect(bar.clippedEnd).toBe(true);
    expect(bar.handleX).toBeNull();
  });

  it('draws the extension as a lighter tail after the original end', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    const ada = layout.bars.find((b) => b.assignmentId === 'ada1')!;
    expect(ada.tail).not.toBeNull();
    expect(ada.tail!.x).toBe((dayNumber('2026-12-22') - dayNumber('2026-09-05')) * 8);
    expect(ada.tail!.x + ada.tail!.width).toBe(ada.x + ada.width);
    expect(ada.mainWidth).toBe(ada.tail!.x - ada.x);
    expect(layout.bars.find((b) => b.assignmentId === 'bea1')!.tail).toBeNull();
  });

  it('keeps the plan of an assignment ended early as an outline after the last day worked', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    const cy = layout.bars.find((b) => b.assignmentId === 'cy1')!;
    expect(cy.planned).not.toBeNull();
    expect(cy.planned!.x).toBe(cy.x + cy.width);
    expect(cy.planned!.width).toBe((dayNumber('2026-11-22') - dayNumber('2026-10-02')) * 8);
    expect(cy.canExtend).toBe(false);
    expect(cy.handleX).toBeNull();
  });

  it('gives the drag handle only to bars that can be extended and whose end is visible', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    const ada = layout.bars.find((b) => b.assignmentId === 'ada1')!;
    expect(ada.handleX).toBe(ada.x + ada.width - 9);
  });

  it('truncates the label to the room in the bar and drops it when there is none', () => {
    const wide = buildTimelineLayout(makeTimeline({ rows: [makeRow({ bars: [makeBar({ facility: 'Cedar Grove Medical Center North Campus' })] })] }), { ...month, zoom: 'quarter' });
    expect(wide.bars[0].label.endsWith('…')).toBe(false);
    const narrow = buildTimelineLayout(makeTimeline({ rows: [makeRow({ bars: [makeBar({ startDate: '2026-10-05', endDate: '2026-10-07' })] })] }), { ...month, zoom: 'quarter' });
    expect(narrow.bars[0].label).toBe('');
    const cut = buildTimelineLayout(makeTimeline({ rows: [makeRow({ bars: [makeBar({ facility: 'A very long facility name indeed', startDate: '2026-10-05', endDate: '2026-10-20' })] })] }), month);
    expect(cut.bars[0].label.endsWith('…')).toBe(true);
    expect(cut.bars[0].label.length).toBeLessThan('A very long facility name indeed'.length);
  });

  it('labels a bar with no facility by its job title', () => {
    const layout = buildTimelineLayout(makeTimeline({ rows: [makeRow({ bars: [makeBar({ facility: null })] })] }), month);
    expect(layout.bars[0].label).toBe('ICU RN nights');
    expect(layout.bars[0].colourSlot).toBe(0);
  });

  it('orders rows by clinician name and keeps one row per clinician', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    expect(layout.rows.map((r) => r.name)).toEqual(['Ada Nurse', 'Bea Cole', 'Cy Dunn', 'Dee Ellis'].sort((a, b) => a.localeCompare(b)));
  });

  it('puts two overlapping bars of one clinician on separate tracks and makes the row taller', () => {
    const rows = [makeRow({ bars: [makeBar({ assignmentId: 'x', startDate: '2026-09-21', endDate: '2026-12-01' }), makeBar({ assignmentId: 'y', startDate: '2026-11-01', endDate: '2027-02-01' })] })];
    const layout = buildTimelineLayout(makeTimeline({ rows }), month);
    const [first, second] = layout.bars;
    expect(second.y - first.y).toBe(TRACK_HEIGHT);
    expect(layout.rows[0].height).toBeGreaterThan(buildTimelineLayout(makeTimeline(), month).rows[0].height);
    expect(assignTracks([{ startDate: '2026-09-01', endDate: '2026-09-30' }, { startDate: '2026-10-01', endDate: '2026-10-30' }])).toEqual([0, 0]);
  });

  it('starts two clinicians on the same day at the same x', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    const bea = layout.bars.find((b) => b.assignmentId === 'bea1')!;
    const dee = layout.bars.find((b) => b.assignmentId === 'dee1')!;
    expect(bea.x).toBe(dee.x);
    expect(bea.y).not.toBe(dee.y);
  });

  it('is empty with no bars and still has an axis', () => {
    const layout = buildTimelineLayout(makeTimeline({ rows: [], facilities: [] }), month);
    expect(layout.isEmpty).toBe(true);
    expect(layout.ticks.length).toBeGreaterThan(0);
    expect(layout.height).toBeGreaterThan(0);
  });
});

describe('buildTimelineLayout markers', () => {
  it('puts a credential diamond in the middle of its day, on the bar edge', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    const ada = layout.bars.find((b) => b.assignmentId === 'ada1')!;
    const marker = ada.markers[0];
    expect(marker.kind).toBe('credential');
    expect(marker.x).toBe((dayNumber('2026-11-20') - dayNumber('2026-09-05')) * 8 + 4);
    expect(marker.y).toBe(ada.y + ada.height);
    expect(marker.x).toBeGreaterThan(ada.x);
    expect(marker.x).toBeLessThan(ada.x + ada.width);
    expect(marker.text).toBe('BLS expires 20 Nov — 6 weeks before end');
  });

  it('puts the job start on the top edge and keeps it a different kind', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    const bea = layout.bars.find((b) => b.assignmentId === 'bea1')!;
    expect(bea.markers.map((m) => m.kind)).toEqual(['jobStart', 'credential']);
    expect(bea.markers[0].y).toBe(bea.y);
    expect(bea.markers[0].text).toBe('Job start 26 Oct');
  });

  it('lists the marker sentences in the screen reader label and the tooltip', () => {
    const ada = buildTimelineLayout(makeStory(), month).bars.find((b) => b.assignmentId === 'ada1')!;
    expect(ada.ariaLabel).toContain('BLS expires 20 Nov — 6 weeks before end');
    expect(ada.tooltip).toContain('BLS expires 20 Nov — 6 weeks before end');
    expect(ada.tooltip.some((l) => l.startsWith('Extended once'))).toBe(true);
  });

  it('marks a lapsed credential as expired', () => {
    const rows = [makeRow({ bars: [makeBar({ markers: [makeMarker({ isExpired: true, date: '2026-10-01', daysBeforeEnd: 95 })] })] })];
    expect(buildTimelineLayout(makeTimeline({ rows }), month).bars[0].markers[0].expired).toBe(true);
  });
});

describe('buildTimelineLayout colour, grouping and ticks', () => {
  it('colours by facility with a different slot per facility, patterns by status', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    const ada = layout.bars.find((b) => b.assignmentId === 'ada1')!;
    const bea = layout.bars.find((b) => b.assignmentId === 'bea1')!;
    expect(ada.colourSlot).not.toBe(bea.colourSlot);
    expect(ada.pattern).toBe('solid');
    expect(bea.pattern).toBe('stripes');
    expect(layout.bars.find((b) => b.assignmentId === 'cy1')!.pattern).toBe('cross');
    expect(layout.legend.map((l) => l.label)).toEqual(['Cedar Grove', 'Mercy General']);
    expect(layout.statusLegend.map((l) => l.label)).toEqual(['Scheduled', 'Active', 'Completed', 'Ended early', 'Cancelled']);
  });

  it('colours by status when asked, with the status legend', () => {
    const layout = buildTimelineLayout(makeStory(), { ...month, colour: 'status' });
    expect(layout.legend.map((l) => l.label)).toEqual(['Scheduled', 'Active', 'Completed', 'Ended early', 'Cancelled']);
    const active = layout.bars.find((b) => b.assignmentId === 'ada1')!;
    const scheduled = layout.bars.find((b) => b.assignmentId === 'bea1')!;
    expect(active.colourSlot).not.toBe(scheduled.colourSlot);
  });

  it('colours by margin band with the band in words on the label, tooltip, aria label and table (Chunk 62a)', () => {
    const rows = [
      makeRow({ candidateId: 'x', name: 'Xia Thin', bars: [makeBar({ assignmentId: 'x1', marginBand: MarginBandConstants.Thin })] }),
      makeRow({ candidateId: 'y', name: 'Yan Strong', bars: [makeBar({ assignmentId: 'y1', marginBand: MarginBandConstants.Strong })] }),
      makeRow({ candidateId: 'z', name: 'Zed None', bars: [makeBar({ assignmentId: 'z1' })] }),
    ];
    const model = makeTimeline({ rows, facilities: ['Cedar Grove'] });
    const layout = buildTimelineLayout(model, { ...month, colour: 'margin' });
    const thin = layout.bars.find((b) => b.assignmentId === 'x1')!;
    const strong = layout.bars.find((b) => b.assignmentId === 'y1')!;
    const none = layout.bars.find((b) => b.assignmentId === 'z1')!;

    expect(thin.colourSlot).not.toBe(strong.colourSlot);
    expect(none.colourSlot).toBe(0);
    expect(thin.label).toContain('Thin:');
    expect(none.label).toContain('No rates:');
    expect(thin.ariaLabel).toContain('Thin margin');
    expect(thin.tooltip).toContain('Thin margin');
    expect(none.ariaLabel).not.toContain('margin');
    expect(layout.legend.map((l) => l.label)).toEqual(['Thin margin', 'Healthy margin', 'Strong margin', 'No rates']);
    expect(buildTableRows(layout, model).map((r) => r.margin)).toEqual(['Thin margin', 'Strong margin', '']);
  });

  it('never gives a facility the red slot kept for the diamonds', () => {
    const names = Array.from({ length: 12 }, (_, i) => `Facility ${String.fromCharCode(65 + i)}`);
    const rows = names.map((n, i) => makeRow({ candidateId: `c${i}`, name: `Nurse ${i}`, bars: [makeBar({ assignmentId: `a${i}`, facility: n })] }));
    const layout = buildTimelineLayout(makeTimeline({ rows, facilities: names }), month);
    expect(Math.max(...layout.bars.map((b) => b.colourSlot))).toBeLessThanOrEqual(7);
    expect(Math.min(...layout.bars.map((b) => b.colourSlot))).toBeGreaterThanOrEqual(1);
  });

  it('groups into swimlanes by facility with a header per lane, "No facility" last', () => {
    const story = makeStory();
    story.rows[3].bars[0].facility = null;
    const layout = buildTimelineLayout(story, { ...month, group: 'facility' });
    expect(layout.lanes.map((l) => l.label)).toEqual(['Cedar Grove', 'Mercy General', 'No facility']);
    expect(layout.lanes.every((l) => l.showHeader && l.headerHeight > 0)).toBe(true);
    expect(layout.lanes[0].count).toBe(2);
    const headerEnds = layout.lanes.map((l) => l.headerY + l.headerHeight);
    expect(layout.lanes[0].rows[0].y).toBe(headerEnds[0]);
  });

  it('groups by recruiter', () => {
    const layout = buildTimelineLayout(makeStory(), { ...month, group: 'recruiter' });
    expect(layout.lanes.map((l) => l.label)).toEqual(['Maya Recruiter', 'Omar Recruiter', 'No recruiter']);
    expect(layout.lanes[0].rows.map((r) => r.name)).toEqual(['Ada Nurse', 'Cy Dunn']);
  });

  it('shows a clinician in each lane they have a bar in', () => {
    const story = makeStory();
    story.rows[0].bars.push(makeBar({ assignmentId: 'ada2', startDate: '2027-02-01', endDate: '2027-04-01', facility: 'Mercy General' }));
    const layout = buildTimelineLayout(story, { ...month, group: 'facility' });
    expect(layout.lanes.map((l) => l.rows.some((r) => r.candidateId === 'ada'))).toEqual([true, true]);
  });

  it('has no lane headers without grouping', () => {
    const layout = buildTimelineLayout(makeStory(), month);
    expect(layout.lanes).toHaveLength(1);
    expect(layout.lanes[0].showHeader).toBe(false);
    expect(layout.rows[0].y).toBe(layout.axisHeight);
  });

  it('labels months, adds weekly ticks only in month zoom, and puts the year on January', () => {
    const monthTicks = buildTimelineLayout(makeTimeline(), month).ticks;
    expect(monthTicks.filter((t) => t.kind === 'week').length).toBeGreaterThan(30);
    expect(monthTicks.find((t) => t.kind === 'month')!.label).toBe('Oct 2026');
    expect(monthTicks.find((t) => t.kind === 'week')!.label).toBe('7');
    const quarterTicks = buildTimelineLayout(makeTimeline(), { ...month, zoom: 'quarter' }).ticks;
    expect(quarterTicks.every((t) => t.kind === 'month')).toBe(true);
    expect(quarterTicks.find((t) => t.date === '2027-01-01')!.label).toBe('Jan 2027');
    expect(quarterTicks.find((t) => t.date === '2026-11-01')!.label).toBe('Nov');
  });
});

describe('navigateBars', () => {
  const layout = buildTimelineLayout(
    makeTimeline({
      rows: [
        makeRow({ candidateId: 'a', name: 'Ada', bars: [makeBar({ assignmentId: 'a1', startDate: '2026-09-10', endDate: '2026-10-10' }), makeBar({ assignmentId: 'a2', startDate: '2026-11-01', endDate: '2026-12-01' }), makeBar({ assignmentId: 'a3', startDate: '2027-01-01', endDate: '2027-02-01' })] }),
        makeRow({ candidateId: 'b', name: 'Bea', bars: [makeBar({ assignmentId: 'b1', startDate: '2026-09-12', endDate: '2026-10-12' }), makeBar({ assignmentId: 'b2', startDate: '2026-11-03', endDate: '2026-12-03' })] }),
        makeRow({ candidateId: 'c', name: 'Cy', bars: [makeBar({ assignmentId: 'c1', startDate: '2026-12-20', endDate: '2027-01-20' })] }),
      ],
    }),
    month,
  );

  it('moves along a row with Left and Right and stops at the ends', () => {
    expect(navigateBars(layout, 'a1', 'ArrowRight')).toBe('a2');
    expect(navigateBars(layout, 'a2', 'ArrowLeft')).toBe('a1');
    expect(navigateBars(layout, 'a1', 'ArrowLeft')).toBeNull();
    expect(navigateBars(layout, 'a3', 'ArrowRight')).toBeNull();
  });

  it('jumps to the first and last bar of the row', () => {
    expect(navigateBars(layout, 'a2', 'Home')).toBe('a1');
    expect(navigateBars(layout, 'a2', 'End')).toBe('a3');
    expect(navigateBars(layout, 'a1', 'Home')).toBeNull();
  });

  it('moves between rows to the bar nearest in time', () => {
    expect(navigateBars(layout, 'a1', 'ArrowDown')).toBe('b1');
    expect(navigateBars(layout, 'a2', 'ArrowDown')).toBe('b2');
    expect(navigateBars(layout, 'b2', 'ArrowDown')).toBe('c1');
    expect(navigateBars(layout, 'b1', 'ArrowUp')).toBe('a1');
    expect(navigateBars(layout, 'a1', 'ArrowUp')).toBeNull();
    expect(navigateBars(layout, 'c1', 'ArrowDown')).toBeNull();
  });

  it('knows nothing about a bar that is not there', () => {
    expect(navigateBars(layout, 'nope', 'ArrowRight')).toBeNull();
  });
});

describe('draggedEndDate', () => {
  it('moves the end by whole days, rounding to the nearest', () => {
    expect(draggedEndDate('2027-01-04', 80, 8, '2027-06-05')).toBe('2027-01-14');
    expect(draggedEndDate('2027-01-04', 83, 8, '2027-06-05')).toBe('2027-01-14');
    expect(draggedEndDate('2027-01-04', 85, 8, '2027-06-05')).toBe('2027-01-15');
  });

  it('proposes nothing for a click, a drag back or a drag under half a day', () => {
    expect(draggedEndDate('2027-01-04', 0, 8, '2027-06-05')).toBeNull();
    expect(draggedEndDate('2027-01-04', -40, 8, '2027-06-05')).toBeNull();
    expect(draggedEndDate('2027-01-04', 3, 8, '2027-06-05')).toBeNull();
  });

  it('holds the proposal to the end of the window', () => {
    expect(draggedEndDate('2027-06-01', 800, 8, '2027-06-05')).toBe('2027-06-05');
    expect(draggedEndDate('2027-06-05', 80, 8, '2027-06-05')).toBeNull();
  });
});

describe('summary and table', () => {
  it('summarises the timeline in one sentence', () => {
    const text = describeTimeline(makeStory());
    expect(text).toMatch(/^4 assignments for 4 clinicians between 5 Sep\w* 2026 and 5 Jun\w* 2027; 2 credentials expire inside an assignment\.$/);
  });

  it('counts the active assignments that end within 30 days', () => {
    const rows = [makeRow({ bars: [makeBar({ endDate: '2026-10-20' })] })];
    expect(describeTimeline(makeTimeline({ rows }))).toContain('1 ends within 30 days');
  });

  it('says plainly when there is nothing', () => {
    expect(describeTimeline(makeTimeline({ rows: [] }))).toMatch(/^No assignments between/);
  });

  it('lists every bar in words, with notes and markers', () => {
    const story = makeStory();
    const rows = buildTableRows(buildTimelineLayout(story, month), story);
    expect(rows).toHaveLength(4);
    const ada = rows.find((r) => r.name === 'Ada Nurse')!;
    expect(ada.status).toBe('Active');
    expect(ada.notes).toEqual(['Extended once, original end 21 Dec']);
    expect(ada.markers).toEqual(['BLS expires 20 Nov — 6 weeks before end']);
    expect(rows.find((r) => r.name === 'Cy Dunn')!.notes).toEqual(['Planned end was 22 Nov']);
  });

  it('has no money anywhere in what it hands to the page', () => {
    const story = makeStory();
    const text = JSON.stringify([buildTimelineLayout(story, month), buildTableRows(buildTimelineLayout(story, month), story)]);
    expect(text).not.toMatch(/rate|\$\d/i);
    // Without ViewRates the server sends no band, so nothing about margin is in the layout or the table (Chunk 62a).
    expect(text).not.toMatch(/"marginBand":"|"margin":"[^"]/);
    expect(AssignmentStatusConstants.Active).toBe('Active');
  });
});

describe('cancelled placements (Chunk 67a)', () => {
  const cancelled = () =>
    makeRow({
      candidateId: 'dot',
      name: 'Dot Pell',
      bars: [
        makeBar({
          assignmentId: 'dot1',
          ticketId: 'tDot',
          startDate: '2026-11-02',
          endDate: '2027-01-31',
          status: AssignmentStatusConstants.Cancelled,
          canExtend: false,
          cancelledBy: AssignmentCancelledByConstants.Facility,
          cancellationReasonName: 'Census low',
        }),
      ],
    });
  const withCancelled = () => makeTimeline({ rows: [makeRow(), cancelled()] });

  it('draws a cancelled bar hollow, with a "Cancelled ·" label, and no extension handle', () => {
    const layout = buildTimelineLayout(withCancelled(), month);
    const dot = layout.bars.find((b) => b.assignmentId === 'dot1')!;
    expect(dot.pattern).toBe('hollow');
    expect(dot.hollow).toBe(true);
    expect(dot.label.startsWith('Cancelled ·')).toBe(true);
    expect(dot.handleX).toBeNull();
    expect(layout.bars.find((b) => b.assignmentId === 'a1')!.hollow).toBe(false);
  });

  it('lists Cancelled in the status legend with the hollow look', () => {
    const entry = buildTimelineLayout(withCancelled(), month).statusLegend.find((l) => l.label === 'Cancelled');
    expect(entry?.pattern).toBe('hollow');
  });

  it('says it was cancelled before the start, who and why in the aria label and the tooltip', () => {
    const dot = buildTimelineLayout(withCancelled(), month).bars.find((b) => b.assignmentId === 'dot1')!;
    expect(dot.ariaLabel).toContain('cancelled before start · Facility · Census low');
    expect(dot.tooltip).toContain('Cancelled before start · Facility · Census low');
  });

  it('keeps a cancelled placement from before the fall-off record readable with no party or reason', () => {
    const old = makeTimeline({ rows: [makeRow({ bars: [makeBar({ status: AssignmentStatusConstants.Cancelled })] })] });
    const bar = buildTimelineLayout(old, month).bars[0];
    expect(bar.ariaLabel).toContain('cancelled before start,');
    expect(bar.ariaLabel).not.toContain('undefined');
  });

  it('has the cancelled bar in the table with who and why, and counts it in the sentence', () => {
    const model = withCancelled();
    const rows = buildTableRows(buildTimelineLayout(model, month), model);
    const dot = rows.find((r) => r.name === 'Dot Pell')!;
    expect(dot.status).toBe('Cancelled');
    expect(dot.notes).toEqual(['Cancelled before start · Facility · Census low']);
    expect(describeTimeline(model)).toContain('1 was cancelled before the start');
  });

  it('leaves the cancelled bars, and a clinician with nothing else, out when "Show cancelled" is off', () => {
    const model = filterCancelled(withCancelled(), false);
    expect(model.rows.map((r) => r.name)).toEqual(['Ada Nurse']);
    const layout = buildTimelineLayout(model, month);
    expect(layout.bars.map((b) => b.assignmentId)).toEqual(['a1']);
    expect(buildTableRows(layout, model)).toHaveLength(1);
    expect(filterCancelled(withCancelled(), true).rows).toHaveLength(2);
  });
});
