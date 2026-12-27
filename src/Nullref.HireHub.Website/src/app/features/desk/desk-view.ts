import { deskQueueLink, queueQueryParams } from '../queues/queue-view';
import { DeskClearToStartModel } from '../../api/models/desk-clear-to-start-model';
import { DeskCredentialsModel } from '../../api/models/desk-credentials-model';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';
import { DeskMetricConstants } from '../../api/models/desk-metric-constants';
import { DeskMetricModel } from '../../api/models/desk-metric-model';
import { DeskModel } from '../../api/models/desk-model';
import { DeskTodoGroupModel } from '../../api/models/desk-todo-group-model';
import { DeskTodoItemModel } from '../../api/models/desk-todo-item-model';
import { DeskTodoKindConstants } from '../../api/models/desk-todo-kind-constants';
import { DeskBookedGpModel } from '../../api/models/desk-booked-gp-model';
import { DeskSpreadModel } from '../../api/models/desk-spread-model';
import { DeskTrendConstants } from '../../api/models/desk-trend-constants';
import { shortDate } from '../../shared/components/charts/chart-scale';
import { KpiProgress, KpiTrend, KpiTrendView, progressView, targetNumber, trendView } from '../../shared/components/charts/kpi-tile-model';
import { isGoalValue } from '../../shared/components/charts/goal-line-model';
import { SparkGoal } from '../../shared/components/charts/sparkline-model';
import { countText } from '../../shared/components/charts/sparkline-model';
import { daysLeftText } from '../assignments/ending-soon/ending-soon-view';

/**
 * Pure helpers for the My Desk page (Chunk 55a). Nothing here touches Angular, the clock or the network, so the words and links on the page are unit-tested without a component.
 * Every number is a count (no rates: the groups are small), every arrow comes with words, and the milestone mapping is stated on the page exactly as the server counts it.
 */

export interface MetricText {
  label: string;
  /** What a count counts, in the plural. */
  noun: string;
  /** One sentence for the "How these are counted" panel. */
  rule: string;
}

export const METRIC_ORDER: DeskMetricConstants[] = [
  DeskMetricConstants.Submittals,
  DeskMetricConstants.Interviews,
  DeskMetricConstants.Offers,
  DeskMetricConstants.Starts,
];

export const METRIC_TEXT: Record<DeskMetricConstants, MetricText> = {
  [DeskMetricConstants.Submittals]: {
    label: 'Submittals',
    noun: 'submittals',
    rule: 'Applications sent to the client for the first time: the first move into a "Submitted to client" stage. A pipeline without that stage counts the first stage past screening instead (an Assessment, Interview, Onsite, Offer or Hired stage), the nearest fit it has.',
  },
  [DeskMetricConstants.Interviews]: {
    label: 'Interviews',
    noun: 'interviews',
    rule: 'Applications that reached an Interview or Onsite stage for the first time.',
  },
  [DeskMetricConstants.Offers]: {
    label: 'Offers',
    noun: 'offers',
    rule: 'Applications that reached an Offer stage for the first time.',
  },
  [DeskMetricConstants.Starts]: {
    label: 'Starts',
    noun: 'starts',
    rule: 'Applications that reached a Hired stage for the first time. That is the day the placement was recorded, not the first day on the job.',
  },
};

export const COUNTING_RULES_FOOTER =
  'Each application is counted once, the first time it reaches the point; moving it back and forth never counts twice, and a stage that a move jumped over is not counted. Weeks run Monday to Sunday. Counts cover the applications assigned to you and the ones on jobs you run (recruiter or coordinator).';

export interface TileView {
  metric: DeskMetricConstants;
  label: string;
  value: number;
  caption: string;
  trend: KpiTrendView;
  series: number[];
  seriesLabels: string[];
  noun: string;
  /** Last week in full, for the note line. */
  note: string;
  /** Chunk 62b: this week against the weekly target in force; null when there is none and the tile looks as it always did. */
  progress: KpiProgress | null;
  /** Chunk 62c: the weekly target in force as a dashed line on the sparkline (with its words under it); null without a target. */
  goal: SparkGoal | null;
}

/** Chunk 62c: the sparkline's goal. The server sends the target in force today, so the line is the current target for every week shown (a target that changed in the 12 weeks is not redrawn per week). */
export function weeklyGoal(target: number | null | undefined, personal: boolean): SparkGoal | null {
  if (!isGoalValue(target)) return null;
  return { value: target, label: `${personal ? 'your' : 'team'} target ${targetNumber(target)} a week` };
}

