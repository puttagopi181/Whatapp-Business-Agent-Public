import { Component, OnInit } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import {
  ConversationDetail,
  ConversationService,
  ConversationSummary
} from '../../core/services/category.service';

@Component({
  selector: 'app-conversations',
  standalone: true,
  imports: [DatePipe, MatTableModule, MatButtonModule],
  templateUrl: './conversations.component.html',
  styleUrls: ['./conversations.component.scss']
})
export class ConversationsComponent implements OnInit {
  conversations: ConversationSummary[] = [];
  selected: ConversationDetail | null = null;
  displayedColumns = ['phone', 'messages', 'last', 'actions'];
  resetting = false;
  clearingAll = false;
  clearAllEnabled = false;

  constructor(private conversationService: ConversationService) {}

  ngOnInit() {
    this.conversationService.getAll().subscribe(c => this.conversations = c);
    this.conversationService.getTestingTools().subscribe({
      next: tools => this.clearAllEnabled = tools.clearAllMessagesEnabled,
      error: () => this.clearAllEnabled = false
    });
  }

  view(conv: ConversationSummary) {
    this.conversationService.getById(conv.id).subscribe(d => this.selected = d);
  }

  shortOrderId(id: string) {
    return id.slice(0, 8).toUpperCase();
  }

  resetSession() {
    if (!this.selected) return;
    if (!confirm('Clear cart and delivery state for this customer?')) return;
    this.resetting = true;
    this.conversationService.resetSession(this.selected.id).subscribe({
      next: () => {
        this.resetting = false;
        alert('Session reset — cart and checkout state cleared.');
      },
      error: () => {
        this.resetting = false;
        alert('Failed to reset session.');
      }
    });
  }

  clearAllMessagesForTesting() {
    const confirmed = confirm(
      'Delete ALL conversation messages for every customer?\n\n' +
      'This is for testing only. Orders are kept, but chat history, carts, and AI session state are wiped for everyone.'
    );
    if (!confirmed) return;

    this.clearingAll = true;
    this.conversationService.clearAllMessagesForTesting().subscribe({
      next: result => {
        this.clearingAll = false;
        this.selected = null;
        this.conversationService.getAll().subscribe(c => this.conversations = c);
        alert(result.message);
      },
      error: () => {
        this.clearingAll = false;
        alert('Clear-all is not available. Set Conversation__EnableTestingDataReset=true on Render and redeploy.');
      }
    });
  }
}
