/**
 * Chunk 53c: the pure model behind the US state map (no Angular, no DOM), so it is unit tested on its own.
 *
 * <b>This is a tile-grid map, not a geographic one.</b> One square tile per state and the District of Columbia (51 tiles) in the widely used "tile grid" layout (the arrangement
 * popularised by NPR's 2015 tile grid map and the Statebins charts: every state is the same size and sits roughly where it is on a real map, so a small state is as easy to see and
 * to click as a big one). The layout below was typed in from memory of that common arrangement, because no public-domain US-states outline file (SVG, topojson, us-atlas, an @svg-maps
 * package or d3-geo data) exists in this repository or in node_modules and the build environment cannot download one, and freehand state outlines would be fake geography. If a vetted
 * public-domain outline set is added later it can replace only the drawing; this model, its labels, legend and table stay the same. The layout is a convention, not a survey: check it
 * by eye once, and fix a tile's column and row here if one is off (the spec guards that there are exactly 51 distinct cells covering the 50 states and DC).
 *
 * Every state fact is carried four ways, never by colour alone: a fill pattern (solid, hatched, dashed outline, plain), a letter under the state code (L, C, E, or a number), an
 * aria-label per tile, and a data table; the legend names each pattern.
 */
import { CompactModelConstants } from '../../../api/models/compact-model-constants';
import { LicenceCompactModel } from '../../../api/models/licence-compact-model';
import { LicenceKindConstants } from '../../../api/models/licence-kind-constants';
import { LicenceStatusConstants } from '../../../api/models/licence-status-constants';
import { HEAT_LEVELS, legendSteps, shadeLevel } from '../charts/heat-grid-model';

export interface UsTile {
  code: string;
  name: string;
  /** 0-based column and row in the 12 x 8 grid. */
  col: number;
  row: number;
}

/** The 50 states and DC in the common tile-grid arrangement (12 columns, 8 rows). */
export const US_TILE_GRID: readonly UsTile[] = [
  { code: 'AK', name: 'Alaska', col: 0, row: 0 },
  { code: 'ME', name: 'Maine', col: 11, row: 0 },
  { code: 'VT', name: 'Vermont', col: 10, row: 1 },
  { code: 'NH', name: 'New Hampshire', col: 11, row: 1 },
  { code: 'WA', name: 'Washington', col: 1, row: 2 },
  { code: 'ID', name: 'Idaho', col: 2, row: 2 },
  { code: 'MT', name: 'Montana', col: 3, row: 2 },
  { code: 'ND', name: 'North Dakota', col: 4, row: 2 },
  { code: 'MN', name: 'Minnesota', col: 5, row: 2 },
  { code: 'IL', name: 'Illinois', col: 6, row: 2 },
  { code: 'WI', name: 'Wisconsin', col: 7, row: 2 },
  { code: 'MI', name: 'Michigan', col: 8, row: 2 },
  { code: 'NY', name: 'New York', col: 9, row: 2 },
  { code: 'RI', name: 'Rhode Island', col: 10, row: 2 },
  { code: 'MA', name: 'Massachusetts', col: 11, row: 2 },
  { code: 'OR', name: 'Oregon', col: 1, row: 3 },
  { code: 'NV', name: 'Nevada', col: 2, row: 3 },
  { code: 'WY', name: 'Wyoming', col: 3, row: 3 },
  { code: 'SD', name: 'South Dakota', col: 4, row: 3 },
  { code: 'IA', name: 'Iowa', col: 5, row: 3 },
  { code: 'IN', name: 'Indiana', col: 6, row: 3 },
  { code: 'OH', name: 'Ohio', col: 7, row: 3 },
  { code: 'PA', name: 'Pennsylvania', col: 8, row: 3 },
  { code: 'NJ', name: 'New Jersey', col: 9, row: 3 },
  { code: 'CT', name: 'Connecticut', col: 10, row: 3 },
  { code: 'CA', name: 'California', col: 1, row: 4 },
  { code: 'UT', name: 'Utah', col: 2, row: 4 },
  { code: 'CO', name: 'Colorado', col: 3, row: 4 },
  { code: 'NE', name: 'Nebraska', col: 4, row: 4 },
  { code: 'MO', name: 'Missouri', col: 5, row: 4 },
  { code: 'KY', name: 'Kentucky', col: 6, row: 4 },
  { code: 'WV', name: 'West Virginia', col: 7, row: 4 },
  { code: 'VA', name: 'Virginia', col: 8, row: 4 },
  { code: 'MD', name: 'Maryland', col: 9, row: 4 },
  { code: 'DE', name: 'Delaware', col: 10, row: 4 },
  { code: 'AZ', name: 'Arizona', col: 2, row: 5 },
  { code: 'NM', name: 'New Mexico', col: 3, row: 5 },
  { code: 'KS', name: 'Kansas', col: 4, row: 5 },
  { code: 'AR', name: 'Arkansas', col: 5, row: 5 },
  { code: 'TN', name: 'Tennessee', col: 6, row: 5 },
  { code: 'NC', name: 'North Carolina', col: 7, row: 5 },
  { code: 'SC', name: 'South Carolina', col: 8, row: 5 },
  { code: 'DC', name: 'District of Columbia', col: 9, row: 5 },
  { code: 'OK', name: 'Oklahoma', col: 4, row: 6 },
  { code: 'LA', name: 'Louisiana', col: 5, row: 6 },
  { code: 'MS', name: 'Mississippi', col: 6, row: 6 },
  { code: 'AL', name: 'Alabama', col: 7, row: 6 },
  { code: 'GA', name: 'Georgia', col: 8, row: 6 },
  { code: 'HI', name: 'Hawaii', col: 0, row: 7 },
  { code: 'TX', name: 'Texas', col: 4, row: 7 },
  { code: 'FL', name: 'Florida', col: 9, row: 7 },
];

