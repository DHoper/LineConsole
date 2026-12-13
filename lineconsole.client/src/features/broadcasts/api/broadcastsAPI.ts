import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { ApiResponse } from '@/features/common/types/api';
import type { FriendTag, PagedResult } from '@/features/friends/api/friendsAPI';
import { axiosClient } from '@/libs/http/axiosClient';

// ---------- 訊息內容 ----------

export type MessageKind = 'text' | 'image' | 'buttons';

/** 按鈕要做什麼：開網址／替好友送出一句話／送回一段資料（可以觸發自動貼標） */
export type ButtonAction = 'uri' | 'message' | 'postback';

export interface MessageButton {
    label: string;
    action: ButtonAction;
    value: string;
}

export interface MessageItem {
    type: MessageKind;
    /** 文字訊息的內容；按鈕卡片的說明 */
    text?: string | null;
    /** 圖片訊息的圖；按鈕卡片上方的圖（可以不放） */
    imageId?: string | null;
    /** 按鈕卡片的標題（可以不放） */
    title?: string | null;
    buttons: MessageButton[];
}

/** 跟後端的檢查一致（LINE 的上限） */
export const LIMITS = {
    messages: 5,
    text: 5000,
    title: 40,
    cardText: 160,
    cardTextWithHeader: 60,
    buttons: 4,
    label: 20,
    value: 300,
    imageBytes: 1024 * 1024,
} as const;

export const newMessage = (type: MessageKind): MessageItem =>
    type === 'buttons'
        ? { type, title: '', text: '', imageId: null, buttons: [{ label: '', action: 'uri', value: '' }] }
        : { type, text: '', imageId: null, title: null, buttons: [] };

/** 圖片的網址：用相對路徑（開發時前後端可能不同 port） */
export const imageSrc = (imageId: string) => `/media/${imageId}`;

// ---------- 推播 ----------

export type BroadcastStatus = 'Draft' | 'Scheduled' | 'Sending' | 'Sent' | 'Failed';
export type BroadcastAudience = 'All' | 'Segment';

export interface Broadcast {
    id: string;
    name: string;
    status: BroadcastStatus;
    audience: BroadcastAudience;
    segmentId: string | null;
    segmentName: string | null;
    messages: MessageItem[];
    trackClicks: boolean;
    scheduledAt: string | null;
    startedAt: string | null;
    completedAt: string | null;
    recipientCount: number;
    sentCount: number;
    failedCount: number;
    lastError: string | null;
    clicks: number;
    createdBy: string | null;
    createdAt: string;
    updatedAt: string;
    /** 點了連結的好友自動貼上這個標籤（標籤被刪掉時是 null） */
    clickTag: FriendTag | null;
    /** 點過連結的人數（只有設定了點擊標籤才知道是誰） */
    clickers: number;
}

export interface TrackedLink {
    url: string;
    shortUrl: string;
    clicks: number;
    lastClickedAt: string | null;
    clickers: number;
}

export interface BroadcastDetail {
    broadcast: Broadcast;
    links: TrackedLink[];
    batches: number;
    batchesDone: number;
}

export interface SaveBroadcastInput {
    name: string;
    audience: BroadcastAudience;
    segmentId: string | null;
    messages: MessageItem[];
    trackClicks: boolean;
    clickTagId: string | null;
}

export interface AudienceEstimate {
    count: number;
    /** 發給全部好友時是估計值（LINE 的好友數可能比我們名單上多） */
    approximate: boolean;
    summary: string;
}

export interface MessageQuota {
    /** 查不到（LINE 暫時沒回應）時是 false */
    available: boolean;
    /** null＝沒有上限 */
    limit: number | null;
    used: number;
    remaining: number | null;
}

export interface MessageImage {
    id: string;
    url: string;
    size: number;
}

const base = (accountId: string) => `/accounts/${accountId}`;

export const broadcastsAPI = {
    list: async (accountId: string, page: number, pageSize = 20): Promise<ApiResponse<PagedResult<Broadcast>>> =>
        (await axiosClient.get(`${base(accountId)}/broadcasts`, { params: { page, pageSize } })).data,
    /** 找不到時頁面自己會說明，不另外跳通知 */
    get: async (accountId: string, id: string): Promise<ApiResponse<BroadcastDetail>> =>
        (await axiosClient.get(`${base(accountId)}/broadcasts/${id}`, { quiet: true })).data,
    create: async (accountId: string, input: SaveBroadcastInput): Promise<ApiResponse<Broadcast>> =>
        (await axiosClient.post(`${base(accountId)}/broadcasts`, input)).data,
    update: async (accountId: string, id: string, input: SaveBroadcastInput): Promise<ApiResponse<Broadcast>> =>
        (await axiosClient.put(`${base(accountId)}/broadcasts/${id}`, input)).data,
    remove: async (accountId: string, id: string): Promise<ApiResponse<null>> =>
        (await axiosClient.delete(`${base(accountId)}/broadcasts/${id}`)).data,
    duplicate: async (accountId: string, id: string): Promise<ApiResponse<Broadcast>> =>
        (await axiosClient.post(`${base(accountId)}/broadcasts/${id}/duplicate`, {})).data,
    /** scheduledAt 是 null＝立即發送 */
    schedule: async (accountId: string, id: string, scheduledAt: string | null): Promise<ApiResponse<Broadcast>> =>
        (await axiosClient.post(`${base(accountId)}/broadcasts/${id}/schedule`, { scheduledAt })).data,
    cancel: async (accountId: string, id: string): Promise<ApiResponse<Broadcast>> =>
        (await axiosClient.post(`${base(accountId)}/broadcasts/${id}/cancel`, {})).data,
    estimate: async (accountId: string, audience: BroadcastAudience, segmentId: string | null): Promise<ApiResponse<AudienceEstimate>> =>
        (await axiosClient.post(`${base(accountId)}/broadcasts/estimate`, { audience, segmentId }, { quiet: true })).data,
    quota: async (accountId: string): Promise<ApiResponse<MessageQuota>> =>
        (await axiosClient.get(`${base(accountId)}/broadcasts/quota`, { quiet: true })).data,
    test: async (accountId: string, messages: MessageItem[], friendIds: string[]): Promise<ApiResponse<{ recipients: number }>> =>
        (await axiosClient.post(`${base(accountId)}/broadcasts/test`, { messages, friendIds })).data,
    uploadImage: async (accountId: string, file: Blob, fileName: string): Promise<ApiResponse<MessageImage>> => {
        const form = new FormData();
        form.append('file', file, fileName);
        return (await axiosClient.post(`${base(accountId)}/message-images`, form, { timeout: 60000 })).data;
    },
};

