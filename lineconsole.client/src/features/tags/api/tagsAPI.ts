import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import type { JobView } from '@/features/accounts/api/accountsAPI';
import { ApiResponse } from '@/features/common/types/api';
import type { Friend } from '@/features/friends/api/friendsAPI';
import { axiosClient } from '@/libs/http/axiosClient';

// ---------- 標籤 ----------

export const TAG_COLORS = ['gray', 'red', 'orange', 'amber', 'green', 'teal', 'blue', 'indigo', 'purple', 'pink'] as const;
export type TagColor = (typeof TAG_COLORS)[number];

export interface Tag {
    id: string;
    name: string;
    color: TagColor;
    /** 貼了這個標籤、目前還在追蹤的好友 */
    friendCount: number;
    /** 會自動貼這個標籤的規則數 */
    ruleCount: number;
    createdAt: string;
}

export interface SaveTagInput {
    name: string;
    color: TagColor;
}

export interface ChangeFriendTagsInput {
    friendIds: string[];
    addTagIds?: string[];
    removeTagIds?: string[];
}

export interface ChangeFriendTagsResult {
    friends: number;
    added: number;
    removed: number;
}

// ---------- 自動貼標規則 ----------

/** 什麼時候貼：加入好友時／點了圖文選單某一格（Postback）／傳了某個關鍵字 */
export type AutoTagTrigger = 'Follow' | 'Postback' | 'Keyword';
export type KeywordMatch = 'Exact' | 'Contains';

export interface TagRule {
    id: string;
    tagId: string;
    tagName: string;
    tagColor: TagColor;
    trigger: AutoTagTrigger;
    value: string | null;
    match: KeywordMatch;
    enabled: boolean;
    /** 白話說明，例如「好友傳的訊息包含「優惠」」 */
    description: string;
    createdAt: string;
}

export interface SaveTagRuleInput {
    tagId: string;
    trigger: AutoTagTrigger;
    value?: string | null;
    match?: KeywordMatch;
    enabled?: boolean;
}

/** 圖文選單裡設成 Postback 的格子（選規則時給人挑） */
export interface PostbackOption {
    data: string;
    menuName: string;
    areaNumber: number;
}

export interface TagImportResult {
    rows: number;
    matchedFriends: number;
    tagsAdded: number;
    createdTags: string[];
    unknownUsers: number;
    unknownUserSamples: string[];
    errors: string[];
}

// ---------- 分眾 ----------

export interface SegmentConditions {
    /** 這些標籤都要有 */
    allOf: string[];
    /** 這些標籤至少有一個 */
    anyOf: string[];
    /** 這些標籤都不能有 */
    noneOf: string[];
    /** 最近幾天內加入好友 */
    followedWithinDays: number | null;
}

export const emptyConditions = (): SegmentConditions => ({ allOf: [], anyOf: [], noneOf: [], followedWithinDays: null });

export interface Segment {
    id: string;
    name: string;
    conditions: SegmentConditions;
    summary: string;
    /** 目前符合的追蹤中好友人數 */
    count: number;
    usedByMenuRule: boolean;
    updatedAt: string;
}

export interface SegmentPreview {
    count: number;
    summary: string;
    sample: Friend[];
}

// ---------- 依分眾顯示不同圖文選單 ----------

export interface SegmentMenuRule {
    id: string;
    priority: number;
    segmentId: string;
    segmentName: string;
    segmentCount: number;
    /** LINE 的圖文選單 ID */
    richMenuId: string;
    richMenuName: string;
    /** 目前被綁到這個選單的好友人數 */
    applied: number;
}

export interface SegmentMenuProgress {
    following: number;
    linked: number;
    unlinked: number;
    unchanged: number;
    done: boolean;
}

export interface SegmentMenuStatus {
    rules: SegmentMenuRule[];
    lastSync: JobView | null;
    progress: SegmentMenuProgress | null;
}

const base = (accountId: string) => `/accounts/${accountId}`;