export const US_TILE_SIZE = 44;
export const US_TILE_GAP = 4;
const PITCH = US_TILE_SIZE + US_TILE_GAP;
export const US_GRID_COLUMNS = 12;
export const US_GRID_ROWS = 8;
export const US_MAP_WIDTH = US_GRID_COLUMNS * PITCH - US_TILE_GAP;
export const US_MAP_HEIGHT = US_GRID_ROWS * PITCH - US_TILE_GAP;

/** How a tile is filled. The first six are the licence map's ('privilege' is Chunk 66b: a compact privilege, cross-hatched); l1 to l5 are shades of a count (the demand map); gap-* and withheld are the supply vs demand map's (Chunk 66a). */
export type UsTileStyle = 'none' | 'solid' | 'hatch' | 'privilege' | 'outline' | 'l1' | 'l2' | 'l3' | 'l4' | 'l5' | 'gap-surplus' | 'gap-unmet' | 'gap-even' | 'withheld';

export interface UsMapTile extends UsTile {
  x: number;
  y: number;
  size: number;
  style: UsTileStyle;
  /** The letter or number printed under the state code ('' for none). */
  mark: string;
  /** What the tile stands for as a number (the count map); 0 for the licence map. */
  value: number;
  /** True when the tile can be activated (a state with a count above zero in a selectable map). */
  actionable: boolean;
  ariaLabel: string;
}

export interface UsMapLegendItem {
  style: UsTileStyle;
  mark: string;
  text: string;
}

export interface UsMapTableRow {
  code: string;
  name: string;
  /** "Licensed, single-state, valid until 3 Oct 2027" or "5 open openings". */
  text: string;
}

