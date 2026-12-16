import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { ApiResponse } from '@/features/common/types/api';
import { axiosClient } from '@/libs/http/axiosClient';

export type PlatformInvitationStatus = 'pending' | 'accepted' | 'revoked' | 'expired';

/** 開店邀請 */
export interface PlatformInvitation {
    id: string;
    email: string;
    note: string | null;
    status: PlatformInvitationStatus;
    createdAt: string;
    expiresAt: string;
    acceptedAt: string | null;
    /** 只有剛建立時有：邀請連結（可以自己用 LINE 傳）、信有沒有寄出 */
    link?: string | null;
    emailSent?: boolean | null;
}

/** 店家列表的一列：只有數量，看不到好友、訊息內容 */
export interface AdminWorkspace {
    id: string;
    name: string;
    ownerEmail: string | null;
    createdAt: string;
    members: number;
    accounts: number;
    friends: number;
    broadcastsThisMonth: number;
    messagesSentThisMonth: number;
    autoRepliesThisMonth: number;
    aiRepliesThisMonth: number;
    lastActivityAt: string | null;
    disabledAt: string | null;
    disabledReason: string | null;
}

export interface AdminUser {
    id: string;
    email: string;
    displayName: string;
    emailConfirmed: boolean;
    isPlatformAdmin: boolean;
    createdAt: string | null;
    workspaces: string[];
}

export interface AdminOverview {
    workspaces: number;
    activeWorkspaces: number;
    users: number;
    accounts: number;
    friends: number;
    messagesSentThisMonth: number;
    aiRepliesThisMonth: number;
    pendingInvitations: number;
    inviteOnly: boolean;
}

export const adminAPI = {
    overview: async (): Promise<ApiResponse<AdminOverview>> => (await axiosClient.get('/admin/overview')).data,
    invitations: async (): Promise<ApiResponse<PlatformInvitation[]>> => (await axiosClient.get('/admin/invitations')).data,
    invite: async (input: { email: string; note?: string }): Promise<ApiResponse<PlatformInvitation>> =>
        (await axiosClient.post('/admin/invitations', input)).data,
    revoke: async (id: string) => (await axiosClient.delete(`/admin/invitations/${id}`)).data,
    workspaces: async (): Promise<ApiResponse<AdminWorkspace[]>> => (await axiosClient.get('/admin/workspaces')).data,
    disable: async ({ id, reason }: { id: string; reason?: string }) =>
        (await axiosClient.post(`/admin/workspaces/${id}/disable`, { reason })).data,
    enable: async (id: string) => (await axiosClient.post(`/admin/workspaces/${id}/enable`, {})).data,
    users: async (): Promise<ApiResponse<AdminUser[]>> => (await axiosClient.get('/admin/users')).data,
};

const KEY = ['admin'];

export const useAdminOverview = () => useQuery({ queryKey: [...KEY, 'overview'], queryFn: adminAPI.overview, select: (r) => r.data });
export const usePlatformInvitations = () =>
    useQuery({ queryKey: [...KEY, 'invitations'], queryFn: adminAPI.invitations, select: (r) => r.data ?? [] });
export const useAdminWorkspaces = () => useQuery({ queryKey: [...KEY, 'workspaces'], queryFn: adminAPI.workspaces, select: (r) => r.data ?? [] });
export const useAdminUsers = () => useQuery({ queryKey: [...KEY, 'users'], queryFn: adminAPI.users, select: (r) => r.data ?? [] });

/** 後台的任何變更：後台資料全部重抓（量很小） */
function useAdminMutation<T, R>(fn: (input: T) => Promise<R>) {
    const qc = useQueryClient();
    return useMutation({ mutationFn: fn, onSuccess: () => qc.invalidateQueries({ queryKey: KEY }) });
}

export const useInvitePlatform = () => useAdminMutation(adminAPI.invite);
export const useRevokePlatformInvitation = () => useAdminMutation(adminAPI.revoke);
export const useDisableWorkspace = () => useAdminMutation(adminAPI.disable);
export const useEnableWorkspace = () => useAdminMutation(adminAPI.enable);
