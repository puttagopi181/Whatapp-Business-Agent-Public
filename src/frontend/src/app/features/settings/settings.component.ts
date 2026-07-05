import { Component, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { SettingsService } from '../../core/services/settings.service';
import { ShopSettings } from '../../core/models/api.models';

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [FormsModule, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  templateUrl: './settings.component.html',
  styleUrls: ['./settings.component.scss']
})
export class SettingsComponent implements OnInit {
  settings: ShopSettings | null = null;
  pincodeText = '';
  saving = false;
  message = '';

  constructor(private settingsService: SettingsService) {}

  ngOnInit() {
    this.settingsService.get().subscribe(s => {
      this.settings = s;
      this.pincodeText = s.servedPincodes.join(', ');
    });
  }

  save() {
    if (!this.settings) return;
    this.saving = true;
    this.message = '';
    const pincodes = this.pincodeText.split(/[,\s]+/).map(p => p.trim()).filter(Boolean);
    this.settingsService.update({
      ...this.settings,
      servedPincodes: pincodes
    }).subscribe({
      next: s => {
        this.settings = s;
        this.pincodeText = s.servedPincodes.join(', ');
        this.message = 'Settings saved.';
        this.saving = false;
      },
      error: () => {
        this.message = 'Save failed.';
        this.saving = false;
      }
    });
  }
}
