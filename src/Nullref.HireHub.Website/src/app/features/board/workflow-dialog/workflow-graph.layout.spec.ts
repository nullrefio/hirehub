import { PipelineStageModel } from '../../../api/models/pipeline-stage-model';
import { PipelineTransitionModel } from '../../../api/models/pipeline-transition-model';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { StageMilestoneConstants } from '../../../api/models/stage-milestone-constants';
import { WorkflowModel } from '../../../api/models/workflow-model';
import {
  ANY_LABEL,
  ANY_NODE_ID,
  NODE_W,
  START_NODE_ID,
  buildTransitionRows,
  buildWorkflowLayout,
} from './workflow-graph.layout';

const stage = (id: string, ordinal: number, kind = StageKindConstants.Active): PipelineStageModel => ({
  id,
  pipelineId: 'p',
  name: id.toUpperCase(),
  ordinal,
  kind,
  milestone: StageMilestoneConstants.Applied,
  isSelectionProcedure: false,
});
const tr = (id: string, from: string | null, to: string, name = id): PipelineTransitionModel => ({
  id,
  name,
  fromStageId: from,
  toStageId: to,
});
const wf = (transitions: PipelineTransitionModel[], stages?: PipelineStageModel[]): WorkflowModel => ({
  pipelineId: 'p',
  pipelineName: 'Default',
  stages: stages ?? [
    stage('a', 0),
    stage('b', 1),
    stage('c', 2),
    stage('d', 3),
    stage('hired', 4, StageKindConstants.Hired),
    stage('rejected', 5, StageKindConstants.Rejected),
    stage('withdrawn', 6, StageKindConstants.Withdrawn),
  ],
  transitions,
});