export function trendOf(trend: DeskTrendConstants): KpiTrend {
  return trend === DeskTrendConstants.Up ? 'up' : trend === DeskTrendConstants.Down ? 'down' : 'level';
}

/** A week's label: its Monday as "5 Mar". */
export function weekLabel(startsOn: string): string {
  return shortDate(startsOn);
}

export function metricTile(metric: DeskMetricModel): TileView {
  const text = METRIC_TEXT[metric.metric];
  return {
    metric: metric.metric,
    label: text.label,
    value: metric.thisWeek,
    caption: 'this week',
    trend: trendView(trendOf(metric.trend), metric.thisWeek, metric.lastWeekToDate),
    series: metric.weeks.map((w) => w.count),
    seriesLabels: metric.weeks.map((w) => weekLabel(w.startsOn)),
    noun: text.noun,
    note: `${countText(metric.lastWeek, text.noun)} in all of last week`,
    progress: progressView(metric.thisWeek, metric.target, metric.targetIsPersonal === true),
    goal: weeklyGoal(metric.target, metric.targetIsPersonal === true),
  };
}

export function metricTiles(model: DeskModel): TileView[] {
  const byMetric = new Map(model.metrics.map((m) => [m.metric, m] as const));
  return METRIC_ORDER.flatMap((key) => {
    const found = byMetric.get(key);
    return found ? [metricTile(found)] : [];
  });
}

export interface CredentialsTileView {
  value: number;
  caption: string;
  note: string;
}

export function credentialsTile(credentials: DeskCredentialsModel): CredentialsTileView {
  return {
    value: credentials.expiringSoon,
    caption: `in the next ${credentials.days} days`,
    note: credentials.alreadyExpired > 0 ? `${credentials.alreadyExpired} already expired and not renewed` : 'None already expired',
  };
}

/** Chunk 62a: the "Weekly spread" tile (only for a viewer who holds ViewRates, so the server sends it or not). */
export interface SpreadTileView {
  value: string;
  caption: string;
  note: string;
  /** Chunk 62b: the week's spread against the weekly spread target in force; null when there is none. */
  progress: KpiProgress | null;
}

const dollarsText = (n: number) => `$${Math.round(n).toLocaleString('en-US')}`;

export function spreadTile(spread: DeskSpreadModel): SpreadTileView {
  const parts: string[] = [];
  parts.push(spread.myThinCount > 0 ? `${spread.myThinCount} of ${spread.myAssignmentCount} ${spread.myAssignmentCount === 1 ? 'deal is' : 'deals are'} thin, under ${Math.round(spread.thinBelow * 100)}% of the bill` : 'No thin deals');
  if (spread.myAssignmentsWithoutRates > 0) {
    parts.push(`${spread.myAssignmentsWithoutRates} without rates left out`);
  }
  if (spread.teamSpread !== null && spread.teamSpread !== undefined) {
    parts.push(`whole team ${dollarsText(spread.teamSpread)}`);
  }
  return {
    value: dollarsText(spread.mySpread),
    caption: `a week, ${spread.myAssignmentCount} ${spread.myAssignmentCount === 1 ? 'assignment' : 'assignments'}`,
    note: parts.join('; '),
    progress: progressView(spread.mySpread, spread.target, spread.targetIsPersonal === true, dollarsText),
  };
}

/** Chunk 64a: the "GP booked, next 13 weeks" tile (only for a viewer who holds ViewRates): the caller's own contracted gross profit, the upside if the assignments ending are extended, and the team figure in words. It opens the Owner tab. */
export interface BookedGpTileView {
  label: string;
  value: string;
  caption: string;
  note: string;
  link: string;
  linkParams: Record<string, string>;
}

export function bookedGpTile(bookedGp: DeskBookedGpModel): BookedGpTileView {
  const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;
  const parts = [plural(bookedGp.myAssignmentCount, 'assignment', 'assignments')];
  if (bookedGp.teamContracted !== null && bookedGp.teamContracted !== undefined) {
    parts.push(`whole team ${dollarsText(bookedGp.teamContracted)} contracted`);
    if (bookedGp.teamExpected !== null && bookedGp.teamExpected !== undefined) parts.push(`${dollarsText(bookedGp.teamExpected)} expected`);
  }
  return {
    label: `GP booked, next ${bookedGp.weeks} weeks`,
    value: dollarsText(bookedGp.myContracted),
    caption: bookedGp.myEndingCount > 0 ? `+${dollarsText(bookedGp.myUpside)} if the ${bookedGp.myEndingCount} ending ${bookedGp.myEndingCount === 1 ? 'is' : 'are'} extended` : 'no assignments ending in this time',
    note: parts.join('; '),
    link: '/analytics',
    linkParams: { tab: 'owner' },
  };
}