export interface UsMapLayout {
  tiles: UsMapTile[];
  width: number;
  height: number;
  legend: UsMapLegendItem[];
  /** One sentence for the whole map, for people who do not see it. */
  summary: string;
  /** Only the states that have something to say (a licence, a count), in state-code order for the licence map and biggest first for the count map. */
  table: UsMapTableRow[];
  /** True when no state has anything to show. */
  isEmpty: boolean;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "2027-10-03" as "3 Oct 2027" (done by hand so no time zone can move the day). Anything that is not a date comes back unchanged. */
export function formatMapDate(iso: string | null | undefined): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso ?? '');
  if (!match) return iso ?? '';
  const month = Number(match[2]);
  if (month < 1 || month > 12) return iso ?? '';
  return `${Number(match[3])} ${MONTHS[month - 1]} ${match[1]}`;
}

function baseTiles(): UsMapTile[] {
  return US_TILE_GRID.map((t) => ({
    ...t,
    x: t.col * PITCH,
    y: t.row * PITCH,
    size: US_TILE_SIZE,
    style: 'none' as UsTileStyle,
    mark: '',
    value: 0,
    actionable: false,
    ariaLabel: `${t.name} (${t.code})`,
  }));
}

/** The state tile for a code (any case), or undefined. */
export function tileFor(code: string | null | undefined): UsTile | undefined {
  const upper = code?.trim().toUpperCase();
  return US_TILE_GRID.find((t) => t.code === upper);
}

// ---- the licence map

/** One state of a candidate's licence map, as the API sends it. */
export interface LicenceMapState {
  state: string;
  kind: LicenceKindConstants;
  status: LicenceStatusConstants;
  expiresOn?: string | null;
  credentialType?: string | null;
  /** Chunk 66b: which compact a Compact or CompactPrivilege entry comes from ('NLC', 'PT', 'OT', 'ASLP', 'COUNSELING'); null for a single-state licence. */
  compactKey?: string | null;
  /** Chunk 66b: a caution the server attached (a privilege for a state that is not on the compact's list). */
  warning?: string | null;
}

/** Short names for the compact keys, for tile and table text. */
const COMPACT_LABELS: Readonly<Record<string, string>> = { NLC: 'NLC', PT: 'PT', OT: 'OT', ASLP: 'ASLP-IC', COUNSELING: 'Counseling' };
const compactLabel = (key: string | null | undefined): string => (key ? (COMPACT_LABELS[key.toUpperCase()] ?? key) : '');

/**
 * Chunk 66b: one provenance line for a compact: what it is, when its list was written, and whether it was checked against its source ("checked against its source on 3 Oct 2026" or "not yet checked against its source"), then the
 * source address. Used by the candidate licence map and the job's licence reach.
 */
export function describeCompact(c: LicenceCompactModel): string {
  const what = c.model === CompactModelConstants.Privilege ? 'privilege compact: each state is a separate privilege, never expanded' : 'multistate licence: covers every member state';
  const checked = c.verified ? `checked against its source${c.verifiedOn ? ` on ${formatMapDate(c.verifiedOn)}` : ''}` : 'not yet checked against its source';
  return `${c.name} (${what}). List written on ${formatMapDate(c.writtenOn)}, ${checked}: ${c.sourceUrl}`;
}

export const LICENCE_LEGEND: readonly UsMapLegendItem[] = [
  { style: 'solid', mark: 'L', text: 'Licensed: a verified single-state licence' },
  { style: 'hatch', mark: 'C', text: 'Compact: covered by a verified compact (NLC) licence' },
  { style: 'privilege', mark: 'P', text: 'Compact privilege: a verified PT / OT / ASLP-IC / Counseling privilege for that state only' },
  { style: 'outline', mark: 'E', text: 'Expired: the licence has lapsed, so not cleared to work' },
  { style: 'none', mark: '', text: 'No verified licence on file' },
];

function licenceStyle(s: LicenceMapState): UsTileStyle {
  if (s.status === LicenceStatusConstants.Expired) return 'outline';
  if (s.kind === LicenceKindConstants.CompactPrivilege) return 'privilege';
  return s.kind === LicenceKindConstants.Compact ? 'hatch' : 'solid';
}

