import { ChatEventKindConstants } from '../../api/models/chat-event-kind-constants';
import { ChatProviderConstants } from '../../api/models/chat-provider-constants';

/** Matches ChatChannelModel (Chunk 50b). The webhook URL is a secret: the API only ever returns
 * a short hint (its last characters), never the URL itself. */
export interface ChatChannel {
  id: string;
  name: string;
  provider: ChatProviderConstants;
  webhookUrlHint: string;
  events: ChatEventKindConstants[];
  includeCandidateNames: boolean;
  isActive: boolean;
  lastDeliveredAt?: string | null;
  lastError?: string | null;
}

/** Body for POST /chat-channels and PUT /chat-channels/{id}. On update a blank webhookUrl keeps
 * the saved one. */
export interface SaveChatChannelPayload {
  name: string;
  provider: ChatProviderConstants;
  webhookUrl?: string | null;
  events: ChatEventKindConstants[];
  includeCandidateNames: boolean;
  isActive: boolean;
}

export interface ChatChannelTestResult {
  succeeded: boolean;
  error?: string | null;
  channel: ChatChannel;
}