/** Chunk 64b: the "starts not clear" tile: the caller's own assignments starting soon that are missing a required credential, with the gross profit at risk only for a viewer who holds ViewRates. It opens the Queues page on that queue, limited to their own tickets. */
export interface ClearToStartTileView {
  label: string;
  value: string;
  caption: string;
  note: string;
  link: string;
  linkParams: Record<string, string>;
}

export function clearToStartTile(model: DeskClearToStartModel): ClearToStartTileView {
  const n = model.myCount;
  const hasGp = model.myGpAtRisk !== null && model.myGpAtRisk !== undefined;
  return {
    label: 'Starting soon, not clear',
    value: `${n} ${n === 1 ? 'start' : 'starts'} not clear`,
    caption: hasGp ? `${dollarsText(model.myGpAtRisk as number)} GP at risk` : '',
    note: n === 0 ? `Every start in the next ${model.days} days is clear` : `Starting in the next ${model.days} days with a required credential missing`,
    link: '/queues',
    linkParams: queueQueryParams({ type: 'kind', kind: QueueKindConstants.ClearToStart }, true),
  };
}

/** "This week so far: 2 submittals, 1 interview, 0 offers, 0 starts." */
export function weekSummary(model: DeskModel): string {
  const parts = metricTiles(model).map((t) => countText(t.value, t.noun));
  return parts.length ? `This week so far: ${parts.join(', ')}.` : '';
}

export function todoHeadline(total: number): string {
  if (total === 0) return 'Nothing on your to-do list.';
  return total === 1 ? '1 thing to do.' : `${total} things to do.`;
}

// ---- the to-do list

export interface TodoItemView {
  key: string;
  title: string;
  detail: string;
  /** Router commands for the line's link, or null when there is nowhere to go. */
  route: string[] | null;
}

export interface TodoGroupView {
  kind: DeskTodoKindConstants;
  title: string;
  /** The words for an empty group. */
  empty: string;
  total: number;
  items: TodoItemView[];
  /** "Showing 10 of 14." when the list is cut; null otherwise. */
  more: string | null;
  seeAll: SeeAllLink | null;
}

/** The link under a group to the page that lists all of it; `queryParams` narrows that page to the same rows (58b). */
export interface SeeAllLink {
  label: string;
  route: string[];
  queryParams?: Record<string, string>;
}

interface GroupText {
  title: string;
  empty: string;
  seeAll: SeeAllLink | null;
}

/** Chunk 60b: a group's "See all" opens the matching queue, narrowed to the viewer's own tickets. */
function queueLink(label: string, kind: DeskTodoKindConstants): SeeAllLink | null {
  const link = deskQueueLink(kind);
  return link ? { label, route: link.route, queryParams: link.queryParams } : null;
}

const GROUP_TEXT: Record<DeskTodoKindConstants, GroupText> = {
  [DeskTodoKindConstants.Stalled]: {
    title: 'Stalled candidates',
    empty: "No candidate is past their stage's target days.",
    seeAll: queueLink('Open the past-target queue', DeskTodoKindConstants.Stalled),
  },
  [DeskTodoKindConstants.ScorecardOwed]: {
    title: 'Scorecards owed',
    empty: 'You have no scorecards to submit.',
    seeAll: queueLink('Open the feedback-owed queue', DeskTodoKindConstants.ScorecardOwed),
  },
  [DeskTodoKindConstants.UnreadMessage]: {
    title: 'Unread messages',
    empty: 'No unread messages from candidates.',
    seeAll: { label: 'Open messages', route: ['/messages'] },
  },
  [DeskTodoKindConstants.EndingSoon]: {
    title: 'Assignments ending soon',
    empty: 'No assignment of yours ends in the next four weeks, or each one already has a follow-up logged.',
    seeAll: queueLink('Open the ending-soon queue', DeskTodoKindConstants.EndingSoon),
  },
  [DeskTodoKindConstants.AwaitingClient]: {
    title: 'Awaiting client',
    empty: 'No client is overdue on a submittal of yours.',
    seeAll: queueLink('Open the awaiting-client queue', DeskTodoKindConstants.AwaitingClient),
  },
};

/** "today", "yesterday", "3 days ago" by calendar day (UTC), from an ISO moment and the moment the page was built. */
export function agoText(atIso: string | null | undefined, nowIso: string): string {
  if (!atIso) return '';
  const day = (iso: string) => Math.floor(Date.parse(iso) / 86_400_000);
  const diff = day(nowIso) - day(atIso);
  if (diff <= 0) return 'today';
  return diff === 1 ? 'yesterday' : `${diff} days ago`;
}

