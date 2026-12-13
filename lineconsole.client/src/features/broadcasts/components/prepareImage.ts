import { LIMITS } from '../api/broadcastsAPI';

const toBlob = (canvas: HTMLCanvasElement, quality: number) =>
    new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', quality));

/**
 * 上傳前在瀏覽器先縮圖：LINE 的預覽圖最大 1 MB、按鈕卡片的圖最寬 1024px。
 * 本來就符合的 JPG／PNG 原檔上傳；太大、或是其他格式（例如 iPhone 的 HEIC、WebP）就轉成 JPEG，透明的地方填白色。
 */
export async function prepareImage(file: File, maxWidth: number): Promise<{ blob: Blob; name: string }> {
    let bitmap: ImageBitmap;
    try {
        bitmap = await createImageBitmap(file);
    } catch {
        throw new Error('讀不到這張圖片，請換 JPG 或 PNG');
    }
    const { width, height } = bitmap;
    const original = file.type === 'image/jpeg' || file.type === 'image/png';
    if (original && file.size <= LIMITS.imageBytes && width <= maxWidth) {
        bitmap.close();
        return { blob: file, name: file.name };
    }

    const canvas = document.createElement('canvas');
    const ctx = canvas.getContext('2d');
    if (!ctx) throw new Error('這個瀏覽器不能處理圖片，請先自己縮小到 1 MB 以內');
    let scale = Math.min(1, maxWidth / width);
    try {
        for (let round = 0; round < 6; round++) {
            canvas.width = Math.max(1, Math.round(width * scale));
            canvas.height = Math.max(1, Math.round(height * scale));
            ctx.fillStyle = '#ffffff';
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            ctx.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
            for (const quality of [0.9, 0.8, 0.7]) {
                const blob = await toBlob(canvas, quality);
                if (blob && blob.size <= LIMITS.imageBytes) return { blob, name: file.name.replace(/\.[^.]+$/, '') + '.jpg' };
            }
            scale *= 0.75;
        }
    } finally {
        bitmap.close();
    }
    throw new Error('圖片太大，縮小後還是超過 1 MB，請換一張');
}
