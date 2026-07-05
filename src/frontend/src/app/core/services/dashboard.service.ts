import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { ApiService } from './api.service';
import { environment } from '../../../environments/environment';
import { DashboardStats, ClearAllTestingOrdersResult, NotifyOrderPlacedResult, Order, OrderStatusUpdateResponse, OrderTestingTools, UpdateOrderStatusRequest } from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class DashboardService {
  constructor(private api: ApiService) {}

  getStats() {
    return this.api.get<DashboardStats>('/admin/dashboard/stats');
  }
}

@Injectable({ providedIn: 'root' })
export class OrderService {
  constructor(private api: ApiService, private http: HttpClient) {}

  getAll() {
    return this.api.get<Order[]>('/admin/orders');
  }

  getTestingTools() {
    return this.api.get<OrderTestingTools>('/admin/orders/testing-tools');
  }

  clearAllOrdersForTesting() {
    return this.api.post<ClearAllTestingOrdersResult>('/admin/orders/testing/clear-all', {});
  }

  updateStatus(id: string, body: UpdateOrderStatusRequest) {
    return this.api.patch<OrderStatusUpdateResponse>(`/admin/orders/${id}/status`, body);
  }

  notifyOrderPlaced(id: string) {
    return this.api.post<NotifyOrderPlacedResult>(`/admin/orders/${id}/notify-placed`, {});
  }

  openInvoice(id: string) {
    const token = localStorage.getItem('admin_token');
    let headers = new HttpHeaders();
    if (token) {
      headers = headers.set('Authorization', `Bearer ${token}`);
    }
    this.http.get(`${environment.apiUrl}/admin/orders/${id}/invoice`, {
      headers,
      responseType: 'text'
    }).subscribe(html => {
      const blob = new Blob([html], { type: 'text/html' });
      window.open(URL.createObjectURL(blob), '_blank');
    });
  }
}
