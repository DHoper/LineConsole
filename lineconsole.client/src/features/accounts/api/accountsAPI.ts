import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { ApiResponse } from '@/features/common/types/api';
import { axiosClient } from '@/libs/http/axiosClient';

export type WebhookStatus = 'NotConfigured' | 'Configured' | 'Failed' | 'Skipped';

/** 店家在 LINE 選的方案：輕用量（免費、每月 200 則、不能加購）／中用量／高用量；Unknown＝還沒填 */
export type LinePlan = 'Unknown' | 'Light' | 'Standard' | 'Pro';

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
    /** 店家填的 LINE 方案 */
    plan: LinePlan;
    /** 能不能讀 LINE 好友名單（認證、進階帳號才可以）；null＝還沒查到 */
    followersApiAvailable: boolean | null;
    /** 店家確認已經在 LINE 後台關掉 LINE 自己的自動回應、歡迎訊息 */
    lineAutoReplyOffConfirmed: boolean;
    capabilitiesCheckedAt: string | null;
}

export interface UpdateAccountSetupInput {
    plan?: LinePlan;
    lineAutoReplyOffConfirmed?: boolean;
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
    check: async (id: string): Promise<ApiResponse<OfficialAccount>> =>
        (await axiosClient.post(`/accounts/${id}/check`, {}, { timeout: 30000 })).data,
    updateSetup: async ({ id, ...input }: UpdateAccountSetupInput & { id: string }): Promise<ApiResponse<OfficialAccount>> =>
        (await axiosClient.put(`/accounts/${id}/setup`, input)).data,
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

/** 重新向 LINE 檢查（認證帳號、@ID）：店家去 LINE 開通後按這個 */
export const useCheckAccount = () => {
    const qc = useQueryClient();
    return useMutation({
        mutationFn: accountsAPI.check,
        onSuccess: () => {
            qc.invalidateQueries({ queryKey: KEY });
            qc.invalidateQueries({ queryKey: ['broadcasts'] });
        },
    });
};

/** 存 LINE 方案、確認已關 LINE 自動回應 */
export const useUpdateAccountSetup = () => {
    const qc = useQueryClient();
    return useMutation({ mutationFn: accountsAPI.updateSetup, onSuccess: () => qc.invalidateQueries({ queryKey: KEY }) });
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
