import { Button, Card, Flex, Switch } from 'antd';
import { useState } from 'react';

import { type MessageItem, newMessage } from '@/features/broadcasts/api/broadcastsAPI';
import LinePreview from '@/features/broadcasts/components/LinePreview';
import { toast } from '@/libs/ui/toast';

import { type AutoReplySettings, useAutoReplyActions } from '../api/autoReplyAPI';
import MessageList from './MessageList';

interface Props {
    accountId: string;
    accountName: string;
    settings: AutoReplySettings;
}

/** 歡迎訊息：有人加好友（或解除封鎖）時自動傳 */
export default function WelcomeTab({ accountId, accountName, settings }: Props) {
    const [enabled, setEnabled] = useState(settings.welcomeEnabled);
    const [messages, setMessages] = useState<MessageItem[]>(
        settings.welcomeMessages.length ? settings.welcomeMessages : [{ ...newMessage('text'), text: '{name} 你好，謝謝你加入好友！' }],
    );
    const { saveWelcome } = useAutoReplyActions(accountId);

    const save = () =>
        saveWelcome.mutate({ enabled, messages }, { onSuccess: () => toast.success(enabled ? '已儲存，新朋友加入時會收到這些訊息' : '已儲存（目前關閉）') });

    return (
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-[minmax(0,1fr)_320px] md:gap-6">
            <div className="min-w-0 space-y-4">
                <Card
                    title={<label htmlFor="welcome-enabled">加入好友時自動傳</label>}
                    extra={
                        <Flex align="center" gap={8}>
                            <span className="text-sm text-gray-500">{enabled ? '開啟' : '關閉'}</span>
                            <Switch id="welcome-enabled" checked={enabled} onChange={setEnabled} />
                        </Flex>
                    }
                >
                    <p className="mb-4 text-sm text-gray-500">有人加你好友、或解除封鎖時，馬上收到這些訊息。不算 LINE 的訊息則數。</p>
                    <MessageList accountId={accountId} value={messages} onChange={setMessages} />
                </Card>
                <Flex justify="end">
                    <Button type="primary" autoInsertSpace={false} onClick={save} loading={saveWelcome.isPending}>
                        儲存
                    </Button>
                </Flex>
            </div>
            <Card title="預覽" size="small" className="self-start lg:sticky lg:top-6">
                <LinePreview accountName={accountName} messages={messages} />
            </Card>
        </div>
    );
}