function kindWords(s: LicenceMapState): string {
  if (s.kind === LicenceKindConstants.CompactPrivilege) return `compact privilege${s.compactKey ? ` (${compactLabel(s.compactKey)})` : ''}`;
  if (s.kind === LicenceKindConstants.Compact) return 'compact (NLC) licence';
  return 'single-state licence';
}

function licenceText(s: LicenceMapState): string {
  const kind = kindWords(s);
  const caution = s.warning ? ` ! Check: ${s.warning}` : '';
  if (s.status === LicenceStatusConstants.Expired) {
    return (s.expiresOn ? `licence expired on ${formatMapDate(s.expiresOn)} (${kind}), not cleared to work` : `licence expired (${kind}), not cleared to work`) + caution;
  }
  return (s.expiresOn ? `licensed, ${kind}, valid until ${formatMapDate(s.expiresOn)}` : `licensed, ${kind}, no expiry date`) + caution;
}

function codeList(codes: string[], limit = 10): string {
  return codes.length <= limit ? codes.join(', ') : `${codes.slice(0, limit).join(', ')} and ${codes.length - limit} more`;
}

/** "Can work in 39 states: 1 on a single-state licence (OR) and 38 through a compact licence. Expired: CA." */
export function describeLicenceMap(states: readonly LicenceMapState[]): string {
  const known = states.filter((s) => tileFor(s.state));
  const valid = known.filter((s) => s.status !== LicenceStatusConstants.Expired);
  const single = valid.filter((s) => s.kind === LicenceKindConstants.Single).map((s) => s.state.toUpperCase()).sort();
  const compact = valid.filter((s) => s.kind === LicenceKindConstants.Compact).map((s) => s.state.toUpperCase()).sort();
  const privilege = valid.filter((s) => s.kind === LicenceKindConstants.CompactPrivilege).map((s) => s.state.toUpperCase()).sort();
  const warned = valid.filter((s) => !!s.warning).map((s) => s.state.toUpperCase()).sort();
  const expired = known.filter((s) => s.status === LicenceStatusConstants.Expired).map((s) => s.state.toUpperCase()).sort();

  if (valid.length === 0 && expired.length === 0) return 'No verified state licences on file.';

  const noun = (n: number) => (n === 1 ? 'state' : 'states');
  const parts: string[] = [];
  if (valid.length === 0) {
    parts.push('Not cleared to work in any state');
  } else {
    const how: string[] = [];
    if (single.length > 0) how.push(`${single.length} on ${single.length === 1 ? 'a single-state licence' : 'single-state licences'} (${codeList(single)})`);
    if (compact.length > 0) how.push(`${compact.length} through a compact licence`);
    if (privilege.length > 0) how.push(`${privilege.length} on ${privilege.length === 1 ? 'a compact privilege' : 'compact privileges'} (${codeList(privilege)}), each for its own state only`);
    parts.push(`Can work in ${valid.length} ${noun(valid.length)}: ${how.join(' and ')}`);
  }
  if (warned.length > 0) parts.push(`Check the privilege for ${codeList(warned)}: ${warned.length === 1 ? 'it is' : 'they are'} not on the compact's list`);
  if (expired.length > 0) parts.push(`Expired: ${codeList(expired)}`);
  return parts.join('. ') + '.';
}

