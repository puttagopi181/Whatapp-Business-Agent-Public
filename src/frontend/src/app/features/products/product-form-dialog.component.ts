import { Component, Inject, OnInit } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatIconModule } from '@angular/material/icon';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { COMMA, ENTER } from '@angular/cdk/keycodes';
import { MatChipInputEvent } from '@angular/material/chips';
import { MatSelectModule } from '@angular/material/select';
import { Product, ProductFormModel } from '../../core/models/api.models';
import { ProductService } from '../../core/services/product.service';
import { Category, CategoryService } from '../../core/services/category.service';
import {
  validateWhatsAppImageFile,
  validateWhatsAppVideoFile,
  WHATSAPP_IMAGE_ACCEPT,
  WHATSAPP_VIDEO_ACCEPT
} from '../../core/utils/whatsapp-media-upload.util';

export interface ProductDialogData {
  product?: Product;
}

@Component({
  selector: 'app-product-form-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule,
    MatButtonModule, MatChipsModule, MatIconModule, MatSlideToggleModule, MatProgressSpinnerModule
  ],
  templateUrl: './product-form-dialog.component.html',
  styleUrls: ['./product-form-dialog.component.scss']
})
export class ProductFormDialogComponent implements OnInit {
  readonly separatorKeys = [ENTER, COMMA];
  tags: string[] = [];
  imageUrls: string[] = [];
  videoUrls: string[] = [];
  generatingSummary = false;
  uploading = false;
  uploadingVideo = false;
  categories: Category[] = [];

  readonly whatsappImageAccept = WHATSAPP_IMAGE_ACCEPT;
  readonly whatsappVideoAccept = WHATSAPP_VIDEO_ACCEPT;

  form = this.fb.group({
    name: ['', Validators.required],
    description: ['', Validators.required],
    categoryId: [''],
    category: ['', Validators.required],
    brand: [''],
    version: [''],
    sku: [''],
    material: [''],
    color: [''],
    listPrice: [0, [Validators.required, Validators.min(0)]],
    price: [0, [Validators.required, Validators.min(1)]],
    discountPercent: [null as number | null],
    stockQuantity: [0, [Validators.required, Validators.min(0)]],
    lengthCm: [null as number | null],
    widthCm: [null as number | null],
    heightCm: [null as number | null],
    weightGrams: [null as number | null],
    aiSummary: [''],
    isActive: [true],
    regenerateEmbedding: [true]
  });

  constructor(
    private fb: FormBuilder,
    private productService: ProductService,
    private categoryService: CategoryService,
    private dialogRef: MatDialogRef<ProductFormDialogComponent>,
    @Inject(MAT_DIALOG_DATA) public data: ProductDialogData
  ) {}

  get isEdit() { return !!this.data.product; }

  ngOnInit() {
    this.categoryService.getAll().subscribe(c => this.categories = c);
    const p = this.data.product;
    if (!p) return;
    this.form.patchValue({
      name: p.name,
      description: p.description,
      category: p.category,
      categoryId: p.categoryId ?? '',
      brand: p.brand,
      version: p.version,
      sku: p.sku,
      material: p.material,
      color: p.color,
      listPrice: p.listPrice || p.price,
      price: p.price,
      discountPercent: p.discountPercent ?? null,
      stockQuantity: p.stockQuantity,
      lengthCm: p.dimensions?.lengthCm ?? null,
      widthCm: p.dimensions?.widthCm ?? null,
      heightCm: p.dimensions?.heightCm ?? null,
      weightGrams: p.dimensions?.weightGrams ?? null,
      aiSummary: p.aiSummary ?? '',
      isActive: p.isActive,
      regenerateEmbedding: true
    });
    this.tags = [...p.tags];
    this.imageUrls = p.imageUrls.length ? [...p.imageUrls] : (p.imageUrl ? [p.imageUrl] : []);
    this.videoUrls = [...(p.videoUrls ?? [])];
  }