export const tagsAPI = {
    list: async (accountId: string): Promise<ApiResponse<Tag[]>> => (await axiosClient.get(`${base(accountId)}/tags`)).data,
    create: async (accountId: string, input: SaveTagInput): Promise<ApiResponse<Tag>> =>
        (await axiosClient.post(`${base(accountId)}/tags`, input)).data,
    update: async (accountId: string, id: string, input: SaveTagInput): Promise<ApiResponse<Tag>> =>
        (await axiosClient.put(`${base(accountId)}/tags/${id}`, input)).data,
    remove: async (accountId: string, id: string): Promise<ApiResponse<null>> => (await axiosClient.delete(`${base(accountId)}/tags/${id}`)).data,

    changeFriendTags: async (accountId: string, input: ChangeFriendTagsInput): Promise<ApiResponse<ChangeFriendTagsResult>> =>
        (await axiosClient.post(`${base(accountId)}/friends/tags`, input)).data,
    importCsv: async (accountId: string, file: File): Promise<ApiResponse<TagImportResult>> => {
        const form = new FormData();
        form.append('file', file);
        return (await axiosClient.post(`${base(accountId)}/friends/tags/import`, form, { timeout: 60000 })).data;
    },
    /** 匯出是直接下載檔案：用一般連結就好（瀏覽器會帶 Cookie），不經過 axios */
    exportUrl: (accountId: string) => `/api${base(accountId)}/friends/export`,

    rules: async (accountId: string): Promise<ApiResponse<TagRule[]>> => (await axiosClient.get(`${base(accountId)}/tag-rules`)).data,
    createRule: async (accountId: string, input: SaveTagRuleInput): Promise<ApiResponse<TagRule>> =>
        (await axiosClient.post(`${base(accountId)}/tag-rules`, input)).data,
    updateRule: async (accountId: string, id: string, input: SaveTagRuleInput): Promise<ApiResponse<TagRule>> =>
        (await axiosClient.put(`${base(accountId)}/tag-rules/${id}`, input)).data,
    removeRule: async (accountId: string, id: string): Promise<ApiResponse<null>> =>
        (await axiosClient.delete(`${base(accountId)}/tag-rules/${id}`)).data,
    postbackOptions: async (accountId: string): Promise<ApiResponse<PostbackOption[]>> =>
        (await axiosClient.get(`${base(accountId)}/tag-rules/postback-options`)).data,

    segments: async (accountId: string): Promise<ApiResponse<Segment[]>> => (await axiosClient.get(`${base(accountId)}/segments`)).data,
    createSegment: async (accountId: string, input: { name: string; conditions: SegmentConditions }): Promise<ApiResponse<Segment>> =>
        (await axiosClient.post(`${base(accountId)}/segments`, input)).data,
    updateSegment: async (accountId: string, id: string, input: { name: string; conditions: SegmentConditions }): Promise<ApiResponse<Segment>> =>
        (await axiosClient.put(`${base(accountId)}/segments/${id}`, input)).data,
    removeSegment: async (accountId: string, id: string): Promise<ApiResponse<null>> =>
        (await axiosClient.delete(`${base(accountId)}/segments/${id}`)).data,
    previewSegment: async (accountId: string, conditions: SegmentConditions): Promise<ApiResponse<SegmentPreview>> =>
        // 編輯中條件可能還不合法（例如同一個標籤放兩邊），錯誤直接顯示在預覽區，不跳通知
        (await axiosClient.post(`${base(accountId)}/segments/preview`, conditions, { quiet: true })).data,

    segmentMenus: async (accountId: string): Promise<ApiResponse<SegmentMenuStatus>> =>
        (await axiosClient.get(`${base(accountId)}/segment-menus`)).data,
    createSegmentMenu: async (accountId: string, input: { segmentId: string; richMenuId: string }): Promise<ApiResponse<SegmentMenuRule>> =>
        (await axiosClient.post(`${base(accountId)}/segment-menus`, input)).data,
    removeSegmentMenu: async (accountId: string, id: string): Promise<ApiResponse<null>> =>
        (await axiosClient.delete(`${base(accountId)}/segment-menus/${id}`)).data,
    reorderSegmentMenus: async (accountId: string, ruleIds: string[]): Promise<ApiResponse<SegmentMenuStatus>> =>
        (await axiosClient.put(`${base(accountId)}/segment-menus/order`, ruleIds)).data,
    syncSegmentMenus: async (accountId: string): Promise<ApiResponse<SegmentMenuStatus>> =>
        (await axiosClient.post(`${base(accountId)}/segment-menus/sync`, {})).data,
};

export const tagKeys = {
    tags: (accountId: string) => ['tags', accountId],
    rules: (accountId: string) => ['tag-rules', accountId],
    postbackOptions: (accountId: string) => ['tag-rules', accountId, 'postback-options'],
    segments: (accountId: string) => ['segments', accountId],
    segmentMenus: (accountId: string) => ['segment-menus', accountId],
};

/**
 * 標籤、規則、分眾、選單規則彼此有關（人數、規則數、誰在用誰），
 * 也會改到好友名單上的標籤：改了任何一個就全部重抓，簡單不出錯。
 */
