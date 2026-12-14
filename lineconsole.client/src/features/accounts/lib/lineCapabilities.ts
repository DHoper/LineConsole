import type { MessageQuota } from '@/features/broadcasts/api/broadcastsAPI';

import type { LinePlan, OfficialAccount } from '../api/accountsAPI';

/** LINE 後台網址 */
export const LINE_LINKS = {
    manager: 'https://manager.line.biz/',
    developers: 'https://developers.line.biz/console/',
    plans: 'https://tw.linebiz.com/service/account-solutions/line-official-account/',
} as const;

export const PLAN_LABELS: Record<LinePlan, string> = {
    Unknown: '還沒選',
    Light: '輕用量（免費）',
    Standard: '中用量',
    Pro: '高用量',
};

export const PLAN_DETAILS: Record<Exclude<LinePlan, 'Unknown'>, string> = {
    Light: '免費，每月 200 則，用完不能加購',
    Standard: '每月 3,000 則，用完可以加購',
    Pro: '每月 6,000 則，用完可以加購',
};

/** 從 LINE 回的每月上限猜方案（200 則＝輕用量），猜不到就 null */
export function guessPlan(quota: MessageQuota | undefined | null): LinePlan | null {
    if (!quota?.available || quota.limit == null) return null;
    if (quota.limit <= 200) return 'Light';
    if (quota.limit <= 3000) return 'Standard';
    return 'Pro';
}

/** 這個功能會不會花到 LINE 的錢 */
export type LineCost = 'line' | 'free' | 'ai';

/** ok＝可以用；warn＝可以用但有地方要注意；locked＝要先到 LINE 那邊開通或設定 */
export type FeatureState = 'ok' | 'warn' | 'locked';

export type FeatureKey = 'richMenu' | 'tags' | 'broadcast' | 'personalLinks' | 'autoReply' | 'welcome' | 'ai' | 'importFriends';

export interface FeatureStatus {
    key: FeatureKey;
    name: string;
    path: string;
    cost: LineCost;
    state: FeatureState;
    /** 一句話說明現在的狀況 */
    reason: string;
    /** 要解鎖、改善要做的事（在 LINE 那邊或我們這邊） */
    fix?: string;
    /** 要去哪裡做 */
    fixLink?: { label: string; href: string };
    /** 畫面上給的按鈕：重新向 LINE 檢查／重新設定 Webhook／勾選已關掉 LINE 自動回應 */
    action?: 'recheck' | 'webhook' | 'confirmLineReplyOff';
}

export interface CapabilityInput {
    account: OfficialAccount;
    quota?: MessageQuota | null;
}

function webhookFix(account: OfficialAccount): Pick<FeatureStatus, 'fix' | 'fixLink' | 'action'> {
    return {
        action: 'webhook',
        fix:
            account.webhookStatus === 'Configured'
                ? undefined
                : '先按「重新設定 Webhook」；還是不行，就到 LINE Official Account Manager →「設定」→「回應設定」打開 Webhook。',
        fixLink: { label: '打開 LINE 官方帳號後台', href: LINE_LINKS.manager },
    };
}

/** 一則訊息的錢從哪裡扣、方案用完會怎樣 */
export function isLightPlan(account: OfficialAccount, quota?: MessageQuota | null) {
    return account.plan === 'Light' || (account.plan === 'Unknown' && guessPlan(quota) === 'Light');
}

export function quotaState(account: OfficialAccount, quota?: MessageQuota | null): Pick<FeatureStatus, 'state' | 'reason' | 'fix' | 'fixLink'> {
    const light = isLightPlan(account, quota);
    if (!quota?.available || quota.limit == null || quota.remaining == null)
        return { state: 'ok', reason: '每發給 1 個人算 1 則，會扣 LINE 每月的則數。' };
    if (quota.remaining <= 0)
        return light
            ? {
                state: 'locked',
                reason: `本月 ${quota.limit.toLocaleString()} 則已經用完。輕用量不能加購，下個月 1 號會重新計算。`,
                fix: '急著發的話，到 LINE 官方帳號後台升級成中用量（每月 3,000 則）。',
                fixLink: { label: '到 LINE 後台升級方案', href: LINE_LINKS.manager },
            }
            : {
                state: 'locked',
                reason: `本月可以發的 ${quota.limit.toLocaleString()} 則已經用完（含你在 LINE 設的加購上限），再發會失敗。`,
                fix: '到 LINE 官方帳號後台調高加購上限（加購另外收費），或等下個月 1 號重新計算。',
                fixLink: { label: '打開 LINE 官方帳號後台', href: LINE_LINKS.manager },
            };
    if (quota.remaining / quota.limit < 0.1)
        return {
            state: 'warn',
            reason: `本月只剩 ${quota.remaining.toLocaleString()} 則${light ? '，輕用量用完就不能再發' : ''}。`,
            fix: light ? '先縮小發送對象（用分眾），或到 LINE 後台升級中用量。' : '先縮小發送對象（用分眾），或到 LINE 後台調高加購上限。',
            fixLink: { label: light ? '到 LINE 後台升級方案' : '打開 LINE 官方帳號後台', href: LINE_LINKS.manager },
        };
    return { state: 'ok', reason: `本月還剩 ${quota.remaining.toLocaleString()} 則（共 ${quota.limit.toLocaleString()} 則）。每發給 1 個人算 1 則。` };
}

