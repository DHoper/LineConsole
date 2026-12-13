import { useQueryClient } from '@tanstack/react-query';
import { FlaskConical, Info, Loader2, Send } from 'lucide-react';
import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { useSimulateWebhook } from '@/features/friends/api/friendsAPI';
import { useSystemInfo } from '@/features/system/api/systemAPI';
import NoAccount from '@/features/tags/components/NoAccount';
import { cn } from '@/libs/ui/utils';

import { autoReplyKeys, useAutoReplySettings } from '../api/autoReplyAPI';
import AiTab from '../components/AiTab';
import AwayTab from '../components/AwayTab';
import LogsTab from '../components/LogsTab';
import RulesTab from '../components/RulesTab';
import WelcomeTab from '../components/WelcomeTab';

const TABS = [
    { key: 'welcome', label: '歡迎訊息' },
    { key: 'keywords', label: '關鍵字回覆' },
    { key: 'ai', label: 'AI 客服' },
    { key: 'away', label: '營業時間外' },
    { key: 'logs', label: '回覆紀錄' },
] as const;
type TabKey = (typeof TABS)[number]['key'];

/**
 * 自動回覆：客人傳訊息或加好友時，自動回覆（用 LINE 的「回覆」，不算訊息則數）。
 * 誰來回：關鍵字回覆 → AI 客服 → 休息時間的回覆，只會回一次。
 */
export default function AutoReplyPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const { data: settings, isLoading } = useAutoReplySettings(accountId);
    const { data: system } = useSystemInfo();
    const [params, setParams] = useSearchParams();
    const tab: TabKey = TABS.some((t) => t.key === params.get('tab')) ? (params.get('tab') as TabKey) : 'welcome';

    if (!account) return <NoAccount title="自動回覆" />;
    const accountName = account.channelName;

    return (
        <div className="p-6 space-y-5 max-w-6xl mx-auto">
            <div>
                <h1 className="text-2xl font-bold">自動回覆</h1>
                <p className="text-sm text-muted-foreground mt-1">
                    客人加好友或傳訊息時自動回覆，不算 LINE 的訊息則數。先看關鍵字，對不到再交給 AI 客服，都沒有的話休息時間回一句「我們休息中」。每則訊息只會回一次。
                </p>
            </div>

            <div className="flex gap-2 rounded-md border bg-muted/40 p-3 text-sm">
                <Info className="h-4 w-4 mt-0.5 shrink-0 text-muted-foreground" />
                <p>
                    如果在 LINE 官方帳號後台（LINE Official Account Manager）也開了「自動回應訊息」或「加入好友的歡迎訊息」，請把那邊關掉，不然客人會收到兩次。
                </p>
            </div>

            {system?.mode === 'Demo' && <DemoTryBox accountId={accountId} onSent={() => setParams({ tab: 'logs' })} />}

            <div role="tablist" aria-label="自動回覆設定" className="flex gap-1 overflow-x-auto border-b">
                {TABS.map((t) => (
                    <button
                        key={t.key}
                        role="tab"
                        type="button"
                        aria-selected={tab === t.key}
                        onClick={() => setParams({ tab: t.key }, { replace: true })}
                        className={cn(
                            'whitespace-nowrap border-b-2 px-3 py-2 text-sm font-medium -mb-px transition-colors',
                            tab === t.key ? 'border-primary text-foreground' : 'border-transparent text-muted-foreground hover:text-foreground',
                        )}
                    >
                        {t.label}
                    </button>
                ))}
            </div>

            {isLoading || !settings ? (
                <div className="flex justify-center py-16 text-muted-foreground">
                    <Loader2 className="h-6 w-6 animate-spin" />
                </div>
            ) : (
                <div role="tabpanel">
                    {/* 換帳號、或別人改過設定時，表單重新帶入 */}
                    {tab === 'welcome' && <WelcomeTab key={`${accountId}-${settings.updatedAt}`} accountId={accountId} accountName={accountName} settings={settings} />}
                    {tab === 'keywords' && <RulesTab key={accountId} accountId={accountId} accountName={accountName} />}
                    {tab === 'ai' && <AiTab key={`${accountId}-${settings.updatedAt}`} accountId={accountId} settings={settings} />}
                    {tab === 'away' && <AwayTab key={`${accountId}-${settings.updatedAt}`} accountId={accountId} accountName={accountName} settings={settings} />}
                    {tab === 'logs' && <LogsTab key={accountId} accountId={accountId} handoffTagId={settings.aiHandoffTagId} />}
                </div>
            )}
        </div>
    );
}

/** 展示模式：扮演客人傳一句話，馬上看自動回覆怎麼回 */
function DemoTryBox({ accountId, onSent }: { accountId: string; onSent: () => void }) {
    const [text, setText] = useState('');
    const simulate = useSimulateWebhook(accountId);
    const qc = useQueryClient();

    const send = (e: React.FormEvent) => {
        e.preventDefault();
        const value = text.trim();
        if (!value) return;
        simulate.mutate(
            { kind: 'message', value },
            {
                onSuccess: () => {
                    toast.success('已模擬一位好友傳出這句話，看看下面的回覆紀錄');
                    setText('');
                    onSent();
                    // 事件是背景處理的：隔一下再重抓紀錄和次數
                    const refresh = () => qc.invalidateQueries({ queryKey: autoReplyKeys.all(accountId) });
                    setTimeout(refresh, 800);
                    setTimeout(refresh, 2500);
                },
            },
        );
    };

    return (
        <form onSubmit={send} className="flex flex-wrap items-center gap-2 rounded-md border border-amber-200 bg-amber-50 p-3 dark:bg-amber-950/40">
            <FlaskConical className="h-4 w-4 text-amber-700 shrink-0" />
            <span className="text-sm text-amber-900 dark:text-amber-100">試試看：扮演客人傳一句話</span>
            <Input
                aria-label="模擬客人傳的訊息"
                className="h-8 flex-1 min-w-48 bg-background"
                maxLength={500}
                placeholder="例如：菜單、可以帶狗狗嗎？、我想客訴"
                value={text}
                onChange={(e) => setText(e.target.value)}
            />
            <Button type="submit" size="sm" disabled={simulate.isPending || !text.trim()}>
                {simulate.isPending ? <Loader2 className="h-4 w-4 animate-spin" /> : <Send className="h-4 w-4" />}
                送出
            </Button>
        </form>
    );
}
