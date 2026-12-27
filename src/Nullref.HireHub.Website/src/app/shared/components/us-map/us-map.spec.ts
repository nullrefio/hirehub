import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, Subject, of, throwError } from 'rxjs';
import { LicenceKindConstants } from '../../../api/models/licence-kind-constants';
import { LicenceStatusConstants } from '../../../api/models/licence-status-constants';
import { UsMapLayout, buildCountMap, buildLicenceMap } from '../us-state-map/us-state-map-model';
import { UsAtlasShapes } from './us-atlas.service';
import { UsMapArc, UsMapDot, UsMapRing } from './us-map-model';
import { US_MAP_VIEW_KEY, UsMapComponent } from './us-map';
import { TEST_SHAPES, provideUsAtlasStub, squareShapes } from './us-map.testing';

const licences = (): UsMapLayout =>
  buildLicenceMap([
    { state: 'OR', kind: LicenceKindConstants.Single, status: LicenceStatusConstants.Valid, expiresOn: '2027-01-02' },
    { state: 'TX', kind: LicenceKindConstants.Compact, status: LicenceStatusConstants.Valid, expiresOn: null },
    { state: 'CA', kind: LicenceKindConstants.Single, status: LicenceStatusConstants.Expired, expiresOn: '2026-08-01' },
  ]);

const dot = (over: Partial<UsMapDot> = {}): UsMapDot => ({
  id: 'd1',
  lat: 45.52,
  lon: -122.68,
  radius: 'm',
  shape: 'circle',
  mark: '4',
  ariaLabel: 'Portland: 4 people',
  actionable: true,
  ...over,
});

