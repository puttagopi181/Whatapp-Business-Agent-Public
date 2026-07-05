import { Injectable } from '@angular/core';
import { ApiService } from './api.service';
import { ShopSettings } from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class SettingsService {
  constructor(private api: ApiService) {}

  get() {
    return this.api.get<ShopSettings>('/admin/settings');
  }

  update(dto: ShopSettings) {
    return this.api.put<ShopSettings>('/admin/settings', dto);
  }
}
