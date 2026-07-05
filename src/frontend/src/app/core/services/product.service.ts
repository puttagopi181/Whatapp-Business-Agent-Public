import { Injectable } from '@angular/core';
import { ApiService } from './api.service';
import { Product, ProductFormModel } from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class ProductService {
  constructor(private api: ApiService) {}

  getAll(categoryId?: string) {
    const q = categoryId ? `?categoryId=${categoryId}` : '';
    return this.api.get<Product[]>(`/admin/products${q}`);
  }

  create(model: ProductFormModel) {
    return this.api.post<Product>('/admin/products', model);
  }

  update(id: string, model: ProductFormModel) {
    return this.api.put<Product>(`/admin/products/${id}`, model);
  }

  delete(id: string) {
    return this.api.delete<void>(`/admin/products/${id}`);
  }

  indexEmbeddings() {
    return this.api.post<{ indexed: number; failed: number; message: string }>(
      '/admin/products/index-embeddings', {}
    );
  }

  generateSummary(model: Partial<ProductFormModel>) {
    return this.api.post<{ summary: string }>('/admin/products/generate-summary', model);
  }

  uploadImage(file: File) {
    const form = new FormData();
    form.append('file', file);
    return this.api.postForm<{ url: string; publicId: string }>('/admin/products/upload-image', form);
  }

  uploadVideo(file: File) {
    const form = new FormData();
    form.append('file', file);
    return this.api.postForm<{ url: string; publicId: string }>('/admin/products/upload-video', form);
  }
}
