import { message } from 'antd';
import type { MessageInstance } from 'antd/es/message/interface';

/**
 * 畫面上方的小提示（「已儲存」「發送失敗」…）。
 * 用法跟以前一樣：toast.success('已儲存')。
 * 實際由 Ant Design 的 message 顯示；<ToastBridge /> 掛在 App 裡，才會套用全站的顏色和字型。
 */
let api: MessageInstance = message;

export function setToastApi(instance: MessageInstance) {
    api = instance;
}

export const toast = {
    success: (content: string) => void api.success(content),
    error: (content: string) => void api.error(content, 5),
    warning: (content: string) => void api.warning(content, 4),
    info: (content: string) => void api.info(content),
};