/** The licence map: licensed (solid, L), compact (hatched, C), compact privilege (cross-hatched, P; own state only, `!` when it carries a warning), expired (dashed outline, E), none (plain). */
export function buildLicenceMap(states: readonly LicenceMapState[]): UsMapLayout {
  const byCode = new Map<string, LicenceMapState>();
  for (const s of states) {
    const code = tileFor(s.state)?.code;
    if (!code) continue;
    const current = byCode.get(code);
    // The API sends one entry per state; if a caller sends two, a valid one beats an expired one and a single-state beats a compact one, a compact beats a privilege.
    if (!current || rank(s) < rank(current)) byCode.set(code, s);
  }

  const tiles = baseTiles().map((t) => {
    const s = byCode.get(t.code);
    if (!s) return { ...t, ariaLabel: `${t.name} (${t.code}): no verified licence on file` };
    const style = licenceStyle(s);
    const letter = style === 'solid' ? 'L' : style === 'hatch' ? 'C' : style === 'privilege' ? 'P' : 'E';
    return { ...t, style, mark: s.warning ? `${letter}!` : letter, ariaLabel: `${t.name} (${t.code}): ${licenceText(s)}` };
  });

  const table = tiles
    .filter((t) => t.style !== 'none')
    .map((t) => ({ code: t.code, name: t.name, text: t.ariaLabel.slice(t.ariaLabel.indexOf(': ') + 2) }))
    .sort((a, b) => (a.code < b.code ? -1 : 1));

  return {
    tiles,
    width: US_MAP_WIDTH,
    height: US_MAP_HEIGHT,
    legend: [...LICENCE_LEGEND],
    summary: describeLicenceMap([...byCode.values()]),
    table,
    isEmpty: table.length === 0,
  };
}

function rank(s: LicenceMapState): number {
  const kindRank = s.kind === LicenceKindConstants.Single ? 0 : s.kind === LicenceKindConstants.Compact ? 1 : 2;
  return (s.status === LicenceStatusConstants.Expired ? 3 : 0) + kindRank;
}

// ---- the count map (the demand tab)

export interface CountMapOptions {
  /** Singular and plural words for what is counted: ['open opening', 'open openings']. */
  unit: readonly [string, string];
  /** Whether a tile with a count can be activated (the demand map opens the job list). */
  selectable?: boolean;
  /** Chunk 66a: state codes whose count is withheld (small number). They get a dashed "<5" tile with no number, and are left out of the total and the table's numbers. */
  withheld?: readonly string[];
  /** Chunk 66a: what a withheld tile says, after the state name ("fewer than 5 people on the bench, withheld"). */
  withheldText?: string;
}

/** A map of counts per state: shade steps of the same five levels as the heat grid, the number printed in the tile, a legend naming each step. */
export function buildCountMap(totals: Readonly<Record<string, number>>, options: CountMapOptions): UsMapLayout {
  const counts = new Map<string, number>();
  for (const [key, value] of Object.entries(totals)) {
    const code = tileFor(key)?.code;
    if (code && value > 0) counts.set(code, (counts.get(code) ?? 0) + value);
  }
  const withheldCodes = new Set((options.withheld ?? []).map((c) => tileFor(c)?.code).filter((c): c is string => !!c && !counts.has(c)));
  const withheldText = options.withheldText ?? 'fewer than 5, withheld';
  const max = Math.max(0, ...counts.values());
  const word = (n: number) => `${n} ${n === 1 ? options.unit[0] : options.unit[1]}`;

  const tiles = baseTiles().map((t) => {
    const value = counts.get(t.code) ?? 0;
    if (withheldCodes.has(t.code)) return { ...t, style: 'withheld' as UsTileStyle, mark: '<5', ariaLabel: `${t.name} (${t.code}): ${withheldText}` };
    if (value === 0) return { ...t, ariaLabel: `${t.name} (${t.code}): none` };
    return {
      ...t,
      style: `l${shadeLevel(value, max)}` as UsTileStyle,
      mark: String(value),
      value,
      actionable: !!options.selectable,
      ariaLabel: `${t.name} (${t.code}): ${word(value)}`,
    };
  });

  const table = tiles
    .filter((t) => t.value > 0)
    .sort((a, b) => b.value - a.value || (a.code < b.code ? -1 : 1))
    .map((t) => ({ code: t.code, name: t.name, text: word(t.value) }));
  const withheldRows = tiles.filter((t) => t.style === 'withheld').sort((a, b) => (a.code < b.code ? -1 : 1)).map((t) => ({ code: t.code, name: t.name, text: withheldText }));
  const withheldNote = withheldRows.length > 0 ? ` ${withheldRows.length} ${withheldRows.length === 1 ? 'state is' : 'states are'} withheld (${withheldText}).` : '';

  const total = [...counts.values()].reduce((a, b) => a + b, 0);
  const top = table[0];
  const summary =
    table.length === 0
      ? `No ${options.unit[1]} in any state.${withheldNote}`
      : `${word(total)} across ${table.length} ${table.length === 1 ? 'state' : 'states'}, the most in ${top.name} (${top.text.split(' ')[0]}).${withheldNote}`;

  return {
    tiles,
    width: US_MAP_WIDTH,
    height: US_MAP_HEIGHT,
    legend: [
      { style: 'none', mark: '', text: 'None' },
      ...legendSteps(max).map((step) => ({ style: `l${step.level}` as UsTileStyle, mark: String(step.from), text: step.text })),
      ...(withheldRows.length > 0 ? [{ style: 'withheld' as UsTileStyle, mark: '<5', text: 'Withheld: fewer than 5' }] : []),
    ],
    summary,
    table: [...table, ...withheldRows],
    isEmpty: table.length === 0 && withheldRows.length === 0,
  };
}

