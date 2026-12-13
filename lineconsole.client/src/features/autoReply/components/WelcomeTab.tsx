import { Loader2 } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Label } from '@/components/ui/label';
import { Switch } from '@/components/ui/switch';
import { type MessageItem, newMessage } from '@/features/broadcasts/api/broadcastsAPI';
import LinePreview from '@/features/broadcasts/components/LinePreview';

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
        <div className="grid gap-6 lg:grid-cols-[1fr_320px]">
            <div className="space-y-4">
                <Card>
                    <CardHeader className="flex flex-row items-start justify-between gap-4">
                        <div className="space-y-1.5">
                            <CardTitle className="text-base">
                                <Label htmlFor="welcome-enabled">加入好友時自動傳</Label>
                            </CardTitle>
                            <CardDescription>有人加你好友、或解除封鎖時，馬上收到這些訊息。不算 LINE 的訊息則數。</CardDescription>
                        </div>
                        <Switch id="welcome-enabled" checked={enabled} onCheckedChange={setEnabled} />
                    </CardHeader>
                    <CardContent>
                        <MessageList accountId={accountId} value={messages} onChange={setMessages} />
                    </CardContent>
                </Card>
                <div className="flex justify-end">
                    <Button onClick={save} disabled={saveWelcome.isPending}>
                        {saveWelcome.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                        儲存
                    </Button>
                </div>
            </div>
            <div className="lg:sticky lg:top-6 self-start space-y-2">
                <p className="text-sm font-medium">預覽</p>
                <LinePreview accountName={accountName} messages={messages} />
            </div>
        </div>
    );
}
