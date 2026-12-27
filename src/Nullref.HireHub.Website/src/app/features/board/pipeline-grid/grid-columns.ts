import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';
import { CustomFieldTypeConstants } from '../../../api/models/custom-field-type-constants';
import { TicketGridChipConstants } from '../../../api/models/ticket-grid-chip-constants';
import { TicketGridRowModel } from '../../../api/models/ticket-grid-row-model';
import { cardColour, ColourContext } from '../../../shared/components/kanban-card/card-colour';
import { slaClock } from '../../../shared/components/kanban-card/sla-clock';
import { submittalLine } from '../../../shared/components/kanban-card/submittal-line';
import { GridAccent, GridColumn, GridOption, GridSort } from '../../../shared/components/data-grid/data-grid.model';
import { BoardCardSignals } from '../../../shared/models/board-signals';
import { CustomField } from '../../../shared/models/custom-field';
import { BuiltInChipId } from '../board-quick-filters';

/**
 * The pipeline grid's column vocabulary (Chunk 59a): the built-in column keys the server also knows (TicketGridColumns.cs), the custom-field keys
 * (`cf:<id>`), and the pure conversions between the grid, the server's sort syntax and what is remembered. No Angular here.
 */

export const CUSTOM_FIELD_PREFIX = 'cf:';

export const DEFAULT_GRID_KEYS: readonly string[] = ['candidate', 'job', 'facility', 'stage', 'daysInStage', 'assignee', 'readiness', 'lastActivity'];

/** The server's default order (longest in stage first). The grid shows it as the sort until the viewer picks another. */
export const DEFAULT_GRID_SORT: GridSort = { key: 'daysInStage', direction: 'desc' };

/** Everything the column definitions read that is not on the row. */
export interface GridColumnContext {
  canEdit: boolean;
  canMoveStage: boolean;
  /** The choices for the stage editor of one row (its current stage and the stages the workflow allows next). */
  stageOptions: (row: TicketGridRowModel) => GridOption[];
  userOptions: GridOption[];
  customFields: readonly CustomField[];
  now: () => Date;
}

const DAY_MS = 86_400_000;

export function customFieldKey(id: string): string {
  return CUSTOM_FIELD_PREFIX + id;
}

/** Whole days in the current stage: the server's own count when the signals carry it, else worked out from the stage entry time. */
export function daysInStageOf(row: TicketGridRowModel, now: Date): number {
  if (row.signals) return row.signals.daysInStage;
  return Math.max(0, Math.floor((now.getTime() - new Date(row.currentStageEnteredAt).getTime()) / DAY_MS));
}

export function isPastTarget(row: TicketGridRowModel): boolean {
  const state = row.signals?.stageTimeState;
  return state === BoardStageTimeStateConstants.AtTarget || state === BoardStageTimeStateConstants.Over;
}

/** The SLA clock's words for a row ("Due in 6h", "Late 2d"), or '' when the stage has no clock (no target, on hold, closed). */
export function dueText(row: TicketGridRowModel, now: Date): string {
  return slaClock(row.signals?.dueAt, now)?.text ?? '';
}

/** The sort the "Due first" button applies, and what it means. */
export const DUE_FIRST_SORT: GridSort = { key: 'due', direction: 'asc' };

/** "2 of 3", or '' when the job requires no credentials (never "0 of 0"). */
export function readinessText(row: TicketGridRowModel): string {
  const readiness = row.signals?.readiness;
  return readiness && readiness.required > 0 ? `${readiness.satisfied} of ${readiness.required}` : '';
}

export function submittalText(row: TicketGridRowModel, now: Date): string {
  return submittalLine(row.signals?.latestSubmittal, now)?.text ?? '';
}

/** A date or timestamp as the viewer's local short date. Blank and unreadable values give ''. */
export function shortDate(value: string | null | undefined): string {
  if (!value) return '';
  const date = new Date(value.length === 10 ? `${value}T00:00:00` : value);
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric' });
}