function useRefreshAll(accountId: string) {
    const qc = useQueryClient();
    return () => {
        for (const key of Object.values(tagKeys)) qc.invalidateQueries({ queryKey: key(accountId) });
        qc.invalidateQueries({ queryKey: ['friends', accountId] });
    };
}

export const useTags = (accountId: string) =>
    useQuery({ queryKey: tagKeys.tags(accountId), queryFn: () => tagsAPI.list(accountId), select: (r) => r.data ?? [], enabled: !!accountId });

export const useSaveTag = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return useMutation({
        mutationFn: ({ id, input }: { id?: string; input: SaveTagInput }) =>
            id ? tagsAPI.update(accountId, id, input) : tagsAPI.create(accountId, input),
        onSuccess: refresh,
    });
};

export const useDeleteTag = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return useMutation({ mutationFn: (id: string) => tagsAPI.remove(accountId, id), onSuccess: refresh });
};

export const useChangeFriendTags = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return useMutation({ mutationFn: (input: ChangeFriendTagsInput) => tagsAPI.changeFriendTags(accountId, input), onSuccess: refresh });
};

export const useImportTagCsv = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return useMutation({ mutationFn: (file: File) => tagsAPI.importCsv(accountId, file), onSuccess: refresh });
};

export const useTagRules = (accountId: string) =>
    useQuery({ queryKey: tagKeys.rules(accountId), queryFn: () => tagsAPI.rules(accountId), select: (r) => r.data ?? [], enabled: !!accountId });

export const usePostbackOptions = (accountId: string) =>
    useQuery({
        queryKey: tagKeys.postbackOptions(accountId),
        queryFn: () => tagsAPI.postbackOptions(accountId),
        select: (r) => r.data ?? [],
        enabled: !!accountId,
    });

export const useSaveTagRule = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return useMutation({
        mutationFn: ({ id, input }: { id?: string; input: SaveTagRuleInput }) =>
            id ? tagsAPI.updateRule(accountId, id, input) : tagsAPI.createRule(accountId, input),
        onSuccess: refresh,
    });
};

export const useDeleteTagRule = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return useMutation({ mutationFn: (id: string) => tagsAPI.removeRule(accountId, id), onSuccess: refresh });
};

export const useSegments = (accountId: string) =>
    useQuery({ queryKey: tagKeys.segments(accountId), queryFn: () => tagsAPI.segments(accountId), select: (r) => r.data ?? [], enabled: !!accountId });

export const useSaveSegment = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return useMutation({
        mutationFn: ({ id, input }: { id?: string; input: { name: string; conditions: SegmentConditions } }) =>
            id ? tagsAPI.updateSegment(accountId, id, input) : tagsAPI.createSegment(accountId, input),
        onSuccess: refresh,
    });
};

export const useDeleteSegment = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return useMutation({ mutationFn: (id: string) => tagsAPI.removeSegment(accountId, id), onSuccess: refresh });
};

/** 編輯分眾時即時算人數：條件一樣就用快取，換條件時先保留上一次的結果 */
export const useSegmentPreview = (accountId: string, conditions: SegmentConditions, enabled: boolean) =>
    useQuery({
        queryKey: ['segments', accountId, 'preview', conditions],
        queryFn: () => tagsAPI.previewSegment(accountId, conditions),
        select: (r) => r.data,
        enabled: !!accountId && enabled,
        placeholderData: keepPreviousData,
        retry: false,
    });

/** 選單規則與套用進度：背景還在套用就每 2 秒問一次 */
export const useSegmentMenus = (accountId: string) =>
    useQuery({
        queryKey: tagKeys.segmentMenus(accountId),
        queryFn: () => tagsAPI.segmentMenus(accountId),
        select: (r) => r.data,
        enabled: !!accountId,
        refetchInterval: (q) => {
            const status = q.state.data?.data?.lastSync?.status;
            return status === 'pending' || status === 'running' ? 2000 : false;
        },
    });

export const useSegmentMenuActions = (accountId: string) => {
    const refresh = useRefreshAll(accountId);
    return {
        create: useMutation({
            mutationFn: (input: { segmentId: string; richMenuId: string }) => tagsAPI.createSegmentMenu(accountId, input),
            onSuccess: refresh,
        }),
        remove: useMutation({ mutationFn: (id: string) => tagsAPI.removeSegmentMenu(accountId, id), onSuccess: refresh }),
        reorder: useMutation({ mutationFn: (ids: string[]) => tagsAPI.reorderSegmentMenus(accountId, ids), onSuccess: refresh }),
        sync: useMutation({ mutationFn: () => tagsAPI.syncSegmentMenus(accountId), onSuccess: refresh }),
    };
};