// ---- the gap map (Chunk 66a: supply against demand)

/** One state of the gap map: people on the bench who can work there (null when withheld, fewer than 5) against open openings there. */
export interface GapMapState {
  supply: number | null;
  demand: number;
}

const gapWord = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/**
 * A map of the gap between bench people and open openings per state. Four looks, each with a fill pattern AND a mark AND words, so colour is never the only cue: surplus (more people than openings, diagonal lines, S),
 * unmet (more openings than people, dots, U), even (equal and above zero, plain with a heavy outline, =) and withheld (supply under the small-N minimum: dashed, "<5"; the openings are still known).
 * A state with neither people nor openings is plain. A state with something is actionable when `selectable`.
 */
export function buildGapMap(states: Readonly<Record<string, GapMapState>>, options: { selectable?: boolean } = {}): UsMapLayout {
  const byCode = new Map<string, GapMapState>();
  for (const [key, value] of Object.entries(states)) {
    const code = tileFor(key)?.code;
    if (!code || ((value.supply ?? 1) <= 0 && value.demand <= 0)) continue;
    byCode.set(code, value);
  }

  const detail = (v: GapMapState): { style: UsTileStyle; mark: string; text: string } => {
    const orders = gapWord(v.demand, 'open opening', 'open openings');
    if (v.supply === null) return { style: 'withheld', mark: '<5', text: `fewer than 5 people on the bench (withheld), ${orders}` };
    const people = `${v.supply} on the bench`;
    const gap = v.supply - v.demand;
    if (gap > 0) return { style: 'gap-surplus', mark: 'S', text: `${people}, ${orders}: surplus of ${gap}` };
    if (gap < 0) return { style: 'gap-unmet', mark: 'U', text: `${people}, ${orders}: ${-gap} more ${-gap === 1 ? 'opening' : 'openings'} than people` };
    return { style: 'gap-even', mark: '=', text: `${people}, ${orders}: even` };
  };

  const tiles = baseTiles().map((t) => {
    const v = byCode.get(t.code);
    if (!v) return { ...t, ariaLabel: `${t.name} (${t.code}): nobody on the bench, no open openings` };
    const d = detail(v);
    return { ...t, style: d.style, mark: d.mark, value: (v.supply ?? 0) + v.demand, actionable: !!options.selectable, ariaLabel: `${t.name} (${t.code}): ${d.text}` };
  });

  const gapOf = (t: UsMapTile): number => {
    const v = byCode.get(t.code);
    return v && v.supply !== null ? v.supply - v.demand : 0;
  };
  // Biggest gap first; a withheld state has no gap to compare, so it goes last.
  const size = (t: UsMapTile): number => (t.style === 'withheld' ? -1 : Math.abs(gapOf(t)));
  const table = tiles
    .filter((t) => t.style !== 'none')
    .sort((a, b) => size(b) - size(a) || (a.code < b.code ? -1 : 1))
    .map((t) => ({ code: t.code, name: t.name, text: t.ariaLabel.slice(t.ariaLabel.indexOf(': ') + 2) }));

  const surplus = tiles.filter((t) => t.style === 'gap-surplus').sort((a, b) => gapOf(b) - gapOf(a));
  const unmet = tiles.filter((t) => t.style === 'gap-unmet').sort((a, b) => gapOf(a) - gapOf(b));
  const even = tiles.filter((t) => t.style === 'gap-even').length;
  const withheld = tiles.filter((t) => t.style === 'withheld').length;
  const parts: string[] = [];
  if (surplus.length > 0) parts.push(`${gapWord(surplus.length, 'state has', 'states have')} more people than openings, the most in ${surplus[0].name} (${gapOf(surplus[0])} spare)`);
  if (unmet.length > 0) parts.push(`${gapWord(unmet.length, 'state has', 'states have')} more openings than people, the most in ${unmet[0].name} (${-gapOf(unmet[0])} short)`);
  if (even > 0) parts.push(`${gapWord(even, 'state is', 'states are')} even`);
  if (withheld > 0) parts.push(`${gapWord(withheld, 'state is', 'states are')} withheld because fewer than 5 people are on the bench there`);

  return {
    tiles,
    width: US_MAP_WIDTH,
    height: US_MAP_HEIGHT,
    legend: [
      { style: 'none', mark: '', text: 'Nobody and no openings' },
      { style: 'gap-surplus', mark: 'S', text: 'Surplus: more people on the bench than open openings' },
      { style: 'gap-unmet', mark: 'U', text: 'Unmet: more open openings than people on the bench' },
      { style: 'gap-even', mark: '=', text: 'Even: as many people as openings' },
      { style: 'withheld', mark: '<5', text: 'Withheld: fewer than 5 people on the bench' },
    ],
    summary: parts.length === 0 ? 'No state has anyone on the bench or an open opening.' : parts.join('; ') + '.',
    table,
    isEmpty: table.length === 0,
  };
}

