import { CdkDrag, CdkDropList, CdkDragDrop } from '@angular/cdk/drag-drop';
import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CardMenuRequest, KanbanCardComponent, KanbanCardTicket } from '../kanban-card/kanban-card';
import { IconComponent } from '../icon/icon';
import { StageLimitView, stageLimitView } from './stage-limit';

@Component({
  selector: 'app-kanban-column',
  standalone: true,
  imports: [KanbanCardComponent, CdkDropList, IconComponent],
  templateUrl: './kanban-column.html',
  styleUrl: './kanban-column.scss',
})
export class KanbanColumnComponent {
  @Input({ required: true }) title!: string;
  /** Stable string id for cdkDropList (TicketStatus is numeric, so this is String(status)). */
  @Input({ required: true }) statusId!: string;
  /** Chunk 52e: the drop list's DOM id when it must differ from the stage id -- inside a swimlane the same stage has one column per lane, and
   * ids must be unique. Defaults to statusId. The stage is still statusId (the enter predicate uses it). */
  @Input() listId?: string;
  @Input({ required: true }) tickets: KanbanCardTicket[] = [];
  /** ids of every column's drop list, so a card can be dragged into any of them. */
  @Input() connectedTo: string[] = [];
  /** Passed straight through to every card in this column (BoardComponent.selectionMode) —
   * see kanban-card.ts (Chunk 14 Part B). */
  @Input() selectable = false;
  /** Passed straight through so each card can compute its own `selected` state. */
  @Input() selectedTicketIds = new Set<string>();
  /** True when the user can't move tickets (no MoveTicketStage): cards can't be dragged. */
  @Input() dragDisabled = false;
  /** Compact card density (Chunk 52b), passed straight through to every card. */
  @Input() compact = false;
  /** Chunk 52c: how many tickets the board holds for this stage BEFORE the client-side filters, for the limit check. Absent (the
   * Unmapped column) means "count what is shown". */
  @Input() totalCount?: number;
  /** Chunk 52c: the stage's soft limits; null or absent means none. */
  @Input() minTickets?: number | null;
  @Input() maxTickets?: number | null;
  /** Chunk 52c: passed to every card (shows its "..." menu button). */
  @Input() canBlock = false;
  /** Optional gate on dropping a card here (BoardComponent's workflow check): return false to
   * refuse the card entering this column. Receives the dragged ticket and this column's id. */
  @Input() enterPredicate?: (ticket: KanbanCardTicket, targetStageId: string) => boolean;
  @Output() ticketDropped = new EventEmitter<CdkDragDrop<KanbanCardTicket[]>>();
  @Output() cardOpened = new EventEmitter<KanbanCardTicket>();
  @Output() ticketToggled = new EventEmitter<string>();
  @Output() cardMenuRequested = new EventEmitter<CardMenuRequest>();

  /** The header count and limit state. With no limit it is the shown count, exactly as before; with a limit it is the unfiltered
   * count (a filter must not hide an over-full column). */
  get limit(): StageLimitView {
    const hasLimit = this.minTickets != null || this.maxTickets != null;
    const count = hasLimit ? (this.totalCount ?? this.tickets.length) : this.tickets.length;
    return stageLimitView(this.title, count, this.minTickets, this.maxTickets);
  }

  /** cdkDropListEnterPredicate: delegates to enterPredicate, allowing everything when unset. */
  readonly dropAllowed = (drag: CdkDrag): boolean =>
    !this.enterPredicate || this.enterPredicate(drag.data as KanbanCardTicket, this.statusId);
}
