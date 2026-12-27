import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, Subject, of, throwError } from 'rxjs';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { StageMilestoneConstants } from '../../../api/models/stage-milestone-constants';
import { WorkflowModel } from '../../../api/models/workflow-model';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { WorkflowDialogComponent } from './workflow-dialog';

const stage = (id: string, ordinal: number, kind: StageKindConstants) => ({
  id,
  pipelineId: 'p1',
  name: id,
  ordinal,
  kind,
  milestone: StageMilestoneConstants.Applied,
  isSelectionProcedure: false,
});

const workflow: WorkflowModel = {
  pipelineId: 'p1',
  pipelineName: 'Default hiring',
  stages: [
    stage('applied', 0, StageKindConstants.Active),
    stage('interview', 1, StageKindConstants.Active),
    stage('hired', 2, StageKindConstants.Hired),
    stage('rejected', 3, StageKindConstants.Rejected),
  ],
  transitions: [
    { id: 't1', name: 'Advance', fromStageId: 'applied', toStageId: 'interview' },
    { id: 't2', name: 'Send back', fromStageId: 'interview', toStageId: 'applied' },
    { id: 't3', name: 'Hire', fromStageId: 'interview', toStageId: 'hired' },
    { id: 't4', name: 'Reject', fromStageId: null, toStageId: 'rejected' },
  ],
};

describe('WorkflowDialogComponent', () => {
  const load = vi.fn<(id: string) => Observable<WorkflowModel>>();
  let fixture: ComponentFixture<WorkflowDialogComponent>;
  const el = () => fixture.nativeElement as HTMLElement;

  function create(): void {
    TestBed.configureTestingModule({
      imports: [WorkflowDialogComponent],
      providers: [{ provide: PipelineService, useValue: { workflow: load } }],
    });
    fixture = TestBed.createComponent(WorkflowDialogComponent);
    fixture.componentRef.setInput('pipelineId', 'p1');
    fixture.componentRef.setInput('pipelineName', 'Default hiring');
    fixture.detectChanges();
  }

  beforeEach(() => load.mockReset().mockReturnValue(of(workflow)));

  it('opens as a dialog and renders one node per stage plus START and the ANY node', () => {
    create();
    expect(load).toHaveBeenCalledWith('p1');
    expect(el().querySelector('[role="dialog"]')).not.toBeNull();
    const nodes = el().querySelectorAll('svg .wf__node');
    // START + 4 stages + "all active stages"
    expect(nodes.length).toBe(6);
    expect(el().querySelectorAll('svg .wf__node.stage').length).toBe(4);
    expect(el().querySelector('.wf__node.any')).not.toBeNull();
    expect(el().textContent).toContain('APPLIED');
    expect(el().textContent).toContain('HIRED');
  });

  it('gives each arrow a hover title "Name: FROM → TO"', () => {
    create();
    const titles = Array.from(el().querySelectorAll('.wf__edge title')).map((t) => t.textContent);
    expect(titles).toContain('Advance: applied → interview');
    expect(titles).toContain('Reject: Any active stage → rejected');
  });

  it('shows the collapsible All transitions table with one row per transition', () => {
    create();
    expect(el().querySelector('table')).toBeNull();
    (el().querySelector('.wf__table-toggle') as HTMLButtonElement).click();
    fixture.detectChanges();
    const rows = el().querySelectorAll('tbody tr');
    expect(rows.length).toBe(4);
    expect(rows[3].textContent).toContain('Any active stage');
  });

  it('highlights a focused node\'s arrows and dims the rest', () => {
    create();
    const hired = Array.from(el().querySelectorAll('.wf__node.stage')).find((n) => n.textContent?.includes('HIRED'))!;
    hired.dispatchEvent(new Event('mouseenter'));
    fixture.detectChanges();
    expect(el().querySelector('.wf__canvas')!.classList.contains('wf--focus')).toBe(true);
    expect(el().querySelectorAll('.wf__edge.is-hi').length).toBe(1);
  });

  it('pins a node on click (aria-pressed) and releases it on a second click', () => {
    create();
    const node = el().querySelector('.wf__node.stage') as SVGGElement;
    node.dispatchEvent(new Event('click'));
    fixture.detectChanges();
    expect(node.getAttribute('aria-pressed')).toBe('true');
    expect(el().querySelector('.wf__canvas')!.classList.contains('wf--focus')).toBe(true);
    node.dispatchEvent(new Event('click'));
    fixture.detectChanges();
    expect(node.getAttribute('aria-pressed')).toBe('false');
  });

  it('shows the empty state when the workflow has no transitions', () => {
    load.mockReturnValue(of({ ...workflow, transitions: [] }));
    create();
    expect(el().textContent).toContain('This workflow has no transitions defined.');
    expect(el().querySelector('[data-testid="workflow-canvas"]')).toBeNull();
  });

  it('shows a loading state, then content', () => {
    const s = new Subject<WorkflowModel>();
    load.mockReturnValue(s);
    create();
    expect(el().querySelector('[aria-busy="true"]')).not.toBeNull();
    s.next(workflow);
    s.complete();
    fixture.detectChanges();
    expect(el().querySelector('[aria-busy="true"]')).toBeNull();
    expect(el().querySelector('svg')).not.toBeNull();
  });

  it('shows an error with Try again that reloads', () => {
    load.mockReturnValueOnce(throwError(() => new Error('500')));
    create();
    expect(el().querySelector('[role="alert"]')!.textContent).toContain("couldn't load");
    const retry = Array.from(el().querySelectorAll('[role="alert"] button')).find((b) => b.textContent?.includes('Try again')) as HTMLButtonElement;
    retry.click();
    fixture.detectChanges();
    expect(load).toHaveBeenCalledTimes(2);
    expect(el().querySelector('svg')).not.toBeNull();
  });

  it('emits closed from the Close button', () => {
    create();
    const closed = vi.fn();
    fixture.componentInstance.closed.subscribe(closed);
    const btn = Array.from(el().querySelectorAll('.modal-actions button')).find((b) => b.textContent?.includes('Close')) as HTMLButtonElement;
    btn.click();
    expect(closed).toHaveBeenCalled();
  });
});
