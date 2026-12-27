import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { WorkflowModel } from '../../../api/models/workflow-model';
import { ButtonComponent } from '../../../shared/components/button/button';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';
import {
  ANY_NODE_ID,
  GraphEdge,
  GraphNode,
  buildTransitionRows,
  buildWorkflowLayout,
} from './workflow-graph.layout';

/**
 * Read-only "Explain workflow" dialog: a JIRA-style graph of one pipeline's stages and allowed
 * transitions (see workflow-graph.layout.ts for how it is laid out), plus a collapsible plain-text
 * "All transitions" table that doubles as the screen-reader alternative. Data comes from the
 * per-pipeline cached PipelineService.workflow().
 */
@Component({
  selector: 'app-workflow-dialog',
  standalone: true,
  imports: [PageHelpComponent, ModalComponent, ButtonComponent, SkeletonComponent],
  templateUrl: './workflow-dialog.html',
  styleUrl: './workflow-dialog.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class WorkflowDialogComponent implements OnInit {
  readonly pipelineId = input.required<string>();
  readonly pipelineName = input<string>('');
  readonly closed = output<void>();

  private readonly pipelines = inject(PipelineService);

  readonly workflow = signal<WorkflowModel | null>(null);
  readonly loading = signal(true);
  readonly failed = signal(false);
  /** Node id being hovered/keyboard-focused. */
  private readonly hoverId = signal<string | null>(null);
  /** Node id pinned by click/Enter/Space (click again to release). */
  readonly pinnedId = signal<string | null>(null);
  /** The node whose arrows stay bright while everything else dims. */
  readonly focusId = computed(() => this.hoverId() ?? this.pinnedId());
  readonly tableOpen = signal(false);

  readonly layout = computed(() => {
    const w = this.workflow();
    return w ? buildWorkflowLayout(w) : null;
  });
  readonly rows = computed(() => {
    const w = this.workflow();
    return w ? buildTransitionRows(w) : [];
  });
  readonly hasTransitions = computed(() => this.rows().length > 0);
  readonly title = computed(() => this.workflow()?.pipelineName || this.pipelineName() || 'Workflow');

  readonly ariaSummary = computed(() => {
    const l = this.layout();
    if (!l) return '';
    const stages = l.nodes.filter((n) => n.role === 'stage').length;
    return `Workflow diagram with ${stages} stages and ${this.rows().length} transitions. A full text list is in the All transitions table below.`;
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.pipelines.workflow(this.pipelineId()).subscribe({
      next: (w) => {
        this.workflow.set(w);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  setFocus(id: string | null): void {
    this.hoverId.set(id);
  }

  togglePin(id: string): void {
    this.pinnedId.update((p) => (p === id ? null : id));
  }

  toggleTable(): void {
    this.tableOpen.update((v) => !v);
  }

  private nodeIsActive(id: string): boolean {
    const n = this.layout()?.nodes.find((x) => x.id === id);
    return n?.role === 'stage' && !n.terminal;
  }

  /** Is this arrow part of the focused node's neighbourhood? ("any" arrows belong to every Active stage.) */
  isEdgeHighlighted(edge: GraphEdge): boolean {
    const f = this.focusId();
    if (!f) return false;
    if (edge.fromId === f || edge.toId === f) return true;
    return edge.anyActive && this.nodeIsActive(f);
  }

  isNodeDimmed(node: GraphNode): boolean {
    const f = this.focusId();
    if (!f || node.id === f) return false;
    if (node.role === 'start') return !this.isNeighbour(node.id, f);
    if (node.id === ANY_NODE_ID) return !(this.nodeIsActive(f) || this.isNeighbour(node.id, f));
    return !this.isNeighbour(node.id, f);
  }

  private isNeighbour(a: string, b: string): boolean {
    const edges = this.layout()?.edges ?? [];
    return edges.some((e) => (e.fromId === a && e.toId === b) || (e.fromId === b && e.toId === a));
  }

  edgeTitle(edge: GraphEdge): string {
    return edge.name ? `${edge.name}: ${edge.fromLabel} → ${edge.toLabel}` : `${edge.fromLabel} → ${edge.toLabel}`;
  }

  nodeAria(node: GraphNode): string {
    if (node.role === 'start') return 'Start: new applications enter the first stage';
    if (node.role === 'any') return 'All active stages: transitions from here can start from any Active stage';
    const edges = this.layout()?.edges ?? [];
    const out = edges.filter((e) => e.fromId === node.id).length;
    const inn = edges.filter((e) => e.toId === node.id).length;
    return `${node.label}, ${node.tag.replace(/^\S+\s/, '').toLowerCase()} stage, ${inn} incoming and ${out} outgoing transitions`;
  }

  nodeClass(node: GraphNode): string {
    if (node.role !== 'stage') return node.role;
    const kind = node.stageKind ?? StageKindConstants.Active;
    return `stage stage--${kind.toLowerCase()}${node.terminal ? ' is-terminal' : ''}`;
  }

  /** Text baseline for the label, leaving room for the kind tag underneath. */
  labelY(node: GraphNode): number {
    return node.y + node.height / 2 - 4;
  }

  trackNode = (_: number, n: GraphNode) => n.id;
  trackEdge = (_: number, e: GraphEdge) => e.id;
}
