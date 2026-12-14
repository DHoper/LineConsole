import { useMessageQuota } from '@/features/broadcasts/api/broadcastsAPI';

import { useCurrentAccount } from '../stores/currentAccount';
import { blockingIssues, type FeatureKey, type FeatureStatus, featureStatuses } from './lineCapabilities';

/** 目前官方帳號某個功能的狀態（沒有帳號時是 null） */
export function useFeatureStatus(key: FeatureKey): FeatureStatus | null {
    const account = useCurrentAccount();
    const { data: quota } = useMessageQuota(account?.id ?? '');
    if (!account) return null;
    return featureStatuses({ account, quota }).find((f) => f.key === key) ?? null;
}

/** 目前官方帳號會擋住主要功能的問題 */
export function useBlockingIssues(): string[] {
    const account = useCurrentAccount();
    const { data: quota } = useMessageQuota(account?.id ?? '');
    return account ? blockingIssues({ account, quota }) : [];
}
