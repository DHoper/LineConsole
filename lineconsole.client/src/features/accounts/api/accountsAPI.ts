import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { ApiResponse } from '@/features/common/types/api';
import { axiosClient } from '@/libs/http/axiosClient';

export type WebhookStatus = 'NotConfigured' | 'Configured' | 'Failed' | 'Skipped';

/** 官方帳號（不含 Secret、Access Token：這兩個只進不出） */
export interface OfficialAccount {
    id: string;
    channelName: string;
    channelId: string;
    basicId: string | null;
    createdAt: string;
    webhookStatus: WebhookStatus;
    /** 設定結果的說明（失敗原因、要店家去做的事） */
    webhookMessage: string | null;
    webhookCheckedAt: string | null;
    /** 這個帳號的 Webhook 網址（自動設定失敗時可以手動貼到 LINE Developers） */
    webhookUrl: string;
}

export interface CreateOfficialAccountInput {
    channelName?: string;
    channelId: string;
    channelSecret: string;
    channelAccessToken: string;
}

export interface JobView {
    id: string;
    type: string;
    status: 'pending' | 'running' | 'succeeded' | 'failed';
    attempts: number;
    result: string | null;
    lastError: string | null;
    createdAt: string;
    completedAt: string | null;
}

export interface FollowerImportStatus {
    job: JobView | null;
    progress: { fetched: number; added: number; skipped: number; profilesFailed: number; done: boolean } | null;
}

export const accountsAPI = {
    list: async (): Promise<ApiResponse<OfficialAccount[]>> => (await axiosClient.get('/accounts')).data,
    create: async (input: CreateOfficialAccountInput): Promise<ApiResponse<OfficialAccount>> =>
        (await axiosClient.post('/accounts', input, { timeout: 30000 })).data,
    remove: async (id: string): Promise<ApiResponse<null>> => (await axiosClient.delete(`/accounts/${id}`)).data,
    configureWebhook: async (id: string): Promise<ApiResponse<OfficialAccount>> =>
        (await axiosClient.post(`/accounts/${id}/webhook`, {}, { timeout: 30000 })).data,
    importStatus: async (id: string): Promise<ApiResponse<FollowerImportStatus>> => (await axiosClient.get(`/accounts/${id}/friends/import`)).data,
    startImport: async (id: string): Promise<ApiResponse<FollowerImportStatus>> => (await axiosClient.post(`/accounts/${id}/friends/import`, {})).data,
};

const KEY = ['accounts'];

/** 目前工作區的官方帳號（新增、刪除後會自動重抓） */
export const useAccounts = (enabled = true) =>
    useQuery({ queryKey: KEY, queryFn: accountsAPI.list, select: (res) => res.data ?? [], enabled });

export const useCreateAccount = () => {
    const qc = useQueryClient();
    return useMutation({
        mutationFn: accountsAPI.create,
        onSuccess: () => {
            qc.invalidateQueries({ queryKey: KEY });
            qc.invalidateQueries({ queryKey: ['workspace'] });
        },
    });
};

export const useDeleteAccount = () => {
    const qc = useQueryClient();
    return useMutation({
        mutationFn: accountsAPI.remove,
        onSuccess: () => {
            qc.invalidateQueries({ queryKey: KEY });
            qc.invalidateQueries({ queryKey: ['workspace'] });
        },
    });
};

export const useConfigureWebhook = () => {
    const qc = useQueryClient();
    return useMutation({ mutationFn: accountsAPI.configureWebhook, onSuccess: () => qc.invalidateQueries({ queryKey: KEY }) });
};

/** 好友匯入進度：還在跑就每 2 秒問一次 */
export const useImportStatus = (accountId: string) =>
    useQuery({
        queryKey: ['accounts', accountId, 'import'],
        queryFn: () => accountsAPI.importStatus(accountId),
        select: (res) => res.data,
        refetchInterval: (q) => {
            const status = q.state.data?.data?.job?.status;
            return status === 'pending' || status === 'running' ? 2000 : false;
        },
    });

export const useStartImport = (accountId: string) => {
    const qc = useQueryClient();
    return useMutation({
        mutationFn: () => accountsAPI.startImport(accountId),
        onSuccess: () => qc.invalidateQueries({ queryKey: ['accounts', accountId, 'import'] }),
    });
};
