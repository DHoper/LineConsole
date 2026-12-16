import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { ME_KEY } from '@/features/auth/api/authAPI';
import type { WorkspaceRole } from '@/features/auth/types';
import { ApiResponse } from '@/features/common/types/api';
import { axiosClient } from '@/libs/http/axiosClient';

export interface WorkspaceDetail {
    id: string;
    name: string;
    myRole: WorkspaceRole;
    createdAt: string;
    memberCount: number;
    accountCount: number;
}

export interface Member {
    userProfileId: string;
    email: string;
    displayName: string;
    role: WorkspaceRole;
    joinedAt: string;
    isMe: boolean;
}

export interface Invitation {
    id: string;
    email: string;
    role: WorkspaceRole;
    createdAt: string;
    expiresAt: string;
    invitedBy: string | null;
    /** 只有剛建立時有：邀請連結（可以自己用 LINE 傳）、信有沒有寄出 */
    link?: string | null;
    emailSent?: boolean | null;
}

export interface Team {
    members: Member[];
    invitations: Invitation[];
}

export interface InvitationPreview {
    workspaceName: string;
    email: string;
    role: WorkspaceRole;
    status: 'pending' | 'accepted' | 'revoked' | 'expired';
    hasAccount: boolean;
}

export interface AuditLog {
    id: string;
    action: string;
    actionName: string;
    target: string | null;
    detail: string | null;
    actorEmail: string | null;
    ipAddress: string | null;
    createdAt: string;
}

export interface Paged<T> {
    items: T[];
    total: number;
    page: number;
    pageSize: number;
}

export const workspaceAPI = {
    current: async (): Promise<ApiResponse<WorkspaceDetail>> => (await axiosClient.get('/workspace')).data,
    rename: async (name: string): Promise<ApiResponse<WorkspaceDetail>> => (await axiosClient.put('/workspace', { name })).data,
    team: async (): Promise<ApiResponse<Team>> => (await axiosClient.get('/workspace/team')).data,
    invite: async (input: { email: string; role: WorkspaceRole }): Promise<ApiResponse<Invitation>> =>
        (await axiosClient.post('/workspace/invitations', input)).data,
    revoke: async (id: string) => (await axiosClient.delete(`/workspace/invitations/${id}`)).data,
    changeRole: async ({ userProfileId, role }: { userProfileId: string; role: WorkspaceRole }) =>
        (await axiosClient.put(`/workspace/members/${userProfileId}/role`, { role })).data,
    removeMember: async (userProfileId: string) => (await axiosClient.delete(`/workspace/members/${userProfileId}`)).data,
    leave: async () => (await axiosClient.post('/workspace/leave', {})).data,
    auditLogs: async (page: number, pageSize = 50): Promise<ApiResponse<Paged<AuditLog>>> =>
        (await axiosClient.get('/workspace/audit-logs', { params: { page, pageSize } })).data,

    /** 邀請連結的資訊（不用登入） */
    previewInvitation: async (token: string): Promise<ApiResponse<InvitationPreview>> =>
        (await axiosClient.get(`/invitations/${encodeURIComponent(token)}`, { quiet: true })).data,
    acceptInvitation: async (token: string): Promise<ApiResponse<{ workspaceId: string; workspaceName: string; role: WorkspaceRole }>> =>
        (await axiosClient.post(`/invitations/${encodeURIComponent(token)}/accept`, {})).data,
};

const WS_KEY = ['workspace'];
const TEAM_KEY = ['workspace', 'team'];

export const useWorkspaceDetail = () => useQuery({ queryKey: WS_KEY, queryFn: workspaceAPI.current, select: (r) => r.data });
export const useTeam = () => useQuery({ queryKey: TEAM_KEY, queryFn: workspaceAPI.team, select: (r) => r.data });
export const useAuditLogs = (page: number, enabled: boolean) =>
    useQuery({ queryKey: ['workspace', 'audit', page], queryFn: () => workspaceAPI.auditLogs(page), select: (r) => r.data, enabled });

/** 改了團隊或名稱：團隊、工作區、「我是誰」（工作區名稱、角色）都重抓 */
function useTeamMutation<T, R>(fn: (input: T) => Promise<R>) {
    const qc = useQueryClient();
    return useMutation({
        mutationFn: fn,
        onSuccess: () => {
            qc.invalidateQueries({ queryKey: WS_KEY });
            qc.invalidateQueries({ queryKey: ME_KEY });
        },
    });
}

export const useRenameWorkspace = () => useTeamMutation(workspaceAPI.rename);
export const useInvite = () => useTeamMutation(workspaceAPI.invite);
export const useRevokeInvitation = () => useTeamMutation(workspaceAPI.revoke);
export const useChangeRole = () => useTeamMutation(workspaceAPI.changeRole);
export const useRemoveMember = () => useTeamMutation(workspaceAPI.removeMember);
