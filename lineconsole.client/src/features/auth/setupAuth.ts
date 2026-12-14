import { registerAuthHooks } from '@/libs/http/axiosClient';

import { useDisabledWorkspaceStore, useWorkspaceStore } from './stores/authStore';

const PUBLIC_PREFIXES = ['/auth/', '/verify-email', '/reset-password', '/invite/', '/demo/'];

/** 把登入狀態接到共用的 HTTP 客戶端（main.tsx 啟動時呼叫一次） */
export function setupAuth() {
    registerAuthHooks({
        getWorkspaceId: () => useWorkspaceStore.getState().workspaceId,
        onUnauthorized: () => {
            const { pathname, search } = window.location;
            if (PUBLIC_PREFIXES.some((p) => pathname.startsWith(p))) return;
            window.location.href = `/auth/login?next=${encodeURIComponent(pathname + search)}`;
        },
        onWorkspaceDisabled: (message) =>
            useDisabledWorkspaceStore.getState().setDisabled({ workspaceId: useWorkspaceStore.getState().workspaceId, message }),
    });
}