export function availabilityText(row: TicketGridRowModel): string {
  const from = shortDate(row.availableFrom);
  return from ? `From ${from}` : '';
}

function editorFor(type: CustomField['type']): GridColumn<TicketGridRowModel>['editor'] {
  switch (type as CustomFieldTypeConstants | string) {
    case 'Numeric':
      return 'number';
    case 'Date':
      return 'date';
    case 'DateTime':
      return 'none'; // a date and time does not fit one inline box; edit it on the ticket
    default:
      return 'text';
  }
}

/** All the columns a viewer can choose from, built-ins first, then one per custom field in the company's order. */
export function buildGridColumns(ctx: GridColumnContext): GridColumn<TicketGridRowModel>[] {
  const text = (s: string | null | undefined) => s ?? '';
  const builtIn: GridColumn<TicketGridRowModel>[] = [
    { key: 'candidate', label: 'Candidate', required: true, sortable: true, value: (r) => r.candidateName, width: '12rem' },
    { key: 'job', label: 'Job', sortable: true, value: (r) => r.jobTitle },
    { key: 'client', label: 'Client', sortable: true, value: (r) => text(r.clientName) },
    { key: 'facility', label: 'Facility', sortable: true, value: (r) => text(r.facilityName) },
    {
      key: 'stage',
      label: 'Stage',
      sortable: true,
      value: (r) => r.stageName,
      editor: ctx.canMoveStage ? 'select' : 'none',
      options: ctx.stageOptions,
    },
    { key: 'daysInStage', label: 'In stage', sortable: true, value: (r) => `${daysInStageOf(r, ctx.now())}d` },
    // Chunk 60a: the SLA clock. Sorting ascending is "Due first" (late tickets lead, tickets with no clock last).
    { key: 'due', label: 'Due', sortable: true, value: (r) => dueText(r, ctx.now()) },
    {
      key: 'assignee',
      label: 'Assignee',
      sortable: true,
      value: (r) => text(r.assignedToName),
      editor: ctx.canEdit ? 'select' : 'none',
      options: () => [{ value: '', label: 'Unassigned' }, ...ctx.userOptions],
    },
    { key: 'readiness', label: 'Credentials', value: readinessText },
    { key: 'submittal', label: 'Submittal', value: (r) => submittalText(r, ctx.now()) },
    { key: 'availability', label: 'Available', value: availabilityText },
    { key: 'licenceStates', label: 'Licensed in', value: (r) => r.licenceStates.join(', ') },
    { key: 'blocked', label: 'Blocked', sortable: true, value: (r) => text(r.blockedReason), editor: ctx.canEdit ? 'text' : 'none', maxLength: 280 },
    { key: 'lastActivity', label: 'Last activity', sortable: true, value: (r) => shortDate(r.lastActivityAt) },
    { key: 'source', label: 'Source', value: (r) => text(r.integrationClientName ?? r.source) },
  ];
  const custom = [...ctx.customFields]
    .sort((a, b) => a.displayOrder - b.displayOrder || a.name.localeCompare(b.name))
    .map<GridColumn<TicketGridRowModel>>((field) => {
      const editor = field.isConfidential ? 'none' : editorFor(field.type);
      return {
        key: customFieldKey(field.id),
        label: field.name,
        value: (r) => {
          const raw = r.customFieldValues?.[field.id];
          return field.type === 'Date' || field.type === 'DateTime' ? shortDate(raw) : text(raw);
        },
        editor: ctx.canEdit ? editor : 'none',
      };
    });
  return [...builtIn, ...custom];
}

/** The custom field id behind a column key, or null for a built-in column. */
export function customFieldIdOf(key: string): string | null {
  return key.startsWith(CUSTOM_FIELD_PREFIX) ? key.slice(CUSTOM_FIELD_PREFIX.length) : null;
}

/** The grid's sort as the server reads it (`column:asc|desc`); null = the server's default. */
export function sortToOrder(sort: GridSort | null): string | null {
  return sort ? `${sort.key}:${sort.direction}` : null;
}

