import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import type { MessageItem } from '@/features/broadcasts/api/broadcastsAPI';
import { ApiResponse } from '@/features/common/types/api';
import type { FriendTag, PagedResult } from '@/features/friends/api/friendsAPI';
import type { KeywordMatch } from '@/features/tags/api/tagsAPI';
import { axiosClient } from '@/libs/http/axiosClient';

// ---------- 營業時間 ----------

export interface TimeRange {
    /** HH:mm */
    start: string;
    /** HH:mm；比開始早＝營業到隔天；24:00＝營業到半夜 */
    end: string;
}

export interface BusinessDay {
    /** 0＝週日、1＝週一 … 6＝週六 */
    day: number;
    open: boolean;
    ranges: TimeRange[];
}

export interface BusinessHours {
    days: BusinessDay[];
}

// ---------- 設定 ----------

export interface AiUsage {
    /** 平台有沒有接上 AI */
    available: boolean;
    unavailableReason: string | null;
    usedThisMonth: number;
    monthlyLimit: number;
    /** 客人的訊息會送到哪一家 AI（例如「DeepSeek，伺服器在中國」） */
    provider: string;
}

export interface AutoReplySettings {
    welcomeEnabled: boolean;
    welcomeMessages: MessageItem[];
    awayEnabled: boolean;
    awayMessages: MessageItem[];
    hours: BusinessHours;
    /** 例如「週一～週五 10:00–21:00；週六、週日 休息」 */
    hoursSummary: string;
    openNow: boolean;
    aiEnabled: boolean;
    aiOutsideHoursOnly: boolean;
    aiKnowledge: string;
    aiHandoffTagId: string | null;
    ai: AiUsage;
    updatedAt: string | null;
}

export interface AiTestResult {
    reply: string;
    needsHuman: boolean;
    usage: AiUsage;
}

// ---------- 關鍵字回覆 ----------

export interface AutoReplyRule {
    id: string;
    name: string;
    keywords: string[];
    match: KeywordMatch;
    messages: MessageItem[];
    tags: FriendTag[];
    enabled: boolean;
    sortOrder: number;
    hitCount: number;
    lastHitAt: string | null;
    createdAt: string;
    updatedAt: string;
}

export interface SaveRuleInput {
    name: string;
    keywords: string[];
    match: KeywordMatch;
    messages: MessageItem[];
    tagIds: string[];
    enabled: boolean;
}

// ---------- 回覆紀錄 ----------

export type AutoReplyKind = 'Welcome' | 'Keyword' | 'Away' | 'Ai' | 'AiTest';
export type AutoReplyStatus = 'Pending' | 'Running' | 'Sent' | 'Failed' | 'Skipped';

export interface AutoReplyLog {
    id: string;
    kind: AutoReplyKind;
    status: AutoReplyStatus;
    friendId: string | null;
    friendName: string | null;
    friendPictureUrl: string | null;
    ruleName: string | null;
    incomingText: string | null;
    replyText: string | null;
    handoff: boolean;
    error: string | null;
    createdAt: string;
}

/** 跟後端的檢查一致 */
export const AUTO_REPLY_LIMITS = {
    rules: 100,
    name: 50,
    keywords: 10,
    keyword: 50,
    tagsPerRule: 5,
    knowledge: 8000,
    question: 500,
    rangesPerDay: 3,
} as const;

const base = (accountId: string) => `/accounts/${accountId}/auto-reply`;

export const autoReplyAPI = {
    get: async (accountId: string): Promise<ApiResponse<AutoReplySettings>> => (await axiosClient.get(base(accountId))).data,
    saveWelcome: async (accountId: string, input: { enabled: boolean; messages: MessageItem[] }): Promise<ApiResponse<AutoReplySettings>> =>
        (await axiosClient.put(`${base(accountId)}/welcome`, input)).data,
    saveAway: async (
        accountId: string,
        input: { enabled: boolean; messages: MessageItem[]; hours: BusinessHours },
    ): Promise<ApiResponse<AutoReplySettings>> => (await axiosClient.put(`${base(accountId)}/away`, input)).data,
    saveAi: async (
        accountId: string,
        input: { enabled: boolean; knowledge: string; handoffTagId: string | null; outsideHoursOnly: boolean },
    ): Promise<ApiResponse<AutoReplySettings>> => (await axiosClient.put(`${base(accountId)}/ai`, input)).data,
    /** AI 要想幾秒，等久一點 */
    testAi: async (accountId: string, question: string): Promise<ApiResponse<AiTestResult>> =>
        (await axiosClient.post(`${base(accountId)}/ai/test`, { question }, { timeout: 60000 })).data,
    rules: async (accountId: string): Promise<ApiResponse<AutoReplyRule[]>> => (await axiosClient.get(`${base(accountId)}/rules`)).data,
    createRule: async (accountId: string, input: SaveRuleInput): Promise<ApiResponse<AutoReplyRule>> =>
        (await axiosClient.post(`${base(accountId)}/rules`, input)).data,
    updateRule: async (accountId: string, id: string, input: SaveRuleInput): Promise<ApiResponse<AutoReplyRule>> =>
        (await axiosClient.put(`${base(accountId)}/rules/${id}`, input)).data,
    deleteRule: async (accountId: string, id: string): Promise<ApiResponse<null>> => (await axiosClient.delete(`${base(accountId)}/rules/${id}`)).data,
    reorder: async (accountId: string, ruleIds: string[]): Promise<ApiResponse<AutoReplyRule[]>> =>
        (await axiosClient.put(`${base(accountId)}/rules/order`, { ruleIds })).data,
    logs: async (accountId: string, kind: AutoReplyKind | null, page: number, pageSize = 20): Promise<ApiResponse<PagedResult<AutoReplyLog>>> =>
        (await axiosClient.get(`${base(accountId)}/logs`, { params: { kind: kind ?? undefined, page, pageSize } })).data,
};

