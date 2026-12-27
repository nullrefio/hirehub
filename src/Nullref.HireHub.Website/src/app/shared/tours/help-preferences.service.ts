import { Injectable, computed, inject, signal } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { SessionCache } from '../../core/auth/session-cache';

interface HelpState {
  hintsOff: boolean;
  seenTours: string[];
  /** The board's "Getting started" card (Chunk 48) has been dismissed. */
  setupCardDismissed: boolean;
}

const KEY_PREFIX = 'hh.help.v1.';
const DEFAULT_STATE: HelpState = { hintsOff: false, seenTours: [], setupCardDismissed: false };

/**
 * Per-user help settings: whether the inline "?" hints show, and which page tours the user has
 * already seen. Stored in localStorage under `hh.help.v1.<userId>` ('anon' when signed out).
 * Every storage access is guarded; when storage is unavailable the state lives in memory for the
 * rest of the session. The key follows the signed-in user, and a SessionCache reset forces a
 * re-read, so logout/login shows the next user's own settings.
 */
@Injectable({ providedIn: 'root' })
export class HelpPreferencesService {
  private readonly auth = inject(AuthService);
  private readonly memory = new Map<string, string>();
  private readonly revision = signal(0);

  private readonly storageKey = computed(() => KEY_PREFIX + (this.auth.currentUser()?.userId || 'anon'));
  private readonly state = computed<HelpState>(() => {
    this.revision();
    return this.read(this.storageKey());
  });

  readonly hintsEnabled = computed(() => !this.state().hintsOff);
  readonly setupCardDismissed = computed(() => this.state().setupCardDismissed);

  constructor() {
    inject(SessionCache).register(() => this.revision.update((v) => v + 1));
  }

  setHintsEnabled(enabled: boolean): void {
    this.write({ ...this.state(), hintsOff: !enabled });
  }

  hasSeenTour(id: string): boolean {
    return this.state().seenTours.includes(id);
  }

  markTourSeen(id: string): void {
    const state = this.state();
    if (!state.seenTours.includes(id)) {
      this.write({ ...state, seenTours: [...state.seenTours, id] });
    }
  }

  /** Hide the board's "Getting started" card for this user. */
  dismissSetupCard(): void {
    this.write({ ...this.state(), setupCardDismissed: true });
  }

  /** Forget every seen tour and turn hints back on. A dismissed "Getting started" card stays dismissed: it is not a tip. */
  resetTips(): void {
    this.write({ ...DEFAULT_STATE, setupCardDismissed: this.state().setupCardDismissed });
  }

  private read(key: string): HelpState {
    let raw: string | null = null;
    try {
      raw = localStorage.getItem(key);
    } catch {
      // Storage blocked; fall back to the in-memory copy below.
    }
    raw ??= this.memory.get(key) ?? null;
    if (!raw) {
      return { ...DEFAULT_STATE };
    }
    try {
      const parsed = JSON.parse(raw) as Partial<HelpState>;
      return {
        hintsOff: parsed.hintsOff === true,
        seenTours: Array.isArray(parsed.seenTours) ? parsed.seenTours.filter((t) => typeof t === 'string') : [],
        setupCardDismissed: parsed.setupCardDismissed === true,
      };
    } catch {
      return { ...DEFAULT_STATE };
    }
  }

  private write(state: HelpState): void {
    const key = this.storageKey();
    const raw = JSON.stringify(state);
    this.memory.set(key, raw);
    try {
      localStorage.setItem(key, raw);
    } catch {
      // Storage blocked or full; the in-memory copy still works for this session.
    }
    this.revision.update((v) => v + 1);
  }
}
