import { isDialogOpen, isInteractiveTarget, isTypingTarget, NavCell, locate, navigate, shortcutFor, SHORTCUTS } from './board-shortcuts';

const key = (k: string, mods: Partial<KeyboardEvent> = {}) => ({ key: k, ctrlKey: false, metaKey: false, altKey: false, ...mods });

describe('board shortcuts', () => {
  it('maps every documented key, either case', () => {
    expect(shortcutFor(key('j'))).toBe('next-card');
    expect(shortcutFor(key('K'))).toBe('prev-card');
    expect(shortcutFor(key('n'))).toBe('next-column');
    expect(shortcutFor(key('P'))).toBe('prev-column');
    expect(shortcutFor(key('Enter'))).toBe('open');
    expect(shortcutFor(key('a'))).toBe('assign');
    expect(shortcutFor(key('i'))).toBe('assign-me');
    expect(shortcutFor(key('m'))).toBe('note');
    expect(shortcutFor(key('b'))).toBe('block');
    expect(shortcutFor(key('?'))).toBe('help');
    expect(shortcutFor(key('x'))).toBeNull();
    expect(SHORTCUTS.length).toBe(10);
  });

  it('leaves Ctrl, Cmd and Alt combinations to the browser', () => {
    expect(shortcutFor(key('j', { ctrlKey: true }))).toBeNull();
    expect(shortcutFor(key('a', { metaKey: true }))).toBeNull();
    expect(shortcutFor(key('n', { altKey: true }))).toBeNull();
  });

  it('knows typing and interactive targets', () => {
    const input = document.createElement('input');
    const span = document.createElement('span');
    const wrap = document.createElement('div');
    wrap.setAttribute('contenteditable', 'true');
    wrap.appendChild(span);
    const button = document.createElement('button');
    document.body.append(input, wrap, button);
    expect(isTypingTarget(input)).toBe(true);
    expect(isTypingTarget(span)).toBe(true);
    expect(isTypingTarget(button)).toBe(false);
    expect(isTypingTarget(null)).toBe(false);
    expect(isTypingTarget(document)).toBe(false);
    expect(isInteractiveTarget(button)).toBe(true);
    expect(isInteractiveTarget(document.body)).toBe(false);
    input.remove();
    wrap.remove();
    button.remove();
  });

  it('sees an open dialog or menu', () => {
    expect(isDialogOpen(document)).toBe(false);
    const dialog = document.createElement('div');
    dialog.setAttribute('role', 'dialog');
    dialog.setAttribute('aria-modal', 'true');
    document.body.appendChild(dialog);
    expect(isDialogOpen(document)).toBe(true);
    dialog.remove();
  });

  describe('navigation', () => {
    const cells: NavCell[] = [
      { laneKey: 'a', stageId: 's1', ticketIds: ['1', '2', '3'] },
      { laneKey: 'a', stageId: 's2', ticketIds: [] },
      { laneKey: 'a', stageId: 's3', ticketIds: ['4'] },
      { laneKey: 'b', stageId: 's1', ticketIds: ['5', '6'] },
    ];

    it('locates a ticket, or nothing', () => {
      expect(locate(cells, '2')).toMatchObject({ cellIndex: 0, cardIndex: 1, cardCount: 3 });
      expect(locate(cells, 'nope')).toBeNull();
      expect(locate(cells, null)).toBeNull();
    });

    it('lands on the first card when nothing (or something gone) is focused', () => {
      expect(navigate(cells, null, 'next-card')?.ticketId).toBe('1');
      expect(navigate(cells, 'gone', 'prev-column')?.ticketId).toBe('1');
    });

    it('moves within a column and stops at the ends', () => {
      expect(navigate(cells, '1', 'next-card')?.ticketId).toBe('2');
      expect(navigate(cells, '3', 'next-card')).toBeNull();
      expect(navigate(cells, '1', 'prev-card')).toBeNull();
    });

    it('jumps columns, skipping empty ones, keeping the row where it can, and carrying on into the next lane', () => {
      expect(navigate(cells, '2', 'next-column')?.ticketId).toBe('4');
      expect(navigate(cells, '4', 'next-column')?.ticketId).toBe('5');
      expect(navigate(cells, '6', 'prev-column')?.ticketId).toBe('4');
      expect(navigate(cells, '5', 'next-column')).toBeNull();
      expect(navigate(cells, '1', 'prev-column')).toBeNull();
    });

    it('does nothing on an empty board', () => {
      expect(navigate([{ laneKey: '', stageId: 's', ticketIds: [] }], null, 'next-card')).toBeNull();
    });
  });
});
