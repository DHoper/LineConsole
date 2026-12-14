import { Alert, Button, Card, Flex, Tag, Tooltip, Typography } from 'antd';
import { Copy, Loader2, Lock, RefreshCw, Users } from 'lucide-react';

import { toast } from '@/libs/ui/toast';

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
        <Alert
            type={ok ? 'success' : 'warning'}
            showIcon
            title={ok ? 'Webhook 已連線：加好友、傳訊息會即時同步' : account.webhookStatus === 'Skipped' ? 'Webhook 尚未設定' : 'Webhook 設定失敗'}
            description={
                (account.webhookMessage || !ok) && (
                    <div className="space-y-2 text-xs">
                        {account.webhookMessage && <p className="text-muted-foreground">{account.webhookMessage}</p>}
                        {!ok && (
                            <div className="flex items-center gap-1">
                                <code className="min-w-0 flex-1 truncate rounded bg-white/70 px-1.5 py-0.5 font-mono" title={account.webhookUrl}>
                                    {account.webhookUrl}
                                </code>
                                <Button size="small" type="text" icon={<Copy size={14} />} onClick={copy} aria-label="複製 Webhook 網址" />
                            </div>
                        )}
                        {!ok && canManage && (
                            <Button
                                size="small"
                                disabled={configure.isPending}
                                icon={<RefreshCw size={14} className={configure.isPending ? 'animate-spin' : ''} />}
                                onClick={() =>
                                    configure.mutate(account.id, {
                                        onSuccess: (res) =>
                                            res.data?.webhookStatus === 'Configured' ? toast.success('Webhook 設定成功') : toast.warning('還沒成功，請看說明'),
                                    })
                                }
                            >
                                重新設定
                            </Button>
                        )}
                    </div>
                )
            }
        />
    );
}

/** 匯入好友：把綁定前就加好友的人抓進來（認證、進階帳號才可以） */
export function FollowerImport({ account, canManage }: { account: OfficialAccount; canManage: boolean }) {
    const accountId = account.id;
    const { data } = useImportStatus(accountId);
    const start = useStartImport(accountId);
    const job = data?.job;
    const progress = data?.progress;
    const running = job?.status === 'pending' || job?.status === 'running';

    return (
        <Card size="small" styles={{ body: { padding: '10px 12px' } }}>
            <div className="space-y-1.5 text-xs">
                <Flex align="center" justify="space-between" gap={8}>
                    <span className="flex items-center gap-1.5 text-sm font-medium">
                        <Users className="h-4 w-4 text-muted-foreground" />
                        匯入現有好友
                        {running && <Tag color="processing">匯入中</Tag>}
                        {job?.status === 'succeeded' && <Tag color="green">完成</Tag>}
                        {job?.status === 'failed' && <Tag color="red">失敗</Tag>}
                    </span>
                    {account.followersApiAvailable === false && !running && (
                        <Tooltip title="LINE 只讓認證帳號讀舊好友名單。好友之後傳訊息、點選單，也會自動進名單。">
                            <Tag icon={<Lock size={12} className="me-1 inline" />} className="!me-0">
                                要認證帳號
                            </Tag>
                        </Tooltip>
                    )}
                    {canManage && !running && account.followersApiAvailable !== false && (
                        <Button size="small" disabled={start.isPending} loading={start.isPending} onClick={() => start.mutate()}>
                            {job ? '再匯入一次' : '開始匯入'}
                        </Button>
                    )}
                </Flex>
                {!job && (
                    <Typography.Text type="secondary" className="text-xs">
                        {account.followersApiAvailable === false
                            ? '這個帳號不是認證帳號，LINE 不讓我們讀舊好友名單。申請認證通過後，在上面按「重新向 LINE 檢查」就能匯入。'
                            : '把綁定之前就加好友的人抓進好友名單。'}
                    </Typography.Text>
                )}
                {running && (
                    <p className="flex items-center gap-1.5 text-muted-foreground">
                        <Loader2 className="h-3.5 w-3.5 animate-spin" />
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
        </Card>
    );
}