/** The server's sort text as a grid sort. Blank or unreadable gives null (the default). */
export function orderToSort(order: string | null | undefined): GridSort | null {
  if (!order) return null;
  const [key, dir] = order.split(':');
  if (!key) return null;
  return { key, direction: dir === 'desc' ? 'desc' : 'asc' };
}

/** What the grid sorts by on screen: the viewer's pick, else the server default. */
export function effectiveSort(sort: GridSort | null): GridSort {
  return sort ?? DEFAULT_GRID_SORT;
}

/** The server's chip for a board quick-filter chip. */
export function chipFor(id: BuiltInChipId | null): TicketGridChipConstants | null {
  switch (id) {
    case 'my-tickets':
      return TicketGridChipConstants.MyTickets;
    case 'past-target':
      return TicketGridChipConstants.PastTarget;
    case 'waiting-on-me':
      return TicketGridChipConstants.WaitingOnMe;
    case 'feedback-due':
      return TicketGridChipConstants.FeedbackDue;
    default:
      return null;
  }
}

/** The row accent for the colour mode in effect, always with words. Time in stage uses the stage-time state; the other modes use the
 * same colour the board card gets. No colour (None mode, or a row without one) gives null. */
export function rowAccentFor(
  row: TicketGridRowModel,
  ctx: ColourContext,
  assigneeColor: string | undefined,
): GridAccent | null {
  const signals = (row.signals ?? undefined) as unknown as BoardCardSignals | undefined;
  const colour = cardColour(
    {
      integrationClientId: row.integrationClientId,
      integrationClientName: row.integrationClientName,
      assignedToUserId: row.assignedToUserId,
      assigneeName: row.assignedToName ?? undefined,
      assigneeColor,
      signals,
    },
    ctx,
  );
  if (colour) return colour.css && colour.label ? { css: colour.css, label: colour.label } : null;
  switch (row.signals?.stageTimeState) {
    case BoardStageTimeStateConstants.Within:
      return { css: 'var(--color-success)', label: 'Within target' };
    case BoardStageTimeStateConstants.AtTarget:
      return { css: 'var(--color-warning)', label: 'At target' };
    case BoardStageTimeStateConstants.Over:
      return { css: 'var(--color-danger)', label: 'Over target' };
    default:
      return null;
  }
}

// --- What is remembered on this device (a viewer who does not own the saved view) ---

export interface GridPrefs {
  columns: string[] | null;
  sort: string | null;
}

const PREFS_PREFIX = 'hirehub.board.grid.';

export function prefsKey(viewId: string | null): string {
  return PREFS_PREFIX + (viewId ?? 'all');
}

/** Reads the remembered columns and sort; anything unreadable (blocked storage, damaged JSON) is "nothing remembered". */
export function readPrefs(viewId: string | null, storage: Pick<Storage, 'getItem'> | null = safeStorage()): GridPrefs {
  try {
    const raw = storage?.getItem(prefsKey(viewId));
    if (!raw) return { columns: null, sort: null };
    const parsed = JSON.parse(raw) as Partial<GridPrefs>;
    const columns = Array.isArray(parsed.columns) && parsed.columns.every((c) => typeof c === 'string') ? (parsed.columns as string[]) : null;
    return { columns: columns && columns.length > 0 ? columns : null, sort: typeof parsed.sort === 'string' ? parsed.sort : null };
  } catch {
    return { columns: null, sort: null };
  }
}

export function writePrefs(viewId: string | null, prefs: GridPrefs, storage: Pick<Storage, 'setItem'> | null = safeStorage()): void {
  try {
    storage?.setItem(prefsKey(viewId), JSON.stringify(prefs));
  } catch {
    // storage full or blocked: the choice just is not remembered
  }
}

function safeStorage(): Storage | null {
  try {
    return typeof localStorage === 'undefined' ? null : localStorage;
  } catch {
    return null;
  }
}
