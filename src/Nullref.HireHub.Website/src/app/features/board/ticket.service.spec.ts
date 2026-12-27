import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { BoardCardColorModeConstants } from '../../api/models/board-card-color-mode-constants';
import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { TicketGridChipConstants } from '../../api/models/ticket-grid-chip-constants';
import { TicketService } from './ticket.service';

describe('TicketService', () => {
  const base = environment.apiBaseUrl;
  let service: TicketService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(TicketService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('getBoard unwraps the items envelope', () => {
    let result: unknown;
    service.getBoard().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/tickets/board`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ id: 't1' }] });
    expect(result).toEqual([{ id: 't1' }]);
  });

  it('getBoardSignals GETs /tickets/board/signals and unwraps the items envelope', () => {
    let result: unknown;
    service.getBoardSignals().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/tickets/board/signals`);
    expect(req.request.method).toBe('GET');
    req.flush({ items: [{ ticketId: 't1', daysInStage: 2 }] });
    expect(result).toEqual([{ ticketId: 't1', daysInStage: 2 }]);
  });

  it('getBoardSignals sends the viewer\'s colour mode as colorMode, and nothing when there is none', () => {
    service.getBoardSignals(BoardCardColorModeConstants.Rules).subscribe();
    const withMode = http.expectOne((r) => r.url === `${base}/tickets/board/signals`);
    expect(withMode.request.params.get('colorMode')).toBe('Rules');
    withMode.flush({ items: [] });

    service.getBoardSignals(null).subscribe();
    const without = http.expectOne((r) => r.url === `${base}/tickets/board/signals`);
    expect(without.request.params.has('colorMode')).toBe(false);
    without.flush({ items: [] });
  });

  it('getBoard sends savedViewId only when a view is chosen (Chunk 52e)', () => {
    service.getBoard('v1').subscribe();
    const withView = http.expectOne((r) => r.url === `${base}/tickets/board`);
    expect(withView.request.params.get('savedViewId')).toBe('v1');
    withView.flush({ items: [] });

    service.getBoard(null).subscribe();
    const without = http.expectOne((r) => r.url === `${base}/tickets/board`);
    expect(without.request.params.has('savedViewId')).toBe(false);
    without.flush({ items: [] });
  });

  it('getBoardSignals sends the same savedViewId next to the colour mode (Chunk 52e)', () => {
    service.getBoardSignals(BoardCardColorModeConstants.Rules, 'v1').subscribe();
    const req = http.expectOne((r) => r.url === `${base}/tickets/board/signals`);
    expect(req.request.params.get('savedViewId')).toBe('v1');
    expect(req.request.params.get('colorMode')).toBe('Rules');
    req.flush({ items: [] });

    service.getBoardSignals(undefined, 'v2').subscribe();
    const viewOnly = http.expectOne((r) => r.url === `${base}/tickets/board/signals`);
    expect(viewOnly.request.params.get('savedViewId')).toBe('v2');
    expect(viewOnly.request.params.has('colorMode')).toBe(false);
    viewOnly.flush({ items: [] });
  });

  it('getBoardColourSettings GETs /board/color-settings', () => {
    let result: unknown;
    service.getBoardColourSettings().subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/board/color-settings`);
    expect(req.request.method).toBe('GET');
    req.flush({ colorMode: 'Source', pills: ['Tags'], rules: [] });
    expect(result).toEqual({ colorMode: 'Source', pills: ['Tags'], rules: [] });
  });

  it('list sends only the provided query params', () => {
    service
      .list({ assignedTo: 'u1', stageKind: StageKindConstants.Active, page: 0, pageSize: 25 })
      .subscribe();
    const req = http.expectOne((r) => r.url === `${base}/tickets`);
    expect(req.request.params.get('assignedTo')).toBe('u1');
    expect(req.request.params.get('stageKind')).toBe('Active');
    expect(req.request.params.get('page')).toBe('0');
    expect(req.request.params.get('pageSize')).toBe('25');
    expect(req.request.params.has('stageId')).toBe(false);
    req.flush({});
  });

  it('list with no query sends no params', () => {
    service.list().subscribe();
    const req = http.expectOne((r) => r.url === `${base}/tickets`);
    expect(req.request.params.keys()).toEqual([]);
    req.flush({});
  });

  it('moveStage PATCHes the stage endpoint and omits outcomeReasonId when unset', () => {
    service.moveStage('t1', 's2').subscribe();
    const req = http.expectOne(`${base}/tickets/t1/stage`);
    expect(req.request.method).toBe('PATCH');
    expect(req.request.body).toEqual({ stageId: 's2' });
    expect('outcomeReasonId' in req.request.body).toBe(false);
    req.flush({});
  });

  it('moveStage sends the submittal details of a move into a Submitted-to-client stage, and only then (Chunk 58a)', () => {
    service.moveStage('t1', 's3', undefined, undefined, { clientContactId: 'cc1', note: 'hi' }).subscribe();
    const req = http.expectOne(`${base}/tickets/t1/stage`);
    expect(req.request.body).toEqual({ stageId: 's3', submittal: { clientContactId: 'cc1', note: 'hi' } });
    req.flush({});

    service.moveStage('t1', 's2').subscribe();
    const plain = http.expectOne(`${base}/tickets/t1/stage`);
    expect('submittal' in plain.request.body).toBe(false);
    plain.flush({});
  });

  it('moveStage includes note and outcomeReasonId when provided', () => {
    service.moveStage('t1', 's2', 'why', 'r1').subscribe();
    const req = http.expectOne(`${base}/tickets/t1/stage`);
    expect(req.request.body).toEqual({ stageId: 's2', note: 'why', outcomeReasonId: 'r1' });
    req.flush({});
  });

  it('bulkMoveStage unwraps items and remaps ticketId to itemId', () => {
    let result: unknown;
    const payload = { ticketIds: ['a', 'b'], toStageId: 's1' };
    service.bulkMoveStage(payload).subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/tickets/bulk/move-stage`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual(payload);
    req.flush({
      items: [
        { ticketId: 'a', succeeded: true },
        { ticketId: 'b', succeeded: false, error: 'Denied' },
      ],
    });
    expect(result).toEqual([
      { itemId: 'a', succeeded: true, error: undefined },
      { itemId: 'b', succeeded: false, error: 'Denied' },
    ]);
  });

  it('history and getEmails unwrap the items envelope', () => {
    const out: unknown[] = [];
    service.history('t1').subscribe((r) => out.push(r));
    service.getEmails('t1').subscribe((r) => out.push(r));
    http.expectOne(`${base}/tickets/t1/history`).flush({ items: [1] });
    http.expectOne(`${base}/tickets/t1/emails`).flush({ items: [2] });
    expect(out).toEqual([[1], [2]]);
  });

  it('getOfferLetterTemplateOptions keeps only id and name', () => {
    let result: unknown;
    service.getOfferLetterTemplateOptions().subscribe((r) => (result = r));
    http
      .expectOne(`${base}/offer-letter-templates`)
      .flush({ items: [{ id: '1', name: 'A', body: 'x' }] });
    expect(result).toEqual([{ id: '1', name: 'A' }]);
  });

  it('block POSTs the reason to /tickets/{id}/block and returns the ticket (Chunk 52c)', () => {
    let result: unknown;
    service.block('t1', 'Waiting on references').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/tickets/t1/block`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ reason: 'Waiting on references' });
    req.flush({ id: 't1', blockedReason: 'Waiting on references' });
    expect(result).toEqual({ id: 't1', blockedReason: 'Waiting on references' });
  });

  it('unblock DELETEs /tickets/{id}/block with no body (Chunk 52c)', () => {
    let result: unknown;
    service.unblock('t1').subscribe((r) => (result = r));
    const req = http.expectOne(`${base}/tickets/t1/block`);
    expect(req.request.method).toBe('DELETE');
    req.flush({ id: 't1', blockedReason: null });
    expect(result).toEqual({ id: 't1', blockedReason: null });
  });

  it('getBoard and getBoardSignals send clientId and facilityId when the board is narrowed (Chunk 57b)', () => {
    service.getBoard(null, { clientId: 'c1', facilityId: 'f1' }).subscribe();
    const board = http.expectOne((r) => r.url === `${base}/tickets/board`);
    expect(board.request.params.get('clientId')).toBe('c1');
    expect(board.request.params.get('facilityId')).toBe('f1');
    board.flush({ items: [] });

    service.getBoardSignals(null, 'v1', { clientId: 'c1' }).subscribe();
    const signals = http.expectOne((r) => r.url === `${base}/tickets/board/signals`);
    expect(signals.request.params.get('clientId')).toBe('c1');
    expect(signals.request.params.has('facilityId')).toBe(false);
    signals.flush({ items: [] });
  });

  describe('the pipeline grid (Chunk 59a)', () => {
    it('getGrid GETs /tickets/grid with the API\'s own query names, repeating the assignees and leaving out what is not set', () => {
      let result: unknown;
      service
        .getGrid({
          savedViewId: 'v1',
          clientId: 'c1',
          pipelineId: 'p1',
          assigneeIds: ['u1', 'u2'],
          unassigned: true,
          blockedOnly: false,
          flaggedOnly: true,
          chip: TicketGridChipConstants.PastTarget,
          colorMode: BoardCardColorModeConstants.Rules,
          search: '  jo  ',
          order: 'job:desc',
          pageNumber: 2,
          pageSize: 50,
        })
        .subscribe((r) => (result = r));
      const req = http.expectOne((r) => r.url === `${base}/tickets/grid`);
      expect(req.request.method).toBe('GET');
      const p = req.request.params;
      expect(p.get('SavedViewId')).toBe('v1');
      expect(p.get('ClientId')).toBe('c1');
      expect(p.has('FacilityId')).toBe(false);
      expect(p.get('PipelineId')).toBe('p1');
      expect(p.getAll('AssigneeIds')).toEqual(['u1', 'u2']);
      expect(p.get('Unassigned')).toBe('true');
      expect(p.has('BlockedOnly')).toBe(false);
      expect(p.get('FlaggedOnly')).toBe('true');
      expect(p.get('Chip')).toBe('PastTarget');
      expect(p.get('ColorMode')).toBe('Rules');
      expect(p.get('Search')).toBe('jo');
      expect(p.get('Order')).toBe('job:desc');
      expect(p.get('PageNumber')).toBe('2');
      expect(p.get('PageSize')).toBe('50');
      req.flush({ items: [], totalItems: 0, pageNumber: 2, pageSize: 50, totalPages: 0 });
      expect(result).toMatchObject({ totalItems: 0 });
    });

    it('compare GETs /tickets/compare repeating ticketIds', () => {
      let result: unknown;
      service.compare(['t1', 't2', 't3']).subscribe((r) => (result = r));
      const req = http.expectOne((r) => r.url === `${base}/tickets/compare`);
      expect(req.request.method).toBe('GET');
      expect(req.request.params.getAll('ticketIds')).toEqual(['t1', 't2', 't3']);
      req.flush({ jobId: 'j1' });
      expect(result).toEqual({ jobId: 'j1' });
    });

    it('getGrid sends nothing when no filter is set', () => {
      service.getGrid({}).subscribe();
      const req = http.expectOne((r) => r.url === `${base}/tickets/grid`);
      expect(req.request.params.keys()).toEqual([]);
      req.flush({ items: [] });
    });

    it('patchFields PATCHes /tickets/{id}/fields with just the edited fields', () => {
      let result: unknown;
      service.patchFields('t1', { clearAssignee: true, customFieldValues: { f1: null } }).subscribe((r) => (result = r));
      const req = http.expectOne(`${base}/tickets/t1/fields`);
      expect(req.request.method).toBe('PATCH');
      expect(req.request.body).toEqual({ clearAssignee: true, customFieldValues: { f1: null } });
      req.flush({ id: 't1' });
      expect(result).toEqual({ id: 't1' });
    });
  });
});