export const autoReplyKeys = {
    all: (accountId: string) => ['auto-reply', accountId],
    settings: (accountId: string) => ['auto-reply', accountId, 'settings'],
    rules: (accountId: string) => ['auto-reply', accountId, 'rules'],
    logs: (accountId: string, kind: AutoReplyKind | null, page: number) => ['auto-reply', accountId, 'logs', kind, page],
};

export const useAutoReplySettings = (accountId: string) =>
    useQuery({
        queryKey: autoReplyKeys.settings(accountId),
        queryFn: () => autoReplyAPI.get(accountId),
        select: (r) => r.data,
        enabled: !!accountId,
    });

export const useAutoReplyRules = (accountId: string) =>
    useQuery({
        queryKey: autoReplyKeys.rules(accountId),
        queryFn: () => autoReplyAPI.rules(accountId),
        select: (r) => r.data ?? [],
        enabled: !!accountId,
    });

/** AI 還在排隊、想的時候每 2 秒更新，畫面上的狀態才會自己變 */
export const useAutoReplyLogs = (accountId: string, kind: AutoReplyKind | null, page: number) =>
    useQuery({
        queryKey: autoReplyKeys.logs(accountId, kind, page),
        queryFn: () => autoReplyAPI.logs(accountId, kind, page),
        select: (r) => r.data,
        enabled: !!accountId,
        placeholderData: keepPreviousData,
        refetchInterval: (q) => (q.state.data?.data?.items.some((l) => l.status === 'Pending' || l.status === 'Running') ? 2000 : false),
    });

export const useAutoReplyActions = (accountId: string) => {
    const qc = useQueryClient();
    const setSettings = (r: ApiResponse<AutoReplySettings>) => {
        if (r.data) qc.setQueryData(autoReplyKeys.settings(accountId), r);
    };
    const refreshRules = () => qc.invalidateQueries({ queryKey: autoReplyKeys.rules(accountId) });
    return {
        saveWelcome: useMutation({
            mutationFn: (input: { enabled: boolean; messages: MessageItem[] }) => autoReplyAPI.saveWelcome(accountId, input),
            onSuccess: setSettings,
        }),
        saveAway: useMutation({
            mutationFn: (input: { enabled: boolean; messages: MessageItem[]; hours: BusinessHours }) => autoReplyAPI.saveAway(accountId, input),
            onSuccess: setSettings,
        }),
        saveAi: useMutation({
            mutationFn: (input: { enabled: boolean; knowledge: string; handoffTagId: string | null; outsideHoursOnly: boolean }) =>
                autoReplyAPI.saveAi(accountId, input),
            onSuccess: setSettings,
        }),
        testAi: useMutation({
            mutationFn: (question: string) => autoReplyAPI.testAi(accountId, question),
            onSettled: () => qc.invalidateQueries({ queryKey: autoReplyKeys.all(accountId) }),
        }),
        saveRule: useMutation({
            mutationFn: ({ id, input }: { id?: string; input: SaveRuleInput }) =>
                id ? autoReplyAPI.updateRule(accountId, id, input) : autoReplyAPI.createRule(accountId, input),
            onSuccess: refreshRules,
        }),
        deleteRule: useMutation({ mutationFn: (id: string) => autoReplyAPI.deleteRule(accountId, id), onSuccess: refreshRules }),
        reorder: useMutation({
            mutationFn: (ruleIds: string[]) => autoReplyAPI.reorder(accountId, ruleIds),
            onSuccess: (r) => {
                if (r.data) qc.setQueryData(autoReplyKeys.rules(accountId), r);
            },
        }),
    };
};