  addTag(event: MatChipInputEvent) {
    const value = (event.value || '').trim();
    if (value && !this.tags.includes(value)) {
      this.tags.push(value);
    }
    event.chipInput?.clear();
  }

  removeTag(tag: string) {
    this.tags = this.tags.filter(t => t !== tag);
  }

  onFileSelected(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;

    const validationError = validateWhatsAppImageFile(file);
    if (validationError) {
      alert(validationError);
      input.value = '';
      return;
    }

    this.uploading = true;
    this.productService.uploadImage(file).subscribe({
      next: res => {
        this.imageUrls.push(res.url);
        this.uploading = false;
        input.value = '';
      },
      error: err => {
        this.uploading = false;
        input.value = '';
        alert(err?.error?.error ?? 'Image upload failed. Use JPG or PNG under 5 MB.');
      }
    });
  }

  removeImage(url: string) {
    this.imageUrls = this.imageUrls.filter(u => u !== url);
  }

  onVideoSelected(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;

    const validationError = validateWhatsAppVideoFile(file);
    if (validationError) {
      alert(validationError);
      input.value = '';
      return;
    }

    this.uploadingVideo = true;
    this.productService.uploadVideo(file).subscribe({
      next: res => {
        this.videoUrls.push(res.url);
        this.uploadingVideo = false;
        input.value = '';
      },
      error: err => {
        this.uploadingVideo = false;
        input.value = '';
        alert(err?.error?.error ?? 'Video upload failed. Use MP4 under 16 MB.');
      }
    });
  }

  removeVideo(url: string) {
    this.videoUrls = this.videoUrls.filter(u => u !== url);
  }

  generateSummary() {
    this.generatingSummary = true;
    const v = this.form.getRawValue();
    this.productService.generateSummary({
      name: v.name!,
      description: v.description!,
      category: v.category!,
      brand: v.brand!,
      version: v.version!,
      material: v.material!,
      color: v.color!,
      tags: this.tags,
      dimensions: {
        lengthCm: v.lengthCm ?? undefined,
        widthCm: v.widthCm ?? undefined,
        heightCm: v.heightCm ?? undefined,
        weightGrams: v.weightGrams ?? undefined
      }
    }).subscribe({
      next: res => {
        this.form.patchValue({ aiSummary: res.summary });
        this.generatingSummary = false;
      },
      error: () => {
        this.generatingSummary = false;
        alert('AI summary failed. Set AI:ApiKey (GitHub PAT) in backend config.');
      }
    });
  }

  save() {
    if (this.form.invalid) return;
    const v = this.form.getRawValue();
    const model: ProductFormModel = {
      name: v.name!,
      description: v.description!,
      category: v.category!,
      categoryId: v.categoryId || undefined,
      brand: v.brand ?? '',
      version: v.version ?? '',
      sku: v.sku ?? '',
      material: v.material ?? '',
      color: v.color ?? '',
      tags: this.tags,
      listPrice: v.listPrice ?? v.price!,
      price: v.price!,
      discountPercent: v.discountPercent ?? undefined,
      stockQuantity: v.stockQuantity!,
      imageUrl: this.imageUrls[0] ?? '',
      imageUrls: this.imageUrls,
      videoUrls: this.videoUrls,
      dimensions: {
        lengthCm: v.lengthCm ?? undefined,
        widthCm: v.widthCm ?? undefined,
        heightCm: v.heightCm ?? undefined,
        weightGrams: v.weightGrams ?? undefined
      },
      aiSummary: v.aiSummary ?? '',
      isActive: v.isActive ?? true,
      regenerateEmbedding: v.regenerateEmbedding ?? true
    };
    this.dialogRef.close(model);
  }

  onCategoryChange(categoryId: string) {
    const cat = this.categories.find(c => c.id === categoryId);
    if (cat) {
      this.form.patchValue({ category: cat.name });
    }
  }
}