export const broadcastKeys = {
    all: (accountId: string) => ['broadcasts', accountId],
    list: (accountId: string, page: number) => ['broadcasts', accountId, 'list', page],
    detail: (accountId: string, id: string) => ['broadcasts', accountId, 'detail', id],
    quota: (accountId: string) => ['broadcasts', accountId, 'quota'],
};

/** 發送中、或預約時間快到了：每 3 秒更新一次，畫面上的狀態才會自己變 */
const isBusy = (b: Broadcast) =>
    b.status === 'Sending' || (b.status === 'Scheduled' && !!b.scheduledAt && new Date(b.scheduledAt).getTime() - Date.now() < 60_000);

export const useBroadcasts = (accountId: string, page: number) =>
    useQuery({
        queryKey: broadcastKeys.list(accountId, page),
        queryFn: () => broadcastsAPI.list(accountId, page),
        select: (r) => r.data,
        enabled: !!accountId,
        placeholderData: keepPreviousData,
        refetchInterval: (q) => (q.state.data?.data?.items.some(isBusy) ? 3000 : false),
    });

export const useBroadcast = (accountId: string, id: string | undefined) =>
    useQuery({
        queryKey: broadcastKeys.detail(accountId, id ?? ''),
        queryFn: () => broadcastsAPI.get(accountId, id!),
        select: (r) => r.data,
        enabled: !!accountId && !!id,
        retry: false,
        refetchInterval: (q) => {
            const b = q.state.data?.data?.broadcast;
            return b && isBusy(b) ? 3000 : false;
        },
    });

export const useMessageQuota = (accountId: string) =>
    useQuery({
        queryKey: broadcastKeys.quota(accountId),
        queryFn: () => broadcastsAPI.quota(accountId),
        select: (r) => r.data,
        enabled: !!accountId,
        staleTime: 30_000,
    });

export const useAudienceEstimate = (accountId: string, audience: BroadcastAudience, segmentId: string | null) =>
    useQuery({
        queryKey: ['broadcasts', accountId, 'estimate', audience, segmentId],
        queryFn: () => broadcastsAPI.estimate(accountId, audience, segmentId),
        select: (r) => r.data,
        enabled: !!accountId && (audience === 'All' || !!segmentId),
        retry: false,
    });

export const useBroadcastActions = (accountId: string) => {
    const qc = useQueryClient();
    const refresh = () => qc.invalidateQueries({ queryKey: broadcastKeys.all(accountId) });
    return {
        save: useMutation({
            mutationFn: ({ id, input }: { id?: string; input: SaveBroadcastInput }) =>
                id ? broadcastsAPI.update(accountId, id, input) : broadcastsAPI.create(accountId, input),
            onSuccess: refresh,
        }),
        remove: useMutation({
            mutationFn: (id: string) => broadcastsAPI.remove(accountId, id),
            // 刪掉的那則不要再去抓（會 404），其他的重新整理
            onSuccess: (_, id) => {
                qc.removeQueries({ queryKey: broadcastKeys.detail(accountId, id) });
                qc.invalidateQueries({ queryKey: broadcastKeys.all(accountId), predicate: (q) => q.queryKey[3] !== id });
            },
        }),
        duplicate: useMutation({ mutationFn: (id: string) => broadcastsAPI.duplicate(accountId, id), onSuccess: refresh }),
        schedule: useMutation({
            mutationFn: ({ id, scheduledAt }: { id: string; scheduledAt: string | null }) => broadcastsAPI.schedule(accountId, id, scheduledAt),
            onSuccess: refresh,
        }),
        cancel: useMutation({ mutationFn: (id: string) => broadcastsAPI.cancel(accountId, id), onSuccess: refresh }),
        test: useMutation({
            mutationFn: ({ messages, friendIds }: { messages: MessageItem[]; friendIds: string[] }) => broadcastsAPI.test(accountId, messages, friendIds),
            onSuccess: () => qc.invalidateQueries({ queryKey: broadcastKeys.quota(accountId) }),
        }),
        upload: useMutation({ mutationFn: ({ file, name }: { file: Blob; name: string }) => broadcastsAPI.uploadImage(accountId, file, name) }),
    };
};
