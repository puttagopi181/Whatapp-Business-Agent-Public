import { Component, OnInit } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatTableModule } from '@angular/material/table';
import { AgentActivity, AgentActivityService } from '../../core/services/agent-activity.service';

@Component({
  selector: 'app-agent-activity',
  standalone: true,
  imports: [DatePipe, MatTableModule],
  templateUrl: './agent-activity.component.html',
  styleUrls: ['./agent-activity.component.scss']
})
export class AgentActivityComponent implements OnInit {
  activities: AgentActivity[] = [];
  displayedColumns = ['time', 'phone', 'message', 'intent', 'tools', 'products', 'cart'];

  constructor(private agentActivity: AgentActivityService) {}

  ngOnInit() {
    this.agentActivity.getRecent(100).subscribe(a => this.activities = a);
  }

  truncate(text: string, max = 48) {
    return text.length <= max ? text : text.slice(0, max) + '…';
  }
}
