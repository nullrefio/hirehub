import { CdkDrag } from '@angular/cdk/drag-drop';
import { Component, EventEmitter, Input, OnChanges, Output } from '@angular/core';
import { BoardStageTimeStateConstants } from '../../../api/models/board-stage-time-state-constants';
import { BoardCardSignals } from '../../models/board-signals';
import { Ticket } from '../../models/ticket';
import { userAvatarColor, userInitials } from '../../utils/user-avatar';
import { IconComponent, IconName } from '../icon/icon';
import { CardColour } from './card-colour';
import { CardPillId, pickCardPills, SplitPills, splitCardPills } from './card-pills';
import { SubmittalLine, submittalLine } from './submittal-line';
import {
  STAGE_TIME_DOT_COUNT,
  stageTimeFilledDots,
  stageTimeStateLabel,
  stageTimeText,
  stageTimeTitle,
} from './stage-time';

export interface KanbanCardTicket extends Ticket {
  /** Resolved display fields — see TicketLookupService. */
  candidateName: string;
  roleTitle: string;
  assigneeName?: string;
  /** The board-assigned avatar colour for this ticket's assignee (see assignAvatarColors). */
  assigneeColor?: string;
  /** Chunk 52b: the card's signals (stage time, interview, offer, feedback, unread, flags),
   * joined by ticket id from GET /tickets/board/signals. Undefined when that call failed or has
   * not returned: the card then renders exactly as it did before signals existed. */
  signals?: BoardCardSignals;
  /** Chunk 52d: what the colour bar shows when the board is not colouring by time in stage. Null or undefined = the stage-time bar. */
  colour?: CardColour | null;
  /** Chunk 52d: the company's chosen pills, in order; null or undefined = the default priority. */
  pillLayout?: CardPillId[] | null;
}

/** Where a card's menu was asked for (Chunk 52c): the button's corner or the right-click point, in viewport px. */
export interface CardMenuRequest {
  ticket: KanbanCardTicket;
  x: number;
  y: number;
}

/** A footer icon: always has a tooltip and an accessible label (never colour or glyph alone). */
export interface CardFooterIcon {
  id: 'resume' | 'notes' | 'unread' | 'confidential' | 'legal-hold';
  /** Absent for the unread indicator, which is an accent dot plus the count. */
  icon?: IconName;
  label: string;
  count?: number;
}

@Component({
  selector: 'app-kanban-card',
  standalone: true,
  imports: [CdkDrag, IconComponent],
  templateUrl: './kanban-card.html',
  styleUrl: './kanban-card.scss',
})
export class KanbanCardComponent implements OnChanges {
  @Input({ required: true }) ticket!: KanbanCardTicket;
  /** True while the board is in bulk-select mode (BoardComponent.selectionMode) — shows the
   * checkbox below and disables cdkDrag on this card entirely (Chunk 14 Part B). Drag and
   * per-card selection are not made to coexist: while selecting, every card's drag is simply
   * turned off, which sidesteps having to distinguish a checkbox click from a drag gesture on
   * the same element — simpler than it sounds and covers the actual UX need (nobody drags a
   * card while trying to bulk-select several). */
  @Input() selectable = false;
  /** Whether this specific card is in BoardComponent's selectedTicketIds set. Only meaningful
   * while selectable is true. */
  @Input() selected = false;
  /** Compact density (Chunk 52b): name, colour bar, stage-time dots and avatar only. */
  @Input() compact = false;
  /** Name of the column this card sits in, for the stage-time tooltip ("6 days in Phone screen
   * (target 3)"). */
  @Input() stageName = '';
  /** Chunk 52c: whether the viewer may edit tickets (EditCandidates): shows the "..." button and answers a right-click with the
   * card menu ("Mark as blocked...", "Clear blocked"). The server enforces the permission either way. */
  @Input() canBlock = false;
  @Output() opened = new EventEmitter<KanbanCardTicket>();
  /** Chunk 52c: the card menu was asked for (button, or right-click). The board renders the menu itself. */
  @Output() menuRequested = new EventEmitter<CardMenuRequest>();
  /** Emits this card's ticket id when its checkbox is toggled — never emits `opened` at the
   * same time (the checkbox stops its own click from bubbling to the card's own (click), see
   * kanban-card.html). */
  @Output() toggled = new EventEmitter<string>();

  /** Same colour the board's assignee filter shows for this user. */
  get avatarColor(): string {
    return this.ticket.assigneeColor ?? userAvatarColor(this.ticket.assignedToUserId ?? '');
  }

