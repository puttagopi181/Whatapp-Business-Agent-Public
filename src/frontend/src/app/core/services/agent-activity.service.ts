import { Injectable } from '@angular/core';
import { ApiService } from './api.service';

export interface AgentActivity {
  id: string;
  conversationId?: string;
  customerPhoneNumber: string;
  incomingMessage: string;
  intent: string;
  toolsInvoked: string[];
  productsFound: number;
  cartItemCount: number;
  orderId?: string;
  searchMethod: string;
  responseMessageCount: number;
  createdAt: string;
}

@Injectable({ providedIn: 'root' })
export class AgentActivityService {
  constructor(private api: ApiService) {}

  getRecent(limit = 50) {
    return this.api.get<AgentActivity[]>(`/admin/agent-activity?limit=${limit}`);
  }
}
