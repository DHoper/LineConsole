import { Alert, Button, Tag, Tooltip } from 'antd';
import { Check, ExternalLink, Lock, RefreshCw } from 'lucide-react';
import { Link } from 'react-router-dom';

import { useAuth } from '@/features/auth/stores/useAuth';
import { toast } from '@/libs/ui/toast';

import { useCheckAccount, useConfigureWebhook, useUpdateAccountSetup } from '../api/accountsAPI';
import type { FeatureStatus, LineCost } from '../lib/lineCapabilities';
import { useCurrentAccount } from '../stores/currentAccount';

const COST: Record<LineCost, { color: string; text: string; tip: string }> = {
    line: { color: 'orange', text: '扣 LINE 則數', tip: '每發給 1 個人算 1 則，從 LINE 方案的每月則數扣（輕用量每月 200 則、中用量 3,000 則）。' },
    free: { color: 'green', text: '不扣 LINE 則數', tip: 'LINE 不收費，所有方案都能用。' },
    ai: { color: 'blue', text: '不扣 LINE 則數・用 AI 次數', tip: '回覆是免費的 LINE 回覆；用的是 LineConsole 每月的 AI 回覆次數。' },
};

/** 標示這個功能會不會花 LINE 的錢 */
export function LineCostTag({ cost }: { cost: LineCost }) {
    const c = COST[cost];
    return (
        <Tooltip title={c.tip}>
            <Tag color={c.color} className="!me-0 cursor-help">
                {c.text}
            </Tag>
        </Tooltip>
    );
}

/** 功能被鎖或要注意時的說明：原因、怎麼解鎖、去哪裡做、做完按重新檢查 */
export function FeatureNotice({ status, compact }: { status: FeatureStatus | null; compact?: boolean }) {
    const account = useCurrentAccount();
    const check = useCheckAccount();
    const webhook = useConfigureWebhook();
    const setup = useUpdateAccountSetup();
    const { can } = useAuth();
    if (!status || status.state === 'ok' || !account) return null;
    const locked = status.state === 'locked';

    return (
        <Alert
            type={locked ? 'error' : 'warning'}
            showIcon
            icon={locked ? <Lock size={16} /> : undefined}
            title={
                <span>
                    {locked ? `「${status.name}」暫時不能用：` : `「${status.name}」：`}
                    {status.reason}
                </span>
            }
            description={
                !compact &&
                (status.fix || status.fixLink) && (
                    <div className="space-y-2 text-sm">
                        {status.fix && <p>{status.fix}</p>}
                        <div className="flex flex-wrap items-center gap-2">
                            {status.fixLink && (
                                <a href={status.fixLink.href} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 underline">
                                    {status.fixLink.label}
                                    <ExternalLink size={14} />
                                </a>
                            )}
                            {status.action === 'recheck' && can('Member') && (
                                <Button
                                    size="small"
                                    icon={<RefreshCw size={14} className={check.isPending ? 'animate-spin' : ''} />}
                                    disabled={check.isPending}
                                    onClick={() => check.mutate(account.id, { onSuccess: () => toast.success('已重新向 LINE 檢查') })}
                                >
                                    我開好了，重新向 LINE 檢查
                                </Button>
                            )}
                            {status.action === 'webhook' && can('Admin') && (
                                <Button
                                    size="small"
                                    icon={<RefreshCw size={14} className={webhook.isPending ? 'animate-spin' : ''} />}
                                    disabled={webhook.isPending}
                                    onClick={() =>
                                        webhook.mutate(account.id, {
                                            onSuccess: (res) =>
                                                res.data?.webhookStatus === 'Configured' ? toast.success('Webhook 設定成功') : toast.warning('還沒成功，請到「官方帳號」頁看說明'),
                                        })
                                    }
                                >
                                    重新設定 Webhook
                                </Button>
                            )}
                            {status.action === 'confirmLineReplyOff' && can('Admin') && (
                                <Button
                                    size="small"
                                    icon={<Check size={14} />}
                                    disabled={setup.isPending}
                                    onClick={() =>
                                        setup.mutate({ id: account.id, lineAutoReplyOffConfirmed: true }, { onSuccess: () => toast.success('已記下，謝謝確認') })
                                    }
                                >
                                    我已經關掉了
                                </Button>
                            )}
                            <Link to="/accounts" className="text-sm underline">
                                看帳號設定檢查
                            </Link>
                        </div>
                    </div>
                )
            }
        />
    );
}
