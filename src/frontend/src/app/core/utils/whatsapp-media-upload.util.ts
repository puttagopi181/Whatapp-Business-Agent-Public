/** Meta WhatsApp Cloud API supported product media (image/video messages). */

export const WHATSAPP_IMAGE_ACCEPT =
  'image/jpeg,image/png,.jpg,.jpeg,.png';

export const WHATSAPP_VIDEO_ACCEPT =
  'video/mp4,.mp4';

const IMAGE_MIME_TYPES = new Set(['image/jpeg', 'image/png']);
const IMAGE_EXTENSIONS = new Set(['jpg', 'jpeg', 'png']);
const VIDEO_MIME_TYPES = new Set(['video/mp4']);
const VIDEO_EXTENSIONS = new Set(['mp4']);

export const WHATSAPP_MAX_IMAGE_BYTES = 5 * 1024 * 1024;
export const WHATSAPP_MAX_VIDEO_BYTES = 16 * 1024 * 1024;

function extensionOf(fileName: string): string {
  const dot = fileName.lastIndexOf('.');
  return dot >= 0 ? fileName.slice(dot + 1).toLowerCase() : '';
}

export function validateWhatsAppImageFile(file: File): string | null {
  const ext = extensionOf(file.name);
  const mime = file.type.toLowerCase();

  const mimeOk = !mime || IMAGE_MIME_TYPES.has(mime);
  const extOk = IMAGE_EXTENSIONS.has(ext);

  if (!mimeOk || !extOk) {
    return 'WhatsApp only accepts JPG or PNG images. Please upload .jpg, .jpeg, or .png (not WebP, GIF, or AVIF).';
  }

  if (file.size > WHATSAPP_MAX_IMAGE_BYTES) {
    return 'Image must be 5 MB or smaller for WhatsApp delivery.';
  }

  return null;
}

export function validateWhatsAppVideoFile(file: File): string | null {
  const ext = extensionOf(file.name);
  const mime = file.type.toLowerCase();

  const mimeOk = !mime || VIDEO_MIME_TYPES.has(mime);
  const extOk = VIDEO_EXTENSIONS.has(ext);

  if (!mimeOk || !extOk) {
    return 'WhatsApp only accepts MP4 video (H.264). Please upload .mp4 — not AVI, MOV, or WebM.';
  }

  if (file.size > WHATSAPP_MAX_VIDEO_BYTES) {
    return 'Video must be 16 MB or smaller for WhatsApp delivery.';
  }

  return null;
}