describe('UsMapComponent', () => {
  let fixture: ComponentFixture<UsMapComponent>;
  let selected: string[];
  let dotsSelected: string[];
  const el = () => fixture.nativeElement as HTMLElement;
  const state = (code: string) => el().querySelector(`[data-state="${code}"]`) as SVGGElement;
  const dotEl = (id: string) => el().querySelector(`[data-dot="${id}"]`) as SVGGElement;
  const key = (target: Element, name: string) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: name, cancelable: true, bubbles: true }));
    fixture.detectChanges();
  };
  const button = (label: string) => Array.from(el().querySelectorAll('button')).find((b) => b.textContent?.trim() === label) as HTMLButtonElement;

  function create(opts: { map?: UsMapLayout; label?: string; shapes?: () => Observable<UsAtlasShapes>; inputs?: Record<string, unknown> } = {}) {
    TestBed.configureTestingModule({ imports: [UsMapComponent], providers: [provideUsAtlasStub(opts.shapes)] });
    fixture = TestBed.createComponent(UsMapComponent);
    fixture.componentRef.setInput('map', opts.map ?? licences());
    fixture.componentRef.setInput('mapLabel', opts.label ?? 'Licensed in');
    for (const [k, v] of Object.entries(opts.inputs ?? {})) fixture.componentRef.setInput(k, v);
    selected = [];
    dotsSelected = [];
    fixture.componentInstance.stateSelected.subscribe((s) => selected.push(s));
    fixture.componentInstance.dotSelected.subscribe((s) => dotsSelected.push(s));
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => localStorage.removeItem(US_MAP_VIEW_KEY));

  describe('the outline view', () => {
    it('draws one path per state with its label and data-state, and names the map', () => {
      create();

      expect(el().querySelectorAll('path[class~="usm__rect"]').length).toBe(51);
      expect(el().querySelectorAll('[data-state]').length).toBe(51);
      expect(el().querySelector('svg.usm__svg')?.getAttribute('aria-label')).toBe('Licensed in');
      expect(state('OR').getAttribute('aria-label')).toBe('Oregon (OR): licensed, single-state licence, valid until 2 Jan 2027');
      expect(state('NY').getAttribute('aria-label')).toBe('New York (NY): no verified licence on file');
      expect(el().querySelector('app-us-state-map')).toBeNull();
    });

    it('tells the fills apart by pattern and mark, with the pattern defined in this instance', () => {
      const cmp = create();

      expect(state('OR').getAttribute('data-style')).toBe('solid');
      expect(state('TX').getAttribute('data-style')).toBe('hatch');
      expect(state('CA').getAttribute('data-style')).toBe('outline');
      const fill = state('TX').querySelector('path')?.getAttribute('fill') ?? '';
      const id = /url\(#(.+)\)/.exec(fill)?.[1] ?? '';
      expect(id).toContain(cmp.uid);
      expect(el().querySelector(`pattern[id="${id}"]`)).toBeTruthy();
      expect(state('OR').querySelector('.usm__mark')?.textContent?.trim()).toBe('L');
      expect(state('TX').querySelector('.usm__mark')?.textContent?.trim()).toBe('C');
      expect(state('CA').querySelector('.usm__mark')?.textContent?.trim()).toBe('E');
      expect(state('NY').querySelector('.usm__mark')).toBeNull();
      expect(state('OR').querySelector('.usm__code')?.textContent?.trim()).toBe('OR');
    });

    it('writes no code on a state too small for it, but keeps it labelled and in the table', () => {
      create({ shapes: () => of({ ...TEST_SHAPES, states: TEST_SHAPES.states.map((s) => (s.code === 'RI' ? { ...s, area: 40 } : s)) }) });

      expect(state('RI').querySelector('.usm__code')).toBeNull();
      expect(state('RI').getAttribute('aria-label')).toContain('Rhode Island');
      expect(state('OR').querySelector('.usm__code')).toBeTruthy();
    });

    it('shows the summary, the legend naming every pattern in words, and the text table, all in the DOM', () => {
      create();

      expect(el().querySelector('[data-testid="us-map-summary"]')?.textContent).toContain('Can work in 2 states');
      const legend = Array.from(el().querySelectorAll('[data-testid="us-map-legend"] li')).map((li) => li.textContent?.trim());
      expect(legend.length).toBeGreaterThanOrEqual(4);
      expect(legend.join('|')).toContain('Compact');
      expect(legend.join('|')).toContain('Expired');
      const rows = Array.from(el().querySelectorAll('[data-testid="us-map-table"] tbody tr')).map((r) => `${r.querySelector('th')?.textContent?.trim()} ${r.querySelector('td')?.textContent?.trim()}`);
      expect(rows).toEqual([
        'California (CA) licence expired on 1 Aug 2026 (single-state licence), not cleared to work',
        'Oregon (OR) licensed, single-state licence, valid until 2 Jan 2027',
        'Texas (TX) licensed, compact (NLC) licence, no expiry date',
      ]);
      expect(el().querySelector('details')).toBeTruthy();
    });

    it('says so, in words, when there is nothing and offers no table', () => {
      create({ map: buildLicenceMap([]) });

      expect(el().querySelector('[data-testid="us-map-empty"]')?.textContent).toContain('Nothing to show');
      expect(el().querySelector('[data-testid="us-map-table"]')).toBeNull();
    });

    it('shows the skeleton while the outline loads, then the map', () => {
      const pending = new Subject<UsAtlasShapes>();
      create({ shapes: () => pending });

      expect(el().querySelector('app-skeleton')).toBeTruthy();
      expect(el().querySelector('[data-state]')).toBeNull();
      expect(el().querySelector('[data-testid="us-map-summary"]')).toBeTruthy();
      pending.next(TEST_SHAPES);
      fixture.detectChanges();
      expect(el().querySelector('app-skeleton')).toBeNull();
      expect(el().querySelectorAll('[data-state]').length).toBe(51);
    });
  });

  describe('keyboard', () => {
    it('has one tab stop for the states that follows focus, and arrows use the tile-grid neighbours', () => {
      create();
      const stops = () => Array.from(el().querySelectorAll('[data-state]')).filter((n) => n.getAttribute('tabindex') === '0');
      expect(stops().length).toBe(1);

      document.body.appendChild(el());
      try {
        state('OR').focus();
        fixture.detectChanges();
        expect(stops().map((n) => n.getAttribute('data-state'))).toEqual(['OR']);

        key(state('OR'), 'ArrowRight');
        expect(stops().map((n) => n.getAttribute('data-state'))).toEqual(['NV']);
        expect(document.activeElement).toBe(state('NV'));

        key(state('NV'), 'End');
        expect(document.activeElement).toBe(state('FL'));
        key(state('FL'), 'Home');
        expect(document.activeElement).toBe(state('AK'));
      } finally {
        el().remove();
      }
    });

    it('reads the focused state out in the visible line and draws a ring on it', () => {
      create();
      state('CA').dispatchEvent(new FocusEvent('focus'));
      fixture.detectChanges();

      expect(el().querySelector('[data-testid="us-map-focus"]')?.textContent).toContain('California (CA): licence expired');
      expect(el().querySelector('.usmap__focus-ring')).toBeTruthy();
      state('CA').dispatchEvent(new FocusEvent('blur'));
      fixture.detectChanges();
      expect(el().querySelector('.usmap__focus-ring')).toBeNull();
    });

    it('is read-only for a licence map: images, and nothing is emitted on click or Enter', () => {
      create();

      expect(state('OR').getAttribute('role')).toBe('img');
      state('OR').dispatchEvent(new MouseEvent('click', { bubbles: true }));
      key(state('OR'), 'Enter');
      expect(selected).toEqual([]);
    });

    describe('as a count map', () => {
      const counts = () => buildCountMap({ OR: 5, WA: 1 }, { unit: ['open opening', 'open openings'], selectable: true });

      it('makes only the states with a count buttons, prints the number and starts the tab stop on one', () => {
        create({ map: counts(), label: 'Open openings by state' });

        expect(state('OR').getAttribute('role')).toBe('button');
        expect(state('NY').getAttribute('role')).toBe('img');
        expect(state('OR').querySelector('.usm__mark')?.textContent?.trim()).toBe('5');
        expect(el().querySelectorAll('[data-state][tabindex="0"]').length).toBe(1);
        expect(state('WA').getAttribute('tabindex')).toBe('0');
      });

      it('emits the state on click, Enter and Space, but not for a state with nothing', () => {
        create({ map: counts(), label: 'Open openings by state' });

        state('OR').dispatchEvent(new MouseEvent('click', { bubbles: true }));
        key(state('WA'), 'Enter');
        key(state('OR'), ' ');
        state('NY').dispatchEvent(new MouseEvent('click', { bubbles: true }));
        key(state('NY'), 'Enter');

        expect(selected).toEqual(['OR', 'WA', 'OR']);
      });
    });
  });

  describe('dots, rings and arcs', () => {
    const dots = [
      dot(),
      dot({ id: 'd2', lat: 30.27, lon: -97.74, shape: 'square', radius: 'xl', mark: '9', ariaLabel: 'Austin: 9 people' }),
      dot({ id: 'd3', lat: 47.6, lon: -122.33, shape: 'triangle', actionable: false, ariaLabel: 'Seattle: 2 people' }),
      dot({ id: 'd4', lat: 43.6, lon: -116.2, shape: 'ring', ariaLabel: 'Boise: none' }),
    ];

    it('draws each dot with its shape and size, labelled, west to east', () => {
      create({ inputs: { dots } });

      const ids = Array.from(el().querySelectorAll('[data-dot]')).map((n) => n.getAttribute('data-dot'));
      expect(ids).toEqual(['d1', 'd3', 'd4', 'd2']);
      expect(dotEl('d2').querySelector('rect')).toBeTruthy();
      expect(dotEl('d3').querySelector('path')).toBeTruthy();
      expect(dotEl('d1').querySelector('circle')).toBeTruthy();
      expect(dotEl('d2').getAttribute('data-size')).toBe('xl');
      expect(dotEl('d4').getAttribute('data-shape')).toBe('ring');
      expect(dotEl('d1').getAttribute('aria-label')).toBe('Portland: 4 people');
      expect(dotEl('d1').getAttribute('role')).toBe('button');
      expect(dotEl('d3').getAttribute('role')).toBe('img');
      expect(dotEl('d1').textContent).toContain('4');
    });

    it('gives the dots their own single tab stop, moved by arrow keys, and emits on Enter for an actionable dot only', () => {
      create({ inputs: { dots } });
      const stops = () => Array.from(el().querySelectorAll('[data-dot]')).filter((n) => n.getAttribute('tabindex') === '0');
      expect(stops().map((n) => n.getAttribute('data-dot'))).toEqual(['d1']);

      document.body.appendChild(el());
      try {
        dotEl('d1').focus();
        key(dotEl('d1'), 'ArrowRight');
        expect(document.activeElement).toBe(dotEl('d3'));
        expect(stops().map((n) => n.getAttribute('data-dot'))).toEqual(['d3']);
        key(dotEl('d3'), 'Enter');
        expect(dotsSelected).toEqual([]);
        key(dotEl('d3'), 'End');
        expect(document.activeElement).toBe(dotEl('d2'));
        key(dotEl('d2'), 'Enter');
        dotEl('d1').dispatchEvent(new MouseEvent('click', { bubbles: true }));
        expect(dotsSelected).toEqual(['d2', 'd1']);
        expect(el().querySelector('[data-testid="us-map-focus"]')?.textContent).toContain('Austin: 9 people');
      } finally {
        el().remove();
      }
    });

    it('lists what has no place on the map as text', () => {
      create({ inputs: { dots: [dot(), dot({ id: 'pr', lat: 18.22, lon: -66.59, ariaLabel: 'San Juan, PR: 3 people' })] } });

      expect(el().querySelector('[data-dot="pr"]')).toBeNull();
      expect(el().querySelector('[data-testid="us-map-unmapped"]')?.textContent).toContain('Not on the map: San Juan, PR: 3 people');
      expect(el().querySelectorAll('[data-dot]').length).toBe(1);
    });

    it('lists no unmapped line when everything is on the map', () => {
      create({ inputs: { dots } });
      expect(el().querySelector('[data-testid="us-map-unmapped"]')).toBeNull();
    });

    it('draws rings dashed with a label and arcs between state centres, wider for more', () => {
      const rings: UsMapRing[] = [{ lat: 45.52, lon: -122.68, miles: 50, label: 'Within 50 miles' }];
      const arcs: UsMapArc[] = [
        { from: 'OR', to: 'TX', count: 8, ariaLabel: '8 people from Oregon to Texas' },
        { from: 'WA', to: 'TX', count: 2, ariaLabel: '2 people from Washington to Texas' },
        { from: 'OR', to: 'OR', count: 1, ariaLabel: 'same state' },
        { from: 'OR', to: 'ZZ', count: 1, ariaLabel: 'unknown' },
      ];
      create({ inputs: { rings, arcs } });

      expect(el().querySelector('.usmap__ring circle')).toBeTruthy();
      expect(el().querySelector('.usmap__ring')?.getAttribute('aria-label')).toBe('Within 50 miles');
      const drawn = Array.from(el().querySelectorAll('.usmap__arc'));
      expect(drawn.map((a) => a.getAttribute('aria-label'))).toEqual(['8 people from Oregon to Texas', '2 people from Washington to Texas']);
      expect(Number(drawn[0].getAttribute('stroke-width'))).toBeGreaterThan(Number(drawn[1].getAttribute('stroke-width')));
    });

    it('zooms the view box to the focus circle', () => {
      create();
      const whole = el().querySelector('svg.usm__svg')?.getAttribute('viewBox');
      expect(whole).toBe('0 0 975 610');
      fixture.componentRef.setInput('focus', { lat: 45.52, lon: -122.68, miles: 40 });
      fixture.detectChanges();
      const box = (el().querySelector('svg.usm__svg')?.getAttribute('viewBox') ?? '').split(' ').map(Number);
      expect(box[2]).toBeLessThan(975);
      expect(box[2]).toBeGreaterThanOrEqual(120);
    });
  });

  describe('grid view and fallback', () => {
    it('toggles to the tile grid with the same inputs, forwards its selections, and remembers the choice', () => {
      create({ map: buildCountMap({ OR: 5 }, { unit: ['open opening', 'open openings'], selectable: true }) });
      expect(button('Map view').getAttribute('aria-pressed')).toBe('true');
      expect(button('Grid view').getAttribute('aria-pressed')).toBe('false');

      button('Grid view').click();
      fixture.detectChanges();

      expect(el().querySelector('app-us-state-map')).toBeTruthy();
      expect(el().querySelector('svg.usmap__svg')).toBeNull();
      expect(el().querySelector('app-us-state-map svg')?.getAttribute('aria-label')).toBe('Licensed in');
      expect(button('Grid view').getAttribute('aria-pressed')).toBe('true');
      expect(localStorage.getItem(US_MAP_VIEW_KEY)).toBe('grid');
      state('OR').dispatchEvent(new MouseEvent('click', { bubbles: true }));
      expect(selected).toEqual(['OR']);
      // the legend and the table are still on the page
      expect(el().querySelector('[data-testid="us-map-legend"]')).toBeTruthy();
      expect(el().querySelector('[data-testid="us-map-table"]')).toBeTruthy();

      button('Map view').click();
      fixture.detectChanges();
      expect(el().querySelector('app-us-state-map')).toBeNull();
      expect(localStorage.getItem(US_MAP_VIEW_KEY)).toBe('map');
    });

    it('starts on the grid for a viewer who chose it last time', () => {
      localStorage.setItem(US_MAP_VIEW_KEY, 'grid');
      create();
      expect(el().querySelector('app-us-state-map')).toBeTruthy();
    });

    it('survives a localStorage that throws', () => {
      const get = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
        throw new Error('blocked');
      });
      const set = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
        throw new Error('blocked');
      });
      try {
        create();
        expect(el().querySelector('svg.usmap__svg')).toBeTruthy();
        button('Grid view').click();
        fixture.detectChanges();
        expect(el().querySelector('app-us-state-map')).toBeTruthy();
      } finally {
        get.mockRestore();
        set.mockRestore();
      }
    });

    it('hides the toggle when the caller does not want it', () => {
      create({ inputs: { showGridToggle: false } });
      expect(el().querySelector('.usmap__toggle')).toBeNull();
    });

    it('shows the grid and a one-line note when the outline fails to load, with no toggle to a map that is not there', () => {
      create({ shapes: () => throwError(() => new Error('404')) });

      expect(el().querySelector('app-us-state-map')).toBeTruthy();
      expect(el().querySelector('svg.usmap__svg')).toBeNull();
      expect(el().querySelector('[data-testid="us-map-fallback-note"]')?.textContent).toContain('The map outline could not load; showing the grid.');
      expect(el().querySelector('.usmap__toggle')).toBeNull();
      expect(localStorage.getItem(US_MAP_VIEW_KEY)).toBeNull();
      expect(el().querySelectorAll('[data-state]').length).toBe(51);
    });
  });

  it('gives two maps on one page different pattern ids', () => {
    create();
    const first = fixture.componentInstance.uid;
    const second = TestBed.createComponent(UsMapComponent).componentInstance.uid;
    expect(first).not.toBe(second);
  });

  it('squareShapes can be limited to some states', () => {
    expect(squareShapes(['OR', 'WA']).states.map((s) => s.code).sort()).toEqual(['OR', 'WA']);
  });
});
