import { Product } from '../models/api.models';

export function getProductImageUrl(product: Pick<Product, 'imageUrl' | 'imageUrls'>): string {
  const primary = product.imageUrl?.trim();
  if (primary) {
    return primary;
  }

  return product.imageUrls?.find(u => !!u?.trim())?.trim() ?? '';
}
