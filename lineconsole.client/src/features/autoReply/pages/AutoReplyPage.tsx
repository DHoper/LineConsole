import { useQueryClient } from '@tanstack/react-query';
import { Button, Card, Flex, Input, Spin, Tabs } from 'antd';
import { FlaskConical, Send } from 'lucide-react';
import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';

import Page from '@/components/Page';
import { FeatureNotice, LineCostTag } from '@/features/accounts/components/LineFeature';
import { useFeatureStatus } from '@/features/accounts/lib/useLineFeatures';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { useSimulateWebhook } from '@/features/friends/api/friendsAPI';
import { useSystemInfo } from '@/features/system/api/systemAPI';
import NoAccount from '@/features/tags/components/NoAccount';
import { toast } from '@/libs/ui/toast';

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
    const status = useFeatureStatus(tab === 'ai' ? 'ai' : tab === 'welcome' ? 'welcome' : 'autoReply');

    if (!account) return <NoAccount title="自動回覆" />;
    const accountName = account.channelName;

    const panel = (key: TabKey) => {
        if (isLoading || !settings)
            return (
                <div className="flex justify-center py-16">
                    <Spin size="large" />
                </div>
            );
        // 換帳號、或別人改過設定時，表單重新帶入
        switch (key) {
        case 'welcome':
            return <WelcomeTab key={`${accountId}-${settings.updatedAt}`} accountId={accountId} accountName={accountName} settings={settings} />;
        case 'keywords':
            return <RulesTab key={accountId} accountId={accountId} accountName={accountName} />;
        case 'ai':
            return <AiTab key={`${accountId}-${settings.updatedAt}`} accountId={accountId} settings={settings} />;
        case 'away':
            return <AwayTab key={`${accountId}-${settings.updatedAt}`} accountId={accountId} accountName={accountName} settings={settings} />;
        case 'logs':
            return <LogsTab key={accountId} accountId={accountId} handoffTagId={settings.aiHandoffTagId} />;
        }
    };

    return (
        <Page
            title="自動回覆"
            width="wide"
            description="客人加好友或傳訊息時自動回覆，不算 LINE 的訊息則數。先看關鍵字，對不到再交給 AI 客服，都沒有的話休息時間回一句「我們休息中」。每則訊息只會回一次。"
        >
            <Flex wrap gap={8} align="center">
                <LineCostTag cost="free" />
                {tab === 'ai' && <LineCostTag cost="ai" />}
            </Flex>
            <FeatureNotice status={status} />

            {system?.mode === 'Demo' && <DemoTryBox accountId={accountId} onSent={() => setParams({ tab: 'logs' })} />}

            <Tabs
                activeKey={tab}
                onChange={(key) => setParams({ tab: key }, { replace: true })}
                destroyOnHidden
                className="min-w-0"
                items={TABS.map((t) => ({ key: t.key, label: t.label, children: tab === t.key ? panel(t.key) : null }))}
            />
        </Page>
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
        <Card
            size="small"
            title={
                <span className="inline-flex items-center gap-2">
                    <FlaskConical size={16} className="text-amber-600" />
                    試試看：扮演客人傳一句話
                </span>
            }
        >
            <form onSubmit={send}>
                <Flex gap={8}>
                    <Input
                        aria-label="模擬客人傳的訊息"
                        className="flex-1 min-w-0"
                        maxLength={500}
                        placeholder="例如：菜單、可以帶狗狗嗎？、我想客訴"
                        value={text}
                        onChange={(e) => setText(e.target.value)}
                    />
                    <Button type="primary" htmlType="submit" icon={<Send size={16} />} loading={simulate.isPending} disabled={!text.trim()}>
                        送出
                    </Button>
                </Flex>
                <p className="mt-2 text-xs text-gray-500">送出後會切到「回覆紀錄」，看看自動回覆怎麼回（只有展示模式有這個）。</p>
            </form>
        </Card>
    );
}
