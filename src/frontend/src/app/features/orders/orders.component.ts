import { Component, OnInit } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatSelectModule } from '@angular/material/select';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatExpansionModule } from '@angular/material/expansion';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { OrderService } from '../../core/services/dashboard.service';
import { Order, UpdateOrderStatusRequest } from '../../core/models/api.models';

interface OrderStatusForm {
  status: string;
  trackingId: string;
  comment: string;
  notifyCustomer: boolean;
}

@Component({
  selector: 'app-orders',
  standalone: true,
  imports: [
    DatePipe,
    RouterLink,
    FormsModule,
    MatTableModule,
    MatButtonModule,
    MatSelectModule,
    MatFormFieldModule,
    MatInputModule,
    MatExpansionModule,
    MatCheckboxModule
  ],
  templateUrl: './orders.component.html',
  styleUrls: ['./orders.component.scss']
})
export class OrdersComponent implements OnInit {
  orders: Order[] = [];
  displayedColumns = ['id', 'recipient', 'deliveryPhone', 'address', 'status', 'total', 'created', 'actions'];
  statuses = ['Pending', 'Confirmed', 'Paid', 'Packed', 'Shipped', 'Delivered', 'Cancelled'];
  statusForms: Record<string, OrderStatusForm> = {};
  updating: Record<string, boolean> = {};
  notifying: Record<string, boolean> = {};
  clearAllEnabled = false;
  clearingAll = false;
  whatsAppConfigured = false;
  whatsAppStatusHint = '';

  constructor(private orderService: OrderService) {}

  ngOnInit() {
    this.load();
    this.orderService.getTestingTools().subscribe({
      next: tools => {
        this.clearAllEnabled = tools.clearAllOrdersEnabled;
        this.whatsAppConfigured = tools.whatsAppConfigured;
        this.whatsAppStatusHint = tools.whatsAppStatusHint;
      },
      error: () => {
        this.clearAllEnabled = false;
      }
    });
  }

  load() {
    this.orderService.getAll().subscribe(orders => {
      this.orders = orders.map(o => ({
        ...o,
        statusUpdates: o.statusUpdates ?? []
      }));
      for (const order of orders) {
        if (!this.statusForms[order.id]) {
          this.statusForms[order.id] = this.buildForm(order);
        } else {
          this.statusForms[order.id].status = order.status;
          this.statusForms[order.id].trackingId = order.trackingId ?? '';
        }
      }
    });
  }

  buildForm(order: Order): OrderStatusForm {
    return {
      status: order.status,
      trackingId: order.trackingId ?? '',
      comment: '',
      notifyCustomer: true
    };
  }

  shortId(id: string) {
    return id.slice(0, 8).toUpperCase();
  }

  formatPhone(phone?: string) {
    if (!phone) return '—';
    const digits = phone.replace(/\D/g, '');
    const ten = digits.length >= 10 ? digits.slice(-10) : digits;
    return ten.length === 10 ? `+91 ${ten.slice(0, 5)} ${ten.slice(5)}` : phone;
  }

  addressPreview(address?: string) {
    if (!address) return '—';
    const firstLine = address.split('\n')[0]?.trim();
    return firstLine || '—';
  }

  samePhone(order: Order) {
    const customer = order.customerPhoneNumber.replace(/\D/g, '').slice(-10);
    const delivery = (order.deliveryContactPhone ?? '').replace(/\D/g, '').slice(-10);
    return customer === delivery;
  }

  applyStatusUpdate(order: Order) {
    const form = this.statusForms[order.id];
    if (!form) return;

    if (form.status === 'Shipped' && !form.trackingId.trim() && !order.trackingId) {
      alert('Tracking ID is required when marking an order as Shipped.');
      return;
    }

    const body: UpdateOrderStatusRequest = {
      status: form.status,
      trackingId: form.trackingId.trim() || undefined,
      comment: form.comment.trim() || undefined,
      notifyCustomer: form.notifyCustomer
    };

    this.updating[order.id] = true;
    this.orderService.updateStatus(order.id, body).subscribe({
      next: result => {
        this.updating[order.id] = false;
        this.statusForms[order.id].comment = '';
        this.load();
        if (body.notifyCustomer && result.notificationMessage) {
          alert(result.notificationSent
            ? result.notificationMessage
            : result.notificationMessage);
        }
      },
      error: err => {
        this.updating[order.id] = false;
        alert(err?.error?.error ?? 'Failed to update order status.');
      }
    });
  }

  resendOrderPlaced(order: Order) {
    if (!confirm(`Send "order placed" WhatsApp notification for #${this.shortId(order.id)}?`)) return;

    this.notifying[order.id] = true;
    this.orderService.notifyOrderPlaced(order.id).subscribe({
      next: result => {
        this.notifying[order.id] = false;
        alert(result.message);
        this.load();
      },
      error: () => {
        this.notifying[order.id] = false;
        alert('Failed to send order placed notification.');
      }
    });
  }

  openInvoice(id: string) {
    this.orderService.openInvoice(id);
  }

  clearAllOrdersForTesting() {
    const confirmed = confirm(
      'Delete ALL orders?\n\nThis restores product stock and is for testing only.'
    );
    if (!confirmed) return;

    this.clearingAll = true;
    this.orderService.clearAllOrdersForTesting().subscribe({
      next: result => {
        this.clearingAll = false;
        this.statusForms = {};
        this.load();
        alert(result.message);
      },
      error: () => {
        this.clearingAll = false;
        alert('Clear-all orders is not available. Set Conversation__EnableTestingDataReset=true on Render and redeploy.');
      }
    });
  }
}
