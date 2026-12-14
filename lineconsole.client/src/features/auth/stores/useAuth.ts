import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';

import { authAPI, ME_KEY, useMe } from '../api/authAPI';
import { atLeast, CurrentUser, WorkspaceRole } from '../types';
import { useDisabledWorkspaceStore, useWorkspaceStore } from './authStore';

/**
 * 登入狀態與目前工作區。
 * - user：目前登入的人（null＝沒登入；undefined＝還在問後端）
 * - workspace：目前的工作區（選過的那個；沒選過或已經不是成員，就用第一個）
 */
export const useAuth = () => {
    const qc = useQueryClient();
    const { data: user, isLoading } = useMe();
    const selectedId = useWorkspaceStore((s) => s.workspaceId);
    const setWorkspaceId = useWorkspaceStore((s) => s.setWorkspaceId);

    const workspaces = user?.workspaces ?? [];
    const workspace = workspaces.find((w) => w.id === selectedId) ?? workspaces[0] ?? null;

    /** 登入成功：記下使用者，清掉上一個人的快取資料 */
    const signedIn = useCallback(
        (me: CurrentUser) => {
            qc.removeQueries({ predicate: (q) => q.queryKey[0] !== 'system-info' });
            useDisabledWorkspaceStore.getState().setDisabled(null);
            qc.setQueryData(ME_KEY, me);
            if (!me.workspaces.some((w) => w.id === useWorkspaceStore.getState().workspaceId)) {
                setWorkspaceId(me.workspaces[0]?.id ?? null);
            }
        },
        [qc, setWorkspaceId],
    );

    const logout = useCallback(async () => {
        try {
            await authAPI.logout();
        } finally {
            qc.removeQueries({ predicate: (q) => q.queryKey[0] !== 'system-info' });
            qc.setQueryData(ME_KEY, null);
        }
    }, [qc]);

    /** 切換工作區：所有資料都要重抓（官方帳號、好友…都是這個工作區的） */
    const switchWorkspace = useCallback(
        (id: string) => {
            setWorkspaceId(id);
            useDisabledWorkspaceStore.getState().setDisabled(null);
            qc.removeQueries({ predicate: (q) => q.queryKey[0] !== 'system-info' && q.queryKey[0] !== ME_KEY[0] });
        },
        [qc, setWorkspaceId],
    );

    /** 重新抓「我是誰」（例如加入新的工作區之後） */
    const refresh = useCallback(() => qc.invalidateQueries({ queryKey: ME_KEY }), [qc]);

    return {
        user,
        isLoading,
        isAuthenticated: !!user,
        workspace,
        workspaces,
        role: workspace?.role,
        can: (required: WorkspaceRole) => atLeast(workspace?.role, required),
        signedIn,
        logout,
        switchWorkspace,
        refresh,
    };
};
