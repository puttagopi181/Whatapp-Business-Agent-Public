export interface ProductDimensions {
  lengthCm?: number;
  widthCm?: number;
  heightCm?: number;
  weightGrams?: number;
}

export interface Product {
  id: string;
  name: string;
  description: string;
  category: string;
  brand: string;
  version: string;
  sku: string;
  material: string;
  color: string;
  tags: string[];
  listPrice: number;
  price: number;
  discountPercent?: number;
  stockQuantity: number;
  categoryId?: string;
  imageUrl: string;
  imageUrls: string[];
  videoUrls: string[];
  dimensions?: ProductDimensions;
  aiSummary?: string;
  hasEmbedding: boolean;
  embeddingWarning?: string;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface ProductFormModel {
  name: string;
  description: string;
  category: string;
  brand: string;
  version: string;
  sku: string;
  material: string;
  color: string;
  tags: string[];
  listPrice: number;
  price: number;
  discountPercent?: number;
  stockQuantity: number;
  categoryId?: string;
  imageUrl: string;
  imageUrls: string[];
  videoUrls: string[];
  dimensions: ProductDimensions;
  aiSummary: string;
  isActive: boolean;
  regenerateEmbedding: boolean;
}

export interface OrderItem {
  productId: string;
  productName: string;
  quantity: number;
  unitPrice: number;
  totalPrice: number;
  personalizationNotes?: string;
}

export interface OrderStatusUpdate {
  id: string;
  previousStatus: string;
  newStatus: string;
  comment?: string;
  trackingId?: string;
  notificationSent: boolean;
  notifiedPhoneNumbers?: string;
  createdAt: string;
}

export interface Order {
  id: string;
  customerPhoneNumber: string;
  recipientName?: string;
  deliveryContactPhone?: string;
  status: string;
  totalAmount: number;
  items: OrderItem[];
  paymentId?: string;
  shippingAddress?: string;
  shippingPincode?: string;
  trackingId?: string;
  conversationId?: string;
  expectedDeliveryDate?: string;
  deliverySlot?: string;
  createdAt: string;
  paidAt?: string;
  shippedAt?: string;
  deliveredAt?: string;
  statusUpdates: OrderStatusUpdate[];
}

export interface UpdateOrderStatusRequest {
  status: string;
  trackingId?: string;
  comment?: string;
  notifyCustomer: boolean;
}

export interface NotifyOrderPlacedResult {
  notificationAttempted: boolean;
  notificationSent: boolean;
  whatsAppConfigured: boolean;
  notifiedPhoneNumbers?: string;
  message: string;
}

export interface OrderStatusUpdateResponse {
  order: Order;
  notificationAttempted: boolean;
  notificationSent: boolean;
  whatsAppConfigured: boolean;
  notificationMessage?: string;
}

export interface OrderTestingTools {
  clearAllOrdersEnabled: boolean;
  whatsAppConfigured: boolean;
  whatsAppStatusHint: string;
}

export interface ClearAllTestingOrdersResult {
  ordersDeleted: number;
  stockUnitsRestored: number;
  message: string;
}

export interface ShopSettings {
  serviceAreaLabel: string;
  servedPincodes: string[];
  lowStockThreshold: number;
  orderCancelWindowMinutes: number;
  shopAddress?: string;
  shopPhone?: string;
  templateOrderPacked?: string;
  templateOrderShipped?: string;
  templateOrderDelivered?: string;
}

export interface LowStockProduct {
  id: string;
  name: string;
  sku: string;
  stockQuantity: number;
}

export interface DashboardStats {
  activeProducts: number;
  totalOrders: number;
  pendingOrders: number;
  conversations: number;
  productsWithEmbeddings: number;
  lowStockThreshold: number;
  lowStockProducts: LowStockProduct[];
}

export interface OrderSummary {
  id: string;
  status: string;
  totalAmount: number;
  createdAt: string;
}

export interface ConversationDetail {
  id: string;
  customerPhoneNumber: string;
  lastMessageAt: string;
  messages: ConversationMessage[];
  orders: OrderSummary[];
}

export interface ConversationMessage {
  id: string;
  senderPhoneNumber: string;
  content: string;
  isFromCustomer: boolean;
  messageType: string;
  createdAt: string;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  email: string;
}
