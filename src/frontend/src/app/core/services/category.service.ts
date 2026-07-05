import { Injectable } from '@angular/core';
import { ApiService } from './api.service';

export interface Category {
  id: string;
  name: string;
  description?: string;
  sortOrder: number;
  isActive: boolean;
  productCount: number;
}

@Injectable({ providedIn: 'root' })
export class CategoryService {
  constructor(private api: ApiService) {}

  getAll() {
    return this.api.get<Category[]>('/admin/categories');
  }

  create(dto: Partial<Category>) {
    return this.api.post<Category>('/admin/categories', dto);
  }

  update(id: string, dto: Partial<Category>) {
    return this.api.put<Category>(`/admin/categories/${id}`, dto);
  }

  delete(id: string) {
    return this.api.delete<void>(`/admin/categories/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class ConversationService {
  constructor(private api: ApiService) {}

  getAll() {
    return this.api.get<ConversationSummary[]>('/admin/conversations');
  }

  getTestingTools() {
    return this.api.get<ConversationTestingTools>('/admin/conversations/testing-tools');
  }

  clearAllMessagesForTesting() {
    return this.api.post<ClearAllTestingMessagesResult>(
      '/admin/conversations/testing/clear-all-messages',
      {}
    );
  }

  getById(id: string) {
    return this.api.get<ConversationDetail>(`/admin/conversations/${id}`);
  }

  resetSession(id: string) {
    return this.api.post<{ message: string }>(`/admin/conversations/${id}/reset-session`, {});
  }
}

export interface ConversationSummary {
  id: string;
  customerPhoneNumber: string;
  lastMessageAt: string;
  messageCount: number;
}

export interface ConversationDetail {
  id: string;
  customerPhoneNumber: string;
  lastMessageAt: string;
  messages: ConversationMessage[];
  orders: { id: string; status: string; totalAmount: number; createdAt: string }[];
}

export interface ConversationMessage {
  id: string;
  senderPhoneNumber: string;
  content: string;
  isFromCustomer: boolean;
  messageType: string;
  createdAt: string;
}

export interface ConversationTestingTools {
  clearAllMessagesEnabled: boolean;
}

export interface ClearAllTestingMessagesResult {
  messagesDeleted: number;
  conversationsReset: number;
  queuedMessagesDeleted: number;
  processedWebhookEntriesDeleted: number;
  message: string;
}
