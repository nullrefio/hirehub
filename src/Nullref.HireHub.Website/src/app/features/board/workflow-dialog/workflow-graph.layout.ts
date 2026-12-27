import { PipelineStageModel } from '../../../api/models/pipeline-stage-model';
import { PipelineTransitionModel } from '../../../api/models/pipeline-transition-model';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { WorkflowModel } from '../../../api/models/workflow-model';

/**
 * Pure, dependency-free layered layout for the "Explain workflow" graph (no DOM, no Angular).
 *
 * Geometry, left to right:
 *   [back lanes] [MAIN column: START + Active/OnHold stages by ordinal] [skip lanes] [gutter] [CLOSED column]
 *
 * - Forward, adjacent (rank +1) transitions are straight vertical arrows on the main column.
 * - Backward (Send back, Renegotiate...) transitions are elbows in the LEFT lanes, shortest span nearest.
 * - Skip-ahead (rank +2 or more, e.g. Fast-track) transitions are elbows in the RIGHT lanes.
 * - Main -> Hired/Rejected/Withdrawn go through a gutter into the CLOSED column's left side.
 * - Transitions leaving a closed stage (e.g. Reopen) use the same gutter back into the main column.
 * - "From any Active stage" (fromStageId null) is drawn ONCE per transition from a single dashed
 *   "ALL ACTIVE STAGES" box in the CLOSED column, sharing one trunk into the target (JIRA's "Any status").
 * - Transitions that reference a stage id the workflow does not contain are ignored (counted in
 *   `ignoredCount`); self-loops are listed in the table but not drawn.
 */

export const START_NODE_ID = '__start__';
export const ANY_NODE_ID = '__any__';
export const ANY_LABEL = 'Any active stage';

export type GraphNodeRole = 'start' | 'stage' | 'any';
export type EdgeLane = 'start' | 'forward' | 'back' | 'skip' | 'closed' | 'reopen' | 'any';