  get initials(): string {
    return userInitials(this.ticket.assigneeName ?? '');
  }

  /** Why the card is blocked, or null. Read off the ticket itself so it is right the moment a block is saved, before the signals refresh. */
  get blockedReason(): string | null {
    return this.ticket?.blockedReason || null;
  }

  /** A card whose blocked pill is not on show (compact, or no signals yet) still says it in a flag icon with a label. */
  get showBlockedIcon(): boolean {
    return !!this.blockedReason && (this.compact || !this.ticket.signals);
  }

  openMenu(event: MouseEvent | KeyboardEvent, fromButton: HTMLElement | null = null): void {
    if (!this.canBlock || this.selectable) return;
    event.preventDefault();
    event.stopPropagation();
    if (event instanceof MouseEvent && !fromButton) {
      this.menuRequested.emit({ ticket: this.ticket, x: event.clientX, y: event.clientY });
      return;
    }
    const rect = (fromButton ?? (event.currentTarget as HTMLElement)).getBoundingClientRect();
    this.menuRequested.emit({ ticket: this.ticket, x: rect.left, y: rect.bottom + 2 });
  }

  /** The bar is a real element (with a tooltip and an accessible label) whenever it does not mean time in stage. */
  get colourBar(): CardColour | null {
    const colour = this.ticket?.colour;
    return colour && colour.css ? colour : null;
  }

  /** None mode: no bar at all. */
  get noBar(): boolean {
    const colour = this.ticket?.colour;
    return !!colour && !colour.css;
  }

  readonly dotIndexes = Array.from({ length: STAGE_TIME_DOT_COUNT }, (_, i) => i);

  /** Derived once per input change, not per change-detection pass. */
  stageState: BoardStageTimeStateConstants | null = null;
  filledDots = 0;
  hasTarget = false;
  daysText = '';
  stageTitle = '';
  stageAria = '';
  pills: SplitPills = { visible: [], overflow: [], overflowLabel: '', overflowTitle: '' };
  footerIcons: CardFooterIcon[] = [];
  /** Chunk 58a: "Sent to J. Ortiz · 3d", or null when the application was never sent to a client (or the card is compact). */
  submittal: SubmittalLine | null = null;

  ngOnChanges(): void {
    const signals = this.ticket?.signals;
    if (!signals) {
      this.stageState = null;
      this.filledDots = 0;
      this.hasTarget = false;
      this.daysText = '';
      this.stageTitle = '';
      this.stageAria = '';
      this.pills = splitCardPills([]);
      this.footerIcons = [];
      this.submittal = null;
      return;
    }
    this.stageState = signals.stageTimeState;
    this.hasTarget = !!signals.targetDays && signals.targetDays > 0;
    this.filledDots = stageTimeFilledDots(signals.daysInStage, signals.targetDays);
    this.daysText = stageTimeText(signals.daysInStage);
    this.stageTitle = stageTimeTitle(signals.daysInStage, signals.targetDays, this.stageName);
    this.stageAria = `${this.stageTitle}. ${stageTimeStateLabel(signals.stageTimeState)}.`;
    this.pills = splitCardPills(pickCardPills(signals, this.compact ? 'compact' : 'detailed', new Date(), this.ticket.pillLayout));
    this.footerIcons = this.compact ? [] : buildFooterIcons(signals);
    this.submittal = this.compact ? null : submittalLine(signals.latestSubmittal);
  }
}

function buildFooterIcons(signals: BoardCardSignals): CardFooterIcon[] {
  const icons: CardFooterIcon[] = [];
  if (signals.hasResume) icons.push({ id: 'resume', icon: 'paperclip', label: 'Resume attached' });
  if (signals.noteCount > 0) {
    const n = signals.noteCount;
    icons.push({ id: 'notes', icon: 'message-square', label: `${n} ${n === 1 ? 'note' : 'notes'}`, count: n });
  }
  if (signals.unreadMessageCount > 0) {
    const n = signals.unreadMessageCount;
    icons.push({
      id: 'unread',
      label: `${n} unread ${n === 1 ? 'message' : 'messages'}`,
      count: n,
    });
  }
  if (signals.jobIsConfidential) icons.push({ id: 'confidential', icon: 'lock', label: 'Confidential job' });
  if (signals.hasLegalHold) icons.push({ id: 'legal-hold', icon: 'shield', label: 'Legal hold' });
  return icons;
}