describe('buildWorkflowLayout', () => {
  it('ranks Active stages by ordinal top-to-bottom in one column, START above the first', () => {
    const l = buildWorkflowLayout(
      wf([tr('t1', 'c', 'd'), tr('t2', 'a', 'b')], [stage('d', 3), stage('a', 0), stage('c', 2), stage('b', 1)]),
    );
    const node = (id: string) => l.nodes.find((n) => n.id === id)!;
    expect(node('a').y).toBeLessThan(node('b').y);
    expect(node('b').y).toBeLessThan(node('c').y);
    expect(node('c').y).toBeLessThan(node('d').y);
    expect(new Set(['a', 'b', 'c', 'd'].map((id) => node(id).x)).size).toBe(1);
    expect(node(START_NODE_ID).y).toBeLessThan(node('a').y);
    const start = l.edges.find((e) => e.lane === 'start')!;
    expect(start.toId).toBe('a');
  });

  it('puts terminal stages in a right-hand column, ordered by ordinal', () => {
    const l = buildWorkflowLayout(wf([tr('t1', 'd', 'hired'), tr('t2', 'a', 'rejected')]));
    const node = (id: string) => l.nodes.find((n) => n.id === id)!;
    expect(node('hired').x).toBeGreaterThan(node('a').x + NODE_W);
    expect(node('hired').x).toBe(node('rejected').x);
    expect(node('hired').terminal).toBe(true);
    expect(node('hired').y).toBeLessThan(node('rejected').y);
    expect(node('rejected').y).toBeLessThan(node('withdrawn').y);
    expect(l.edges.find((e) => e.id === 't1')!.lane).toBe('closed');
  });

  it('assigns forward / back / skip lanes and gives every back and skip arrow its own lane', () => {
    const l = buildWorkflowLayout(
      wf([
        tr('fwd', 'a', 'b'),
        tr('skip1', 'a', 'c'),
        tr('skip2', 'a', 'd'),
        tr('back1', 'c', 'b'),
        tr('back2', 'd', 'a'),
      ]),
    );
    const lane = (id: string) => l.edges.find((e) => e.id === id)!.lane;
    expect(lane('fwd')).toBe('forward');
    expect(lane('skip1')).toBe('skip');
    expect(lane('back1')).toBe('back');
    expect(lane('back2')).toBe('back');

    const a = l.nodes.find((n) => n.id === 'a')!;
    const mainLeft = a.x;
    const mainRight = a.x + a.width;
    const vx = (id: string) => Number(l.edges.find((e) => e.id === id)!.path.match(/H (\d+(?:\.\d+)?) V/)![1]);
    // back lanes sit left of the column, skip lanes right of it, and no two share an x
    expect(vx('back1')).toBeLessThan(mainLeft);
    expect(vx('back2')).toBeLessThan(mainLeft);
    expect(vx('back1')).not.toBe(vx('back2'));
    expect(vx('skip1')).toBeGreaterThan(mainRight);
    expect(vx('skip2')).toBeGreaterThan(mainRight);
    expect(vx('skip1')).not.toBe(vx('skip2'));
    // shorter span is the inner (closer) lane
    expect(vx('back1')).toBeGreaterThan(vx('back2'));
    // the forward arrow is a straight vertical line on the column
    expect(l.edges.find((e) => e.id === 'fwd')!.path).toMatch(/^M \d+ \d+ V \d+$/);
  });

  it('draws each null-from transition once, from a single ALL ACTIVE STAGES node', () => {
    const l = buildWorkflowLayout(
      wf([tr('rej', null, 'rejected', 'Reject'), tr('wd', null, 'withdrawn', 'Withdraw'), tr('f', 'a', 'b')]),
    );
    const anyEdges = l.edges.filter((e) => e.anyActive);
    expect(anyEdges.map((e) => e.id).sort()).toEqual(['rej', 'wd']);
    expect(anyEdges.every((e) => e.fromId === ANY_NODE_ID && e.fromLabel === ANY_LABEL)).toBe(true);
    expect(l.nodes.filter((n) => n.id === ANY_NODE_ID)).toHaveLength(1);
    expect(l.hasAny).toBe(true);
    // one trunk: both branches leave from the same point of the node
    const start = (id: string) => l.edges.find((e) => e.id === id)!.path.split(' H ')[0];
    expect(start('rej')).toBe(start('wd'));
  });

  it('has no ANY node when there are no null-from transitions', () => {
    const l = buildWorkflowLayout(wf([tr('f', 'a', 'b')]));
    expect(l.hasAny).toBe(false);
    expect(l.nodes.some((n) => n.id === ANY_NODE_ID)).toBe(false);
  });

  it('routes transitions out of a closed stage (Reopen) into the main column', () => {
    const l = buildWorkflowLayout(wf([tr('reopen', 'rejected', 'a', 'Reopen')]));
    expect(l.edges.find((e) => e.id === 'reopen')!.lane).toBe('reopen');
  });

  it('ignores transitions referencing missing stages (and counts them), and skips self-loops', () => {
    const l = buildWorkflowLayout(
      wf([tr('ok', 'a', 'b'), tr('bad-to', 'a', 'nope'), tr('bad-from', 'nope', 'b'), tr('loop', 'b', 'b')]),
    );
    expect(l.edges.filter((e) => e.lane !== 'start').map((e) => e.id)).toEqual(['ok']);
    expect(l.ignoredCount).toBe(2);
  });

  it('copes with an empty workflow', () => {
    const l = buildWorkflowLayout(wf([], []));
    expect(l.nodes).toEqual([]);
    expect(l.edges).toEqual([]);
    expect(l.width).toBeGreaterThan(0);
    expect(l.height).toBeGreaterThan(0);
  });

  it('is deterministic', () => {
    const w = wf([tr('a1', 'a', 'b'), tr('b1', 'c', 'a'), tr('r', null, 'rejected'), tr('h', 'd', 'hired')]);
    expect(buildWorkflowLayout(w)).toEqual(buildWorkflowLayout(w));
  });
});

describe('buildTransitionRows', () => {
  it('names stages, labels null-from as "Any active stage", sorts any last, drops unknown stage ids', () => {
    const rows = buildTransitionRows(
      wf([tr('r', null, 'rejected', 'Reject'), tr('x', 'a', 'zzz'), tr('n', 'b', 'c', 'Next'), tr('f', 'a', 'b', 'Advance')]),
    );
    expect(rows).toEqual([
      { id: 'f', name: 'Advance', from: 'A', to: 'B' },
      { id: 'n', name: 'Next', from: 'B', to: 'C' },
      { id: 'r', name: 'Reject', from: 'Any active stage', to: 'REJECTED' },
    ]);
  });
});
