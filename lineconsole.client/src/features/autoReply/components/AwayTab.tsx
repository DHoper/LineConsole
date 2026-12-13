import { Button, Card, Flex, Switch, Tag } from 'antd';
import { useState } from 'react';

import { type MessageItem, newMessage } from '@/features/broadcasts/api/broadcastsAPI';
import LinePreview from '@/features/broadcasts/components/LinePreview';
import { toast } from '@/libs/ui/toast';

import { type AutoReplySettings, type BusinessHours, useAutoReplyActions } from '../api/autoReplyAPI';
import { toSaved } from './businessHours';
import BusinessHoursEditor from './BusinessHoursEditor';
import MessageList from './MessageList';

interface Props {
    accountId: string;
    accountName: string;
    settings: AutoReplySettings;
}

/** 營業時間＋休息時間的自動回覆（AI 客服也會用營業時間回答客人） */
export default function AwayTab({ accountId, accountName, settings }: Props) {
    const [enabled, setEnabled] = useState(settings.awayEnabled);
    const [hours, setHours] = useState<BusinessHours>(settings.hours);
    const [messages, setMessages] = useState<MessageItem[]>(
        settings.awayMessages.length ? settings.awayMessages : [{ ...newMessage('text'), text: '謝謝你的訊息！現在是休息時間，開店後會盡快回覆你 🙏' }],
    );
    const { saveAway } = useAutoReplyActions(accountId);

    const save = () =>
        saveAway.mutate({ enabled, messages, hours: toSaved(hours) }, { onSuccess: () => toast.success('已儲存營業時間和休息時間的回覆') });

    return (
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-[minmax(0,1fr)_320px] md:gap-6">
            <div className="min-w-0 space-y-4">
                <Card title="營業時間" extra={<Tag color={settings.openNow ? 'green' : 'default'}>現在{settings.openNow ? '營業中' : '休息中'}</Tag>}>
                    <p className="mb-4 text-sm text-gray-500">目前設定：{settings.hoursSummary}（台灣時間）。AI 客服回答「幾點開」也會用這裡的時間。</p>
                    <BusinessHoursEditor value={hours} onChange={setHours} />
                </Card>

                <Card
                    title={<label htmlFor="away-enabled">休息時間自動回覆</label>}
                    extra={
                        <Flex align="center" gap={8}>
                            <span className="text-sm text-gray-500">{enabled ? '開啟' : '關閉'}</span>
                            <Switch id="away-enabled" checked={enabled} onChange={setEnabled} />
                        </Flex>
                    }
                >
                    <p className="mb-4 text-sm text-gray-500">
                        休息時間有人傳訊息、而且沒有關鍵字回覆或 AI 回答時，傳這些訊息讓客人知道你看到了。同一位客人 3 小時內只回一次，不會一直洗版。
                    </p>
                    <MessageList accountId={accountId} value={messages} onChange={setMessages} />
                </Card>

                <Flex justify="end">
                    <Button type="primary" autoInsertSpace={false} onClick={save} loading={saveAway.isPending}>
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
