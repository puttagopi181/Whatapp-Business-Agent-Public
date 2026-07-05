import { Component, OnInit } from '@angular/core';
import { MatTableModule } from '@angular/material/table';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ProductService } from '../../core/services/product.service';
import { Category, CategoryService } from '../../core/services/category.service';
import { Product, ProductFormModel } from '../../core/models/api.models';
import { getProductImageUrl } from '../../core/utils/product-image.util';
import { ProductFormDialogComponent } from './product-form-dialog.component';

@Component({
  selector: 'app-products',
  standalone: true,
  imports: [
    MatTableModule, MatButtonModule, MatIconModule, MatDialogModule,
    MatFormFieldModule, MatSelectModule, MatProgressSpinnerModule
  ],
  templateUrl: './products.component.html',
  styleUrls: ['./products.component.scss']
})
export class ProductsComponent implements OnInit {
  products: Product[] = [];
  categories: Category[] = [];
  selectedCategoryId = '';
  loading = true;
  indexing = false;
  error = '';
  displayedColumns = ['image', 'name', 'sku', 'category', 'price', 'ai', 'actions'];
  brokenImageUrls = new Set<string>();

  constructor(
    private productService: ProductService,
    private categoryService: CategoryService,
    private dialog: MatDialog
  ) {}

  get needsIndexing(): boolean {
    return this.products.some(p => !p.hasEmbedding);
  }

  ngOnInit() {
    this.categoryService.getAll().subscribe({
      next: c => this.categories = c,
      error: () => { /* categories optional for filter */ }
    });
    this.load();
  }

  load() {
    this.loading = true;
    this.error = '';
    this.brokenImageUrls.clear();
    this.productService.getAll(this.selectedCategoryId || undefined).subscribe({
      next: p => {
        this.products = p;
        this.loading = false;
      },
      error: err => {
        this.loading = false;
        this.error = err.status === 401
          ? 'Session expired. Please log in again.'
          : 'Could not load products. Check your connection to the API.';
      }
    });
  }

  onCategoryFilterChange() {
    this.load();
  }

  indexEmbeddings() {
    this.indexing = true;
    this.productService.indexEmbeddings().subscribe({
      next: res => {
        this.indexing = false;
        alert(res.message);
        this.load();
      },
      error: () => {
        this.indexing = false;
        alert('Indexing failed. Check AI:ApiKey and try again.');
      }
    });
  }

  openDialog(product?: Product) {
    const ref = this.dialog.open(ProductFormDialogComponent, {
      width: '860px',
      maxWidth: '95vw',
      maxHeight: '95vh',
      autoFocus: false,
      data: { product }
    });

    ref.afterClosed().subscribe((model: ProductFormModel | undefined) => {
      if (!model) return;
      const req = product
        ? this.productService.update(product.id, model)
        : this.productService.create(model);
      req.subscribe({
        next: (saved) => {
          this.load();
          if (saved.embeddingWarning) {
            alert(saved.embeddingWarning);
          } else if (model.regenerateEmbedding && !saved.hasEmbedding) {
            alert('Product saved but embedding was not stored. Click "Index for AI search" on the Products page.');
          }
        },
        error: err => alert(err.error?.error ?? 'Save failed.')
      });
    });
  }

  delete(product: Product) {
    if (!confirm(`Delete "${product.name}"?`)) return;
    this.productService.delete(product.id).subscribe({
      next: () => this.load(),
      error: () => alert('Delete failed.')
    });
  }

  productImage(product: Product): string {
    return getProductImageUrl(product);
  }

  isBrokenImage(url: string): boolean {
    return this.brokenImageUrls.has(url);
  }

  onImageError(url: string) {
    this.brokenImageUrls.add(url);
  }
}