/** 依照官方帳號在 LINE 的狀態，算出每個功能能不能用、要不要錢、被鎖的原因 */
export function featureStatuses({ account, quota }: CapabilityInput): FeatureStatus[] {
    const webhookOk = account.webhookStatus === 'Configured';
    const lineReplyOff = account.lineAutoReplyOffConfirmed;
    const webhookLocked: Pick<FeatureStatus, 'state' | 'reason'> = {
        state: 'locked',
        reason: 'Webhook 還沒連上，LINE 不會把好友傳的訊息轉給我們，所以沒辦法自動回。',
    };
    const lineReplyWarn: Pick<FeatureStatus, 'state' | 'reason' | 'fix' | 'fixLink' | 'action'> = {
        action: 'confirmLineReplyOff',
        state: 'warn',
        reason: '還沒確認關掉 LINE 自己的自動回應／歡迎訊息，好友可能會同時收到兩份回覆。',
        fix: '到 LINE 官方帳號後台 →「設定」→「回應設定」，把「自動回應訊息」「加入好友的歡迎訊息」關掉，再回來按「我已經關掉了」。',
        fixLink: { label: '打開 LINE 官方帳號後台', href: LINE_LINKS.manager },
    };
    const replyFeature = (key: FeatureKey, name: string, path: string, cost: LineCost, okReason: string): FeatureStatus => ({
        key,
        name,
        path,
        cost,
        ...(!webhookOk ? { ...webhookLocked, ...webhookFix(account) } : !lineReplyOff ? lineReplyWarn : { state: 'ok', reason: okReason }),
    });
    const quotaInfo = quotaState(account, quota);

    return [
        {
            key: 'richMenu',
            name: '圖文選單、分眾選單',
            path: '/rich-menu',
            cost: 'free',
            state: 'ok',
            reason: '所有方案都能用，不扣 LINE 則數。',
        },
        {
            key: 'tags',
            name: '好友名單、標籤、分眾',
            path: '/friends',
            cost: 'free',
            ...(webhookOk
                ? { state: 'ok' as const, reason: '新好友加入、傳訊息會自動進名單。不扣 LINE 則數。' }
                : { state: 'warn' as const, reason: 'Webhook 還沒連上，新加入的好友不會自動進名單。', ...webhookFix(account) }),
        },
        {
            key: 'importFriends',
            name: '匯入綁定前的舊好友',
            path: '/accounts',
            cost: 'free',
            ...(account.followersApiAvailable === false
                ? {
                    state: 'locked' as const,
                    reason: 'LINE 只讓「認證帳號」（藍色或綠色盾牌）讀取舊好友名單。沒認證也沒關係：好友之後傳訊息、點選單就會自動進名單。',
                    fix: '想匯入的話，在 LINE 官方帳號後台的「設定」→ 帳號設定裡申請認證帳號（免費，LINE 要審核幾天），通過後回來按「重新向 LINE 檢查」。',
                    fixLink: { label: '打開 LINE 官方帳號後台', href: LINE_LINKS.manager },
                    action: 'recheck' as const,
                }
                : account.followersApiAvailable == null
                    ? { state: 'warn' as const, reason: '還沒向 LINE 確認是不是認證帳號，按「重新向 LINE 檢查」看看。', action: 'recheck' as const }
                    : { state: 'ok' as const, reason: '是認證帳號，可以把綁定前的好友一次抓進來。' }),
        },
        { key: 'broadcast', name: '推播訊息（含測試發送）', path: '/broadcasts', cost: 'line', ...quotaInfo },
        {
            key: 'personalLinks',
            name: '推播連結「知道誰點了」',
            path: '/broadcasts',
            cost: 'line',
            ...(quotaInfo.state === 'locked'
                ? quotaInfo
                : { state: quotaInfo.state, reason: '每個人收到專屬連結，一樣是發給 1 人算 1 則。' + (quotaInfo.state === 'warn' ? quotaInfo.reason : '') }),
        },
        replyFeature('welcome', '歡迎訊息', '/auto-reply', 'free', '加好友時馬上回，不扣 LINE 則數。'),
        replyFeature('autoReply', '關鍵字回覆、營業時間外回覆', '/auto-reply', 'free', '好友傳訊息時馬上回，不扣 LINE 則數。'),
        replyFeature('ai', 'AI 客服', '/auto-reply?tab=ai', 'ai', '不扣 LINE 則數，用的是 LineConsole 的 AI 次數。'),
    ];
}

/** 會擋住主要功能的問題（顯示在每一頁上方） */
export function blockingIssues({ account, quota }: CapabilityInput): string[] {
    const issues: string[] = [];
    if (account.webhookStatus !== 'Configured') issues.push('Webhook 還沒連上：自動回覆、歡迎訊息暫時不會動，新好友也不會自動進名單');
    else if (!account.lineAutoReplyOffConfirmed) issues.push('還沒確認關掉 LINE 自己的自動回應：好友可能收到兩份回覆');
    const q = quotaState(account, quota);
    if (q.state === 'locked') issues.push(q.reason);
    return issues;
}
