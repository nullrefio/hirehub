import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TreemapNodeInput, buildTreemapLayout } from '../treemap-model';
import { TreemapComponent } from './treemap';

const nodes: TreemapNodeInput[] = [
  { key: 'c1', label: 'Cedar Grove Health', value: 60, isOther: false, href: '/clients/c1', readout: 'Cedar Grove Health: 60.', children: [{ key: 'c1/f1', label: 'North Campus', value: 40, isOther: false, readout: 'Cedar Grove Health, North Campus: 40.' }, { key: 'c1/f2', label: 'Rehab Wing', value: 20, isOther: false, readout: 'Cedar Grove Health, Rehab Wing: 20.' }] },
  { key: 'o', label: 'Other clients', value: 40, isOther: true, readout: 'Other clients: 40.' },
];

describe('TreemapComponent (Chunk 65b)', () => {
  let fixture: ComponentFixture<TreemapComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  async function create(layout = buildTreemapLayout(nodes)) {
    TestBed.configureTestingModule({ imports: [TreemapComponent] });
    fixture = TestBed.createComponent(TreemapComponent);
    fixture.componentRef.setInput('layout', layout);
    fixture.componentRef.setInput('summary', 'Treemap summary.');
    fixture.detectChanges();
    await fixture.whenStable();
  }
  const key = async (name: string) => {
    q('tm-hit')!.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }));
    fixture.detectChanges();
    await fixture.whenStable();
  };

  it('draws a cell per node with its name in words, and hatches the folded "Other" node', async () => {
    await create();
    expect(el().querySelectorAll('[data-testid^="tm-cell-"]')).toHaveLength(4);
    expect(q('tm-svg')!.textContent).toContain('Cedar Grove Health');
    expect(q('tm-svg')!.textContent).toContain('North Campus');
    const other = q('tm-cell-o')!.querySelector('rect')!;
    expect(other.getAttribute('fill')).toMatch(/^url\(#tm-\d+-hatch\)$/);
    expect(q('tm-legend')!.textContent).toContain('Hatched');
    expect(el().querySelector('pattern')).not.toBeNull();
  });

  it('is one tab stop whose arrow keys read each cell in reading order through an aria-live readout', async () => {
    await create();
    expect(el().querySelectorAll('[tabindex]')).toHaveLength(1);
    expect(q('tm-readout')?.getAttribute('aria-live')).toBe('polite');
    await key('ArrowRight');
    expect(q('tm-readout')?.textContent).toBe('Cedar Grove Health: 60.');
    await key('ArrowRight');
    expect(q('tm-readout')?.textContent).toContain('North Campus');
    expect(q('tm-cursor')).not.toBeNull();
    await key('End');
    expect(q('tm-readout')?.textContent).toBe('Other clients: 40.');
    await key('ArrowRight');
    expect(q('tm-readout')?.textContent).toBe('Other clients: 40.');
    await key('Home');
    expect(q('tm-readout')?.textContent).toBe('Cedar Grove Health: 60.');
    await key('Escape');
    expect(q('tm-readout')?.textContent).toContain('arrow keys');
    expect(q('tm-cursor')).toBeNull();
  });

  it('opens the client page on Enter for a client or its facility, and does nothing on a folded node', async () => {
    await create();
    const opened: string[] = [];
    fixture.componentInstance.opened.subscribe((h) => opened.push(h));
    await key('Enter');
    await key('Home');
    await key('Enter');
    await key('ArrowRight');
    await key('Enter');
    await key('End');
    await key('Enter');
    expect(opened).toEqual(['/clients/c1', '/clients/c1']);
  });

  it('describes the picture for assistive technology', async () => {
    await create();
    expect(el().querySelector('desc')?.textContent).toContain('Treemap summary.');
  });

  it('shows the empty text when nothing can be drawn', async () => {
    await create(buildTreemapLayout([]));
    expect(q('tm-empty')).not.toBeNull();
    expect(el().querySelector('svg.tm__svg')).toBeNull();
  });
});
