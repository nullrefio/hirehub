import { BoardCardColorModeConstants } from '../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../api/models/board-card-pill-constants';

/** Matches BoardColorRuleModel (Chunk 52d): cards matching the saved view get the palette colour; rules are tried in ordinal order. */
export interface BoardColourRule {
  id: string;
  savedViewId: string;
  /** The saved view's current name, so the legend and the admin list can say what the colour means. */
  savedViewName: string;
  /** A palette key (see shared/utils/board-palette.ts). */
  colorKey: string;
  ordinal: number;
}

/** Matches BoardColorSettingsModel (GET /board/color-settings): what any board viewer needs to colour and lay out cards. */
export interface BoardColourSettings {
  colorMode: BoardCardColorModeConstants;
  /** The company's chosen pills in order (at most 3), or null/absent for the default priority. */
  pills?: BoardCardPillConstants[] | null;
  rules: BoardColourRule[];
}

/** Body of POST/PUT /board/color-rules (SaveBoardColorRuleModel). */
export interface SaveBoardColourRulePayload {
  savedViewId: string;
  colorKey: string;
}
