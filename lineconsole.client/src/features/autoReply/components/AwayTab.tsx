import { Loader2 } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';

import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Label } from '@/components/ui/label';
import { Switch } from '@/components/ui/switch';
import { type MessageItem, newMessage } from '@/features/broadcasts/api/broadcastsAPI';
import LinePreview from '@/features/broadcasts/components/LinePreview';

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
        <div className="grid gap-6 lg:grid-cols-[1fr_320px]">
            <div className="space-y-4">
                <Card>
                    <CardHeader>
                        <div className="flex flex-wrap items-center gap-2">
                            <CardTitle className="text-base">營業時間</CardTitle>
                            <Badge variant="outline" className={settings.openNow ? 'border-green-300 text-green-700 dark:text-green-300' : ''}>
                                現在{settings.openNow ? '營業中' : '休息中'}
                            </Badge>
                        </div>
                        <CardDescription>目前設定：{settings.hoursSummary}（台灣時間）。AI 客服回答「幾點開」也會用這裡的時間。</CardDescription>
                    </CardHeader>
                    <CardContent>
                        <BusinessHoursEditor value={hours} onChange={setHours} />
                    </CardContent>
                </Card>

                <Card>
                    <CardHeader className="flex flex-row items-start justify-between gap-4">
                        <div className="space-y-1.5">
                            <CardTitle className="text-base">
                                <Label htmlFor="away-enabled">休息時間自動回覆</Label>
                            </CardTitle>
                            <CardDescription>
                                休息時間有人傳訊息、而且沒有關鍵字回覆或 AI 回答時，傳這些訊息讓客人知道你看到了。同一位客人 3 小時內只回一次，不會一直洗版。
                            </CardDescription>
                        </div>
                        <Switch id="away-enabled" checked={enabled} onCheckedChange={setEnabled} />
                    </CardHeader>
                    <CardContent>
                        <MessageList accountId={accountId} value={messages} onChange={setMessages} />
                    </CardContent>
                </Card>

                <div className="flex justify-end">
                    <Button onClick={save} disabled={saveAway.isPending}>
                        {saveAway.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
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
