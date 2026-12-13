import { AlertTriangle, Loader2 } from 'lucide-react';
import { useState } from 'react';

import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { formatNumber } from '@/features/friends/utils/format';

import { type AudienceEstimate, type MessageQuota } from '../api/broadcastsAPI';
import { defaultScheduleValue, toLocalInput } from './broadcastText';

interface SendDialogProps {
    open: boolean;
    audienceLabel: string;
    estimate: AudienceEstimate | undefined;
    quota: MessageQuota | undefined;
    pending: boolean;
    onCancel: () => void;
    /** scheduledAt：ISO（UTC）；null＝立即發送 */
    onConfirm: (scheduledAt: string | null) => void;
}

/** 發送前最後確認：發給誰、多少人、會用掉多少則、剩下多少；選立即或預約 */
export default function SendDialog({ open, audienceLabel, estimate, quota, pending, onCancel, onConfirm }: SendDialogProps) {
    const [mode, setMode] = useState<'now' | 'later'>('now');
    const [when, setWhen] = useState(defaultScheduleValue);
    const count = estimate?.count ?? 0;
    const short = quota?.remaining != null && count > quota.remaining;
    const whenDate = new Date(when);
    const invalidWhen = mode === 'later' && (Number.isNaN(whenDate.getTime()) || whenDate.getTime() <= Date.now());

    return (
        <Dialog open={open} onOpenChange={(o) => !o && onCancel()}>
            <DialogContent className="max-w-md">
                <DialogHeader>
                    <DialogTitle>確定要發送嗎？</DialogTitle>
                    <DialogDescription>發出去之後就收不回來了（LINE 不能收回推播）。</DialogDescription>
                </DialogHeader>

                <div className="rounded-md bg-muted/60 p-3 text-sm space-y-1">
                    <p>
                        發給：<span className="font-medium">{audienceLabel}</span>
                    </p>
                    <p>
                        人數：{estimate ? <span className="font-medium">{estimate.approximate ? '約 ' : ''}{formatNumber(count)} 位</span> : '計算中…'}
                    </p>
                    <p className="text-muted-foreground">
                        會用掉約 {formatNumber(count)} 則（LINE 依收到的人數算，一次最多 5 段內容）
                        {quota?.available && quota.remaining != null && `，本月還剩 ${formatNumber(quota.remaining)} 則`}
                    </p>
                </div>

                {short && (
                    <div className="flex gap-2 rounded-md border border-amber-300 bg-amber-50 p-3 text-sm text-amber-900 dark:bg-amber-950 dark:text-amber-100">
                        <AlertTriangle className="h-4 w-4 shrink-0 mt-0.5" />
                        <p>本月剩下的則數不夠，超過的部分會發送失敗。可以先縮小對象，或到 LINE 官方帳號後台升級方案。</p>
                    </div>
                )}
                {count === 0 && estimate && (
                    <p className="text-sm text-destructive">目前沒有符合的好友，發送時如果還是沒有人，這則推播會標成失敗。</p>
                )}

                <div className="space-y-2" role="radiogroup" aria-label="什麼時候發">
                    <label className="flex items-center gap-2 text-sm cursor-pointer">
                        <input type="radio" name="when" checked={mode === 'now'} onChange={() => setMode('now')} />
                        立即發送
                    </label>
                    <label className="flex items-center gap-2 text-sm cursor-pointer">
                        <input type="radio" name="when" checked={mode === 'later'} onChange={() => setMode('later')} />
                        預約時間
                    </label>
                    {mode === 'later' && (
                        <div className="pl-6 space-y-1">
                            <Label htmlFor="schedule-at" className="sr-only">
                                預約時間
                            </Label>
                            <Input
                                id="schedule-at"
                                type="datetime-local"
                                value={when}
                                min={toLocalInput(new Date())}
                                onChange={(e) => setWhen(e.target.value)}
                            />
                            <p className="text-xs text-muted-foreground">時間是你電腦的時區。預約後要修改內容，請先取消預約。</p>
                        </div>
                    )}
                </div>

                <div className="flex justify-end gap-2">
                    <Button variant="outline" onClick={onCancel}>
                        再想想
                    </Button>
                    <Button disabled={pending || invalidWhen} onClick={() => onConfirm(mode === 'now' ? null : whenDate.toISOString())}>
                        {pending && <Loader2 className="h-4 w-4 animate-spin" />}
                        {mode === 'now' ? '確定發送' : '確定預約'}
                    </Button>
                </div>
            </DialogContent>
        </Dialog>
    );
}