export interface GraphNode {
  id: string;
  role: GraphNodeRole;
  label: string;
  /** Short text tag (the non-colour signal for the stage kind). */
  tag: string;
  stageKind?: StageKindConstants;
  /** Hired / Rejected / Withdrawn. */
  terminal: boolean;
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface GraphEdge {
  id: string;
  transitionId?: string;
  name: string;
  fromId: string;
  toId: string;
  fromLabel: string;
  toLabel: string;
  lane: EdgeLane;
  /** True for a null-from ("any Active stage") transition. */
  anyActive: boolean;
  path: string;
  label: { x: number; y: number; width: number; height: number; text: string } | null;
}

export interface TransitionRow {
  id: string;
  name: string;
  from: string;
  to: string;
}

export interface WorkflowGraphLayout {
  width: number;
  height: number;
  nodes: GraphNode[];
  edges: GraphEdge[];
  hasAny: boolean;
  /** Transitions skipped because they reference a stage that is not in the workflow. */
  ignoredCount: number;
}

export const NODE_W = 200;
export const NODE_H = 48;
const GAP_Y = 64;
const CLOSED_GAP_Y = 40;
const PAD_L = 80;
const PAD_R = 24;
const PAD_B = 28;
const LANE_PITCH = 30;
const LABEL_H = 16;
const LABEL_CHAR_W = 6.3;
const LABEL_MAX_CHARS = 22;
const START_R = 12;
const ANY_H = 36;
const TRUNK_LEN = 170;

export function isTerminalKind(kind: StageKindConstants): boolean {
  return (
    kind === StageKindConstants.Hired ||
    kind === StageKindConstants.Rejected ||
    kind === StageKindConstants.Withdrawn
  );
}

export function kindTag(kind: StageKindConstants): string {
  switch (kind) {
    case StageKindConstants.Hired:
      return '✓ HIRED';
    case StageKindConstants.Rejected:
      return '✕ REJECTED';
    case StageKindConstants.Withdrawn:
      return '⊘ WITHDRAWN';
    case StageKindConstants.OnHold:
      return 'ON HOLD';
    default:
      return 'ACTIVE';
  }
}

interface ResolvedTransition {
  t: PipelineTransitionModel;
  from: PipelineStageModel | null;
  to: PipelineStageModel;
}

function sortedStages(stages: readonly PipelineStageModel[]): PipelineStageModel[] {
  return [...stages].sort((a, b) => a.ordinal - b.ordinal || a.name.localeCompare(b.name));
}

function resolve(workflow: WorkflowModel): { valid: ResolvedTransition[]; missing: number } {
  const byId = new Map((workflow.stages ?? []).map((s) => [s.id, s]));
  const valid: ResolvedTransition[] = [];
  let missing = 0;
  for (const t of workflow.transitions ?? []) {
    const to = byId.get(t.toStageId);
    const from = t.fromStageId ? byId.get(t.fromStageId) : null;
    if (!to || (t.fromStageId && !from)) {
      missing++;
      continue;
    }
    valid.push({ t, from: from ?? null, to });
  }
  return { valid, missing };
}

/** Rows for the plain-text "All transitions" table (also the screen-reader alternative). */
export function buildTransitionRows(workflow: WorkflowModel): TransitionRow[] {
  return resolve(workflow)
    .valid.map((r) => ({
      id: r.t.id,
      name: r.t.name,
      from: r.from?.name ?? ANY_LABEL,
      to: r.to.name,
      fromOrd: r.from?.ordinal ?? Number.POSITIVE_INFINITY,
      toOrd: r.to.ordinal,
    }))
    .sort((a, b) => a.fromOrd - b.fromOrd || a.toOrd - b.toOrd || a.name.localeCompare(b.name))
    .map(({ id, name, from, to }) => ({ id, name, from, to }));
}

/** Evenly spreads the k-th of n things around 0 (used for parallel arrows / shared ports). */
function spread(k: number, n: number, step: number, maxHalf: number): number {
  const v = (k - (n - 1) / 2) * step;
  return Math.max(-maxHalf, Math.min(maxHalf, v));
}

function truncate(text: string): string {
  return text.length > LABEL_MAX_CHARS ? text.slice(0, LABEL_MAX_CHARS - 1) + '…' : text;
}

function makeLabel(name: string, x: number, y: number): GraphEdge['label'] {
  if (!name) return null;
  const text = truncate(name);
  return { x, y, width: Math.round(text.length * LABEL_CHAR_W + 12), height: LABEL_H, text };
}

type Side = 'left' | 'right';

interface Classified {
  r: ResolvedTransition;
  lane: Exclude<EdgeLane, 'start'>;
  fromRank: number;
  toRank: number;
  laneIndex: number;
  gutterIndex: number;
  anyIndex: number;
  pairIndex: number;
  pairCount: number;
}

export function buildWorkflowLayout(workflow: WorkflowModel): WorkflowGraphLayout {
  const stages = sortedStages(workflow.stages ?? []);
  const main = stages.filter((s) => !isTerminalKind(s.kind));
  const closed = stages.filter((s) => isTerminalKind(s.kind));
  const rank = new Map(main.map((s, i) => [s.id, i]));
  const { valid, missing } = resolve(workflow);

  // --- classify (self-loops are not drawn) ---
  const ordered = valid
    .filter((r) => !r.from || r.from.id !== r.to.id)
    .sort(
      (a, b) =>
        (a.from?.ordinal ?? Number.POSITIVE_INFINITY) - (b.from?.ordinal ?? Number.POSITIVE_INFINITY) ||
        a.to.ordinal - b.to.ordinal ||
        a.t.name.localeCompare(b.t.name),
    );

  const classified: Classified[] = ordered.map((r) => {
    const fromMain = !!r.from && rank.has(r.from.id);
    const toMain = rank.has(r.to.id);
    const fromRank = r.from ? (rank.get(r.from.id) ?? -1) : -1;
    const toRank = rank.get(r.to.id) ?? -1;
    let lane: Classified['lane'];
    if (!r.from) lane = 'any';
    else if (fromMain && toMain) lane = toRank === fromRank + 1 ? 'forward' : toRank > fromRank ? 'skip' : 'back';
    else if (fromMain) lane = 'closed';
    else lane = 'reopen';
    return { r, lane, fromRank, toRank, laneIndex: 0, gutterIndex: 0, anyIndex: 0, pairIndex: 0, pairCount: 1 };
  });

  const span = (c: Classified) => Math.abs(c.toRank - c.fromRank);
  const backs = classified.filter((c) => c.lane === 'back').sort((a, b) => span(a) - span(b));
  backs.forEach((c, i) => (c.laneIndex = i));
  const skips = classified.filter((c) => c.lane === 'skip').sort((a, b) => span(a) - span(b));
  skips.forEach((c, i) => (c.laneIndex = i));
  const anyMain = classified.filter((c) => c.lane === 'any' && rank.has(c.r.to.id));
  anyMain.forEach((c, i) => (c.anyIndex = i));
  const anyClosed = classified.filter((c) => c.lane === 'any' && !rank.has(c.r.to.id));
  const gutter = classified.filter((c) => c.lane === 'closed' || c.lane === 'reopen');
  gutter.forEach((c, i) => (c.gutterIndex = i));
  const forwards = classified.filter((c) => c.lane === 'forward');
  const pairs = new Map<string, Classified[]>();
  for (const c of forwards) {
    const key = `${c.r.from?.id}>${c.r.to.id}`;
    pairs.set(key, [...(pairs.get(key) ?? []), c]);
  }
  for (const group of pairs.values()) group.forEach((c, i) => ((c.pairIndex = i), (c.pairCount = group.length)));

  const B = backs.length;
  const rightLanes = skips.length + anyMain.length;
  const hasAny = anyMain.length + anyClosed.length > 0;
  const hasRightColumn = closed.length > 0 || hasAny;

  // --- x geometry ---
  const mainLeft = B > 0 ? PAD_L + 48 + (B - 1) * LANE_PITCH : PAD_R;
  const mainRight = mainLeft + NODE_W;
  const mainCx = mainLeft + NODE_W / 2;
  const laneXLeft = (i: number) => mainLeft - 24 - i * LANE_PITCH;
  const laneXRight = (i: number) => mainRight + 28 + i * LANE_PITCH;
  const gutterBase = mainRight + 28 + rightLanes * LANE_PITCH + 24;
  const termLeft = gutterBase + Math.max(gutter.length, 1) * 12 + 170;
  const termRight = termLeft + NODE_W;
  const trunkX = termRight + TRUNK_LEN;

  // --- y geometry ---
  const topRoutes = anyMain.length;
  const padTop = 24 + topRoutes * 10;
  const startCy = padTop + START_R;
  const mainTop = startCy + START_R + 40;
  const mainY = (i: number) => mainTop + i * (NODE_H + GAP_Y);
  const pillY = mainTop;
  const closedTop = hasAny ? pillY + ANY_H + 56 : mainTop;
  const closedY = (i: number) => closedTop + i * (NODE_H + CLOSED_GAP_Y);

  // --- nodes ---
  const nodes: GraphNode[] = [];
  const nodeById = new Map<string, GraphNode>();
  const addNode = (n: GraphNode) => (nodes.push(n), nodeById.set(n.id, n));

  const hasStart = main.length > 0;
  if (hasStart) {
    addNode({
      id: START_NODE_ID, role: 'start', label: 'START', tag: '', terminal: false,
      x: mainCx - START_R, y: startCy - START_R, width: START_R * 2, height: START_R * 2,
    });
  }
  main.forEach((s, i) =>
    addNode({
      id: s.id, role: 'stage', label: s.name, tag: kindTag(s.kind), stageKind: s.kind, terminal: false,
      x: mainLeft, y: mainY(i), width: NODE_W, height: NODE_H,
    }),
  );
  closed.forEach((s, i) =>
    addNode({
      id: s.id, role: 'stage', label: s.name, tag: kindTag(s.kind), stageKind: s.kind, terminal: true,
      x: termLeft, y: closedY(i), width: NODE_W, height: NODE_H,
    }),
  );
  if (hasAny) {
    addNode({
      id: ANY_NODE_ID, role: 'any', label: 'ALL ACTIVE STAGES', tag: '', terminal: false,
      x: termLeft, y: pillY, width: NODE_W, height: ANY_H,
    });
  }

  // --- port allocation: several arrows touching one side of one node fan out along it ---
  const portTokens = new Map<string, string[]>();
  const portKey = (nodeId: string, side: Side) => `${nodeId}:${side}`;
  const register = (nodeId: string, side: Side, token: string) => {
    const key = portKey(nodeId, side);
    portTokens.set(key, [...(portTokens.get(key) ?? []), token]);
  };
  const port = (nodeId: string, side: Side, token: string): { x: number; y: number } => {
    const node = nodeById.get(nodeId)!;
    const list = portTokens.get(portKey(nodeId, side)) ?? [token];
    const k = Math.max(0, list.indexOf(token));
    return {
      x: side === 'left' ? node.x : node.x + node.width,
      y: node.y + node.height / 2 + spread(k, list.length, 8, node.height / 2 - 8),
    };
  };
  const tok = (c: Classified, end: 's' | 't') => `${c.r.t.id}:${end}`;

  for (const c of classified) {
    const f = c.r.from?.id;
    const t = c.r.to.id;
    switch (c.lane) {
      case 'back': register(f!, 'left', tok(c, 's')); register(t, 'left', tok(c, 't')); break;
      case 'skip': register(f!, 'right', tok(c, 's')); register(t, 'right', tok(c, 't')); break;
      case 'closed': register(f!, 'right', tok(c, 's')); register(t, 'left', tok(c, 't')); break;
      case 'reopen':
        register(f!, 'left', tok(c, 's'));
        register(t, rank.has(t) ? 'right' : 'left', tok(c, 't'));
        break;
      case 'any':
        register(t, 'right', tok(c, 't'));
        break;
      default:
        break;
    }
  }

  // --- edges ---
  const edges: GraphEdge[] = [];
  if (hasStart && main.length > 0) {
    const first = nodeById.get(main[0].id)!;
    edges.push({
      id: 'start', name: '', fromId: START_NODE_ID, toId: first.id, fromLabel: 'Start', toLabel: first.label,
      lane: 'start', anyActive: false, label: null,
      path: `M ${mainCx} ${startCy + START_R} V ${first.y}`,
    });
  }

  const stagger = (laneIndex: number) => ((laneIndex % 3) - 1) * 20;
  const clampY = (y: number, a: number, b: number) => {
    const lo = Math.min(a, b) + LABEL_H;
    const hi = Math.max(a, b) - LABEL_H;
    return lo > hi ? (a + b) / 2 : Math.max(lo, Math.min(hi, y));
  };

  for (const c of classified) {
    const { r } = c;
    const fromId = r.from?.id ?? ANY_NODE_ID;
    const toId = r.to.id;
    let path = '';
    let label: GraphEdge['label'] = null;
    const name = r.t.name;

    switch (c.lane) {
      case 'forward': {
        const x = mainCx + spread(c.pairIndex, c.pairCount, 16, NODE_W / 2 - 16);
        const y1 = nodeById.get(fromId)!.y + NODE_H;
        const y2 = nodeById.get(toId)!.y;
        path = `M ${x} ${y1} V ${y2}`;
        const text = truncate(name);
        const w = Math.round(text.length * LABEL_CHAR_W + 12);
        label = makeLabel(name, x + 8 + w / 2, (y1 + y2) / 2 + spread(c.pairIndex, c.pairCount, 18, 40));
        break;
      }
      case 'back': {
        const s = port(fromId, 'left', tok(c, 's'));
        const t = port(toId, 'left', tok(c, 't'));
        const lx = laneXLeft(c.laneIndex);
        path = `M ${s.x} ${s.y} H ${lx} V ${t.y} H ${t.x}`;
        label = makeLabel(name, lx, clampY((s.y + t.y) / 2 + stagger(c.laneIndex), s.y, t.y));
        break;
      }
      case 'skip': {
        const s = port(fromId, 'right', tok(c, 's'));
        const t = port(toId, 'right', tok(c, 't'));
        const lx = laneXRight(c.laneIndex);
        path = `M ${s.x} ${s.y} H ${lx} V ${t.y} H ${t.x}`;
        label = makeLabel(name, lx, clampY((s.y + t.y) / 2 + stagger(c.laneIndex), s.y, t.y));
        break;
      }
      case 'closed':
      case 'reopen': {
        const fromSide: Side = c.lane === 'closed' ? 'right' : 'left';
        const toSide: Side = c.lane === 'closed' ? 'left' : rank.has(toId) ? 'right' : 'left';
        const s = port(fromId, fromSide, tok(c, 's'));
        const t = port(toId, toSide, tok(c, 't'));
        const gx = gutterBase + c.gutterIndex * 12;
        path = `M ${s.x} ${s.y} H ${gx} V ${t.y} H ${t.x}`;
        label = makeLabel(name, (gx + t.x) / 2, t.y);
        break;
      }
      case 'any': {
        const pill = nodeById.get(ANY_NODE_ID)!;
        const t = port(toId, 'right', tok(c, 't'));
        if (rank.has(toId)) {
          const lx = laneXRight(skips.length + c.anyIndex);
          const topY = 8 + c.anyIndex * 10;
          const px = pill.x + pill.width / 2;
          path = `M ${px} ${pill.y} V ${topY} H ${lx} V ${t.y} H ${t.x}`;
          label = makeLabel(name, lx, clampY((topY + t.y) / 2, topY, t.y));
        } else {
          const py = pill.y + pill.height / 2;
          path = `M ${pill.x + pill.width} ${py} H ${trunkX} V ${t.y} H ${t.x}`;
          label = makeLabel(name, (trunkX + t.x) / 2, t.y);
        }
        break;
      }
    }

    edges.push({
      id: r.t.id, transitionId: r.t.id, name, fromId, toId,
      fromLabel: r.from?.name ?? ANY_LABEL, toLabel: r.to.name,
      lane: c.lane, anyActive: !r.from, path, label,
    });
  }

  // --- canvas size ---
  const mainBottom = main.length > 0 ? mainY(main.length - 1) + NODE_H : mainTop;
  const closedBottom =
    closed.length > 0 ? closedY(closed.length - 1) + NODE_H : hasAny ? pillY + ANY_H : mainBottom;
  const width = hasRightColumn
    ? (anyClosed.length > 0 ? trunkX + 64 : termRight) + PAD_R
    : mainRight + (rightLanes > 0 ? 28 + rightLanes * LANE_PITCH + 64 : 0) + PAD_R;

  return {
    width: Math.round(width),
    height: Math.round(Math.max(mainBottom, closedBottom) + PAD_B),
    nodes,
    edges,
    hasAny,
    ignoredCount: missing,
  };
}
