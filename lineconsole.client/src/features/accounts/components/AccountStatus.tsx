import { AlertTriangle, CheckCircle2, Copy, Loader2, RefreshCw, Users } from 'lucide-react';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';

import { type OfficialAccount, useConfigureWebhook, useImportStatus, useStartImport } from '../api/accountsAPI';

/** Webhook 狀態：LINE 會不會把「加好友、傳訊息」通知我們（好友名單、自動回覆都靠它） */
export function WebhookStatus({ account, canManage }: { account: OfficialAccount; canManage: boolean }) {
    const configure = useConfigureWebhook();
    const ok = account.webhookStatus === 'Configured';

    const copy = async () => {
        await navigator.clipboard.writeText(account.webhookUrl);
        toast.success('已複製 Webhook 網址');
    };

    return (
        <div className={`rounded-md border p-3 text-xs space-y-2 ${ok ? 'border-green-200 bg-green-50' : 'border-amber-200 bg-amber-50'}`}>
            <div className="flex items-center gap-1.5 font-medium">
                {ok ? <CheckCircle2 className="w-4 h-4 text-green-600" /> : <AlertTriangle className="w-4 h-4 text-amber-600" />}
                {ok ? 'Webhook 已連線：加好友、傳訊息會即時同步' : account.webhookStatus === 'Skipped' ? 'Webhook 尚未設定' : 'Webhook 設定失敗'}
            </div>
            {account.webhookMessage && <p className="text-muted-foreground">{account.webhookMessage}</p>}
            {!ok && (
                <div className="flex items-center gap-2">
                    <code className="flex-1 truncate rounded bg-white/70 px-1.5 py-0.5 font-mono" title={account.webhookUrl}>{account.webhookUrl}</code>
                    <Button size="sm" variant="ghost" className="h-7 px-2" onClick={copy} aria-label="複製 Webhook 網址">
                        <Copy className="w-3.5 h-3.5" />
                    </Button>
                </div>
            )}
            {!ok && canManage && (
                <Button size="sm" variant="outline" className="h-7" disabled={configure.isPending}
                    onClick={() => configure.mutate(account.id, {
                        onSuccess: (res) => res.data?.webhookStatus === 'Configured' ? toast.success('Webhook 設定成功') : toast.warning('還沒成功，請看說明'),
                    })}>
                    <RefreshCw className={`w-3.5 h-3.5 mr-1 ${configure.isPending ? 'animate-spin' : ''}`} />
                    重新設定
                </Button>
            )}
        </div>
    );
}

/** 匯入好友：把綁定前就加好友的人抓進來（認證、進階帳號才可以） */
export function FollowerImport({ accountId, canManage }: { accountId: string; canManage: boolean }) {
    const { data } = useImportStatus(accountId);
    const start = useStartImport(accountId);
    const job = data?.job;
    const progress = data?.progress;
    const running = job?.status === 'pending' || job?.status === 'running';

    return (
        <div className="rounded-md border p-3 text-xs space-y-2">
            <div className="flex items-center justify-between gap-2">
                <span className="flex items-center gap-1.5 font-medium">
                    <Users className="w-4 h-4 text-muted-foreground" />
                    匯入現有好友
                </span>
                {canManage && !running && (
                    <Button size="sm" variant="ghost" className="h-7 px-2" disabled={start.isPending} onClick={() => start.mutate()}>
                        {job ? '再匯入一次' : '開始匯入'}
                    </Button>
                )}
            </div>
            {!job && <p className="text-muted-foreground">把綁定之前就加好友的人抓進好友名單。</p>}
            {running && (
                <p className="flex items-center gap-1.5 text-muted-foreground">
                    <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    匯入中{progress ? `：已讀取 ${progress.fetched.toLocaleString()} 人，新增 ${progress.added.toLocaleString()} 人` : '，請稍候'}
                </p>
            )}
            {job?.status === 'succeeded' && progress && (
                <p className="text-green-700">
                    完成：新增 {progress.added.toLocaleString()} 人{progress.skipped > 0 && `，${progress.skipped.toLocaleString()} 人原本就在名單裡`}。
                </p>
            )}
            {job?.status === 'failed' && <p className="text-amber-700">{job.lastError}</p>}
        </div>
    );
}