// ---- keyboard

/**
 * The tile to focus after a key press on the tile `from`, or null when the key does nothing. Arrow keys go to the nearest tile in that direction (a tile in the same row or column
 * is preferred over a diagonal one); Home and End go to the first and last tile in reading order.
 */
export function moveMapFocus(from: string, key: string, tiles: readonly { code: string; col: number; row: number }[]): string | null {
  const here = tiles.find((t) => t.code === from);
  if (!here) return null;
  const ordered = [...tiles].sort((a, b) => a.row - b.row || a.col - b.col);

  if (key === 'Home') return ordered[0]?.code ?? null;
  if (key === 'End') return ordered[ordered.length - 1]?.code ?? null;

  const direction: Record<string, [number, number]> = { ArrowRight: [1, 0], ArrowLeft: [-1, 0], ArrowDown: [0, 1], ArrowUp: [0, -1] };
  const step = direction[key];
  if (!step) return null;

  let best: { code: string; score: number } | null = null;
  for (const t of ordered) {
    const along = (t.col - here.col) * step[0] + (t.row - here.row) * step[1];
    if (along <= 0) continue;
    const across = Math.abs((t.col - here.col) * step[1]) + Math.abs((t.row - here.row) * step[0]);
    const score = along + across * 3;
    if (!best || score < best.score) best = { code: t.code, score };
  }
  return best?.code ?? null;
}

/** Number of shade steps the count map can use (re-exported so the spec and the legend agree with the heat grid). */
export const COUNT_MAP_LEVELS = HEAT_LEVELS;