function dayText(days: number | null | undefined): string {
  return days === 1 ? '1 day' : `${days ?? 0} days`;
}

export function todoItemView(kind: DeskTodoKindConstants, item: DeskTodoItemModel, nowIso: string, index: number): TodoItemView {
  const job = item.jobTitle ? `${item.jobTitle} · ` : '';
  switch (kind) {
    case DeskTodoKindConstants.Stalled: {
      const target = item.targetDays != null ? `, target ${item.targetDays}` : '';
      return {
        key: `stalled-${item.ticketId ?? index}`,
        title: item.title,
        detail: `${job}${item.stageName ?? 'Current stage'}: ${dayText(item.days)} in the stage${target}`,
        route: item.ticketId ? ['/tickets', item.ticketId] : null,
      };
    }
    case DeskTodoKindConstants.ScorecardOwed:
      return {
        key: `scorecard-${item.interviewPanelId ?? index}`,
        title: item.title,
        detail: `${job}interview ended ${agoText(item.at, nowIso)}`,
        route: item.ticketId && item.interviewPanelId ? ['/tickets', item.ticketId, 'interview-panels', item.interviewPanelId, 'kit', 'submission'] : null,
      };
    case DeskTodoKindConstants.UnreadMessage: {
      const count = item.count ?? 1;
      return {
        key: `unread-${item.conversationId ?? index}`,
        title: item.title,
        detail: `${count === 1 ? '1 unread message' : `${count} unread messages`}, latest ${agoText(item.at, nowIso)}`,
        route: item.conversationId ? ['/messages', item.conversationId] : null,
      };
    }
    case DeskTodoKindConstants.EndingSoon: {
      const end = item.endsOn ? ` (last day ${shortDate(item.endsOn)})` : '';
      return {
        key: `ending-${item.assignmentId ?? index}`,
        title: item.title,
        detail: `${job}${daysLeftText(item.days ?? 0)}${end}`,
        route: ['/assignments/ending-soon'],
      };
    }
    case DeskTodoKindConstants.AwaitingClient: {
      const contact = item.contactName ? ` to ${item.contactName}` : '';
      return {
        key: `awaiting-${item.ticketId ?? index}`,
        title: item.title,
        detail: `${job}sent${contact} ${agoText(item.at, nowIso)}: No reply ${item.days ?? 0}d`,
        route: item.ticketId ? ['/tickets', item.ticketId] : null,
      };
    }
    default:
      return { key: `item-${index}`, title: item.title, detail: '', route: null };
  }
}

export function todoGroupView(group: DeskTodoGroupModel, nowIso: string): TodoGroupView {
  const text = GROUP_TEXT[group.kind];
  const shown = group.items.length;
  return {
    kind: group.kind,
    title: text.title,
    empty: text.empty,
    total: group.total,
    items: group.items.map((item, i) => todoItemView(group.kind, item, nowIso, i)),
    more: group.total > shown ? `Showing ${shown} of ${group.total}.` : null,
    seeAll: text.seeAll,
  };
}

export function todoGroups(model: DeskModel): TodoGroupView[] {
  return model.todo.map((g) => todoGroupView(g, model.generatedAt));
}

// ---- the data table (the text alternative of the four sparklines)

export interface WeekTableRow {
  startsOn: string;
  label: string;
  isCurrentWeek: boolean;
  /** Counts in METRIC_ORDER order. */
  counts: number[];
}

export function weekTable(model: DeskModel): WeekTableRow[] {
  const tiles = METRIC_ORDER.map((key) => model.metrics.find((m) => m.metric === key));
  const first = tiles.find((m) => m !== undefined);
  if (!first) return [];
  return first.weeks.map((week, i) => ({
    startsOn: week.startsOn,
    label: weekLabel(week.startsOn),
    isCurrentWeek: week.isCurrentWeek,
    counts: tiles.map((m) => m?.weeks[i]?.count ?? 0),
  }));
}

/**
 * Chunk 62c: the weekly target in force for each metric in METRIC_ORDER, for the table's last row (the text alternative of the dashed lines). Null for a metric without a target;
 * the whole result is empty when no metric has one, so the row is not drawn and the table looks as it did.
 */
export function weekTargets(model: DeskModel): (string | null)[] {
  const cells = METRIC_ORDER.map((key) => {
    const found = model.metrics.find((m) => m.metric === key);
    return found && isGoalValue(found.target) ? `${targetNumber(found.target)} (${found.targetIsPersonal === true ? 'your target' : 'team target'})` : null;
  });
  return cells.some((c) => c !== null) ? cells : [];
}
