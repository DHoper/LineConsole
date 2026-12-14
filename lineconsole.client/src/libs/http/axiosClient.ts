import axios, {
    AxiosError,
    AxiosHeaders,
    AxiosInstance,
    InternalAxiosRequestConfig
} from 'axios';

import { handleError } from '@/libs/utils/handleError';

declare module 'axios' {
    interface AxiosRequestConfig {
        /** 失敗時不要跳錯誤訊息、401 不要導回登入頁（例如「先看看有沒有登入」的請求） */
        quiet?: boolean;
    }
}

/**
 * 登入狀態的掛勾，由 auth 功能在啟動時註冊（見 features/auth/setupAuth.ts）。
 * 共用層（libs）不 import features：依賴方向是 features → libs，不是反過來。
 *
 * 登入憑證放在 httpOnly Cookie，由瀏覽器自動帶上（JavaScript 讀不到，比放 localStorage 安全）。
 * 這裡只負責帶兩個標頭：
 * - X-LineConsole-Client：證明請求是我們自己的網頁發的（防 CSRF，後端會檢查）
 * - X-Workspace-Id：目前操作的工作區（店家）
 */
export interface AuthHooks {
    getWorkspaceId: () => string | null;
    onUnauthorized: () => void;
    /** 店家被暫停（WORKSPACE_DISABLED）：由外框顯示說明頁，不跳錯誤訊息 */
    onWorkspaceDisabled: (message: string) => void;
}

let authHooks: AuthHooks = {
    getWorkspaceId: () => null,
    onUnauthorized: () => {},
    onWorkspaceDisabled: () => {},
};

export function registerAuthHooks(hooks: AuthHooks) {
    authHooks = hooks;
}

const axiosClient: AxiosInstance = axios.create({
    baseURL: '/api',
    timeout: 15000,
});

axiosClient.interceptors.request.use(
    async (config: InternalAxiosRequestConfig) => {
        if (!(config.headers instanceof AxiosHeaders)) {
            config.headers = new AxiosHeaders(config.headers);
        }
        config.headers.set('X-LineConsole-Client', 'web');
        const workspaceId = authHooks.getWorkspaceId();
        if (workspaceId) {
            config.headers.set('X-Workspace-Id', workspaceId);
        }
        return config;
    },
    async (error: AxiosError) => {
        return await Promise.reject(error);
    }
);

// 401＝沒登入或登入失效：回登入頁。403（權限不足）不登出，只顯示錯誤。
axiosClient.interceptors.response.use(
    async (response) => response,
    async (error: AxiosError) => {
        const quiet = error.config?.quiet === true;
        if (!quiet) {
            if (error.response?.status === 401 && !error.config?.url?.startsWith('/auth/login')) {
                authHooks.onUnauthorized();
            } else if (error.response?.status === 403 && errorCodeOf(error) === 'WORKSPACE_DISABLED') {
                authHooks.onWorkspaceDisabled(errorMessageOf(error) ?? '這個店家已經被暫停使用');
            } else {
                handleError(error);
            }
        }
        return await Promise.reject(error);
    }
);

/** 從 API 錯誤取出後端的錯誤代碼（例如 EMAIL_NOT_CONFIRMED） */
export function errorCodeOf(error: unknown): string | undefined {
    return (error as AxiosError<{ error?: { code?: string } }>)?.response?.data?.error?.code;
}

/** 從 API 錯誤取出後端的錯誤訊息 */
export function errorMessageOf(error: unknown): string | undefined {
    return (error as AxiosError<{ error?: { message?: string } }>)?.response?.data?.error?.message;
}

export { axiosClient };
